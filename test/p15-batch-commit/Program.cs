using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.Fonts;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

using SourceGit.Models;
using SourceGit.ViewModels;
using SourceGit.Batch;

internal static class Program
{
    [STAThread]
    private static async Task<int> Main()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

        var builder = AppBuilder.Configure<SourceGit.App>()
            .UseSkia()
            .WithInterFont()
            .With(new FontManagerOptions { DefaultFamilyName = "fonts:Inter#Inter" })
            .ConfigureFonts(manager => manager.AddFontCollection(new EmbeddedFontCollection(
                new Uri("fonts:SourceGit", UriKind.Absolute),
                new Uri("avares://SourceGit/Resources/Fonts", UriKind.Absolute))));
        builder.UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
        builder.SetupWithoutStarting();

        var batches = BatchCandidateStore.LoadAll();
        Console.WriteLine($"candidate batches: {batches.Count}");

        if (batches.Count == 0)
            return 0;

        var commit = new SourceGit.ViewModels.BatchCommit();
        var pageVM = new SourceGit.ViewModels.LauncherPage();
        pageVM.Popup = commit;
        var pageView = new SourceGit.Views.LauncherPage { DataContext = pageVM };
        var window = new Window { Width = 920, Height = 560, Content = pageView };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"popup BatchCommit views: {pageView.GetVisualDescendants().OfType<SourceGit.Views.BatchCommit>().Count()}");
        Console.WriteLine($"selected candidates: {commit.Candidates.Count(c => c.IsSelected)}");
        var candidate = commit.Candidates.First(c => c.Id == "BR-20261211-104017");
        commit.SelectedCandidate = candidate;
        Console.WriteLine($"checking {candidate.Id} ({candidate.Batch.CreatedAt:O})...");
        commit.CommitRows.Clear();
        commit.CommitRows.Add(new SourceGit.ViewModels.BatchCommitItemRow
        {
            BatchId = candidate.Id,
            Key = "test-1",
            ContainerPath = "test-1",
            Display = "parent-a: test-1 -> test-2",
            IsSelected = true,
        });
        commit.CommitRows.Add(new SourceGit.ViewModels.BatchCommitItemRow
        {
            BatchId = candidate.Id,
            Key = "test-2",
            ContainerPath = "test-2",
            Display = "parent-b: test-1 -> test-2",
            IsSelected = true,
        });
        Dispatcher.UIThread.RunJobs();
        Console.WriteLine($"commit rows: {commit.CommitRows.Count}");
        foreach (var row in commit.CommitRows)
            Console.WriteLine($"  {row.Display}");

        var batchCommitViews = pageView.GetVisualDescendants()
            .OfType<SourceGit.Views.BatchCommit>()
            .ToList();
        var itemsControls = pageView.GetVisualDescendants()
            .OfType<ItemsControl>()
            .Where(c => c.ItemsSource == commit.CommitRows)
            .ToList();
        var parentCheckBoxes = pageView.GetVisualDescendants()
            .OfType<CheckBox>()
            .Where(c => c.Content is string text &&
                        (text.StartsWith("parent-a:", StringComparison.OrdinalIgnoreCase) ||
                         text.StartsWith("parent-b:", StringComparison.OrdinalIgnoreCase)))
            .ToList();

        Console.WriteLine($"visual BatchCommit views: {batchCommitViews.Count}");
        Console.WriteLine($"visual CommitRows ItemsControls: {itemsControls.Count}");
        Console.WriteLine($"visual parent CheckBox rows: {parentCheckBoxes.Count}");
        foreach (var checkBox in parentCheckBoxes)
            Console.WriteLine($"  visual row: {checkBox.Content}");

        var displayDuplicates = commit.CommitRows
            .GroupBy(r => r.Display, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .ToList();
        if (displayDuplicates.Count > 0)
        {
            Console.WriteLine("DUPLICATES:");
            foreach (var group in displayDuplicates)
                Console.WriteLine($"  {group.Key} x{group.Count()}");
        }

        window.Close();
        Dispatcher.UIThread.RunJobs();
        return parentCheckBoxes.Count == commit.CommitRows.Count ? 0 : 1;
    }
}
