using System;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class BatchSourcePicker : UserControl
    {
        public BatchSourcePicker()
        {
            InitializeComponent();
        }

        private async void OnPickFolder(object sender, RoutedEventArgs e)
        {
            var path = await PickFolderAsync();
            if (path != null && DataContext is ViewModels.BatchSourcePicker vm)
                vm.FolderPath = path;

            e.Handled = true;
        }

        private async void OnPickCloneDir(object sender, RoutedEventArgs e)
        {
            var path = await PickFolderAsync();
            if (path != null && DataContext is ViewModels.BatchSourcePicker vm)
                vm.CloneDir = path;

            e.Handled = true;
        }

        private async void OnScan(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.BatchSourcePicker vm)
                await vm.ScanLocalAsync();

            e.Handled = true;
        }

        private async void OnDiscover(object sender, RoutedEventArgs e)
        {
            if (DataContext is ViewModels.BatchSourcePicker vm)
                await vm.DiscoverRemoteAsync();

            e.Handled = true;
        }

        /// <summary>
        /// Hands the prepared repositories over to the wizard. Remote ones are cloned first,
        /// because the run commits, checks out and tags locally.
        /// </summary>
        private async void OnNext(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is not ViewModels.BatchSourcePicker vm)
                return;

            var paths = await vm.PrepareAsync();
            if (paths.Count == 0)
                return;

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx })
                return;

            var wizard = new ViewModels.BatchOperation(paths);
            ctx.Popup = wizard;
            await wizard.LoadAsync();
        }

        private async Task<string> PickFolderAsync()
        {
            var toplevel = TopLevel.GetTopLevel(this);
            if (toplevel == null)
                return null;

            try
            {
                var selected = await toplevel.StorageProvider.OpenFolderPickerAsync(
                    new FolderPickerOpenOptions() { AllowMultiple = false });

                if (selected.Count != 1)
                    return null;

                var folder = selected[0];
                var path = folder is { Path: { IsAbsoluteUri: true } uri }
                    ? uri.LocalPath
                    : folder.Path.ToString();

                return path.TrimEnd('\\', '/');
            }
            catch (Exception exception)
            {
                Models.Notification.Send(null, $"选择目录失败: {exception.Message}", true);
                return null;
            }
        }
    }
}
