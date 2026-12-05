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
        /// <summary>
        /// 批量添加: the one entry that adds a local folder, or a remote project, as a source.
        /// Both end up in this same repository list, expanded as a folder hierarchy.
        /// </summary>
        private void OnAddRepositories(object sender, RoutedEventArgs e)
        {
            e.Handled = true;

            var page = this.FindAncestorOfType<LauncherPage>();
            if (page is not { DataContext: ViewModels.LauncherPage ctx } || !ctx.CanCreatePopup())
                return;

            ctx.Popup = new ViewModels.AddRepositories();
        }
    }
}
