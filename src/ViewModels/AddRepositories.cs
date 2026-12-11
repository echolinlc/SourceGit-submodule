using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

using SourceGit.Batch;

namespace SourceGit.ViewModels
{
    /// <summary>What to do with a remote folder once it has been listed.</summary>
    public enum RemoteAddMode
    {
        /// <summary>List it only; every entry shows as 未克隆 and can be cloned later.</summary>
        JustShow,

        /// <summary>Download everything first, then show it.</summary>
        CloneAll,

        /// <summary>Never download: batch runs rewrite the remotes directly and push.</summary>
        DirectRemote,
    }

    /// <summary>
    /// The one dialog behind 批量添加: add a local folder or a remote project as a source.
    ///
    /// Everything it registers ends up in the SAME place — the native repository list, expanded
    /// as a folder hierarchy. This page's only added control is the batch button.
    /// </summary>
    public class AddRepositories : Popup
    {
        public bool IsLocalMode
        {
            get => _isLocalMode;
            set
            {
                if (SetProperty(ref _isLocalMode, value))
                {
                    OnPropertyChanged(nameof(IsRemoteMode));
                    Status = string.Empty;
                    Entries.Clear();
                    OnPropertyChanged(nameof(HasEntries));
                }
            }
        }

        public bool IsRemoteMode
        {
            get => !_isLocalMode;
            set
            {
                if (value)
                    IsLocalMode = false;
            }
        }

        public string FolderPath
        {
            get => _folderPath;
            set => SetProperty(ref _folderPath, value);
        }

        public string RemoteUrl
        {
            get => _remoteUrl;
            set => SetProperty(ref _remoteUrl, value);
        }

        public string RemoteUser
        {
            get => _remoteUser;
            set => SetProperty(ref _remoteUser, value);
        }

        public string RemotePassword
        {
            get => _remotePassword;
            set => SetProperty(ref _remotePassword, value);
        }

        public string CloneDir
        {
            get => _cloneDir;
            set => SetProperty(ref _cloneDir, value);
        }

        public bool JustShow
        {
            get => _mode == RemoteAddMode.JustShow;
            set { if (value) SetMode(RemoteAddMode.JustShow); }
        }

        public bool CloneAll
        {
            get => _mode == RemoteAddMode.CloneAll;
            set { if (value) SetMode(RemoteAddMode.CloneAll); }
        }

        public bool DirectRemote
        {
            get => _mode == RemoteAddMode.DirectRemote;
            set { if (value) SetMode(RemoteAddMode.DirectRemote); }
        }

        public bool NeedsCloneDir => _mode == RemoteAddMode.CloneAll;

        public ObservableCollection<SourceEntryOption> Entries { get; } = [];

        public bool HasEntries => Entries.Count > 0;

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        public string ProgressText
        {
            get => _progressText;
            set => SetProperty(ref _progressText, value);
        }

        public string HeaderText => "添加来源";

        /// <summary>Opens the dialog already pointed at a folder (used by the open-a-folder path).</summary>
        public AddRepositories(string folder) : this()
        {
            FolderPath = folder;
            IsLocalMode = true;
        }

        public AddRepositories()
        {
            PreferredWidth = 640;
            _isLocalMode = true;
            _cloneDir = RepositorySourceOps.DefaultCloneDir(string.Empty);
        }

        /// <summary>Scans the chosen folder and lists what it contains.</summary>
        public async Task ScanLocalAsync()
        {
            Entries.Clear();
            OnPropertyChanged(nameof(HasEntries));

            if (string.IsNullOrWhiteSpace(_folderPath) || !Directory.Exists(_folderPath))
            {
                Status = "请先选择一个存在的文件夹";
                return;
            }

            InProgress = true;
            try
            {
                Status = "扫描中…";
                ProgressDescription = $"扫描 {_folderPath} …";

                var found = await RepositorySourceOps.ScanAsync(_folderPath);
                foreach (var entry in found)
                {
                    Entries.Add(new SourceEntryOption
                    {
                        Name = entry.Name,
                        Detail = entry.LocalPath,
                        LocalPath = entry.LocalPath,
                    });
                }

                Status = found.Count > 0 ? $"扫描到 {found.Count} 个仓库" : "该文件夹下没有找到仓库";
            }
            catch (Exception e)
            {
                Status = $"扫描失败：{e.Message}";
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>Lists the repositories a remote address contains.</summary>
        public async Task DiscoverAsync()
        {
            Entries.Clear();
            OnPropertyChanged(nameof(HasEntries));

            if (string.IsNullOrWhiteSpace(_remoteUrl))
            {
                Status = "请先填写远程地址";
                return;
            }

            InProgress = true;
            try
            {
                Status = "检索中…";
                ProgressDescription = $"检索 {_remoteUrl} …";

                var credential = GetRemoteCredential();
                var found = await RepositorySourceOps.DiscoverAsync(_remoteUrl, credential);
                foreach (var entry in found)
                {
                    Entries.Add(new SourceEntryOption
                    {
                        Name = entry.Name,
                        Detail = entry.Source == DiscoverySource.RemoteSingle ? "单个仓库" : entry.RemoteUrl,
                        RemoteUrl = entry.RemoteUrl,
                    });
                }

                if (string.IsNullOrWhiteSpace(_cloneDir) ||
                    _cloneDir == RepositorySourceOps.DefaultCloneDir(string.Empty))
                {
                    CloneDir = RepositorySourceOps.DefaultCloneDir(_remoteUrl);
                }

                Status = found.Count > 0
                    ? $"检索到 {found.Count} 个仓库"
                    : "没有检索到仓库（该地址既不是仓库，也不是可枚举的项目页）";
            }
            catch (Exception e)
            {
                Status = $"检索失败：{e.Message}";
            }
            finally
            {
                InProgress = false;
            }
        }

        public override async Task<bool> Sure()
        {
            if (Entries.Count == 0)
            {
                Status = _isLocalMode ? "请先点「扫描」" : "请先点「检索」";
                return false;
            }

            InProgress = true;
            try
            {
                RepositoryNode source;
                var remoteSourceCreated = false;

                if (_isLocalMode)
                {
                    var normalized = _folderPath.Replace('\\', '/').TrimEnd('/');
                    source = Preferences.Instance.FindNode(normalized);
                    if (source is not { IsSource: true })
                    {
                        source = new RepositoryNode()
                        {
                            Id = normalized,
                            Name = Path.GetFileName(normalized),
                            IsRepository = false,
                            SourceKind = RepositorySourceKind.LocalFolder,
                            IsExpanded = true,
                        };
                        Preferences.Instance.AddNode(source, null, false);
                    }
                }
                else
                {
                    var normalized = _remoteUrl.Replace('\\', '/').TrimEnd('/');
                    source = Preferences.Instance.FindNode(normalized);
                    if (source is not { IsSource: true })
                    {
                        source = new RepositoryNode()
                        {
                            Id = normalized,
                            Name = BatchRemoteDiscovery.LastSegment(_remoteUrl),
                            IsRepository = false,
                            SourceKind = RepositorySourceKind.RemoteProject,
                            SourceUrl = _remoteUrl,
                            CloneDir = _cloneDir,
                            DirectRemote = _mode == RemoteAddMode.DirectRemote,
                            IsExpanded = true,
                        };
                        Preferences.Instance.AddNode(source, null, false);
                        source.SourceUser = _remoteUser;
                        source.SourcePassword = _remotePassword ?? string.Empty;
                        remoteSourceCreated = true;

                        // List first so uncloned entries exist and can be downloaded.
                        await source.RefreshSourceAsync();
                    }
                    else
                    {
                        source.SourceUrl = _remoteUrl;
                        source.CloneDir = _cloneDir;
                        source.DirectRemote = _mode == RemoteAddMode.DirectRemote;
                        source.SourceUser = string.IsNullOrWhiteSpace(_remoteUser)
                            ? source.SourceUser
                            : _remoteUser;
                        source.SourcePassword = string.IsNullOrWhiteSpace(_remoteUser)
                            ? source.SourcePassword
                            : (_remotePassword ?? string.Empty);
                    }

                    if (_mode == RemoteAddMode.CloneAll)
                    {
                        if (!remoteSourceCreated)
                        {
                            var listed = await source.RefreshSourceAsync();
                            if (listed == 0)
                            {
                                Status = "远程来源刷新后没有列出仓库，未执行克隆。";
                                return false;
                            }
                        }

                        var failed = await ClonePendingAsync(source, GetRemoteCredential());
                        if (failed > 0)
                        {
                            Status = $"克隆完成：成功 {source.SubNodes.Count - failed}，失败 {failed}";
                            return false;
                        }

                        source.IsExpanded = true;
                        Welcome.Instance.Refresh();
                        App.GetLauncher().OpenSourceInTab(source);
                        Models.Notification.Send(null, $"已添加来源「{source.Name}」，包含 {Entries.Count} 个仓库。");
                        return true;
                    }
                }

                source.IsExpanded = true;
                await source.RefreshSourceAsync();

                Welcome.Instance.Refresh();

                // Just like opening a repository: the source gets its own tab.
                App.GetLauncher().OpenSourceInTab(source);

                Models.Notification.Send(null, $"已添加来源「{source.Name}」，包含 {Entries.Count} 个仓库。");
                return true;
            }
            catch (Exception e)
            {
                Status = $"失败：{e.Message}";
                return false;
            }
            finally
            {
                InProgress = false;
            }
        }

        private async Task<int> ClonePendingAsync(
            RepositoryNode source,
            (string User, string Password)? credential)
        {
            var pending = new List<RepositoryNode>();
            foreach (var child in source.SubNodes)
            {
                if (child.IsUncloned)
                    pending.Add(child);
            }

            var failed = 0;
            var lastError = string.Empty;
            for (var i = 0; i < pending.Count; i++)
            {
                ProgressText = $"克隆 ({i + 1}/{pending.Count}) {pending[i].Name} …";
                ProgressDescription = ProgressText;

                var error = await pending[i].CloneEntryAsync(credential);
                if (error != null)
                {
                    failed++;
                    lastError = error;
                }
            }

            ProgressText = failed == 0
                ? $"已克隆 {pending.Count} 个仓库"
                : $"克隆完成：成功 {pending.Count - failed}，失败 {failed}";
            if (lastError.Length > 0 && failed > 0)
                Status = $"{ProgressText}；最后一个错误：{lastError}";

            return failed;
        }

        private void SetMode(RemoteAddMode mode)
        {
            if (_mode == mode)
                return;

            _mode = mode;
            OnPropertyChanged(nameof(JustShow));
            OnPropertyChanged(nameof(CloneAll));
            OnPropertyChanged(nameof(DirectRemote));
            OnPropertyChanged(nameof(NeedsCloneDir));
        }

        private bool _isLocalMode;
        private string _folderPath = string.Empty;
        private string _remoteUrl = string.Empty;
        private string _remoteUser = string.Empty;
        private string _remotePassword = string.Empty;
        private string _cloneDir;
        private RemoteAddMode _mode = RemoteAddMode.CloneAll;
        private string _status = string.Empty;
        private string _progressText = string.Empty;

        private (string User, string Password)? GetRemoteCredential()
        {
            return string.IsNullOrWhiteSpace(_remoteUser)
                ? null
                : (_remoteUser, _remotePassword ?? string.Empty);
        }
    }
}
