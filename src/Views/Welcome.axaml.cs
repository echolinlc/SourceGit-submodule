using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public class RepositoryTreeNodeToggleButton : ToggleButton
    {
        protected override Type StyleKeyOverride => typeof(ToggleButton);

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed &&
                DataContext is ViewModels.RepositoryNode { IsRepository: false } node)
                ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);

            e.Handled = true;
        }
    }

    public class RepositoryListBox : ListBoxEx
    {
        protected override Type StyleKeyOverride => typeof(ListBox);

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (SelectedItem is ViewModels.RepositoryNode node && e.KeyModifiers == KeyModifiers.None)
            {
                if (e.Key is Key.Left)
                {
                    if (node.IsExpanded)
                        ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);
                    else if (FindParent(node) is { } parent)
                        Select(parent);

                    e.Handled = true;
                }
                else if (e.Key is Key.Right && node.SubNodes.Count > 0)
                {
                    if (!node.IsExpanded)
                        ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);
                    else
                        Select(node.SubNodes[0]);
                }
            }

            if (!e.Handled)
                base.OnKeyDown(e);
        }

        private ViewModels.RepositoryNode FindParent(ViewModels.RepositoryNode item)
        {
            if (item.Depth == 0)
                return null;

            var idx = Items.IndexOf(item);
            if (idx < 1)
                return null;

            for (var i = idx - 1; i >= 0; i--)
            {
                if (Items[i] is ViewModels.RepositoryNode node && node.Depth < item.Depth)
                    return node;
            }

            return null;
        }
    }

    public partial class Welcome : UserControl
    {
        public Welcome()
        {
            InitializeComponent();
        }

        protected override async void OnLoaded(RoutedEventArgs e)
        {
            base.OnLoaded(e);
            SearchBox.Focus(NavigationMethod.Directional);
            if (ViewModels.Preferences.Instance.CheckRepositoryStatusOnWelcome)
                await ViewModels.Welcome.Instance.UpdateStatusAsync(false, ViewModels.Welcome.Instance.StatusCheckCancellationToken);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (!e.Handled && e.KeyModifiers == KeyModifiers.None)
            {
                if (e.Key == Key.Down && ViewModels.Welcome.Instance.Rows.Count > 0)
                {
                    TreeContainer.SelectedIndex = 0;
                    TreeContainer.Focus(NavigationMethod.Directional);
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    var page = this.FindAncestorOfType<LauncherPage>();
                    if (page is { DataContext: ViewModels.LauncherPage ctx } && ctx.Popup == null)
                        OnClearSearchFilter(this, e);
                }
                else if (e.Key == Key.Enter)
                {
                    if (TreeContainer.SelectedItem is ViewModels.RepositoryNode { IsRepository: true } node)
                    {
                        node.Open();
                        e.Handled = true;
                    }
                }
                else if (e.Key == Key.Delete || e.Key == Key.Back)
                {
                    if (TreeContainer.SelectedItem is ViewModels.RepositoryNode node)
                    {
                        node.Delete();
                        e.Handled = true;
                    }
                }
            }
        }

        private void OnSearchHotKey(object sender, RoutedEventArgs e)
        {
            SearchBox.Focus(NavigationMethod.Directional);
            e.Handled = true;
        }

        private void OnClearSearchFilter(object sender, RoutedEventArgs e)
        {
            ViewModels.Welcome.Instance.ClearSearchFilter();
            SearchBox.Focus(NavigationMethod.Directional);
            e.Handled = true;
        }

        /// <summary>
        /// The visible entry point: opens the source picker, which can work on the tree
        /// selection, a scanned local folder, or a remote base URL.
        /// </summary>
        private void OnBatchOperationClicked(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx } || !ctx.CanCreatePopup())
                return;

            ctx.Popup = new ViewModels.BatchSourcePicker(SelectedRepositoryPaths(null));
        }

        private void OnTreeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            BatchOperationButton.IsEnabled = TreeContainer.SelectedItems is { Count: > 0 };
        }

        private void OnTreeNodeContextRequested(object sender, ContextRequestedEventArgs ev)
        {
            if (sender is Grid { DataContext: ViewModels.RepositoryNode node } grid)
            {
                var menu = new ContextMenu();

                var refreshStatus = new MenuItem();
                refreshStatus.Header = App.Text("Welcome.RefreshStatus");
                refreshStatus.Icon = this.CreateMenuIcon("Icons.Loading");
                refreshStatus.Click += async (_, e) =>
                {
                    await node.UpdateStatusAsync(true, null);
                    e.Handled = true;
                };

                var edit = new MenuItem();
                edit.Header = App.Text("Welcome.Edit");
                edit.Icon = this.CreateMenuIcon("Icons.Edit");
                edit.Click += (_, e) =>
                {
                    node.Edit();
                    e.Handled = true;
                };

                var move = new MenuItem();
                move.Header = App.Text("Welcome.Move");
                move.Icon = this.CreateMenuIcon("Icons.MoveTo");
                move.Click += (_, e) =>
                {
                    node.Move();
                    e.Handled = true;
                };

                var delete = new MenuItem();
                delete.Header = App.Text("Welcome.Delete");
                delete.Icon = this.CreateMenuIcon("Icons.Clear");
                delete.Click += (_, e) =>
                {
                    node.Delete();
                    e.Handled = true;
                };

                // --- batch operations -------------------------------------------------
                var selectedRepos = SelectedRepositoryPaths(node);
                var batch = new MenuItem();
                batch.Header = selectedRepos.Count > 0
                    ? $"{App.Text("Welcome.BatchOperation")} ({selectedRepos.Count})"
                    : App.Text("Welcome.BatchOperation");
                batch.Icon = this.CreateMenuIcon("Icons.Repositories");
                batch.IsEnabled = selectedRepos.Count > 0;
                batch.Click += (_, e) =>
                {
                    ShowBatchSelection(selectedRepos);
                    e.Handled = true;
                };

                var batchGroup = new MenuItem();
                batchGroup.Header = App.Text("Welcome.BatchOperationGroup");
                batchGroup.Icon = this.CreateMenuIcon("Icons.Folder.Open");
                batchGroup.Click += (_, e) =>
                {
                    ShowBatchSelection(Batch.BatchRepositorySelection.ResolveSubtree(ToBatchNode(node)));
                    e.Handled = true;
                };

                var batchAll = new MenuItem();
                batchAll.Header = App.Text("Welcome.BatchOperationAll");
                batchAll.Icon = this.CreateMenuIcon("Icons.Repositories");
                batchAll.Click += (_, e) =>
                {
                    ShowBatchSelection(AllRepositoryPaths());
                    e.Handled = true;
                };

                if (!node.IsRepository)
                {
                    if (node.SubNodes.Count > 0)
                    {
                        var openAll = new MenuItem();
                        openAll.Header = App.Text("Welcome.OpenAllInNode");
                        openAll.Icon = this.CreateMenuIcon("Icons.Folder.Open");
                        openAll.Click += (_, e) =>
                        {
                            node.Open();
                            e.Handled = true;
                        };

                        menu.Items.Add(openAll);
                        menu.Items.Add(refreshStatus);
                        menu.Items.Add(new MenuItem() { Header = "-" });
                    }

                    var addSubFolder = new MenuItem();
                    addSubFolder.Header = App.Text("Welcome.AddSubFolder");
                    addSubFolder.Icon = this.CreateMenuIcon("Icons.Folder.Add");
                    addSubFolder.Click += (_, e) =>
                    {
                        node.AddSubFolder();
                        e.Handled = true;
                    };

                    menu.Items.Add(addSubFolder);
                    menu.Items.Add(edit);
                    menu.Items.Add(move);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(delete);
                }
                else if (Directory.Exists(node.Id))
                {
                    var open = new MenuItem();
                    open.Header = App.Text("Welcome.OpenOrInit");
                    open.Icon = this.CreateMenuIcon("Icons.Folder.Open");
                    open.Click += (_, e) =>
                    {
                        node.Open();
                        e.Handled = true;
                    };

                    var explore = new MenuItem();
                    explore.Header = App.Text("Repository.Explore");
                    explore.Icon = this.CreateMenuIcon("Icons.Explore");
                    explore.Click += (_, e) =>
                    {
                        node.OpenInFileManager();
                        e.Handled = true;
                    };

                    var terminal = new MenuItem();
                    terminal.Header = App.Text("Repository.Terminal");
                    terminal.Icon = this.CreateMenuIcon("Icons.Terminal");
                    terminal.Click += (_, e) =>
                    {
                        node.OpenTerminal();
                        e.Handled = true;
                    };

                    menu.Items.Add(open);
                    menu.Items.Add(refreshStatus);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(explore);
                    menu.Items.Add(terminal);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(edit);
                    menu.Items.Add(move);
                    menu.Items.Add(new MenuItem() { Header = "-" });
                    menu.Items.Add(delete);
                }
                else
                {
                    menu.Items.Add(delete);
                }

                menu.Items.Add(new MenuItem() { Header = "-" });
                menu.Items.Add(batch);
                if (!node.IsRepository)
                    menu.Items.Add(batchGroup);
                menu.Items.Add(batchAll);

                menu.Open(grid);
            }

            ev.Handled = true;
        }

        /// <summary>
        /// Repository paths a batch operation covers for the current selection.
        /// Right-clicking a node that is not part of the selection acts on that node
        /// alone, which is the usual multi-select context-menu behaviour.
        /// </summary>
        private List<string> SelectedRepositoryPaths(ViewModels.RepositoryNode clicked)
        {
            var nodes = new List<ViewModels.RepositoryNode>();
            if (TreeContainer.SelectedItems != null)
            {
                foreach (var item in TreeContainer.SelectedItems)
                {
                    if (item is ViewModels.RepositoryNode node)
                        nodes.Add(node);
                }
            }

            if (clicked != null && !nodes.Contains(clicked))
                nodes = [clicked];

            return Batch.BatchRepositorySelection.ResolveSelected(nodes.Select(ToBatchNode));
        }

        private static List<string> AllRepositoryPaths()
        {
            return Batch.BatchRepositorySelection.ResolveAll(
                ViewModels.Preferences.Instance.RepositoryNodes.Select(ToBatchNode));
        }

        private static Batch.BatchRepositoryNode ToBatchNode(ViewModels.RepositoryNode node)
        {
            var result = new Batch.BatchRepositoryNode
            {
                IsRepository = node.IsRepository,
                DisplayName = node.Name,
                Path = node.IsRepository ? node.Id : string.Empty,
            };

            foreach (var child in node.SubNodes)
                result.Children.Add(ToBatchNode(child));

            return result;
        }

        /// <summary>
        /// Entry point for batch operations. P4 replaces this with the wizard; for now it
        /// confirms what the selection resolved to, so the wiring is observable.
        /// </summary>
        private async void ShowBatchSelection(List<string> repositories)
        {
            if (repositories.Count == 0)
            {
                Models.Notification.Send("Batch", App.Text("Welcome.BatchOperationEmpty"), true);
                return;
            }

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx } || !ctx.CanCreatePopup())
                return;

            var vm = new ViewModels.BatchOperation(repositories);
            ctx.Popup = vm;
            await vm.LoadAsync();

        }

        private void OnPointerPressedTreeNode(object sender, PointerPressedEventArgs e)
        {
            if (e.GetCurrentPoint(sender as Visual).Properties.IsLeftButtonPressed)
            {
                _pressTreeNodeEvent = e;
                _startDragTreeNode = false;
            }
            else
            {
                _pressTreeNodeEvent = null;
                _startDragTreeNode = false;
            }
        }

        private void OnPointerReleasedOnTreeNode(object _1, PointerReleasedEventArgs _2)
        {
            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private async void OnPointerMovedOverTreeNode(object sender, PointerEventArgs e)
        {
            if (_pressTreeNodeEvent != null &&
                !_startDragTreeNode &&
                sender is Grid { DataContext: ViewModels.RepositoryNode node } grid)
            {
                var delta = e.GetPosition(grid) - _pressTreeNodeEvent.GetPosition(grid);
                var sizeSquired = delta.X * delta.X + delta.Y * delta.Y;
                if (sizeSquired < 64)
                    return;

                _startDragTreeNode = true;

                var data = new DataTransfer();
                data.Add(DataTransferItem.Create(_dndRepoNode, node.Id));
                await DragDrop.DoDragDropAsync(_pressTreeNodeEvent, data, DragDropEffects.Move);
            }
        }

        private void OnTreeViewLostFocus(object _1, RoutedEventArgs _2)
        {
            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private void DragOverTreeView(object sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.Contains(_dndRepoNode))
            {
                e.DragEffects = DragDropEffects.Move;
                e.Handled = true;
            }
            else
            {
                e.DragEffects = DragDropEffects.None;
                e.Handled = true;
            }
        }

        private async void DropOnTreeView(object sender, DragEventArgs e)
        {
            if (e.DataTransfer.TryGetValue(_dndRepoNode) is { Length: > 1 } nodeId)
            {
                var moved = ViewModels.Welcome.Instance.FindNodeById(nodeId);
                ViewModels.Welcome.Instance.MoveNode(moved, null);
                e.Handled = true;
            }
            else if (e.DataTransfer.Contains(DataFormat.File))
            {
                e.Handled = true;

                var items = e.DataTransfer.TryGetFiles() ?? [];
                var refresh = false;

                foreach (var item in items)
                {
                    var root = item.Path.LocalPath;
                    if (!Directory.Exists(root))
                    {
                        if (File.Exists(root))
                            root = Path.GetDirectoryName(root);
                        else
                            continue;
                    }

                    var rs = await ViewModels.Welcome.Instance.GetRepositoryRootAsync(root);
                    if (!rs.IsSuccess)
                    {
                        if (Models.SafeDirectories.IsUntrustedRepository(rs.StdErr) &&
                            Models.SafeDirectories.TryGetSafeDirectoryValue(root, rs.StdErr, out var safeDirectory))
                        {
                            var pageView = this.FindAncestorOfType<LauncherPage>();
                            if (pageView is { DataContext: ViewModels.LauncherPage page })
                            {
                                page.Popup = new ViewModels.TrustRepository(page.Node.Id, root, rs.StdErr, safeDirectory, null, false, false, 0);
                                break; // Stop processing further because `SourceGit` only supports processing one popup at a time.
                            }
                        }
                    }
                    else
                    {
                        await ViewModels.Welcome.Instance.AddRepositoryAsync(rs.StdOut.Trim(), null, true, false);
                        refresh = true;
                    }
                }

                if (refresh)
                    ViewModels.Welcome.Instance.Refresh();
            }

            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private void DragOverTreeNode(object sender, DragEventArgs e)
        {
            if (e.DataTransfer.Contains(DataFormat.File) || e.DataTransfer.Contains(_dndRepoNode))
            {
                if (sender is not Grid { DataContext: ViewModels.RepositoryNode })
                    return;

                e.DragEffects = DragDropEffects.Move;
                e.Handled = true;
            }
        }

        private async void DropOnTreeNode(object sender, DragEventArgs e)
        {
            if (sender is not Grid grid)
                return;

            if (grid.DataContext is not ViewModels.RepositoryNode to)
            {
                e.Handled = true;
                return;
            }

            if (to.IsRepository)
                to = ViewModels.Welcome.Instance.FindParentGroup(to);

            if (e.DataTransfer.TryGetValue(_dndRepoNode) is { } nodeId)
            {
                e.Handled = true;

                var moved = ViewModels.Welcome.Instance.FindNodeById(nodeId);
                if (to != moved)
                    ViewModels.Welcome.Instance.MoveNode(moved, to);
            }
            else if (e.DataTransfer.Contains(DataFormat.File))
            {
                e.Handled = true;

                var items = e.DataTransfer.TryGetFiles() ?? [];
                var refresh = false;

                foreach (var item in items)
                {
                    var root = item.Path.LocalPath;
                    if (!Directory.Exists(root))
                    {
                        if (File.Exists(root))
                            root = Path.GetDirectoryName(root);
                        else
                            continue;
                    }

                    var rs = await ViewModels.Welcome.Instance.GetRepositoryRootAsync(root);
                    if (!rs.IsSuccess)
                    {
                        if (Models.SafeDirectories.IsUntrustedRepository(rs.StdErr) &&
                            Models.SafeDirectories.TryGetSafeDirectoryValue(root, rs.StdErr, out var safeDirectory))
                        {
                            var pageView = this.FindAncestorOfType<LauncherPage>();
                            if (pageView is { DataContext: ViewModels.LauncherPage page })
                            {
                                page.Popup = new ViewModels.TrustRepository(page.Node.Id, root, rs.StdErr, safeDirectory, to, false, false, 0);
                                break; // Stop processing further because `SourceGit` only supports processing one popup at a time.
                            }
                        }
                    }
                    else
                    {
                        await ViewModels.Welcome.Instance.AddRepositoryAsync(rs.StdOut.Trim(), to, true, false);
                        refresh = true;
                    }
                }

                if (refresh)
                    ViewModels.Welcome.Instance.Refresh();
            }

            _pressTreeNodeEvent = null;
            _startDragTreeNode = false;
        }

        private void OnDoubleTappedTreeNode(object sender, TappedEventArgs e)
        {
            if (sender is Grid { DataContext: ViewModels.RepositoryNode node })
            {
                if (node.IsRepository)
                    node.Open();
                else
                    ViewModels.Welcome.Instance.ToggleNodeIsExpanded(node);

                e.Handled = true;
            }
        }

        private PointerPressedEventArgs _pressTreeNodeEvent = null;
        private bool _startDragTreeNode = false;
        private readonly DataFormat<string> _dndRepoNode = DataFormat.CreateStringApplicationFormat("sourcegit-dnd-repo-node");
    }
}
