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
    public class BatchParentTargetRow : ObservableObject
    {
        public string RepoPath { get; init; } = string.Empty;
        public string RepoName { get; init; } = string.Empty;
        public string CurrentSha { get; init; } = string.Empty;
        private string _currentVersion = string.Empty;
        public string CurrentVersion
        {
            get => _currentVersion;
            set => SetProperty(ref _currentVersion, value);
        }

        private ObservableCollection<string> _choices = [];
        public ObservableCollection<string> Choices
        {
            get => _choices;
            set => SetProperty(ref _choices, value);
        }

        public int ModeIndex
        {
            get => _modeIndex;
            set
            {
                if (SetProperty(ref _modeIndex, value))
                    OnPropertyChanged(nameof(IsRevisionInput));
            }
        }

        public bool IsRevisionInput => _modeIndex == 2;

        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private int _modeIndex;
        private string _revision = string.Empty;
    }

    public class BatchTargetRow : ObservableObject
    {
        public string RepoName { get; init; } = string.Empty;
        public string RepoPath { get; init; } = string.Empty;
        public string SubmoduleName { get; init; } = string.Empty;
        public string SubmodulePath { get; init; } = string.Empty;
        public int Depth { get; init; } = 1;
        public string CurrentSha { get; set; } = string.Empty;
        public string Display =>
            $"{new string(' ', Math.Max(0, Depth - 1) * 2)}{RepoName} / {SubmodulePath}";
        private string _currentVersion = string.Empty;
        public string CurrentVersion
        {
            get => _currentVersion;
            set => SetProperty(ref _currentVersion, value);
        }

        private ObservableCollection<string> _choices = [];
        public ObservableCollection<string> Choices
        {
            get => _choices;
            set => SetProperty(ref _choices, value);
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public int ModeIndex
        {
            get => _modeIndex;
            set
            {
                if (SetProperty(ref _modeIndex, value))
                    OnPropertyChanged(nameof(IsRevisionInput));
            }
        }

        public bool IsRevisionInput => _modeIndex == 2;

        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private bool _isSelected = true;
        private int _modeIndex;
        private string _revision = string.Empty;
    }

    public class BatchNameTargetRow : ObservableObject
    {
        public string Name { get; init; } = string.Empty;
        public string Where { get; init; } = string.Empty;
        private ObservableCollection<string> _choices = [];
        public ObservableCollection<string> Choices
        {
            get => _choices;
            set => SetProperty(ref _choices, value);
        }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public int ModeIndex
        {
            get => _modeIndex;
            set
            {
                if (SetProperty(ref _modeIndex, value))
                    OnPropertyChanged(nameof(IsRevisionInput));
            }
        }

        public bool IsRevisionInput => _modeIndex == 2;

        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private bool _isSelected = true;
        private int _modeIndex;
        private string _revision = string.Empty;
    }

    public class BatchPullPreviewRow
    {
        public string RepoPath { get; init; } = string.Empty;
        public string Module { get; init; } = string.Empty;
        public string State { get; init; } = string.Empty;
        public string Current { get; init; } = string.Empty;
        public string Target { get; init; } = string.Empty;
        public string Risk { get; set; } = string.Empty;
        public bool IsProblem { get; init; }
    }

    public class BatchPullResultRow
    {
        public string Display { get; init; } = string.Empty;
        public bool IsProblem { get; init; }
    }

    public class BatchPull : Popup
    {
        public List<string> Repositories { get; }

        public ObservableCollection<BatchParentTargetRow> ParentRows { get; } = [];
        public ObservableCollection<BatchNameTargetRow> NameRows { get; } = [];
        public ObservableCollection<BatchTargetRow> TargetRows { get; } = [];
        public ObservableCollection<BatchPullPreviewRow> Preview { get; } = [];
        public ObservableCollection<BatchPullResultRow> Results { get; } = [];
        public ObservableCollection<BatchPullResultRow> VerificationResults { get; } = [];

        public bool ByNameMode
        {
            get => _byNameMode;
            set
            {
                if (SetProperty(ref _byNameMode, value))
                {
                    OnPropertyChanged(nameof(IsByNameVisible));
                    OnPropertyChanged(nameof(IsPerItemVisible));
                }
            }
        }

        public bool IsByNameVisible => _byNameMode;
        public bool IsPerItemVisible => !_byNameMode;
        public bool Recursive
        {
            get => _recursive;
            set => SetProperty(ref _recursive, value);
        }

        public int DirtyPolicyIndex
        {
            get => _dirtyPolicyIndex;
            set => SetProperty(ref _dirtyPolicyIndex, value);
        }

        public bool HasPreview => Preview.Count > 0;
        public bool HasResults => Results.Count > 0;
        public bool HasVerificationResults => VerificationResults.Count > 0;

        public bool IsCompleted => _hasExecuted;
        public string SavedBatchId { get; private set; } = string.Empty;

        public BatchPull(List<string> repositories)
        {
            Repositories = repositories ?? [];
            PreferredWidth = 980;
            _byNameMode = true;
            _recursive = true;
            _dirtyPolicyIndex = 0;
        }

        public async Task LoadAsync()
        {
            if (_loaded)
                return;

            InProgress = true;
            try
            {
                var (builder, probe) = CreateTools();
                ProgressDescription = "读取仓库和候选版本 ...";
                var snapshotGate = new SemaphoreSlim(4, 4);
                var snapshots = await Task.WhenAll(Repositories.Select(async path =>
                {
                    await snapshotGate.WaitAsync(CancellationToken.None);
                    try
                    {
                        return await builder.BuildAsync(path, true, CancellationToken.None);
                    }
                    finally
                    {
                        snapshotGate.Release();
                    }
                })).ConfigureAwait(false);
                _snapshots.AddRange(snapshots);

                foreach (var snapshot in snapshots)
                {
                    ParentRows.Add(new BatchParentTargetRow
                    {
                        RepoPath = snapshot.Path,
                        RepoName = snapshot.Name,
                        CurrentSha = snapshot.HeadSha,
                        CurrentVersion = Short(snapshot.HeadSha),
                    });

                    foreach (var sub in snapshot.Submodules)
                    {
                        TargetRows.Add(new BatchTargetRow
                        {
                            RepoName = snapshot.Name,
                            RepoPath = snapshot.Path,
                            SubmoduleName = sub.Name,
                            SubmodulePath = sub.Path,
                            Depth = sub.Depth,
                            CurrentSha = sub.CurrentSha,
                        });
                    }
                }

                var refRequests = new List<(string Key, string Url)>();
                foreach (var snapshot in snapshots)
                {
                    refRequests.Add((snapshot.Path, snapshot.UpstreamUrl));
                    foreach (var sub in snapshot.Submodules)
                    {
                        refRequests.Add((
                            BatchRequest.IdentityKey(snapshot.Path, sub.Path),
                            BatchObjectCache.ResolveUrl(snapshot.UpstreamUrl, sub.Url)));
                    }
                }

                var refGate = new SemaphoreSlim(8, 8);
                var refLists = await Task.WhenAll(refRequests.Select(async request =>
                {
                    await refGate.WaitAsync(CancellationToken.None);
                    try
                    {
                        return await SafeRefsAsync(probe, request.Url);
                    }
                    finally
                    {
                        refGate.Release();
                    }
                })).ConfigureAwait(false);

                for (var i = 0; i < refRequests.Count; i++)
                {
                    var (key, url) = refRequests[i];
                    _refsByKey[key] = refLists[i];
                    _urlsByKey[key] = url;
                }

                for (var snapshotIndex = 0; snapshotIndex < snapshots.Length; snapshotIndex++)
                {
                    var snapshot = snapshots[snapshotIndex];
                    var parentRow = ParentRows[snapshotIndex];
                    var parentRefs = _refsByKey.GetValueOrDefault(snapshot.Path);
                    parentRow.Choices = BuildChoices([parentRefs, snapshot.LocalRefs]);
                    parentRow.CurrentVersion = VersionName(snapshot.LocalRefs, snapshot.HeadSha);
                    if (!parentRow.Choices.Contains(parentRow.CurrentVersion))
                        parentRow.Choices.Insert(0, parentRow.CurrentVersion);

                    var subIndex = 0;
                    foreach (var sub in snapshot.Submodules)
                    {
                        var targetRow = TargetRows.Where(r =>
                            string.Equals(r.RepoPath, snapshot.Path, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(r.SubmodulePath, sub.Path, StringComparison.OrdinalIgnoreCase))
                            .First();
                        var key = BatchRequest.IdentityKey(snapshot.Path, sub.Path);
                        var refs = _refsByKey.GetValueOrDefault(key);
                        targetRow.Choices = BuildChoices([refs]);
                        targetRow.CurrentVersion = VersionName(refs, sub.CurrentSha);
                        targetRow.ModeIndex = 2;
                        targetRow.Revision = targetRow.CurrentVersion;
                        subIndex++;
                    }
                }

                foreach (var group in TargetRows.GroupBy(r => r.SubmoduleName, StringComparer.OrdinalIgnoreCase))
                {
                    var rows = group.ToList();
                    var versions = rows.Select(r => r.CurrentSha).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    var conflict = versions.Count > 1;
                    NameRows.Add(new BatchNameTargetRow
                    {
                        Name = group.Key,
                        Where = string.Join(", ", rows.Select(r => $"{r.RepoName}/{r.SubmodulePath}").Take(4)) +
                                (conflict ? "；⚠ 当前版本不一致" : ""),
                        ModeIndex = 2,
                        Revision = rows[0].CurrentVersion,
                    });
                }

                foreach (var row in NameRows)
                {
                    var refs = TargetRows
                        .Where(r => string.Equals(r.SubmoduleName, row.Name, StringComparison.OrdinalIgnoreCase))
                        .Select(r => _refsByKey.GetValueOrDefault(BatchRequest.IdentityKey(r.RepoPath, r.SubmodulePath)))
                        .Where(r => r != null)
                        .ToList();
                    row.Choices = BuildChoices(refs);
                }

                _loaded = true;
                ProgressDescription = "已加载候选版本";
            }
            finally
            {
                InProgress = false;
            }
        }

        public async Task AnalyzeAsync()
        {
            if (!_loaded)
                await LoadAsync();

            InProgress = true;
            Preview.Clear();
            try
            {
                var (request, snapshots) = BuildPrepareRequest();
                var (_, probe) = CreateTools();
                var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, _cache, CancellationToken.None);

                foreach (var item in plan.Items)
                {
                    var refs = item.IsParent
                        ? _refsByKey.GetValueOrDefault(item.RepoPath)
                        : _refsByKey.GetValueOrDefault(BatchRequest.IdentityKey(item.RepoPath, item.SubmodulePath));
                    var url = item.IsParent
                        ? _urlsByKey.GetValueOrDefault(item.RepoPath)
                        : _urlsByKey.GetValueOrDefault(BatchRequest.IdentityKey(item.RepoPath, item.SubmodulePath));
                    var risk = item.Status switch
                    {
                        BatchItemStatus.Unresolved or BatchItemStatus.Skipped => item.Reason,
                        BatchItemStatus.Ready when item.Depth >= 2 => "需要子模块内部提交",
                        BatchItemStatus.Ready when !item.IsParent => "覆盖父锁定值",
                        _ => string.Empty,
                    };

                    Preview.Add(new BatchPullPreviewRow
                    {
                        Module = item.IsParent ? $"{item.RepoName}（父仓库）" : $"{item.RepoName}/{item.SubmodulePath}",
                        State = item.Status == BatchItemStatus.NoChange ? "不变更" :
                                item.Status == BatchItemStatus.Ready ? "变更" : item.Status.ToString(),
                        Current = await VersionTextAsync(url, refs, item.CurrentSha),
                        Target = await VersionTextAsync(url, refs, item.TargetSha),
                        Risk = risk,
                        IsProblem = item.Status is BatchItemStatus.Unresolved or BatchItemStatus.Skipped,
                    });
                }

                _plan = plan;
                _prepareRequest = request;
                OnPropertyChanged(nameof(HasPreview));
                ProgressDescription = plan.CanExecute ? "预览已生成" : "存在无法解析项";
            }
            finally
            {
                InProgress = false;
            }
        }

        public override async Task<bool> Sure()
        {
            if (_hasExecuted)
                return true;

            if (!_loaded)
                await LoadAsync();

            await AnalyzeAsync();

            if (_plan == null || !_plan.CanExecute)
                return false;

            InProgress = true;
            try
            {
                ProgressDescription = "准备候选状态...";
                await ApplyDirtyPolicyAsync();
                var report = await new BatchExecutor(new ProcessBatchGitRunner())
                    .ExecuteAsync(_plan, _prepareRequest, null, CancellationToken.None);

                var (_, probe) = CreateTools();
                Results.Clear();
                Results.Add(new BatchPullResultRow { Display = report.Summary() });
                foreach (var result in report.Results)
                {
                    Results.Add(new BatchPullResultRow
                    {
                        Display = $"{result.RepoName}: {result.Status} {result.Message}",
                        IsProblem = result.Status is BatchRepoStatus.Failed or BatchRepoStatus.RolledBack,
                    });

                    await AddOperationLinesAsync(result, probe, Results);
                }

                VerificationResults.Clear();
                VerificationResults.Add(new BatchPullResultRow
                {
                    Display = report.VerifyFailures.Count == 0
                        ? $"Git 校验 {report.VerifiedItems}/{report.ExpectedItems} 一致；结果正常"
                        : $"Git 校验 {report.VerifiedItems}/{report.ExpectedItems} 一致；结果异常，失败 {report.VerifyFailures.Count} 项",
                    IsProblem = report.VerifyFailures.Count > 0,
                });

                foreach (var failure in report.VerifyFailures)
                {
                    VerificationResults.Add(new BatchPullResultRow
                    {
                        Display = $"Git 校验失败 {failure.DisplayPath}: 预期 {failure.Expected}，实际 {failure.Actual}",
                        IsProblem = true,
                    });
                }

                OnPropertyChanged(nameof(HasVerificationResults));

                var batch = new Models.BatchCandidateBatch
                {
                    Id = $"BR-{DateTime.Now:yyyyMMdd-HHmmss}",
                    Recursive = true,
                    ByNameMode = ByNameMode,
                    Repositories = [.. Repositories],
                    Status = "Prepared",
                };

                foreach (var item in _plan.Items)
                {
                    batch.Items.Add(new Models.BatchCandidateItem
                    {
                        IsParent = item.IsParent,
                        RepoPath = item.RepoPath,
                        RepoName = item.RepoName,
                        SubmoduleName = item.SubmoduleName,
                        SubmodulePath = item.SubmodulePath,
                        ParentChain = item.ParentChain,
                        ContainerPath = item.ContainerPath,
                        TargetUrl = item.TargetUrl,
                        Depth = item.Depth,
                        CurrentSha = item.CurrentSha,
                        TargetSha = item.TargetSha,
                        TargetRev = item.TargetRev,
                        ActualSha = item.TargetSha,
                    });
                }

                Models.BatchCandidateStore.Save(batch);
                SavedBatchId = batch.Id;
                _hasExecuted = true;
                Results.Add(new BatchPullResultRow { Display = $"候选批次已保存：{batch.Id}" });
                OnPropertyChanged(nameof(SavedBatchId));
                OnPropertyChanged(nameof(HasResults));
                OnPropertyChanged(nameof(HasVerificationResults));
                OnPropertyChanged(nameof(IsCompleted));
                IsFinished = true;
                ProgressDescription = "执行完成，请查看结果；再次点击确定关闭。";
                return false;
            }
            catch (Exception e)
            {
                Results.Add(new BatchPullResultRow { Display = $"准备失败：{e.Message}", IsProblem = true });
                OnPropertyChanged(nameof(HasResults));
                VerificationResults.Clear();
                VerificationResults.Add(new BatchPullResultRow { Display = "校验未执行", IsProblem = true });
                OnPropertyChanged(nameof(HasVerificationResults));
                _hasExecuted = true;
                OnPropertyChanged(nameof(IsCompleted));
                IsFinished = true;
                ProgressDescription = $"准备失败：{e.Message}";
                return false;
            }
            finally
            {
                await RestoreStashesAsync();
                InProgress = false;
            }
        }

        private (BatchRequest Request, List<RepositorySnapshot> Snapshots) BuildPrepareRequest()
        {
            var request = new BatchRequest
            {
                Repositories = [.. Repositories],
                CheckoutMode = BatchCheckoutMode.Checkout,
                NameMatch = BatchNameMatch.IgnoreCase,
                VersionMode = BatchVersionMode.ByName,
                PerTargetVersions = true,
                UseRebase = DirtyPolicyIndex == 3,
            };

            var specified = ParentRows.Any(p => p.ModeIndex != 1);
            request.Operation = BatchOperationFactory.From(specified, false, Recursive);

            foreach (var parent in ParentRows)
            {
                request.ParentRevisionByRepo[BatchRequest.Normalize(parent.RepoPath)] = parent.ModeIndex switch
                {
                    0 => parent.CurrentSha,
                    1 => BatchRequest.LatestSentinel,
                    _ => parent.Revision.Trim(),
                };
            }

            static string ItemChoice(BatchTargetRow row) => row.ModeIndex switch
            {
                0 => string.Empty,
                1 => BatchRequest.LatestSentinel,
                _ => row.Revision.Trim(),
            };

            static string NameChoice(BatchNameTargetRow row) => row.ModeIndex switch
            {
                0 => string.Empty,
                1 => BatchRequest.LatestSentinel,
                _ => row.Revision.Trim(),
            };

            if (ByNameMode)
            {
                foreach (var row in NameRows.Where(r => r.IsSelected))
                {
                    request.SubmoduleNames.Add(row.Name);
                    var choice = NameChoice(row);
                    if (choice.Length > 0)
                        request.VersionByName[row.Name] = choice;

                }
            }
            else
            {
                foreach (var row in TargetRows.Where(r => r.IsSelected))
                {
                    request.SubmoduleNames.Add(row.SubmoduleName);
                    var choice = ItemChoice(row);
                    if (choice.Length > 0)
                        request.VersionByPath[BatchRequest.IdentityKey(row.RepoPath, row.SubmodulePath)] = choice;
                }
            }

            request.SubmoduleNames = [.. request.SubmoduleNames.Distinct(StringComparer.OrdinalIgnoreCase)];
            return (request, _snapshots);
        }

        private (BatchSnapshotBuilder Builder, IBatchProbe Probe) CreateTools()
        {
            var runner = new ProcessBatchGitRunner();
            _cache ??= new BatchObjectCache(runner, Path.Combine(Path.GetTempPath(), "SourceGitBatchCache"));
            return (new BatchSnapshotBuilder(runner, _cache), new CachingBatchProbe(new LsRemoteProbe(runner)));
        }

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha[..7] : sha);

        private async Task AddOperationLinesAsync(
            BatchRepoResult result,
            IBatchProbe probe,
            ObservableCollection<BatchPullResultRow> rows)
        {
            var operations = 0;
            var lockOperation = _prepareRequest.Operation.IsLock();

            foreach (var change in result.Changes)
            {
                var item = change.DisplayPath == "（父仓库）"
                    ? _plan.Items.FirstOrDefault(i =>
                        string.Equals(i.RepoPath, result.RepoPath, StringComparison.OrdinalIgnoreCase) && i.IsParent)
                    : _plan.Items.FirstOrDefault(i =>
                        !i.IsParent &&
                        string.Equals(i.RepoPath, result.RepoPath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(i.SubmodulePath, change.DisplayPath, StringComparison.OrdinalIgnoreCase));

                var url = item is { IsParent: true }
                    ? _urlsByKey.GetValueOrDefault(item.RepoPath)
                    : item?.TargetUrl ?? _urlsByKey.GetValueOrDefault(change.ContainerPath);
                var refs = await SafeRefsAsync(probe, url);
                var oldLabel = await VersionTextAsync(url, refs, change.OldSha);
                var newLabel = await VersionTextAsync(url, refs, change.NewSha);
                var target = item is { IsParent: true }
                    ? result.RepoName
                    : $"{result.RepoName}/{change.DisplayPath}";

                rows.Add(new BatchPullResultRow
                {
                    Display = lockOperation
                        ? $"{target}: {oldLabel} 锁定到 {newLabel}"
                        : $"{target}: {oldLabel} -> {newLabel}",
                    IsProblem = false,
                });
                operations++;
            }

            foreach (var commit in result.Commits)
            {
                rows.Add(new BatchPullResultRow
                {
                    Display = $"{result.RepoName}/{Path.GetFileName(commit.ContainerPath)}: 锁定提交 {Short(commit.Sha)}（{commit.Subject}）",
                    IsProblem = false,
                });
            }

            if (operations == 0 && result.Commits.Count == 0)
            {
                rows.Add(new BatchPullResultRow { Display = $"{result.RepoName}: 无实际变更" });
            }
        }

        private static async Task<IReadOnlyList<RemoteRef>> SafeRefsAsync(
            IBatchProbe probe, string url, CancellationToken token = default)
        {
            if (probe == null || string.IsNullOrWhiteSpace(url))
                return [];

            try
            {
                return await probe.ListRemoteRefsAsync(url, token);
            }
            catch
            {
                return [];
            }
        }

        private static ObservableCollection<string> BuildChoices(
            IEnumerable<IReadOnlyList<RemoteRef>> refLists)
        {
            var branches = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
            var tags = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var refs in refLists ?? [])
            {
                foreach (var item in refs ?? [])
                {
                    if (item.Name.EndsWith("^{}", StringComparison.Ordinal))
                        continue;
                    if (item.IsHead)
                        branches.Add(item.ShortName);
                    else if (item.IsTag)
                        tags.Add(item.ShortName);
                }
            }

            var result = new ObservableCollection<string>();
            foreach (var branch in branches)
                result.Add(branch);
            foreach (var tag in tags)
                result.Add(tag);
            return result;
        }

        private static string VersionLabel(IReadOnlyList<RemoteRef> refs, string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";

            var version = VersionName(refs, sha);
            return version == Short(sha) ? $"{version} ({Short(sha)})" : version;
        }

        private async Task<string> VersionTextAsync(
            string url, IReadOnlyList<RemoteRef> refs, string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";

            var version = VersionName(refs, sha);
            if (version != Short(sha))
                return version;

            var subject = await CommitSubjectAsync(url, sha);
            return string.IsNullOrEmpty(subject)
                ? Short(sha)
                : $"{Short(sha)} ({subject})";
        }

        private async Task<bool> IsDirtyAsync(ProcessBatchGitRunner runner, string path)
        {
            var rs = await runner.RunAsync(path, "status --porcelain", CancellationToken.None);
            return rs.Ok && rs.StdOut.Trim().Length > 0;
        }

        private async Task ApplyDirtyPolicyAsync()
        {
            if (DirtyPolicyIndex == 0)
                return;

            var runner = new ProcessBatchGitRunner();
            var paths = _snapshots.SelectMany(s =>
                new[] { s.Path }.Concat(s.Submodules
                    .Where(sub => sub.IsInitialized)
                    .Select(sub => Path.Combine(s.Path, sub.Path.Replace('/', Path.DirectorySeparatorChar)))))
                .Where(Directory.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            foreach (var path in paths)
            {
                if (!await IsDirtyAsync(runner, path))
                    continue;

                if (DirtyPolicyIndex == 1)
                {
                    var stash = await runner.RunAsync(
                        path,
                        "stash push --include-untracked -m SourceGitBatchCandidate",
                        CancellationToken.None);
                    if (stash.Ok && !stash.StdOut.Contains("No local changes", StringComparison.OrdinalIgnoreCase))
                        _stashes.Add(path);
                }
                else if (DirtyPolicyIndex == 2)
                {
                    await runner.RunAsync(path, "checkout -- .", CancellationToken.None);
                    await runner.RunAsync(path, "clean -fd", CancellationToken.None);
                }
            }
        }

        private async Task RestoreStashesAsync()
        {
            if (_stashes.Count == 0)
                return;

            var runner = new ProcessBatchGitRunner();
            foreach (var path in _stashes)
                await runner.RunAsync(path, "stash pop", CancellationToken.None);

            _stashes.Clear();
        }

        private static string VersionName(IReadOnlyList<RemoteRef> refs, string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";

            string branch = null;
            foreach (var item in refs ?? [])
            {
                if (!string.Equals(item.Sha, sha, StringComparison.OrdinalIgnoreCase) ||
                    item.Name.EndsWith("^{}", StringComparison.Ordinal))
                    continue;

                if (item.IsTag)
                    return item.ShortName;
                branch ??= item.ShortName;
            }

            return branch ?? Short(sha);
        }

        private async Task<string> DescribeAsync(
            string url, IReadOnlyList<RemoteRef> refs, string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";

            var subject = await CommitSubjectAsync(url, sha);
            var version = VersionLabel(refs, sha);
            return version.Contains('(', StringComparison.Ordinal) ? version : version;
        }

        private async Task<string> CommitSubjectAsync(string url, string sha)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(sha))
                return string.Empty;

            try
            {
                var dir = await _cache.EnsureAsync(url, sha, CancellationToken.None);
                if (string.IsNullOrEmpty(dir))
                    return string.Empty;

                var rs = await new ProcessBatchGitRunner()
                    .RunAsync(dir, $"log -1 --format=%s {GitArgs.Q(sha)}", CancellationToken.None);
                return rs.Ok ? rs.StdOut.Trim() : string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private readonly List<RepositorySnapshot> _snapshots = [];
        private BatchPlan _plan;
        private BatchRequest _prepareRequest;
        private bool _hasExecuted;
        private BatchObjectCache _cache;
        private readonly Dictionary<string, IReadOnlyList<RemoteRef>> _refsByKey = new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string> _urlsByKey = new(StringComparer.OrdinalIgnoreCase);
        private bool _loaded;
        private bool _byNameMode;
        private bool _recursive;
        private int _dirtyPolicyIndex;
        private readonly List<string> _stashes = [];
    }
}
