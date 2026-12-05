using System;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class RepositoryFolderToolbar : UserControl
    {
        public RepositoryFolderToolbar()
        {
            InitializeComponent();
        }

        private async void OnRescan(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.RepositoryFolderPage vm)
                await vm.RescanAsync();
        }

        private void OnExpandAll(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.RepositoryFolderPage vm)
                vm.SetAllExpanded(true);
        }

        private void OnCollapseAll(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.RepositoryFolderPage vm)
                vm.SetAllExpanded(false);
        }

        private void OnBatchOperation(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is not ViewModels.RepositoryFolderPage vm)
                return;

            var paths = vm.SelectedRepositoryPaths();
            if (paths.Count == 0)
            {
                Models.Notification.Send(null,
                    vm.SelectedUnclonedCount() > 0
                        ? "选中的仓库还没有克隆到本地，请先克隆（或对其使用直连模式）。"
                        : "请至少选中一个仓库。",
                    true);
                return;
            }

            if (vm.SelectedUnclonedCount() > 0)
            {
                Models.Notification.Send(null,
                    $"选中项里有 {vm.SelectedUnclonedCount()} 个未克隆仓库，本次只会处理已在本地的 {paths.Count} 个。",
                    true);
            }

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx } || !ctx.CanCreatePopup())
                return;

            var wizard = new ViewModels.BatchOperation(paths);
            ctx.Popup = wizard;
            _ = wizard.LoadAsync();
        }
    }
}
