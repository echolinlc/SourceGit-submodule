using System;
using System.IO;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;

namespace SourceGit.Views
{
    public partial class WelcomeToolbar : UserControl
    {
        public WelcomeToolbar()
        {
            InitializeComponent();
        }

        private void OnToggleStatusCheckClicked(object sender, RoutedEventArgs e)
        {
            var pref = ViewModels.Preferences.Instance;
            pref.CheckRepositoryStatusOnWelcome = !pref.CheckRepositoryStatusOnWelcome;
        }

        /// <summary>
        /// Adds a local folder as a source. A folder that IS a repository keeps the old
        /// behaviour (just open it); one that merely CONTAINS repositories asks for
        /// confirmation before importing them.
        /// </summary>
        private async void OnAddLocalFolderSource(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var folder = await PickFolderAsync();
            if (string.IsNullOrWhiteSpace(folder))
                return;

            if (Directory.Exists(Path.Combine(folder, ".git")) || File.Exists(Path.Combine(folder, ".git")))
            {
                ViewModels.Preferences.Instance
                    .FindOrAddNodeByRepositoryPath(folder, null, false, true)
                    .Open();
                return;
            }

            var found = await ViewModels.RepositorySourceOps.ScanAsync(folder);
            if (found.Count == 0)
            {
                Models.Notification.Send(null, "该文件夹下未找到仓库。", true);
                return;
            }

            if (FindLauncherPage() is not { } ctx || !ctx.CanCreatePopup())
                return;

            ctx.Popup = new ViewModels.AddFolderSource(folder, found);
        }

        private void OnAddRemoteSource(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            if (FindLauncherPage() is not { } ctx || !ctx.CanCreatePopup())
                return;

            ctx.Popup = new ViewModels.AddRemoteSource();
        }

        private ViewModels.LauncherPage FindLauncherPage()
        {
            var page = this.FindAncestorOfType<LauncherPage>();
            return page is { DataContext: ViewModels.LauncherPage ctx } ? ctx : null;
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
