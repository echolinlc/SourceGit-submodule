using System;
using System.Collections.Generic;
using System.Threading.Tasks;

using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    /// <summary>
    /// One row of a folder page's tree: a folder, a repository, or a not-yet-cloned remote entry.
    /// </summary>
    public class RepositoryFolderRow : ObservableObject
    {
        public RepositoryNode Node { get; init; }

        public int Depth { get; init; }

        public bool IsFolder => Node is { IsRepository: false, IsUncloned: false };

        public bool IsRepository => Node.IsRepository;

        public bool IsUncloned => Node.IsUncloned;

        public string Name => Node.Name;

        /// <summary>Current branch, from the same status query the repository tree uses.</summary>
        public string Branch => Node is { IsRepository: true, Status: not null } ? Node.Status.CurrentBranch : string.Empty;

        public bool HasBranch => Branch.Length > 0;

        public string Badge
        {
            get
            {
                if (Node.IsUncloned)
                    return "未克隆";
                if (Node.IsRepository)
                    return "本地";
                return Node.SourceBadge;
            }
        }

        public bool HasBadge => Badge.Length > 0;

        public string Tooltip => Node.IsRemoteProject || Node.IsSource ? Node.SourceUrl : Node.Id;

        public bool IsExpanded
        {
            get => Node.IsExpanded;
            set
            {
                if (Node.IsExpanded != value)
                {
                    Node.IsExpanded = value;
                    OnPropertyChanged();
                }
            }
        }
    }

    /// <summary>
    /// A folder (or remote project) opened as its own tab.
    ///
    /// It deliberately mirrors the repository page's shape — a toolbar, a sidebar tree, and a
    /// detail area — so it reads as the same kind of page, while the repository page itself is
    /// left completely untouched. Selecting a repository and opening it still lands on the
    /// original repository page.
    /// </summary>
    public class RepositoryFolderPage : ObservableObject
    {
        public RepositoryNode Source { get; }

        public string Title => Source.Name;

        public string RootDisplay => Source.IsRemoteProject ? Source.SourceUrl : Source.Id;

        public bool IsRemote => Source.IsRemoteProject;

        /// <summary>Flattened tree, already honouring the expand state and the filter.</summary>
        public AvaloniaList<RepositoryFolderRow> Rows { get; } = [];

        /// <summary>What the tree currently has selected, kept in sync by the view.</summary>
        public AvaloniaList<RepositoryFolderRow> Selection { get; } = [];

        public string Filter
        {
            get => _filter;
            set
            {
                if (SetProperty(ref _filter, value))
                    Rebuild();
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

        public string SelectionHeader => Selection.Count switch
        {
            0 => "未选中",
            1 => "已选 1 项",
            _ => $"已选 {Selection.Count} 项",
        };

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

        public string Summary => IsRemote
            ? $"{RepositoryCount} 个仓库 · {UnclonedCount} 个未克隆"
            : $"{RepositoryCount} 个仓库 · 全部在本地";

        public RepositoryFolderPage(RepositoryNode source)
        {
            Source = source;

            // A source opened as a page is always shown expanded at its own root.
            source.IsExpanded = true;

            Rebuild();
            _status = Summary;
        }

        public void Rebuild()
        {
            Rows.Clear();

            if (string.IsNullOrWhiteSpace(_filter))
                AppendExpanded(Source.SubNodes, 0);
            else
                AppendMatches(Source.SubNodes, 0);

            OnPropertyChanged(nameof(RepositoryCount));
            OnPropertyChanged(nameof(UnclonedCount));
            OnPropertyChanged(nameof(Summary));
        }

        public void Toggle(RepositoryFolderRow row)
        {
            if (row.IsFolder)
            {
                row.IsExpanded = !row.IsExpanded;
                Rebuild();
            }
        }

        public void SetAllExpanded(bool expanded)
        {
            SetExpandedRecursive(Source.SubNodes, expanded);
            Rebuild();
        }

        public async Task RescanAsync()
        {
            IsBusy = true;
            Status = IsRemote ? "重新检索…" : "重新扫描…";

            try
            {
                var count = await Source.RefreshSourceAsync();
                Rebuild();
                Status = $"{Summary}（本次发现 {count} 项）";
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

        public void SetSelection(IEnumerable<RepositoryFolderRow> rows)
        {
            Selection.Clear();
            if (rows != null)
            {
                foreach (var row in rows)
                    Selection.Add(row);
            }

            OnPropertyChanged(nameof(SelectedCount));
            OnPropertyChanged(nameof(HasSelection));
            OnPropertyChanged(nameof(BatchHeader));
            OnPropertyChanged(nameof(SelectionHeader));
        }

        /// <summary>
        /// The local repository paths to batch-operate on. A selected folder means every
        /// repository under it, which is what a folder row implies.
        /// </summary>
        public List<string> SelectedRepositoryPaths()
        {
            var paths = new List<string>();
            foreach (var row in Selection)
                CollectPaths(row.Node, paths, row.IsRepository);

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var unique = new List<string>();
            foreach (var path in paths)
            {
                if (seen.Add(path))
                    unique.Add(path);
            }

            return unique;
        }

        /// <summary>Repositories that are selected but not available locally yet.</summary>
        public int SelectedUnclonedCount()
        {
            var n = 0;
            foreach (var row in Selection)
            {
                if (row.IsUncloned)
                    n++;
            }
            return n;
        }

        private void AppendExpanded(List<RepositoryNode> nodes, int depth)
        {
            foreach (var node in nodes)
            {
                Rows.Add(new RepositoryFolderRow { Node = node, Depth = depth });

                if (node.IsExpanded && node.SubNodes.Count > 0)
                    AppendExpanded(node.SubNodes, depth + 1);
            }
        }

        private void AppendMatches(List<RepositoryNode> nodes, int depth)
        {
            foreach (var node in nodes)
            {
                if ((node.Name ?? string.Empty).Contains(_filter, StringComparison.OrdinalIgnoreCase))
                    Rows.Add(new RepositoryFolderRow { Node = node, Depth = depth });

                AppendMatches(node.SubNodes, depth + 1);
            }
        }

        private static void SetExpandedRecursive(List<RepositoryNode> nodes, bool expanded)
        {
            foreach (var node in nodes)
            {
                if (!node.IsRepository && !node.IsUncloned)
                    node.IsExpanded = expanded;

                SetExpandedRecursive(node.SubNodes, expanded);
            }
        }

        /// <summary>Every local repository path under a node, recursively.</summary>
        public static void CollectPathsOf(RepositoryNode node, List<string> outs)
        {
            foreach (var child in node.SubNodes)
            {
                if (child.IsRepository)
                    outs.Add(child.Id);

                CollectPathsOf(child, outs);
            }
        }

        private static void CollectPaths(RepositoryNode node, List<string> outs, bool self)
        {
            if (self && node.IsRepository)
                outs.Add(node.Id);

            foreach (var child in node.SubNodes)
                CollectPaths(child, outs, !child.IsUncloned);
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
