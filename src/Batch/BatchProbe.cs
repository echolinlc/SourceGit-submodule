using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>
    /// Reads a remote's refs with `git ls-remote`.
    ///
    /// Read-only and clone-free, which is what lets the wizard resolve every target
    /// revision before anything is written.
    /// </summary>
    public sealed class LsRemoteProbe : IBatchProbe
    {
        public LsRemoteProbe(IBatchGitRunner git)
        {
            _git = git ?? throw new ArgumentNullException(nameof(git));
        }

        public async Task<IReadOnlyList<RemoteRef>> ListRemoteRefsAsync(string url, CancellationToken cancellationToken = default)
        {
            var list = new List<RemoteRef>();
            if (string.IsNullOrWhiteSpace(url))
                return list;

            var rs = await _git.RunAsync(_workingDirectory, $"ls-remote {GitArgs.Q(url)}", cancellationToken).ConfigureAwait(false);
            if (!rs.Ok)
                return list;

            foreach (var raw in rs.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.TrimEnd('\r');
                var parts = line.Split('\t');
                if (parts.Length != 2)
                    continue;

                list.Add(new RemoteRef { Sha = parts[0].Trim(), Name = parts[1].Trim() });
            }

            return list;
        }

        /// <summary>Optional directory to run from; useful for relative remote URLs.</summary>
        public string WorkingDirectory
        {
            get => _workingDirectory;
            set => _workingDirectory = value;
        }

        private readonly IBatchGitRunner _git;
        private string _workingDirectory = null;
    }
}
