using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>How a direct (no-clone) run is allowed to touch the remotes.</summary>
    public sealed class BatchDirectOptions
    {
        /// <summary>
        /// When true nothing is pushed: the commits are built and reported so they can be
        /// reviewed first. Direct runs mutate the remotes, so this defaults to true.
        /// </summary>
        public bool DryRun { get; set; } = true;

        public string CommitMessage { get; set; } = "batch: update submodules";

        public string AuthorName { get; set; } = "SourceGit Batch";

        public string AuthorEmail { get; set; } = "batch@sourcegit.local";
    }

    /// <summary>One commit the direct executor built for a container.</summary>
    public sealed class BatchDirectCommit
    {
        /// <summary>Container key: the repository URL, or "url/nested/path".</summary>
        public string ContainerPath { get; set; } = string.Empty;

        public string Url { get; set; } = string.Empty;

        public string Branch { get; set; } = string.Empty;

        public string BaseSha { get; set; } = string.Empty;

        public string NewSha { get; set; } = string.Empty;

        public int Depth { get; set; }

        /// <summary>"path -&gt; sha" for every gitlink this commit moves.</summary>
        public List<string> Updated { get; } = [];

        public bool Pushed { get; set; }

        public string Error { get; set; } = string.Empty;

        public bool Ok => string.IsNullOrEmpty(Error);
    }

    public sealed class BatchDirectOutcome
    {
        public List<BatchDirectCommit> Commits { get; } = [];

        public List<string> Failures { get; } = [];

        public int PushedCount => Commits.Count(c => c.Pushed);

        public bool Ok => Failures.Count == 0;
    }

    /// <summary>
    /// Builds the same <see cref="RepositorySnapshot"/> the planner consumes, but from a
    /// remote URL instead of a working clone: refs come from `ls-remote` and the tree from
    /// the bare object cache. This is what makes direct mode reuse the whole planner.
    /// </summary>
    public sealed class BatchDirectSnapshotBuilder
    {
        public BatchDirectSnapshotBuilder(IBatchGitRunner git, IBatchTreeReader treeReader, IBatchProbe probe)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
            _treeReader = treeReader ?? throw new ArgumentNullException(nameof(treeReader));
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }

        /// <summary>Returns null when the branch cannot be resolved on that remote.</summary>
        public async Task<RepositorySnapshot> BuildAsync(
            string url,
            string branch,
            bool recursive,
            CancellationToken cancellationToken = default)
        {
            var normalized = BatchRequest.Normalize(url);
            if (normalized.Length == 0)
                return null;

            IReadOnlyList<RemoteRef> refs;
            try
            {
                refs = await _probe.ListRemoteRefsAsync(normalized, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }

            var effective = string.IsNullOrWhiteSpace(branch) ? "HEAD" : branch.Trim();
            var headSha = ResolveBranch(refs, ref effective);
            if (string.IsNullOrEmpty(headSha))
                return null;

            var snapshot = new RepositorySnapshot
            {
                Path = normalized,
                Name = BatchRemoteDiscovery.LastSegment(normalized),
                CurrentBranch = effective == "HEAD" ? string.Empty : effective,
                HeadSha = headSha,
                UpstreamUrl = normalized,
                UpstreamBranch = effective == "HEAD" ? string.Empty : effective,
                IsDirty = false,
            };

            foreach (var r in refs)
            {
                snapshot.LocalRefs.Add(new RemoteRef { Name = r.Name, Sha = r.Sha });
                if (r.IsTag && !r.Name.EndsWith("^{}", StringComparison.Ordinal))
                    snapshot.Tags.Add(new TagRef { Name = r.ShortName });
            }

            RevisionTree tree;
            try
            {
                tree = await _treeReader.ReadTreeAsync(normalized, headSha, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return snapshot;
            }

            if (tree == null || tree.IsEmpty)
                return snapshot;

            foreach (var child in tree.Submodules)
            {
                snapshot.Submodules.Add(new SubmoduleRef
                {
                    Name = child.Name,
                    Path = child.Path,
                    ParentChain = string.Empty,
                    Url = child.Url,
                    Branch = child.Branch ?? string.Empty,
                    Depth = 1,
                    CurrentSha = child.CurrentSha,
                    IsInitialized = false,
                });

                if (recursive)
                    await ExpandAsync(snapshot, child.Path, child.Url, child.CurrentSha, 1, cancellationToken).ConfigureAwait(false);
            }

            return snapshot;
        }

        private async Task ExpandAsync(
            RepositorySnapshot snapshot,
            string parentPath,
            string parentUrl,
            string parentSha,
            int depth,
            CancellationToken cancellationToken)
        {
            if (depth > MaxDepth || string.IsNullOrEmpty(parentUrl) || string.IsNullOrEmpty(parentSha))
                return;

            RevisionTree tree;
            try
            {
                tree = await _treeReader.ReadTreeAsync(parentUrl, parentSha, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return;
            }

            if (tree == null || tree.IsEmpty)
                return;

            foreach (var child in tree.Submodules)
            {
                var full = BatchRequest.CombinePath(parentPath, child.Path);
                snapshot.Submodules.Add(new SubmoduleRef
                {
                    Name = child.Name,
                    Path = full,
                    ParentChain = parentPath,
                    Url = child.Url,
                    Branch = child.Branch ?? string.Empty,
                    Depth = depth + 1,
                    CurrentSha = child.CurrentSha,
                    IsInitialized = false,
                });

                await ExpandAsync(snapshot, full, child.Url, child.CurrentSha, depth + 1, cancellationToken).ConfigureAwait(false);
            }
        }

        private static string ResolveBranch(IReadOnlyList<RemoteRef> refs, ref string branch)
        {
            foreach (var r in refs)
            {
                if (r.IsHead && string.Equals(r.ShortName, branch, StringComparison.OrdinalIgnoreCase))
                    return r.Sha;
            }

            foreach (var r in refs)
            {
                if (string.Equals(r.Name, "HEAD", StringComparison.OrdinalIgnoreCase))
                    return r.Sha;
            }

            foreach (var r in refs)
            {
                if (r.IsHead)
                {
                    branch = r.ShortName;
                    return r.Sha;
                }
            }

            return null;
        }

        private readonly IBatchGitRunner _git;
        private readonly IBatchTreeReader _treeReader;
        private readonly IBatchProbe _probe;

        private const int MaxDepth = 8;
    }

    /// <summary>
    /// Applies a plan straight on the remotes, without ever creating a working copy.
    ///
    /// Each container (a top-level repository, or a nested submodule that needs its own
    /// commit) is materialised in a bare cache, its gitlinks are rewritten with
    /// read-tree / update-index / write-tree / commit-tree, and the result is pushed.
    /// Commits are built and pushed deepest-first so a parent never references a commit
    /// its child remote does not have yet.
    /// </summary>
    public sealed class BatchDirectExecutor
    {
        public BatchDirectExecutor(IBatchGitRunner git, BatchObjectCache cache, IBatchProbe probe)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
            _cache = cache ?? throw new ArgumentNullException(nameof(cache));
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }

        public async Task<BatchDirectOutcome> ExecuteAsync(
            BatchRequest request,
            BatchPlan plan,
            IReadOnlyList<RepositorySnapshot> snapshots,
            BatchDirectOptions options,
            CancellationToken cancellationToken = default)
        {
            var outcome = new BatchDirectOutcome();
            if (plan == null || !plan.CanExecute)
                return outcome;

            var containers = BuildContainerMap(snapshots);
            var newCommits = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            var ordered = plan.CommitContainers
                .Select(BatchRequest.Normalize)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderByDescending(k => containers.TryGetValue(k, out var known) ? known.Depth : DepthOf(k))
                .ToList();

            foreach (var key in ordered)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var record = new BatchDirectCommit { ContainerPath = key };

                if (!containers.TryGetValue(key, out var info))
                {
                    record.Error = "无法定位该容器的远端地址";
                    outcome.Commits.Add(record);
                    outcome.Failures.Add($"{key}: {record.Error}");
                    continue;
                }

                record.Url = info.Url;
                record.Branch = info.Branch;
                record.Depth = info.Depth;

                // The gitlinks this container records that have to change. An item counts
                // even when the plan called it a no-change, if the nested layer it points at
                // received a commit of its own — the parent must record THAT commit.
                var updates = new List<(string Path, string Sha)>();
                foreach (var item in plan.Items)
                {
                    if (!string.Equals(BatchRequest.Normalize(item.ContainerPath), key, StringComparison.OrdinalIgnoreCase))
                        continue;

                    var childKey = BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath);
                    var built = newCommits.TryGetValue(childKey, out var made) ? made : null;
                    if (!item.ChangesGitlink && built == null)
                        continue;

                    var path = RelativeToContainer(item);
                    if (path.Length == 0)
                        continue;

                    var sha = built ?? item.TargetSha;
                    if (string.IsNullOrEmpty(sha))
                        continue;

                    updates.Add((path, sha));
                    record.Updated.Add($"{path} -> {Sha(sha)}");
                }

                if (updates.Count == 0)
                    continue;

                var baseSha = await ResolveBaseAsync(request, plan, info, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(baseSha))
                {
                    record.Error = "无法确定要基于哪个提交";
                    outcome.Commits.Add(record);
                    outcome.Failures.Add($"{key}: {record.Error}");
                    continue;
                }

                record.BaseSha = baseSha;

                // A nested container has no configured branch, so work out which branch to
                // push to from the commit we actually built on.
                if (record.Depth > 0 && string.IsNullOrEmpty(record.Branch))
                    record.Branch = await ResolveNestedBranchAsync(info, baseSha, cancellationToken).ConfigureAwait(false);

                var error = await BuildCommitAsync(record, updates, options, cancellationToken).ConfigureAwait(false);
                if (error != null)
                {
                    record.Error = error;
                    outcome.Commits.Add(record);
                    outcome.Failures.Add($"{key}: {error}");
                    continue;
                }

                newCommits[key] = record.NewSha;

                if (!options.DryRun)
                {
                    var pushError = await PushAsync(record, cancellationToken).ConfigureAwait(false);
                    if (pushError != null)
                    {
                        record.Error = pushError;
                        outcome.Failures.Add($"{key}: {pushError}");
                    }
                }

                outcome.Commits.Add(record);
            }

            return outcome;
        }

        private async Task<string> BuildCommitAsync(
            BatchDirectCommit record,
            List<(string Path, string Sha)> updates,
            BatchDirectOptions options,
            CancellationToken cancellationToken)
        {
            var dir = await _cache.EnsureAsync(record.Url, record.BaseSha, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(dir))
                return "无法把基础提交取到本地缓存";

            var readTree = await _git.RunAsync(dir, $"read-tree {GitArgs.Q(record.BaseSha)}", cancellationToken).ConfigureAwait(false);
            if (!readTree.Ok)
                return $"read-tree 失败：{readTree.Error}";

            foreach (var (path, sha) in updates)
            {
                var spec = $"160000,{sha},{path}";
                var update = await _git.RunAsync(dir, $"update-index --add --cacheinfo {GitArgs.Q(spec)}", cancellationToken).ConfigureAwait(false);
                if (!update.Ok)
                    return $"更新 gitlink「{path}」失败：{update.Error}";
            }

            var writeTree = await _git.RunAsync(dir, "write-tree", cancellationToken).ConfigureAwait(false);
            if (!writeTree.Ok)
                return $"write-tree 失败：{writeTree.Error}";

            var tree = writeTree.StdOut.Trim();
            if (tree.Length == 0)
                return "write-tree 没有返回 tree";

            var args = $"-c user.name={GitArgs.Q(options.AuthorName)} -c user.email={GitArgs.Q(options.AuthorEmail)} " +
                       $"commit-tree {GitArgs.Q(tree)} -p {GitArgs.Q(record.BaseSha)} -m {GitArgs.Q(options.CommitMessage)}";

            var commitTree = await _git.RunAsync(dir, args, cancellationToken).ConfigureAwait(false);
            if (!commitTree.Ok)
                return $"commit-tree 失败：{commitTree.Error}";

            var commit = commitTree.StdOut.Trim();
            if (commit.Length < 40)
                return "commit-tree 没有返回提交";

            record.NewSha = commit;
            return null;
        }

        private async Task<string> PushAsync(BatchDirectCommit record, CancellationToken cancellationToken)
        {
            var dir = await _cache.EnsureAsync(record.Url, record.BaseSha, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrEmpty(dir))
                return "推送前找不到本地缓存";

            if (string.IsNullOrEmpty(record.Branch))
                return "该容器没有可推送的分支（无法安全推送）";

            var refspec = $"{record.NewSha}:refs/heads/{record.Branch}";
            var rs = await _git.RunAsync(dir, $"push {GitArgs.Q(record.Url)} {GitArgs.Q(refspec)}", cancellationToken).ConfigureAwait(false);
            if (!rs.Ok)
                return $"推送失败：{rs.Error}";

            record.Pushed = true;
            return null;
        }

        private async Task<string> ResolveBaseAsync(
            BatchRequest request,
            BatchPlan plan,
            ContainerInfo info,
            CancellationToken cancellationToken)
        {
            // A container that is itself moving to a target revision has to be built ON that
            // revision, otherwise the commit handed to its parent would not contain the
            // revision that was asked for. (The local executor had exactly this bug.)
            string target = null;

            foreach (var item in plan.Items)
            {
                if (item.Status != BatchItemStatus.Ready || string.IsNullOrEmpty(item.TargetSha))
                    continue;

                if (info.Depth == 0)
                {
                    if (item.IsParent &&
                        string.Equals(BatchRequest.Normalize(item.RepoPath), info.Key, StringComparison.OrdinalIgnoreCase))
                        target = item.TargetSha;
                }
                else
                {
                    var key = BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath);
                    if (string.Equals(key, info.Key, StringComparison.OrdinalIgnoreCase))
                        target = item.TargetSha;
                }
            }

            if (!string.IsNullOrEmpty(target))
            {
                var available = await _cache.EnsureAsync(info.Url, target, cancellationToken).ConfigureAwait(false);
                if (!string.IsNullOrEmpty(available))
                    return target;
            }

            return info.BaseSha;
        }

        private Dictionary<string, ContainerInfo> BuildContainerMap(IReadOnlyList<RepositorySnapshot> snapshots)
        {
            var map = new Dictionary<string, ContainerInfo>(StringComparer.OrdinalIgnoreCase);
            if (snapshots == null)
                return map;

            foreach (var snapshot in snapshots)
            {
                var key = BatchRequest.Normalize(snapshot.Path);
                map[key] = new ContainerInfo
                {
                    Key = key,
                    Url = string.IsNullOrEmpty(snapshot.UpstreamUrl) ? key : snapshot.UpstreamUrl,
                    BaseSha = snapshot.HeadSha,
                    Branch = snapshot.UpstreamBranch,
                    Depth = 0,
                };

                foreach (var sub in snapshot.Submodules)
                {
                    var subKey = BatchRequest.CombinePath(key, sub.Path);
                    map[subKey] = new ContainerInfo
                    {
                        Key = subKey,
                        Url = sub.Url,
                        BaseSha = sub.CurrentSha,
                        Branch = sub.Branch ?? string.Empty,
                        Depth = sub.Depth,
                    };
                }
            }

            return map;
        }

        /// <summary>
        /// Where an item's gitlink lives, relative to the container that records it.
        ///
        /// <see cref="BatchPlanItem.SubmodulePath"/> is relative to the top-level repository
        /// while <see cref="BatchPlanItem.ContainerPath"/> is not, so the container part has
        /// to come off via the parent chain — comparing the two directly would be a
        /// coordinate-system mismatch.
        /// </summary>
        internal static string RelativeToContainer(BatchPlanItem item)
        {
            var path = BatchRequest.Normalize(item.SubmodulePath);
            var chain = BatchRequest.Normalize(item.ParentChain);
            if (chain.Length == 0)
                return path;

            var prefix = chain + "/";
            if (path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                return path.Substring(prefix.Length);

            return path;
        }

        private async Task<string> ResolveNestedBranchAsync(ContainerInfo info, string sha, CancellationToken cancellationToken)
        {
            try
            {
                var refs = await _probe.ListRemoteRefsAsync(info.Url, cancellationToken).ConfigureAwait(false);

                // The branch that currently holds the commit we built on.
                var bySha = PickBranch(refs, sha, null);
                if (!string.IsNullOrEmpty(bySha))
                    return bySha;

                // Otherwise only accept an unambiguous answer.
                var heads = refs.Where(r => r.IsHead).ToList();
                if (heads.Count == 1)
                    return heads[0].ShortName;

                foreach (var r in refs)
                {
                    if (string.Equals(r.Name, "HEAD", StringComparison.OrdinalIgnoreCase))
                        return PickBranch(refs, r.Sha, null);
                }

                return string.Empty;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return string.Empty;
            }
        }

        /// <summary>
        /// Depth of a container key: 0 for a top-level URL, otherwise the number of path
        /// segments after the URL.
        /// </summary>
        internal static int DepthOf(string containerKey)
        {
            var key = BatchRequest.Normalize(containerKey);
            var schemeEnd = key.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
                return 0;

            var rest = key.Substring(schemeEnd + 3);
            var firstSlash = rest.IndexOf('/');
            if (firstSlash < 0)
                return 0;

            var path = rest.Substring(firstSlash + 1).Trim('/');
            if (path.Length == 0)
                return 0;

            var segments = path.Split('/');
            // Drop the repository itself (the last segment); what remains is nesting depth.
            return segments.Length <= 1 ? 0 : segments.Length - 1;
        }

        /// <summary>Fills in the branch a nested container should be pushed to.</summary>
        internal static string PickBranch(IReadOnlyList<RemoteRef> refs, string baseSha, string preferred)
        {
            if (!string.IsNullOrEmpty(preferred))
            {
                foreach (var r in refs)
                {
                    if (r.IsHead && string.Equals(r.ShortName, preferred, StringComparison.OrdinalIgnoreCase))
                        return r.ShortName;
                }
            }

            foreach (var r in refs)
            {
                if (r.IsHead && string.Equals(r.Sha, baseSha, StringComparison.OrdinalIgnoreCase))
                    return r.ShortName;
            }

            return string.Empty;
        }

        /// <summary>Resolves the branches nested containers are pushed to, before any push.</summary>
        public async Task PrepareBranchesAsync(BatchDirectOutcome outcome, CancellationToken cancellationToken = default)
        {
            foreach (var commit in outcome.Commits)
            {
                if (commit.Depth == 0 || !string.IsNullOrEmpty(commit.Branch) || !string.IsNullOrEmpty(commit.Error))
                    continue;

                try
                {
                    var refs = await _probe.ListRemoteRefsAsync(commit.Url, cancellationToken).ConfigureAwait(false);
                    commit.Branch = PickBranch(refs, commit.BaseSha, null);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    commit.Branch = string.Empty;
                }
            }
        }

        private static string Sha(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        private sealed class ContainerInfo
        {
            public string Key { get; set; } = string.Empty;
            public string Url { get; set; } = string.Empty;
            public string BaseSha { get; set; } = string.Empty;
            public string Branch { get; set; } = string.Empty;
            public int Depth { get; set; }
        }

        private readonly IBatchGitRunner _git;
        private readonly BatchObjectCache _cache;
        private readonly IBatchProbe _probe;
    }
}
