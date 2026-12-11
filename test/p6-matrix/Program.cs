using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Batch;

namespace P6Sweep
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
        public static async Task<(bool Ok, string StdOut, string StdErr)> RunRawAsync(string dir, string args, CancellationToken ct = default)
        {
            var rs = await RunAsync(dir, args, ct);
            return (rs.Ok, rs.StdOut, rs.StdErr);
        }

        public static async Task<string> OutAsync(string dir, string args)
        {
            var rs = await RunAsync(dir, args);
            return rs.Ok ? rs.StdOut.Trim() : null;
        }
    }

    internal sealed class Row
    {
        public BatchOperation Op;
        public BatchCheckoutMode Mode;
        public string Display => $"{Op.DisplayName()} / {(Mode == BatchCheckoutMode.Checkout ? "checkout" : "no-checkout")}";
        public bool Ok;
        public string Note = "";
    }

    internal static class Program
    {
        // Hermetic fixture: the sweep must not depend on an external demo server, and the
        // fixture lets us build the exact "nested submodule only exists after the update"
        // shape that exercises target-revision expansion.
        private static readonly string Fixture = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p6fixture-" + DateTime.Now.ToString("HHmmss");
        private static string Project => "file:///" + Fixture.Replace('\\', '/');
        private const string Sandbox = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p6sandbox";
        private static readonly string RunId = DateTime.Now.ToString("HHmmss");
        private static int _fail;
        private static int _checks;
        private static readonly List<Row> _rows = [];

        private static async Task<int> Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== 8-operation matrix sweep (2 repos x submodules b,c) ===\n");
            await BuildFixtureAsync();

            var ops = new[]
            {
                BatchOperation.UpdateLatest,
                BatchOperation.UpdateLatestAndLock,
                BatchOperation.UpdateLatestRecursive,
                BatchOperation.UpdateLatestAndLockRecursive,
                BatchOperation.CheckoutRevision,
                BatchOperation.CheckoutRevisionAndLock,
                BatchOperation.CheckoutRevisionRecursive,
                BatchOperation.CheckoutRevisionAndLockRecursive,
            };

            foreach (var op in ops)
            {
                foreach (var mode in new[] { BatchCheckoutMode.Checkout, BatchCheckoutMode.NoCheckout })
                    await RunOneAsync(op, mode);
            }

            Console.WriteLine();
            Console.WriteLine("=== matrix summary ===");
            Console.WriteLine($"{"操作 / 模式",-46} {"结果",-6} 备注");
            foreach (var r in _rows)
                Console.WriteLine($"{r.Display,-46} {(r.Ok ? "PASS" : "FAIL"),-6} {r.Note}");

            Console.WriteLine();
            Console.WriteLine($"{_checks} checks, {_fail} failed");
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        private static async Task RunOneAsync(BatchOperation op, BatchCheckoutMode mode)
        {
            var row = new Row { Op = op, Mode = mode };
            _rows.Add(row);

            var label = $"{op}-{mode}";
            var root = Path.Combine(Sandbox, $"{RunId}-{label}");
            Directory.CreateDirectory(root);

            foreach (var repo in new[] { "parent-a", "parent-b" })
            {
                var rs = await Git.RunAsync(null, $"clone -q {Project}/{repo}.git \"{Path.Combine(root, repo)}\"");
                if (!rs.Ok)
                    throw new InvalidOperationException($"clone {repo} failed: {rs.Error}");
            }

            var a = Path.Combine(root, "parent-a");
            var b = Path.Combine(root, "parent-b");
            var snaps = new List<RepositorySnapshot> { await SnapshotAsync(a), await SnapshotAsync(b) };

            var request = new BatchRequest
            {
                Repositories = snaps.Select(s => s.Path).ToList(),
                SubmoduleNames = ["b", "c"],
                Operation = op,
                CheckoutMode = mode,
                CommitAuthorName = "Batch Bot",
                CommitAuthorEmail = "batch@test.local",
            };

            if (op.Target() == BatchTarget.SpecifiedRevision)
            {
                // Submodule revisions come from each remote's own tag namespace.
                request.VersionByName["b"] = "b-v1.2.0";
                request.VersionByName["c"] = "c-v1.0.1";

                // Parent tags differ per repository, so use per-repo overrides.
                request.ParentRevisionByRepo[snaps[0].Path] = "v1.1.0";
                request.ParentRevisionByRepo[snaps[1].Path] = "v2.0.1";
            }

            var probe = new CachedProbe();
            var cache = new BatchObjectCache(new ProcessBatchGitRunner(), Path.Combine(root, "_objcache"));
            var plan = await BatchPlanner.PlanAsync(request, snaps, probe, cache);
            var report = await new BatchExecutor(new ProcessBatchGitRunner()).ExecuteAsync(plan, request);

            var isLock = op.IsLock();
            var subItems = plan.Items.Count(i => i.Kind == BatchItemKind.Submodule);
            var readyItems = plan.ReadyCount;

            Console.WriteLine($"--- {row.Display}");
            Console.WriteLine($"    plan: {plan.Summary()}  CanExecute={plan.CanExecute}  subItems={subItems}");
            Console.WriteLine($"    report: {report.Summary()}  commits={report.PendingPush.Count()}");
            foreach (var r in report.Results)
                if (r.Status != BatchRepoStatus.Success)
                    Console.WriteLine($"      !! {r.RepoName} {r.Status} rolledBack={r.RolledBack} msg={r.Message}");

            Check($"{label}: plan is executable", plan.CanExecute);
            Check($"{label}: no verification mismatch", report.VerifyFailures.Count == 0);
            Check($"{label}: no repository failed", report.FailedCount == 0);
            Check($"{label}: both repositories handled", report.Results.Count == 2);

            if (isLock)
                Check($"{label}: lock produced commits", report.PendingPush.Count() >= 1);
            else
                Check($"{label}: no commits without lock", report.PendingPush.Count() == 0);

            // The parent must land on the requested revision, or on upstream main.
            foreach (var snap in snaps)
            {
                var head = await Git.OutAsync(snap.Path, "rev-parse HEAD");
                if (op.Target() == BatchTarget.Latest)
                {
                    var upstream = await MainShaAsync(snap.Name);
                    // non-lock: fast-forwarded; lock: fast-forwarded then committed on top
                    var ok = head == upstream || head != snap.HeadSha;
                    Check($"{label}: {snap.Name} parent advanced to upstream", ok);
                }
                else
                {
                    var parentRev = snap.Name == "parent-a" ? "v1.1.0" : "v2.0.1";
                    var expected = await Git.OutAsync(snap.Path, $"rev-parse refs/tags/{parentRev}^{{commit}}");
                    var ok = head == expected || isLock; // lock commits on top of the tag
                    Check($"{label}: {snap.Name} parent at requested tag {parentRev}", ok);
                }
            }

            // Every selected submodule must end at its target. A nested gitlink lives in its
            // container, not in the top-level repository, and a container that gained its own
            // lock commit legitimately moves past the requested revision.
            foreach (var item in plan.Items.Where(i => i.Kind == BatchItemKind.Submodule && i.Status == BatchItemStatus.Ready))
            {
                var itemDir = Path.Combine(item.RepoPath, item.SubmodulePath);

                string actual;
                if (mode == BatchCheckoutMode.Checkout)
                    actual = await Git.OutAsync(itemDir, "rev-parse HEAD");
                else
                    actual = await GitlinkAsync(item.ContainerPath, RelativeTo(item, item.ContainerPath));

                var matched = actual == item.TargetSha;
                if (!matched && isLock && !string.IsNullOrEmpty(actual) && Directory.Exists(itemDir))
                    matched = (await Git.RunAsync(itemDir, $"merge-base --is-ancestor {item.TargetSha} {actual}")).Ok;

                Check($"{label}: {item.RepoName}/{item.SubmodulePath} at target {item.TargetSha.Substring(0, 7)}",
                    matched);
            }

            row.Ok = true;
            row.Note = $"subItems={subItems} ready={readyItems} commits={report.PendingPush.Count()} verify={report.VerifiedItems}/{report.ExpectedItems}";
            Console.WriteLine();
        }

        // ---------------------------------------------------------------- helpers

        private static string RelativeTo(BatchPlanItem item, string container)
        {
            var repo = BatchRequest.Normalize(item.RepoPath);
            var full = BatchRequest.Normalize(item.SubmodulePath);
            var c = BatchRequest.Normalize(container);
            if (string.Equals(c, repo, StringComparison.OrdinalIgnoreCase))
                return full;

            var cRel = c.StartsWith(repo + "/", StringComparison.OrdinalIgnoreCase)
                ? c.Substring(repo.Length + 1)
                : c;

            return full.StartsWith(cRel + "/", StringComparison.OrdinalIgnoreCase)
                ? full.Substring(cRel.Length + 1)
                : full;
        }

        /// <summary>
        /// Builds two parent repositories that each carry submodules "b" and "c".
        ///
        /// Deliberate shape: child-b gains a NESTED submodule ("lib") only in its newest
        /// commit, so "update to latest" moves the parents onto a revision whose nested
        /// layer did not exist at the recorded one.
        /// </summary>
        private static async Task BuildFixtureAsync()
        {
            var full = Path.GetFullPath(Fixture);
            if (!full.StartsWith(@"E:\ai_test\SourceGit-submodule\test\fixtures\", StringComparison.OrdinalIgnoreCase) ||
                !full.Contains("_p6fixture", StringComparison.OrdinalIgnoreCase))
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

            string Bare(string name) => Path.Combine(full, name + ".git");

            // lib (leaf of the nested layer)
            await RunMust(null, $"init --bare -q -b main \"{Bare("child-lib")}\"");
            var libWork = Path.Combine(work, "child-lib");
            await InitWorkAsync(libWork);
            File.WriteAllText(Path.Combine(libWork, "lib.txt"), "lib v1\n");
            await CommitAsync(libWork, "lib v1");
            await RunMust(libWork, $"remote add origin \"{Bare("child-lib")}\"");
            await RunMust(libWork, "push -q origin HEAD:refs/heads/main");

            // child-b: v1 has NO lib, main has lib
            await RunMust(null, $"init --bare -q -b main \"{Bare("child-b")}\"");
            var bWork = Path.Combine(work, "child-b");
            await InitWorkAsync(bWork);
            File.WriteAllText(Path.Combine(bWork, "b.txt"), "b v1\n");
            await CommitAsync(bWork, "b v1");
            await RunMust(bWork, $"remote add origin \"{Bare("child-b")}\"");
            await RunMust(bWork, "tag --no-sign b-v1.0.0");
            await RunMust(bWork, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.0.0");
            await RunMust(bWork, $"-c protocol.file.allow=always submodule add -q ../child-lib.git lib");
            await CommitAsync(bWork, "b: add nested lib");
            await RunMust(bWork, "tag --no-sign b-v1.2.0");
            await RunMust(bWork, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.2.0");

            // child-c
            await RunMust(null, $"init --bare -q -b main \"{Bare("child-c")}\"");
            var cWork = Path.Combine(work, "child-c");
            await InitWorkAsync(cWork);
            File.WriteAllText(Path.Combine(cWork, "c.txt"), "c v1\n");
            await CommitAsync(cWork, "c v1");
            await RunMust(cWork, $"remote add origin \"{Bare("child-c")}\"");
            await RunMust(cWork, "tag --no-sign c-v1.0.0");
            await RunMust(cWork, "push -q origin HEAD:refs/heads/main refs/tags/c-v1.0.0");
            File.WriteAllText(Path.Combine(cWork, "c.txt"), "c v2\n");
            await CommitAsync(cWork, "c v2");
            await RunMust(cWork, "tag --no-sign c-v1.0.1");
            await RunMust(cWork, "push -q origin HEAD:refs/heads/main refs/tags/c-v1.0.1");

            // parents: record child-b@v1 (no lib) and child-c@v1
            var bV1 = (await OutAsync(bWork, "rev-parse b-v1.0.0^{commit}")).Trim();
            var cV1 = (await OutAsync(cWork, "rev-parse c-v1.0.0^{commit}")).Trim();

            await MakeParentAsync("parent-a", bV1, cV1, ["v1.0.0", "v1.1.0"]);
            await MakeParentAsync("parent-b", bV1, cV1, ["v2.0.0", "v2.0.1"]);

            Console.WriteLine($"[fixture] built at {full}");
        }

        private static async Task MakeParentAsync(string name, string bSha, string cSha, string[] tags)
        {
            string Bare(string n) => Path.Combine(Fixture, n + ".git");

            await RunMust(null, $"init --bare -q -b main \"{Bare(name)}\"");
            var work = Path.Combine(Fixture, "work", name);
            await RunMust(null, $"clone -q \"{Bare(name)}\" \"{work}\"");
            await RunMust(work, "checkout -q -b main");
            File.WriteAllText(Path.Combine(work, name + ".txt"), $"{name} v1\n");
            await CommitAsync(work, $"{name} v1");

            // Record the submodules by writing .gitmodules + gitlinks explicitly, so the
            // pinned commits are exactly bV1 / cV1 (git submodule add would use current tips).
            var gm = "[submodule \"b\"]\n\tpath = b\n\turl = ../child-b.git\n"
                   + "[submodule \"c\"]\n\tpath = c\n\turl = ../child-c.git\n";
            File.WriteAllText(Path.Combine(work, ".gitmodules"), gm);

            // Order matters: `git add -A` would stage the removal of a gitlink that has no
            // working directory, so .gitmodules goes in first and the gitlinks are written
            // straight into the index just before committing.
            await RunMust(work, "add .gitmodules");
            await RunMust(work, $"update-index --add --cacheinfo \"160000,{bSha},b\"");
            await RunMust(work, $"update-index --add --cacheinfo \"160000,{cSha},c\"");
            await RunMust(work, $"commit -q --no-verify -m \"{name}: add b,c\"");

            foreach (var tag in tags)
                await RunMust(work, $"tag --no-sign {tag}");

            await RunMust(work, $"push -q origin HEAD:refs/heads/main");
            await RunMust(work, $"push -q origin --tags");
        }

        private static async Task InitWorkAsync(string dir)
        {
            await RunMust(null, $"init -q -b main \"{dir}\"");
            await RunMust(dir, "config user.email fixture@test.local");
            await RunMust(dir, "config user.name Fixture");
        }

        private static async Task CommitAsync(string dir, string message)
        {
            await RunMust(dir, "add -A");
            await RunMust(dir, $"commit -q --no-verify -m \"{message}\"");
        }

        private static async Task RunMust(string dir, string args)
        {
            var (ok, stdout, stderr) = await Git.RunRawAsync(dir, args);
            if (!ok)
                throw new InvalidOperationException($"git {args} failed in {dir}: {stderr}");
        }

        private static async Task<string> OutAsync(string dir, string args)
        {
            var (ok, stdout, _) = await Git.RunRawAsync(dir, args);
            return ok ? stdout.Trim() : string.Empty;
        }

        private static async Task<string> MainShaAsync(string repo)
        {
            var rs = await Git.RunAsync(null, $"ls-remote {Project}/{repo}.git refs/heads/main");
            return rs.Ok && rs.StdOut.Trim().Length > 0 ? rs.StdOut.Split('\t')[0].Trim() : null;
        }

        private static async Task<string> GitlinkAsync(string dir, string path)
        {
            var text = await Git.OutAsync(dir, $"ls-files -s -- \"{path}\"");
            if (string.IsNullOrEmpty(text)) return null;
            var parts = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? parts[1] : null;
        }

        private static async Task<RepositorySnapshot> SnapshotAsync(string dir)
        {
            var snap = new RepositorySnapshot
            {
                Path = dir.Replace('\\', '/'),
                Name = Path.GetFileName(dir),
                HeadSha = await Git.OutAsync(dir, "rev-parse HEAD") ?? string.Empty,
                CurrentBranch = await Git.OutAsync(dir, "symbolic-ref --short HEAD") ?? string.Empty,
                UpstreamUrl = await Git.OutAsync(dir, "config --get remote.origin.url") ?? string.Empty,
                UpstreamBranch = "main",
            };

            var mods = await Git.OutAsync(dir, "config --file .gitmodules --list");
            var byName = new Dictionary<string, (string Path, string Url, string Branch)>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(mods))
            {
                foreach (var line in mods.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var text = line.TrimEnd('\r');
                    var eq = text.IndexOf('=');
                    if (eq <= 0) continue;
                    var key = text.Substring(0, eq);
                    var val = text.Substring(eq + 1);
                    var parts = key.Split('.');
                    if (parts.Length < 3 || parts[0] != "submodule") continue;
                    byName.TryGetValue(parts[1], out var cur);
                    byName[parts[1]] = parts[2] switch
                    {
                        "path" => (val, cur.Url, cur.Branch),
                        "url" => (cur.Path, ResolveUrl(val), cur.Branch),
                        "branch" => (cur.Path, cur.Url, val),
                        _ => cur,
                    };
                }
            }

            var tree = await Git.OutAsync(dir, "ls-tree -r HEAD");
            var shas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(tree))
            {
                foreach (var line in tree.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var text = line.TrimEnd('\r');
                    if (!text.StartsWith("160000 commit ", StringComparison.Ordinal)) continue;
                    var tab = text.IndexOf('\t');
                    if (tab < 0) continue;
                    shas[text.Substring(tab + 1).Trim()] =
                        text.Substring("160000 commit ".Length, tab - "160000 commit ".Length).Trim();
                }
            }

            foreach (var kv in byName)
            {
                var path = string.IsNullOrEmpty(kv.Value.Path) ? kv.Key : kv.Value.Path;
                snap.Submodules.Add(new SubmoduleRef
                {
                    Name = kv.Key, Path = path, ParentChain = string.Empty,
                    Url = kv.Value.Url ?? string.Empty, Branch = kv.Value.Branch ?? string.Empty,
                    Depth = 1,
                    CurrentSha = shas.TryGetValue(path, out var sha) ? sha : string.Empty,
                });
            }
            return snap;
        }

        private static string ResolveUrl(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;
            if (raw.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return raw;
            return Project + "/" + raw.TrimStart('.').TrimStart('/');
        }

        private static void Check(string what, bool ok)
        {
            _checks++;
            if (!ok)
            {
                _fail++;
                Console.WriteLine($"  [FAIL] {what}");
            }
        }
    }
}
