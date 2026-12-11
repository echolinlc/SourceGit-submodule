using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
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

    /// <summary>
    /// Reuses one `ls-remote` response per remote URL within a batch analysis.
    /// The same URL is often referenced by many nested submodule entries.
    /// </summary>
    public sealed class CachingBatchProbe : IBatchProbe
    {
        private readonly ConcurrentDictionary<string, Lazy<Task<IReadOnlyList<RemoteRef>>>> _refs = new(StringComparer.OrdinalIgnoreCase);
        private readonly IBatchProbe _probe;

        public CachingBatchProbe(IBatchProbe probe)
        {
            _probe = probe ?? throw new ArgumentNullException(nameof(probe));
        }

        public Task<IReadOnlyList<RemoteRef>> ListRemoteRefsAsync(string url, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url))
                return Task.FromResult<IReadOnlyList<RemoteRef>>([]);

            var cached = _refs.GetOrAdd(
                url.Trim(),
                key => new Lazy<Task<IReadOnlyList<RemoteRef>>>(
                    () => _probe.ListRemoteRefsAsync(key, CancellationToken.None),
                    LazyThreadSafetyMode.ExecutionAndPublication));

            return cached.Value;
        }
    }
}
