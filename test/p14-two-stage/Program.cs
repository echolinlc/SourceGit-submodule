using System.Diagnostics;
using System.Text;
using System.Threading;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Fonts;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using SourceGit.Batch;

namespace P14TwoStage
{
    internal static class Program
    {
        private static int _checks;
        private static int _failed;

        [STAThread]
        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;

            var builder = AppBuilder.Configure<SourceGit.App>()
                .UseSkia()
                .WithInterFont()
                .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
                .ConfigureFonts(manager => manager.AddFontCollection(new EmbeddedFontCollection(
                    new Uri("fonts:SourceGit", UriKind.Absolute),
                    new Uri("avares://SourceGit/Resources/Fonts", UriKind.Absolute))));
            builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            builder.SetupWithoutStarting();

            Console.WriteLine("=== P14 verification: two-stage batch submodule workflow ===\n");
            var root = Path.Combine(Path.GetTempPath(), "_p14two-" + DateTime.Now.ToString("HHmmss"));
            var batchId = string.Empty;

            try
            {
                Console.WriteLine("building fixture...");
                var (parent, childSecond) = Task.Run(() => BuildFixtureAsync(root)).GetAwaiter().GetResult();
                Console.WriteLine("fixture ready");

                var pull = new SourceGit.ViewModels.BatchPull([parent.Replace('\\', '/')]);
                Console.WriteLine("loading batch pull...");
                HostAndLayout(new SourceGit.Views.BatchPull { DataContext = pull }, 980, 620);
                RunOnUi(() => pull.LoadAsync());
                Console.WriteLine("analyzing batch pull...");
                RunOnUi(() => pull.AnalyzeAsync());
                foreach (var previewRow in pull.Preview)
                    Console.WriteLine($"    {previewRow.Module} {previewRow.State} {previewRow.Current} -> {previewRow.Target} {previewRow.Risk}");
                Console.WriteLine("preparing candidate...");
                var secondSha = childSecond;
                pull.TargetRows[0].Revision = secondSha;
                pull.NameRows[0].Revision = secondSha;
                Console.WriteLine($"    selected revision: {pull.NameRows[0].Revision} {pull.TargetRows[0].Revision}");
                var firstFinished = RunOnUiResult(() => pull.Sure());
                foreach (var result in pull.Results)
                    Console.WriteLine($"    {result.Display}");
                Console.WriteLine("candidate prepared");
                Check("batch pull stays open to show execution result",
                    firstFinished == false && pull.IsFinished && pull.HasResults && pull.HasVerificationResults);
                var firstBatchId = pull.SavedBatchId;
                var secondFinished = RunOnUiResult(() => pull.Sure());
                Check("batch pull second confirm does not execute again", pull.SavedBatchId == firstBatchId);
                Check("batch pull second confirm closes result view", secondFinished);

                Check("batch pull page renders", true);
                Check("pull discovers nested submodule", pull.TargetRows.Count == 1);
                Check("parent version choices are available",
                    pull.ParentRows[0].Choices.Count > 0 &&
                    pull.ParentRows[0].Choices.Contains(pull.ParentRows[0].CurrentVersion));
                Check("pull defaults submodule to a concrete version",
                    pull.TargetRows[0].ModeIndex == 2 && !string.IsNullOrWhiteSpace(pull.TargetRows[0].Revision));
                Check("pull preview has parent and submodule rows",
                    pull.Preview.Count >= 2 &&
                    pull.Preview.Any(r => r.Module.Contains("�����ֿ⣩")) &&
                    pull.Preview.Any(r => r.Module.EndsWith("/child")));

                batchId = pull.SavedBatchId;
                Check("candidate batch persisted", !string.IsNullOrEmpty(batchId));

                var commit = new SourceGit.ViewModels.BatchCommit();
                var row = commit.Candidates.FirstOrDefault(r => r.Id == batchId);
                Check("batch commit defaults to latest candidate",
                    commit.SelectedCandidate?.Id == batchId);
                Check("batch commit has only one selected batch",
                    commit.Candidates.Count(r => r.IsSelected) == 1);
                row.IsSelected = true;
                Check("selecting a specific batch keeps single selection",
                    commit.SelectedCandidate == row &&
                    commit.Candidates.Count(r => r.IsSelected) == 1);
                HostAndLayout(new SourceGit.Views.BatchCommit { DataContext = commit }, 920, 560);
                RunOnUi(() => commit.AnalyzeAsync());

                Check("batch commit page renders", true);
                Check("commit edit rows include parent and child",
                    commit.EditRows.Count >= 2 &&
                    commit.EditRows.Any(r => r.IsParent) &&
                    commit.EditRows.Any(r => !r.IsParent));
                Check("commit edit versions are concrete",
                    commit.EditRows.All(r => !string.IsNullOrWhiteSpace(r.Revision)));
                Check("commit preview uses pull-style columns",
                    commit.Preview.Count >= 2 &&
                    commit.Preview.All(r => r.Module.Length > 0) &&
                    commit.Preview.All(r => r.Current.Length > 0) &&
                    commit.Preview.All(r => r.Target.Length > 0));
                Check("publish change set is generated", commit.CommitRows.Count > 0);
                var tagRow = commit.CommitRows[0];
                Check("tag candidates generated", tagRow.TagCandidates.Count > 0 &&
                    !string.IsNullOrWhiteSpace(tagRow.Tag));
                Check("default tag candidate uses rc channel",
                    tagRow.Tag.EndsWith("-rc.1"));
                Console.WriteLine($"      tag transition: {tagRow.CurrentTag} -> {tagRow.Tag}; text='{tagRow.TagTransition}'");
                Check("tag transition shows current and new tag",
                    tagRow.TagSummary.StartsWith($"tag {tagRow.Module} ") &&
                    tagRow.TagSummary.Contains(" �� ") &&
                    tagRow.TagSummary.EndsWith(tagRow.Tag));
                tagRow.IsTagged = true;
                Console.WriteLine($"      checked: visible={tagRow.IsTagEditorVisible}, desc='{tagRow.TagTargetDescription}', transition='{tagRow.TagTransition}'");
                Check("checking tag shows editor, target description and one-line transition",
                    tagRow.IsTagEditorVisible &&
                    !string.IsNullOrWhiteSpace(tagRow.TagTargetDescription) &&
                    !string.IsNullOrWhiteSpace(tagRow.TagSummary));
                tagRow.TagChannelIndex = 0;
                RunOnUi(() => tagRow.RefreshTagCandidatesAsync(new SourceGit.Batch.ProcessBatchGitRunner(),
                    new SourceGit.Batch.CachingBatchProbe(new SourceGit.Batch.LsRemoteProbe(new SourceGit.Batch.ProcessBatchGitRunner()))));
                Check("stable tag candidate generated", tagRow.Tag == "v0.0.1");
                tagRow.IsSelected = false;
                Check("tag selection is independent of change-set selection",
                    !tagRow.IsSelected && tagRow.IsTagged && tagRow.IsTagEditorVisible);
            }
            catch (Exception e)
            {
                Check("workflow completed without exception", false);
                Console.WriteLine(e);
            }
            finally
            {
                if (!string.IsNullOrEmpty(batchId))
                    SourceGit.Models.BatchCandidateStore.Remove(batchId);

                try
                {
                    Directory.Delete(root, true);
                }
                catch
                {
                    // ignored
                }
            }

            Console.WriteLine($"\n{_checks} checks, {_failed} failed");
            Console.WriteLine(_failed == 0 ? "RESULT: ALL CHECKS PASSED" : "RESULT: CHECKS FAILED");
            return _failed == 0 ? 0 : 1;
        }

        private static async Task<(string Parent, string ChildSecond)> BuildFixtureAsync(string root)
        {
            Directory.CreateDirectory(root);
            var child = Path.Combine(root, "child");
            var parent = Path.Combine(root, "parent");

            await GitAsync(null, $"init -q {GitArgs.Q(child)}");
            await File.WriteAllTextAsync(Path.Combine(child, "readme.txt"), "child\n");
            await GitAsync(child, "add readme.txt");
            await GitAsync(child, $"-c user.name=test -c user.email=test@test commit -m {GitArgs.Q("child initial")}");

            await GitAsync(null, $"init -q {GitArgs.Q(parent)}");
            await File.WriteAllTextAsync(Path.Combine(parent, "readme.txt"), "parent\n");
            await GitAsync(parent, "add readme.txt");
            await GitAsync(parent, $"-c user.name=test -c user.email=test@test commit -m {GitArgs.Q("parent initial")}");
            await GitAsync(parent, $"-c protocol.file.allow=always submodule add {GitArgs.Q(child)} child");
            await GitAsync(parent, $"-c user.name=test -c user.email=test@test commit -m {GitArgs.Q("add submodule")}");
            await File.WriteAllTextAsync(Path.Combine(child, "feature.txt"), "feature\n");
            await GitAsync(child, "add feature.txt");
            await GitAsync(child, $"-c user.name=test -c user.email=test@test commit -m {GitArgs.Q("child second")}");
            await GitAsync(child, "tag child-second");
            var childSecond = await GitAsync(child, "rev-parse HEAD");
            return (parent, "child-second");
        }

        private static async Task<string> GitAsync(string workdir, string arguments)
        {
            var rs = await new SourceGit.Batch.ProcessBatchGitRunner().RunAsync(workdir, arguments);
            if (!rs.Ok)
                throw new InvalidOperationException($"git {arguments} failed: {rs.Error}");
            return rs.StdOut.Trim();
        }

        private static Control HostAndLayout(Control content, double width, double height)
        {
            var window = new Window { Width = width, Height = height, Content = content };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.Measure(new Size(width, height));
            window.Arrange(new Rect(0, 0, width, height));
            Dispatcher.UIThread.RunJobs();
            window.Close();
            Dispatcher.UIThread.RunJobs();
            return content;
        }

        private static void Check(string what, bool ok)
        {
            _checks++;
            if (!ok)
                _failed++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }

        private static void RunOnUi(Func<Task> action)
        {
            var task = action();
            var started = Stopwatch.StartNew();
            while (!task.IsCompleted && started.Elapsed < TimeSpan.FromMinutes(2))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(15);
            }

            Dispatcher.UIThread.RunJobs();
            if (!task.IsCompleted)
                throw new TimeoutException("batch operation timed out");

            task.GetAwaiter().GetResult();
        }

        private static T RunOnUiResult<T>(Func<Task<T>> action)
        {
            var task = action();
            var started = Stopwatch.StartNew();
            while (!task.IsCompleted && started.Elapsed < TimeSpan.FromMinutes(2))
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(15);
            }

            Dispatcher.UIThread.RunJobs();
            if (!task.IsCompleted)
                throw new TimeoutException("UI task did not complete.");

            return task.Result;
        }
    }
}
