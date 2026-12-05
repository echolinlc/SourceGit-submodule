using System;
using System.Collections.Generic;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class RepositoryFolderPage : UserControl
    {
        public RepositoryFolderPage()
        {
            InitializeComponent();
        }

        private ViewModels.RepositoryFolderPage ViewModel => DataContext as ViewModels.RepositoryFolderPage;

        private void OnTreeSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            var selected = new List<ViewModels.RepositoryFolderRow>();
            if (sender is ListBox list)
            {
                foreach (var item in list.SelectedItems)
                {
                    if (item is ViewModels.RepositoryFolderRow row)
                        selected.Add(row);
                }
            }

            ViewModel?.SetSelection(selected);
        }

        private void OnToggleFolder(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if ((sender as Control)?.DataContext is ViewModels.RepositoryFolderRow row)
                ViewModel?.Toggle(row);
        }

        /// <summary>A repository row opens the ORIGINAL repository page, unchanged.</summary>
        private void OnRowDoubleTapped(object sender, TappedEventArgs e)
        {
            e.Handled = true;

            if ((sender as Control)?.DataContext is ViewModels.RepositoryFolderRow row && row.IsRepository)
                row.Node.Open();
        }

        private async void OnCloneEntry(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if ((sender as Control)?.DataContext is not ViewModels.RepositoryFolderRow row)
                return;

            var error = await row.Node.CloneEntryAsync();
            if (error == null)
            {
                Models.Notification.Send(null, $"已克隆「{row.Name}」。");
                ViewModel?.Rebuild();
            }
            else
            {
                Models.Notification.Send(null, $"克隆失败：{error}", true);
            }
        }

        private void OnBatchOperation(object sender, RoutedEventArgs e)
        {
            e.Handled = true;
            OpenBatchWizard();
        }

        private void OnOpenSelected(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var vm = ViewModel;
            if (vm == null)
                return;

            foreach (var row in vm.Selection)
            {
                if (row.IsRepository)
                {
                    row.Node.Open();
                    break;
                }
            }
        }

        private void OnRowContextRequested(object sender, ContextRequestedEventArgs e)
        {
            if (sender is not Grid { DataContext: ViewModels.RepositoryFolderRow row } grid)
            {
                e.Handled = true;
                return;
            }

            var menu = new ContextMenu();

            if (row.IsUncloned)
            {
                Add(menu, "克隆到工作区…", "Icons.Clone", async () =>
                {
                    var error = await row.Node.CloneEntryAsync();
                    if (error == null)
                    {
                        Models.Notification.Send(null, $"已克隆「{row.Name}」。");
                        ViewModel?.Rebuild();
                    }
                    else
                    {
                        Models.Notification.Send(null, $"克隆失败：{error}", true);
                    }
                });

                var cloneAndBatch = new MenuItem();
                cloneAndBatch.Header = "克隆并批量操作";
                cloneAndBatch.Icon = this.CreateMenuIcon("Icons.Repositories");
                cloneAndBatch.Click += async (_, ev) =>
                {
                    ev.Handled = true;

                    var error = await row.Node.CloneEntryAsync();
                    if (error != null)
                    {
                        Models.Notification.Send(null, $"克隆失败：{error}", true);
                        return;
                    }

                    ViewModel?.Rebuild();
                    OpenBatchWizard(new List<string> { row.Node.Id });
                };
                menu.Items.Add(cloneAndBatch);
                menu.Items.Add(new MenuItem() { Header = "-" });

                Add(menu, "复制仓库地址", "Icons.Copy", async () =>
                {
                    await this.CopyTextAsync(row.Node.RemoteUrl);
                });
            }
            else if (row.IsRepository)
            {
                Add(menu, "打开", "Icons.Folder.Open", () => row.Node.Open());
                Add(menu, "批量操作此仓库", "Icons.Repositories", () => OpenBatchWizard(new List<string> { row.Node.Id }));
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "打开所在文件夹", "Icons.Explore", () => row.Node.OpenInFileManager());
                Add(menu, "打开终端", "Icons.Terminal", () => row.Node.OpenTerminal());
                Add(menu, "刷新状态", "Icons.Loading", async () => await row.Node.UpdateStatusAsync(true, null));
            }
            else
            {
                var paths = new List<string>();
                ViewModels.RepositoryFolderPage.CollectPathsOf(row.Node, paths);
                Add(menu, $"批量操作此文件夹下全部 ({paths.Count})", "Icons.Repositories",
                    () => OpenBatchWizard(paths), paths.Count > 0);
                Add(menu, "展开全部", "Icons.Folder.Open", () => ViewModel?.SetAllExpanded(true));
                Add(menu, "折叠全部", "Icons.Folder.Open", () => ViewModel?.SetAllExpanded(false));
                menu.Items.Add(new MenuItem() { Header = "-" });
                Add(menu, "在文件管理器中打开", "Icons.Explore", () => Native.OS.OpenInFileManager(
                    row.Node.IsSource || row.Node.IsRemoteProject ? ViewModel.Source.Id : row.Node.Id));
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

        private void OpenBatchWizard(List<string> explicitPaths = null)
        {
            var vm = ViewModel;
            if (vm == null)
                return;

            var targets = explicitPaths;
            if (targets == null)
            {
                targets = vm.SelectedRepositoryPaths();

                if (targets.Count == 0)
                {
                    Models.Notification.Send(null,
                        vm.SelectedUnclonedCount() > 0
                            ? "选中的仓库还没有克隆到本地，请先克隆。"
                            : "请至少选中一个仓库。",
                        true);
                    return;
                }

                if (vm.SelectedUnclonedCount() > 0)
                {
                    Models.Notification.Send(null,
                        $"选中项里有 {vm.SelectedUnclonedCount()} 个未克隆仓库，本次只会处理已在本地的 {targets.Count} 个。",
                        true);
                }
            }

            if (targets.Count == 0)
                return;

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx } || !ctx.CanCreatePopup())
                return;

            var wizard = new ViewModels.BatchOperation(targets);
            ctx.Popup = wizard;
            _ = wizard.LoadAsync();
        }
    }
}
