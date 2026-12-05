using System;
using System.Collections.Generic;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class SourcePageView : UserControl
    {
        public SourcePageView()
        {
            InitializeComponent();
        }

        private ViewModels.SourcePage ViewModel => DataContext as ViewModels.SourcePage;

        private void OnTreeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = new List<ViewModels.RepositoryNode>();
            if (sender is ListBox list)
            {
                foreach (var item in list.SelectedItems)
                {
                    if (item is ViewModels.RepositoryNode node)
                        selected.Add(node);
                }
            }

            ViewModel?.SetSelection(selected);
        }

        private void OnToggleNode(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if ((sender as Control)?.DataContext is ViewModels.RepositoryNode node)
                ViewModel?.ToggleExpand(node);
        }

        /// <summary>
        /// A repository row opens the ORIGINAL repository page — the same page, with the same
        /// code operations (histories, changes, branches, remotes, submodules…) as before.
        /// </summary>
        private void OnRowDoubleTapped(object sender, TappedEventArgs e)
        {
            if (sender is Grid { DataContext: ViewModels.RepositoryNode node })
            {
                if (node.IsRepository)
                    node.Open();

                e.Handled = true;
            }
        }

        private async void OnCloneEntry(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if ((sender as Control)?.DataContext is not ViewModels.RepositoryNode node)
                return;

            var error = await node.CloneEntryAsync();
            if (error == null)
            {
                Models.Notification.Send(null, $"已克隆「{node.Name}」。");
                ViewModel?.RebuildRows();
            }
            else
            {
                Models.Notification.Send(null, $"克隆失败：{error}", true);
            }
        }

        private void OnRowContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is not Grid { DataContext: ViewModels.RepositoryNode node } grid)
            {
                e.Handled = true;
                return;
            }

            var menu = new ContextMenu();

            if (node.IsUncloned)
            {
                Add(menu, "克隆到工作区…", "Icons.Clone", async () => await CloneAsync(node));
                Add(menu, "批量操作此仓库（克隆后）", "Icons.Repositories", async () =>
                {
                    if (await CloneAsync(node) == null)
                        OpenBatchWizard([node.Id]);
                });
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "复制仓库地址", "Icons.Copy", async () => await this.CopyTextAsync(node.RemoteUrl));
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "移除", "Icons.Clear", () =>
                {
                    ViewModels.Preferences.Instance.RemoveNode(node, true);
                    ViewModel?.RebuildRows();
                });
            }
            else if (node.IsRepository)
            {
                Add(menu, "打开（代码操作）", "Icons.Folder.Open", () => node.Open());
                Add(menu, "批量操作此仓库", "Icons.Repositories", () => OpenBatchWizard([node.Id]));
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "打开所在文件夹", "Icons.Explore", () => node.OpenInFileManager());
                Add(menu, "打开终端", "Icons.Terminal", () => node.OpenTerminal());
                Add(menu, "刷新状态", "Icons.Loading", async () => await node.UpdateStatusAsync(true, null));
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "编辑", "Icons.Edit", () => node.Edit());
                Add(menu, "删除", "Icons.Clear", () => node.Delete());
            }
            else if (node.IsSource)
            {
                Add(menu, "重新扫描 / 重新检索", "Icons.Loading", async () =>
                {
                    if (ViewModel != null)
                        await ViewModel.RescanAsync();
                });
                Add(menu, "克隆全部未克隆项", "Icons.Clone", async () =>
                {
                    if (ViewModel != null)
                        Models.Notification.Send(null, $"克隆完成，失败 {await ViewModel.CloneAllPendingAsync()} 个。");
                }, ViewModel?.UnclonedCount > 0);
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "移除来源", "Icons.Clear", () => node.RemoveSource());
                Add(menu, "编辑", "Icons.Edit", () => node.Edit());
            }
            else
            {
                var paths = new List<string>();
                ViewModels.SourcePage.CollectSubtreePaths(node, paths);
                Add(menu, $"批量操作此文件夹下全部 ({paths.Count})", "Icons.Repositories",
                    () => OpenBatchWizard(paths), paths.Count > 0);
                Add(menu, "展开全部", "Icons.Folder.Open", () => ViewModel?.SetAllExpanded(true));
                Add(menu, "折叠全部", "Icons.Folder.Open", () => ViewModel?.SetAllExpanded(false));
            }

            menu.Open(grid);
            e.Handled = true;
        }

        private void Add(ContextMenu menu, string header, string icon, Action action, bool enabled = true)
        {
            var item = new MenuItem();
            item.Header = header;
            item.Icon = this.CreateMenuIcon(icon);
            item.IsEnabled = enabled;
            item.Click += (_, e) =>
            {
                e.Handled = true;
                action();
            };
            menu.Items.Add(item);
        }

        private async System.Threading.Tasks.Task<string> CloneAsync(ViewModels.RepositoryNode node)
        {
            var error = await node.CloneEntryAsync();
            if (error == null)
            {
                Models.Notification.Send(null, $"已克隆「{node.Name}」。");
                ViewModel?.RebuildRows();
            }
            else
            {
                Models.Notification.Send(null, $"克隆失败：{error}", true);
            }

            return error;
        }

        private void OpenBatchWizard(List<string> explicitPaths)
        {
            var vm = ViewModel;
            if (vm == null)
                return;

            var targets = explicitPaths ?? vm.SelectedRepositoryPaths();
            if (targets.Count == 0)
            {
                if (vm.SelectedUnclonedCount() > 0)
                    Models.Notification.Send(null, "选中的仓库还没有克隆到本地，请先克隆。", true);
                else
                    Models.Notification.Send(null, "请至少选中一个仓库。", true);
                return;
            }

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx } || !ctx.CanCreatePopup())
                return;

            var wizard = new ViewModels.BatchOperation(targets);
            ctx.Popup = wizard;
            _ = wizard.LoadAsync();
        }
    }
}
