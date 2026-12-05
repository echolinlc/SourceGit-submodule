using System;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class SourcePageToolbar : UserControl
    {
        public SourcePageToolbar()
        {
            InitializeComponent();
        }

        private async void OnRescan(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.SourcePage vm)
                await vm.RescanAsync();
        }

        private void OnExpandAll(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.SourcePage vm)
                vm.SetAllExpanded(true);
        }

        private void OnCollapseAll(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.SourcePage vm)
                vm.SetAllExpanded(false);
        }

        private async void OnCloneAll(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is not ViewModels.SourcePage vm)
                return;

            var failed = await vm.CloneAllPendingAsync();
            Models.Notification.Send(null,
                failed == 0 ? "已克隆全部未克隆仓库。" : $"克隆完成，失败 {failed} 个。",
                failed > 0);
        }

        private void OnBatchOperation(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is not ViewModels.SourcePage vm)
                return;

            var paths = vm.SelectedRepositoryPaths();
            if (paths.Count == 0)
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
