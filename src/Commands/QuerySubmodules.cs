using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;

namespace SourceGit.Commands
{
    public partial class QuerySubmodules : Command
    {
        [GeneratedRegex(@"^([U\-\+ ])([0-9a-f]+)\s(.*?)(\s\(.*\))?$")]
        private static partial Regex REG_FORMAT_STATUS();
        [GeneratedRegex(@"^\s?[\w\?]{1,4}\s+(.+)$")]
        private static partial Regex REG_FORMAT_DIRTY();
        [GeneratedRegex(@"^submodule\.(\S*)\.(\w+)=(.*)$")]
        private static partial Regex REG_FORMAT_MODULE_INFO();
        [GeneratedRegex(@"^(\d+)\s+([0-9a-f]+)\s+(\d+)\t(.+)$")]
        private static partial Regex REG_FORMAT_LSFILES();

        /// <summary>How deep nested submodules are read. Anything deeper is left for a later look.</summary>
        private const int MAX_DEPTH = 3;
        private const int MAX_PARALLEL_LOCAL_QUERIES = 8;
        private const int MAX_PARALLEL_REMOTE_QUERIES = 4;
        private static readonly TimeSpan RemoteRefCacheLifetime = TimeSpan.FromMinutes(10);
        private static readonly ConcurrentDictionary<string, Task<string>> OriginUrlCache = new(StringComparer.OrdinalIgnoreCase);

        private static readonly ConcurrentDictionary<
            string,
            (DateTimeOffset At, IReadOnlyList<Batch.RemoteRef> Refs)> RemoteRefCache = new(StringComparer.OrdinalIgnoreCase);

        public QuerySubmodules(string repo)
            : this(repo, string.Empty, 1)
        {
        }

        private QuerySubmodules(string repo, string parentPath, int depth)
        {
            _repo = repo;
            _parentPath = parentPath;
            _depth = depth;

            WorkingDirectory = repo;
            Context = repo;
            Args = "submodule status";
        }

        public async Task<List<Models.Submodule>> GetResultAsync()
        {
            var submodules = new List<Models.Submodule>();
            var rs = await ReadToEndAsync().ConfigureAwait(false);

            var lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            var map = new Dictionary<string, Models.Submodule>();
            var needCheckLocalChanges = false;
            foreach (var line in lines)
            {
                var match = REG_FORMAT_STATUS().Match(line);
                if (match.Success)
                {
                    var stat = match.Groups[1].Value;
                    var sha = match.Groups[2].Value;
                    var path = match.Groups[3].Value;

                    // `submodule status` prints what the working tree holds, and what the index
                    // records when there is no working tree at all. `ls-files -s` below settles
                    // the locked side, so this value is only trusted for a checked-out one.
                    var module = new Models.Submodule() { Path = path, SHA = sha };
                    switch (stat[0])
                    {
                        case '-':
                            module.Status = Models.SubmoduleStatus.NotInited;
                            break;
                        case '+':
                            module.Status = Models.SubmoduleStatus.RevisionChanged;
                            break;
                        case 'U':
                            module.Status = Models.SubmoduleStatus.Unmerged;
                            break;
                        default:
                            module.Status = Models.SubmoduleStatus.Normal;
                            needCheckLocalChanges = true;
                            break;
                    }

                    map.Add(path, module);
                    submodules.Add(module);
                }
            }

            if (submodules.Count > 0)
            {
                Args = "config --file .gitmodules --list";
                rs = await ReadToEndAsync().ConfigureAwait(false);
                if (rs.IsSuccess)
                {
                    var modules = new Dictionary<string, ModuleInfo>();
                    lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);

                    foreach (var line in lines)
                    {
                        var match = REG_FORMAT_MODULE_INFO().Match(line);
                        if (match.Success)
                        {
                            var name = match.Groups[1].Value;
                            var key = match.Groups[2].Value;
                            var val = match.Groups[3].Value;

                            if (!modules.TryGetValue(name, out var m))
                            {
                                // Find name alias.
                                foreach (var kv in modules)
                                {
                                    if (kv.Value.Path.Equals(name, StringComparison.Ordinal))
                                    {
                                        m = kv.Value;
                                        break;
                                    }
                                }

                                if (m == null)
                                {
                                    m = new ModuleInfo() { Name = name };
                                    modules.Add(name, m);
                                }
                            }

                            if (key.Equals("path", StringComparison.Ordinal))
                                m.Path = val;
                            else if (key.Equals("url", StringComparison.Ordinal))
                                m.URL = val;
                            else if (key.Equals("branch", StringComparison.Ordinal))
                                m.Branch = val;
                        }
                    }

                    foreach (var kv in modules)
                    {
                        if (map.TryGetValue(kv.Value.Path, out var m))
                        {
                            m.Name = kv.Value.Name;
                            m.URL = kv.Value.URL;
                            m.Branch = kv.Value.Branch;
                        }
                    }
                }

                await ReadLockedShasAsync(submodules, map).ConfigureAwait(false);
                await ResolveVersions(submodules).ConfigureAwait(false);

                // A submodule whose own repository is not on disk yet has no local tags, so its
                // locked commit is still a bare SHA. Its tags exist on its remote, and asking is
                // the only way to name it. Terminal prompts are disabled by the runner and a
                // deadline is imposed, because a tree that hangs is worse than one showing a SHA.
                await ResolveLockedVersionsRemotelyAsync(submodules).ConfigureAwait(false);
            }

            if (needCheckLocalChanges)
            {
                var builder = new StringBuilder();
                foreach (var kv in map)
                {
                    if (kv.Value.Status == Models.SubmoduleStatus.Normal)
                        builder.Append(kv.Key.Quoted()).Append(' ');
                }

                Args = $"--no-optional-locks status --porcelain -- {builder}";
                rs = await ReadToEndAsync().ConfigureAwait(false);
                if (!rs.IsSuccess)
                    return submodules;

                lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
                foreach (var line in lines)
                {
                    var match = REG_FORMAT_DIRTY().Match(line);
                    if (match.Success)
                    {
                        var path = match.Groups[1].Value;
                        if (map.TryGetValue(path, out var m))
                            m.Status = Models.SubmoduleStatus.Modified;
                    }
                }
            }

            // Turn every entry into the path the top-level repository sees, and remember who
            // owns whom so the tree can nest them. This happens BEFORE recursion, because the
            // child query is handed the parent's full path as its own prefix.
            var own = submodules.Count;
            var relatives = new List<string>(own);
            foreach (var m in submodules)
                relatives.Add(m.Path);

            for (var i = 0; i < own; i++)
            {
                var m = submodules[i];
                m.ParentPath = _parentPath;
                m.Depth = _depth;
                m.Path = _parentPath.Length == 0 ? relatives[i] : $"{_parentPath}/{relatives[i]}";
            }

            // Nested submodules. Their repositories are only readable once they exist on disk,
            // so an uninitialised layer is reported as one that cannot be expanded rather than
            // silently dropped.
            if (_depth < MAX_DEPTH)
            {
                var nested = new List<Models.Submodule>[own];
                await Parallel.ForEachAsync(
                    Enumerable.Range(0, own),
                    new ParallelOptions { MaxDegreeOfParallelism = MAX_PARALLEL_LOCAL_QUERIES },
                    async (i, _) =>
                {
                    var m = submodules[i];
                    var sub = System.IO.Path.Combine(_repo, relatives[i]);
                    var gitEntry = System.IO.Path.Combine(sub, ".git");
                    if (!Directory.Exists(sub) || (!Directory.Exists(gitEntry) && !File.Exists(gitEntry)))
                    {
                        m.CannotExpandReason = "未检出，无法展开它的下层";
                        nested[i] = [];
                        return;
                    }

                    var child = new QuerySubmodules(sub, m.Path, _depth + 1);
                    nested[i] = await child.GetResultAsync().ConfigureAwait(false);
                }).ConfigureAwait(false);

                foreach (var children in nested)
                {
                    if (children != null && children.Count > 0)
                        submodules.AddRange(children);
                }
            }

            return submodules;
        }

        /// <summary>
        /// The commit each submodule is pinned to, straight from the repository index. That is
        /// the locked version, and it is available even when the submodule is not checked out.
        /// </summary>
        private async Task ReadLockedShasAsync(List<Models.Submodule> submodules, Dictionary<string, Models.Submodule> map)
        {
            var builder = new StringBuilder();
            foreach (var m in submodules)
                builder.Append(m.Path.Quoted()).Append(' ');

            Args = $"--no-optional-locks ls-files -s -- {builder}";
            var rs = await ReadToEndAsync().ConfigureAwait(false);
            if (!rs.IsSuccess)
                return;

            var lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                var match = REG_FORMAT_LSFILES().Match(line);
                if (!match.Success)
                    continue;

                var mode = match.Groups[1].Value;
                if (mode != "160000")
                    continue;

                var sha = match.Groups[2].Value;
                var relative = match.Groups[4].Value.Trim();
                if (!map.TryGetValue(relative, out var m))
                    continue;

                m.LockedSHA = sha;
                m.CheckedOutSHA = m.Status == Models.SubmoduleStatus.NotInited ? string.Empty : m.SHA;
            }
        }

        /// <summary>
        /// Names each commit by a tag when one points at it, and by a short SHA otherwise. Tags
        /// are read from the LOCAL repository only: no network, so the tree stays instant.
        /// </summary>
        private async Task ResolveVersions(List<Models.Submodule> submodules)
        {
            await Parallel.ForEachAsync(
                submodules,
                new ParallelOptions { MaxDegreeOfParallelism = MAX_PARALLEL_LOCAL_QUERIES },
                async (m, _) =>
            {
                var tags = await ReadOwnTagsAsync(m.Path).ConfigureAwait(false);
                m.LockedVersion = NameOf(m.LockedSHA, tags);
                m.CheckedOutVersion = NameOf(m.CheckedOutSHA, tags);
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// The tags of the submodule's OWN repository. A tag lives where its commit lives, so
        /// the parent's tags cannot name a submodule's commit: `b-v1.0.0` sits in child-b,
        /// not in the repository that merely records its gitlink. Reading the parent's tags
        /// here made every submodule look like a commit with no tag at all.
        /// </summary>
        private async Task<Dictionary<string, List<string>>> ReadOwnTagsAsync(string relativePath)
        {
            var tagBySha = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            var sub = System.IO.Path.Combine(_repo, relativePath);
            if (!Directory.Exists(sub))
                return tagBySha;

            var rs = await RunGitAsync(
                sub,
                "for-each-ref --format=%(refname:short)%09%(objectname)%09%(*objectname) refs/tags refs/heads").ConfigureAwait(false);

            if (!rs.IsSuccess)
                return tagBySha;

            var lines = rs.StdOut.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
            foreach (var line in lines)
            {
                var parts = line.Split('\t');
                if (parts.Length < 2)
                    continue;

                // An annotated tag names its own object; the peeled commit is the third field.
                var sha = parts.Length > 2 && parts[2].Length > 0 ? parts[2].Trim() : parts[1].Trim();
                if (sha.Length == 0)
                    continue;

                if (!tagBySha.TryGetValue(sha, out var list))
                {
                    list = [];
                    tagBySha.Add(sha, list);
                }

                list.Add(parts[0].Trim());
            }

            return tagBySha;
        }

        /// <summary>
        /// Names the locked commit of a submodule that is not on disk, by asking its remote for
        /// the tags. Only entries still showing a bare SHA are asked about, and any failure --
        /// offline, unauthorized, too slow -- leaves the SHA in place, which is still correct.
        /// </summary>
        private async Task ResolveLockedVersionsRemotelyAsync(List<Models.Submodule> submodules)
        {
            await Parallel.ForEachAsync(
                submodules,
                new ParallelOptions { MaxDegreeOfParallelism = MAX_PARALLEL_REMOTE_QUERIES },
                async (m, _) =>
            {
                if (string.IsNullOrEmpty(m.LockedSHA) || Models.Submodule.IsTagName(m.LockedVersion))
                    return;

                // Require an actual repository, not just a directory: a clone without
                // --recurse-submodules leaves an empty folder where the submodule would go,
                // and treating that as "already answered" is what kept the tag unresolved.
                var sub = System.IO.Path.Combine(_repo, m.Path);
                var subGit = System.IO.Path.Combine(sub, ".git");
                if (Directory.Exists(subGit) || File.Exists(subGit))
                    return;

                var url = await ResolveRemoteUrlAsync(m).ConfigureAwait(false);
                if (string.IsNullOrEmpty(url))
                    return;

                try
                {
                    var refs = await GetRemoteRefsAsync(url).ConfigureAwait(false);

                    var names = new List<string>();
                    foreach (var r in refs)
                    {
                        if (!r.IsTag || r.Name.EndsWith("^{}", StringComparison.Ordinal))
                            continue;

                        if (string.Equals(r.Sha, m.LockedSHA, StringComparison.OrdinalIgnoreCase))
                            names.Add(r.ShortName);
                    }

                    if (names.Count > 0)
                        m.LockedVersion = Models.Submodule.PickTag(names);
                }
                catch (Exception)
                {
                    // Keep the short SHA.
                }
            }).ConfigureAwait(false);
        }

        /// <summary>
        /// The submodule's URL, with a relative one resolved against this repository's origin the
        /// same way git resolves it. `.gitmodules` commonly says `../child-b.git`.
        /// </summary>
        private async Task<string> ResolveRemoteUrlAsync(Models.Submodule m)
        {
            if (string.IsNullOrEmpty(m.URL))
                return string.Empty;

            if (!m.URL.StartsWith("./", StringComparison.Ordinal) && !m.URL.StartsWith("../", StringComparison.Ordinal))
                return m.URL;

            var origin = await GetOriginUrlAsync().ConfigureAwait(false);
            if (origin.Length == 0)
                return string.Empty;

            var cut = origin.LastIndexOf('/');
            if (cut <= 0)
                return string.Empty;

            var dir = origin.Substring(0, cut);
            foreach (var part in m.URL.Split('/'))
            {
                if (part.Length == 0 || part == ".")
                    continue;

                if (part == "..")
                {
                    var at = dir.LastIndexOf('/');
                    if (at <= 0)
                        return string.Empty;
                    dir = dir.Substring(0, at);
                }
                else
                {
                    dir = $"{dir}/{part}";
                }
            }

            return dir;
        }

        private async Task<Command.Result> RunGitAsync(string workingDirectory, string args)
        {
            var command = new StatelessGitCommand(workingDirectory, args);
            return await command.RunAsync().ConfigureAwait(false);
        }

        private async Task<string> GetOriginUrlAsync()
        {
            var task = OriginUrlCache.GetOrAdd(
                Batch.BatchRequest.Normalize(_repo),
                path => RunGitAsync(path, "config --get remote.origin.url")
                    .ContinueWith(t => t.Result.IsSuccess ? t.Result.StdOut.Trim() : string.Empty));

            return await task.ConfigureAwait(false);
        }

        private async Task<IReadOnlyList<Batch.RemoteRef>> GetRemoteRefsAsync(string url)
        {
            var now = DateTimeOffset.UtcNow;
            if (RemoteRefCache.TryGetValue(url, out var cached) &&
                now - cached.At < RemoteRefCacheLifetime)
                return cached.Refs;

            var runner = new Batch.ProcessBatchGitRunner();
            var probe = new Batch.LsRemoteProbe(runner);
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var refs = await probe.ListRemoteRefsAsync(url, deadline.Token).ConfigureAwait(false);

            RemoteRefCache[url] = (now, refs);
            return refs;
        }

        private static string NameOf(string sha, Dictionary<string, List<string>> tagBySha)
        {
            if (string.IsNullOrEmpty(sha))
                return string.Empty;

            // A tag is the version name; failing that, a branch still beats a bare hash,
            // because it says where that commit lives.
            if (tagBySha.TryGetValue(sha, out var list) && list.Count > 0)
                return Models.Submodule.PickTag(list);

            return Models.Submodule.Short(sha);
        }


        private class ModuleInfo
        {
            public string Path { get; set; } = string.Empty;
            public string URL { get; set; } = string.Empty;
            public string Name { get; set; } = string.Empty;
            public string Branch { get; set; } = "HEAD";
        }

        private readonly string _repo;
        private readonly string _parentPath;
        private readonly int _depth;

        private sealed class StatelessGitCommand : Command
        {
            public StatelessGitCommand(string workingDirectory, string args)
            {
                Context = workingDirectory ?? string.Empty;
                WorkingDirectory = workingDirectory;
                Args = args;
            }

            public Task<Result> RunAsync() => base.ReadToEndAsync();
        }
    }
}
