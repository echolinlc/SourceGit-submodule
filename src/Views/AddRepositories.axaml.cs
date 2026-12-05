using System;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace SourceGit.Views
{
    public partial class AddRepositories : UserControl
    {
        public AddRepositories()
        {
            InitializeComponent();
        }

        private async void OnPickFolder(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var path = await PickFolderAsync();
            if (path != null && DataContext is ViewModels.AddRepositories vm)
                vm.FolderPath = path;
        }

        private async void OnPickCloneDir(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var path = await PickFolderAsync();
            if (path != null && DataContext is ViewModels.AddRepositories vm)
                vm.CloneDir = path;
        }

        private async void OnScan(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.AddRepositories vm)
                await vm.ScanLocalAsync();
        }

        private async void OnDiscover(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (DataContext is ViewModels.AddRepositories vm)
                await vm.DiscoverAsync();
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

                return path.TrimEnd('\\', '/').Replace('\\', '/');
            }
            catch (Exception exception)
            {
                Models.Notification.Send(null, $"选择目录失败: {exception.Message}", true);
                return null;
            }
        }
    }
}
