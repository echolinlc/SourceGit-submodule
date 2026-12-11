using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Batch;

namespace P5Verify
{
    internal sealed class CachedProbe : IBatchProbe
    {
        public async Task<IReadOnlyList<RemoteRef>> ListRemoteRefsAsync(string url, CancellationToken ct = default)
        {
            if (_cache.TryGetValue(url, out var hit))
                return hit;
            var rs = await Git.RunAsync(null, $"ls-remote \"{url}\"");
            var list = new List<RemoteRef>();
            if (rs.Ok)
                foreach (var raw in rs.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var p = raw.TrimEnd('\r').Split('\t');
                    if (p.Length == 2)
                        list.Add(new RemoteRef { Sha = p[0].Trim(), Name = p[1].Trim() });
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
    }

    internal static class Program
    {
        // Hermetic: build the tag sets locally instead of depending on a demo server that
        // dies under load. The assertions derive their expectations from the tags found,
        // so the same checks apply.
        private static readonly string Fixture = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p5fixture-" + DateTime.Now.ToString("HHmmss");
        private static string Project => "file:///" + Fixture.Replace('\\', '/');
        private static readonly string Sandbox = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p5sandbox-" + DateTime.Now.ToString("HHmmss");
        private static int _fail;

        private static async Task<int> Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== P5 verification: tag auto-bump (�?�?�?+1) ===\n");

            await BuildFixtureAsync();
            PartUnit_RealDemoTags();
            await PartPlanGatingAsync();
            await PartEndToEndTagAsync();
            await PartConflictBlocksAsync();

            Console.WriteLine();
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        // ------------------------------------------------------------------- unit

        /// <summary>
        /// Two parents that each carry submodules "b" and "c", plus the child repositories
        /// they point at. Tags mirror the shapes the checks expect:
        /// parent-a reaches v1.2.0, parent-b reaches v2.0.2.
        /// </summary>
        private static async Task BuildFixtureAsync()
        {
            var full = Path.GetFullPath(Fixture);
            if (!full.StartsWith(@"E:\ai_test\SourceGit-submodule\test\fixtures\", StringComparison.OrdinalIgnoreCase) ||
                !full.Contains("_p5fixture", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"refusing to reset {full}");

            Directory.CreateDirectory(full);
            var work = Path.Combine(full, "work");
            Directory.CreateDirectory(work);

            string Bare(string n) => Path.Combine(full, n + ".git");

            // children
            var v1Shas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, file, tags) in new[]
                     {
                         ("child-b", "b.txt", new[] { "b-v1.0.0", "b-v1.2.0" }),
                         ("child-c", "c.txt", new[] { "c-v1.0.0", "c-v1.0.1" }),
                     })
            {
                await RunMust(null, $"init --bare -q -b main \"{Bare(name)}\"");
                var w = Path.Combine(work, name);
                await InitWorkAsync(w);
                File.WriteAllText(Path.Combine(w, file), name + " v1\n");
                await CommitAsync(w, name + " v1");
                v1Shas[name] = (await OutAsync(w, "rev-parse HEAD")).Trim();

                await RunMust(w, $"remote add origin \"{Bare(name)}\"");
                await RunMust(w, $"tag --no-sign {tags[0]}");
                await RunMust(w, "push -q origin HEAD:refs/heads/main");
                await RunMust(w, $"push -q origin refs/tags/{tags[0]}");

                File.WriteAllText(Path.Combine(w, file), name + " v2\n");
                await CommitAsync(w, name + " v2");
                await RunMust(w, $"tag --no-sign {tags[^1]}");
                await RunMust(w, "push -q origin HEAD:refs/heads/main");
                await RunMust(w, $"push -q origin refs/tags/{tags[^1]}");
            }

            // The parents pin the children's FIRST commit, so "update to latest" has real
            // work to do (otherwise there would be no tag plan to preview).
            var bTip = v1Shas["child-b"];
            var cTip = v1Shas["child-c"];

            foreach (var (name, tags, file) in new[]
                     {
                         ("parent-a", new[] { "v1.0.0", "v1.0.1", "v1.1.0", "v1.2.0" }, "pa.txt"),
                         ("parent-b", new[] { "v2.0.0", "v2.0.1", "v2.0.2" }, "pb.txt"),
                     })
            {
                await RunMust(null, $"init --bare -q -b main \"{Bare(name)}\"");
                var w = Path.Combine(work, name);
                await RunMust(null, $"clone -q \"{Bare(name)}\" \"{w}\"");
                await RunMust(w, "checkout -q -b main");
                File.WriteAllText(Path.Combine(w, file), name + " v1\n");
                await CommitAsync(w, name + " v1");

                File.WriteAllText(Path.Combine(w, ".gitmodules"),
                    "[submodule \"b\"]\n\tpath = b\n\turl = ../child-b.git\n" +
                    "[submodule \"c\"]\n\tpath = c\n\turl = ../child-c.git\n");

                // .gitmodules first: `git add -A` would otherwise stage the removal of a
                // gitlink that has no working directory.
                await RunMust(w, "add .gitmodules");
                await RunMust(w, $"update-index --add --cacheinfo \"160000,{bTip},b\"");
                await RunMust(w, $"update-index --add --cacheinfo \"160000,{cTip},c\"");
                await RunMust(w, $"commit -q --no-verify -m \"{name}: add b,c\"");

                foreach (var tag in tags)
                    await RunMust(w, $"tag --no-sign {tag}");

                await RunMust(w, "push -q origin HEAD:refs/heads/main");
                await RunMust(w, "push -q origin --tags");
            }

            Console.WriteLine($"[fixture] built at {full}\n");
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
            var rs = await Git.RunAsync(dir, args);
            if (!rs.Ok)
                throw new InvalidOperationException($"git {args} failed in {dir}: {rs.StdErr}");
        }

        private static async Task<string> OutAsync(string dir, string args)
        {
            var rs = await Git.RunAsync(dir, args);
            return rs.Ok ? rs.StdOut : string.Empty;
        }

        private static TagRef T(string name) => new() { Name = name };

        private static void PartUnit_RealDemoTags()
        {
            Console.WriteLine("--- real demo tag sets ---");

            // parent-a: v1.0.0 v1.0.1 v1.1.0 v1.2.0
            var parentA = new List<TagRef> { T("v1.0.0"), T("v1.0.1"), T("v1.1.0"), T("v1.2.0") };
            var latestA = VersionBumper.Latest(parentA);
            Console.WriteLine($"    parent-a latest = {latestA}");
            Check("real tags: parent-a latest is v1.2.0", latestA?.ToString() == "v1.2.0");

            var candA = VersionBumper.Candidates(latestA, parentA);
            Console.WriteLine("    candidates: " + string.Join("  ", candA.Select(c => $"{c.Label}->{c.Tag}{(c.Conflict ? "(冲突)" : "")}")));
            Check("parent-a �?1 -> v1.2.1", candA.First(c => c.Bump == VersionBump.Patch).Tag == "v1.2.1");
            Check("parent-a �?1 -> v1.3.0", candA.First(c => c.Bump == VersionBump.Minor).Tag == "v1.3.0");
            Check("parent-a �?1 -> v2.0.0", candA.First(c => c.Bump == VersionBump.Major).Tag == "v2.0.0");

            // parent-b: v2.0.0 v2.0.1 v2.0.2
            var parentB = new List<TagRef> { T("v2.0.0"), T("v2.0.1"), T("v2.0.2") };
            var latestB = VersionBumper.Latest(parentB);
            var candB = VersionBumper.Candidates(latestB, parentB);
            Console.WriteLine($"    parent-b latest = {latestB}");
            Console.WriteLine("    candidates: " + string.Join("  ", candB.Select(c => $"{c.Label}->{c.Tag}")));
            Check("real tags: parent-b latest is v2.0.2", latestB?.ToString() == "v2.0.2");
            Check("parent-b �?1 -> v2.0.3", candB.First(c => c.Bump == VersionBump.Patch).Tag == "v2.0.3");
            Check("parent-b �?1 -> v2.1.0", candB.First(c => c.Bump == VersionBump.Minor).Tag == "v2.1.0");
            Check("parent-b �?1 -> v3.0.0", candB.First(c => c.Bump == VersionBump.Major).Tag == "v3.0.0");

            // semantic ordering must beat string ordering
            var tricky = new List<TagRef> { T("v1.9.0"), T("v1.10.0"), T("v1.2.0") };
            Check("ordering is semantic (v1.10.0 > v1.9.0)",
                VersionBumper.Latest(tricky)?.ToString() == "v1.10.0");

            // creation-time ordering as the alternative policy
            var byTime = new List<TagRef>
            {
                new() { Name = "v1.10.0", CreatedAtUnix = 100 },
                new() { Name = "v1.9.0", CreatedAtUnix = 900 },
            };
            Check("ordering can switch to creation time",
                VersionBumper.Latest(byTime, new VersionPolicy { Ordering = VersionOrdering.CreatedAt })?.ToString() == "v1.9.0");

            // pre-release handling
            var pre = VersionParser.Parse("v1.0.2-rc1");
            Check("pre-release suffix parsed", pre != null && pre.Suffix == "-rc1" && pre.Patch == 2);
            Check("release sorts above its pre-release",
                VersionParser.Parse("v1.0.2").CompareTo(VersionParser.Parse("v1.0.2-rc1")) > 0);
            Check("bump strips pre-release (v1.0.2-rc1 �?1 -> v1.0.3)",
                VersionBumper.Bump(pre, VersionBump.Patch)?.ToString() == "v1.0.3");

            // non-matching tags are ignored, not fatal
            var noisy = new List<TagRef> { T("nightly"), T("build-7"), T("v1.0.0") };
            Check("unparseable tags are ignored", VersionBumper.Latest(noisy)?.ToString() == "v1.0.0");
            Check("no parseable tag -> null latest", VersionBumper.Latest([T("nightly")]) == null);
            Console.WriteLine();
        }

        // ---------------------------------------------------------------- gating

        private static async Task PartPlanGatingAsync()
        {
            Console.WriteLine("--- preview gating: must pick a bump level before executing ---");
            var repo = Path.Combine(await FreshSandboxAsync("gating"), "parent-a");
            var snap = await SnapshotAsync(repo);
            var probe = new CachedProbe();

            var baseVersion = VersionBumper.Latest(snap.Tags);
            Console.WriteLine($"    repo tags: {string.Join(" ", snap.Tags.Select(t => t.Name))}");
            Console.WriteLine($"    detected latest = {baseVersion}");

            var request = new BatchRequest
            {
                Repositories = [snap.Path],
                SubmoduleNames = ["c"],
                Operation = BatchOperation.UpdateLatestAndLock,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                TagAfterLock = true,
                CommitAuthorName = "Batch Bot",
                CommitAuthorEmail = "batch@test.local",
            };

            var plan = await BatchPlanner.PlanAsync(request, [snap], probe);
            Console.WriteLine($"    tag plans: {plan.TagPlans.Count}, latest={plan.TagPlans.FirstOrDefault()?.CurrentTag}");
            Check("one tag plan produced for the selected outermost repo", plan.TagPlans.Count == 1);
            Check("latest tag matches the repository's newest tag (derived, not hardcoded)",
                baseVersion != null && plan.TagPlans[0].CurrentTag == baseVersion.Original);
            Check("BLOCKED while no bump level is chosen", !plan.CanExecute);

            request.TagBumpByRepo[snap.Path] = VersionBump.Minor;
            var plan2 = await BatchPlanner.PlanAsync(request, [snap], probe);
            var expectedMinor = VersionBumper.Bump(baseVersion, VersionBump.Minor)?.ToString();
            Console.WriteLine($"    �?1 -> {expectedMinor}");
            Check("allowed once �?1 is chosen", plan2.CanExecute);
            Check("resolved tag equals �?1 of the detected base", plan2.TagPlans[0].ResolvedTag == expectedMinor);

            // a repository with no work should not get a tag plan
            var requestNoWork = new BatchRequest
            {
                Repositories = [snap.Path],
                SubmoduleNames = ["nonexistent-name"],
                Operation = BatchOperation.UpdateLatestAndLock,
                TagAfterLock = true,
                TagBumpByRepo = { [snap.Path] = VersionBump.Minor },
            };
            var planNoWork = await BatchPlanner.PlanAsync(requestNoWork, [snap], probe);
            Check("no tag plan when the repository has no work", planNoWork.TagPlans.Count == 0);
            Console.WriteLine();
        }

        // ------------------------------------------------------------- end to end

        private static async Task PartEndToEndTagAsync()
        {
            Console.WriteLine("--- end to end: lock + tag �?1 ---");
            var repo = Path.Combine(await FreshSandboxAsync("e2e"), "parent-a");
            var snap = await SnapshotAsync(repo);
            var probe = new CachedProbe();
            var expectedTag = VersionBumper.Bump(VersionBumper.Latest(snap.Tags), VersionBump.Minor)?.ToString();
            Console.WriteLine($"    base={VersionBumper.Latest(snap.Tags)}  �?1 -> {expectedTag}");

            var request = new BatchRequest
            {
                Repositories = [snap.Path],
                SubmoduleNames = ["c"],
                Operation = BatchOperation.UpdateLatestAndLock,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                TagAfterLock = true,
                TagBumpByRepo = { [snap.Path] = VersionBump.Minor },
                CommitAuthorName = "Batch Bot",
                CommitAuthorEmail = "batch@test.local",
            };

            var plan = await BatchPlanner.PlanAsync(request, [snap], probe);
            var report = await new BatchExecutor(new ProcessBatchGitRunner()).ExecuteAsync(plan, request);
            Console.WriteLine($"    {report.Summary()}");
            foreach (var r in report.Results)
                Console.WriteLine($"      {r.RepoName} {r.Status} tags=[{string.Join(",", r.Tags)}] commits={r.Commits.Count}");

            Check("execution succeeded", report.SuccessCount == 1);
            Check("verification found no mismatch (tag included)", report.VerifyFailures.Count == 0);
            Check($"tag {expectedTag} was created", report.Results[0].Tags.Contains(expectedTag));

            var head = await Git.OutAsync(repo, "rev-parse HEAD");
            var tagged = await Git.OutAsync(repo, $"rev-parse refs/tags/{expectedTag}");
            Check("tag points at the lock commit", !string.IsNullOrEmpty(tagged) && tagged == head);

            var list = await Git.OutAsync(repo, "tag -l");
            Console.WriteLine("    tags now: " + (list ?? "").Replace("\n", " ").Replace("\r", ""));
            Check($"tag list contains {expectedTag}", (list ?? "").Contains(expectedTag));
            Console.WriteLine();
        }

        private static async Task PartConflictBlocksAsync()
        {
            Console.WriteLine("--- conflict: candidate tag already exists -> blocked ---");
            var repo = Path.Combine(await FreshSandboxAsync("conflict"), "parent-a");

            // With semantic ordering a freshly created tag would BECOME the new base,
            // so its bump could never collide. Conflicts arise when the base is not the
            // numerically highest tag �?e.g. creation-time ordering with a late, lower tag.
            var probe = new CachedProbe();

            // (1) unit level: the candidate flag itself
            var baseV = VersionParser.Parse("v1.2.1");
            var existing = new List<TagRef> { T("v1.2.1"), T("v1.3.0") };
            var cands = VersionBumper.Candidates(baseV, existing);
            Console.WriteLine("    candidates vs existing {v1.2.1, v1.3.0}: " +
                string.Join("  ", cands.Select(c => $"{c.Label}->{c.Tag}{(c.Conflict ? "(冲突)" : "")}")));
            Check("�?1 collides with an existing v1.3.0 -> conflict flagged",
                cands.First(c => c.Bump == VersionBump.Minor).Conflict);
            Check("�?1 v1.2.2 is free", !cands.First(c => c.Bump == VersionBump.Patch).Conflict);
            Check("�?1 v2.0.0 is free", !cands.First(c => c.Bump == VersionBump.Major).Conflict);

            // (2) plan level: creation-time ordering makes a lower version the base
            var snap = await SnapshotAsync(repo);
            snap.Tags.Clear();
            snap.Tags.Add(new TagRef { Name = "v1.2.1", CreatedAtUnix = 2000 }); // newest by time
            snap.Tags.Add(new TagRef { Name = "v1.3.0", CreatedAtUnix = 1000 }); // numerically higher

            var request = new BatchRequest
            {
                Repositories = [snap.Path],
                SubmoduleNames = ["c"],
                Operation = BatchOperation.UpdateLatestAndLock,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                TagAfterLock = true,
                TagBumpByRepo = { [snap.Path] = VersionBump.Minor },
                VersionPolicy = new VersionPolicy { Ordering = VersionOrdering.CreatedAt },
                CommitAuthorName = "Batch Bot",
                CommitAuthorEmail = "batch@test.local",
            };

            var plan = await BatchPlanner.PlanAsync(request, [snap], probe);
            var minor = plan.TagPlans[0].Candidates.First(c => c.Bump == VersionBump.Minor);
            Console.WriteLine($"    base(by time)={plan.TagPlans[0].CurrentTag}  �?1 -> {minor.Tag}  conflict={minor.Conflict}");
            Check("base is the newest-by-time tag", plan.TagPlans[0].CurrentTag == "v1.2.1");
            Check("existing candidate is flagged as a conflict", minor.Conflict);
            Check("execution is BLOCKED on conflict", !plan.CanExecute);

            // picking a non-conflicting level unblocks it
            request.TagBumpByRepo[snap.Path] = VersionBump.Patch;
            var plan2 = await BatchPlanner.PlanAsync(request, [snap], probe);
            Console.WriteLine($"    �?1 -> {plan2.TagPlans[0].ResolvedTag}");
            Check("choosing a free level (�?1 -> v1.2.2) unblocks", plan2.CanExecute);
            Console.WriteLine();
        }

        // ---------------------------------------------------------------- helpers

        private static int _sandboxSeq;
        private static readonly string _runId = DateTime.Now.ToString("HHmmss");

        /// <summary>
        /// A unique sandbox per part. Sharing one directory made a failed delete turn
        /// into a silently failed clone, which then produced misleading results.
        /// </summary>
        private static async Task<string> FreshSandboxAsync(string label)
        {
            var dir = Path.Combine(Sandbox, $"{label}-{_runId}-{++_sandboxSeq}");
            Directory.CreateDirectory(dir);

            var rs = await Git.RunAsync(null, $"clone -q {Project}/parent-a.git \"{Path.Combine(dir, "parent-a")}\"");
            if (!rs.Ok)
                throw new InvalidOperationException($"clone failed for '{label}': {rs.Error}");

            return dir;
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

            var tags = await Git.OutAsync(dir, "tag -l --format=%(refname:short)|%(creatordate:unix)");
            if (!string.IsNullOrEmpty(tags))
            {
                foreach (var line in tags.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = line.TrimEnd('\r').Split('|');
                    if (parts.Length < 1 || string.IsNullOrWhiteSpace(parts[0]))
                        continue;
                    long.TryParse(parts.Length > 1 ? parts[1] : "0", out var ts);
                    snap.Tags.Add(new TagRef { Name = parts[0].Trim(), CreatedAtUnix = ts });
                }
            }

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
            if (!ok) _fail++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }
    }
}
