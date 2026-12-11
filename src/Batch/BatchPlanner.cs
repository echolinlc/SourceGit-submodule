using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>
    /// Turns a <see cref="BatchRequest"/> plus repository snapshots into a
    /// <see cref="BatchPlan"/>.
    ///
    /// This is deliberately pure: the only outside call it makes is a read-only
    /// ls-remote through <see cref="IBatchProbe"/>. It never mutates a repository,
    /// which is what lets the wizard show the outcome before executing.
    /// </summary>
    public static partial class BatchPlanner
    {
        public static Task<BatchPlan> PlanAsync(
            BatchRequest request,
            IReadOnlyList<RepositorySnapshot> repositories,
            IBatchProbe probe,
            CancellationToken cancellationToken = default)
        {
            return PlanAsync(request, repositories, probe, null, cancellationToken);
        }

        /// <param name="treeReader">
        /// Optional. When supplied, submodules are planned against the parent's *target*
        /// revision rather than today's HEAD — necessary because checking a parent out to
        /// an older version can add or remove submodules entirely.
        /// </param>
        public static async Task<BatchPlan> PlanAsync(
            BatchRequest request,
            IReadOnlyList<RepositorySnapshot> repositories,
            IBatchProbe probe,
            IBatchTreeReader treeReader,
            CancellationToken cancellationToken = default)
        {
            var plan = new BatchPlan
            {
                Operation = request.Operation,
                CheckoutEnabled = request.CheckoutMode == BatchCheckoutMode.Checkout,
                TagAfterLock = request.TagAfterLock,
            };

            if (repositories == null || repositories.Count == 0)
                return plan;

            var target = request.Operation.Target();
            var recursive = request.Operation.IsRecursive();

            var byPath = new Dictionary<string, RepositorySnapshot>(StringComparer.OrdinalIgnoreCase);
            foreach (var repo in repositories)
                byPath[BatchRequest.Normalize(repo.Path)] = repo;

            foreach (var rawPath in request.Repositories)
            {
                if (!byPath.TryGetValue(BatchRequest.Normalize(rawPath), out var repo))
                    continue;

                await PlanParentAsync(plan, request, repo, target, probe, cancellationToken).ConfigureAwait(false);

                var effective = await RefineBaselineAsync(request, repo, target, treeReader, probe, cancellationToken).ConfigureAwait(false);
                await PlanSubmodulesAsync(plan, request, effective, target, recursive, probe, treeReader, cancellationToken).ConfigureAwait(false);
            }

            DeduplicatePlanItems(plan);

            if (request.TagAfterLock)
                BuildTagPlans(plan, request, byPath);

            plan.Recount();
            return plan;
        }

        /// <summary>
        /// Prevents nested discovery and multiple selected batches from emitting the same
        /// repository path + submodule path twice. The first resolvable item wins; this
        /// also keeps change-set rows deterministic.
        /// </summary>
        private static void DeduplicatePlanItems(BatchPlan plan)
        {
            var deduplicated = plan.Items
                .GroupBy(i => i.IdentityKey, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.FirstOrDefault(i =>
                    i.Status == BatchItemStatus.Ready &&
                    !string.IsNullOrEmpty(i.TargetSha)) ?? group.First())
                .ToList();

            plan.Items.Clear();
            foreach (var item in deduplicated)
                plan.Items.Add(item);
        }

        /// <summary>
        /// When the parent is being moved to a specified revision, the submodules that
        /// exist afterwards are the ones recorded at THAT revision. Planning against
        /// today's HEAD would try to lock submodules that no longer exist (or miss ones
        /// that do), so the baseline is re-read from the parent's target tree.
        /// </summary>
        private static async Task<RepositorySnapshot> RefineBaselineAsync(
            BatchRequest request,
            RepositorySnapshot repo,
            BatchTarget target,
            IBatchTreeReader treeReader,
            IBatchProbe probe,
            CancellationToken cancellationToken)
        {
            if (target != BatchTarget.SpecifiedRevision || treeReader == null)
                return repo;

            var rev = Lookup(request.ParentRevisionByRepo, BatchRequest.Normalize(repo.Path));
            if (string.IsNullOrWhiteSpace(rev))
                rev = request.ParentRevision;
            if (string.IsNullOrWhiteSpace(rev))
                return repo;

            var refs = await SafeListAsync(probe, repo.UpstreamUrl, cancellationToken).ConfigureAwait(false);
            var sha = ResolveRevision(refs, rev) ?? ResolveRevision(repo.LocalRefs, rev);
            if (string.IsNullOrEmpty(sha))
                return repo;

            RevisionTree tree;
            try
            {
                tree = await treeReader.ReadTreeAsync(repo.UpstreamUrl, sha, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return repo;
            }

            if (tree == null || tree.IsEmpty)
                return repo;

            // Keep the scalar state; replace only the submodule set.
            var refined = new RepositorySnapshot
            {
                Path = repo.Path,
                Name = repo.Name,
                CurrentBranch = repo.CurrentBranch,
                HeadSha = repo.HeadSha,
                UpstreamUrl = repo.UpstreamUrl,
                UpstreamBranch = repo.UpstreamBranch,
                IsDirty = repo.IsDirty,
                LocalRefs = repo.LocalRefs,
                Tags = repo.Tags,
            };

            foreach (var sub in tree.Submodules)
            {
                refined.Submodules.Add(new SubmoduleRef
                {
                    Name = sub.Name,
                    Path = sub.Path,
                    ParentChain = string.Empty,
                    Url = sub.Url,
                    Branch = sub.Branch,
                    Depth = 1,
                    CurrentSha = sub.CurrentSha,
                    IsInitialized = false,
                });
            }

            // Retain nested entries whose top-level ancestor still exists at the target.
            foreach (var existing in repo.Submodules)
            {
                if (existing.Depth < 2)
                    continue;

                var root = BatchRequest.Normalize(existing.ParentChain);
                var slash = root.IndexOf('/');
                if (slash > 0)
                    root = root.Substring(0, slash);

                foreach (var kept in refined.Submodules)
                {
                    if (string.Equals(kept.Path, root, StringComparison.OrdinalIgnoreCase))
                    {
                        refined.Submodules.Add(existing);
                        break;
                    }
                }
            }

            return refined;
        }

        /// <summary>
        /// Tag plans are produced only for the outermost repositories the user selected,
        /// and only for those that actually have work to do. Nested layers are never
        /// tagged — they only get their gitlink committed.
        /// </summary>
        private static void BuildTagPlans(
            BatchPlan plan,
            BatchRequest request,
            Dictionary<string, RepositorySnapshot> byPath)
        {
            foreach (var rawPath in request.Repositories)
            {
                var path = BatchRequest.Normalize(rawPath);
                if (!byPath.TryGetValue(path, out var repo))
                    continue;

                var hasWork = false;
                foreach (var item in plan.Items)
                {
                    if (string.Equals(item.RepoPath, path, StringComparison.OrdinalIgnoreCase) &&
                        item.Status == BatchItemStatus.Ready)
                    {
                        hasWork = true;
                        break;
                    }
                }

                if (!hasWork)
                    continue;

                var latest = VersionBumper.Latest(repo.Tags, request.VersionPolicy);
                if (latest == null)
                    continue;

                var tagPlan = new BatchTagPlan
                {
                    RepoPath = path,
                    RepoName = repo.Name,
                    CurrentTag = latest.Original,
                    Candidates = VersionBumper.Candidates(latest, repo.Tags, request.VersionPolicy),
                };

                if (request.TagBumpByRepo.TryGetValue(path, out var chosen))
                    tagPlan.Selected = chosen;

                plan.TagPlans.Add(tagPlan);
            }
        }

        // ------------------------------------------------------------------ parent

        private static async Task PlanParentAsync(
            BatchPlan plan,
            BatchRequest request,
            RepositorySnapshot repo,
            BatchTarget target,
            IBatchProbe probe,
            CancellationToken cancellationToken)
        {
            var item = new BatchPlanItem
            {
                RepoPath = BatchRequest.Normalize(repo.Path),
                RepoName = repo.Name,
                Kind = BatchItemKind.ParentRepository,
                ContainerPath = BatchRequest.Normalize(repo.Path),
                CurrentSha = repo.HeadSha,
                Depth = 0,
            };

            var parentLatest = target == BatchTarget.Latest;
            var parentRev = string.Empty;

            if (request.PerTargetVersions)
            {
                parentRev = Lookup(request.ParentRevisionByRepo, item.RepoPath) ?? string.Empty;
                if (parentRev.Length == 0)
                    parentRev = request.ParentRevision ?? string.Empty;

                parentLatest = parentRev == BatchRequest.LatestSentinel;
            }

            if (parentLatest)
            {
                if (string.IsNullOrEmpty(repo.UpstreamUrl))
                {
                    item.Status = BatchItemStatus.Skipped;
                    item.Reason = "无上游远端，跳过父仓库更新";
                    plan.Items.Add(item);
                    return;
                }

                item.TargetRev = string.IsNullOrEmpty(repo.UpstreamBranch) ? "HEAD" : repo.UpstreamBranch;
                var refs = await SafeListAsync(probe, repo.UpstreamUrl, cancellationToken).ConfigureAwait(false);
                item.TargetSha = ResolveLatest(refs, repo.UpstreamBranch) ?? string.Empty;

                if (string.IsNullOrEmpty(item.TargetSha))
                {
                    item.Status = BatchItemStatus.Unresolved;
                    item.Reason = "无法解析上游分支";
                }
                else
                {
                    Settle(item, BatchItemAction.FastForward);
                }
            }
            else
            {
                var rev = parentRev.Length > 0 ? parentRev : Lookup(request.ParentRevisionByRepo, item.RepoPath);
                if (string.IsNullOrWhiteSpace(rev))
                    rev = request.ParentRevision;

                // 不填：父仓库停在它的最后 tag 版本；该仓库没有 tag 时保持不动。
                if (string.IsNullOrWhiteSpace(rev) && request.PerTargetVersions)
                {
                    var latestTag = VersionBumper.Latest(repo.Tags, request.VersionPolicy);
                    if (latestTag == null)
                    {
                        item.TargetSha = repo.HeadSha;
                        item.Status = BatchItemStatus.NoChange;
                        item.Action = BatchItemAction.None;
                        item.Reason = "该仓库没有 tag，父仓库保持不动";
                        plan.Items.Add(item);
                        return;
                    }

                    rev = latestTag.Original;
                }

                item.TargetRev = rev ?? string.Empty;

                if (string.IsNullOrWhiteSpace(rev))
                {
                    item.Status = BatchItemStatus.Unresolved;
                    item.Reason = "未指定父仓库版本";
                }
                else
                {
                    var refs = await SafeListAsync(probe, repo.UpstreamUrl, cancellationToken).ConfigureAwait(false);
                    var sha = ResolveRevision(refs, rev) ?? ResolveRevision(repo.LocalRefs, rev);
                    item.TargetSha = sha ?? string.Empty;

                    if (sha == null)
                    {
                        item.Status = BatchItemStatus.Unresolved;
                        item.Reason = "该仓库不存在此版本";
                    }
                    else
                    {
                        Settle(item, BatchItemAction.Checkout);
                    }
                }
            }

            plan.Items.Add(item);
        }

        // -------------------------------------------------------------- submodules

        private static async Task PlanSubmodulesAsync(
            BatchPlan plan,
            BatchRequest request,
            RepositorySnapshot repo,
            BatchTarget target,
            bool recursive,
            IBatchProbe probe,
            IBatchTreeReader treeReader,
            CancellationToken cancellationToken)
        {
            var selected = Select(repo, request, recursive);

            foreach (var (sub, pattern) in selected)
            {
                var repoPath = BatchRequest.Normalize(repo.Path);
                var container = BatchRequest.CombinePath(repoPath, sub.ParentChain);

                var item = new BatchPlanItem
                {
                    RepoPath = repoPath,
                    RepoName = repo.Name,
                    Kind = BatchItemKind.Submodule,
                    SubmoduleName = sub.Name,
                    SubmodulePath = BatchRequest.Normalize(sub.Path),
                    TargetUrl = sub.Url,
                    ParentChain = BatchRequest.Normalize(sub.ParentChain),
                    Depth = sub.Depth,
                    ContainerPath = container,
                    CurrentSha = sub.CurrentSha,
                };
                var effectiveTarget = target;
                var rev = ResolveSubmoduleRev(request, repo, sub, pattern, target);

                if (request.PerTargetVersions)
                {
                    rev = PerTargetRev(request, repo, sub, pattern) ?? string.Empty;
                    effectiveTarget = rev == BatchRequest.LatestSentinel
                        ? BatchTarget.Latest
                        : BatchTarget.SpecifiedRevision;

                    // 不填：保持父仓库所选版本里记录的锁定版本。
                    if (rev.Length == 0)
                    {
                        item.TargetSha = sub.CurrentSha;
                        item.Status = BatchItemStatus.NoChange;
                        item.Action = BatchItemAction.None;
                        item.Reason = "跟随父级锁定值";
                        plan.Items.Add(item);
                        continue;
                    }
                }
                item.TargetRev = rev ?? string.Empty;

                if (string.IsNullOrWhiteSpace(rev))
                {
                    item.Status = BatchItemStatus.Unresolved;
                    item.Reason = "未指定版本";
                    plan.Items.Add(item);
                    continue;
                }

                var refs = await SafeListAsync(probe, sub.Url, cancellationToken).ConfigureAwait(false);
                var sha = effectiveTarget == BatchTarget.Latest
                    ? ResolveLatest(refs, sub.Branch)
                    : ResolveRevision(refs, rev);

                if (sha == null)
                {
                    item.Status = BatchItemStatus.Unresolved;
                    item.Reason = effectiveTarget == BatchTarget.Latest
                        ? "无法解析远端分支"
                        : "该远端不存在此版本";
                    plan.Items.Add(item);
                    continue;
                }

                item.TargetSha = sha;
                Settle(item, request.CheckoutMode == BatchCheckoutMode.Checkout
                    ? BatchItemAction.Checkout
                    : BatchItemAction.Update);
                plan.Items.Add(item);
            }

            // Recursion must also cover descendants that exist only at the TARGET revision:
            // updating a submodule can bring in nested submodules its recorded commit never had.
            if (recursive && treeReader != null)
                await ExpandTargetDescendantsAsync(plan, request, repo, target, treeReader, probe, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Walks the nested submodules recorded at each planned item's TARGET commit and
        /// adds any that the snapshot (built from the recorded commit) did not know about.
        /// </summary>
        private static async Task ExpandTargetDescendantsAsync(
            BatchPlan plan,
            BatchRequest request,
            RepositorySnapshot repo,
            BatchTarget target,
            IBatchTreeReader treeReader,
            IBatchProbe probe,
            CancellationToken cancellationToken)
        {
            var repoPath = BatchRequest.Normalize(repo.Path);
            var planned = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var queue = new Queue<BatchPlanItem>();

            foreach (var item in plan.Items)
            {
                if (item.Kind != BatchItemKind.Submodule)
                    continue;
                if (!string.Equals(item.RepoPath, repoPath, StringComparison.OrdinalIgnoreCase))
                    continue;

                planned.Add(BatchRequest.Normalize(item.SubmodulePath));
                if (!string.IsNullOrEmpty(item.TargetSha))
                    queue.Enqueue(item);
            }

            while (queue.Count > 0)
            {
                var parent = queue.Dequeue();

                // The URL comes from the snapshot entry for that path.
                SubmoduleRef source = null;
                foreach (var candidate in repo.Submodules)
                {
                    if (string.Equals(
                            BatchRequest.Normalize(candidate.Path),
                            BatchRequest.Normalize(parent.SubmodulePath),
                            StringComparison.OrdinalIgnoreCase))
                    {
                        source = candidate;
                        break;
                    }
                }

                if (source == null || string.IsNullOrEmpty(source.Url))
                    continue;

                RevisionTree tree;
                try
                {
                    tree = await treeReader.ReadTreeAsync(source.Url, parent.TargetSha, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    continue;
                }

                if (tree == null || tree.IsEmpty)
                    continue;

                var container = BatchRequest.CombinePath(repoPath, parent.SubmodulePath);

                foreach (var child in tree.Submodules)
                {
                    var fullPath = BatchRequest.CombinePath(parent.SubmodulePath, child.Path);
                    if (!planned.Add(BatchRequest.Normalize(fullPath)))
                        continue;

                    var reference = new SubmoduleRef
                    {
                        Name = child.Name,
                        Path = fullPath,
                        ParentChain = BatchRequest.Normalize(parent.SubmodulePath),
                        Url = child.Url,
                        Branch = child.Branch,
                        Depth = parent.Depth + 1,
                    };

                    var item = new BatchPlanItem
                    {
                        RepoPath = repoPath,
                        RepoName = repo.Name,
                        Kind = BatchItemKind.Submodule,
                        SubmoduleName = child.Name,
                        SubmodulePath = BatchRequest.Normalize(fullPath),
                        ParentChain = reference.ParentChain,
                        Depth = reference.Depth,
                        ContainerPath = container,
                        CurrentSha = child.CurrentSha,
                        TargetUrl = child.Url,
                    };

                    var effectiveTarget = target;
                    var rev = ResolveSubmoduleRev(request, repo, reference, child.Name, target);

                    if (request.PerTargetVersions)
                    {
                        rev = PerTargetRev(request, repo, reference, child.Name) ?? string.Empty;
                        effectiveTarget = rev == BatchRequest.LatestSentinel
                            ? BatchTarget.Latest
                            : BatchTarget.SpecifiedRevision;

                        if (rev.Length == 0)
                        {
                            item.TargetSha = child.CurrentSha;
                            item.Status = BatchItemStatus.NoChange;
                            item.Action = BatchItemAction.None;
                            item.Reason = "跟随父级锁定值";
                            plan.Items.Add(item);
                            queue.Enqueue(item);
                            continue;
                        }
                    }
                    item.TargetRev = rev ?? string.Empty;

                    if (string.IsNullOrWhiteSpace(rev))
                    {
                        if (target == BatchTarget.SpecifiedRevision)
                        {
                            // A nested layer that only exists at the target revision and has
                            // no revision of its own just keeps the SHA that revision records.
                            // Leaving it unmoved is correct; calling it unresolvable would
                            // block a perfectly well-defined run.
                            item.TargetSha = child.CurrentSha;
                            item.Status = BatchItemStatus.NoChange;
                            item.Action = BatchItemAction.None;
                            item.Reason = "跟随父级锁定值";
                            plan.Items.Add(item);
                            queue.Enqueue(item);
                            continue;
                        }

                        item.Status = BatchItemStatus.Unresolved;
                        item.Reason = "未指定版本";
                        plan.Items.Add(item);
                        continue;
                    }

                    var refs = await SafeListAsync(probe, child.Url, cancellationToken).ConfigureAwait(false);
                    var sha = effectiveTarget == BatchTarget.Latest
                        ? ResolveLatest(refs, child.Branch)
                        : ResolveRevision(refs, rev);

                    if (sha == null)
                    {
                        item.Status = BatchItemStatus.Unresolved;
                        item.Reason = effectiveTarget == BatchTarget.Latest ? "无法解析远端分支" : "该远端不存在此版本";
                        plan.Items.Add(item);
                        continue;
                    }

                    if (string.Equals(sha, child.CurrentSha, StringComparison.OrdinalIgnoreCase))
                    {
                        // The nested layer only appears after the parent moves; it still needs
                        // a gitlink, so treat the recorded SHA as the target.
                        item.TargetSha = sha;
                        item.Status = BatchItemStatus.Ready;
                        item.Action = request.CheckoutMode == BatchCheckoutMode.Checkout
                            ? BatchItemAction.Checkout
                            : BatchItemAction.Update;
                    }
                    else
                    {
                        item.TargetSha = sha;
                        Settle(item, request.CheckoutMode == BatchCheckoutMode.Checkout
                            ? BatchItemAction.Checkout
                            : BatchItemAction.Update);
                    }

                    plan.Items.Add(item);
                    queue.Enqueue(item);
                }
            }
        }

        /// <summary>
        /// Picks the submodules a request targets. Name matching is cross-repository
        /// by construction; recursion adds every descendant of a matched root, so
        /// selecting "SoftPlat" recursively also covers "SoftPlat/lib".
        /// </summary>
        private static List<(SubmoduleRef Sub, string Pattern)> Select(
            RepositorySnapshot repo,
            BatchRequest request,
            bool recursive)
        {
            var roots = new List<(SubmoduleRef Sub, string Pattern)>();
            foreach (var sub in repo.Submodules)
            {
                var pattern = MatchPattern(sub.Name, request.SubmoduleNames, request.NameMatch);
                if (pattern != null)
                    roots.Add((sub, pattern));
            }

            if (!recursive)
                return roots;

            var result = new List<(SubmoduleRef, string)>(roots);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (root, _) in roots)
                seen.Add(BatchRequest.Normalize(root.Path));

            foreach (var (root, pattern) in roots)
            {
                var prefix = BatchRequest.Normalize(root.Path) + "/";
                foreach (var sub in repo.Submodules)
                {
                    var path = BatchRequest.Normalize(sub.Path);
                    if (seen.Contains(path))
                        continue;

                    var chain = BatchRequest.Normalize(sub.ParentChain);
                    if (chain == BatchRequest.Normalize(root.Path) ||
                        chain.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                    {
                        seen.Add(path);
                        result.Add((sub, pattern));
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// The per-target intent of the scope-based model. Null when that model is not in use.
        /// </summary>
        private static string PerTargetRev(BatchRequest request, RepositorySnapshot repo, SubmoduleRef sub, string matchedPattern)
        {
            if (!request.PerTargetVersions)
                return null;

            var key = BatchRequest.IdentityKey(repo.Path, sub.Path);
            if (Lookup(request.VersionByPath, key) is { Length: > 0 } byPath)
                return byPath;

            if (Lookup(request.VersionByName, sub.Name) is { Length: > 0 } byName)
                return byName;

            if (Lookup(request.VersionByName, matchedPattern) is { Length: > 0 } byPattern)
                return byPattern;

            // Nothing chosen for this target: keep what the parent's revision records.
            return string.Empty;
        }

        private static string ResolveSubmoduleRev(
            BatchRequest request,
            RepositorySnapshot repo,
            SubmoduleRef sub,
            string matchedPattern,
            BatchTarget target)
        {
            if (target == BatchTarget.Latest)
                return string.IsNullOrEmpty(sub.Branch) ? "HEAD" : sub.Branch;

            var key = BatchRequest.IdentityKey(repo.Path, sub.Path);
            if (Lookup(request.VersionByPath, key) is { Length: > 0 } byPath)
                return byPath;

            if (Lookup(request.VersionByName, sub.Name) is { Length: > 0 } byName)
                return byName;

            // The user may have typed an alias whose casing differs from the real
            // .gitmodules name (e.g. "softplan" vs "SoftPlat").
            if (Lookup(request.VersionByName, matchedPattern) is { Length: > 0 } byPattern)
                return byPattern;

            return string.Empty;
        }

        // --------------------------------------------------------------- resolution

        private static void Settle(BatchPlanItem item, BatchItemAction action)
        {
            if (string.Equals(item.TargetSha, item.CurrentSha, StringComparison.OrdinalIgnoreCase))
            {
                item.Status = BatchItemStatus.NoChange;
                item.Action = BatchItemAction.None;
                item.Reason = "目标与当前相同";
            }
            else
            {
                item.Status = BatchItemStatus.Ready;
                item.Action = action;
            }
        }

        private static string ResolveLatest(IReadOnlyList<RemoteRef> refs, string branch)
        {
            if (refs == null || refs.Count == 0)
                return null;

            if (!string.IsNullOrEmpty(branch))
            {
                foreach (var r in refs)
                    if (r.Name == "refs/heads/" + branch)
                        return r.Sha;

                foreach (var r in refs)
                    if (r.IsHead && string.Equals(r.ShortName, branch, StringComparison.Ordinal))
                        return r.Sha;
            }

            foreach (var r in refs)
                if (r.Name == "HEAD")
                    return r.Sha;

            foreach (var r in refs)
                if (r.IsHead)
                    return r.Sha;

            return null;
        }

        private static string ResolveRevision(IReadOnlyList<RemoteRef> refs, string rev)
        {
            if (string.IsNullOrWhiteSpace(rev))
                return null;

            // A raw SHA cannot be verified through ls-remote; accept it verbatim.
            if (REG_SHA().IsMatch(rev))
                return rev;

            if (refs == null)
                return null;

            foreach (var r in refs)
                if (r.Name == "refs/heads/" + rev)
                    return r.Sha;

            // Prefer the dereferenced (commit) form of an annotated tag, because a
            // gitlink must point at a commit, not at the tag object.
            foreach (var r in refs)
                if (r.Name == "refs/tags/" + rev + "^{}")
                    return r.Sha;

            foreach (var r in refs)
                if (r.Name == "refs/tags/" + rev)
                    return r.Sha;

            foreach (var r in refs)
                if (string.Equals(r.ShortName, rev, StringComparison.Ordinal))
                    return r.Sha;

            return null;
        }

        private static async Task<IReadOnlyList<RemoteRef>> SafeListAsync(
            IBatchProbe probe,
            string url,
            CancellationToken cancellationToken)
        {
            if (probe == null || string.IsNullOrWhiteSpace(url))
                return [];

            try
            {
                return await probe.ListRemoteRefsAsync(url, cancellationToken).ConfigureAwait(false) ?? [];
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return [];
            }
        }

        // ----------------------------------------------------------------- matching

        private static string MatchPattern(string name, IReadOnlyList<string> patterns, BatchNameMatch mode)
        {
            if (string.IsNullOrEmpty(name) || patterns == null)
                return null;

            foreach (var pattern in patterns)
            {
                if (string.IsNullOrWhiteSpace(pattern))
                    continue;

                var hit = mode switch
                {
                    BatchNameMatch.Exact => name == pattern,
                    BatchNameMatch.Contains => name.Contains(pattern, StringComparison.OrdinalIgnoreCase),
                    BatchNameMatch.Regex => SafeRegexMatch(name, pattern),
                    _ => string.Equals(name, pattern, StringComparison.OrdinalIgnoreCase),
                };

                if (hit)
                    return pattern;
            }

            return null;
        }

        private static bool SafeRegexMatch(string name, string pattern)
        {
            try
            {
                return Regex.IsMatch(name, pattern, RegexOptions.IgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private static string Lookup(Dictionary<string, string> map, string key)
        {
            if (map == null || string.IsNullOrEmpty(key))
                return null;
            return map.TryGetValue(key, out var value) ? value : null;
        }

        [GeneratedRegex("^[0-9a-fA-F]{7,40}$")]
        private static partial Regex REG_SHA();
    }
}
