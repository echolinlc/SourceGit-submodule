using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class RepositoryNodeMinimalInfo
    {
        public string FriendlyName { get; set; } = string.Empty;
        public int Bookmark { get; set; } = 0;
    }

    public class RepositoryNode : ObservableObject
    {
        public string Id
        {
            get => _id;
            set
            {
                var normalized = value.Replace('\\', '/').TrimEnd('/');
                SetProperty(ref _id, normalized);
            }
        }

        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        public int Bookmark
        {
            get => _bookmark;
            set => SetProperty(ref _bookmark, value);
        }

        public bool IsRepository
        {
            get => _isRepository;
            set
            {
                if (SetProperty(ref _isRepository, value))
                {
                    OnPropertyChanged(nameof(IsUncloned));
                    OnPropertyChanged(nameof(IsSource));
                }
            }
        }

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        [JsonIgnore]
        public bool IsVisible
        {
            get => _isVisible;
            set => SetProperty(ref _isVisible, value);
        }

        [JsonIgnore]
        public bool IsInvalid
        {
            get => _isRepository && !Directory.Exists(_id);
        }

        [JsonIgnore]
        public bool IsUnmanaged
        {
            get;
            set;
        } = false;

        [JsonIgnore]
        public int Depth
        {
            get;
            set;
        } = 0;

        public Models.RepositoryStatus Status
        {
            get => _status;
            set => SetProperty(ref _status, value);
        }

        // ---------------------------------------------------------------- sources

        /// <summary>What this node stands for. None = a plain group, or a repository.</summary>
        public RepositorySourceKind SourceKind
        {
            get => _sourceKind;
            set
            {
                if (SetProperty(ref _sourceKind, value))
                {
                    OnPropertyChanged(nameof(IsSource));
                    OnPropertyChanged(nameof(IsUncloned));
                }
            }
        }

        /// <summary>For a remote project: the base URL its repositories were listed from.</summary>
        public string SourceUrl
        {
            get => _sourceUrl;
            set => SetProperty(ref _sourceUrl, value);
        }

        /// <summary>Credentials used to refresh the remote source and clone its entries.</summary>
        public string SourceUser
        {
            get => _sourceUser;
            set => SetProperty(ref _sourceUser, value);
        }

        /// <summary>Stored with the source node so later clone/refresh operations do not prompt.</summary>
        public string SourcePassword
        {
            get => _sourcePassword;
            set => SetProperty(ref _sourcePassword, value);
        }

        /// <summary>For a remote project: where its repositories are cloned to.</summary>
        public string CloneDir
        {
            get => _cloneDir;
            set => SetProperty(ref _cloneDir, value);
        }

        /// <summary>For a remote project: operate straight on the remote, without cloning.</summary>
        public bool DirectRemote
        {
            get => _directRemote;
            set => SetProperty(ref _directRemote, value);
        }

        /// <summary>For a remote entry that is not cloned yet: its repository URL.</summary>
        public string RemoteUrl
        {
            get => _remoteUrl;
            set => SetProperty(ref _remoteUrl, value);
        }

        /// <summary>A folder or remote source whose children are the repositories it contains.</summary>
        [JsonIgnore]
        public bool IsSource =>
            _sourceKind is RepositorySourceKind.LocalFolder or RepositorySourceKind.RemoteProject;

        /// <summary>A repository that exists on a remote only, and has not been cloned.</summary>
        [JsonIgnore]
        public bool IsUncloned =>
            !_isRepository && _sourceKind == RepositorySourceKind.RemoteEntry && !string.IsNullOrEmpty(_remoteUrl);

        [JsonIgnore]
        public bool IsRemoteProject => _sourceKind == RepositorySourceKind.RemoteProject;

        /// <summary>A node that can have children: a plain group, or a source.</summary>
        [JsonIgnore]
        public bool IsContainer => !_isRepository && !IsUncloned;

        /// <summary>Short label shown next to a source node.</summary>
        [JsonIgnore]
        public string SourceBadge => _sourceKind switch
        {
            RepositorySourceKind.LocalFolder => "本地来源",
            RepositorySourceKind.RemoteProject => "远程来源",
            _ => string.Empty,
        };

        /// <summary>
        /// Re-runs discovery for a source node and reconciles its children.
        ///
        /// Repositories are keyed by path across the whole tree, so one that is already
        /// managed elsewhere is not duplicated; one that vanished from the folder is dropped.
        /// </summary>
        public async Task<int> RefreshSourceAsync()
        {
            if (!IsSource)
                return 0;

            var isLocal = _sourceKind == RepositorySourceKind.LocalFolder;
            if (isLocal && !Directory.Exists(_id))
                return 0;

            var found = isLocal
                ? await RepositorySourceOps.ScanAsync(_id)
                : await RepositorySourceOps.DiscoverAsync(_sourceUrl, GetSourceCredential());

            var cloneRoot = _cloneDir;
            if (!isLocal && string.IsNullOrWhiteSpace(cloneRoot))
                cloneRoot = RepositorySourceOps.DefaultCloneDir(_sourceUrl);

            // Nested repositories live deeper than the direct children now, so collect the
            // whole subtree when deciding what is stale.
            var existing = new List<RepositoryNode>();
            CollectDescendants(this, existing);

            if (isLocal)
            {
                // Forget repositories that are no longer in the folder.
                foreach (var child in existing)
                {
                    if (!child.IsRepository)
                        continue;

                    var stillThere = false;
                    foreach (var entry in found)
                    {
                        if (string.Equals(entry.LocalPath, child.Id, StringComparison.OrdinalIgnoreCase))
                        {
                            stillThere = true;
                            break;
                        }
                    }

                    if (!stillThere)
                        Preferences.Instance.RemoveNode(child, false);
                }
            }
            else
            {
                // Remote entries are rebuilt from scratch; already cloned ones stay.
                foreach (var child in existing)
                {
                    if (child.SourceKind == RepositorySourceKind.RemoteEntry)
                        Preferences.Instance.RemoveNode(child, false);
                }
            }

            foreach (var entry in found)
            {
                if (isLocal)
                {
                    AddNestedRepository(entry);
                    continue;
                }

                var target = Path.Combine(cloneRoot, RepositorySourceOps.Sanitize(entry.Name)).Replace('\\', '/');
                if (Directory.Exists(Path.Combine(target, ".git")))
                {
                    Preferences.Instance.FindOrAddNodeByRepositoryPath(target, this, false, false);
                    continue;
                }

                var alreadyListed = false;
                foreach (var child in SubNodes)
                {
                    if (child.SourceKind == RepositorySourceKind.RemoteEntry &&
                        string.Equals(child.Id, target, StringComparison.OrdinalIgnoreCase))
                    {
                        alreadyListed = true;
                        break;
                    }
                }

                if (!alreadyListed)
                {
                    Preferences.Instance.AddNode(new RepositoryNode()
                    {
                        Id = target,
                        Name = entry.Name,
                        IsRepository = false,
                        SourceKind = RepositorySourceKind.RemoteEntry,
                        RemoteUrl = entry.RemoteUrl,
                    }, this, false);
                }
            }

            PruneEmptyFolders();
            SortTreeAlphabetically();
            Preferences.Instance.Save();
            Welcome.Instance.Refresh();
            return SubNodes.Count;
        }

        /// <summary>
        /// Adds one discovered repository under the folder path it was found at, creating the
        /// intermediate folder nodes so the tree mirrors the folder on disk.
        ///
        /// The scanner already reports the path relative to the scanned root (for example
        /// "sub/child-b"), which is exactly the nesting the tree should show.
        /// </summary>
        private void AddNestedRepository(Batch.DiscoveredRepository entry)
        {
            var relative = (entry.Name ?? string.Empty).Replace('\\', '/').Trim('/');
            var segments = relative.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (segments.Length == 0)
                return;

            var normalized = Batch.BatchRequest.Normalize(entry.LocalPath);
            var parent = this;
            for (var i = 0; i < segments.Length - 1; i++)
                parent = FindOrCreateChildFolder(parent, segments[i]);

            // Only skip when THIS source already shows it: the same repository may legitimately
            // also live elsewhere in the tree (inside a group, say), and the folder view must
            // still show what the folder contains.
            foreach (var child in parent.SubNodes)
            {
                if (child.IsRepository && string.Equals(child.Id, normalized, StringComparison.OrdinalIgnoreCase))
                    return;
            }

            Preferences.Instance.AddNode(new RepositoryNode()
            {
                Id = normalized,
                Name = segments[^1],
                IsRepository = true,
            }, parent, false);
        }

        private static void CollectDescendants(RepositoryNode parent, List<RepositoryNode> outs)
        {
            foreach (var child in parent.SubNodes)
            {
                outs.Add(child);
                CollectDescendants(child, outs);
            }
        }

        private static RepositoryNode FindOrCreateChildFolder(RepositoryNode parent, string name)
        {
            foreach (var child in parent.SubNodes)
            {
                if (!child.IsRepository && child.SourceKind == RepositorySourceKind.None &&
                    string.Equals(child.Name, name, StringComparison.Ordinal))
                    return child;
            }

            var folder = new RepositoryNode()
            {
                Id = Guid.NewGuid().ToString(),
                Name = name,
                IsRepository = false,
                IsExpanded = true,
            };

            Preferences.Instance.AddNode(folder, parent, false);
            return folder;
        }

        /// <summary>Drops folder nodes that no longer contain anything (deepest first).</summary>
        private void PruneEmptyFolders()
        {
            var changed = true;
            while (changed)
                changed = PruneEmptyFoldersOnce(this);
        }

        private static bool PruneEmptyFoldersOnce(RepositoryNode parent)
        {
            var removed = false;
            var children = new List<RepositoryNode>(parent.SubNodes);

            foreach (var child in children)
            {
                if (child.IsRepository || child.IsSource || child.IsUncloned)
                    continue;

                if (PruneEmptyFoldersOnce(child))
                    removed = true;

                if (child.SubNodes.Count == 0)
                {
                    Preferences.Instance.RemoveNode(child, false);
                    removed = true;
                }
            }

            return removed;
        }

        /// <summary>Folders before repositories, each alphabetical — how a file manager reads.</summary>
        private void SortTreeAlphabetically()
        {
            SubNodes.Sort((a, b) =>
            {
                var af = a.IsRepository ? 1 : 0;
                var bf = b.IsRepository ? 1 : 0;
                return af != bf
                    ? af - bf
                    : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });

            foreach (var child in SubNodes)
                child.SortTreeAlphabetically();
        }

        /// <summary>Removes this source from the tree. Repositories on disk stay untouched.</summary>
        public void RemoveSource()
        {
            Preferences.Instance.RemoveNode(this, false);
            Preferences.Instance.Save();
            Welcome.Instance.Refresh();
        }

        /// <summary>Clones a remote entry. Returns null on success, otherwise the error.</summary>
        public async Task<string> CloneEntryAsync(
            (string User, string Password)? credential = null)
        {
            if (!IsUncloned)
                return "该条目不是未克隆的远程仓库";

            var error = await RepositorySourceOps.CloneAsync(_remoteUrl, _id, credential ?? GetSourceCredential());
            if (error == null)
            {
                IsRepository = true;
                Status = await new Commands.QueryRepositoryStatus(_id).GetResultAsync();
                Preferences.Instance.Save();
            }

            return error;
        }

        public (string User, string Password)? GetSourceCredential()
        {
            return string.IsNullOrWhiteSpace(_sourceUser)
                ? null
                : (_sourceUser, _sourcePassword ?? string.Empty);
        }

        public List<RepositoryNode> SubNodes
        {
            get;
            set;
        } = [];

        public void Open()
        {
            if (!_isRepository)
            {
                foreach (var subNode in SubNodes)
                    subNode.Open();
            }
            else if (Directory.Exists(_id))
            {
                App.GetLauncher().OpenRepositoryInTab(this, null);
            }
        }

        public void Edit()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new EditRepositoryNode(this);
        }

        public void AddSubFolder()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new CreateGroup(this);
        }

        public void Move()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new MoveRepositoryNode(this);
        }

        public void OpenInFileManager()
        {
            if (_isRepository && Directory.Exists(_id))
                Native.OS.OpenInFileManager(_id);
        }

        public void OpenTerminal()
        {
            if (_isRepository && Directory.Exists(_id))
                Native.OS.OpenTerminal(_id);
        }

        public void Delete()
        {
            var activePage = App.GetLauncher().ActivePage;
            if (activePage != null && activePage.CanCreatePopup())
                activePage.Popup = new DeleteRepositoryNode(this);
        }

        public async Task UpdateStatusAsync(bool force, CancellationToken? token)
        {
            if (token is { IsCancellationRequested: true })
                return;

            if (!_isRepository)
            {
                Status = null;

                if (SubNodes.Count > 0)
                {
                    // avoid collection was modified while enumerating.
                    var nodes = new List<RepositoryNode>();
                    nodes.AddRange(SubNodes);

                    foreach (var node in nodes)
                        await node.UpdateStatusAsync(force, token);
                }

                return;
            }

            if (!Directory.Exists(_id))
            {
                _lastUpdateStatus = DateTime.Now;
                Status = null;
                return;
            }

            if (!force)
            {
                var passed = DateTime.Now - _lastUpdateStatus;
                if (passed.TotalSeconds < 10.0)
                    return;
            }

            _lastUpdateStatus = DateTime.Now;
            Status = await new Commands.QueryRepositoryStatus(_id).GetResultAsync();
        }

        public void LoadMinimalInfo(string gitDir)
        {
            var savedTo = Path.Combine(gitDir, "sourcegit.node");
            if (!File.Exists(savedTo))
                return;

            try
            {
                var minimalInfo = JsonSerializer.Deserialize(File.ReadAllText(savedTo), JsonCodeGen.Default.RepositoryNodeMinimalInfo);
                if (!string.IsNullOrEmpty(minimalInfo.FriendlyName))
                    Name = minimalInfo.FriendlyName;
                Bookmark = minimalInfo.Bookmark;
            }
            catch
            {
                // Ignore any error and just use default values.
            }
        }

        public void SaveMinimalInfo(string gitDir)
        {
            if (!Directory.Exists(gitDir))
                return;

            var savedTo = Path.Combine(gitDir, "sourcegit.node");
            var minimalInfo = new RepositoryNodeMinimalInfo
            {
                FriendlyName = Name,
                Bookmark = Bookmark
            };

            try
            {
                File.WriteAllText(savedTo, JsonSerializer.Serialize(minimalInfo, JsonCodeGen.Default.RepositoryNodeMinimalInfo));
            }
            catch
            {
                // Ignore any error (e.g. the repository directory was removed while the tab was open).
            }
        }

        private string _id = string.Empty;
        private string _name = string.Empty;
        private bool _isRepository = false;
        private int _bookmark = 0;
        private bool _isExpanded = false;
        private bool _isVisible = true;
        private Models.RepositoryStatus _status = null;
        private RepositorySourceKind _sourceKind = RepositorySourceKind.None;
        private string _sourceUrl = string.Empty;
        private string _sourceUser = string.Empty;
        private string _sourcePassword = string.Empty;
        private string _cloneDir = string.Empty;
        private bool _directRemote = false;
        private string _remoteUrl = string.Empty;
        private DateTime _lastUpdateStatus = DateTime.UnixEpoch.ToLocalTime();
    }
}
