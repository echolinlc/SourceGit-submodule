using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    /// A source (folder or remote project) opened in its own tab.
    ///
    /// The body is the SAME repository tree the repository list uses — same rows, same badges,
    /// same context menus — only scoped to this source instead of the whole workspace. Nothing
    /// about the repository page changes; opening a repository from here still lands there.
    /// </summary>
    public class SourcePage : ObservableObject
    {
        public RepositoryNode Source { get; }

        public string Title => Source.Name;

        public string RootDisplay => Source.IsRemoteProject ? Source.SourceUrl : Source.Id;

        public bool IsRemote => Source.IsRemoteProject;

        /// <summary>Flattened tree of the source, indented through each node's Depth.</summary>
        public AvaloniaList<RepositoryNode> Rows { get; } = [];

        public AvaloniaList<RepositoryNode> Selection { get; } = [];

        public string Filter
        {
            get => _filter;
            set
            {
                if (SetProperty(ref _filter, value))
                    RebuildRows();
            }
        }

        public bool IsBusy
        {
            get => _isBusy;
            set => SetProperty(ref _isBusy, value);
        }

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        public int SelectedCount => Selection.Count;

        public bool HasSelection => Selection.Count > 0;

        public string BatchHeader => Selection.Count > 0 ? $"批量操作 ({Selection.Count})" : "批量操作";

        public int RepositoryCount
        {
            get
            {
                var n = 0;
                CountRepositories(Source, ref n);
                return n;
            }
        }

        public int UnclonedCount
        {
            get
            {
                var n = 0;
                CountUncloned(Source, ref n);
                return n;
            }
        }

        public string Summary => $"{RepositoryCount} 个仓库 · {UnclonedCount} 个未克隆";

        public SourcePage(RepositoryNode source)
        {
            Source = source;
            Source.IsExpanded = true;
            RebuildRows();
            _status = Summary;
        }

        public void RebuildRows()
        {
            Rows.Clear();

            if (string.IsNullOrWhiteSpace(_filter))
                AppendExpanded(Source, 0);
            else
                AppendMatches(Source, 0);

            OnPropertyChanged(nameof(RepositoryCount));
            OnPropertyChanged(nameof(UnclonedCount));
            OnPropertyChanged(nameof(Summary));
        }

        public void ToggleExpand(RepositoryNode node)
        {
            if (node is { IsRepository: false, IsUncloned: false })
            {
                node.IsExpanded = !node.IsExpanded;
                RebuildRows();
            }
        }

        public void SetAllExpanded(bool expanded)
        {
            SetExpandedRecursive(Source.SubNodes, expanded);
            RebuildRows();
        }

        /// <summary>Re-scans (local) or re-lists (remote) the source.</summary>
        public async Task RescanAsync(CancellationToken cancellationToken = default)
        {
            IsBusy = true;
            Status = IsRemote ? "重新检索…" : "重新扫描…";

            try
            {
                await Source.RefreshSourceAsync();
                RebuildRows();
                Status = Summary;
            }
            catch (Exception e)
            {
                Status = $"失败：{e.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        public void SetSelection(IEnumerable<RepositoryNode> nodes)
        {
            Selection.Clear();
            if (nodes != null)
            {
                foreach (var node in nodes)
                    Selection.Add(node);
            }

            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(BatchHeader));
        }

        /// <summary>Local paths to batch-operate on; a selected folder means everything under it.</summary>
        public List<string> SelectedRepositoryPaths()
        {
            var paths = new List<string>();
            foreach (var node in Selection)
                CollectPaths(node, paths, node.IsRepository);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<string>();
            foreach (var path in paths)
            {
                if (seen.Add(path))
                    unique.Add(path);
            }

            return unique;
        }

        public int SelectedUnclonedCount()
        {
            var n = 0;
            foreach (var node in Selection)
            {
                if (node.IsUncloned)
                    n++;

                CountUncloned(node, ref n);
            }

            return n;
        }

        /// <summary>Clones every entry of this source that is not local yet.</summary>
        public async Task<int> CloneAllPendingAsync()
        {
            var pending = new List<RepositoryNode>();
            CollectUncloned(Source.SubNodes, pending);

            var failed = 0;
            for (var i = 0; i < pending.Count; i++)
            {
                Status = $"克隆 ({i + 1}/{pending.Count}) {pending[i].Name} …";
                if (await pending[i].CloneEntryAsync(Source.GetSourceCredential()) != null)
                    failed++;
            }

            await Source.RefreshSourceAsync();
            RebuildRows();

            Status = failed == 0
                ? $"已克隆 {pending.Count} 个仓库"
                : $"克隆完成：成功 {pending.Count - failed}，失败 {failed}";

            return failed;
        }

        private void AppendExpanded(RepositoryNode node, int depth)
        {
            foreach (var child in node.SubNodes)
            {
                child.Depth = depth;
                Rows.Add(child);

                if (child.IsExpanded && child.SubNodes.Count > 0)
                    AppendExpanded(child, depth + 1);
            }
        }

        private void AppendMatches(RepositoryNode node, int depth)
        {
            foreach (var child in node.SubNodes)
            {
                if ((child.Name ?? string.Empty).Contains(_filter, StringComparison.OrdinalIgnoreCase))
                {
                    child.Depth = depth;
                    Rows.Add(child);
                }

                AppendMatches(child, depth + 1);
            }
        }

        private static void SetExpandedRecursive(List<RepositoryNode> nodes, bool expanded)
        {
            foreach (var node in nodes)
            {
                if (node is { IsRepository: false, IsUncloned: false })
                    node.IsExpanded = expanded;

                SetExpandedRecursive(node.SubNodes, expanded);
            }
        }

        /// <summary>Every local repository path in this source (used by the folder batch button).</summary>
        public List<string> AllRepositoryPaths()
        {
            var paths = new List<string>();
            CollectSubtreePaths(Source, paths);
            return paths;
        }

        /// <summary>Every local repository path under a node, recursively.</summary>
        public static void CollectSubtreePaths(RepositoryNode node, List<string> outs)
        {
            foreach (var child in node.SubNodes)
            {
                if (child.IsRepository)
                    outs.Add(child.Id);

                CollectSubtreePaths(child, outs);
            }
        }

        private static void CollectPaths(RepositoryNode node, List<string> outs, bool self)
        {
            if (self && node.IsRepository)
                outs.Add(node.Id);

            foreach (var child in node.SubNodes)
                CollectPaths(child, outs, !child.IsUncloned);
        }

        private static void CollectUncloned(List<RepositoryNode> nodes, List<RepositoryNode> outs)
        {
            foreach (var node in nodes)
            {
                if (node.IsUncloned)
                    outs.Add(node);

                CollectUncloned(node.SubNodes, outs);
            }
        }

        private static void CountRepositories(RepositoryNode node, ref int count)
        {
            foreach (var child in node.SubNodes)
            {
                if (child.IsRepository)
                    count++;

                CountRepositories(child, ref count);
            }
        }

        private static void CountUncloned(RepositoryNode node, ref int n)
        {
            foreach (var child in node.SubNodes)
            {
                if (child.IsUncloned)
                    n++;

                CountUncloned(child, ref n);
            }
        }

        private string _filter = string.Empty;
        private bool _isBusy;
        private string _status = string.Empty;
    }
}
