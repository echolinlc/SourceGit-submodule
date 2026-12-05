using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

using SourceGit.Batch;

namespace SourceGit.ViewModels
{
    public enum BatchSourceMode
    {
        /// <summary>The repositories currently selected in the repository tree.</summary>
        CurrentSelection,

        /// <summary>Scan a local folder for repositories.</summary>
        LocalFolder,

        /// <summary>List the repositories a remote base URL contains.</summary>
        Remote,
    }

    /// <summary>One repository offered as a batch target.</summary>
    public class BatchSourceOption : ObservableObject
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
    /// Step one of a batch run: decide where the repositories come from.
    ///
    ///   · the repositories already selected in the tree
    ///   · a local folder that is scanned recursively
    ///   · a remote base URL whose repositories are listed (cloned before the run,
    ///     because batch operations commit, check out and tag locally)
    /// </summary>
    public class BatchSourcePicker : Popup
    {
        public List<string> CurrentSelection { get; }

        public int CurrentSelectionCount => CurrentSelection.Count;

        public bool HasCurrentSelection => CurrentSelection.Count > 0;

        public BatchSourceMode Mode
        {
            get => _mode;
            set
            {
                if (SetProperty(ref _mode, value))
                {
                    OnPropertyChanged(nameof(IsCurrentSelectionMode));
                    OnPropertyChanged(nameof(IsLocalMode));
                    OnPropertyChanged(nameof(IsRemoteMode));
                    Status = string.Empty;
                    Repositories.Clear();
                    OnPropertyChanged(nameof(HasRepositories));
                }
            }
        }

        public bool IsCurrentSelectionMode
        {
            get => _mode == BatchSourceMode.CurrentSelection;
            set { if (value) Mode = BatchSourceMode.CurrentSelection; }
        }

        public bool IsLocalMode
        {
            get => _mode == BatchSourceMode.LocalFolder;
            set { if (value) Mode = BatchSourceMode.LocalFolder; }
        }

        public bool IsRemoteMode
        {
            get => _mode == BatchSourceMode.Remote;
            set { if (value) Mode = BatchSourceMode.Remote; }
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

        public string CloneDir
        {
            get => _cloneDir;
            set => SetProperty(ref _cloneDir, value);
        }

        public ObservableCollection<BatchSourceOption> Repositories { get; } = [];

        public bool HasRepositories => Repositories.Count > 0;

        public string Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        public BatchSourcePicker(List<string> currentSelection)
        {
            CurrentSelection = currentSelection ?? [];
            _cloneDir = Path.Combine(Path.GetTempPath(), "SourceGitBatchWorkspace");

            if (CurrentSelection.Count > 0)
            {
                _mode = BatchSourceMode.CurrentSelection;
                Fill(currentSelection.Select(p => new BatchSourceOption
                {
                    Name = Path.GetFileName(p),
                    Detail = p,
                    LocalPath = p,
                }));
                Status = $"已选中 {CurrentSelection.Count} 个仓库";
            }
            else
            {
                _mode = BatchSourceMode.LocalFolder;
            }
        }

        /// <summary>Scans the chosen folder for git repositories.</summary>
        public async Task ScanLocalAsync()
        {
            Repositories.Clear();
            OnPropertyChanged(nameof(HasRepositories));

            if (string.IsNullOrWhiteSpace(FolderPath) || !Directory.Exists(FolderPath))
            {
                Status = "请先选择一个存在的文件夹";
                return;
            }

            InProgress = true;
            try
            {
                Status = "扫描中…";
                ProgressDescription = $"扫描 {FolderPath} …";

                var found = await Task.Run(() => BatchRepositoryScanner.ScanFolder(FolderPath));

                Fill(found.Select(r => new BatchSourceOption
                {
                    Name = r.Name,
                    Detail = r.LocalPath,
                    LocalPath = r.LocalPath,
                }));

                Status = found.Count > 0 ? $"扫描到 {found.Count} 个仓库" : "该文件夹下没有找到仓库";
                ProgressDescription = Status;
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>Lists the repositories a remote base URL contains.</summary>
        public async Task DiscoverRemoteAsync()
        {
            Repositories.Clear();
            OnPropertyChanged(nameof(HasRepositories));

            if (string.IsNullOrWhiteSpace(RemoteUrl))
            {
                Status = "请先填写远程地址";
                return;
            }

            InProgress = true;
            try
            {
                Status = "检索中…";
                ProgressDescription = $"检索 {RemoteUrl} …";

                var runner = new ProcessBatchGitRunner(Native.OS.GitExecutable, Native.OS.CredentialHelper);
                var discovery = new BatchRemoteDiscovery(
                    runner,
                    new HttpBatchFetcher(),
                    new GitCredentialProvider(Native.OS.GitExecutable));

                var found = await discovery.DiscoverAsync(RemoteUrl, CancellationToken.None);

                Fill(found.Select(r => new BatchSourceOption
                {
                    Name = r.Name,
                    Detail = r.Source == DiscoverySource.RemoteSingle ? "单个仓库" : r.RemoteUrl,
                    RemoteUrl = r.RemoteUrl,
                }));

                Status = found.Count > 0
                    ? $"检索到 {found.Count} 个仓库"
                    : "没有检索到仓库（该地址可能不是仓库也不是可枚举的项目页）";
                ProgressDescription = Status;
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>
        /// Produces the local repository paths the run will work on, cloning the remote
        /// ones into <see cref="CloneDir"/> first.
        /// </summary>
        public async Task<List<string>> PrepareAsync()
        {
            var selected = Repositories.Where(r => r.IsSelected).ToList();
            if (selected.Count == 0)
            {
                Status = "请至少勾选一个仓库";
                return [];
            }

            InProgress = true;
            try
            {
                var paths = new List<string>();

                foreach (var option in selected)
                {
                    if (!string.IsNullOrEmpty(option.LocalPath))
                    {
                        paths.Add(BatchRequest.Normalize(option.LocalPath));
                        continue;
                    }

                    if (string.IsNullOrEmpty(option.RemoteUrl))
                        continue;

                    var target = Path.Combine(CloneDir, Sanitize(option.Name));
                    if (Directory.Exists(Path.Combine(target, ".git")))
                    {
                        paths.Add(target.Replace('\\', '/'));
                        continue;
                    }

                    Directory.CreateDirectory(CloneDir);
                    Status = $"克隆 {option.Name} …";
                    ProgressDescription = $"克隆 {option.RemoteUrl} …";

                    var runner = new ProcessBatchGitRunner(Native.OS.GitExecutable, Native.OS.CredentialHelper);
                    var rs = await runner.RunAsync(null, $"clone -q {GitArgs.Q(option.RemoteUrl)} {GitArgs.Q(target)}", CancellationToken.None);

                    if (!rs.Ok)
                    {
                        Status = $"克隆失败：{option.Name} — {rs.Error}";
                        return [];
                    }

                    paths.Add(target.Replace('\\', '/'));
                }

                return [.. paths.Distinct(StringComparer.OrdinalIgnoreCase)];
            }
            finally
            {
                InProgress = false;
            }
        }

        private void Fill(IEnumerable<BatchSourceOption> options)
        {
            foreach (var option in options)
                Repositories.Add(option);
            OnPropertyChanged(nameof(HasRepositories));
        }

        private static string Sanitize(string name)
        {
            var cleaned = new string((name ?? string.Empty)
                .Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)
                .ToArray());
            return string.IsNullOrWhiteSpace(cleaned) ? "repo" : cleaned;
        }

        private BatchSourceMode _mode;
        private string _folderPath = string.Empty;
        private string _remoteUrl = string.Empty;
        private string _cloneDir;
        private string _status = string.Empty;
    }
}
