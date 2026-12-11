using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>
    /// A pool of bare repositories used to inspect revisions without a working copy.
    ///
    /// Fetches are targeted at a single SHA where the server allows it, and fall back
    /// to a normal ref fetch otherwise.
    /// </summary>
    public sealed partial class BatchObjectCache : IBatchTreeReader
    {
        public BatchObjectCache(IBatchGitRunner git, string cacheRoot)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
            _root = cacheRoot ?? throw new ArgumentNullException(nameof(cacheRoot));
        }

        public string Root => _root;

        public async Task<RevisionTree> ReadTreeAsync(string url, string rev, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(rev))
                return new RevisionTree { Rev = rev ?? string.Empty };

            var dir = await EnsureAsync(url, rev, cancellationToken).ConfigureAwait(false);
            if (dir == null)
                return new RevisionTree { Rev = rev };

            return await ReadTreeFromAsync(dir, rev, url, cancellationToken).ConfigureAwait(false);
        }

        /// <summary>
        /// Reads a revision's tree from an already-local repository.
        ///
        /// This matters after a batch run: a nested layer's lock commit exists only
        /// locally until it is pushed, so the remote cache cannot resolve it yet.
        /// </summary>
        public async Task<RevisionTree> ReadTreeFromAsync(string gitDirectory, string rev, string superprojectUrl, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(gitDirectory) || string.IsNullOrWhiteSpace(rev))
                return new RevisionTree { Rev = rev ?? string.Empty };

            var ls = await _git.RunAsync(gitDirectory, $"ls-tree -r {Q(rev)}", cancellationToken).ConfigureAwait(false);
            var gm = await _git.RunAsync(gitDirectory, $"show {Q(rev + ":.gitmodules")}", cancellationToken).ConfigureAwait(false);

            return BatchTreeParser.Parse(
                rev,
                ls.Ok ? ls.StdOut : null,
                gm.Ok ? gm.StdOut : null,
                superprojectUrl);
        }

        /// <summary>Ensures the revision is available locally and returns the cache directory.</summary>
        public async Task<string> EnsureAsync(string url, string rev, CancellationToken cancellationToken = default)
        {
            var dir = CacheDirectoryFor(url);
            Directory.CreateDirectory(_root);

            var gate = _locks.GetOrAdd(
                Path.GetFullPath(dir).ToLowerInvariant(),
                _ => new SemaphoreSlim(1, 1));

            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                if (!Directory.Exists(dir))
                {
                    var init = await _git.RunAsync(null, $"init --bare -q {Q(dir)}", cancellationToken).ConfigureAwait(false);
                    if (!init.Ok)
                        return null;
                }

                if (await HasRevisionAsync(dir, rev, cancellationToken).ConfigureAwait(false))
                    return dir;

                // Targeted fetch: cheapest, and enough when the server allows fetching by SHA.
                var targeted = await _git.RunAsync(dir, $"fetch -q --no-tags {Q(url)} {Q(rev)}", cancellationToken).ConfigureAwait(false);
                if (targeted.Ok && await HasRevisionAsync(dir, rev, cancellationToken).ConfigureAwait(false))
                    return dir;

                // Fallback: a plain ref fetch, then re-check.
                var full = await _git.RunAsync(dir, $"fetch -q --tags {Q(url)} \"+refs/heads/*:refs/heads/*\"", cancellationToken).ConfigureAwait(false);
                if (full.Ok && await HasRevisionAsync(dir, rev, cancellationToken).ConfigureAwait(false))
                    return dir;

                return await HasRevisionAsync(dir, rev, cancellationToken).ConfigureAwait(false) ? dir : null;
            }
            finally
            {
                gate.Release();
            }
        }

        private async Task<bool> HasRevisionAsync(string dir, string rev, CancellationToken cancellationToken)
        {
            var rs = await _git.RunAsync(dir, $"cat-file -e {Q(rev + "^{commit}")}", cancellationToken).ConfigureAwait(false);
            return rs.Ok;
        }

        private string CacheDirectoryFor(string url)
        {
            var normalized = (url ?? string.Empty).Trim().TrimEnd('/').ToLowerInvariant();
            var hash = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(normalized))).ToLowerInvariant();
            return Path.Combine(_root, hash.Substring(0, 16) + ".git");
        }

        // ------------------------------------------------------------------ parsing

        internal sealed class GitmoduleEntry
        {
            public string Name { get; set; } = string.Empty;
            public string Path { get; set; } = string.Empty;
            public string Url { get; set; } = string.Empty;
            public string Branch { get; set; } = string.Empty;
        }

        /// <summary>Parses raw .gitmodules text (INI, as `git show` returns it).</summary>
        internal static List<GitmoduleEntry> ParseGitmodules(string text)
        {
            var result = new List<GitmoduleEntry>();
            if (string.IsNullOrEmpty(text))
                return result;

            GitmoduleEntry current = null;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.TrimEnd('\r').Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';')
                    continue;

                var section = REG_SECTION().Match(line);
                if (section.Success)
                {
                    current = new GitmoduleEntry { Name = section.Groups["name"].Value };
                    result.Add(current);
                    continue;
                }

                if (current == null)
                    continue;

                var kv = REG_KEYVALUE().Match(line);
                if (!kv.Success)
                    continue;

                var key = kv.Groups["key"].Value.Trim().ToLowerInvariant();
                var value = kv.Groups["value"].Value.Trim();
                switch (key)
                {
                    case "path":
                        current.Path = value;
                        break;
                    case "url":
                        current.Url = value;
                        break;
                    case "branch":
                        current.Branch = value;
                        break;
                }
            }

            return result;
        }

        /// <summary>
        /// Resolves a .gitmodules URL against its superproject URL. Git treats the
        /// superproject URL as a directory, so "../child.git" from
        /// "http://h/proj/parent.git" becomes "http://h/proj/child.git".
        ///
        /// The superproject may also be a plain local path (no scheme), which is common
        /// for fixtures and for repositories reached over a shared drive.
        /// </summary>
        internal static string ResolveUrl(string superprojectUrl, string relative)
        {
            if (string.IsNullOrWhiteSpace(relative))
                return string.Empty;

            // Absolute forms are used as-is.
            if (relative.Contains("://") ||
                relative.StartsWith("git@", StringComparison.OrdinalIgnoreCase) ||
                relative.StartsWith("/", StringComparison.Ordinal) ||
                relative.StartsWith("\\", StringComparison.Ordinal) ||
                relative.StartsWith("~", StringComparison.Ordinal) ||
                IsDrivePath(relative))
                return relative;

            if (string.IsNullOrWhiteSpace(superprojectUrl))
                return relative;

            // Split the superproject into an unchanged prefix (scheme or drive) and the
            // path segments that ".." is allowed to walk up.
            string prefix;
            string rest;
            var schemeEnd = superprojectUrl.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd >= 0)
            {
                prefix = superprojectUrl.Substring(0, schemeEnd + 3);
                rest = superprojectUrl.Substring(schemeEnd + 3).TrimEnd('/');
            }
            else if (IsDrivePath(superprojectUrl))
            {
                prefix = superprojectUrl.Substring(0, 2) + "/";
                rest = superprojectUrl.Substring(2).TrimStart('\\', '/').TrimEnd('\\', '/');
            }
            else
            {
                prefix = string.Empty;
                rest = superprojectUrl.TrimEnd('\\', '/');
            }

            var segments = new List<string>(rest.Split('/', '\\'));
            segments.AddRange(relative.Split('/', '\\'));

            var stack = new List<string>();
            foreach (var segment in segments)
            {
                if (segment.Length == 0 || segment == ".")
                    continue;

                if (segment == "..")
                {
                    if (stack.Count > 0)
                        stack.RemoveAt(stack.Count - 1);
                    continue;
                }

                stack.Add(segment);
            }

            return prefix + string.Join("/", stack);
        }

        private static bool IsDrivePath(string value)
        {
            return value.Length >= 2 && value[1] == ':' && char.IsLetter(value[0]);
        }

        private static string Q(string value) => GitArgs.Q(value);

        [GeneratedRegex(@"^\[\s*submodule\s+""(?<name>[^""]*)""\s*\]$", RegexOptions.IgnoreCase)]
        private static partial Regex REG_SECTION();

        [GeneratedRegex(@"^(?<key>[A-Za-z0-9_.\-]+)\s*=\s*(?<value>.*)$")]
        private static partial Regex REG_KEYVALUE();

        private readonly IBatchGitRunner _git;
        private readonly string _root;
        private readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.Ordinal);
    }
}
