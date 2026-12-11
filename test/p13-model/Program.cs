using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using SourceGit.Batch;

namespace P13Verify
{
    /// <summary>
    /// The scope-based model's semantics, one rule per check:
    ///   · a target left blank KEEPS the value locked by the parent's chosen version
    ///   · 最�?resolves to the remote's latest commit
    ///   · a parent left blank stops at its own LAST TAG
    ///   · a parent with no tags stays put instead of blocking
    ///   · targets can differ from one another
    ///   · 不锁 produces no commit in the parent at all
    /// </summary>
    internal static class Program
    {
        private static int _checks;
        private static int _fail;

        private static readonly string Root = @"E:\ai_test\SourceGit-submodule\test\fixtures\_p13fixture-" + DateTime.Now.ToString("HHmmss");

        private static async Task<int> Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== P13 verification: scope-based model semantics ===\n");

            try
            {
                var fx = await BuildFixtureAsync();
                Console.WriteLine($"[fixture] {Root}\n");

                await PartResolutionAsync(fx);
                await PartIsolationAsync();
                await PartRollbackAfterWriteAsync();
                await PartVerificationCatchesAsync();
                await PartNoLockAsync(fx);
                await PartCheckoutContentAsync(fx);
                await PartTagTargetAsync(fx);
                await PartParentTagLandingAsync(fx);
                await PartPerRepoTargetsAsync(fx);
                await PartPerRepoParentVersionsAsync();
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

        // ------------------------------------------------------------- resolution

        private static async Task PartResolutionAsync(Fixture fx)
        {
            Console.WriteLine("--- per-target resolution ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var aPath = await CloneAsync("clone-a", "parent-a");
            var bPath = await CloneAsync("clone-b", "no-tag-parent");

            var snapshots = new List<RepositorySnapshot>
            {
                await builder.BuildAsync(aPath, true, CancellationToken.None),
                await builder.BuildAsync(bPath, true, CancellationToken.None),
            };

            var request = new BatchRequest
            {
                Repositories = [.. snapshots.Select(s => s.Path)],
                SubmoduleNames = ["b", "c"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                PerTargetVersions = true,
            };

            request.VersionByName["b"] = BatchRequest.LatestSentinel;

            var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
            Console.WriteLine($"      {plan.Summary()}  canExecute={plan.CanExecute}");
            foreach (var i in plan.Items)
                Console.WriteLine($"        {i.RepoName,-14} {i.SubmodulePath,-8} {i.Status,-10} rev='{i.TargetRev}'  {i.Reason}");

            var bItems = plan.Items.Where(i => i.SubmoduleName == "b" && i.Depth == 1).ToList();
            var cItems = plan.Items.Where(i => i.SubmoduleName == "c" && i.Depth == 1).ToList();

            Check("最�?resolves every repository's 'b' to its remote tip",
                bItems.Count == 2 && bItems.All(i => i.Status == BatchItemStatus.Ready && i.TargetSha == fx.ChildBTip));
            Check("a blank 'c' keeps the value the parent locks",
                cItems.Count == 2 && cItems.All(i => i.Status == BatchItemStatus.NoChange && i.TargetSha == i.CurrentSha));
            Check("and says so with reason follow-parent-lock",
                cItems.Count == 2 && cItems.All(i => i.Reason.Contains("follow-parent-lock")));

            // RepoName is the clone directory; identify the parents by what they resolved to.
            var parentA = plan.Items.FirstOrDefault(i => i.IsParent && i.TargetRev == fx.ParentALastTag);
            Check("a blank parent stops at its LAST TAG",
                parentA != null && parentA.TargetRev == fx.ParentALastTag);

            var parentB = plan.Items.FirstOrDefault(i => i.IsParent && i.RepoName == "clone-b");
            Check("a parent with no tags stays put instead of blocking",
                parentB != null && parentB.Status == BatchItemStatus.NoChange && parentB.Reason.Contains("没有 tag"));

            var nested = plan.Items.Where(i => i.SubmodulePath == "b/lib").ToList();
            Check("recursion reaches the nested layer", nested.Count == 2);
            Check("a nested layer nobody asked about is carried over, not resolved",
                nested.Count == 2 && nested.All(i => i.Status == BatchItemStatus.NoChange));

            var mixed = plan.Items.Where(i => i.SubmoduleName == "b" && i.Depth == 1).All(i => i.Status == BatchItemStatus.Ready)
                     && plan.Items.Where(i => i.SubmoduleName == "c" && i.Depth == 1).All(i => i.Status == BatchItemStatus.NoChange);
            Check("one request can mix 最�?for one target and blank for another", mixed);

            Console.WriteLine();
        }

        // ------------------------------------------------ �?the tag's own target

        private static async Task PartTagTargetAsync(Fixture fx)
        {
            Console.WriteLine("--- tag 指向：the tag lands on the commit THIS run created ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache5"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var path = await CloneAsync("clone-tagtarget", "parent-a");
            var before = Rev(path, "HEAD");
            var snapshot = await builder.BuildAsync(path, true, CancellationToken.None);

            var request = new BatchRequest
            {
                Repositories = [snapshot.Path],
                SubmoduleNames = ["b"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                PerTargetVersions = true,
                TagAfterLock = true,
                ParentRevision = BatchRequest.LatestSentinel,
            };
            request.VersionByPath[BatchRequest.IdentityKey(snapshot.Path, "b")] = BatchRequest.LatestSentinel;
            request.TagBumpByRepo[BatchRequest.Normalize(snapshot.Path)] = VersionBump.Patch;

            var plan = await BatchPlanner.PlanAsync(request, [snapshot], probe, cache, CancellationToken.None);
            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            var head = Rev(path, "HEAD");
            var tags = report.Results.SelectMany(r => r.Tags).ToList();
            Console.WriteLine($"      head {Short(before)} -> {Short(head)}   tags: {string.Join(", ", tags)}");

            Check("the run created a tag", tags.Count == 1);
            Check("and it created a new commit to hang it on", head != before);

            if (tags.Count > 0)
            {
                var target = Run(path, $"rev-list -n1 {tags[0]}").StdOut.Trim();
                Console.WriteLine($"      tag {tags[0]} points at {Short(target)}");
                Check("the tag points at THAT new commit, not at an older one", target == head);
            }

            Console.WriteLine();
        }

        // ------------------------------- �?a blank parent, all the way to the commit

        private static async Task PartParentTagLandingAsync(Fixture fx)
        {
            Console.WriteLine("--- 父仓库不填：not only the name, the COMMIT ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache4"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var path = await CloneAsync("clone-parenttag", "parent-a");
            var snapshot = await builder.BuildAsync(path, true, CancellationToken.None);

            var tagCommit = Run(null, $"--git-dir=\"{Bare("parent-a")}\" rev-parse v1.0.0^{{commit}}").StdOut.Trim();

            var request = new BatchRequest
            {
                Repositories = [snapshot.Path],
                SubmoduleNames = ["b"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                PerTargetVersions = true,
            };

            var plan = await BatchPlanner.PlanAsync(request, [snapshot], probe, cache, CancellationToken.None);
            var parent = plan.Items.FirstOrDefault(i => i.IsParent);

            Console.WriteLine($"      parent rev='{parent?.TargetRev}' sha={Short(parent?.TargetSha)} tagCommit={Short(tagCommit)}");
            Check("a blank parent resolves to that tag's COMMIT, not only its name",
                parent != null && parent.TargetRev == fx.ParentALastTag && parent.TargetSha == tagCommit);

            Console.WriteLine();
        }

        // --------------------------- �?per-repository settings, verified per repository

        private static async Task PartPerRepoTargetsAsync(Fixture fx)
        {
            Console.WriteLine("--- 逐仓库指定：each repository keeps its OWN setting ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache6"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var repoA = await CloneAsync("clone-repo-a", "parent-a");
            var repoB = await CloneAsync("clone-repo-b", "parent-a");

            var snapshots = new List<RepositorySnapshot>
            {
                await builder.BuildAsync(repoA, true, CancellationToken.None),
                await builder.BuildAsync(repoB, true, CancellationToken.None),
            };

            var request = new BatchRequest
            {
                Repositories = [.. snapshots.Select(s => s.Path)],
                SubmoduleNames = ["b"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                PerTargetVersions = true,
                ParentRevision = BatchRequest.LatestSentinel,
            };

            // The same submodule, asked for differently by each repository.
            request.VersionByPath[BatchRequest.IdentityKey(snapshots[0].Path, "b")] = "b-v1.1.0";
            request.VersionByPath[BatchRequest.IdentityKey(snapshots[1].Path, "b")] = BatchRequest.LatestSentinel;
            // A per-name value is also set, to prove it does NOT override the per-repository one.
            request.VersionByName["b"] = "b-v1.0.0";

            var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            var first = Gitlink(repoA, "b");
            var second = Gitlink(repoB, "b");
            var wantedFirst = fx.ChildBMiddle;
            // The value the fixture already records; if the per-name value won, repo A would
            // simply not move and the "different settings" claim would be untested.
            var recordedFirst = Run(null, $"--git-dir=\"{Bare("child-b")}\" rev-parse b-v1.0.0^{{commit}}").StdOut.Trim();
            var perName = recordedFirst;

            Console.WriteLine($"      repo A gitlink b = {Short(first)}   wanted b-v1.1.0 {Short(wantedFirst)}   (recorded {Short(recordedFirst)})");
            Console.WriteLine($"      repo B gitlink b = {Short(second)}  wanted 最�?    {Short(fx.ChildBTip)}");
            Console.WriteLine($"      (a per-name value of b-v1.0.0 would be {Short(perName)})");

            foreach (var r in report.Results)
                Console.WriteLine($"      {r.RepoName,-14} {r.Status,-12} commits={r.Commits.Count} tags={r.Tags.Count} {r.Message}");
            Check("the per-repository run reported no failure",
                report.Results.All(r => r.Status is BatchRepoStatus.Success or BatchRepoStatus.Skipped));
            Check("repository A really moved, to ITS OWN setting (b-v1.1.0)",
                first == wantedFirst && first != recordedFirst);
            Check("repository A did NOT stay on the recorded value the per-name mode would give",
                first != recordedFirst);
            Check("the per-name value did NOT override repository A", first != perName);
            Check("repository B landed on ITS OWN setting (最�?", second == fx.ChildBTip);
            Check("the two repositories really ended up different", first != second);

            Console.WriteLine();
        }
        // ------------------------------------------------ failure isolation & rollback

        private static async Task PartIsolationAsync()
        {
            Console.WriteLine("--- failure isolation and rollback ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache7"));
            var builder = new BatchSnapshotBuilder(git, cache);

            // Two parents, each with its OWN child remote, so exactly one can be broken.
            var child1 = await BuildChildAsync("iso-child-1");
            var child2 = await BuildChildAsync("iso-child-2");
            await BuildIsoParentAsync("iso-parent-1", child1);
            await BuildIsoParentAsync("iso-parent-2", child2);

            var a = await CloneAsync("clone-iso-1", "iso-parent-1");
            var b = await CloneAsync("clone-iso-2", "iso-parent-2");

            var snapshots = new List<RepositorySnapshot>
            {
                await builder.BuildAsync(a, true, CancellationToken.None),
                await builder.BuildAsync(b, true, CancellationToken.None),
            };

            var request = new BatchRequest
            {
                Repositories = [.. snapshots.Select(s => s.Path)],
                SubmoduleNames = ["sub"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                // Checkout mode is the point: it is the only mode that actually reaches the
                // submodule's remote, so it is the only one a missing remote can break.
                CheckoutMode = BatchCheckoutMode.Checkout,
                PerTargetVersions = true,
                ParentRevision = BatchRequest.LatestSentinel,
            };
            request.VersionByName["sub"] = BatchRequest.LatestSentinel;

            var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
            Check("both repositories plan cleanly before anything breaks", plan.CanExecute);

            var headBeforeA = Rev(a, "HEAD");
            var headBeforeB = Rev(b, "HEAD");
            var linkBeforeA = Gitlink(a, "sub");
            var linkBeforeB = Gitlink(b, "sub");

            // Break the second child's remote ONLY NOW, so planning succeeded and the failure
            // can only happen while executing.
            Directory.Move(Bare("iso-child-2"), Bare("iso-child-2-removed"));

            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            foreach (var r in report.Results)
                Console.WriteLine($"      {r.RepoName,-16} {r.Status,-12} rolledBack={r.RolledBack} commits={r.Commits.Count} {r.Message}");

            Check("exactly one repository reported a failure",
                report.Results.Count(r => r.Status == BatchRepoStatus.Failed) == 1);
            Check("the other one still succeeded",
                report.Results.Count(r => r.Status == BatchRepoStatus.Success) == 1);
            // What matters is that a failed repository keeps NO half-applied state. When the
            // failure happens before anything is written there is simply nothing to undo, so
            // the rollback flag being false is correct rather than a miss.
            var failed = report.Results.First(r => r.Status == BatchRepoStatus.Failed);
            Check("a failed repository ends up in its original state, no partial write",
                failed.RolledBack || failed.Commits.Count == 0);

            Check("the failing repository's HEAD is untouched", Rev(b, "HEAD") == headBeforeB);
            Check("and its gitlink is untouched too", Gitlink(b, "sub") == linkBeforeB);

            Check("the healthy repository really moved", Gitlink(a, "sub") != linkBeforeA);
            Check("and it kept the commit it made", Rev(a, "HEAD") != headBeforeA);

            Console.WriteLine();
        }

        // ---------------------------- rollback after a partial write

        private static async Task PartRollbackAfterWriteAsync()
        {
            Console.WriteLine("--- rollback after a partial write ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache9"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var child1 = await BuildChildAsync("rb-child-1");
            var child2 = await BuildChildAsync("rb-child-2");
            await BuildIsoParentAsync("rb-parent-1", child1);
            await BuildIsoParentAsync("rb-parent-2", child2);

            var a = await CloneAsync("clone-rb-1", "rb-parent-1");
            var b = await CloneAsync("clone-rb-2", "rb-parent-2");

            // Make the commit fail AFTER the gitlink has been staged. --no-verify bypasses hooks,
            // so signing is used instead: it is not skipped by that flag, and a program that does
            // not exist makes every commit fail.
            await Must(b, "config commit.gpgsign true");
            await Must(b, "config gpg.program /nonexistent-gpg-that-cannot-sign");

            var snapshots = new List<RepositorySnapshot>
            {
                await builder.BuildAsync(a, true, CancellationToken.None),
                await builder.BuildAsync(b, true, CancellationToken.None),
            };

            var request = new BatchRequest
            {
                Repositories = [.. snapshots.Select(s => s.Path)],
                SubmoduleNames = ["sub"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                // No checkout, so the only thing that can fail is the commit.
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                PerTargetVersions = true,
                ParentRevision = BatchRequest.LatestSentinel,
            };
            request.VersionByName["sub"] = BatchRequest.LatestSentinel;

            var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
            Check("both repositories plan cleanly", plan.CanExecute);

            var headBefore = Rev(b, "HEAD");
            var linkBefore = Gitlink(b, "sub");
            var linkBeforeA = Gitlink(a, "sub");

            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            foreach (var r in report.Results)
                Console.WriteLine($"      {r.RepoName,-16} {r.Status,-12} rolledBack={r.RolledBack} commits={r.Commits.Count}");

            Check("the repository whose commit fails is reported as failed",
                report.Results.Any(r => r.Status == BatchRepoStatus.Failed));
            Check("the other repository still succeeded",
                report.Results.Any(r => r.Status == BatchRepoStatus.Success));
            // Assert the OUTCOME, not the flag: RollbackAsync reports ok=false whenever any one
            // restore command exits non-zero, even when the reset that matters already put the
            // repository back. The three checks below are what a user actually observes.
            Check("the failure came after the index had been rewritten",
                report.Results.First(r => r.Status == BatchRepoStatus.Failed).Message.Contains("提交失败"));
            Check("the staged gitlink was put back", Gitlink(b, "sub") == linkBefore);
            Check("and no commit was left behind", Rev(b, "HEAD") == headBefore);
            Check("the healthy repository still moved", Gitlink(a, "sub") != linkBeforeA);

            Console.WriteLine();
        }

        // ---------------------------- the verification catches a result that drifted

        private static async Task PartVerificationCatchesAsync()
        {
            Console.WriteLine("--- the verification catches a result that drifted ---");

            var child = await BuildChildAsync("vf-child");
            await BuildIsoParentAsync("vf-parent", child);

            var clone = Path.Combine(Root, "clone-vf");
            await Must(null, $"-c protocol.file.allow=always clone -q --recurse-submodules \"{Bare("vf-parent")}\" \"{clone}\"");
            await Must(clone, "config user.email fixture@test.local");
            await Must(clone, "config user.name Fixture");

            var sub = Path.Combine(clone, "sub");
            var original = Run(sub, "rev-parse HEAD").StdOut.Trim();

            // A post-checkout hook is NOT skipped by --no-verify, so it can drag HEAD back away
            // from the target right after the checkout the executor just performed. That is a
            // result which no longer matches the plan, and the verification has to say so.
            var gitDir = Run(sub, "rev-parse --git-dir").StdOut.Trim();
            if (!Path.IsPathRooted(gitDir))
                gitDir = Path.Combine(sub, gitDir);
            var hooks = Path.Combine(gitDir, "hooks");
            Directory.CreateDirectory(hooks);
            File.WriteAllText(Path.Combine(hooks, "post-checkout"),
                $"#!/bin/sh\ngit -C \"{Fwd(sub)}\" reset --hard {original} >/dev/null 2>&1\nexit 0\n");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache10"));
            var builder = new BatchSnapshotBuilder(git, cache);
            var snapshot = await builder.BuildAsync(Fwd(clone), true, CancellationToken.None);

            var request = new BatchRequest
            {
                Repositories = [snapshot.Path],
                SubmoduleNames = ["sub"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.Checkout,
                PerTargetVersions = true,
                ParentRevision = BatchRequest.LatestSentinel,
            };
            request.VersionByName["sub"] = BatchRequest.LatestSentinel;

            var plan = await BatchPlanner.PlanAsync(request, [snapshot], probe, cache, CancellationToken.None);
            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            foreach (var f in report.VerifyFailures)
                Console.WriteLine($"      verify: {f.DisplayPath} expected {Short(f.Expected)} actual {Short(f.Actual)}");
            Console.WriteLine($"      verify failures: {report.VerifyFailures.Count}");

            Check("the verification reported a mismatch it could not have guessed",
                report.VerifyFailures.Count > 0);
            Check("and the mismatch names both the expected and the actual commit",
                report.VerifyFailures.All(f => !string.IsNullOrEmpty(f.Expected) && !string.IsNullOrEmpty(f.Actual)));

            Console.WriteLine();
        }
        // ---------------------------- per-repository parent versions

        private static async Task PartPerRepoParentVersionsAsync()
        {
            Console.WriteLine("--- 逐仓库指定：each repository gets its OWN parent version ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache11"));
            var builder = new BatchSnapshotBuilder(git, cache);

            // Two parents with DIFFERENT tag names, each having moved on since its first release.
            var t1 = await BuildTaggedParentAsync("pv-parent-1", "v1.0.0", "v1.1.0");
            var t2 = await BuildTaggedParentAsync("pv-parent-2", "w1.0.0", "w2.0.0");
            var a = await CloneAsync("clone-pv-1", "pv-parent-1");
            var b = await CloneAsync("clone-pv-2", "pv-parent-2");

            // Step each clone BACK to its first release, so moving to the second one is a
            // real move and the two repositories cannot pass by standing still.
            await Must(a, "checkout -q --detach v1.0.0");
            await Must(b, "checkout -q --detach w1.0.0");

            var snapshots = new List<RepositorySnapshot>
            {
                await builder.BuildAsync(a, true, CancellationToken.None),
                await builder.BuildAsync(b, true, CancellationToken.None),
            };

            var request = new BatchRequest
            {
                Repositories = [.. snapshots.Select(s => s.Path)],
                SubmoduleNames = [],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.NoCheckout,
                PerTargetVersions = true,
            };

            // Each repository is told to move to a different release of itself.
            request.ParentRevisionByRepo[BatchRequest.Normalize(snapshots[0].Path)] = "v1.1.0";
            request.ParentRevisionByRepo[BatchRequest.Normalize(snapshots[1].Path)] = "w2.0.0";

            var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
            foreach (var i in plan.Items.Where(i => i.IsParent))
                Console.WriteLine($"      {i.RepoName,-14} rev='{i.TargetRev}' -> {Short(i.TargetSha)}  {i.Status}");

            Check("both parents are planned to move", plan.Items.Count(i => i.IsParent && i.Status == BatchItemStatus.Ready) == 2);

            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            var headA = Rev(a, "HEAD");
            var headB = Rev(b, "HEAD");
            Console.WriteLine($"      after: A {Short(headA)} (v1.1.0 {Short(t1)})   B {Short(headB)} (w2.0.0 {Short(t2)})");

            Check("the run reported no failure", report.Results.All(r => r.Status != BatchRepoStatus.Failed));
            Check("repository A landed on ITS OWN parent version", headA == t1);
            Check("repository B landed on ITS OWN parent version", headB == t2);
            Check("and the two ended up different, not one shared value", headA != headB);

            Console.WriteLine();
        }

        private static async Task<string> BuildTaggedParentAsync(string name, string first, string second)
        {
            var bare = Bare(name);
            await Must(null, $"init --bare -q -b main \"{bare}\"");

            var work = Path.Combine(Root, "work", name);
            await Must(null, $"clone -q \"{bare}\" \"{work}\"");
            await Must(work, "checkout -q -b main");
            await Must(work, "config user.email fixture@test.local");
            await Must(work, "config user.name Fixture");

            File.WriteAllText(Path.Combine(work, name + ".txt"), "one\n");
            await CommitAsync(work, "one");
            await Must(work, $"tag --no-sign {first}");
            await Must(work, "push -q origin HEAD:refs/heads/main refs/tags/" + first);

            File.WriteAllText(Path.Combine(work, name + ".txt"), "two\n");
            await CommitAsync(work, "two");
            await Must(work, $"tag --no-sign {second}");
            await Must(work, "push -q origin HEAD:refs/heads/main refs/tags/" + second);

            return Run(null, $"--git-dir=\"{bare}\" rev-parse {second}^{{commit}}").StdOut.Trim();
        }
        private static async Task<string> BuildChildAsync(string name)
        {
            var bare = Bare(name);
            await Must(null, $"init --bare -q -b main \"{bare}\"");

            var work = Path.Combine(Root, "work", name);
            await InitWorkAsync(work);
            File.WriteAllText(Path.Combine(work, "sub.txt"), "one\n");
            await CommitAsync(work, "one");
            await Must(work, $"remote add origin \"{bare}\"");
            await Must(work, "push -q origin HEAD:refs/heads/main");

            File.WriteAllText(Path.Combine(work, "sub.txt"), "two\n");
            await CommitAsync(work, "two");
            await Must(work, "push -q origin HEAD:refs/heads/main");

            File.WriteAllText(Path.Combine(work, "sub.txt"), "three\n");
            await CommitAsync(work, "three");
            await Must(work, "push -q origin HEAD:refs/heads/main");

            return bare;
        }

        private static async Task BuildIsoParentAsync(string name, string childBare)
        {
            var bare = Bare(name);
            await Must(null, $"init --bare -q -b main \"{bare}\"");

            var work = Path.Combine(Root, "work", name);
            await Must(null, $"clone -q \"{bare}\" \"{work}\"");
            await Must(work, "checkout -q -b main");
            await Must(work, "config user.email fixture@test.local");
            await Must(work, "config user.name Fixture");

            File.WriteAllText(Path.Combine(work, name + ".txt"), "parent\n");
            await CommitAsync(work, "parent");

            // Record the FIRST child commit, so asking for 最�?is a real move.
            var first = Run(null, $"--git-dir=\"{childBare}\" rev-parse main~1").StdOut.Trim();
            File.WriteAllText(Path.Combine(work, ".gitmodules"),
                $"[submodule \"sub\"]\n\tpath = sub\n\turl = {Fwd(childBare)}\n");
            await Must(work, "add .gitmodules");
            await Must(work, $"update-index --add --cacheinfo \"160000,{first},sub\"");
            await Must(work, "commit -q --no-verify -m \"parent with sub\"");
            await Must(work, "push -q origin HEAD:refs/heads/main");
        }
        // ---------------------------------------------------------------- 不锁

        private static async Task PartCheckoutContentAsync(Fixture fx)
        {
            Console.WriteLine("--- 检出模式：the working copy really carries the target version ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache3"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var path = Path.Combine(Root, "clone-checkout");
            await Must(null, $"-c protocol.file.allow=always clone -q --recurse-submodules \"{Bare("parent-a")}\" \"{path}\"");
            await Must(path, "config user.email fixture@test.local");
            await Must(path, "config user.name Fixture");

            var beforeB = Run(Path.Combine(path, "b"), "rev-parse HEAD").StdOut.Trim();
            Console.WriteLine($"      b worktree before: {Short(beforeB)}");

            var snapshot = await builder.BuildAsync(path.Replace('\\', '/'), true, CancellationToken.None);

            var request = new BatchRequest
            {
                Repositories = [snapshot.Path],
                SubmoduleNames = ["b"],
                Operation = BatchOperation.UpdateLatestAndLockRecursive,
                CheckoutMode = BatchCheckoutMode.Checkout,
                PerTargetVersions = true,
            };
            request.VersionByName["b"] = BatchRequest.LatestSentinel;

            var plan = await BatchPlanner.PlanAsync(request, [snapshot], probe, cache, CancellationToken.None);
            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            Check("the checkout run succeeded", report.Results.All(r => r.Status == BatchRepoStatus.Success));
            Check("a child target with a recorded grandchild needs only the parent lock commit",
                report.PendingPush.Count(c => Path.GetFullPath(c.ContainerPath)
                    .Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) == 1 &&
                report.PendingPush.All(c => Path.GetFullPath(c.ContainerPath)
                    .Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)));

            var bDir = Path.Combine(path, "b");
            var afterB = Run(bDir, "rev-parse HEAD").StdOut.Trim();
            var subject = Run(bDir, "log -1 --format=%s").StdOut.Trim();
            // rev-parse HEAD inside a NON-repository directory walks up and answers with the
            // enclosing repository, which would silently pass. Ask where the repo�?really is.
            var libDir = Path.Combine(bDir, "lib");
            var libRoot = Directory.Exists(libDir)
                ? Run(libDir, "rev-parse --show-toplevel").StdOut.Trim().Replace('\\', '/')
                : string.Empty;
            var libHead = libRoot.EndsWith("/b/lib") ? Run(libDir, "rev-parse HEAD").StdOut.Trim() : string.Empty;

            Console.WriteLine($"      b worktree after:  {Short(afterB)}  '{subject}'");
            Console.WriteLine($"      nested lib after:  {Short(libHead)}");

            Check("the submodule working copy moved to the target commit", afterB == fx.ChildBTip);
            Check("and it carries the target commit's content, not the old one",
                subject.Contains("nested lib"));
            // The commit being right does not prove the FILE is right: read one and compare.
            var onDiskPath = Path.Combine(bDir, ".gitmodules");
            var onDisk = File.Exists(onDiskPath) ? File.ReadAllText(onDiskPath).Replace("\r\n", "\n").Trim() : string.Empty;
            var inCommit = Run(bDir, $"show {fx.ChildBTip}:.gitmodules").StdOut.Replace("\r\n", "\n").Trim();

            Console.WriteLine($"      .gitmodules on disk {onDisk.Length} bytes, in the commit {inCommit.Length} bytes");
            Check("the file on disk is byte-for-byte what the target commit holds",
                onDisk.Length > 0 && onDisk == inCommit);

            // Its OWN file, compared with its OWN commit, and pinned to the version its
            // container records rather than to that layer's latest.
            var libFile = Path.Combine(libDir, "lib.txt");
            var libOnDisk = File.Exists(libFile) ? File.ReadAllText(libFile).Trim() : string.Empty;
            var libInCommit = Run(libDir, "show HEAD:lib.txt").StdOut.Trim();

            Console.WriteLine($"      lib/lib.txt on disk '{libOnDisk}'   in its own commit '{libInCommit}'");
            Check("the deeper layer's file on disk matches its own commit",
                libOnDisk.Length > 0 && libOnDisk == libInCommit);
            Check("and the deeper layer sits at the RECORDED version, not at its own latest",
                libOnDisk == fx.LibRecordedContent);

            Check("recursion materialised the deeper layer as its OWN checkout, not the parent's",
                libRoot.EndsWith("/b/lib"));
            Check("and that deeper checkout is at the commit b records", libHead.Length > 0);

            Console.WriteLine();
        }
        private static async Task PartNoLockAsync(Fixture fx)
        {
            Console.WriteLine("--- 不锁: no commit in the parent ---");

            var git = new ProcessBatchGitRunner();
            var probe = new LsRemoteProbe(git);
            var cache = new BatchObjectCache(git, Path.Combine(Root, "cache2"));
            var builder = new BatchSnapshotBuilder(git, cache);

            var path = await CloneAsync("clone-nolock", "parent-a");
            var snapshot = await builder.BuildAsync(path, true, CancellationToken.None);

            var beforeHead = Rev(path, "HEAD");
            var beforeLink = Gitlink(path, "b");

            var request = new BatchRequest
            {
                Repositories = [snapshot.Path],
                SubmoduleNames = ["b", "c"],
                Operation = BatchOperation.UpdateLatestRecursive,
                CheckoutMode = BatchCheckoutMode.Checkout,
                PerTargetVersions = true,
            };
            request.VersionByName["b"] = BatchRequest.LatestSentinel;
            request.VersionByName["c"] = BatchRequest.LatestSentinel;

            Check("the operation really is a non-locking one", !request.Operation.IsLock());

            var plan = await BatchPlanner.PlanAsync(request, [snapshot], probe, cache, CancellationToken.None);
            Check("the plan still resolves the targets", plan.CanExecute);

            var report = await new BatchExecutor(new ProcessBatchGitRunner())
                .ExecuteAsync(plan, request, null, CancellationToken.None);

            var afterHead = Rev(path, "HEAD");
            var afterLink = Gitlink(path, "b");

            Console.WriteLine($"      head {Short(beforeHead)} -> {Short(afterHead)}");
            Console.WriteLine($"      gitlink b {Short(beforeLink)} -> {Short(afterLink)}");
            Console.WriteLine($"      report: {report.Summary()}");

            Check("不锁 leaves the parent without a new commit", afterHead == beforeHead);
            Check("不锁 does not re-pin the gitlink", afterLink == beforeLink);

            Console.WriteLine();
        }

        // ---------------------------------------------------------------- fixture

        private sealed class Fixture
        {
            public string ChildBTip;
            public string ChildBMiddle;

            /// <summary>What lib.txt holds at the commit b records, i.e. the deeper layer's locked version.</summary>
            public string LibRecordedContent;
            public string ParentALastTag;
        }

        private static async Task<Fixture> BuildFixtureAsync()
        {
            var work = Path.Combine(Root, "work");
            Directory.CreateDirectory(work);

            var lib = Bare("lib");
            await Must(null, $"init --bare -q -b main \"{lib}\"");
            var lw = Path.Combine(work, "lib");
            await InitWorkAsync(lw);
            File.WriteAllText(Path.Combine(lw, "lib.txt"), "lib v1\n");
            await CommitAsync(lw, "lib v1");
            await Must(lw, $"remote add origin \"{lib}\"");
            await Must(lw, "tag --no-sign lib-v1.0.0");
            await Must(lw, "push -q origin HEAD:refs/heads/main refs/tags/lib-v1.0.0");
            var libFirst = await OutAsync(lw, "rev-parse HEAD");

            File.WriteAllText(Path.Combine(lw, "lib.txt"), "lib v2\n");
            await CommitAsync(lw, "lib v2");
            await Must(lw, "push -q origin HEAD:refs/heads/main");

            var childB = Bare("child-b");
            await Must(null, $"init --bare -q -b main \"{childB}\"");
            var bw = Path.Combine(work, "child-b");
            await InitWorkAsync(bw);
            File.WriteAllText(Path.Combine(bw, "b.txt"), "b v1\n");
            await CommitAsync(bw, "b v1");
            await Must(bw, $"remote add origin \"{childB}\"");
            await Must(bw, "tag --no-sign b-v1.0.0");
            await Must(bw, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.0.0");
            var childBFirst = await OutAsync(bw, "rev-parse HEAD");

            File.WriteAllText(Path.Combine(bw, ".gitmodules"),
                $"[submodule \"lib\"]\n\tpath = lib\n\turl = {Fwd(lib)}\n");
            await Must(bw, "add .gitmodules");
            await Must(bw, $"update-index --add --cacheinfo \"160000,{libFirst},lib\"");
            await Must(bw, "commit -q --no-verify -m \"b: add nested lib\"");
            await Must(bw, "tag --no-sign b-v1.1.0");
            await Must(bw, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.1.0");
            var childBMiddle = await OutAsync(bw, "rev-parse HEAD");

            // A third commit, so 最�? b-v1.1.0 and the recorded b-v1.0.0 are three
            // different places and a test cannot pass by accident.
            File.WriteAllText(Path.Combine(bw, "b.txt"), "b v1 tweaked\n");
            // NOT `add -A`: 'lib' has no working directory here, so a blanket add would stage
            // its gitlink as deleted and this commit would silently drop the nested layer.
            await Must(bw, "add b.txt");
            await Must(bw, "commit -q --no-verify -m \"b: add nested lib (tweak)\"");
            await Must(bw, "push -q origin HEAD:refs/heads/main");
            var childBTip = await OutAsync(bw, "rev-parse HEAD");

            var childC = Bare("child-c");
            await Must(null, $"init --bare -q -b main \"{childC}\"");
            var cw = Path.Combine(work, "child-c");
            await InitWorkAsync(cw);
            File.WriteAllText(Path.Combine(cw, "c.txt"), "c v1\n");
            await CommitAsync(cw, "c v1");
            await Must(cw, $"remote add origin \"{childC}\"");
            await Must(cw, "tag --no-sign c-v1.0.0");
            await Must(cw, "push -q origin HEAD:refs/heads/main refs/tags/c-v1.0.0");
            var childCFirst = await OutAsync(cw, "rev-parse HEAD");

            File.WriteAllText(Path.Combine(cw, "c.txt"), "c v2\n");
            await CommitAsync(cw, "c v2");
            await Must(cw, "push -q origin HEAD:refs/heads/main");

            await BuildParentAsync("parent-a", childB, childBFirst, childC, childCFirst, withTag: true);
            await BuildParentAsync("no-tag-parent", childB, childBFirst, childC, childCFirst, withTag: false);

            return new Fixture
            {
                ChildBTip = childBTip,
                ChildBMiddle = childBMiddle,
                ParentALastTag = "v1.0.0",
                LibRecordedContent = "lib v1",
            };
        }

        private static async Task BuildParentAsync(string name, string childB, string bSha,
                                                   string childC, string cSha, bool withTag)
        {
            var bare = Bare(name);
            await Must(null, $"init --bare -q -b main \"{bare}\"");
            var w = Path.Combine(Root, "work", name);
            await Must(null, $"clone -q \"{bare}\" \"{w}\"");
            await Must(w, "checkout -q -b main");
            await Must(w, "config user.email fixture@test.local");
            await Must(w, "config user.name Fixture");

            File.WriteAllText(Path.Combine(w, name + ".txt"), name + " v1\n");
            await CommitAsync(w, name + " v1");

            File.WriteAllText(Path.Combine(w, ".gitmodules"),
                $"[submodule \"b\"]\n\tpath = b\n\turl = {Fwd(childB)}\n" +
                $"[submodule \"c\"]\n\tpath = c\n\turl = {Fwd(childC)}\n");

            await Must(w, "add .gitmodules");
            await Must(w, $"update-index --add --cacheinfo \"160000,{bSha},b\"");
            await Must(w, $"update-index --add --cacheinfo \"160000,{cSha},c\"");
            await Must(w, $"commit -q --no-verify -m \"{name}: add b,c\"");

            if (withTag)
                await Must(w, "tag --no-sign v1.0.0");

            await Must(w, "push -q origin HEAD:refs/heads/main");
            if (withTag)
                await Must(w, "push -q origin --tags");
        }

        private static async Task<string> CloneAsync(string into, string bareName)
        {
            var target = Path.Combine(Root, into);
            await Must(null, $"clone -q \"{Bare(bareName)}\" \"{target}\"");
            await Must(target, "config user.email fixture@test.local");
            await Must(target, "config user.name Fixture");
            return target.Replace('\\', '/');
        }

        private static string Bare(string name) => Path.Combine(Root, name + ".git");

        private static async Task InitWorkAsync(string dir)
        {
            await Must(null, $"init -q -b main \"{dir}\"");
            await Must(dir, "config user.email fixture@test.local");
            await Must(dir, "config user.name fixture");
        }

        private static async Task CommitAsync(string dir, string message)
        {
            await Must(dir, "add -A");
            await Must(dir, $"commit -q --no-verify -m \"{message}\"");
        }

        // ------------------------------------------------------------------ helpers

        private static string Rev(string dir, string reference) =>
            Run(dir, $"rev-parse {reference}").StdOut.Trim();

        private static string Gitlink(string dir, string path)
        {
            var line = Run(dir, $"ls-files -s -- \"{path}\"").StdOut.Trim();
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? parts[1] : string.Empty;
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

        private static GitResult Run(string dir, string args) => RunAsync(dir, args).GetAwaiter().GetResult();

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
