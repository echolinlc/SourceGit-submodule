using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    public sealed class GitResult
    {
        public bool Ok { get; set; }

        public int ExitCode { get; set; }

        public string StdOut { get; set; } = string.Empty;

        public string StdErr { get; set; } = string.Empty;

        public string Error => string.IsNullOrWhiteSpace(StdErr) ? StdOut.Trim() : StdErr.Trim();

        public static GitResult Fail(string message) => new() { Ok = false, ExitCode = -1, StdErr = message };
    }

    /// <summary>
    /// Runs git. Abstracted so the executor can be exercised without real processes.
    /// </summary>
    public interface IBatchGitRunner
    {
        Task<GitResult> RunAsync(string workingDirectory, string arguments, CancellationToken cancellationToken = default);
    }

    /// <summary>
    /// Real runner. `workingDirectory` may be a nested submodule directory, which is
    /// how nested layers get locked into their own parent.
    /// </summary>
    public sealed class ProcessBatchGitRunner : IBatchGitRunner
    {
        /// <param name="gitExecutable">Usually "git", or an absolute path from preferences.</param>
        /// <param name="credentialHelper">
        /// Credential helper to use. Leave null to inherit the user's git configuration;
        /// pass <see cref="EmptyCredentialHelper"/> to run without one. Never pass an
        /// empty string here: that clears the helper chain and breaks authenticated
        /// remotes (including submodule clones).
        /// </param>
        public ProcessBatchGitRunner(string gitExecutable = "git", string credentialHelper = null)
        {
            _git = string.IsNullOrWhiteSpace(gitExecutable) ? "git" : gitExecutable;
            _credentialHelper = credentialHelper;
        }

        /// <summary>Sentinel meaning "explicitly run with no credential helper".</summary>
        public const string EmptyCredentialHelper = "-";

        public async Task<GitResult> RunAsync(string workingDirectory, string arguments, CancellationToken cancellationToken = default)
        {
            var builder = new StringBuilder("-c core.quotepath=off ");
            if (!string.IsNullOrEmpty(_credentialHelper))
            {
                var helper = _credentialHelper == EmptyCredentialHelper ? string.Empty : _credentialHelper;
                builder.Append("-c credential.helper=").Append(helper).Append(' ');
            }
            builder.Append(arguments);

            var psi = new ProcessStartInfo
            {
                FileName = _git,
                Arguments = builder.ToString(),
                WorkingDirectory = string.IsNullOrEmpty(workingDirectory) ? Environment.CurrentDirectory : workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };

            // A batch run must never block on an interactive credential prompt.
            psi.Environment["GIT_TERMINAL_PROMPT"] = "0";

            using var proc = new Process { StartInfo = psi };
            try
            {
                proc.Start();
            }
            catch (Exception e)
            {
                return GitResult.Fail(e.Message);
            }

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(cancellationToken);
            var stderrTask = proc.StandardError.ReadToEndAsync(cancellationToken);
            var waitTask = proc.WaitForExitAsync(cancellationToken);

            try
            {
                await Task.WhenAll(stdoutTask, stderrTask, waitTask).ConfigureAwait(false);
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

            return new GitResult
            {
                Ok = proc.ExitCode == 0,
                ExitCode = proc.ExitCode,
                StdOut = await stdoutTask.ConfigureAwait(false),
                StdErr = await stderrTask.ConfigureAwait(false),
            };
        }

        private readonly string _git;
        private readonly string _credentialHelper;
    }

    public static class GitArgs
    {
        /// <summary>Quotes a value for the git command line.</summary>
        public static string Q(string value)
        {
            if (string.IsNullOrEmpty(value))
                return "\"\"";
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }
    }
}
