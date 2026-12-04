using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>
    /// Abstract access to a remote's refs. Implemented for real by `git ls-remote`
    /// (read-only, never clones) and faked in tests.
    /// </summary>
    public interface IBatchProbe
    {
        Task<IReadOnlyList<RemoteRef>> ListRemoteRefsAsync(string url, CancellationToken cancellationToken = default);
    }
}
