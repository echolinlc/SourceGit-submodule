using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.Batch;

namespace SourceGit.ViewModels
{
    /// <summary>What a tree node stands for.</summary>
    public enum RepositorySourceKind
    {
        /// <summary>A plain folder group, or a repository (the original meaning).</summary>
        None,

        /// <summary>A local folder whose repositories were discovered by scanning.</summary>
        LocalFolder,

        /// <summary>A remote base URL whose repositories were discovered by listing it.</summary>
        RemoteProject,

        /// <summary>A repository that exists on a remote only and has not been cloned yet.</summary>
        RemoteEntry,
    }

    /// <summary>
    /// The operations a "source" node offers, on top of the plain tree node.
    ///
    /// The heavy lifting lives in SourceGit.Batch (scanner, remote discovery); this only
    /// adapts it to the application's git runner and turns it into tree nodes.
    /// </summary>
    public static class RepositorySourceOps
    {
        /// <summary>Scans a local folder for the repositories it contains.</summary>
        public static Task<List<DiscoveredRepository>> ScanAsync(string folder, CancellationToken token = default)
        {
            return Task.Run(() => BatchRepositoryScanner.ScanFolder(folder), token);
        }

        /// <summary>Lists the repositories a remote base URL contains.</summary>
        public static Task<List<DiscoveredRepository>> DiscoverAsync(
            string url,
            (string User, string Password)? credential = null,
            CancellationToken token = default)
        {
            var runner = new ProcessBatchGitRunner(Native.OS.GitExecutable, Native.OS.CredentialHelper);
            var discovery = new BatchRemoteDiscovery(
                runner,
                new HttpBatchFetcher(),
                new GitCredentialProvider(Native.OS.GitExecutable));

            return discovery.DiscoverAsync(url, credential, token);
        }

        /// <summary>Clones one repository. Returns null on success, otherwise the error.</summary>
        public static async Task<string> CloneAsync(
            string url,
            string target,
            (string User, string Password)? credential = null)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(target))
                return "无效的仓库地址或目标目录";

            if (Directory.Exists(Path.Combine(target, ".git")))
                return null;

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            }
            catch (Exception e)
            {
                return e.Message;
            }

            var runner = new ProcessBatchGitRunner(Native.OS.GitExecutable, Native.OS.CredentialHelper);
            if (credential != null)
            {
                url = InsertCredential(url, credential.Value.User, credential.Value.Password);
            }

            var rs = await runner.RunAsync(null, $"clone -q {GitArgs.Q(url)} {GitArgs.Q(target)}", CancellationToken.None);
            return rs.Ok ? null : rs.Error;
        }

        /// <summary>Where a remote entry is cloned to by default.</summary>
        public static string DefaultCloneDir(string sourceUrl)
        {
            var name = BatchRemoteDiscovery.LastSegment(sourceUrl ?? string.Empty);
            if (string.IsNullOrWhiteSpace(name))
                name = "repos";

            return Path.Combine(Path.GetTempPath(), "SourceGitWorkspace", Sanitize(name));
        }

        public static string Sanitize(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string((name ?? string.Empty).Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? "repo" : cleaned;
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
    }
}
