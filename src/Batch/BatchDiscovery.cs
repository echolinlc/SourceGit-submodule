using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>Where a discovered repository comes from.</summary>
    public enum DiscoverySource
    {
        /// <summary>Found by scanning a local folder.</summary>
        LocalFolder,

        /// <summary>Found by listing repositories under a remote base URL.</summary>
        Remote,

        /// <summary>The single repository the user pointed at.</summary>
        RemoteSingle,
    }

    /// <summary>One repository offered to the user before a batch run.</summary>
    public sealed class DiscoveredRepository
    {
        public string Name { get; set; } = string.Empty;

        /// <summary>Absolute local path; set for local scans and after cloning.</summary>
        public string LocalPath { get; set; } = string.Empty;

        /// <summary>Remote URL; set when discovered remotely.</summary>
        public string RemoteUrl { get; set; } = string.Empty;

        public DiscoverySource Source { get; set; } = DiscoverySource.LocalFolder;

        /// <summary>Short note shown next to the entry, e.g. "已存在" or the clone target.</summary>
        public string Note { get; set; } = string.Empty;

        public string Display =>
            string.IsNullOrEmpty(RemoteUrl) ? LocalPath : $"{Name}  ({RemoteUrl})";
    }

    /// <summary>
    /// Finds git repositories inside a local folder.
    ///
    /// Once a repository is found the walk does not descend into it, so nested working
    /// copies (worktrees, submodules checked out in place) are not reported as peers.
    /// </summary>
    public static class BatchRepositoryScanner
    {
        public static List<DiscoveredRepository> ScanFolder(string root, int maxDepth = 8)
        {
            var found = new List<DiscoveredRepository>();
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
                return found;

            Walk(new DirectoryInfo(root), root, 0, maxDepth, found);

            return found
                .OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static void Walk(DirectoryInfo dir, string root, int depth, int maxDepth, List<DiscoveredRepository> found)
        {
            if (depth > maxDepth)
                return;

            // A repository: either ".git" is a directory or a gitfile (submodule/worktree).
            var gitDir = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(gitDir) || File.Exists(gitDir))
            {
                var relative = rel(dir.FullName, root);
                found.Add(new DiscoveredRepository
                {
                    Name = relative,
                    LocalPath = dir.FullName.Replace('\\', '/'),
                    Source = DiscoverySource.LocalFolder,
                });
                return;
            }

            IEnumerable<DirectoryInfo> children;
            try
            {
                children = dir.EnumerateDirectories();
            }
            catch (UnauthorizedAccessException)
            {
                return;
            }
            catch (IOException)
            {
                return;
            }

            foreach (var child in children)
            {
                // Never walk into a .git directory itself.
                if (child.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                    continue;

                Walk(child, root, depth + 1, maxDepth, found);
            }

            static string rel(string path, string root)
            {
                var full = path.Replace('\\', '/').TrimEnd('/');
                var baseDir = root.Replace('\\', '/').TrimEnd('/');
                return full.StartsWith(baseDir + "/", StringComparison.OrdinalIgnoreCase)
                    ? full.Substring(baseDir.Length + 1)
                    : path;
            }
        }
    }

    /// <summary>
    /// Extracts the repositories listed by a web page, for servers that expose them as
    /// links such as href="/&lt;project&gt;/&lt;repository&gt;".
    ///
    /// Pure on purpose: the parsing is the fragile part, so it is unit-tested against
    /// captured pages.
    /// </summary>
    public static partial class RemotePageParser
    {
        /// <param name="html">The page body.</param>
        /// <param name="projectPath">
        /// Path segment that identifies the container, e.g. "submodule-demo-project".
        /// </param>
        public static List<string> ExtractRepositoryNames(string html, string projectPath)
        {
            var names = new List<string>();
            if (string.IsNullOrEmpty(html) || string.IsNullOrEmpty(projectPath))
                return names;

            var escaped = Regex.Escape(projectPath.Trim('/'));
            var pattern = $@"(?:href|data-url|value)=""[^""]*?/{escaped}/(?<name>[A-Za-z0-9_.\-]+)""";

            foreach (Match m in Regex.Matches(html, pattern, RegexOptions.IgnoreCase))
            {
                var name = m.Groups["name"].Value.Trim();

                // A repository NAME never carries the ".git" suffix, even when the page links
                // to the URL form.
                if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - 4).Trim();
                if (name.Length == 0 || IsNoise(name))
                    continue;

                if (!names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    names.Add(name);
            }

            return names;
        }

        /// <summary>
        /// Normalises a user-supplied remote base: strips a trailing ".git" and any
        /// trailing slashes, and captures the path component that identifies the container.
        /// </summary>
        public static bool TryParseBase(string url, out string scheme, out string host, out string path)
        {
            scheme = host = path = string.Empty;

            if (string.IsNullOrWhiteSpace(url))
                return false;

            var text = url.Trim().TrimEnd('/');
            if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(0, text.Length - 4).TrimEnd('/');

            var schemeEnd = text.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
                return false;

            scheme = text.Substring(0, schemeEnd);
            var rest = text.Substring(schemeEnd + 3);

            var slash = rest.IndexOf('/');
            if (slash < 0)
            {
                host = rest;
                return false;   // no path => not a container
            }

            host = rest.Substring(0, slash);
            path = rest.Substring(slash + 1).Trim('/');
            return host.Length > 0 && path.Length > 0;
        }

        private static bool IsNoise(string name)
        {
            // Link targets that are not repositories.
            return name.Equals("code", StringComparison.OrdinalIgnoreCase)
                || name.Equals("issues", StringComparison.OrdinalIgnoreCase)
                || name.Equals("pulls", StringComparison.OrdinalIgnoreCase)
                || name.Equals("builds", StringComparison.OrdinalIgnoreCase)
                || name.Equals("settings", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~projects", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~files", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~commits", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~branches", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~tags", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~blob", StringComparison.OrdinalIgnoreCase)
                || name.Equals("~stats", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Fetches a page, optionally with credentials.</summary>
    public interface IBatchHttpFetcher
    {
        Task<string> GetStringAsync(string url, string user, string password, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Supplies credentials for a URL. The real implementation asks git itself
    /// (`git credential fill`), so whatever the user already stored for that server is
    /// reused and nothing has to be typed again.
    /// </summary>
    public interface IBatchCredentialProvider
    {
        Task<(string User, string Password)?> GetAsync(string url, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Discovers the repositories a remote base URL contains.
    ///
    /// If the URL already points at a single repository it is returned as-is; otherwise
    /// the container's page is fetched and its repository links are read.
    /// </summary>
    public sealed class BatchRemoteDiscovery
    {
        public BatchRemoteDiscovery(IBatchGitRunner git, IBatchHttpFetcher fetcher, IBatchCredentialProvider credentials)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
            _fetcher = fetcher ?? throw new ArgumentNullException(nameof(fetcher));
            _credentials = credentials;
        }

        public async Task<List<DiscoveredRepository>> DiscoverAsync(
            string url,
            (string User, string Password)? credential = null,
            CancellationToken cancellationToken = default)
        {
            var result = new List<DiscoveredRepository>();
            if (string.IsNullOrWhiteSpace(url))
                return result;

            var trimmed = url.Trim().TrimEnd('/');

            var probeUrl = credential == null
                ? trimmed
                : InsertCredential(trimmed, credential.Value.User, credential.Value.Password);

            // 1) A URL ending in .git is explicitly a repository.
            if (trimmed.EndsWith(".git", StringComparison.OrdinalIgnoreCase) &&
                await LooksLikeRepositoryAsync(probeUrl, cancellationToken).ConfigureAwait(false))
            {
                result.Add(new DiscoveredRepository
                {
                    Name = LastSegment(trimmed),
                    RemoteUrl = trimmed,
                    Source = DiscoverySource.RemoteSingle,
                });
                return result;
            }

            // 2) Project servers may answer git requests for a container URL too. Enumerate
            //    a non-.git URL as a container before treating it as one repository.
            if (!RemotePageParser.TryParseBase(trimmed, out var scheme, out var host, out var path))
                return result;

            var user = string.Empty;
            var password = string.Empty;
            if (credential != null)
            {
                user = credential.Value.User;
                password = credential.Value.Password;
            }
            else if (_credentials != null)
            {
                var cred = await _credentials.GetAsync($"{scheme}://{host}", cancellationToken).ConfigureAwait(false);
                if (cred != null)
                {
                    user = cred.Value.User;
                    password = cred.Value.Password;
                }
            }

            var projectName = LastSegment(path);
            foreach (var page in new[] { $"{scheme}://{host}/{path}/~projects", $"{scheme}://{host}/{path}" })
            {
                var html = await FetchAsync(page, user, password, cancellationToken).ConfigureAwait(false);
                if (string.IsNullOrEmpty(html))
                    continue;

                foreach (var name in RemotePageParser.ExtractRepositoryNames(html, projectName))
                {
                    result.Add(new DiscoveredRepository
                    {
                        Name = name,
                        RemoteUrl = $"{scheme}://{host}/{path}/{name}.git",
                        Source = DiscoverySource.Remote,
                    });
                }

                if (result.Count > 0)
                    break;
            }

            return result;
        }

        public static string LastSegment(string url)
        {
            var text = url.Trim().TrimEnd('/');
            if (text.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
                text = text.Substring(0, text.Length - 4);
            var slash = text.LastIndexOf('/');
            return slash < 0 ? text : text.Substring(slash + 1);
        }

        private static string InsertCredential(string url, string user, string password)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(user))
                return url;

            var schemeEnd = url.IndexOf("://", StringComparison.Ordinal);
            if (schemeEnd < 0)
                return url;

            var prefix = url.Substring(0, schemeEnd + 3);
            var rest = url.Substring(schemeEnd + 3);
            var slash = rest.IndexOf('/');
            if (slash < 0)
                return url;

            var authority = rest.Substring(0, slash);
            var path = rest.Substring(slash);
            if (authority.Contains('@', StringComparison.Ordinal))
                authority = authority.Substring(authority.LastIndexOf('@') + 1);

            return $"{prefix}{Uri.EscapeDataString(user)}:{Uri.EscapeDataString(password)}@{authority}{path}";
        }

        private async Task<bool> LooksLikeRepositoryAsync(string url, CancellationToken cancellationToken)
        {
            var candidate = url.EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? url : url;
            var rs = await _git.RunAsync(null, $"ls-remote --heads {GitArgs.Q(candidate)}", cancellationToken).ConfigureAwait(false);
            if (!rs.Ok)
                return false;

            // A container URL also answers ls-remote on some servers, but with no refs.
            return rs.StdOut.Trim().Length > 0;
        }

        private async Task<string> FetchAsync(string url, string user, string password, CancellationToken cancellationToken)
        {
            try
            {
                return await _fetcher.GetStringAsync(url, user, password, cancellationToken).ConfigureAwait(false);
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

        private readonly IBatchGitRunner _git;
        private readonly IBatchHttpFetcher _fetcher;
        private readonly IBatchCredentialProvider _credentials;
    }
}
