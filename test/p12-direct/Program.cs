using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.Batch;

namespace P12Verify
{
    /// <summary>
    /// Direct (no-clone) batch execution.
    ///
    /// The whole point is that no working copy is ever created: the snapshot comes from
    /// ls-remote plus a bare object cache, the commits are built with git plumbing, and the
    /// results are pushed. The fixture therefore only needs bare "remotes".
    /// </summary>
    internal static class Program
    {
        private static int _checks;
        private static int _fail;

        private static readonly string Root = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p12fixture-" + DateTime.Now.ToString("HHmmss");

        private static async Task<int> Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== P12 verification: direct (no-clone) batch execution ===\n");

            try
            {
                // Each part gets its OWN fixture: the first part pushes new commits, which
                // would leave the second part with nothing to do.
                var simple = await BuildFixtureAsync("simple");
                Console.WriteLine($"[fixture] {Root}\\simple\n");
                await PartSimpleAsync(simple);

                var recursive = await BuildFixtureAsync("recursive");
                Console.WriteLine($"\n[fixture] {Root}\\recursive\n");
                await PartRecursiveAsync(recursive);
            }
            catch (Exception e)
            {
                Console.WriteLine($"FIXTURE ERROR: {e}");
                _fail++;
            }
            finally
            {
                TryDelete(Root);
            }

            Console.WriteLine();
            Console.WriteLine($"{_checks} checks, {_fail} failed");
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------- simple case

        private static async Task PartSimpleAsync(Fixture fx)
        {
            Console.WriteLine("--- update to latest + lock (non-recursive, no clone) ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache-a"));
            var builder = new BatchDirectSnapshotBuilder(git, cache, probe);

            var snap = await builder.BuildAsync(fx.Parent, "main", false, CancellationToken.None);
            Check("a snapshot is built from a remote without cloning", snap != null);
            if (snap == null)
            {
                Console.WriteLine();
                return;
            }

            Console.WriteLine($"      head={Short(snap.HeadSha)}  submodules={snap.Submodules.Count}");
            Check("the parent's tip comes from the remote", snap.HeadSha == fx.ParentTip);
            Check("the recorded submodule is discovered",
                snap.Submodules.Count == 1 && snap.Submodules[0].Name == "child");
            Check("its recorded gitlink is the old commit", snap.Submodules[0].CurrentSha == fx.ChildC1);
            Check("the submodule URL is resolved for a later fetch", !string.IsNullOrEmpty(snap.Submodules[0].Url));

            var request = new BatchRequest
            {
                Repositories = [fx.Parent],
                SubmoduleNames = ["child"],
                Operation = BatchOperation.UpdateLatestAndLock,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
            };

            var plan = await BatchPlanner.PlanAsync(request, [snap], probe, cache, CancellationToken.None);
            Console.WriteLine($"      plan: {plan.Summary()}  canExecute={plan.CanExecute}");
            Check("the child resolves to the remote's latest", plan.Items.Any(i => i.TargetSha == fx.ChildC2));
            Check("the plan is executable", plan.CanExecute);

            var dry = await new BatchDirectExecutor(git, cache, probe)
                .ExecuteAsync(request, plan, [snap], new BatchDirectOptions { DryRun = true }, CancellationToken.None);

            Console.WriteLine($"      dry run: {dry.Commits.Count} commit(s), pushed={dry.PushedCount}");
            foreach (var c in dry.Commits)
                Console.WriteLine($"        {c.Url}  {Short(c.BaseSha)} -> {Short(c.NewSha)}  [{string.Join(", ", c.Updated)}]");

            Check("a dry run builds a commit", dry.Commits.Count == 1 && dry.Commits[0].NewSha.Length >= 40);
            Check("it moves the child gitlink", dry.Commits[0].Updated.Any(u => u.StartsWith("child ->")));
            Check("it pushes nothing", dry.PushedCount == 0);
            Check("the remote is untouched after a dry run",
                await LsRemoteAsync(fx.Parent, "refs/heads/main") == fx.ParentTip);

            var real = await new BatchDirectExecutor(git, cache, probe)
                .ExecuteAsync(request, plan, [snap], new BatchDirectOptions { DryRun = false }, CancellationToken.None);

            Console.WriteLine($"      real run: pushed={real.PushedCount} ok={real.Ok}");
            Check("a real run pushes the commit", real.Commits.Count == 1 && real.Commits[0].Pushed);

            var tip = await LsRemoteAsync(fx.Parent, "refs/heads/main");
            Console.WriteLine($"      remote main: {Short(fx.ParentTip)} -> {Short(tip)}");
            Check("the remote now points at the new commit", tip == real.Commits[0].NewSha);
            Check("the new commit records the new gitlink",
                await GitlinkAsync(cache, fx.Parent, real.Commits[0].NewSha, "child") == fx.ChildC2);
            Check("the new commit descends from the old tip",
                await IsAncestorAsync(cache, fx.Parent, fx.ParentTip, real.Commits[0].NewSha));

            Console.WriteLine();
        }

        // ---------------------------------------------------------- recursive case

        private static async Task PartRecursiveAsync(Fixture fx)
        {
            Console.WriteLine("--- recursive lock: the nested layer gets its own commit ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache-b"));
            var builder = new BatchDirectSnapshotBuilder(git, cache, probe);

            var snap = await builder.BuildAsync(fx.Parent, "main", true, CancellationToken.None);
            Console.WriteLine("      submodules: " +
                string.Join(", ", snap.Submodules.Select(s => $"{s.Path}@{Short(s.CurrentSha)}")));

            Check("the snapshot at the recorded commit sees only the direct child",
                snap.Submodules.Count == 1 && snap.Submodules[0].Path == "child");

            var request = new BatchRequest
            {
                Repositories = [fx.Parent],
                SubmoduleNames = ["child"],
                // Recursive: the nested layer only exists at the TARGET revision, so the
                // planner has to expand it there rather than at the recorded commit.
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
            };

            var plan = await BatchPlanner.PlanAsync(request, [snap], probe, cache, CancellationToken.None);
            Console.WriteLine($"      plan: {plan.Summary()}");
            Console.WriteLine("      containers: " + string.Join(" | ", plan.CommitContainers));
            foreach (var i in plan.Items)
                Console.WriteLine($"        {i.SubmodulePath,-12} {Short(i.CurrentSha)} -> {Short(i.TargetSha)}  {i.Status}");

            Check("the plan expands the nested layer at the TARGET revision",
                plan.Items.Any(i => i.SubmodulePath == "child/lib" && i.TargetSha == fx.LibTip));
            Check("the nested layer's recorded SHA is the older one",
                plan.Items.Any(i => i.SubmodulePath == "child/lib" && i.CurrentSha == fx.LibRecorded));
            Check("both the parent and the child need a commit", plan.CommitContainers.Count == 2);
            Check("the plan is executable", plan.CanExecute);

            var outcome = await new BatchDirectExecutor(git, cache, probe)
                .ExecuteAsync(request, plan, [snap], new BatchDirectOptions { DryRun = false }, CancellationToken.None);

            foreach (var c in outcome.Commits)
                Console.WriteLine($"        depth={c.Depth} {c.Url}  {Short(c.BaseSha)} -> {Short(c.NewSha)}  pushed={c.Pushed}  [{string.Join(", ", c.Updated)}]");

            Check("both commits were pushed", outcome.Commits.Count(c => c.Pushed) == 2);
            Check("no failures were reported", outcome.Ok);

            var childCommit = outcome.Commits.FirstOrDefault(c => c.Depth == 1);
            var parentCommit = outcome.Commits.FirstOrDefault(c => c.Depth == 0);

            if (childCommit == null || parentCommit == null)
            {
                Check("both containers produced a commit", false);
                Console.WriteLine();
                return;
            }

            Check("the child's commit is built on the requested revision, not the recorded one",
                childCommit.BaseSha == fx.ChildC2);
            Check("the child's commit is a new commit", childCommit.NewSha != fx.ChildC2);
            Check("the child's commit records the nested gitlink",
                await GitlinkAsync(cache, fx.Child, childCommit.NewSha, "lib") == fx.LibTip);

            var parentRecords = await GitlinkAsync(cache, fx.Parent, parentCommit.NewSha, "child");
            Console.WriteLine($"      parent records child={Short(parentRecords)}  (child's new commit={Short(childCommit.NewSha)})");
            Check("the parent records the child's NEW commit, not the remote tip", parentRecords == childCommit.NewSha);

            Check("the child remote now carries the new commit",
                await LsRemoteAsync(fx.Child, "refs/heads/main") == childCommit.NewSha);
            Check("the parent remote now carries its new commit",
                await LsRemoteAsync(fx.Parent, "refs/heads/main") == parentCommit.NewSha);

            Console.WriteLine();
        }

        // ------------------------------------------------------------------ fixture

        private sealed class Fixture
        {
            public string Lib;
            public string Child;
            public string Parent;
            public string LibTip;
            public string LibRecorded;
            public string ChildC1;
            public string ChildC2;
            public string ParentTip;
        }

        private static async Task<Fixture> BuildFixtureAsync(string label)
        {
            var baseDir = Path.Combine(Root, label);
            var work = Path.Combine(baseDir, "work");
            Directory.CreateDirectory(work);

            var lib = Bare(label, "lib");
            var child = Bare(label, "child");
            var parent = Bare(label, "parent");

            // The nested remote needs TWO commits: one recorded by the child, one newer, so
            // updating the child's nested layer is a real change.
            await Must(null, $"init --bare -q -b main \"{lib}\"");
            var lw = Path.Combine(work, "lib");
            await InitWorkAsync(lw);
            File.WriteAllText(Path.Combine(lw, "lib.txt"), "lib v1\n");
            await CommitAsync(lw, "lib v1");
            await Must(lw, $"remote add origin \"{lib}\"");
            await Must(lw, "push -q origin HEAD:refs/heads/main");
            var libRecorded = await OutAsync(lw, "rev-parse HEAD");

            File.WriteAllText(Path.Combine(lw, "lib.txt"), "lib v2\n");
            await CommitAsync(lw, "lib v2");
            await Must(lw, "push -q origin HEAD:refs/heads/main");
            var libTip = await OutAsync(lw, "rev-parse HEAD");

            // The child: c1 without the nested layer, c2 with it.
            await Must(null, $"init --bare -q -b main \"{child}\"");
            var cw = Path.Combine(work, "child");
            await InitWorkAsync(cw);
            File.WriteAllText(Path.Combine(cw, "c.txt"), "c v1\n");
            await CommitAsync(cw, "c v1");
            await Must(cw, $"remote add origin \"{child}\"");
            await Must(cw, "push -q origin HEAD:refs/heads/main");
            var childC1 = await OutAsync(cw, "rev-parse HEAD");

            File.WriteAllText(Path.Combine(cw, ".gitmodules"), $"[submodule \"lib\"]\n\tpath = lib\n\turl = {Fwd(lib)}\n");
            await Must(cw, "add .gitmodules");
            await Must(cw, $"update-index --add --cacheinfo \"160000,{libRecorded},lib\"");
            await Must(cw, "commit -q --no-verify -m \"c: add nested lib\"");
            await Must(cw, "push -q origin HEAD:refs/heads/main");
            var childC2 = await OutAsync(cw, "rev-parse HEAD");

            // The parent records the child at its OLD commit, so the run has real work.
            await Must(null, $"init --bare -q -b main \"{parent}\"");
            var pw = Path.Combine(work, "parent");
            await InitWorkAsync(pw);
            File.WriteAllText(Path.Combine(pw, "p.txt"), "p v1\n");
            await CommitAsync(pw, "p v1");
            await Must(pw, $"remote add origin \"{parent}\"");
            File.WriteAllText(Path.Combine(pw, ".gitmodules"), $"[submodule \"child\"]\n\tpath = child\n\turl = {Fwd(child)}\n");
            await Must(pw, "add .gitmodules");
            await Must(pw, $"update-index --add --cacheinfo \"160000,{childC1},child\"");
            await Must(pw, "commit -q --no-verify -m \"p: add child\"");
            await Must(pw, "push -q origin HEAD:refs/heads/main");
            var parentTip = await OutAsync(pw, "rev-parse HEAD");

            return new Fixture
            {
                Lib = Fwd(lib),
                Child = Fwd(child),
                Parent = Fwd(parent),
                LibTip = libTip,
                LibRecorded = libRecorded,
                ChildC1 = childC1,
                ChildC2 = childC2,
                ParentTip = parentTip,
            };
        }

        private static string Bare(string label, string name) => Path.Combine(Root, label, name + ".git");

        private static async Task InitWorkAsync(string dir)
        {
            await Must(null, $"init -q -b main \"{dir}\"");
            await Must(dir, "config user.email fixture@test.local");
            await Must(dir, "config user.name Fixture");
        }

        private static async Task CommitAsync(string dir, string message)
        {
            await Must(dir, "add -A");
            await Must(dir, $"commit -q --no-verify -m \"{message}\"");
        }

        // ------------------------------------------------------------------ helpers

        private static async Task<string> LsRemoteAsync(string url, string reference)
        {
            var rs = await RunAsync(null, $"ls-remote {GitArgs.Q(url)} {reference}");
            if (!rs.Ok)
                return null;

            var line = rs.StdOut.Trim();
            var tab = line.IndexOf('\t');
            return tab < 0 ? line : line.Substring(0, tab).Trim();
        }

        private static async Task<string> GitlinkAsync(BatchObjectCache cache, string url, string commit, string path)
        {
            var dir = await cache.EnsureAsync(url, commit);
            if (string.IsNullOrEmpty(dir))
                return null;

            var rs = await RunAsync(dir, $"ls-tree {GitArgs.Q(commit)} -- {GitArgs.Q(path)}");
            if (!rs.Ok)
                return null;

            var line = rs.StdOut.Trim();
            if (!line.StartsWith("160000 commit ", StringComparison.Ordinal))
                return null;

            var tab = line.IndexOf('\t');
            return line.Substring("160000 commit ".Length,
                (tab < 0 ? line.Length : tab) - "160000 commit ".Length).Trim();
        }

        private static async Task<bool> IsAncestorAsync(BatchObjectCache cache, string url, string ancestor, string descendant)
        {
            var dir = await cache.EnsureAsync(url, descendant);
            if (string.IsNullOrEmpty(dir))
                return false;

            var rs = await RunAsync(dir, $"merge-base --is-ancestor {GitArgs.Q(ancestor)} {GitArgs.Q(descendant)}");
            return rs.Ok;
        }

        private static async Task<string> OutAsync(string dir, string args)
        {
            var rs = await RunAsync(dir, args);
            return rs.Ok ? rs.StdOut.Trim() : string.Empty;
        }

        private static async Task Must(string dir, string args)
        {
            var rs = await RunAsync(dir, args);
            if (!rs.Ok)
                throw new InvalidOperationException($"git {args} failed in {dir}: {rs.Error}");
        }

        private static async Task<GitResult> RunAsync(string dir, string args)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "git",
                Arguments = args,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            if (!string.IsNullOrEmpty(dir))
                psi.WorkingDirectory = dir;

            using var proc = Process.Start(psi);
            var stdout = await proc.StandardOutput.ReadToEndAsync();
            var stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            return new GitResult { Ok = proc.ExitCode == 0, ExitCode = proc.ExitCode, StdOut = stdout, StdErr = stderr };
        }

        private static string Fwd(string path) => path.Replace('\\', '/');

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        private static void TryDelete(string dir)
        {
            for (var i = 0; i < 8; i++)
            {
                try
                {
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                    return;
                }
                catch (Exception)
                {
                    Thread.Sleep(400);
                }
            }
        }

        private static void Check(string what, bool ok)
        {
            _checks++;
            if (!ok)
                _fail++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }
    }
}
