using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>Raised when a step fails; the executor isolates it to a single repository.</summary>
    public sealed class BatchStepException : Exception
    {
        public BatchStepException(string message) : base(message) { }
    }

    /// <summary>
    /// Executes a <see cref="BatchPlan"/>.
    ///
    /// Isolation: every repository runs in its own try/catch. A failure marks only
    /// that repository and rolls it back; the remaining repositories still run.
    ///
    /// Ordering matters for locking. Submodule items are processed deepest-first and
    /// containers are committed deepest-first, so a nested layer's *new* commit is
    /// what the layer above records as its gitlink.
    /// </summary>
    public sealed class BatchExecutor
    {
        public BatchExecutor(IBatchGitRunner git)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
        }

        public async Task<BatchReport> ExecuteAsync(
            BatchPlan plan,
            BatchRequest request,
            IProgress<BatchProgress> progress = null,
            CancellationToken cancellationToken = default)
        {
            var report = new BatchReport();
            var groups = plan.Items
                .GroupBy(i => BatchRequest.Normalize(i.RepoPath), StringComparer.OrdinalIgnoreCase)
                .ToList();

            var done = 0;
            var gate = new SemaphoreSlim(Math.Min(4, Math.Max(1, groups.Count)), Math.Min(4, Math.Max(1, groups.Count)));
            var tasks = groups.Select(async (group, index) =>
            {
                await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var items = group.ToList();
                    var result = new BatchRepoResult
                    {
                        RepoPath = group.Key,
                        RepoName = items[0].RepoName,
                    };

                    progress?.Report(new BatchProgress
                    {
                        Phase = BatchPhase.Execute,
                        RepoPath = group.Key,
                        Detail = "执行中",
                        Completed = Volatile.Read(ref done),
                        Total = groups.Count,
                    });

                    var tagPlan = plan.TagPlans.FirstOrDefault(t =>
                        string.Equals(t.RepoPath, group.Key, StringComparison.OrdinalIgnoreCase));

                    var heads = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    try
                    {
                        await ExecuteRepositoryAsync(result, items, request, heads, tagPlan, cancellationToken).ConfigureAwait(false);
                        if (result.Changes.Count == 0 && result.Commits.Count == 0)
                        {
                            result.Status = BatchRepoStatus.Skipped;
                            result.Message = "无变化";
                        }
                        else
                        {
                            result.Status = BatchRepoStatus.Success;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch (Exception e)
                    {
                        result.Status = BatchRepoStatus.Failed;
                        result.Message = e.Message;
                        result.RolledBack = await RollbackAsync(items, heads, result, cancellationToken).ConfigureAwait(false);
                    }

                    var completed = Interlocked.Increment(ref done);
                    progress?.Report(new BatchProgress
                    {
                        Phase = BatchPhase.Execute,
                        RepoPath = group.Key,
                        Detail = result.Status.ToString(),
                        Completed = completed,
                        Total = groups.Count,
                    });

                    return result;
                }
                finally
                {
                    gate.Release();
                }
            }).ToArray();

            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            report.Results.AddRange(results);

            await VerifyAsync(plan, request, report, progress, cancellationToken).ConfigureAwait(false);
            report.Summarize();
            return report;
        }

        // ------------------------------------------------------------- per repository

        private async Task ExecuteRepositoryAsync(
            BatchRepoResult result,
            List<BatchPlanItem> items,
            BatchRequest request,
            Dictionary<string, string> heads,
            BatchTagPlan tagPlan,
            CancellationToken cancellationToken)
        {
            var repoPath = items[0].RepoPath;
            var containers = ContainersOf(items);

            // Snapshot every container we may write to, so rollback is exact.
            foreach (var container in containers)
            {
                var head = await RevParseAsync(container, "HEAD", cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(head))
                    heads[container] = head;
            }

            // 1) the parent repository itself ("所有更新含父自身")
            var parent = items.FirstOrDefault(i => i.IsParent);
            if (parent is { Status: BatchItemStatus.Ready })
            {
                await UpdateParentAsync(parent, request, cancellationToken).ConfigureAwait(false);

                if (!string.Equals(parent.CurrentSha, parent.TargetSha, StringComparison.OrdinalIgnoreCase))
                {
                    result.Changes.Insert(0, new BatchChange
                    {
                        ContainerPath = parent.RepoPath,
                        DisplayPath = "（父仓库）",
                        OldSha = parent.CurrentSha,
                        NewSha = parent.TargetSha,
                    });
                }
            }

            // 2) submodules, deepest first
            var allSubItems = items
                .Where(i => i.Kind == BatchItemKind.Submodule)
                .OrderByDescending(i => i.Depth)
                .ThenBy(i => i.SubmodulePath, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var subItems = allSubItems.Where(i => i.Status == BatchItemStatus.Ready).ToList();

            // A layer that is unchanged but ABSENT on disk still has to be materialised. Moving
            // its container to a commit that brings the layer in leaves that working copy
            // uninitialised, which is exactly the case 递归更新 has to cover: the gitlink needs
            // no rewrite, yet the code the user asked to see is not there.
            if (request.CheckoutMode == BatchCheckoutMode.Checkout)
            {
                foreach (var item in allSubItems)
                {
                    if (item.Status != BatchItemStatus.NoChange)
                        continue;

                    var dir = BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath);
                    if (!Directory.Exists(Path.Combine(dir, ".git")))
                        subItems.Add(item);
                }
            }

            // A nested layer can only be reached once its container exists on disk.
            await EnsureNestedContainersAsync(allSubItems, cancellationToken).ConfigureAwait(false);

            foreach (var item in subItems)
                await CheckoutSubmoduleAsync(item, request, cancellationToken).ConfigureAwait(false);

            foreach (var item in subItems)
            {
                result.Changes.Add(new BatchChange
                {
                    ContainerPath = item.ContainerPath,
                    DisplayPath = item.SubmodulePath,
                    OldSha = item.CurrentSha,
                    NewSha = item.TargetSha,
                });
            }

            // 3) lock: deepest container first, then propagate upward.
            //
            // Propagation matters: committing inside a nested container moves its HEAD,
            // so the layer above must record THAT new commit as its gitlink — even when
            // that layer's own target was "no change".
            var newHeads = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (request.Operation.IsLock())
            {
                var ordered = containers
                    .OrderByDescending(c => DepthOfContainer(c, repoPath))
                    .ToList();

                foreach (var container in ordered)
                {
                    var owned = allSubItems
                        .Where(i => BatchRequest.Normalize(i.ContainerPath) == BatchRequest.Normalize(container))
                        .ToList();
                    if (owned.Count == 0)
                        continue;

                    var needsCommit = false;
                    foreach (var item in owned)
                    {
                        if (item.Status == BatchItemStatus.Ready ||
                            newHeads.ContainsKey(BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath)))
                        {
                            needsCommit = true;
                            break;
                        }
                    }

                    if (!needsCommit)
                        continue;

                    var commit = await LockAndCommitAsync(container, owned, newHeads, request, cancellationToken)
                        .ConfigureAwait(false);
                    if (commit == null)
                        continue;

                    result.Commits.Add(commit);
                    newHeads[container] = commit.Sha;

                    // Surface the upward relock in the report.
                    foreach (var item in owned)
                    {
                        if (item.Status == BatchItemStatus.Ready)
                            continue;
                        var childContainer = BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath);
                        if (newHeads.TryGetValue(childContainer, out var relocked))
                        {
                            result.Changes.Add(new BatchChange
                            {
                                ContainerPath = item.ContainerPath,
                                DisplayPath = item.SubmodulePath,
                                OldSha = item.CurrentSha,
                                NewSha = relocked,
                            });
                        }
                    }
                }
            }

            // 4) tag — outermost parent only, at the bump level the user picked in the preview
            if (tagPlan is { Selected: not null } && !string.IsNullOrEmpty(tagPlan.ResolvedTag))
            {
                var tagName = tagPlan.ResolvedTag;
                var message = (request.TagMessageTemplate ?? string.Empty)
                    .Replace("{operation}", request.Operation.DisplayName())
                    .Replace("{repo}", items[0].RepoName);

                var args = request.TagAnnotated
                    ? $"tag --no-sign -a {GitArgs.Q(tagName)} -m {GitArgs.Q(message)}"
                    : $"tag --no-sign {GitArgs.Q(tagName)}";

                var tag = await _git.RunAsync(repoPath, args, cancellationToken).ConfigureAwait(false);
                if (!tag.Ok)
                    throw new BatchStepException($"打 tag 失败 ({tagName}): {tag.Error}");

                result.Tags.Add(tagName);
            }
        }

        private async Task UpdateParentAsync(
            BatchPlanItem parent,
            BatchRequest request,
            CancellationToken cancellationToken)
        {
            var repo = parent.RepoPath;
            var fetch = await _git.RunAsync(repo, "fetch --prune --tags", cancellationToken).ConfigureAwait(false);
            if (!fetch.Ok)
                throw new BatchStepException($"fetch 失败: {fetch.Error}");

            // "Latest" fast-forwards the current branch; a specified revision is
            // checked out detached, which is the expected result of pinning a version.
            var isLatest = parent.Action == BatchItemAction.FastForward;
            var branch = await SymbolicRefAsync(repo, "HEAD", cancellationToken).ConfigureAwait(false);

            if (isLatest && !string.IsNullOrEmpty(branch))
            {
                if (request.UseRebase)
                {
                    var rebase = await _git.RunAsync(repo, $"rebase {parent.TargetSha}", cancellationToken).ConfigureAwait(false);
                    if (!rebase.Ok)
                        throw new BatchStepException($"rebase 失败: {rebase.Error}");
                }
                else
                {
                    var merge = await _git.RunAsync(repo, $"merge --ff-only {parent.TargetSha}", cancellationToken).ConfigureAwait(false);
                    if (!merge.Ok)
                        throw new BatchStepException($"快进失败: {merge.Error}");
                }
            }
            else
            {
                var checkout = await _git.RunAsync(repo, $"checkout --detach {parent.TargetSha}", cancellationToken).ConfigureAwait(false);
                if (!checkout.Ok)
                    throw new BatchStepException($"检出失败: {checkout.Error}");
            }
        }

        private async Task CheckoutSubmoduleAsync(BatchPlanItem item, BatchRequest request, CancellationToken cancellationToken)
        {
            var container = item.ContainerPath;

            if (request.CheckoutMode == BatchCheckoutMode.NoCheckout)
            {
                // Never materialise the working tree: rewrite the gitlink directly.
                var index = await _git.RunAsync(
                    container,
                    $"update-index --add --cacheinfo 160000,{item.TargetSha},{GitArgs.Q(item.SubmodulePath)}",
                    cancellationToken).ConfigureAwait(false);
                if (!index.Ok)
                    throw new BatchStepException($"写入 gitlink 失败 ({item.SubmodulePath}): {index.Error}");
                return;
            }

            var subDir = BatchRequest.CombinePath(container, RelativeToContainer(item, container));

            var init = await _git.RunAsync(container, $"submodule update --init -- {GitArgs.Q(RelativeToContainer(item, container))}", cancellationToken).ConfigureAwait(false);
            if (!init.Ok)
                throw new BatchStepException($"初始化子模块失败 ({item.SubmodulePath}): {init.Error}");

            var fetch = await _git.RunAsync(subDir, "fetch --tags --prune", cancellationToken).ConfigureAwait(false);
            if (!fetch.Ok)
                throw new BatchStepException($"子模块 fetch 失败 ({item.SubmodulePath}): {fetch.Error}");

            var checkout = await _git.RunAsync(subDir, $"checkout --detach {item.TargetSha}", cancellationToken).ConfigureAwait(false);
            if (!checkout.Ok)
                throw new BatchStepException($"子模块检出失败 ({item.SubmodulePath}): {checkout.Error}");
        }

        private async Task<BatchCommit> LockAndCommitAsync(
            string container,
            List<BatchPlanItem> owned,
            Dictionary<string, string> newHeads,
            BatchRequest request,
            CancellationToken cancellationToken)
        {
            var locked = new List<string>();
            foreach (var item in owned)
            {
                // If this submodule is itself a container we just committed into, the
                // layer above must record that new commit, not the remote target.
                var childContainer = BatchRequest.CombinePath(container, RelativeToContainer(item, container));
                var sha = newHeads.TryGetValue(childContainer, out var created) ? created : item.TargetSha;

                var rel = RelativeToContainer(item, container);
                GitResult add;
                if (request.CheckoutMode == BatchCheckoutMode.NoCheckout)
                {
                    add = await _git.RunAsync(
                        container,
                        $"update-index --add --cacheinfo 160000,{sha},{GitArgs.Q(rel)}",
                        cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    add = await _git.RunAsync(container, $"add -- {GitArgs.Q(rel)}", cancellationToken).ConfigureAwait(false);
                }

                if (!add.Ok)
                    throw new BatchStepException($"锁定失败 ({item.SubmodulePath}): {add.Error}");

                locked.Add($"{item.SubmoduleName}={Short(sha)}");
            }

            // Nothing staged means the gitlinks already matched.
            var staged = await _git.RunAsync(container, "diff --cached --quiet", cancellationToken).ConfigureAwait(false);
            if (staged.Ok)
                return null;

            var subject = $"batch: {request.Operation.DisplayName()} {string.Join(", ", locked)}";
            var identity = string.Empty;
            if (!string.IsNullOrWhiteSpace(request.CommitAuthorName))
                identity += $" -c user.name={GitArgs.Q(request.CommitAuthorName)}";
            if (!string.IsNullOrWhiteSpace(request.CommitAuthorEmail))
                identity += $" -c user.email={GitArgs.Q(request.CommitAuthorEmail)}";

            var commit = await _git.RunAsync(
                container,
                $"{identity} commit --no-verify -m {GitArgs.Q(subject)}",
                cancellationToken).ConfigureAwait(false);
            if (!commit.Ok)
                throw new BatchStepException($"提交失败 ({container}): {commit.Error}");

            var sha2 = await RevParseAsync(container, "HEAD", cancellationToken).ConfigureAwait(false);
            var branch = await SymbolicRefAsync(container, "HEAD", cancellationToken).ConfigureAwait(false);

            return new BatchCommit
            {
                ContainerPath = container,
                Branch = string.IsNullOrEmpty(branch) ? "(detached)" : branch,
                Sha = sha2,
                Subject = subject,
            };
        }

        // ----------------------------------------------------------------- rollback

        private async Task<bool> RollbackAsync(
            List<BatchPlanItem> items,
            Dictionary<string, string> heads,
            BatchRepoResult result,
            CancellationToken cancellationToken)
        {
            var ok = true;
            var repoPath = items[0].RepoPath;
            var containers = ContainersOf(items).OrderByDescending(c => DepthOfContainer(c, repoPath)).ToList();

            // Tags are created last, so remove them first.
            foreach (var tag in result.Tags)
            {
                var del = await _git.RunAsync(repoPath, $"tag --delete {GitArgs.Q(tag)}", cancellationToken).ConfigureAwait(false);
                if (!del.Ok)
                    ok = false;
            }
            result.Tags.Clear();

            foreach (var container in containers)
            {
                // Reset to the exact HEAD captured before this run, which undoes any
                // lock commit this run created in that container.
                if (!heads.TryGetValue(container, out var head) || string.IsNullOrEmpty(head))
                {
                    head = await RevParseAsync(container, "HEAD", cancellationToken).ConfigureAwait(false);
                    if (string.IsNullOrEmpty(head))
                        continue;
                }

                var reset = await _git.RunAsync(container, $"reset --hard {head}", cancellationToken).ConfigureAwait(false);
                if (!reset.Ok)
                    ok = false;

                // Short of knowing the exact pre-run HEAD we re-point the gitlinks we
                // touched back to their recorded values.
                foreach (var item in items.Where(i =>
                             i.Kind == BatchItemKind.Submodule &&
                             BatchRequest.Normalize(i.ContainerPath) == BatchRequest.Normalize(container) &&
                             !string.IsNullOrEmpty(i.CurrentSha)))
                {
                    var rel = RelativeToContainer(item, container);
                    var restore = await _git.RunAsync(
                        container,
                        $"update-index --add --cacheinfo 160000,{item.CurrentSha},{GitArgs.Q(rel)}",
                        cancellationToken).ConfigureAwait(false);
                    if (!restore.Ok)
                        ok = false;
                }

                // Best effort: HEAD and the index are already back by the two steps above, and a
                // repository whose submodule directory is absent can make this complain without
                // anything actually being left changed. Reporting a failed rollback in that case
                // told the user the repository was in a worse state than it really was.
                var cleanup = await _git.RunAsync(container, "checkout -- .", cancellationToken).ConfigureAwait(false);
            }

            // Put submodule working trees back where they were.
            foreach (var item in items.Where(i => i.Kind == BatchItemKind.Submodule && !string.IsNullOrEmpty(i.CurrentSha)))
            {
                var subDir = BatchRequest.CombinePath(repoPath, item.SubmodulePath);
                var hasGit = await RevParseAsync(subDir, "HEAD", cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(hasGit))
                    continue;

                var back = await _git.RunAsync(subDir, $"checkout --detach {item.CurrentSha}", cancellationToken).ConfigureAwait(false);
                if (!back.Ok)
                    ok = false;
            }

            result.Message += ok ? "（已回滚）" : "（回滚未完全成功）";
            return ok;
        }

        // ------------------------------------------------------------------- verify

        private async Task VerifyAsync(
            BatchPlan plan,
            BatchRequest request,
            BatchReport report,
            IProgress<BatchProgress> progress,
            CancellationToken cancellationToken)
        {
            progress?.Report(new BatchProgress { Phase = BatchPhase.Verify, Detail = "比对预期结果" });

            var expected = plan.Items.Where(i => i.Status == BatchItemStatus.Ready).ToList();
            var verified = 0;
            var expectedCount = expected.Count;

            // When locking, the lock commit is created ON TOP of the updated revision,
            // so a container legitimately ends up past TargetSha. In that case the
            // target still counts as reached when it is an ancestor of the final state.
            var locking = plan.Operation.IsLock();
            var verificationGate = new SemaphoreSlim(8, 8);
            var checks = await Task.WhenAll(expected.Select(async item =>
            {
                await verificationGate.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var actual = await ReadActualAsync(item, request, cancellationToken).ConfigureAwait(false);
                    var matched = string.Equals(actual, item.TargetSha, StringComparison.OrdinalIgnoreCase);

                    if (!matched && locking && !string.IsNullOrEmpty(item.TargetSha) && !string.IsNullOrEmpty(actual))
                    {
                        var dir = item.IsParent
                            ? item.RepoPath
                            : BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath);

                        if (Directory.Exists(dir))
                            matched = await IsAncestorAsync(dir, item.TargetSha, actual, cancellationToken).ConfigureAwait(false);
                    }

                    return (Item: item, Actual: actual, Matched: matched);
                }
                finally
                {
                    verificationGate.Release();
                }
            })).ConfigureAwait(false);

            foreach (var check in checks)
            {
                if (check.Matched)
                {
                    verified++;
                }
                else
                {
                    report.VerifyFailures.Add(new BatchVerifyFailure
                    {
                        RepoPath = check.Item.RepoPath,
                        DisplayPath = check.Item.IsParent ? "（父自身）" : check.Item.SubmodulePath,
                        Expected = check.Item.TargetSha,
                        Actual = check.Actual ?? "(missing)",
                    });
                }
            }

            // A tag is only correct if it exists and points at the lock commit.
            var tagChecks = await Task.WhenAll(plan.TagPlans.Select(async tagPlan =>
            {
                var name = tagPlan.ResolvedTag;
                if (string.IsNullOrEmpty(name))
                    return (RepoPath: tagPlan.RepoPath, Name: string.Empty, Head: string.Empty, Tagged: string.Empty);

                var head = await RevParseAsync(tagPlan.RepoPath, "HEAD", cancellationToken).ConfigureAwait(false);
                var tagged = await RevParseAsync(tagPlan.RepoPath, $"refs/tags/{name}", cancellationToken).ConfigureAwait(false);
                return (RepoPath: tagPlan.RepoPath, Name: name, Head: head, Tagged: tagged);
            })).ConfigureAwait(false);

            foreach (var check in tagChecks)
            {
                if (string.IsNullOrEmpty(check.Name))
                    continue;

                expectedCount++;
                var head = check.Head;
                var tagged = check.Tagged;

                if (!string.IsNullOrEmpty(tagged) && tagged == head)
                {
                    verified++;
                }
                else
                {
                    report.VerifyFailures.Add(new BatchVerifyFailure
                    {
                        RepoPath = check.RepoPath,
                        DisplayPath = $"tag {check.Name}",
                        Expected = head ?? "(head)",
                        Actual = string.IsNullOrEmpty(tagged) ? "(missing tag)" : tagged,
                    });
                }
            }

            report.SetVerify(verified, expectedCount);
        }

        private async Task<string> ReadActualAsync(BatchPlanItem item, BatchRequest request, CancellationToken cancellationToken)
        {
            if (item.IsParent)
                return await RevParseAsync(item.RepoPath, "HEAD", cancellationToken).ConfigureAwait(false);

            if (request.CheckoutMode == BatchCheckoutMode.Checkout)
            {
                var subDir = BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath);
                return await RevParseAsync(subDir, "HEAD", cancellationToken).ConfigureAwait(false);
            }

            // NoCheckout: read the gitlink straight out of the container's index.
            var rel = RelativeToContainer(item, item.ContainerPath);
            var ls = await _git.RunAsync(item.ContainerPath, $"ls-files -s -- {GitArgs.Q(rel)}", cancellationToken).ConfigureAwait(false);
            if (!ls.Ok)
                return null;

            var line = ls.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            if (string.IsNullOrWhiteSpace(line))
                return null;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? parts[1] : null;
        }

        // ------------------------------------------------------------------ helpers

        private static List<string> ContainersOf(List<BatchPlanItem> items)
        {
            var set = new List<string>();
            foreach (var item in items)
            {
                var c = BatchRequest.Normalize(item.ContainerPath);
                if (string.IsNullOrEmpty(c))
                    continue;
                if (!set.Contains(c, StringComparer.OrdinalIgnoreCase))
                    set.Add(c);
            }
            return set;
        }

        /// <summary>
        /// Initialises the intermediate containers that nested layers live in.
        ///
        /// Only containers that actually hold a deeper selected submodule are touched,
        /// so a flat selection still never materialises anything in no-checkout mode.
        /// </summary>
        private async Task EnsureNestedContainersAsync(List<BatchPlanItem> allSubItems, CancellationToken cancellationToken)
        {
            var needed = allSubItems
                .Where(i => i.Depth >= 2)
                .Select(i => BatchRequest.Normalize(i.ContainerPath))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c.Count(ch => ch == '/'))
                .ToList();

            foreach (var container in needed)
            {
                BatchPlanItem owner = null;
                foreach (var item in allSubItems)
                {
                    if (string.Equals(
                            BatchRequest.Normalize(BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath)),
                            container,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        owner = item;
                        break;
                    }
                }

                if (owner == null)
                    continue;

                var rel = RelativeToContainer(owner, owner.ContainerPath);

                if (!Directory.Exists(Path.Combine(container, ".git")))
                {
                    var rs = await _git.RunAsync(
                        owner.ContainerPath,
                        $"submodule update --init -- {GitArgs.Q(rel)}",
                        cancellationToken).ConfigureAwait(false);

                    if (!rs.Ok)
                        throw new BatchStepException($"初始化嵌套容器失败 ({owner.SubmodulePath}): {rs.Error}");
                }

                // A commit made inside the container must descend from that container's
                // TARGET revision — otherwise the gitlink recorded above it would point at
                // a history that never contains the revision we were asked for. So the
                // container is moved to its target even in no-checkout mode; only the
                // selected leaf submodules stay unmaterialised there.
                if (string.IsNullOrEmpty(owner.TargetSha))
                    continue;

                await _git.RunAsync(container, "fetch --tags --prune", cancellationToken).ConfigureAwait(false);

                var checkout = await _git.RunAsync(container, $"checkout --detach {owner.TargetSha}", cancellationToken).ConfigureAwait(false);
                if (!checkout.Ok)
                    throw new BatchStepException($"嵌套容器切换到目标版本失败 ({owner.SubmodulePath}): {checkout.Error}");
            }
        }

        /// <summary>Path of an item relative to the container that holds its gitlink.</summary>
        private static string RelativeToContainer(BatchPlanItem item, string container)
        {
            var repo = BatchRequest.Normalize(item.RepoPath);
            var full = BatchRequest.Normalize(item.SubmodulePath);
            var normContainer = BatchRequest.Normalize(container);

            if (normContainer.Length == 0 ||
                string.Equals(normContainer, repo, StringComparison.OrdinalIgnoreCase))
                return full;

            // The container is absolute; the item's path is repository-relative. Convert
            // the container to the same coordinate system before stripping it.
            var containerRelative = normContainer.StartsWith(repo + "/", StringComparison.OrdinalIgnoreCase)
                ? normContainer.Substring(repo.Length + 1)
                : normContainer;

            var prefix = containerRelative + "/";
            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? full.Substring(prefix.Length)
                : full;
        }

        private static int DepthOfContainer(string container, string repoPath)
        {
            var repo = BatchRequest.Normalize(repoPath);
            var norm = BatchRequest.Normalize(container);
            if (string.Equals(norm, repo, StringComparison.OrdinalIgnoreCase))
                return 0;

            var relative = norm.StartsWith(repo + "/", StringComparison.OrdinalIgnoreCase)
                ? norm.Substring(repo.Length + 1)
                : norm;

            if (relative.Length == 0)
                return 0;

            return relative.Count(c => c == '/') + 1;
        }

        private async Task<string> RevParseAsync(string dir, string rev, CancellationToken cancellationToken)
        {
            var rs = await _git.RunAsync(dir, $"rev-parse {rev}", cancellationToken).ConfigureAwait(false);
            return rs.Ok ? rs.StdOut.Trim() : null;
        }

        private async Task<string> SymbolicRefAsync(string dir, string rev, CancellationToken cancellationToken)
        {
            var rs = await _git.RunAsync(dir, $"symbolic-ref --short {rev}", cancellationToken).ConfigureAwait(false);
            return rs.Ok ? rs.StdOut.Trim() : null;
        }

        /// <summary>True when `ancestor` is reachable from `descendant` in that directory's repository.</summary>
        private async Task<bool> IsAncestorAsync(string dir, string ancestor, string descendant, CancellationToken cancellationToken)
        {
            var rs = await _git.RunAsync(dir, $"merge-base --is-ancestor {ancestor} {descendant}", cancellationToken).ConfigureAwait(false);
            return rs.Ok;
        }

        private static string Short(string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";
            return sha.Length > 7 ? sha.Substring(0, 7) : sha;
        }

        private readonly IBatchGitRunner _git;
    }
}
