using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>
    /// Builds a <see cref="RepositorySnapshot"/> from a real working clone.
    ///
    /// This is the bridge between SourceGit's repository model and the batch planner.
    /// Its important job is flattening: nested submodules become their own entries with
    /// a Depth and a ParentChain, which the recursive operations rely on.
    ///
    /// Nested discovery goes through <see cref="IBatchTreeReader"/> rather than
    /// `git submodule status --recursive`, because the latter cannot see a nested layer
    /// while the intermediate submodule is un-initialised.
    /// </summary>
    public sealed class BatchSnapshotBuilder
    {
        public BatchSnapshotBuilder(IBatchGitRunner git, IBatchTreeReader treeReader = null)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
            _treeReader = treeReader;
            _cache = treeReader as BatchObjectCache;
        }

        public async Task<RepositorySnapshot> BuildAsync(string repoPath, bool recursive, CancellationToken cancellationToken = default)
        {
            var snapshot = new RepositorySnapshot
            {
                Path = Normalize(repoPath),
                Name = Path.GetFileName(repoPath.TrimEnd('/', '\\')),
                HeadSha = await OutAsync(repoPath, "rev-parse HEAD", cancellationToken).ConfigureAwait(false) ?? string.Empty,
                CurrentBranch = await OutAsync(repoPath, "symbolic-ref --short HEAD", cancellationToken).ConfigureAwait(false) ?? string.Empty,
                UpstreamUrl = await OutAsync(repoPath, "config --get remote.origin.url", cancellationToken).ConfigureAwait(false) ?? string.Empty,
                UpstreamBranch = await UpstreamBranchAsync(repoPath, cancellationToken).ConfigureAwait(false),
            };
            var dirty = await _git.RunAsync(repoPath, "status --porcelain --ignore-submodules=all", cancellationToken).ConfigureAwait(false);
            snapshot.IsDirty = dirty.Ok && dirty.StdOut.Trim().Length > 0;

            // Tags drive tag auto-bumping; without them the wizard can never offer a tag.
            var tags = await _git.RunAsync(
                repoPath,
                "tag -l --format=%(refname:short)|%(creatordate:unix)",
                cancellationToken).ConfigureAwait(false);

            if (tags.Ok)
            {
                foreach (var raw in tags.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.TrimEnd('\r');
                    var parts = line.Split('|');
                    if (parts.Length < 1 || string.IsNullOrWhiteSpace(parts[0]))
                        continue;

                    long.TryParse(parts.Length > 1 ? parts[1].Trim() : "0", out var created);
                    snapshot.Tags.Add(new TagRef { Name = parts[0].Trim(), CreatedAtUnix = created });
                }
            }

            // Local refs back the specified-revision fallback when the remote lacks a ref.
            var refs = await _git.RunAsync(
                repoPath,
                "for-each-ref --format=%(objectname)%09%(refname) refs/heads refs/tags",
                cancellationToken).ConfigureAwait(false);

            if (refs.Ok)
            {
                foreach (var raw in refs.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.TrimEnd('\r');
                    var tab = line.IndexOf('\t');
                    if (tab <= 0)
                        continue;

                    var sha = line.Substring(0, tab).Trim();
                    var name = line.Substring(tab + 1).Trim();
                    if (name.Length == 0)
                        continue;

                    snapshot.LocalRefs.Add(new RemoteRef { Name = name, Sha = sha });
                }
            }

            // gitlinks recorded at HEAD
            var gitlinks = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var ls = await _git.RunAsync(repoPath, "ls-tree -r HEAD", cancellationToken).ConfigureAwait(false);
            if (ls.Ok)
            {
                foreach (var raw in ls.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.TrimEnd('\r');
                    if (!line.StartsWith("160000 commit ", StringComparison.Ordinal))
                        continue;
                    var tab = line.IndexOf('\t');
                    if (tab < 0)
                        continue;
                    gitlinks[line.Substring(tab + 1).Trim()] =
                        line.Substring("160000 commit ".Length, tab - "160000 commit ".Length).Trim();
                }
            }

            if (gitlinks.Count == 0)
            {
                return snapshot;
            }

            // .gitmodules committed at HEAD
            var gm = await _git.RunAsync(repoPath, "show HEAD:.gitmodules", cancellationToken).ConfigureAwait(false);
            var entries = gm.Ok ? BatchObjectCache.ParseGitmodules(gm.StdOut) : [];

            foreach (var entry in entries)
            {
                var path = string.IsNullOrEmpty(entry.Path) ? entry.Name : entry.Path;
                if (!gitlinks.TryGetValue(path, out var sha))
                    continue;

                var sub = new SubmoduleRef
                {
                    Name = entry.Name,
                    Path = path,
                    ParentChain = string.Empty,
                    Url = BatchObjectCache.ResolveUrl(snapshot.UpstreamUrl, entry.Url),
                    Branch = entry.Branch ?? string.Empty,
                    Depth = 1,
                    CurrentSha = sha,
                    IsInitialized = IsInitialized(repoPath, path),
                };

                snapshot.Submodules.Add(sub);

                if (recursive && _treeReader != null)
                {
                    await ExpandAsync(snapshot, sub, 1, cancellationToken).ConfigureAwait(false);
                }
            }

            return snapshot;
        }

        /// <summary>Recursively appends the descendants of an already-added submodule.</summary>
        private async Task ExpandAsync(RepositorySnapshot snapshot, SubmoduleRef parent, int depth, CancellationToken cancellationToken)
        {
            if (string.IsNullOrEmpty(parent.Url) || string.IsNullOrEmpty(parent.CurrentSha) || depth > MaxDepth)
                return;

            RevisionTree tree = null;

            // Prefer the local working copy when it already holds the commit: after a
            // batch run a nested layer's lock commit exists only locally until pushed,
            // so the remote cache could not resolve it yet.
            if (_cache != null && IsInitialized(snapshot.Path, parent.Path))
            {
                var dir = Path.Combine(
                    snapshot.Path.Replace('/', Path.DirectorySeparatorChar),
                    parent.Path.Replace('/', Path.DirectorySeparatorChar));

                var localUrl = await OutAsync(dir, "config --get remote.origin.url", cancellationToken).ConfigureAwait(false);
                tree = await _cache.ReadTreeFromAsync(
                    dir,
                    parent.CurrentSha,
                    string.IsNullOrEmpty(localUrl) ? parent.Url : localUrl,
                    cancellationToken).ConfigureAwait(false);
            }

            if ((tree == null || tree.IsEmpty) && _treeReader != null)
            {
                try
                {
                    tree = await _treeReader.ReadTreeAsync(parent.Url, parent.CurrentSha, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    return;
                }
            }

            if (tree == null || tree.IsEmpty)
                return;

            foreach (var child in tree.Submodules)
            {
                var fullPath = BatchRequest.CombinePath(parent.Path, child.Path);
                var sub = new SubmoduleRef
                {
                    Name = child.Name,
                    Path = fullPath,
                    ParentChain = parent.Path,
                    Url = child.Url,
                    Branch = child.Branch,
                    Depth = depth + 1,
                    CurrentSha = child.CurrentSha,
                    IsInitialized = IsInitialized(snapshot.Path, fullPath),
                };

                snapshot.Submodules.Add(sub);
                await ExpandAsync(snapshot, sub, depth + 1, cancellationToken).ConfigureAwait(false);
            }
        }

        private static bool IsInitialized(string repoPath, string relative)
        {
            var dir = Path.Combine(repoPath, relative.Replace('/', Path.DirectorySeparatorChar));
            return File.Exists(Path.Combine(dir, ".git")) || Directory.Exists(Path.Combine(dir, ".git"));
        }

        private async Task<string> UpstreamBranchAsync(string repoPath, CancellationToken cancellationToken)
        {
            // Prefer the configured upstream; fall back to the current branch name.
            var rs = await _git.RunAsync(repoPath, "rev-parse --abbrev-ref --symbolic-full-name @{u}", cancellationToken).ConfigureAwait(false);
            if (rs.Ok)
            {
                var text = rs.StdOut.Trim();
                var slash = text.IndexOf('/');
                if (slash >= 0 && slash + 1 < text.Length)
                    return text.Substring(slash + 1);
            }

            var branch = await OutAsync(repoPath, "symbolic-ref --short HEAD", cancellationToken).ConfigureAwait(false);
            return string.IsNullOrEmpty(branch) ? "HEAD" : branch;
        }

        private async Task<string> OutAsync(string dir, string args, CancellationToken cancellationToken)
        {
            var rs = await _git.RunAsync(dir, args, cancellationToken).ConfigureAwait(false);
            return rs.Ok ? rs.StdOut.Trim() : null;
        }

        private static string Normalize(string path) => (path ?? string.Empty).Replace('\\', '/').TrimEnd('/');

        private const int MaxDepth = 8;

        private readonly IBatchGitRunner _git;
        private readonly IBatchTreeReader _treeReader;
        private readonly BatchObjectCache _cache;
    }
}
