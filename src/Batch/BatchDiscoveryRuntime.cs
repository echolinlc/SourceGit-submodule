using System;
using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>Fetches a page over HTTP(S), using Basic auth when credentials are known.</summary>
    public sealed class HttpBatchFetcher : IBatchHttpFetcher
    {
        public HttpBatchFetcher(TimeSpan? timeout = null)
        {
            _timeout = timeout ?? TimeSpan.FromSeconds(30);
        }

        public async Task<string> GetStringAsync(string url, string user, string password, CancellationToken cancellationToken = default)
        {
            using var handler = new HttpClientHandler
            {
                AllowAutoRedirect = true,
                UseDefaultCredentials = false,
            };

            using var client = new HttpClient(handler) { Timeout = _timeout };
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", "SourceGit-Batch");

            if (!string.IsNullOrEmpty(user))
            {
                var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{password}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
            }

            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        private readonly TimeSpan _timeout;
    }

    /// <summary>
    /// Obtains credentials by asking git itself (`git credential fill`).
    ///
    /// This means whatever the user already stored for that server (the same helper the
    /// rest of SourceGit uses) is reused, so remote discovery never has to ask again.
    /// </summary>
    public sealed class GitCredentialProvider : IBatchCredentialProvider
    {
        public GitCredentialProvider(string gitExecutable = "git")
        {
            _git = string.IsNullOrWhiteSpace(gitExecutable) ? "git" : gitExecutable;
        }

        public async Task<(string User, string Password)?> GetAsync(string url, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            var psi = new ProcessStartInfo
            {
                FileName = _git,
                Arguments = "credential fill",
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            // Never block on an interactive prompt.
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";

            using var proc = new Process { StartInfo = psi };
            try
            {
                proc.Start();
            }
            catch
            {
                return null;
            }

            await proc.StandardInput.WriteAsync($"url={url}\n\n").ConfigureAwait(false);
            proc.StandardInput.Close();

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);

            try
            {
                await proc.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    if (!proc.HasExited)
                        proc.Kill(true);
                }
                catch
                {
                    // ignored
                }
                throw;
            }

            var stdout = await stdoutTask.ConfigureAwait(false);
            await stderrTask.ConfigureAwait(false);

            string user = null;
            string password = null;

            foreach (var raw in stdout.Split('\n'))
            {
                var line = raw.TrimEnd('\r');
                if (line.StartsWith("username=", StringComparison.Ordinal))
                    user = line.Substring("username=".Length);
                else if (line.StartsWith("password=", StringComparison.Ordinal))
                    password = line.Substring("password=".Length);
            }

            if (string.IsNullOrEmpty(user) && string.IsNullOrEmpty(password))
                return null;

            return (user ?? string.Empty, password ?? string.Empty);
        }

        private readonly string _git;
    }
}
