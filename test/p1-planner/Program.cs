using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Batch;

namespace P1Verify
{
    /// <summary>Real probe: shells out to `git ls-remote` (read-only, no clone).</summary>
    internal sealed class LsRemoteProbe : IBatchProbe
    {
        public async Task<IReadOnlyList<RemoteRef>> ListRemoteRefsAsync(string url, CancellationToken ct = default)
        {
            var (ok, stdout) = await GitRunner.RunAsync($"ls-remote \"{url}\"");
            var list = new List<RemoteRef>();
            if (!ok)
                return list;

            foreach (var raw in stdout.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.TrimEnd('\r');
                var parts = line.Split('\t');
                if (parts.Length != 2)
                    continue;
                list.Add(new RemoteRef { Sha = parts[0].Trim(), Name = parts[1].Trim() });
            }
            return list;
        }
    }

    internal static class Program
    {
        // Hermetic: a local fixture replaces the demo server, which dies under load.
        private static readonly string Fixture = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p1fixture-" + DateTime.Now.ToString("HHmmss");
        private static string Server => "file:///" + Fixture.Replace('\\', '/');
        private static int _fail;

        /// <summary>
        /// Builds the repositories the in-memory snapshots below point at. Only branch
        /// names and tag names matter to the planner, so the parents need no submodules.
        /// </summary>
        private static async Task BuildFixtureAsync()
        {
            var full = Path.GetFullPath(Fixture);
            if (!full.StartsWith(@"E:\ai_test\SourceGit-submodule\test\fixtures\", StringComparison.OrdinalIgnoreCase) ||
                !full.Contains("_p1fixture", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"refusing to reset {full}");

            for (var i = 0; i < 8; i++)
            {
                try
                {
                    if (Directory.Exists(full)) Directory.Delete(full, true);
                    break;
                }
                catch (Exception) { Thread.Sleep(500); }
            }
            Directory.CreateDirectory(full);
            var work = Path.Combine(full, "work");
            Directory.CreateDirectory(work);

            string Bare(string n) => Path.Combine(full, n + ".git");

            foreach (var (name, tags) in new[]
                     {
                         ("child-b", new[] { "b-v1.0.0", "b-v1.2.0" }),
                         ("child-c", new[] { "c-v1.0.0", "c-v1.0.1" }),
                         ("parent-a", Array.Empty<string>()),
                         ("parent-b", Array.Empty<string>()),
                     })
            {
                await RunMust(null, $"init --bare -q -b main \"{Bare(name)}\"");
                var w = Path.Combine(work, name);
                await RunMust(null, $"clone -q \"{Bare(name)}\" \"{w}\"");
                await RunMust(w, "checkout -q -b main");
                await RunMust(w, "config user.email fixture@test.local");
                await RunMust(w, "config user.name Fixture");
                File.WriteAllText(Path.Combine(w, name + ".txt"), name + " v1\n");
                await RunMust(w, "add -A");
                await RunMust(w, "commit -q --no-verify -m \"" + name + " v1\"");

                foreach (var tag in tags)
                    await RunMust(w, $"tag --no-sign {tag}");

                await RunMust(w, "push -q origin HEAD:refs/heads/main");
                if (tags.Length > 0)
                    await RunMust(w, "push -q origin --tags");
            }

            Console.WriteLine($"[fixture] built at {full}\n");
        }

        private static async Task RunMust(string dir, string args)
        {
            var (ok, _, err) = await GitAsync3(dir, args);
            if (!ok)
                throw new InvalidOperationException($"git {args} failed in {dir}: {err}");
        }

        private static async Task<(bool Ok, string StdOut, string StdErr)> GitAsync3(string dir, string args)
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
            return (proc.ExitCode == 0, stdout, stderr);
        }

        private static async Task<int> Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            // Build the fixture first: the snapshots below derive SHAs from it.
            await BuildFixtureAsync();

            // ---- real current state read from the demo clones -------------------
            // parent-a: HEAD 618212e (detached), b = ac2ac29 (b-v1.0.0)
            // parent-b: HEAD ad9fb15 (main),      b = c2d9f50 (b-v1.1.0), c = d6f14e3 (c-v1.0.1)
            var parentA = new RepositorySnapshot
            {
                Path = "E:/demo/parent-a",
                Name = "parent-a",
                CurrentBranch = "main",
                HeadSha = "618212e5b39d479a52df3d1c048443b5ee96265a",
                UpstreamUrl = Server + "/parent-a.git",
                UpstreamBranch = "main",
                Submodules =
                [
                    new SubmoduleRef { Name = "b", Path = "b", Url = Server + "/child-b.git", Branch = "",
                        Depth = 1, CurrentSha = "ac2ac294659b0ab8b0e5d3cc1db96185cdfb2cf4", IsInitialized = true },
                ],
            };

            // Derive the fixture's own SHAs so the snapshots stay consistent with it.
            var cTagSha = (await GitAsync3(null, $"ls-remote \"{Server}/child-c.git\" refs/tags/c-v1.0.1"))
                .StdOut.Split('\t')[0].Trim();

            var parentB = new RepositorySnapshot
            {
                Path = "E:/demo/parent-b",
                Name = "parent-b",
                CurrentBranch = "main",
                HeadSha = "ad9fb15070c2320c887acb992cfaa1f47525a99f",
                UpstreamUrl = Server + "/parent-b.git",
                UpstreamBranch = "main",
                Submodules =
                [
                    new SubmoduleRef { Name = "b", Path = "b", Url = Server + "/child-b.git", Branch = "",
                        Depth = 1, CurrentSha = "c2d9f500702087511e97a8cf46dcfca80add130e", IsInitialized = true },
                    new SubmoduleRef { Name = "c", Path = "c", Url = Server + "/child-c.git", Branch = "",
                        Depth = 1, CurrentSha = cTagSha, IsInitialized = true },
                ],
            };

            var probe = new LsRemoteProbe();
            var repos = new List<RepositorySnapshot> { parentA, parentB };

            Console.WriteLine("=== P1 verification: SourceGit.Batch planner (hermetic fixture) ===\n");

            // ---- S1: cross-repository name matching + lock ----------------------
            var s1 = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/parent-a", "E:/demo/parent-b"],
                SubmoduleNames = ["b"],
                Operation = BatchOperation.UpdateLatestAndLock,
                CheckoutMode = BatchCheckoutMode.Checkout,
            }, repos, probe);
            Print("S1 UpdateLatest+Lock, names=[b], non-recursive", s1);
            Check("S1: name 'b' matched in BOTH repositories",
                s1.Items.Count(i => i.Kind == BatchItemKind.Submodule) == 2);
            Check("S1: one parent item per repository",
                s1.Items.Count(i => i.IsParent) == 2);
            Check("S1: exactly 2 lock commits expected",
                s1.CommitContainers.Count == 2);
            Check("S1: executable", s1.CanExecute);
            Check("S1: every submodule resolved to a target SHA",
                s1.Items.Where(i => i.Kind == BatchItemKind.Submodule).All(i => i.TargetSha.Length > 0));

            // ---- S2: specified revision, unified by name ------------------------
            var s2 = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/parent-a", "E:/demo/parent-b"],
                SubmoduleNames = ["b", "c"],
                Operation = BatchOperation.CheckoutRevisionAndLock,
                VersionMode = BatchVersionMode.ByName,
                VersionByName = { ["b"] = "b-v1.2.0", ["c"] = "c-v1.0.1" },
                ParentRevision = "main",
            }, repos, probe);
            Print("S2 Checkout+Lock, ByName { b=b-v1.2.0, c=c-v1.0.1 }, parent=main", s2);
            var bItems = s2.Items.Where(i => i.SubmoduleName == "b").ToList();
            Check("S2: both 'b' items share the SAME resolved SHA (unified by name)",
                bItems.Count == 2 && bItems[0].TargetSha == bItems[1].TargetSha);
            var lsB = await GitAsync3(null, $"ls-remote \"{Server}/child-b.git\" refs/tags/b-v1.2.0");
            var expectedB = lsB.StdOut.Split('\t')[0].Trim();
            Check("S2: b-v1.2.0 resolved to that remote's actual tag commit",
                bItems.Count == 2 && bItems[0].TargetSha == expectedB);
            var cItem = s2.Items.FirstOrDefault(i => i.SubmoduleName == "c");
            Check("S2: c-v1.0.1 resolves and is reported as no-change",
                cItem != null && cItem.Status == BatchItemStatus.NoChange);
            Check("S2: parent items used the unified revision 'main'",
                s2.Items.Where(i => i.IsParent).All(i => i.TargetRev == "main"));
            Check("S2: executable", s2.CanExecute);

            // ---- S3: unresolvable revision must block execution ------------------
            var s3 = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/parent-a", "E:/demo/parent-b"],
                SubmoduleNames = ["b", "c"],
                Operation = BatchOperation.CheckoutRevisionAndLock,
                VersionByName = { ["b"] = "b-v1.2.0", ["c"] = "b-v1.2.0" },   // wrong: child-c has no b-v*
                ParentRevision = "main",
            }, repos, probe);
            Print("S3 Checkout+Lock, UNIFIED b-v1.2.0 applied to both (expected to fail on c)", s3);
            Check("S3: 'c' is reported Unresolved",
                s3.Items.Any(i => i.SubmoduleName == "c" && i.Status == BatchItemStatus.Unresolved));
            Check("S3: execution is BLOCKED", !s3.CanExecute);

            // ---- S4: per-path override rescues the unified choice ---------------
            var s4 = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/parent-b"],
                SubmoduleNames = ["b", "c"],
                Operation = BatchOperation.CheckoutRevisionAndLock,
                VersionByName = { ["b"] = "b-v1.2.0", ["c"] = "b-v1.2.0" },
                VersionByPath = { [BatchRequest.IdentityKey("E:/demo/parent-b", "c")] = "c-v1.0.1" },
                ParentRevision = "main",
            }, repos, probe);
            Print("S4 same as S3 but with a per-path override on parent-b/c", s4);
            Check("S4: override removed the unresolved item", s4.UnresolvedCount == 0);
            Check("S4: executable again", s4.CanExecute);

            // ---- S5: case-insensitive matching ----------------------------------
            var s5a = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/parent-a"],
                SubmoduleNames = ["B"],
                NameMatch = BatchNameMatch.IgnoreCase,
                Operation = BatchOperation.UpdateLatest,
            }, repos, probe);
            var s5b = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/parent-a"],
                SubmoduleNames = ["B"],
                NameMatch = BatchNameMatch.Exact,
                Operation = BatchOperation.UpdateLatest,
            }, repos, probe);
            Print("S5a names=[B] IgnoreCase", s5a);
            Print("S5b names=[B] Exact", s5b);
            Check("S5: IgnoreCase matches 'B' -> 'b'",
                s5a.Items.Count(i => i.Kind == BatchItemKind.Submodule) == 1);
            Check("S5: Exact does NOT match", s5b.Items.Count(i => i.Kind == BatchItemKind.Submodule) == 0);

            // ---- S6: recursion expands descendants (ISA-367GAA shape) -----------
            var isa = new RepositorySnapshot
            {
                Path = "E:/demo/ISA-367GAA",
                Name = "ISA-367GAA",
                CurrentBranch = "main",
                HeadSha = "0000000000000000000000000000000000000000",
                UpstreamUrl = Server + "/parent-b.git",
                UpstreamBranch = "main",
                Submodules =
                [
                    new SubmoduleRef { Name = "SoftPlat", Path = "SoftPlat", ParentChain = "", Depth = 1,
                        Url = Server + "/parent-b.git", Branch = "main",
                        CurrentSha = "a674987baf194e718b51e7f3c0acf8dcffa08e68" },
                    new SubmoduleRef { Name = "lib", Path = "SoftPlat/lib", ParentChain = "SoftPlat", Depth = 2,
                        Url = Server + "/child-c.git", Branch = "",
                        CurrentSha = "cda97728187ee588facc1922e7c806bcf2bf3b98" },
                    new SubmoduleRef { Name = "RelayCode", Path = "RelayCode", ParentChain = "", Depth = 1,
                        Url = Server + "/child-b.git", Branch = "main",
                        CurrentSha = "76a9406d7c63d3f4ca74719e2638ca0a1bde7afa" },
                ],
            };

            var s6a = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/ISA-367GAA"],
                SubmoduleNames = ["SoftPlat"],
                Operation = BatchOperation.UpdateLatestAndLock,          // NOT recursive
            }, [isa], probe);
            var s6b = await BatchPlanner.PlanAsync(new BatchRequest
            {
                Repositories = ["E:/demo/ISA-367GAA"],
                SubmoduleNames = ["SoftPlat"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive, // recursive
            }, [isa], probe);
            Print("S6a names=[SoftPlat] NON-recursive", s6a);
            Print("S6b names=[SoftPlat] RECURSIVE", s6b);
            Check("S6: non-recursive selects only SoftPlat (1 item)",
                s6a.Items.Count(i => i.Kind == BatchItemKind.Submodule) == 1);
            Check("S6: recursive also pulls in the nested descendant SoftPlat/lib (2 items)",
                s6b.Items.Count(i => i.Kind == BatchItemKind.Submodule) == 2 &&
                s6b.Items.Any(i => i.SubmodulePath == "SoftPlat/lib"));
            Check("S6: nested lib locks into the INTERMEDIATE container, not the top level",
                s6b.Items.First(i => i.SubmodulePath == "SoftPlat/lib").ContainerPath == "E:/demo/ISA-367GAA/SoftPlat");
            Check("S6: RelayCode was not selected",
                s6b.Items.All(i => i.SubmoduleName != "RelayCode"));

            Console.WriteLine();
            Console.WriteLine(_fail == 0
                ? "RESULT: ALL CHECKS PASSED"
                : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------ output

        private static void Print(string title, BatchPlan plan)
        {
            Console.WriteLine($"--- {title}");
            Console.WriteLine($"    {plan.Summary()}   CanExecute={plan.CanExecute}");
            foreach (var i in plan.Items)
            {
                var sha = Short(i.CurrentSha);
                var tgt = Short(i.TargetSha);
                var name = i.IsParent ? "(parent)" : $"{i.SubmoduleName}@{i.SubmodulePath}";
                Console.WriteLine(
                    $"      {i.RepoName,-9} {name,-20} d{i.Depth} rev={i.TargetRev,-10} " +
                    $"{sha} -> {tgt,-10} {i.Action,-11} {i.Status,-10} {i.Reason}");
            }
            Console.WriteLine();
        }

        private static string Short(string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";
            return sha.Length > 7 ? sha.Substring(0, 7) : sha;
        }

        private static void Check(string what, bool ok)
        {
            if (!ok)
                _fail++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }

        // ------------------------------------------------------------------- git
    }

    /// <summary>Minimal git invoker shared by the probe and the checks.</summary>
    internal static class GitRunner
    {
        public static async Task<(bool Ok, string StdOut)> RunAsync(string args)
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
            using var proc = Process.Start(psi);
            var stdout = await proc.StandardOutput.ReadToEndAsync();
            await proc.WaitForExitAsync();
            return (proc.ExitCode == 0, stdout);
        }
    }
}
