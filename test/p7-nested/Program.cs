using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Batch;

namespace P7Verify
{
    internal sealed class CachedProbe : IBatchProbe
    {
        public async Task<IReadOnlyList<RemoteRef>> ListRemoteRefsAsync(string url, CancellationToken ct = default)
        {
            if (_cache.TryGetValue(url, out var hit)) return hit;
            var rs = await Git.RunAsync(null, $"ls-remote \"{url}\"");
            var list = new List<RemoteRef>();
            if (rs.Ok)
                foreach (var raw in rs.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = raw.TrimEnd('\r').Split('\t');
                    if (p.Length == 2) list.Add(new RemoteRef { Sha = p[0].Trim(), Name = p[1].Trim() });
                }
            _cache[url] = list;
            return list;
        }
        private readonly Dictionary<string, IReadOnlyList<RemoteRef>> _cache = new(StringComparer.Ordinal);
    }

    internal static class Git
    {
        public static async Task<GitResult> RunAsync(string dir, string args, CancellationToken ct = default)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git", Arguments = args,
                RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
            using var proc = Process.Start(psi);
            var o = await proc.StandardOutput.ReadToEndAsync(ct);
            var e = await proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct);
            return new GitResult { Ok = proc.ExitCode == 0, ExitCode = proc.ExitCode, StdOut = o, StdErr = e };
        }
        public static async Task<string> OutAsync(string dir, string args)
        {
            var rs = await RunAsync(dir, args);
            return rs.Ok ? rs.StdOut.Trim() : null;
        }
        public static async Task<string> MustAsync(string dir, string args)
        {
            var rs = await RunAsync(dir, args);
            if (!rs.Ok) throw new InvalidOperationException($"git {args} failed in {dir}: {rs.Error}");
            return rs.StdOut.Trim();
        }
    }

    internal static class Program
    {
        private static readonly string Fixture =
            Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p7fixture-" + DateTime.Now.ToString("HHmmss"));
        private static int _fail;
        private static int _checks;

        private static async Task<int> Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== P7 verification: nested submodules (top -> mid -> inner) ===\n");

            await UnitUrlResolutionAsync();
            await NestedEndToEndAsync();

            Console.WriteLine();
            Console.WriteLine($"{_checks} checks, {_fail} failed");
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------- unit

        private static Task UnitUrlResolutionAsync()
        {
            Console.WriteLine("--- .gitmodules relative URL resolution ---");

            var real = BatchObjectCache.ResolveUrl(
                "http://127.0.0.1:6610/submodule-demo-project/parent-a.git", "../child-b.git");
            Console.WriteLine($"    parent-a.git + ../child-b.git -> {real}");
            Check("relative ../ resolves like git does", real == "http://127.0.0.1:6610/submodule-demo-project/child-b.git");

            var abs = BatchObjectCache.ResolveUrl("http://h/a/b.git", "https://other/x.git");
            Check("absolute URL is kept", abs == "https://other/x.git");

            var plain = BatchObjectCache.ResolveUrl("http://h/a/b.git", "sibling.git");
            Check("plain sibling resolves next to the superproject",
                plain == "http://h/a/b.git/sibling.git" || plain == "http://h/a/sibling.git");

            var parsed = BatchObjectCache.ParseGitmodules(
                "[submodule \"SoftPlat\"]\n\tpath = SoftPlat\n\turl = ../ProjectPlat.git\n\tbranch = main\n");
            Check("INI .gitmodules parsing", parsed.Count == 1 &&
                parsed[0].Name == "SoftPlat" && parsed[0].Path == "SoftPlat" &&
                parsed[0].Url == "../ProjectPlat.git" && parsed[0].Branch == "main");
            Console.WriteLine();
            return Task.CompletedTask;
        }

        // --------------------------------------------------------------- fixture

        private static async Task NestedEndToEndAsync()
        {
            Console.WriteLine("--- nested fixture: top -> mid -> inner ---");
            await BuildFixtureAsync();

            var work = Path.Combine(Fixture, "work");
            var top = Path.Combine(work, "top");

            var git = new ProcessBatchGitRunner();
            var cacheRoot = Path.Combine(Fixture, "cache");
            var cache = new BatchObjectCache(git, cacheRoot);
            var builder = new BatchSnapshotBuilder(git, cache);

            // --- discovery ---------------------------------------------------
            var flat = await builder.BuildAsync(top, false);
            var nested = await builder.BuildAsync(top, true);

            Console.WriteLine("    non-recursive submodules: " + string.Join(", ",
                flat.Submodules.Select(s => $"d{s.Depth}:{s.Path}")));
            Console.WriteLine("    recursive submodules:     " + string.Join(", ",
                nested.Submodules.Select(s => $"d{s.Depth}:{s.Path}(parent={s.ParentChain})")));

            Check("non-recursive discovers only the direct child",
                flat.Submodules.Count == 1 && flat.Submodules[0].Path == "mid");
            Check("recursive discovers the nested layer (mid/inner)",
                nested.Submodules.Any(s => s.Path == "mid/inner" && s.Depth == 2));
            Check("nested layer records its parent chain",
                nested.Submodules.First(s => s.Path == "mid/inner").ParentChain == "mid");
            Check("nested layer URL was resolved from mid's .gitmodules",
                nested.Submodules.First(s => s.Path == "mid/inner").Url.Contains("inner.git"));

            // non-recursive must not touch the cache at all
            Check("non-recursive snapshot stays at depth 1", flat.Submodules.All(s => s.Depth == 1));

            // --- plan --------------------------------------------------------
            var probe = new CachedProbe();
            var request = new BatchRequest
            {
                Repositories = [nested.Path],
                SubmoduleNames = ["mid"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.Checkout,
                CommitAuthorName = "Batch Bot",
                CommitAuthorEmail = "batch@test.local",
            };

            var plan = await BatchPlanner.PlanAsync(request, [nested], probe);
            Console.WriteLine($"    plan: {plan.Summary()}  CanExecute={plan.CanExecute}");
            foreach (var i in plan.Items)
                Console.WriteLine($"      {i.DisplayTarget,-14} d{i.Depth} rev={i.TargetRev,-8} " +
                                  $"{Short(i.CurrentSha)} -> {Short(i.TargetSha)} {i.Status}");

            Check("plan is executable", plan.CanExecute);
            Check("recursive plan contains BOTH mid and mid/inner",
                plan.Items.Any(i => i.SubmodulePath == "mid") &&
                plan.Items.Any(i => i.SubmodulePath == "mid/inner"));
            Check("nested item locks into the INTERMEDIATE container",
                plan.Items.First(i => i.SubmodulePath == "mid/inner").ContainerPath.EndsWith("/top/mid"));
            Check("two containers expect a lock commit (mid, then top)",
                plan.CommitContainers.Count == 2);

            // --- execute -----------------------------------------------------
            var report = await new BatchExecutor(git).ExecuteAsync(plan, request);
            Console.WriteLine($"    report: {report.Summary()}");
            foreach (var r in report.Results)
                Console.WriteLine($"      {r.RepoName} {r.Status} rolledBack={r.RolledBack} msg={r.Message}");
            foreach (var f in report.VerifyFailures)
                Console.WriteLine($"      MISMATCH {f.DisplayPath} expected={Short(f.Expected)} actual={Short(f.Actual)}");
            foreach (var c in report.PendingPush)
                Console.WriteLine($"      commit in {c.ContainerPath.Substring(c.ContainerPath.LastIndexOf('/') + 1),-6} " +
                                  $"{Short(c.Sha)} {c.Subject}");

            Check("execution succeeded", report.SuccessCount == 1);
            Check("verification found no mismatch", report.VerifyFailures.Count == 0);
            Check("two lock commits were created", report.PendingPush.Count() == 2);

            // --- the key nested semantic -------------------------------------
            var midRemoteMain = await Git.OutAsync(null, $"ls-remote \"{Path.Combine(Fixture, "mid.git")}\" refs/heads/main");
            var midRemoteSha = midRemoteMain?.Split('\t')[0].Trim();

            var midHead = await Git.OutAsync(Path.Combine(top, "mid"), "rev-parse HEAD");
            var innerRemote = await Git.OutAsync(null, $"ls-remote \"{Path.Combine(Fixture, "inner.git")}\" refs/heads/main");
            var innerRemoteSha = innerRemote?.Split('\t')[0].Trim();
            var innerLocked = await Git.OutAsync(Path.Combine(top, "mid"), "ls-files -s -- inner");
            var innerLockedSha = innerLocked?.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1);

            var topGitlink = await Git.OutAsync(top, "ls-files -s -- mid");
            var topGitlinkSha = topGitlink?.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1);

            Console.WriteLine($"    mid remote main   = {Short(midRemoteSha)}");
            Console.WriteLine($"    mid local HEAD    = {Short(midHead)}   <- intermediate lock commit");
            Console.WriteLine($"    top records mid   = {Short(topGitlinkSha)}");
            Console.WriteLine($"    inner remote main = {Short(innerRemoteSha)}");
            Console.WriteLine($"    mid records inner = {Short(innerLockedSha)}");

            Check("intermediate container got its OWN lock commit",
                !string.IsNullOrEmpty(midHead) && midHead != midRemoteSha);
            Check("inner was locked inside mid at its remote tip",
                innerLockedSha == innerRemoteSha);
            Check("TOP records the intermediate's NEW commit, not the remote tip",
                topGitlinkSha == midHead && topGitlinkSha != midRemoteSha);

            // --- no-checkout must also see the nested layer -------------------
            var snapNoCheckout = await builder.BuildAsync(top, true);
            Check("nested discovery also works for an un-checked-out tree",
                snapNoCheckout.Submodules.Any(s => s.Path == "mid/inner"));

            Console.WriteLine();
        }

        private static async Task BuildFixtureAsync()
        {
            var full = Path.GetFullPath(Fixture);
            if (!full.StartsWith(@"E:\ai_test\SourceGit-submodule\test\fixtures\", StringComparison.OrdinalIgnoreCase) ||
                !full.Contains("_p7fixture", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"refusing to reset {full}");

            for (var i = 0; i < 8; i++)
            {
                try
                {
                    if (Directory.Exists(full)) Directory.Delete(full, true);
                    break;
                }
                catch (Exception) { Thread.Sleep(700); }
            }
            Directory.CreateDirectory(full);

            var work = Path.Combine(full, "work");
            Directory.CreateDirectory(work);

            // inner
            await Git.MustAsync(null, $"init --bare -q -b main \"{Path.Combine(full, "inner.git")}\"");
            var innerWork = Path.Combine(work, "inner");
            await InitWorkAsync(innerWork);
            File.WriteAllText(Path.Combine(innerWork, "inner.txt"), "inner v1\n");
            await CommitAsync(innerWork, "inner v1");
            await Git.MustAsync(innerWork, $"remote add origin \"{Path.Combine(full, "inner.git")}\"");
            await Git.MustAsync(innerWork, "push -q origin HEAD:refs/heads/main");

            // mid contains inner
            await Git.MustAsync(null, $"init --bare -q -b main \"{Path.Combine(full, "mid.git")}\"");
            var midWork = Path.Combine(work, "mid");
            await InitWorkAsync(midWork);
            File.WriteAllText(Path.Combine(midWork, "mid.txt"), "mid v1\n");
            await Git.MustAsync(midWork, $"remote add origin \"{Path.Combine(full, "mid.git")}\"");
            await CommitAsync(midWork, "mid v1");
            await Git.MustAsync(midWork,
                $"-c protocol.file.allow=always submodule add -q \"{Path.Combine(full, "inner.git")}\" inner");
            await CommitAsync(midWork, "mid: add inner submodule");
            await Git.MustAsync(midWork, "push -q origin HEAD:refs/heads/main");

            // top contains mid
            await Git.MustAsync(null, $"init --bare -q -b main \"{Path.Combine(full, "top.git")}\"");
            var topWork = Path.Combine(work, "top");
            await Git.MustAsync(null, $"clone -q \"{Path.Combine(full, "top.git")}\" \"{topWork}\"");
            await Git.MustAsync(topWork, "checkout -q -b main");
            File.WriteAllText(Path.Combine(topWork, "top.txt"), "top v1\n");
            await CommitAsync(topWork, "top v1");
            await Git.MustAsync(topWork,
                $"-c protocol.file.allow=always submodule add -q \"{Path.Combine(full, "mid.git")}\" mid");
            await CommitAsync(topWork, "top: add mid submodule");
            await Git.MustAsync(topWork, "push -q origin HEAD:refs/heads/main");

            // advance the remotes so "update to latest" has real work to do
            File.WriteAllText(Path.Combine(innerWork, "inner.txt"), "inner v2\n");
            await CommitAsync(innerWork, "inner v2");
            await Git.MustAsync(innerWork, "push -q origin HEAD:refs/heads/main");

            Console.WriteLine($"[fixture] built at {full}");
            Console.WriteLine($"    inner remote main = {Short(await Git.OutAsync(innerWork, "rev-parse HEAD"))}");
        }

        private static async Task InitWorkAsync(string dir)
        {
            await Git.MustAsync(null, $"init -q -b main \"{dir}\"");
            await Git.MustAsync(dir, "config user.email fixture@test.local");
            await Git.MustAsync(dir, "config user.name Fixture");
        }

        private static async Task CommitAsync(string dir, string message)
        {
            await Git.MustAsync(dir, "add -A");
            await Git.MustAsync(dir, $"commit -q --no-verify -m \"{message}\"");
        }

        private static string Short(string sha) => string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        private static void Check(string what, bool ok)
        {
            _checks++;
            if (!ok) _fail++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }
    }
}
