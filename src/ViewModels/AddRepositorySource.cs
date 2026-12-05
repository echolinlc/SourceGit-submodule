using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

using SourceGit.Batch;

namespace SourceGit.ViewModels
{
    /// <summary>One repository offered while adding a source.</summary>
    public class SourceEntryOption : ObservableObject
    {
        public string Name { get; init; } = string.Empty;

        public string Detail { get; init; } = string.Empty;

        public string LocalPath { get; init; } = string.Empty;

        public string RemoteUrl { get; init; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public string Display => string.IsNullOrEmpty(Detail) ? Name : $"{Name}   ·   {Detail}";

        private bool _isSelected = true;
    }

    /// <summary>
    /// Confirms importing a folder that contains several repositories, so a folder picked by
    /// mistake (a disk root, say) cannot silently pull in thousands of repositories.
    /// </summary>
    public class AddFolderSource : Popup
    {
        public string FolderPath { get; }

        public string FolderDisplay => FolderPath;

        public ObservableCollection<SourceEntryOption> Entries { get; } = [];

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        public AddFolderSource(string folder, List<DiscoveredRepository> found)
        {
            FolderPath = folder.Replace('\\', '/').TrimEnd('/');

            foreach (var entry in found)
            {
                Entries.Add(new SourceEntryOption
                {
                    Name = entry.Name,
                    Detail = entry.LocalPath,
                    LocalPath = entry.LocalPath,
                });
            }

            _status = $"该文件夹包含 {Entries.Count} 个仓库，将作为一个「本地文件夹来源」加入工作区。";
        }

        public override Task<bool> Sure()
        {
            var source = new RepositoryNode()
            {
                Id = FolderPath,
                Name = Path.GetFileName(FolderPath),
                IsRepository = false,
                SourceKind = RepositorySourceKind.LocalFolder,
                IsExpanded = true,
            };

            Preferences.Instance.AddNode(source, null, false);

            var added = 0;
            foreach (var entry in Entries)
            {
                if (!entry.IsSelected)
                    continue;

                Preferences.Instance.FindOrAddNodeByRepositoryPath(entry.LocalPath, source, false, false);
                added++;
            }

            Preferences.Instance.Save();
            Welcome.Instance.Refresh();

            // Same treatment as opening a repository: the folder gets its own tab.
            App.GetLauncher().OpenFolderInTab(source);

            Models.Notification.Send(null, $"已添加来源「{source.Name}」，包含 {added} 个仓库。");
            return Task.FromResult(true);
        }

        private string _status = string.Empty;
    }

    /// <summary>Adds a remote base URL as a source, listing the repositories it contains.</summary>
    public class AddRemoteSource : Popup
    {
        public string Url
        {
            get => _url;
            set => SetProperty(ref _url, value);
        }

        public string CloneDir
        {
            get => _cloneDir;
            set => SetProperty(ref _cloneDir, value);
        }

        /// <summary>Operate straight on the remote instead of cloning (see the plan, §4.5).</summary>
        public bool DirectRemote
        {
            get => _directRemote;
            set => SetProperty(ref _directRemote, value);
        }

        /// <summary>
        /// Download the repositories now. When false the source is only listed, and every
        /// entry shows as 未克隆 — the same page either way, only the badge differs.
        /// </summary>
        public bool CloneNow
        {
            get => _cloneNow;
            set
            {
                if (SetProperty(ref _cloneNow, value))
                    OnPropertyChanged(nameof(JustShow));
            }
        }

        public bool JustShow
        {
            get => !_cloneNow;
            set
            {
                if (value)
                    CloneNow = false;
            }
        }

        /// <summary>Progress text shown while the repositories are being downloaded.</summary>
        public string CloneProgress
        {
            get => _cloneProgress;
            set => SetProperty(ref _cloneProgress, value);
        }

        public ObservableCollection<SourceEntryOption> Entries { get; } = [];

        public bool HasEntries => Entries.Count > 0;

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        public AddRemoteSource()
        {
            _cloneDir = RepositorySourceOps.DefaultCloneDir(string.Empty);
        }

        public async Task DiscoverAsync()
        {
            Entries.Clear();
            OnPropertyChanged(nameof(HasEntries));

            if (string.IsNullOrWhiteSpace(_url))
            {
                Status = "请先填写远程地址";
                return;
            }

            InProgress = true;
            try
            {
                Status = "检索中…";
                ProgressDescription = $"检索 {_url} …";

                var found = await RepositorySourceOps.DiscoverAsync(_url);

                foreach (var entry in found)
                {
                    Entries.Add(new SourceEntryOption
                    {
                        Name = entry.Name,
                        Detail = entry.Source == DiscoverySource.RemoteSingle ? "单个仓库" : entry.RemoteUrl,
                        RemoteUrl = entry.RemoteUrl,
                    });
                }

                if (string.IsNullOrWhiteSpace(_cloneDir) || _cloneDir == RepositorySourceOps.DefaultCloneDir(string.Empty))
                    CloneDir = RepositorySourceOps.DefaultCloneDir(_url);

                Status = found.Count > 0
                    ? $"检索到 {found.Count} 个仓库"
                    : "没有检索到仓库（该地址既不是仓库，也不是可枚举的项目页）";
                ProgressDescription = Status;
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
                Status = "请先点「检索」并确认结果";
                return false;
            }

            var selected = new List<SourceEntryOption>();
            foreach (var entry in Entries)
            {
                if (entry.IsSelected)
                    selected.Add(entry);
            }

            if (selected.Count == 0)
            {
                Status = "请至少勾选一个仓库";
                return false;
            }

            InProgress = true;
            try
            {
                ProgressDescription = "正在登记远程来源…";

                var source = new RepositoryNode()
                {
                    Id = _url.Replace('\\', '/').TrimEnd('/'),
                    Name = BatchRemoteDiscovery.LastSegment(_url),
                    IsRepository = false,
                    SourceKind = RepositorySourceKind.RemoteProject,
                    SourceUrl = _url,
                    CloneDir = _cloneDir,
                    DirectRemote = _directRemote,
                    IsExpanded = true,
                };

                Preferences.Instance.AddNode(source, null, false);
                await source.RefreshSourceAsync();

                if (_cloneNow)
                    await CloneAllUnclonedAsync(source);

                // Same treatment as opening a repository: the source gets its own tab.
                App.GetLauncher().OpenFolderInTab(source);

                Models.Notification.Send(null,
                    $"已添加远程来源「{source.Name}」，检索到 {source.SubNodes.Count} 个仓库。");
                return true;
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>Downloads every entry that is not local yet, reporting failures.</summary>
        private async Task CloneAllUnclonedAsync(RepositoryNode source)
        {
            var pending = new List<RepositoryNode>();
            foreach (var child in source.SubNodes)
            {
                if (child.IsUncloned)
                    pending.Add(child);
            }

            var failed = 0;
            for (var i = 0; i < pending.Count; i++)
            {
                CloneProgress = $"克隆 ({i + 1}/{pending.Count}) {pending[i].Name} …";
                ProgressDescription = CloneProgress;

                if (await pending[i].CloneEntryAsync() != null)
                    failed++;
            }

            await source.RefreshSourceAsync();

            CloneProgress = failed == 0
                ? $"已克隆 {pending.Count} 个仓库"
                : $"克隆完成：成功 {pending.Count - failed}，失败 {failed}";
        }

        private string _url = string.Empty;
        private string _cloneDir = string.Empty;
        private bool _directRemote = false;
        private bool _cloneNow = false;
        private string _cloneProgress = string.Empty;
        private string _status = string.Empty;
    }
}
