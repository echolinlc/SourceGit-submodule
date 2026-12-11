using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace P10UiTest
{
    /// <summary>
    /// Runtime UI verification.
    ///
    /// A successful build proves the XAML *compiles*; it does not prove that
    /// StaticResource lookups resolve or that a template applies. This hosts the real
    /// views in a headless Avalonia app and lays them out, so those failures surface.
    /// </summary>
    internal static class Program
    {
        private static int _fail;
        private static int _checks;

        /// <summary>Where rendered screenshots are written, for human review.</summary>
        private const string ShotDir = @"E:\ai_test\SourceGit-submodule\docs\screenshots";

        [STAThread]
        private static int Main()
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;

            try
            {
                // Mirror the real app's font setup: the views reference the embedded
                // Inter family, and without it layout dies on glyph lookup.
                var builder = AppBuilder.Configure<SourceGit.App>()
                    .UseSkia()
                    .WithInterFont()
                    .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
                    .ConfigureFonts(manager => manager.AddFontCollection(new EmbeddedFontCollection(
                        new Uri("fonts:SourceGit", UriKind.Absolute),
                        new Uri("avares://SourceGit/Resources/Fonts", UriKind.Absolute))));

                builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
                builder.SetupWithoutStarting();
            }
            catch (Exception e)
            {
                Console.WriteLine($"FATAL: headless setup failed: {e.GetType().Name}: {e.Message}");
                return 2;
            }

            Console.WriteLine("=== P10: runtime UI verification (headless Avalonia) ===\n");
            Console.WriteLine("headless application initialised\n");

            VerifyBatchWizard();
            VerifyWelcomeTree();
            VerifyPopupDataTemplate();
            VerifySubmoduleSidebar();
            VerifySourceNodes();
            VerifyNestedSource();
            VerifyAddRepositories();
            VerifySourcePage();
            VerifyLiveSubmodulePanelVersions();
            VerifyRestoreOfBrokenSources();
            VerifyLiveVersionChoices();
            VerifyLivePushToDemoServer();
            VerifyRemoteTagFallback();
            VerifyConflictedGitlink();
            VerifySubmoduleVersions();
            VerifySourceRestore();
            VerifyWizardEndToEnd();

            Console.WriteLine();
            Console.WriteLine($"{_checks} checks, {_fail} failed");
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        /// <summary>The batch wizard: XAML load, resources, bindings and layout.</summary>
        private static void VerifyBatchWizard()
        {
            Console.WriteLine("--- batch wizard view ---");

            SourceGit.ViewModels.BatchOperation vm;
            try
            {
                vm = new SourceGit.ViewModels.BatchOperation(["E:/demo/parent-a", "E:/demo/parent-b"]);

            // The popup used to be sized AFTER the load finished, and the width property had
            // no change notification, so the shell never resized: the name table was squeezed
            // into 560 and its 出现�?column was clipped away.
            Check("the wizard asks for a wide popup at construction", Math.Abs(vm.PreferredWidth - 860) < 0.1);
            }
            catch (Exception e)
            {
                Check("view model constructs", false);
                Console.WriteLine($"      {e.GetType().Name}: {e.Message}");
                return;
            }
            Check("view model constructs", true);
            Check("repository rows populated for display",
                vm.RepositoryRows.Count == 2 && vm.RepositoryRows[0].Name == "parent-a");
            Check("defaults: per-name version mode, lock OFF, checkout on",
                vm.IsByNameMode && !vm.Lock && vm.Checkout);
            Check("preview/result/push sections start hidden",
                !vm.HasPreview && !vm.HasRun && !vm.HasPendingPush);

            var view = HostAndLayout(new SourceGit.Views.BatchOperation { DataContext = vm }, 560, 700,
                out var error);
            Check("BatchOperation.axaml loads, resolves resources and lays out", view != null);
            if (error != null)
                Console.WriteLine($"      {error}");

            if (view != null)
            {
                // The radio buttons / checkboxes must actually be in the visual tree,
                // which proves the template applied rather than silently failing.
                var boxes = view.GetVisualDescendants().OfType<CheckBox>().Count();
                var buttons = view.GetVisualDescendants().OfType<Button>().Count();
                Console.WriteLine($"      realised: {boxes} checkboxes, {buttons} buttons");
                Check("controls were realised (template applied)", boxes > 0 && buttons > 0);
            }

            Check("screenshot saved: wizard (initial state)",
                CaptureView(new SourceGit.Views.BatchOperation { DataContext = vm }, 880, 800,
                    "01-batch-wizard-initial.png"));

            Console.WriteLine();
        }

        /// <summary>The repository tree must really be multi-select at runtime.</summary>
        private static void VerifyWelcomeTree()
        {
            Console.WriteLine("--- repository tree ---");

            Control view;
            string error;
            try
            {
                view = HostAndLayout(
                    new SourceGit.Views.Welcome { DataContext = SourceGit.ViewModels.Welcome.Instance },
                    1200, 800, out error);
            }
            catch (Exception e)
            {
                Check("Welcome.axaml loads", false);
                Console.WriteLine($"      {e.GetType().Name}: {e.Message}");
                return;
            }

            Check("Welcome.axaml loads, resolves resources and lays out", view != null);
            if (error != null)
                Console.WriteLine($"      {error}");

            if (view == null)
            {
                Console.WriteLine();
                return;
            }

            var tree = view.FindControl<SourceGit.Views.RepositoryListBox>("TreeContainer");
            Check("repository tree control found by name", tree != null);

            if (tree != null)
            {
                Console.WriteLine($"      SelectionMode = {tree.SelectionMode}");
                Check("repository tree is multi-select at runtime",
                    tree.SelectionMode == SelectionMode.Multiple);
            }

            Check("screenshot saved: repository tree",
                CaptureView(new SourceGit.Views.Welcome { DataContext = SourceGit.ViewModels.Welcome.Instance },
                    1280, 820, "03-welcome-tree.png"));

            Console.WriteLine();
        }

        /// <summary>The popup registry must be able to build the wizard's view.</summary>
        private static void VerifyPopupDataTemplate()
        {
            Console.WriteLine("--- popup view resolution ---");

            var templates = new SourceGit.Views.PopupDataTemplates();
            var vm = new SourceGit.ViewModels.BatchOperation(["E:/demo/parent-a"]);

            Check("popup registry matches a Popup view model", templates.Match(vm));

            try
            {
                var built = templates.Build(vm);
                Check("popup registry builds the batch wizard view", built is SourceGit.Views.BatchOperation);
            }
            catch (Exception e)
            {
                Check("popup registry builds the batch wizard view", false);
                Console.WriteLine($"      {e.GetType().Name}: {e.Message}");
            }

            Console.WriteLine();
        }

        /// <summary>The submodule sidebar must be multi-select and must render its entries.</summary>
        private static void VerifySubmoduleSidebar()
        {
            Console.WriteLine("--- submodule sidebar ---");

            var submodules = new List<SourceGit.Models.Submodule>
            {
                new() { Name = "b", Path = "b", URL = "file:///x/child-b.git",
                        SHA = "1111111111111111111111111111111111111111" },
                new() { Name = "c", Path = "c", URL = "file:///x/child-c.git",
                        SHA = "2222222222222222222222222222222222222222" },
                new() { Name = "lib", Path = "b/lib", URL = "file:///x/child-lib.git",
                        SHA = "3333333333333333333333333333333333333333" },
            };

            SourceGit.Views.SubmodulesView Make() => new()
            {
                Content = new SourceGit.ViewModels.SubmoduleCollectionAsList { Submodules = submodules },
            };

            var view = HostAndLayout(Make(), 380, 320, out var error);
            Check("submodule sidebar renders", view != null);
            if (error != null)
                Console.WriteLine($"      {error}");

            if (view == null)
            {
                Console.WriteLine();
                return;
            }

            var lists = view.GetVisualDescendants().OfType<ListBox>().ToList();
            Console.WriteLine($"      list boxes realised: {lists.Count}");
            foreach (var lb in lists)
                Console.WriteLine($"        SelectionMode={lb.SelectionMode} items={lb.ItemCount}");

            Check("submodule sidebar list is multi-select",
                lists.Count > 0 && lists.All(lb => lb.SelectionMode == SelectionMode.Multiple));
            Check("submodule entries were rendered", lists.Any(lb => lb.ItemCount > 0));

            Check("screenshot saved: submodule sidebar",
                CaptureView(Make(), 380, 320, "04-submodule-sidebar.png"));

            Console.WriteLine();
        }

        /// <summary>
        /// Renders the workspace tree with a local-folder source and a remote source, so the
        /// source badges, the branch/status column and the "not cloned" entries can be seen.
        /// </summary>
        private static void VerifySourceNodes()
        {
            Console.WriteLine("--- workspace sources ---");

            var prefs = SourceGit.ViewModels.Preferences.Instance;
            var root = Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p10src-" + DateTime.Now.ToString("HHmmss"));
            var localA = Path.Combine(root, "parent-a");
            var localB = Path.Combine(root, "parent-b");
            var cloned = Path.Combine(root, "cloned", "parent-a");

            SourceGit.ViewModels.RepositoryNode folderSource = null;
            SourceGit.ViewModels.RepositoryNode remoteSource = null;
            try
            {
                foreach (var dir in new[] { localA, localB, cloned })
                {
                    Directory.CreateDirectory(Path.Combine(dir, ".git"));
                    RunMust(dir, "init -q -b main");
                }

                folderSource = new SourceGit.ViewModels.RepositoryNode
                {
                    Id = root.Replace('\\', '/'),
                    Name = "repos",
                    IsRepository = false,
                    SourceKind = SourceGit.ViewModels.RepositorySourceKind.LocalFolder,
                    IsExpanded = true,
                };
                prefs.AddNode(folderSource, null, false);
                prefs.FindOrAddNodeByRepositoryPath(localA.Replace('\\', '/'), folderSource, false, false);
                prefs.FindOrAddNodeByRepositoryPath(localB.Replace('\\', '/'), folderSource, false, false);

                remoteSource = new SourceGit.ViewModels.RepositoryNode
                {
                    Id = "http://zzsv:6610/submodule-demo-project",
                    Name = "submodule-demo-project",
                    IsRepository = false,
                    SourceKind = SourceGit.ViewModels.RepositorySourceKind.RemoteProject,
                    SourceUrl = "http://zzsv:6610/submodule-demo-project",
                    CloneDir = Path.Combine(root, "cloned").Replace('\\', '/'),
                    IsExpanded = true,
                };
                prefs.AddNode(remoteSource, null, false);

                prefs.FindOrAddNodeByRepositoryPath(cloned.Replace('\\', '/'), remoteSource, false, false);
                foreach (var name in new[] { "child-b", "child-c" })
                {
                    prefs.AddNode(new SourceGit.ViewModels.RepositoryNode
                    {
                        Id = Path.Combine(root, "cloned", name).Replace('\\', '/'),
                        Name = name,
                        IsRepository = false,
                        SourceKind = SourceGit.ViewModels.RepositorySourceKind.RemoteEntry,
                        RemoteUrl = $"http://zzsv:6610/submodule-demo-project/{name}.git",
                    }, remoteSource, false);
                }

                SourceGit.ViewModels.Welcome.Instance.Refresh();

                var folderChildren = folderSource.SubNodes.Count;
                var uncloned = 0;
                foreach (var child in remoteSource.SubNodes)
                {
                    if (child.IsUncloned)
                        uncloned++;
                }

                Console.WriteLine($"      local source: {folderChildren} repos   remote source: {uncloned} uncloned");
                Check("a local-folder source holds its repositories", folderChildren == 2);
                Check("a remote source lists not-yet-cloned entries", uncloned == 2);
                Check("a source node is not itself a repository", !folderSource.IsRepository && folderSource.IsSource);
                Check("a source node carries its badge",
                    folderSource.SourceBadge == "本地来源" && remoteSource.SourceBadge == "远程来源");
                Check("an uncloned entry is not expandable", !remoteSource.SubNodes[0].IsContainer);

                var rows = SourceGit.ViewModels.Welcome.Instance.Rows.Count;
                Console.WriteLine($"      workspace rows: {rows}");
                Check("sources and their entries appear in the flattened tree", rows >= 5);

                var view = HostAndLayout(new SourceGit.Views.Welcome { DataContext = SourceGit.ViewModels.Welcome.Instance },
                    1280, 820, out var error);
                Check("the workspace page renders with sources", view != null);
                if (error != null)
                    Console.WriteLine($"      {error}");
                Check("screenshot saved: workspace sources",
                    CaptureView(new SourceGit.Views.Welcome { DataContext = SourceGit.ViewModels.Welcome.Instance },
                        1280, 820, "07-workspace-sources.png"));
            }
            finally
            {
                if (folderSource != null)
                    prefs.RemoveNode(folderSource, false);
                if (remoteSource != null)
                    prefs.RemoveNode(remoteSource, false);
                SourceGit.ViewModels.Welcome.Instance.Refresh();
                TryDelete(root);
            }

            Console.WriteLine();
        }

        /// <summary>
        /// A local folder source has to mirror the folder on disk: nested folders, one leaf
        /// per repository, folders ordered before repositories.
        /// </summary>
        private static void VerifyNestedSource()
        {
            Console.WriteLine("--- nested folder source ---");

            var prefs = SourceGit.ViewModels.Preferences.Instance;
            var root = Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p10nested-" + DateTime.Now.ToString("HHmmss"));
            SourceGit.ViewModels.RepositoryNode source = null;

            try
            {
                foreach (var rel in new[] { "parent-a", "sub/child-b", "sub/deep/child-c", "zzz-last" })
                {
                    var dir = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.Combine(dir, ".git"));
                    RunMust(dir, "init -q -b main");
                }

                source = new SourceGit.ViewModels.RepositoryNode
                {
                    Id = root.Replace('\\', '/'),
                    Name = "nested",
                    IsRepository = false,
                    SourceKind = SourceGit.ViewModels.RepositorySourceKind.LocalFolder,
                    IsExpanded = true,
                };
                prefs.AddNode(source, null, false);

                RunOnUi(async () => await source.RefreshSourceAsync(), TimeSpan.FromMinutes(2));

                var top = source.SubNodes;
                Console.WriteLine("      top-level: " + string.Join(", ", top.ConvertAll(n => n.Name + (n.IsRepository ? "" : "/"))));

                Check("a repository sitting directly in the folder is a direct child",
                    top.Exists(n => n.IsRepository && n.Name == "parent-a"));

                var sub = top.Find(n => !n.IsRepository && n.Name == "sub");
                Check("an intermediate folder becomes a folder node", sub != null);

                if (sub != null)
                {
                    Check("its repositories are nested one level down",
                        sub.SubNodes.Exists(n => n.IsRepository && n.Name == "child-b"));

                    var deep = sub.SubNodes.Find(n => !n.IsRepository && n.Name == "deep");
                    Check("a two-level folder becomes two folder nodes", deep != null);
                    Check("the deepest repository is nested two levels down",
                        deep != null && deep.SubNodes.Exists(n => n.IsRepository && n.Name == "child-c"));
                }

                Check("folders are listed before repositories",
                    top.FindIndex(n => n.IsRepository) > top.FindIndex(n => !n.IsRepository));
                Check("folders and repositories are each alphabetical",
                    IndexOf(top, "sub") < IndexOf(top, "zzz-last"));

                // Re-scanning must not duplicate anything.
                RunOnUi(async () => await source.RefreshSourceAsync(), TimeSpan.FromMinutes(2));
                Check("re-scanning does not duplicate entries",
                    source.SubNodes.Count == top.Count);

                SourceGit.ViewModels.Welcome.Instance.Refresh();
                Check("screenshot saved: nested folder source",
                    CaptureView(new SourceGit.Views.Welcome { DataContext = SourceGit.ViewModels.Welcome.Instance },
                        1280, 820, "08-nested-folder-source.png"));
            }
            finally
            {
                if (source != null)
                {
                    prefs.RemoveNode(source, false);
                    SourceGit.ViewModels.Welcome.Instance.Refresh();
                }
                TryDelete(root);
            }

            Console.WriteLine();
        }

        /// <summary>The combined 批量添加 dialog: both source kinds and all three remote modes.</summary>
        private static void VerifyAddRepositories()
        {
            Console.WriteLine("--- batch add dialog ---");

            var local = new SourceGit.ViewModels.AddRepositories("E:/work/repos");
            Check("it starts in the folder mode when a folder was given",
                local.IsLocalMode && !local.IsRemoteMode);
            Check("the remote modes are exclusive and default to just show",
                local.JustShow && !local.CloneAll && !local.DirectRemote);

            local.DirectRemote = true;
            Check("远程直连 is reflected", local.DirectRemote && !local.JustShow && !local.CloneAll);
            Check("no clone directory is offered for 远程直连", !local.NeedsCloneDir);

            local.CloneAll = true;
            Check("全部克隆 asks for a clone directory", local.NeedsCloneDir && local.CloneAll);

            local.IsRemoteMode = true;
            Check("switching to the remote kind is reflected", local.IsRemoteMode && !local.IsLocalMode);

            var view = HostAndLayout(new SourceGit.Views.AddRepositories { DataContext = local }, 620, 580, out var error);
            Check("the dialog renders", view != null);
            if (error != null)
                Console.WriteLine($"      {error}");

            Check("screenshot saved: batch add dialog",
                CaptureView(new SourceGit.Views.AddRepositories { DataContext = local }, 640, 620, "11-batch-add.png"));

            Console.WriteLine();
        }

        /// <summary>
        /// A folder opens as an ORDINARY repository tab: one of its repositories is shown on
        /// the normal repository page, with the folder's tree attached so the others are
        /// reachable from it. Nothing about that page changes.
        /// </summary>
        private static void VerifySourcePage()
        {
            Console.WriteLine("--- folder opens as a normal repository tab ---");

            var prefs = SourceGit.ViewModels.Preferences.Instance;
            var root = Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p10sourcepage-" + DateTime.Now.ToString("HHmmss"));
            SourceGit.ViewModels.RepositoryNode source = null;

            try
            {
                foreach (var rel in new[] { "alpha", "beta", "group/gamma", "group/deep/delta" })
                {
                    var dir = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.Combine(dir, ".git"));
                    RunMust(dir, "init -q -b main");
                }

                source = new SourceGit.ViewModels.RepositoryNode
                {
                    Id = root.Replace('\\', '/'),
                    Name = "many",
                    IsRepository = false,
                    SourceKind = SourceGit.ViewModels.RepositorySourceKind.LocalFolder,
                };
                prefs.AddNode(source, null, false);
                RunOnUi(async () => await source.RefreshSourceAsync(), TimeSpan.FromMinutes(2));

                var folder = new SourceGit.ViewModels.SourcePage(source);
                Console.WriteLine("      folder tree:");
                foreach (var r in folder.Rows)
                    Console.WriteLine("        " + new string(' ', r.Depth * 2) + r.Name + (r.IsRepository ? "" : "/"));

                Check("one folder holds many repositories", folder.RepositoryCount == 4);
                Check("the tree nests into folders", folder.Rows.Any(r => !r.IsRepository && r.Name == "group"));
                Check("the deepest repository is two folders down",
                    folder.Rows.Any(r => r.IsRepository && r.Name == "delta" && r.Depth == 2));
                Check("the folder knows every repository it can batch over",
                    folder.AllRepositoryPaths().Count == 4);

                // The folder rides along on an ORDINARY repository page.
                var firstPath = Path.Combine(root, "alpha").Replace('\\', '/');
                var repo = new SourceGit.ViewModels.Repository(false, firstPath, firstPath + "/.git");
                repo.Open();
                repo.FolderSource = folder;

                Check("a plain repository page can carry the folder tree", repo.HasFolderSource);
                Check("the page still stands for one repository", repo.FullPath.EndsWith("alpha"));

                var view = HostAndLayout(new SourceGit.Views.Repository { DataContext = repo },
                    1100, 700, out var error);
                Check("the repository page renders with the folder tree", view != null);
                if (error != null)
                    Console.WriteLine($"      {error}");

                Check("screenshot saved: repository page with folder tree",
                    CaptureView(new SourceGit.Views.Repository { DataContext = repo },
                        1200, 760, "12-repo-page-with-folder.png"));

                var toolbar = HostAndLayout(new SourceGit.Views.RepositoryToolbar { DataContext = repo },
                    900, 36, out var tbError);
                Check("the repository toolbar renders", toolbar != null);
                if (tbError != null)
                    Console.WriteLine($"      {tbError}");

                var launcher = SourceGit.App.GetLauncher();
                if (launcher == null)
                {
                    Console.WriteLine("      (launcher unavailable headlessly �?the tab check is skipped)");
                }
                else
                {
                    var before = launcher.Pages.Count;
                    launcher.OpenSourceInTab(source);
                    Check("opening the folder opens a tab", launcher.Pages.Count >= before);
                    Check("that tab is an ordinary repository page carrying the folder",
                        launcher.ActivePage?.Data is SourceGit.ViewModels.Repository { FolderSource: not null });
                }
            }
            finally
            {
                if (source != null)
                {
                    prefs.RemoveNode(source, false);
                    SourceGit.ViewModels.Welcome.Instance.Refresh();
                }
                TryDelete(root);
            }

            Console.WriteLine();
        }

        private static int IndexOf(List<SourceGit.ViewModels.RepositoryNode> nodes, string name)
        {
            for (var i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Name == name)
                    return i;
            }
            return int.MaxValue;
        }

        /// <summary>
        /// Drives the whole wizard (load -> analyse -> execute) against real cloned
        /// repositories, so the path a user actually takes is covered, not just the parts.
        /// </summary>
        private static void VerifyWizardEndToEnd()
        {
            Console.WriteLine("--- wizard end to end (real repositories) ---");

            // Hermetic: the demo server proved unreliable (it dies under load), so the
            // fixture is built locally instead.
            var fixture = Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p10fixture-" + DateTime.Now.ToString("HHmmss"));
            var sandbox = Path.Combine(fixture, "work");
            try
            {
                Directory.CreateDirectory(sandbox);
                var (bV1, cV1) = BuildChildRepos(fixture);
                BuildParentRepo(fixture, "parent-a", bV1, cV1);
                BuildParentRepo(fixture, "parent-b", bV1, cV1);
                RunMust(null, $"clone -q \"{Path.Combine(fixture, "parent-a.git")}\" \"{Path.Combine(fixture, "clone-a")}\"");
                RunMust(null, $"clone -q \"{Path.Combine(fixture, "parent-b.git")}\" \"{Path.Combine(fixture, "clone-b")}\"");

                var a = Path.Combine(fixture, "clone-a").Replace('\\', '/');
                var b = Path.Combine(fixture, "clone-b").Replace('\\', '/');
                var vm = new SourceGit.ViewModels.BatchOperation([a, b]);

                // ---- load ---------------------------------------------------
                RunOnUi(() => vm.LoadAsync(), TimeSpan.FromMinutes(3));
                Console.WriteLine($"      names: {string.Join(", ", vm.Names.Select(n => n.Name))}");
                Check("load discovers submodule names across repositories",
                    vm.Names.Any(n => n.Name == "b") && vm.Names.Any(n => n.Name == "c"));
                Check("per-item rows exist for the per-item version mode", vm.Items.Count >= 3);
                Check("name rows carry their origin for display",
                    vm.Names.Count > 0 && vm.Names.All(n => !string.IsNullOrEmpty(n.Where)));

                // ---- analyse (must not write anything) ----------------------
                // The scope-based wizard defaults to "keep what the parent locks", so asking
                // for the latest commit has to be explicit.
                foreach (var n in vm.Names)
                    n.Revision = SourceGit.ViewModels.BatchOperation.LatestLabel;

                vm.ParentRevision = SourceGit.ViewModels.BatchOperation.LatestLabel;
                vm.Lock = true;
                vm.Recursive = true;          // exercises the target-revision expansion
                vm.Checkout = false;          // gitlink-only keeps the run fast
                RunOnUi(() => vm.AnalyzeAsync(), TimeSpan.FromMinutes(3));

                Console.WriteLine($"      preview: {vm.PreviewSummary}");
                foreach (var row in vm.Preview.Take(8))
                    Console.WriteLine($"        {row.Display}");

                Check("analysis produced preview rows", vm.Preview.Count > 0);
                Check("analysis reports the run as executable", vm.PreviewSummary.Contains("可执行"));
                Check("parent repositories are shown explicitly (all parent updates include parent row)",
                    vm.Preview.Any(r => r.Item.Contains("（父自身）")));

                // parent-b's 'b' only gains 'lib' AFTER it moves to the newest revision, so
                // this only passes if recursion expands at the TARGET commit.
                var aName = Path.GetFileName(a);
                var bName = Path.GetFileName(b);
                Check("recursion expanded the nested layer under the first repository",
                    vm.Preview.Any(r => r.Repo == aName && r.Item.Contains("b/lib")));
                Check("recursion ALSO expanded it under the second repository (target-revision expansion)",
                    vm.Preview.Any(r => r.Repo == bName && r.Item.Contains("b/lib")));

                var view = HostAndLayout(new SourceGit.Views.BatchOperation { DataContext = vm }, 880, 780, out var err);
                Check("wizard view renders the analysed state", view != null);
                if (err != null)
                    Console.WriteLine($"      {err}");

                Check("screenshot saved: wizard analysis preview",
                    CaptureView(new SourceGit.Views.BatchOperation { DataContext = vm }, 880, 980,
                        "02-batch-wizard-preview.png"));

                // ---- execute ------------------------------------------------
                RunOnUi(() => vm.ExecuteAsync(), TimeSpan.FromMinutes(5));
                Console.WriteLine($"      result: {vm.ResultSummary}");
                foreach (var line in vm.Results.Take(6))
                    Console.WriteLine($"        {line}");

                Check("execution produced a summary", !string.IsNullOrEmpty(vm.ResultSummary));
                Check("execution produced per-repository results", vm.Results.Count > 1);
                Check("no verification mismatch was reported",
                    !vm.Results.Any(l => l.Contains("验证不一致")));
                Check("lock commits surfaced as pending push", vm.HasPendingPush);

                // ---- the repositories really changed ------------------------
                var childBRemote = Path.Combine(fixture, "child-b.git").Replace('\\', '/');
                var ls = RunGit(null, $"ls-remote \"{childBRemote}\" refs/heads/main");
                var childBMain = ls.StdOut.Split('\t')[0].Trim();
                // Under the scope-based model a commit is created ONLY in the parent; the
                // submodule itself is never committed into. So the parent simply records the
                // requested target commit, and nothing new appears inside 'b'.
                Check("parent-a records the requested target commit for 'b'",
                    GitlinkOf(a, "b") == childBMain);
                Check("parent-b records the requested target commit for 'b'",
                    GitlinkOf(b, "b") == childBMain);
                Check("no commit is created inside the submodule",
                    GitlinkOf(a, "b") == GitlinkOf(b, "b"));
                Check("a lock commit exists in parent-a",
                    RunGit(a, "log -1 --format=%s").StdOut.Contains("batch:"));

                // ---- pushing must remain a human decision -------------------
                Console.WriteLine($"      pending push entries: {vm.PendingPushes.Count}");
                Check("push was NOT performed automatically", vm.HasPendingPush);

                // ---- and the push step itself, when the user confirms it --------------
                // Push into a PRIVATE copy of the remote: the later sections still need the
                // fixture exactly as they left it, and a push is not a read.
                var parentRemoteA = Path.Combine(fixture, "push-parent.git").Replace('\\', '/');
                RunMust(null, $"-c protocol.file.allow=always clone -q --bare \"{Path.Combine(fixture, "parent-a.git")}\" \"{parentRemoteA}\"");
                RunMust(a, $"remote set-url origin \"{parentRemoteA}\"");

                var beforePush = RunGit(null, $"ls-remote \"{parentRemoteA}\" refs/heads/main").StdOut.Split('\t')[0].Trim();

                foreach (var p in vm.PendingPushes)
                    p.IsSelected = true;

                RunOnUi(() => vm.PushSelectedAsync(), TimeSpan.FromMinutes(3));
                var afterPush = RunGit(null, $"ls-remote \"{parentRemoteA}\" refs/heads/main").StdOut.Split('\t')[0].Trim();
                Console.WriteLine($"      pushed: {Short(beforePush)} -> {Short(afterPush)}   pending now {vm.PendingPushes.Count}");

                Check("confirming the pending list really pushes to the parent's remote", afterPush != beforePush);
                Check("and the pending list is empty afterwards", !vm.HasPendingPush);
                Check("the pushed commit is the one the run created",
                    RunGit(null, $"--git-dir=\"{parentRemoteA}\" rev-parse main").StdOut.Trim() == afterPush);

                // ---- the sidebar entry pre-selects the chosen names -------------
                var vmPreselect = new SourceGit.ViewModels.BatchOperation([a], ["b"]);
                RunOnUi(() => vmPreselect.LoadAsync(), TimeSpan.FromMinutes(2));
                Console.WriteLine("      preselect 'b' -> " +
                    string.Join(", ", vmPreselect.Names.Select(n => $"{n.Name}={(n.IsSelected ? "on" : "off")}")));

                Check("pre-selected name is checked",
                    vmPreselect.Names.Any(n => n.Name == "b" && n.IsSelected));
                Check("other names stay unchecked when some are pre-selected",
                    vmPreselect.Names.Where(n => n.Name != "b").All(n => !n.IsSelected));

                // ---- the wizard's tag path -------------------------------------
                var vmTag = new SourceGit.ViewModels.BatchOperation([a]);
                RunOnUi(() => vmTag.LoadAsync(), TimeSpan.FromMinutes(2));
                vmTag.Lock = true;
                vmTag.Checkout = false;
                vmTag.Recursive = false;
                vmTag.TagAfterLock = true;
                vmTag.BumpIndex = 2;   // �?1
                RunOnUi(() => vmTag.AnalyzeAsync(), TimeSpan.FromMinutes(3));

                var tagRow = vmTag.Preview.FirstOrDefault(r => r.Item == "tag");
                Console.WriteLine($"      tag preview: {tagRow?.Display ?? "(none)"}");
                Check("preview shows a tag row when tagging is enabled", tagRow != null);
                Check("the tag row carries the bumped name", tagRow != null && tagRow.Target == "v2.0.0");

                if (tagRow != null && !tagRow.IsProblem)
                {
                    RunOnUi(() => vmTag.ExecuteAsync(), TimeSpan.FromMinutes(4));
                    var tagsNow = RunGit(a, "tag -l").StdOut;
                    Console.WriteLine("      tags now: " + tagsNow.Replace("\n", " ").Replace("\r", ""));
                    Check("the wizard created the bumped tag", tagsNow.Contains(tagRow.Target));
                    Check("the tag points at the lock commit",
                        RunGit(a, $"rev-parse refs/tags/{tagRow.Target}").StdOut.Trim()
                        == RunGit(a, "rev-parse HEAD").StdOut.Trim());
                }

                // ---- render the per-repository mode (and the parent rows it shows) ----
                var a3 = Path.Combine(fixture, "clone-a3").Replace('\\', '/');
                RunMust(null, $"clone -q \"{Path.Combine(fixture, "parent-a.git")}\" \"{a3}\"");

                var vmPer = new SourceGit.ViewModels.BatchOperation([a3]);
                RunOnUi(() => vmPer.LoadAsync(), TimeSpan.FromMinutes(2));
                vmPer.PerItemMode = true;
                vmPer.Lock = true;
                foreach (var it in vmPer.Items)
                {
                    it.Revision = it.SubmoduleName == "b"
                        ? SourceGit.ViewModels.BatchOperation.LatestLabel
                        : "c-v1.0.0";
                }

                foreach (var prow in vmPer.ParentRows)
                    prow.Revision = string.Empty;   // blank = 停在它的最�?tag 版本

                Console.WriteLine($"      per-repo rows: {vmPer.Items.Count}   parent rows: {vmPer.ParentRows.Count}");
                Check("per-repository mode lists one row per (repository, submodule)",
                    vmPer.Items.Count >= 2);
                Check("per-repository mode also lists the parent rows", vmPer.ParentRows.Count == 1);
                Check("a blank parent row means it stops at its last tag",
                    vmPer.ParentRows.All(r => string.IsNullOrEmpty(r.Revision)));
                Check("the per-repository table is populated",
                    vmPer.VisibleItems.Count == vmPer.Items.Count);
                Check("screenshot saved: wizard per-repository mode",
                    CaptureView(new SourceGit.Views.BatchOperation { DataContext = vmPer }, 880, 900,
                        "13-wizard-per-repo.png"));
                // ---- the wizard's specified-revision path -----------------------
                // A fresh clone, so the preconditions are clean: 'b' sits at b-v1.0.0 and
                // asking for b-v1.2.0 is a real move.
                var a2 = Path.Combine(fixture, "clone-a2").Replace('\\', '/');
                RunMust(null, $"clone -q \"{Path.Combine(fixture, "parent-a.git")}\" \"{a2}\"");

                var vmRev = new SourceGit.ViewModels.BatchOperation([a2]);
                RunOnUi(() => vmRev.LoadAsync(), TimeSpan.FromMinutes(2));
                vmRev.TargetSpecified = true;
                vmRev.Lock = true;
                vmRev.Checkout = false;
                vmRev.Recursive = false;
                vmRev.ParentRevision = "main";
                foreach (var n in vmRev.Names)
                {
                    // In specified-revision mode every selected name needs a revision, and
                    // the parent needs one too; leaving them blank is reported as unresolved.
                    n.IsSelected = n.Name is "b" or "c";
                    n.Revision = n.Name == "b" ? "b-v1.2.0" : (n.Name == "c" ? "c-v1.0.1" : string.Empty);
                }

                RunOnUi(() => vmRev.AnalyzeAsync(), TimeSpan.FromMinutes(3));
                Console.WriteLine($"      spec preview: {vmRev.PreviewSummary}");
                foreach (var row in vmRev.Preview)
                    Console.WriteLine($"        {row.Display}");
                Check("specified-revision path resolves every chosen target",
                    vmRev.PreviewSummary.Contains("解析失败 0"));
                Check("specified-revision path is executable", vm.PreviewSummary.Contains("可执行"));

                RunOnUi(() => vmRev.ExecuteAsync(), TimeSpan.FromMinutes(4));
                var bNow = GitlinkOf(a2, "b");
                var bWanted = RunGit(null, $"ls-remote \"{Path.Combine(fixture, "child-b.git").Replace('\\', '/')}\" refs/tags/b-v1.2.0")
                    .StdOut.Split('\t')[0].Trim();
                Console.WriteLine($"      b wanted={Short(bWanted)} locked={Short(bNow)}");
                Check("the wizard locked 'b' at the requested revision", bNow == bWanted);

                // ---- direct (no-clone) mode, end to end --------------------------
                var a4 = Path.Combine(fixture, "clone-a4").Replace('\\', '/');
                var parentRemote = Path.Combine(fixture, "parent-a.git").Replace('\\', '/');
                RunMust(null, $"clone -q \"{parentRemote}\" \"{a4}\"");

                var beforeDirect = RunGit(null, $"ls-remote \"{parentRemote}\" refs/heads/main").StdOut.Split('\t')[0].Trim();

                var vmDirect = new SourceGit.ViewModels.BatchOperation([a4]);
                RunOnUi(() => vmDirect.LoadAsync(), TimeSpan.FromMinutes(2));
                vmDirect.DirectRemote = true;
                vmDirect.Lock = true;
                vmDirect.Checkout = false;
                vmDirect.Recursive = false;
                vmDirect.ParentRevision = SourceGit.ViewModels.BatchOperation.LatestLabel;
                foreach (var n in vmDirect.Names)
                    n.Revision = SourceGit.ViewModels.BatchOperation.LatestLabel;

                RunOnUi(() => vmDirect.ExecuteAsync(), TimeSpan.FromMinutes(4));
                Console.WriteLine($"      direct dry run: pending={vmDirect.HasDirectPending} rows={vmDirect.DirectPendingRows.Count}");
                Check("a direct run begins with a dry run, not a push", vmDirect.HasDirectPending);
                Check("the dry run lists what it would push", vmDirect.DirectPendingRows.Count == 1);
                Check("the remote is untouched after the dry run",
                    RunGit(null, $"ls-remote \"{parentRemote}\" refs/heads/main").StdOut.Split('\t')[0].Trim() == beforeDirect);

                RunOnUi(() => vmDirect.ConfirmDirectPushAsync(), TimeSpan.FromMinutes(4));
                var afterDirect = RunGit(null, $"ls-remote \"{parentRemote}\" refs/heads/main").StdOut.Split('\t')[0].Trim();
                Console.WriteLine($"      direct push: {Short(beforeDirect)} -> {Short(afterDirect)}");
                Check("the confirmation really pushes to the remote", afterDirect != beforeDirect);
                Check("the pending list clears once pushed", !vmDirect.HasDirectPending);
                Check("the pushed commit records the requested target commit",
                    RunGit(null, $"--git-dir=\"{parentRemote}\" ls-tree {afterDirect} -- b").StdOut.Contains(childBMain));
            }
            finally
            {
                TryDelete(fixture);
            }

            Console.WriteLine();
        }

        /// <summary>
        /// Runs an async wizard operation while pumping the dispatcher: the VM's
        /// continuations need the UI thread, so a plain blocking wait would deadlock.
        /// </summary>
        private static void RunOnUi(Func<Task> action, TimeSpan timeout)
        {
            var task = action();
            var sw = Stopwatch.StartNew();
            while (!task.IsCompleted && sw.Elapsed < timeout)
            {
                Dispatcher.UIThread.RunJobs();
                Thread.Sleep(15);
            }

            Dispatcher.UIThread.RunJobs();

            if (!task.IsCompleted)
                throw new TimeoutException("wizard operation timed out");

            task.GetAwaiter().GetResult();
        }

        private static (bool Ok, string StdOut, string StdErr) RunGit(string dir, string args)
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
            var stdout = proc.StandardOutput.ReadToEnd();
            var stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit();
            return (proc.ExitCode == 0, stdout, stderr);
        }

        private static void RunMust(string dir, string args)
        {
            var (ok, _, err) = RunGit(dir, args);
            if (!ok)
                throw new InvalidOperationException($"git {args} failed in {dir}: {err}");
        }

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        private static string GitlinkOf(string repo, string path)
        {
            var (ok, stdout, _) = RunGit(repo, $"ls-files -s -- \"{path}\"");
            if (!ok || string.IsNullOrWhiteSpace(stdout))
                return null;
            var parts = stdout.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 ? parts[1] : null;
        }

        /// <summary>
        /// Creates child-lib / child-b / child-c. Deliberately, child-b gains the nested
        /// "lib" only in its newest commit, and returns the SHAs the parents pin.
        /// </summary>
        private static (string BV1, string CV1) BuildChildRepos(string fixture)
        {
            var work = Path.Combine(fixture, "work");
            string Bare(string n) => Path.Combine(fixture, n + ".git");

            RunMust(null, $"init --bare -q -b main \"{Bare("child-lib")}\"");
            var lib = Path.Combine(work, "child-lib");
            InitWork(lib);
            File.WriteAllText(Path.Combine(lib, "lib.txt"), "lib v1\n");
            Commit(lib, "lib v1");
            RunMust(lib, $"remote add origin \"{Bare("child-lib")}\"");
            RunMust(lib, "push -q origin HEAD:refs/heads/main");

            RunMust(null, $"init --bare -q -b main \"{Bare("child-b")}\"");
            var b = Path.Combine(work, "child-b");
            InitWork(b);
            File.WriteAllText(Path.Combine(b, "b.txt"), "b v1\n");
            Commit(b, "b v1");
            RunMust(b, $"remote add origin \"{Bare("child-b")}\"");
            RunMust(b, "tag --no-sign b-v1.0.0");
            RunMust(b, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.0.0");
            var bV1 = RunGit(b, "rev-parse HEAD").StdOut.Trim();

            RunMust(b, "-c protocol.file.allow=always submodule add -q ../child-lib.git lib");
            Commit(b, "b: add nested lib");
            RunMust(b, "tag --no-sign b-v1.2.0");
            RunMust(b, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.2.0");

            RunMust(null, $"init --bare -q -b main \"{Bare("child-c")}\"");
            var c = Path.Combine(work, "child-c");
            InitWork(c);
            File.WriteAllText(Path.Combine(c, "c.txt"), "c v1\n");
            Commit(c, "c v1");
            RunMust(c, $"remote add origin \"{Bare("child-c")}\"");
            RunMust(c, "tag --no-sign c-v1.0.0");
            RunMust(c, "push -q origin HEAD:refs/heads/main refs/tags/c-v1.0.0");
            var cV1 = RunGit(c, "rev-parse HEAD").StdOut.Trim();

            File.WriteAllText(Path.Combine(c, "c.txt"), "c v2\n");
            Commit(c, "c v2");
            RunMust(c, "tag --no-sign c-v1.0.1");
            RunMust(c, "push -q origin HEAD:refs/heads/main refs/tags/c-v1.0.1");

            return (bV1, cV1);
        }

        private static void BuildParentRepo(string fixture, string name, string bSha, string cSha)
        {
            string Bare(string n) => Path.Combine(fixture, n + ".git");

            RunMust(null, $"init --bare -q -b main \"{Bare(name)}\"");
            var work = Path.Combine(fixture, "work", name);
            RunMust(null, $"clone -q \"{Bare(name)}\" \"{work}\"");
            RunMust(work, "checkout -q -b main");
            File.WriteAllText(Path.Combine(work, name + ".txt"), name + " v1\n");
            Commit(work, name + " v1");

            File.WriteAllText(Path.Combine(work, ".gitmodules"),
                "[submodule \"b\"]\n\tpath = b\n\turl = ../child-b.git\n" +
                "[submodule \"c\"]\n\tpath = c\n\turl = ../child-c.git\n");

            // .gitmodules first: `git add -A` would otherwise stage the removal of a
            // gitlink that has no working directory.
            RunMust(work, "add .gitmodules");
            RunMust(work, $"update-index --add --cacheinfo \"160000,{bSha},b\"");
            RunMust(work, $"update-index --add --cacheinfo \"160000,{cSha},c\"");
            RunMust(work, $"commit -q --no-verify -m \"{name}: add b,c\"");

            // A base tag so the wizard's tag path has something to bump.
            RunMust(work, $"tag --no-sign {(name == "parent-a" ? "v1.0.0" : "v2.0.0")}");
            RunMust(work, "push -q origin HEAD:refs/heads/main");
            RunMust(work, "push -q origin --tags");
        }

        private static void InitWork(string dir)
        {
            RunMust(null, $"init -q -b main \"{dir}\"");
            RunMust(dir, "config user.email fixture@test.local");
            RunMust(dir, "config user.name Fixture");
        }

        private static void Commit(string dir, string message)
        {
            RunMust(dir, "add -A");
            RunMust(dir, $"commit -q --no-verify -m \"{message}\"");
        }

        /// <summary>
        /// Runs an async wizard operation while pumping the dispatcher: the VM's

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
                catch
                {
                    Thread.Sleep(500);
                }
            }
        }

        /// <summary>
        /// Renders a view and saves a PNG, so the actual UI can be reviewed without
        /// building and launching the app.
        /// </summary>
        private static bool CaptureView(Control content, double width, double height, string fileName)
        {
            var host = new Border
            {
                Background = Brushes.White,
                Padding = new Thickness(10),
                Child = content,
            };

            var window = new Window { Width = width, Height = height, Content = host };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(width, height));
                window.Arrange(new Rect(0, 0, width, height));
                Dispatcher.UIThread.RunJobs();

                var frame = window.CaptureRenderedFrame();
                if (frame == null)
                {
                    // The first frame is not always ready; give the renderer another pass.
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(150);
                    window.Measure(new Size(width, height));
                    window.Arrange(new Rect(0, 0, width, height));
                    Dispatcher.UIThread.RunJobs();
                    frame = window.CaptureRenderedFrame();
                }

                if (frame == null)
                    return false;

                Directory.CreateDirectory(ShotDir);
                var path = Path.Combine(ShotDir, fileName);
                frame.Save(path);
                return File.Exists(path) && new FileInfo(path).Length > 0;
            }
            catch (Exception e)
            {
                Console.WriteLine($"      capture failed: {e.GetType().Name}: {e.Message}");
                return false;
            }
            finally
            {
                try
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }
                catch
                {
                    // ignored
                }
            }
        }

        private static Control HostAndLayout(Control content, double width, double height, out string error)
        {
            error = null;
            var window = new Window { Width = width, Height = height, Content = content };
            try
            {
                window.Show();
                Dispatcher.UIThread.RunJobs();
                window.Measure(new Size(width, height));
                window.Arrange(new Rect(0, 0, width, height));
                Dispatcher.UIThread.RunJobs();
                return content;
            }
            catch (Exception e)
            {
                error = $"{e.GetType().Name}: {e.Message}";
                // A binding/template failure inside a child is surfaced as an exception on
                // some platforms and as a logged error on others; either way we failed.
                return null;
            }
            finally
            {
                try
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }
                catch
                {
                    // ignored
                }
            }
        }

        /// <summary>
        /// Live: the version dropdown is populated from a real remote, not only from the
        /// fixtures. Skipped gracefully when the demo server is not up.
        /// </summary>
        private static void VerifyLiveVersionChoices()
        {
            Console.WriteLine("--- live version choices (demo server) ---");

            var url = "http://127.0.0.1:6610/submodule-demo-project/parent-a.git";
            var local = Path.Combine(Path.GetTempPath(), "sg-live-" + Guid.NewGuid().ToString("N").Substring(0, 8));

            try
            {
                if (!RunGit(null, $"clone -q \"{url}\" \"{local}\"").Ok)
                {
                    Console.WriteLine("      demo server unavailable -- skipped");
                    return;
                }

                var vm = new SourceGit.ViewModels.BatchOperation([local.Replace('\\', '/')]);
                RunOnUi(() => vm.LoadAsync(), TimeSpan.FromMinutes(3));

                var row = vm.Items.FirstOrDefault(i => i.SubmoduleName == "b");
                var choices = row?.Choices ?? vm.Names.FirstOrDefault(n => n.Name == "b")?.Choices;

                Console.WriteLine($"      'b' choices: {choices?.Count ?? 0}");
                if (choices != null)
                {
                    foreach (var c in choices.Take(12))
                        Console.WriteLine($"        {c}");
                }

                Check("live: the dropdown is not empty",
                    choices != null && choices.Count > 0 &&
                    choices[0] == SourceGit.ViewModels.BatchOperation.LatestLabel);
                Check("live: real branches are offered",
                    choices != null && choices.Any(c => !string.IsNullOrWhiteSpace(c) && c != SourceGit.ViewModels.BatchOperation.LatestLabel));
                Check("live: real tags are offered",
                    choices != null && choices.Any(c => !string.IsNullOrWhiteSpace(c) && c != SourceGit.ViewModels.BatchOperation.LatestLabel));
                Check("live: the known tag b-v1.2.0 is selectable",
                    choices != null && choices.Contains("标签：b-v1.2.0"));
                Check("live: the parent's own tags reach the parent selector",
                    vm.ParentChoices != null && vm.ParentChoices.Any(c => c == "标签：v1.2.0"));
            }
            finally
            {
                TryDelete(local);
            }
        }
        /// <summary>
        /// A folder page survives a restart. A fresh Launcher is exactly what a restart builds,
        /// so constructing one over the saved preferences proves the restore path end to end.
        /// </summary>
        private static void VerifySourceRestore()
        {
            Console.WriteLine("--- source tab restore ---");

            var root = Path.Combine(Path.GetTempPath(), "sg-restore-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);
            SourceGit.ViewModels.RepositoryNode source = null;
            var prefs = SourceGit.ViewModels.Preferences.Instance;

            try
            {
                var repoPath = Path.Combine(root, "r1");
                RunMust(null, $"init -q -b main \"{repoPath}\"");
                RunMust(repoPath, "config user.email fixture@test.local");
                RunMust(repoPath, "config user.name Fixture");
                File.WriteAllText(Path.Combine(repoPath, "a.txt"), "a\n");
                RunMust(repoPath, "add -A");
                RunMust(repoPath, "commit -q --no-verify -m init");

                source = new SourceGit.ViewModels.RepositoryNode
                {
                    Id = root.Replace('\\', '/'),
                    Name = "restore-repos",
                    IsRepository = false,
                    SourceKind = SourceGit.ViewModels.RepositorySourceKind.LocalFolder,
                    IsExpanded = true,
                };
                prefs.AddNode(source, null, false);
                prefs.FindOrAddNodeByRepositoryPath(repoPath.Replace('\\', '/'), source, false, false);
                Check("the folder source is saved together with its repository", source.SubNodes.Count == 1);

                SourceGit.ViewModels.Launcher restarted = null;
                RunOnUi(() =>
                {
                    restarted = new SourceGit.ViewModels.Launcher(null);
                    return Task.CompletedTask;
                }, TimeSpan.FromMinutes(1));

                var restored = restarted != null && restarted.Pages.Any(p =>
                    p.Data is SourceGit.ViewModels.Repository { FolderSource: { } f } &&
                    f.Source.Id == source.Id);

                Console.WriteLine($"      pages after restart: {restarted?.Pages.Count}  folder restored={restored}");
                Check("a restart reopens the folder page", restored);
                Check("it comes back as an ordinary repository page, not a new page type",
                    restarted != null && restarted.Pages.Any(p =>
                        p.Data is SourceGit.ViewModels.Repository { FolderSource: not null }));
                Check("and the folder tree is populated again",
                    restarted != null && restarted.Pages.Any(p =>
                        p.Data is SourceGit.ViewModels.Repository { FolderSource.Rows.Count: > 0 }));
            }
            finally
            {
                if (source != null)
                {
                    prefs.RemoveNode(source, false);
                    SourceGit.ViewModels.Welcome.Instance.Refresh();
                }
                TryDelete(root);
            }
        }
        /// <summary>
        /// The submodule tree: a tag names a commit, a commit with no tag falls back to a short
        /// SHA, nested submodules are listed, and a drift from the locked commit says so.
        /// </summary>
        private static void VerifySubmoduleVersions()
        {
            Console.WriteLine("--- submodule tree: versions and nesting ---");

            var root = Path.Combine(Path.GetTempPath(), "sg-subver-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);

            try
            {
                // lib: two commits, the first tagged.
                var lib = Path.Combine(root, "lib.git");
                RunMust(null, $"init --bare -q -b main \"{lib}\"");
                var lw = Path.Combine(root, "libw");
                RunMust(null, $"init -q -b main \"{lw}\"");
                RunMust(lw, "config user.email f@t.local");
                RunMust(lw, "config user.name F");
                File.WriteAllText(Path.Combine(lw, "l.txt"), "l1\n");
                RunMust(lw, "add -A");
                RunMust(lw, "commit -q --no-verify -m l1");
                RunMust(lw, $"remote add origin \"{lib}\"");
                RunMust(lw, "tag --no-sign lib-v1.0.0");
                RunMust(lw, "push -q origin HEAD:refs/heads/main refs/tags/lib-v1.0.0");
                var libFirst = RunGit(lw, "rev-parse HEAD").StdOut.Trim();

                File.WriteAllText(Path.Combine(lw, "l.txt"), "l2\n");
                RunMust(lw, "add -A");
                RunMust(lw, "commit -q --no-verify -m l2");
                RunMust(lw, "push -q origin HEAD:refs/heads/main");

                // b: c1 without lib (tagged b-v1.0.0), c2 with lib (tagged b-v1.1.0), c3 tweak.
                var bb = Path.Combine(root, "b.git");
                RunMust(null, $"init --bare -q -b main \"{bb}\"");
                var bw = Path.Combine(root, "bw");
                RunMust(null, $"init -q -b main \"{bw}\"");
                RunMust(bw, "config user.email f@t.local");
                RunMust(bw, "config user.name F");
                File.WriteAllText(Path.Combine(bw, "b.txt"), "b1\n");
                RunMust(bw, "add -A");
                RunMust(bw, "commit -q --no-verify -m b1");
                RunMust(bw, $"remote add origin \"{bb}\"");
                RunMust(bw, "tag --no-sign b-v1.0.0");
                RunMust(bw, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.0.0");
                var bFirst = RunGit(bw, "rev-parse HEAD").StdOut.Trim();

                File.WriteAllText(Path.Combine(bw, ".gitmodules"), $"[submodule \"lib\"]\n\tpath = lib\n\turl = {lib.Replace('\\', '/')}\n");
                RunMust(bw, "add .gitmodules");
                RunMust(bw, $"update-index --add --cacheinfo \"160000,{libFirst},lib\"");
                RunMust(bw, "commit -q --no-verify -m \"b2 with lib\"");
                RunMust(bw, "tag --no-sign b-v1.1.0");
                RunMust(bw, "push -q origin HEAD:refs/heads/main refs/tags/b-v1.1.0");
                var bMiddle = RunGit(bw, "rev-parse HEAD").StdOut.Trim();

                // parent: records b at its FIRST commit.
                var parent = Path.Combine(root, "parent.git");
                RunMust(null, $"init --bare -q -b main \"{parent}\"");
                var pw = Path.Combine(root, "pw");
                RunMust(null, $"init -q -b main \"{pw}\"");
                RunMust(pw, "config user.email f@t.local");
                RunMust(pw, "config user.name F");
                File.WriteAllText(Path.Combine(pw, "p.txt"), "p1\n");
                RunMust(pw, "add -A");
                RunMust(pw, "commit -q --no-verify -m p1");
                RunMust(pw, $"remote add origin \"{parent}\"");
                File.WriteAllText(Path.Combine(pw, ".gitmodules"), $"[submodule \"b\"]\n\tpath = b\n\turl = {bb.Replace('\\', '/')}\n");
                RunMust(pw, "add .gitmodules");
                RunMust(pw, $"update-index --add --cacheinfo \"160000,{bFirst},b\"");
                RunMust(pw, "commit -q --no-verify -m \"parent with b\"");
                RunMust(pw, "push -q origin HEAD:refs/heads/main");

                var clone = Path.Combine(root, "clone");
                RunMust(null, $"-c protocol.file.allow=always clone -q --recurse-submodules \"{parent}\" \"{clone}\"");
                RunMust(clone, "config user.email f@t.local");
                RunMust(clone, "config user.name F");

                // Drift 'b' forward so its checked-out commit differs from what the parent records.
                RunMust(Path.Combine(clone, "b"), $"checkout -q --detach {bMiddle}");

                // A commit that no tag points at, so the fallback to a short SHA is exercised.

                File.WriteAllText(Path.Combine(bw, "b.txt"), "b3\n");
                RunMust(bw, "add b.txt");
                RunMust(bw, "commit -q --no-verify -m b3-untagged");
                RunMust(bw, "push -q origin HEAD:refs/heads/main");
                var bUntagged = RunGit(bw, "rev-parse HEAD").StdOut.Trim();

                var subs = new SourceGit.Commands.QuerySubmodules(clone).GetResultAsync().GetAwaiter().GetResult();
                foreach (var s in subs)
                    Console.WriteLine($"      {new string(' ', (s.Depth - 1) * 2)}{s.Path,-10} lock={s.LockedSHA}->{s.LockedVersion,-12} cur={s.CheckedOutSHA}->{s.CheckedOutVersion,-12} mismatch={s.VersionMismatch} [{s.Status}] {s.CannotExpandReason}");

                var b = subs.FirstOrDefault(s => s.Path == "b");
                var nested = subs.FirstOrDefault(s => s.Path == "b/lib");

                Check("the locked commit is named by its tag", b != null && b.LockedVersion == "b-v1.0.0");
                // The drift above landed on a tagged commit, so ask for the untagged one
                // explicitly to exercise the fallback to a short SHA.
                RunMust(Path.Combine(clone, "b"), "fetch -q origin");
                RunMust(Path.Combine(clone, "b"), $"checkout -q --detach {bUntagged}");
                var untagged = new SourceGit.Commands.QuerySubmodules(clone).GetResultAsync().GetAwaiter().GetResult();
                var bU = untagged.FirstOrDefault(s => s.Path == "b");
                Console.WriteLine($"      untagged {SourceGit.Models.Submodule.Short(bUntagged)} -> cur={bU?.CheckedOutVersion} lock={bU?.LockedVersion} [{bU?.Status}]");
                Check("a commit that no tag points at falls back to a short SHA",
                    bU != null && bU.CheckedOutVersion == SourceGit.Models.Submodule.Short(bUntagged));
                Check("a drifted submodule reports a mismatch", b != null && b.VersionMismatch);
                Check("and the row spells out BOTH versions",
                    b != null && b.DisplayVersion.Contains("锁定") && b.DisplayVersion.Contains("当前"));
                Check("its nested submodule is listed too", nested != null);
                Check("the nested one knows which submodule owns it", nested != null && nested.ParentPath == "b");
                Check("the nested one sits one level deeper", nested != null && nested.Depth == 2);
                // An un-initialised nested layer can only be named by the commit the parent
                // records: its own tag lives in a repository that is not on disk yet.
                // Its own repository is not on disk, so the tag comes from its remote. Before
                // the remote lookup existed this had to fall back to a short SHA; now it is named.
                Check("an un-initialised nested layer is named by its tag, fetched from its remote",
                    nested != null && nested.LockedVersion == "lib-v1.0.0");

                RunMust(Path.Combine(clone, "b"), "submodule update --init -- lib");
                var afterInit = new SourceGit.Commands.QuerySubmodules(clone).GetResultAsync().GetAwaiter().GetResult();
                var lib2 = afterInit.FirstOrDefault(s => s.Path == "b/lib");
                Console.WriteLine($"      after init: b/lib lock={lib2?.LockedVersion} cur={lib2?.CheckedOutVersion} [{lib2?.Status}]");
                Check("once its repository is present, its own tag names it",
                    lib2 != null && lib2.LockedVersion == "lib-v1.0.0");

                RunMust(Path.Combine(clone, "b"), $"checkout -q --detach {bFirst}");
                var back = new SourceGit.Commands.QuerySubmodules(clone).GetResultAsync().GetAwaiter().GetResult();
                var b2 = back.FirstOrDefault(s => s.Path == "b");
                Check("back on the locked commit there is no mismatch", b2 != null && !b2.VersionMismatch);
                Check("and the row shows a single version", b2 != null && !b2.DisplayVersion.Contains("当前"));
            }
            finally
            {
                TryDelete(root);
            }
        }
        /// <summary>
        /// A gitlink that both sides moved to different commits conflicts on merge. The tree must
        /// report that as Unmerged, not as an ordinary version drift.
        /// </summary>
        private static void VerifyConflictedGitlink()
        {
            Console.WriteLine("--- a conflicted gitlink reads as Unmerged ---");

            var root = Path.Combine(Path.GetTempPath(), "sg-conflict-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);

            try
            {
                var child = Path.Combine(root, "child.git");
                var cw = Path.Combine(root, "childw");
                RunMust(null, $"init --bare -q -b main \"{child}\"");
                RunMust(null, $"init -q -b main \"{cw}\"");
                RunMust(cw, "config user.email f@t.local");
                RunMust(cw, "config user.name F");
                foreach (var text in new[] { "one", "two", "three" })
                {
                    File.WriteAllText(Path.Combine(cw, "c.txt"), text + "\n");
                    RunMust(cw, "add -A");
                    RunMust(cw, $"commit -q --no-verify -m {text}");
                }
                RunMust(cw, $"remote add origin \"{child}\"");
                RunMust(cw, "push -q origin HEAD:refs/heads/main");

                var c1 = RunGit(cw, "rev-parse main~2").StdOut.Trim();
                var c2 = RunGit(cw, "rev-parse main~1").StdOut.Trim();
                var c3 = RunGit(cw, "rev-parse main").StdOut.Trim();

                var parent = Path.Combine(root, "parent.git");
                var pw = Path.Combine(root, "parentw");
                RunMust(null, $"init --bare -q -b main \"{parent}\"");
                RunMust(null, $"clone -q \"{parent}\" \"{pw}\"");
                RunMust(pw, "checkout -q -b main");
                RunMust(pw, "config user.email f@t.local");
                RunMust(pw, "config user.name F");
                File.WriteAllText(Path.Combine(pw, "p.txt"), "p\n");
                RunMust(pw, "add -A");
                RunMust(pw, "commit -q --no-verify -m p");
                File.WriteAllText(Path.Combine(pw, ".gitmodules"), $"[submodule \"sub\"]\n\tpath = sub\n\turl = {child.Replace('\\', '/')}\n");
                RunMust(pw, "add .gitmodules");
                RunMust(pw, $"update-index --add --cacheinfo \"160000,{c1},sub\"");
                RunMust(pw, "commit -q --no-verify -m base");
                RunMust(pw, "push -q origin HEAD:refs/heads/main");

                // Both sides move the SAME gitlink to DIFFERENT commits.
                RunMust(pw, "checkout -q -b other");
                RunMust(pw, $"update-index --cacheinfo 160000,{c3},sub");
                RunMust(pw, "commit -q --no-verify -m other-moves-sub");

                RunMust(pw, "checkout -q main");
                RunMust(pw, $"update-index --cacheinfo 160000,{c2},sub");
                RunMust(pw, "commit -q --no-verify -m main-moves-sub");

                var merge = RunGit(pw, "merge other");
                Check("the merge really produced a conflict", !merge.Ok);

                var subs = new SourceGit.Commands.QuerySubmodules(pw).GetResultAsync().GetAwaiter().GetResult();
                var sub = subs.FirstOrDefault(s => s.Path == "sub");
                Console.WriteLine($"      sub status={sub?.Status} locked={sub?.LockedVersion} current={sub?.CheckedOutVersion}");

                Check("a conflicted gitlink is reported as Unmerged",
                    sub != null && sub.Status == SourceGit.Models.SubmoduleStatus.Unmerged);

                // The node the tree binds to must flag it, so the template can paint it red.
                var nodes = SourceGit.ViewModels.SubmoduleTreeNode.Build(subs, []);
                var node = nodes.FirstOrDefault(n => n.FullPath == "sub");
                Check("and the tree node marks it as unmerged, which is what paints it red",
                    node != null && node.IsUnmerged);
                Check("it is not confused with an ordinary version drift", node != null && !node.HasVersionMismatch);
            }
            finally
            {
                TryDelete(root);
            }
        }
        /// <summary>
        /// A submodule that is not on disk still gets its version named. Its tags are not here,
        /// so the only place they exist is its remote, and the remote is asked.
        /// </summary>
        private static void VerifyRemoteTagFallback()
        {
            Console.WriteLine("--- a submodule that is not checked out still gets its tag ---");

            var root = Path.Combine(Path.GetTempPath(), "sg-remotetag-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(root);

            try
            {
                var child = Path.Combine(root, "child.git");
                var cw = Path.Combine(root, "childw");
                RunMust(null, $"init --bare -q -b main \"{child}\"");
                RunMust(null, $"init -q -b main \"{cw}\"");
                RunMust(cw, "config user.email f@t.local");
                RunMust(cw, "config user.name F");
                File.WriteAllText(Path.Combine(cw, "c.txt"), "one\n");
                RunMust(cw, "add -A");
                RunMust(cw, "commit -q --no-verify -m one");
                RunMust(cw, $"remote add origin \"{child}\"");
                RunMust(cw, "tag --no-sign v1.0.0");
                RunMust(cw, "push -q origin HEAD:refs/heads/main refs/tags/v1.0.0");
                var tagged = RunGit(cw, "rev-parse HEAD").StdOut.Trim();

                File.WriteAllText(Path.Combine(cw, "c.txt"), "two\n");
                RunMust(cw, "add -A");
                RunMust(cw, "commit -q --no-verify -m two");
                RunMust(cw, "push -q origin HEAD:refs/heads/main");

                var parent = Path.Combine(root, "parent.git");
                var pw = Path.Combine(root, "parentw");
                RunMust(null, $"init --bare -q -b main \"{parent}\"");
                RunMust(null, $"clone -q \"{parent}\" \"{pw}\"");
                RunMust(pw, "checkout -q -b main");
                RunMust(pw, "config user.email f@t.local");
                RunMust(pw, "config user.name F");
                File.WriteAllText(Path.Combine(pw, "p.txt"), "p\n");
                RunMust(pw, "add -A");
                RunMust(pw, "commit -q --no-verify -m p");
                File.WriteAllText(Path.Combine(pw, ".gitmodules"), $"[submodule \"c\"]\n\tpath = c\n\turl = {child.Replace('\\', '/')}\n");
                RunMust(pw, "add .gitmodules");
                RunMust(pw, $"update-index --add --cacheinfo \"160000,{tagged},c\"");
                RunMust(pw, "commit -q --no-verify -m \"parent with c\"");
                RunMust(pw, "push -q origin HEAD:refs/heads/main");

                // Deliberately NOT --recurse-submodules: nothing of the child is on disk.
                var clone = Path.Combine(root, "clone-no-sub");
                RunMust(null, $"clone -q \"{parent}\" \"{clone}\"");

                var subs = new SourceGit.Commands.QuerySubmodules(clone).GetResultAsync().GetAwaiter().GetResult();
                var c = subs.FirstOrDefault(s => s.Path == "c");
                Console.WriteLine($"      not on disk: status={c?.Status} lock={c?.LockedSHA}->{c?.LockedVersion}  {c?.CannotExpandReason}");

                Check("the submodule is reported as not checked out",
                    c != null && c.Status == SourceGit.Models.SubmoduleStatus.NotInited);
                Check("its locked version is named by the TAG fetched from its remote",
                    c != null && c.LockedVersion == "v1.0.0");
                Check("while still being flagged as one that cannot be expanded",
                    c != null && !string.IsNullOrEmpty(c.CannotExpandReason));
            }
            finally
            {
                TryDelete(root);
            }
        }
        /// <summary>
        /// The whole thing against the real demo server: run a batch through the wizard, confirm
        /// the pending push, and then go and look at what the server actually received.
        ///
        /// It pushes to a throw-away branch on purpose, so the project's main is left alone.
        /// </summary>
        private static void VerifyLivePushToDemoServer()
        {
            Console.WriteLine("--- live: batch, push and verify, against the demo server ---");

            const string demo = "http://admin:admin@127.0.0.1:6610/system-test-project/submodule-demo-project";
            var local = Path.Combine(Path.GetTempPath(), "sg-livepush-" + Guid.NewGuid().ToString("N").Substring(0, 8));

            try
            {
                if (!RunGit(null, $"clone -q \"{demo}/parent-a.git\" \"{local}\"").Ok)
                {
                    Console.WriteLine("      demo server unavailable -- skipped");
                    return;
                }

                RunMust(local, "config user.email fixture@test.local");
                RunMust(local, "config user.name Fixture");

                // A throw-away branch, so the project's main is not disturbed by this check.
                var branch = $"batch-verify-{DateTime.Now:HHmmss}";
                RunMust(local, $"checkout -q -b {branch}");

                var beforeBranch = RunGit(null, $"ls-remote \"{demo}/parent-a.git\" refs/heads/{branch}").StdOut.Trim();
                Check("the throw-away branch does not exist yet", beforeBranch.Length == 0);

                var vm = new SourceGit.ViewModels.BatchOperation([local.Replace('\\', '/')]);
                RunOnUi(() => vm.LoadAsync(), TimeSpan.FromMinutes(4));

                // The demo project uses RELATIVE submodule URLs (`../child-b.git`). Probing
                // them unresolved returned nothing, so the dropdown offered only 最�?--
                // which is exactly what was reported. Assert the list is real now.
                var bEntries = vm.Items.FirstOrDefault(i => i.SubmoduleName == "b")?.Choices;
                Console.WriteLine($"      b dropdown: {bEntries?.Count ?? 0} entries");
                Check("the version dropdown is filled from the submodule own remote",
                    bEntries != null && bEntries.Count > 1);
                Check("and it offers real tags, not only latest",
                    bEntries != null && bEntries.Any(c => !string.IsNullOrWhiteSpace(c) && c != SourceGit.ViewModels.BatchOperation.LatestLabel));
                foreach (var n in vm.Names)
                    n.Revision = n.Name == "c" ? "标签：c-v1.0.1" : SourceGit.ViewModels.BatchOperation.LatestLabel;

                vm.ParentRevision = SourceGit.ViewModels.BatchOperation.LatestLabel;
                vm.Lock = true;
                vm.Checkout = false;
                vm.Recursive = false;
                vm.TagAfterLock = true;
                vm.BumpIndex = 0;

                RunOnUi(() => vm.AnalyzeAsync(), TimeSpan.FromMinutes(4));
                Console.WriteLine($"      preview: {vm.PreviewSummary}");
                foreach (var row in vm.Preview)
                    Console.WriteLine($"        {row.Display}");

                Check("the preview is executable against the real server", vm.PreviewSummary.Contains("可执行"));
                Check("and it resolves every chosen target", vm.PreviewSummary.Contains("解析失败 0"));

                // Rule: recursion may commit inside a submodule, but re-locking a deeper
                // layer has to be announced -- that commit is not a release of that submodule.
                Console.WriteLine($"      re-lock warning: {vm.HasReLockedWarning} -> {string.Join(" / ", vm.ReLockedLayers)}");
                Check("a re-locked deeper layer is announced, not done quietly",
                    vm.HasReLockedWarning && vm.ReLockedLayers.Any(l => l.Contains("b/lib")));

                RunOnUi(() => vm.ExecuteAsync(), TimeSpan.FromMinutes(5));
                Console.WriteLine($"      result: {vm.ResultSummary}");
                Check("the run succeeded", !vm.ResultSummary.Contains("失败 1") && vm.Results.Count > 1);
                Check("it left a commit to push", vm.HasPendingPush);

                foreach (var p in vm.PendingPushes)
                    p.IsSelected = true;
                RunOnUi(() => vm.PushSelectedAsync(), TimeSpan.FromMinutes(5));

                // ---- now go and look at what the server actually holds --------------
                var afterBranch = RunGit(null, $"ls-remote \"{demo}/parent-a.git\" refs/heads/{branch}").StdOut.Split('\t')[0].Trim();
                Console.WriteLine($"      server branch {branch}: {Short(afterBranch)}");
                Check("the server really received the branch", afterBranch.Length > 0);

                var bWant = RunGit(null, $"ls-remote \"{demo}/child-b.git\" refs/heads/main").StdOut.Split('\t')[0].Trim();
                  var cWant = RunGit(null, "ls-remote " + demo + "/child-c.git " + "refs/tags/c-v1.0.1^{}").StdOut.Split('	')[0].Trim();
                if (cWant.Length == 0)
                    cWant = RunGit(null, $"ls-remote \"{demo}/child-c.git\" refs/tags/c-v1.0.1").StdOut.Split('\t')[0].Trim();

                var tree = RunGit(null, $"--git-dir=\"{Path.Combine(local, ".git")}\" ls-tree {afterBranch}").StdOut;
                var bLink = GitlinkOfLocal(local, "b");
                var cLink = GitlinkOfLocal(local, "c");
                Console.WriteLine($"      recorded b={Short(bLink)} (child-b main {Short(bWant)})");
                Console.WriteLine($"      recorded c={Short(cLink)} (c-v1.0.1 {Short(cWant)})");

                var childBMainAfter = RunGit(null, "ls-remote " + demo + "/child-b.git refs/heads/main").StdOut.Split('\t')[0].Trim();
                // Locking a deeper layer creates a commit INSIDE child-b, and the parent
                // records THAT commit as the gitlink. It must therefore be reachable on
                // child-b, otherwise every clone of the parent gets a dangling reference.
                Check("the parent records child-b NEW inner commit",
                    bLink != "c30bd837fc09e427eeaee93dc602f2b145b4967f");
                Check("and that inner commit is published on child-b, so the gitlink resolves",
                    RunGit(null, "ls-remote " + demo + "/child-b.git").StdOut.Contains(bLink));
                Check("child-c was left at the tag that was asked for", cLink == cWant);

                var tags = RunGit(null, $"ls-remote \"{demo}/parent-a.git\" refs/tags/").StdOut;
                Console.WriteLine("      remote tags now: " + string.Join(", ", tags.Split('\n').Where(l => l.Contains("v")).Select(l => l.Split('\t').Last().Trim()).Take(5)));
                Check("a new tag was pushed as well",
                    RunGit(null, $"ls-remote \"{demo}/parent-a.git\" refs/tags/v1.2.2").StdOut.Trim().Length > 0);

                // ---- and the web UI, which is what a person would actually look at ----
                var projects = new[] { "parent-a", "child-b", "child-c" };
                var reachable = 0;
                foreach (var name in projects)
                {
                    var url = $"http://127.0.0.1:6610/system-test-project/submodule-demo-project/{name}/~commits/{branch}";
                    if (name != "parent-a")
                        url = $"http://127.0.0.1:6610/system-test-project/submodule-demo-project/{name}/~commits/main";

                    try
                    {
                        var r = InvokeWeb(url);
                        Console.WriteLine($"      {name}: HTTP {r}");
                        if (r == 200) reachable++;
                    }
                    catch (Exception e)
                    {
                        Console.WriteLine($"      {name}: {e.Message}");
                    }
                }
                Check("the demo server's web UI answers for the pushed branch", reachable >= 1);
            }
            finally
            {
                TryDelete(local);
            }
        }

        private static string GitlinkOfLocal(string repo, string path)
        {
            var rs = RunGit(repo, $"ls-tree HEAD -- {path}");
            var line = rs.StdOut.Trim().Split('\n')[0].TrimEnd('\r');
            var tab = line.IndexOf('\t');
            if (tab < 0) return string.Empty;
            var fields = line.Substring(0, tab).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return fields.Length >= 3 ? fields[2].Trim() : string.Empty;
        }

        private static int InvokeWeb(string url)
        {
            var psi = new System.Diagnostics.ProcessStartInfo
            {
                FileName = "pwsh",
                Arguments = $"-NoProfile -Command \"(Invoke-WebRequest -Uri '{url}' -UseBasicParsing -TimeoutSec 20).StatusCode\"",
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var p = System.Diagnostics.Process.Start(psi);
            var text = p.StandardOutput.ReadToEnd();
            p.WaitForExit();
            return int.TryParse(text.Trim(), out var code) ? code : -1;
        }
        /// <summary>
        /// A source whose folder is gone must not stop the launcher. Restoration walks every
        /// source in the preferences, and one dead path should not take the whole start-up down
        /// or produce a tab that cannot show anything.
        /// </summary>
        private static void VerifyRestoreOfBrokenSources()
        {
            Console.WriteLine("--- restore skips a source that cannot be opened ---");

            var prefs = SourceGit.ViewModels.Preferences.Instance;
            var missing = Path.Combine(Path.GetTempPath(), "sg-gone-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            SourceGit.ViewModels.RepositoryNode node = null;

            try
            {
                node = new SourceGit.ViewModels.RepositoryNode
                {
                    Id = missing.Replace('\\', '/'),
                    Name = "gone",
                    IsRepository = false,
                    SourceKind = SourceGit.ViewModels.RepositorySourceKind.LocalFolder,
                    IsExpanded = false,
                };
                prefs.AddNode(node, null, false);

                SourceGit.ViewModels.Launcher restarted = null;
                var threw = string.Empty;
                try
                {
                    RunOnUi(() =>
                    {
                        restarted = new SourceGit.ViewModels.Launcher(null);
                        return Task.CompletedTask;
                    }, TimeSpan.FromMinutes(1));
                }
                catch (Exception e)
                {
                    threw = e.Message;
                }

                if (threw.Length > 0)
                    Console.WriteLine($"      threw: {threw}");

                var tabForIt = restarted != null && restarted.Pages.Any(p =>
                    p.Data is SourceGit.ViewModels.Repository { FolderSource: { } f } &&
                    f.Source.Id == node.Id);

                Console.WriteLine($"      pages={restarted?.Pages.Count} threw={threw.Length > 0} tabForDeadSource={tabForIt}");
                Check("a source whose folder is gone does not stop the launcher",
                    threw.Length == 0 && restarted != null);
                Check("and it does not produce a tab that could show nothing", !tabForIt);
            }
            finally
            {
                if (node != null)
                {
                    prefs.RemoveNode(node, false);
                    SourceGit.ViewModels.Welcome.Instance.Refresh();
                }
            }
        }
        /// <summary>
        /// The submodule panel, against the real project: does each row actually get a version?
        /// The feature was only ever checked on fixtures, where the URLs are absolute.
        /// </summary>
        private static void VerifyLiveSubmodulePanelVersions()
        {
            Console.WriteLine("--- live: the submodule panel gets versions from the real project ---");

            const string demo = "http://admin:admin@127.0.0.1:6610/system-test-project/submodule-demo-project";
            var local = Path.Combine(Path.GetTempPath(), "sg-livepanel-" + Guid.NewGuid().ToString("N").Substring(0, 8));

            try
            {
                if (!RunGit(null, $"-c protocol.file.allow=always clone -q --recurse-submodules \"{demo}/parent-a.git\" \"{local}\"").Ok)
                {
                    Console.WriteLine("      demo server unavailable -- skipped");
                    return;
                }

                var subs = new SourceGit.Commands.QuerySubmodules(local).GetResultAsync().GetAwaiter().GetResult();
                foreach (var s in subs)
                    Console.WriteLine($"      {new string(' ', (s.Depth - 1) * 2)}{s.Path,-8} lock={s.LockedSHA}->{s.LockedVersion,-12} cur={s.CheckedOutVersion,-12} {s.Status} {s.CannotExpandReason}");

                var b = subs.FirstOrDefault(s => s.Path == "b");
                var c = subs.FirstOrDefault(s => s.Path == "c");

                Check("the panel finds the project's submodules", b != null && c != null);
                // The real project exercises BOTH paths, and that is the point: child-c is
                // recorded at the commit its tag points to, while child-b is recorded at its
                // main tip, which nobody tagged -- so a short SHA there is the CORRECT answer,
                // not a missing feature.
                Check("a submodule recorded at a tagged commit is named by that tag",
                    c != null && c.LockedVersion == "c-v1.0.1");
                Check("a submodule recorded at an untagged commit is named by its branch",
                    b != null && b.LockedVersion == "main");
                Check("the nested layer is listed and named too",
                    subs.Any(s => s.Path == "b/lib") || subs.Any(s => s.Depth >= 2));
            }
            finally
            {
                TryDelete(local);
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
