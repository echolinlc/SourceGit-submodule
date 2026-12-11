using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

using System.ComponentModel;

using SourceGit.Batch;

using BatchOp = SourceGit.Batch.BatchOperation;

namespace SourceGit.ViewModels
{
    public class BatchCandidateRow : ObservableObject
    {
        public Models.BatchCandidateBatch Batch { get; init; }
        public string Id => Batch.Id;
        public string Repositories => string.Join(", ", Batch.Repositories.Select(Path.GetFileName));
        public string Summary => $"{Batch.Items.Count} 项 · {Batch.Status}";

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (SetProperty(ref _isSelected, value))
                    SelectionChanged?.Invoke(this, value);
            }
        }

        public Action<BatchCandidateRow, bool> SelectionChanged;

        private bool _isSelected;
    }

    public class BatchCommitResultRow
    {
        public string Display { get; init; } = string.Empty;
        public bool IsProblem { get; init; }
    }

    public class BatchCommitItemRow : ObservableObject
    {
        public string BatchId { get; init; } = string.Empty;
        public string Key { get; init; } = string.Empty;
        public string Display { get; set; } = string.Empty;
        public int RowNumber { get; set; }
        public string ContainerPath { get; init; } = string.Empty;
        public string Module { get; init; } = string.Empty;
        public bool IsParent { get; init; }
        public string RepoPath { get; init; } = string.Empty;
        public string SubmodulePath { get; init; } = string.Empty;
        public string CurrentVersion { get; init; } = string.Empty;
        public string TargetVersion { get; init; } = string.Empty;
        public string RemoteUrl { get; set; } = string.Empty;

        public int TagBumpIndex
        {
            get => _tagBumpIndex;
            set => SetProperty(ref _tagBumpIndex, value);
        }

        public int TagChannelIndex
        {
            get => _tagChannelIndex;
            set => SetProperty(ref _tagChannelIndex, value);
        }

        public ObservableCollection<string> TagCandidates { get; } = [];

        public string TagTargetDescription { get; set; } = string.Empty;

        public string CurrentTag { get; private set; } = "-";

        public string TagTransition { get; private set; } = string.Empty;

        public string TagSummary { get; private set; } = string.Empty;

        public string Tag
        {
            get => _tag;
            set
            {
                if (SetProperty(ref _tag, value))
                    RefreshTagTransition();
            }
        }

        public bool IsSelected
        {
            get => _isSelected;
            set
            {
                if (SetProperty(ref _isSelected, value))
                    OnPropertyChanged(nameof(IsTagEditorVisible));
            }
        }

        public bool IsTagEditorVisible
        {
            get => _isTagged;
        }

        public bool IsTagged
        {
            get => _isTagged;
            set
            {
                if (SetProperty(ref _isTagged, value))
                    OnPropertyChanged(nameof(IsTagEditorVisible));
            }
        }

        private bool _isSelected = true;
        private bool _isTagged;
        private string _tag = string.Empty;
        private int _tagBumpIndex;
        private int _tagChannelIndex = 3;

        public async Task RefreshTagCandidatesAsync(
            ProcessBatchGitRunner runner,
            IBatchProbe probe)
        {
            var tags = new List<SourceGit.Batch.TagRef>();
            var local = await runner.RunAsync(
                ContainerPath,
                "tag -l --format=%(refname:short)|%(creatordate:unix)");
            if (local.Ok)
            {
                foreach (var raw in local.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var parts = raw.TrimEnd('\r').Split('|');
                    if (parts.Length == 0 || string.IsNullOrWhiteSpace(parts[0]))
                        continue;

                    long.TryParse(parts.Length > 1 ? parts[1].Trim() : "0", out var created);
                    tags.Add(new SourceGit.Batch.TagRef
                    {
                        Name = parts[0].Trim(),
                        CreatedAtUnix = created,
                    });
                }
            }

            try
            {
                var refs = await probe.ListRemoteRefsAsync(RemoteUrl);
                foreach (var item in refs.Where(r => r.IsTag && !r.Name.EndsWith("^{}", StringComparison.Ordinal)))
                    tags.Add(new SourceGit.Batch.TagRef { Name = item.ShortName });
            }
            catch
            {
                // A private/offline remote still allows local candidates.
            }

            var latest = SourceGit.Batch.VersionBumper.Latest(tags);
            CurrentTag = latest?.Original ?? "（无）";
            OnPropertyChanged(nameof(CurrentTag));
            var bump = TagBumpIndex switch
            {
                1 => SourceGit.Batch.VersionBump.Minor,
                2 => SourceGit.Batch.VersionBump.Major,
                _ => SourceGit.Batch.VersionBump.Patch,
            };

            string candidate = string.Empty;
            if (TagChannelIndex == 0)
            {
                candidate = latest == null
                    ? "v0.0.1"
                    : string.IsNullOrEmpty(latest.Suffix)
                        ? SourceGit.Batch.VersionBumper.Bump(latest, bump).ToString()
                        : SourceGit.Batch.VersionBumper.FinalizePrerelease(latest);
            }
            else
            {
                var channel = TagChannelIndex switch
                {
                    1 => "alpha",
                    2 => "beta",
                    _ => "rc",
                };
                if (latest != null &&
                    latest.Suffix.StartsWith($"-{channel}.", StringComparison.OrdinalIgnoreCase))
                {
                    var value = latest.Suffix[("-" + channel + ".").Length..];
                    if (int.TryParse(value, out var number))
                        candidate = latest.ToString()[..latest.ToString().LastIndexOf('-')] +
                                    $"-{channel}.{number + 1}";
                }

                if (string.IsNullOrEmpty(candidate))
                    candidate = SourceGit.Batch.VersionBumper.MakePrerelease(latest, tags, bump, channel);
                if (string.IsNullOrEmpty(candidate))
                    candidate = "v0.0.1-" + channel + ".1";
            }

            TagCandidates.Clear();
            TagCandidates.Add(candidate);
            Tag = candidate;
        }

        private void RefreshTagTransition()
        {
            var target = string.IsNullOrWhiteSpace(_tag) ? "未填写" : _tag;
            TagTransition = $"tag {Module} {CurrentTag} → {target}";
            TagSummary = TagTransition;
            OnPropertyChanged(nameof(TagTransition));
            OnPropertyChanged(nameof(TagSummary));
        }
    }

    public class BatchPublishEditRow : ObservableObject
    {
        public string BatchId { get; init; } = string.Empty;
        public bool IsParent { get; init; }
        public string RepoName { get; init; } = string.Empty;
        public string RepoPath { get; init; } = string.Empty;
        public string SubmoduleName { get; init; } = string.Empty;
        public string SubmodulePath { get; init; } = string.Empty;
        public int Depth { get; init; }
        public string CurrentSha { get; init; } = string.Empty;
        public string TargetSha { get; init; } = string.Empty;
        public string CurrentVersion { get; set; } = string.Empty;
        public ObservableCollection<string> Choices { get; set; } = [];

        public string Display => IsParent
            ? $"{RepoName}（父仓库）"
            : $"{RepoName}/{SubmodulePath}";

        public string Revision
        {
            get => _revision;
            set
            {
                if (SetProperty(ref _revision, value))
                    RevisionChanged?.Invoke(this, value);
            }
        }

        private string _revision = string.Empty;

        public event Action<BatchPublishEditRow, string> RevisionChanged;
    }

    public class BatchCommit : Popup
    {
        public ObservableCollection<BatchCandidateRow> Candidates { get; } = [];

        public BatchCandidateRow SelectedCandidate
        {
            get => _selectedCandidate;
            set
            {
                if (SetProperty(ref _selectedCandidate, value))
                {
                    foreach (var row in Candidates)
                        row.IsSelected = ReferenceEquals(row, value);
                }
            }
        }
        public ObservableCollection<BatchCommitResultRow> Results { get; } = [];
        public ObservableCollection<BatchCommitResultRow> VerificationResults { get; } = [];
        public ObservableCollection<BatchPullPreviewRow> Preview { get; } = [];
        public ObservableCollection<BatchCommitItemRow> CommitRows { get; } = [];
        public ObservableCollection<BatchPublishEditRow> EditRows { get; } = [];

        public bool HasResults => Results.Count > 0;
        public bool HasVerificationResults => VerificationResults.Count > 0;
        public bool HasPreview => Preview.Count > 0;
        public bool IsCompleted => _hasExecuted;

        private BatchCandidateRow _selectedCandidate;
        private bool _refreshingPreview;
        private bool _hasExecuted;
        private readonly Dictionary<string, string> _editedRevisions = new(StringComparer.OrdinalIgnoreCase);

        public BatchCommit()
        {
            PreferredWidth = 920;
            var batches = Models.BatchCandidateStore.LoadAll()
                .OrderByDescending(b => b.CreatedAt)
                .ToList();
            foreach (var batch in batches)
            {
                var row = new BatchCandidateRow
                {
                    Batch = batch,
                    IsSelected = batches.Count > 0 && batch == batches[0],
                };
                row.SelectionChanged = (changed, isSelected) =>
                {
                    if (!isSelected)
                        return;

                    foreach (var other in Candidates.Where(r => !ReferenceEquals(r, changed) && r.IsSelected))
                        other.IsSelected = false;
                };
                Candidates.Add(row);
            }

            _selectedCandidate = Candidates.FirstOrDefault();
            foreach (var row in Candidates)
                row.IsSelected = ReferenceEquals(row, _selectedCandidate);
        }

        public async Task AnalyzeAsync()
        {
            if (_refreshingPreview)
                return;

            InProgress = true;
            _refreshingPreview = true;
            Preview.Clear();
            try
            {
                var runner = new ProcessBatchGitRunner();
                var cache = new BatchObjectCache(runner, Path.Combine(Path.GetTempPath(), "SourceGitBatchCache"));
                var probe = new CachingBatchProbe(new LsRemoteProbe(runner));
                var builder = new BatchSnapshotBuilder(runner, cache);
                var selected = Candidates.Where(c => c.IsSelected).ToList();
                var snapshots = new List<RepositorySnapshot>();
                DetachEditRowHandlers();
                EditRows.Clear();

                foreach (var row in selected)
                {
                    var snapshotGate = new SemaphoreSlim(4, 4);
                    var rowSnapshots = await Task.WhenAll(row.Batch.Repositories.Where(Directory.Exists).Select(async path =>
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
                    snapshots.AddRange(rowSnapshots);

                    var batchSnapshots = rowSnapshots.ToList();
                    var parentSnapshot = batchSnapshots.FirstOrDefault();
                    if (parentSnapshot != null)
                    {
                        var parentRefs = await SafeRefsAsync(probe, parentSnapshot.UpstreamUrl);
                        var parentItem = row.Batch.Items.FirstOrDefault(i => i.IsParent &&
                            string.Equals(i.RepoPath, parentSnapshot.Path, StringComparison.OrdinalIgnoreCase));
                        var parentTarget = parentItem?.TargetSha ?? parentSnapshot.HeadSha;
                        var parentKey = EditKey(row.Id, parentSnapshot.Path, string.Empty);
                        EditRows.Add(new BatchPublishEditRow
                        {
                            BatchId = row.Id,
                            IsParent = true,
                            RepoName = parentSnapshot.Name,
                            RepoPath = parentSnapshot.Path,
                            CurrentSha = parentSnapshot.HeadSha,
                            TargetSha = parentTarget,
                            CurrentVersion = VersionName(parentRefs, parentSnapshot.HeadSha),
                            Choices = BuildChoices([parentRefs, parentSnapshot.LocalRefs]),
                            Revision = _editedRevisions.GetValueOrDefault(parentKey, VersionName(parentRefs, parentTarget)),
                        });
                    }

                    foreach (var item in row.Batch.Items.Where(i => !i.IsParent))
                    {
                        var snapshot = batchSnapshots.FirstOrDefault(s =>
                            string.Equals(s.Path, item.RepoPath, StringComparison.OrdinalIgnoreCase));
                        if (snapshot == null)
                            continue;

                        var subDir = Path.Combine(snapshot.Path, item.SubmodulePath.Replace('/', Path.DirectorySeparatorChar));
                        var actualSha = await HeadOfAsync(runner, subDir) ?? item.ActualSha ?? item.TargetSha;
                        var sub = snapshot.Submodules.FirstOrDefault(s =>
                            string.Equals(s.Path, item.SubmodulePath, StringComparison.OrdinalIgnoreCase));
                        var url = item.TargetUrl ?? BatchObjectCache.ResolveUrl(
                            snapshot.UpstreamUrl, sub?.Url ?? string.Empty);
                        var refs = await SafeRefsAsync(probe, url);
                        var subKey = EditKey(row.Id, item.RepoPath, item.SubmodulePath);
                        EditRows.Add(new BatchPublishEditRow
                        {
                            BatchId = row.Id,
                            RepoName = item.RepoName,
                            RepoPath = item.RepoPath,
                            SubmoduleName = item.SubmoduleName,
                            SubmodulePath = item.SubmodulePath,
                            Depth = item.Depth,
                            CurrentSha = actualSha,
                            TargetSha = item.TargetSha,
                            CurrentVersion = VersionName(refs, actualSha),
                            Choices = BuildChoices([refs]),
                            Revision = _editedRevisions.GetValueOrDefault(subKey, VersionName(refs, item.TargetSha)),
                        });
                    }

                    AttachEditRowHandlers();
                }

                var request = BuildPublishRequest(
                    selected.Select(r => r.Batch).ToList(), snapshots, EditRows);
                var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
                var previewRows = new List<BatchPullPreviewRow>();
                var previewRowsByRepo = new Dictionary<string, BatchPullPreviewRow>(StringComparer.OrdinalIgnoreCase);

                foreach (var item in plan.Items)
                {
                    var url = item.IsParent
                        ? snapshots.FirstOrDefault(s => string.Equals(s.Path, item.RepoPath, StringComparison.OrdinalIgnoreCase))?.UpstreamUrl
                        : item.TargetUrl;
                    var refs = await SafeRefsAsync(probe, url);
                    var parentSnapshot = snapshots.FirstOrDefault(s =>
                        string.Equals(s.Path, item.RepoPath, StringComparison.OrdinalIgnoreCase));
                    var currentSha = item.IsParent
                        ? parentSnapshot?.HeadSha ?? item.CurrentSha
                        : parentSnapshot?.Submodules.FirstOrDefault(s =>
                            string.Equals(s.Path, item.SubmodulePath, StringComparison.OrdinalIgnoreCase))?.CurrentSha
                          ?? item.CurrentSha;
                    var actualSha = item.IsParent
                        ? parentSnapshot?.HeadSha
                        : await HeadOfAsync(runner, Path.Combine(
                            item.RepoPath, item.SubmodulePath.Replace('/', Path.DirectorySeparatorChar)));
                    var currentLabel = await VersionTextAsync(cache, url, refs, currentSha);
                    var targetLabel = await VersionTextAsync(cache, url, refs, item.TargetSha);
                    var state = item.Status == BatchItemStatus.NoChange
                        ? "不变更"
                        : item.Status == BatchItemStatus.Ready ? "变更" : item.Status.ToString();

                    var risks = new List<string>();
                    var edit = EditRows.FirstOrDefault(r =>
                        string.Equals(r.RepoPath, item.RepoPath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(r.SubmodulePath, item.SubmodulePath, StringComparison.OrdinalIgnoreCase));
                    if (edit != null &&
                        !string.IsNullOrEmpty(edit.TargetSha) &&
                        !string.Equals(actualSha, edit.TargetSha, StringComparison.OrdinalIgnoreCase))
                    {
                        risks.Add("本地检出版本与发布目标不同，请重新拉取候选状态");
                    }
                    if (item.Depth >= 2 && item.Status == BatchItemStatus.Ready)
                        risks.Add("勾选后将在子模块内部提交");

                    Preview.Add(new BatchPullPreviewRow
                    {
                        RepoPath = item.RepoPath,
                        Module = item.IsParent
                            ? $"{item.RepoName}（父仓库）"
                            : $"{item.RepoName}/{item.SubmodulePath}",
                        State = state,
                        Current = currentLabel,
                        Target = targetLabel,
                        Risk = string.Join("；", risks),
                        IsProblem = item.Status is BatchItemStatus.Unresolved or BatchItemStatus.Skipped,
                    });
                }

                foreach (var row in Preview)
                    previewRowsByRepo[row.RepoPath] = row;

                foreach (var snapshot in snapshots)
                {
                    var risks = new List<string>();
                    if (snapshot.IsDirty)
                        risks.Add("工作区有未提交修改");
                    if (string.IsNullOrEmpty(snapshot.CurrentBranch))
                        risks.Add("当前是 detached HEAD，发布前必须选择分支");

                    if (risks.Count == 0)
                        continue;

                    if (previewRowsByRepo.TryGetValue(snapshot.Path, out var row))
                        row.Risk = string.IsNullOrEmpty(row.Risk)
                            ? string.Join("；", risks)
                            : $"{row.Risk}；{string.Join("；", risks)}";
                    else
                        Preview.Add(new BatchPullPreviewRow
                        {
                            RepoPath = snapshot.Path,
                            Module = $"{snapshot.Name}（父仓库）",
                            State = "风险",
                            Current = "-",
                            Target = "-",
                            Risk = string.Join("；", risks),
                            IsProblem = true,
                        });
                }

                OnPropertyChanged(nameof(HasPreview));
                ProgressDescription = plan.CanExecute ? "发布预览已生成" : "存在无法解析项";
                await RefreshCommitRowsAsync(plan, selected.Select(r => r.Batch), snapshots, runner, probe, cache);
            }
            finally
            {
                _refreshingPreview = false;
                InProgress = false;
            }
        }

        public override async Task<bool> Sure()
        {
            if (_hasExecuted)
                return true;

            var attempted = false;
            var selected = Candidates.Where(c => c.IsSelected).ToList();
            if (selected.Count == 0)
            {
                Results.Add(new BatchCommitResultRow { Display = "请选择候选批次", IsProblem = true });
                OnPropertyChanged(nameof(HasResults));
                return false;
            }

            InProgress = true;
            attempted = true;
            Results.Clear();
            VerificationResults.Clear();
            OnPropertyChanged(nameof(HasVerificationResults));
            try
            {
                var runner = new ProcessBatchGitRunner();
                var cache = new BatchObjectCache(runner, Path.Combine(Path.GetTempPath(), "SourceGitBatchCache"));
                var probe = new CachingBatchProbe(new LsRemoteProbe(runner));
                var builder = new BatchSnapshotBuilder(runner, cache);

                foreach (var row in selected)
                {
                    ProgressDescription = $"发布 {row.Id} ...";
                    var snapshotGate = new SemaphoreSlim(4, 4);
                    var snapshotArray = await Task.WhenAll(row.Batch.Repositories.Where(Directory.Exists).Select(async path =>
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
                    var snapshots = snapshotArray.ToList();

                    if (snapshots.Count == 0)
                    {
                        Results.Add(new BatchCommitResultRow { Display = $"{row.Id}: 仓库不存在", IsProblem = true });
                        VerificationResults.Add(new BatchCommitResultRow { Display = $"{row.Id}: 校验未执行", IsProblem = true });
                        OnPropertyChanged(nameof(HasVerificationResults));
                        continue;
                    }

                    var request = BuildPublishRequest(
                        row.Batch,
                        snapshots,
                        EditRows.Where(r => string.Equals(r.BatchId, row.Id, StringComparison.OrdinalIgnoreCase)).ToList());
                    var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, cache, CancellationToken.None);
                    var publishRows = CommitRows.Where(r =>
                        string.Equals(r.BatchId, row.Id, StringComparison.OrdinalIgnoreCase)).ToList();
                    ApplyUserSelection(plan, publishRows);
                    if (!plan.CanExecute)
                    {
                        Results.Add(new BatchCommitResultRow { Display = $"{row.Id}: {plan.Summary()}", IsProblem = true });
                        VerificationResults.Add(new BatchCommitResultRow { Display = $"{row.Id}: 校验未执行", IsProblem = true });
                        OnPropertyChanged(nameof(HasVerificationResults));
                        continue;
                    }

                    var report = await new BatchExecutor(runner).ExecuteAsync(plan, request, null, CancellationToken.None);
                    Results.Add(new BatchCommitResultRow
                    {
                        Display = $"{row.Id}: {report.Summary()}",
                        IsProblem = report.VerifyFailures.Count > 0,
                    });

                    foreach (var result in report.Results)
                    {
                        Results.Add(new BatchCommitResultRow
                        {
                            Display = $"{result.RepoName}: {result.Status} {result.Message}",
                            IsProblem = result.Status is BatchRepoStatus.Failed or BatchRepoStatus.RolledBack,
                        });

                        await AddOperationLinesAsync(
                            result,
                            plan,
                            request,
                            snapshots,
                            probe,
                            cache,
                            Results);
                    }

                    VerificationResults.Add(new BatchCommitResultRow
                    {
                        Display = report.VerifyFailures.Count == 0
                            ? $"{row.Id}: Git 校验 {report.VerifiedItems}/{report.ExpectedItems} 一致；结果正常"
                            : $"{row.Id}: Git 校验 {report.VerifiedItems}/{report.ExpectedItems} 一致；结果异常，失败 {report.VerifyFailures.Count} 项",
                        IsProblem = report.VerifyFailures.Count > 0,
                    });

                    foreach (var failure in report.VerifyFailures)
                    {
                        VerificationResults.Add(new BatchCommitResultRow
                        {
                            Display = $"{row.Id}: Git 校验失败 {failure.DisplayPath}: 预期 {failure.Expected}，实际 {failure.Actual}",
                            IsProblem = true,
                        });
                    }

                    OnPropertyChanged(nameof(HasVerificationResults));

                    if (report.VerifyFailures.Count > 0)
                        continue;

                    row.Batch.MarkLocked();
                    foreach (var item in row.Batch.Items)
                    {
                        var snapshot = snapshots.FirstOrDefault(s =>
                            string.Equals(s.Path, item.RepoPath, StringComparison.OrdinalIgnoreCase));
                        if (snapshot != null)
                            item.ActualSha = snapshot.HeadSha;

                        var planItem = plan.Items.FirstOrDefault(i =>
                            i.IsParent == item.IsParent &&
                            string.Equals(i.RepoPath, item.RepoPath, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(i.SubmodulePath, item.SubmodulePath, StringComparison.OrdinalIgnoreCase));
                        if (planItem != null)
                        {
                            item.TargetSha = planItem.TargetSha;
                            item.TargetRev = planItem.TargetRev;
                        }
                    }

                    var tagRows = publishRows
                        .Where(r => r.IsTagged && !string.IsNullOrWhiteSpace(r.Tag))
                        .ToList();
                    foreach (var tagRow in tagRows)
                    {
                        var exists = await runner.RunAsync(
                            tagRow.ContainerPath,
                            $"rev-parse --verify --quiet refs/tags/{GitArgs.Q(tagRow.Tag)}",
                            CancellationToken.None);
                        if (exists.Ok)
                        {
                            Results.Add(new BatchCommitResultRow
                            {
                                Display = $"{tagRow.ContainerPath}: tag {tagRow.Tag} 已存在",
                                IsProblem = true,
                            });
                            continue;
                        }

                        var rs = await runner.RunAsync(
                            tagRow.ContainerPath,
                            $"tag --no-sign {GitArgs.Q(tagRow.Tag)}",
                            CancellationToken.None);
                        Results.Add(new BatchCommitResultRow
                        {
                            Display = rs.Ok
                                ? $"{Path.GetFileName(tagRow.ContainerPath)}: 已创建 tag {tagRow.Tag}"
                                : $"{Path.GetFileName(tagRow.ContainerPath)}: 创建 tag 失败：{rs.Error}",
                            IsProblem = !rs.Ok,
                        });

                        if (!rs.Ok)
                            continue;

                        var taggedSha = await HeadOfAsync(runner, tagRow.ContainerPath);
                        var batchItem = row.Batch.Items.FirstOrDefault(i =>
                            string.Equals(i.ContainerPath, tagRow.ContainerPath, StringComparison.OrdinalIgnoreCase) &&
                            (!i.IsParent || string.Equals(i.RepoPath, tagRow.ContainerPath, StringComparison.OrdinalIgnoreCase)));
                        if (batchItem != null)
                        {
                            batchItem.Tag = tagRow.Tag;
                            batchItem.LockedSha = taggedSha ?? batchItem.TargetSha;
                        }
                    }

                    Models.BatchCandidateStore.Save(row.Batch);

                    if (report.VerifyFailures.Count == 0)
                        await PushCreatedCommitsAsync(runner, report, row.Batch, Results);

                    if (tagRows.Count > 0)
                        await PushTagsAsync(runner, tagRows, row.Batch.Repositories, Results);
                }

                _hasExecuted = true;
                OnPropertyChanged(nameof(HasResults));
                OnPropertyChanged(nameof(HasVerificationResults));
                OnPropertyChanged(nameof(IsCompleted));
                IsFinished = true;
                ProgressDescription = "发布完成，请查看结果；再次点击确定关闭。";
                return false;
            }
            catch (Exception e)
            {
                Results.Add(new BatchCommitResultRow { Display = $"发布失败：{e.Message}", IsProblem = true });
                OnPropertyChanged(nameof(HasResults));
                VerificationResults.Add(new BatchCommitResultRow { Display = "校验未执行", IsProblem = true });
                OnPropertyChanged(nameof(HasVerificationResults));
                ProgressDescription = $"发布失败：{e.Message}";
                return false;
            }
            finally
            {
                if (attempted)
                {
                    _hasExecuted = true;
                    IsFinished = true;
                }

                InProgress = false;
            }
        }

        private BatchRequest BuildPublishRequest(
            Models.BatchCandidateBatch batch,
            IReadOnlyList<RepositorySnapshot> snapshots,
            IReadOnlyList<BatchPublishEditRow> editRows)
        {
            var request = new BatchRequest
            {
                Repositories = [.. batch.Repositories],
                CheckoutMode = BatchCheckoutMode.Checkout,
                NameMatch = BatchNameMatch.IgnoreCase,
                VersionMode = BatchVersionMode.ByName,
                PerTargetVersions = true,
                Operation = BatchOp.CheckoutRevisionAndLockRecursive,
            };

            foreach (var snapshot in snapshots)
            {
                var parent = editRows.FirstOrDefault(r => r.IsParent &&
                    string.Equals(r.RepoPath, snapshot.Path, StringComparison.OrdinalIgnoreCase));
                request.ParentRevisionByRepo[BatchRequest.Normalize(snapshot.Path)] =
                    string.IsNullOrWhiteSpace(parent?.Revision) ? snapshot.HeadSha : parent.Revision.Trim();
            }

            foreach (var row in editRows.Where(r => !r.IsParent && !string.IsNullOrWhiteSpace(r.Revision)))
            {
                request.SubmoduleNames.Add(row.SubmoduleName);
                request.VersionByPath[BatchRequest.IdentityKey(row.RepoPath, row.SubmodulePath)] = row.Revision.Trim();
            }

            foreach (var item in batch.Items.Where(i => !i.IsParent && !string.IsNullOrEmpty(i.TargetSha)))
                request.SubmoduleNames.Add(item.SubmoduleName);

            request.SubmoduleNames = [.. request.SubmoduleNames.Distinct(StringComparer.OrdinalIgnoreCase)];
            return request;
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

        private static async Task<string> HeadOfAsync(
            ProcessBatchGitRunner runner, string workdir, CancellationToken token = default)
        {
            if (string.IsNullOrWhiteSpace(workdir) || !Directory.Exists(workdir))
                return null;

            var rs = await runner.RunAsync(workdir, "rev-parse HEAD", token);
            return rs.Ok ? rs.StdOut.Trim() : null;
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

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha[..7] : sha);

        private async Task AddOperationLinesAsync(
            BatchRepoResult result,
            BatchPlan plan,
            BatchRequest request,
            IReadOnlyList<RepositorySnapshot> snapshots,
            IBatchProbe probe,
            BatchObjectCache cache,
            ObservableCollection<BatchCommitResultRow> rows)
        {
            var operations = 0;
            var lockOperation = request.Operation.IsLock();
            var seenOperations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var seenDisplay = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var change in result.Changes)
            {
                var operationKey = $"{change.ContainerPath}|{change.DisplayPath}|{change.OldSha}|{change.NewSha}";
                if (!seenOperations.Add(operationKey))
                    continue;

                var item = change.DisplayPath == "（父仓库）"
                    ? plan.Items.FirstOrDefault(i =>
                        string.Equals(i.RepoPath, result.RepoPath, StringComparison.OrdinalIgnoreCase) && i.IsParent)
                    : plan.Items.FirstOrDefault(i =>
                        !i.IsParent &&
                        string.Equals(i.RepoPath, result.RepoPath, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(i.SubmodulePath, change.DisplayPath, StringComparison.OrdinalIgnoreCase));

                var snapshot = snapshots.FirstOrDefault(s =>
                    string.Equals(s.Path, result.RepoPath, StringComparison.OrdinalIgnoreCase));
                var url = item is { IsParent: true }
                    ? snapshot?.UpstreamUrl
                    : item?.TargetUrl ?? snapshot?.UpstreamUrl;
                var refs = await SafeRefsAsync(probe, url);
                var oldLabel = await VersionTextAsync(cache, url, refs, change.OldSha);
                var newLabel = await VersionTextAsync(cache, url, refs, change.NewSha);
                var target = item is { IsParent: true }
                    ? result.RepoName
                    : $"{result.RepoName}/{change.DisplayPath}";
                var operationDisplay = lockOperation
                    ? $"{target}: {oldLabel} 锁定到 {newLabel}"
                    : $"{target}: {oldLabel} -> {newLabel}";
                if (!seenDisplay.Add(operationDisplay))
                    continue;

                rows.Add(new BatchCommitResultRow
                {
                    Display = operationDisplay,
                    IsProblem = false,
                });
                operations++;
            }

            foreach (var commit in result.Commits)
            {
                var commitKey = $"{commit.ContainerPath}|{commit.Sha}|{commit.Subject}";
                if (!seenOperations.Add(commitKey))
                    continue;

                rows.Add(new BatchCommitResultRow
                {
                    Display = $"{result.RepoName}/{Path.GetFileName(commit.ContainerPath)}: 锁定提交 {Short(commit.Sha)}（{commit.Subject}）",
                    IsProblem = false,
                });
            }

            if (operations == 0 && result.Commits.Count == 0)
            {
                rows.Add(new BatchCommitResultRow { Display = $"{result.RepoName}: 无实际变更" });
            }
        }

        private async Task<string> DescribeAsync(
            BatchObjectCache cache, string url, IReadOnlyList<RemoteRef> refs, string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";

            var version = VersionName(refs, sha);
            var subject = await CommitSubjectAsync(cache, url, sha);
            return string.IsNullOrEmpty(subject)
                ? $"{version} ({Short(sha)})"
                : $"{version} ({Short(sha)} {subject})";
        }

        private async Task<string> CommitSubjectAsync(
            BatchObjectCache cache, string url, string sha)
        {
            if (string.IsNullOrWhiteSpace(url) || string.IsNullOrWhiteSpace(sha))
                return string.Empty;

            try
            {
                var dir = await cache.EnsureAsync(url, sha, CancellationToken.None);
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

        private async Task<string> VersionTextAsync(
            BatchObjectCache cache, string url, IReadOnlyList<RemoteRef> refs, string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";

            var version = VersionName(refs, sha);
            if (version != Short(sha))
                return version;

            var subject = await CommitSubjectAsync(cache, url, sha);
            return string.IsNullOrEmpty(subject)
                ? Short(sha)
                : $"{Short(sha)} ({subject})";
        }

        private BatchRequest BuildPublishRequest(
            IReadOnlyList<Models.BatchCandidateBatch> batches,
            IReadOnlyList<RepositorySnapshot> snapshots,
            IReadOnlyList<BatchPublishEditRow> editRows)
        {
            var request = new BatchRequest
            {
                Repositories = batches.SelectMany(b => b.Repositories)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
                CheckoutMode = BatchCheckoutMode.Checkout,
                NameMatch = BatchNameMatch.IgnoreCase,
                VersionMode = BatchVersionMode.ByName,
                PerTargetVersions = true,
                Operation = BatchOp.CheckoutRevisionAndLockRecursive,
            };

            foreach (var snapshot in snapshots)
            {
                var parent = editRows.FirstOrDefault(r => r.IsParent &&
                    string.Equals(r.RepoPath, snapshot.Path, StringComparison.OrdinalIgnoreCase));
                request.ParentRevisionByRepo[BatchRequest.Normalize(snapshot.Path)] =
                    string.IsNullOrWhiteSpace(parent?.Revision) ? snapshot.HeadSha : parent.Revision.Trim();
            }

            foreach (var batch in batches)
            {
                foreach (var item in batch.Items.Where(i => !i.IsParent && !string.IsNullOrEmpty(i.TargetSha)))
                {
                    request.SubmoduleNames.Add(item.SubmoduleName);
                }
            }

            foreach (var row in editRows.Where(r => !r.IsParent && !string.IsNullOrWhiteSpace(r.Revision)))
            {
                request.SubmoduleNames.Add(row.SubmoduleName);
                request.VersionByPath[BatchRequest.IdentityKey(row.RepoPath, row.SubmodulePath)] = row.Revision.Trim();
            }

            request.SubmoduleNames = [.. request.SubmoduleNames.Distinct(StringComparer.OrdinalIgnoreCase)];
            return request;
        }

        private async Task RefreshCommitRowsAsync(
            BatchPlan plan,
            IEnumerable<Models.BatchCandidateBatch> batches,
            IReadOnlyList<RepositorySnapshot> snapshots,
            ProcessBatchGitRunner runner,
            IBatchProbe probe,
            BatchObjectCache cache)
        {
            CommitRows.Clear();
            foreach (var container in plan.CommitContainers
                .OrderByDescending(c => DepthOf(c, batches.SelectMany(b => b.Repositories).ToList())))
            {
                var changed = plan.Items
                    .Where(i => string.Equals(BatchRequest.Normalize(i.ContainerPath), container,
                        StringComparison.OrdinalIgnoreCase) && i.ChangesGitlink)
                    .ToList();
                if (changed.Count == 0)
                    continue;

                var batch = batches.FirstOrDefault(b => b.Repositories.Contains(
                    container, StringComparer.OrdinalIgnoreCase));
                var changes = new List<string>();
                var seenChanges = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in changed)
                {
                    var changeKey = $"{item.SubmodulePath}|{item.CurrentSha}|{item.TargetSha}";
                    if (!seenChanges.Add(changeKey))
                        continue;

                    var refs = await SafeRefsAsync(probe, item.TargetUrl);
                    changes.Add($"{item.SubmodulePath}  " +
                                $"{await VersionTextAsync(cache, item.TargetUrl, refs, item.CurrentSha)} -> " +
                                $"{await VersionTextAsync(cache, item.TargetUrl, refs, item.TargetSha)}");
                }

                var displayName = ContainerDisplayName(container, batches);
                var isRootContainer = batches.Any(b => b.Repositories.Contains(
                    container, StringComparer.OrdinalIgnoreCase));
                var row = new BatchCommitItemRow
                {
                    BatchId = batch?.Id ?? string.Empty,
                    Key = container,
                    ContainerPath = container,
                    RemoteUrl = snapshots.FirstOrDefault(s => string.Equals(s.Path, container,
                          StringComparison.OrdinalIgnoreCase))?.UpstreamUrl ?? string.Empty,
                    Display = $"{ContainerDisplayName(container, batches)}: {string.Join("; ", changes)}",
                    Module = ContainerDisplayName(container, batches),
                    TagTargetDescription = isRootContainer
                        ? $"tag 将打在 {displayName} 锁定子模块后的父提交"
                        : $"tag 将打在 {displayName} 内部锁定提交",
                    CurrentVersion = string.Join("；", changed.Select(i => Short(i.CurrentSha))),
                    TargetVersion = string.Join("；", changed.Select(i => Short(i.TargetSha))),
                };
                if (CommitRows.Any(existing =>
                        string.Equals(existing.Display, row.Display, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (CommitRows.Any(existing =>
                        string.Equals(existing.BatchId, row.BatchId, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(existing.Key, row.Key, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                CommitRows.Add(row);
            }

            for (var i = 0; i < CommitRows.Count; i++)
                CommitRows[i].RowNumber = i + 1;

            foreach (var row in CommitRows)
                await row.RefreshTagCandidatesAsync(runner, probe);
        }

        private void AttachEditRowHandlers()
        {
            foreach (var row in EditRows)
                row.PropertyChanged += OnEditRowPropertyChanged;
        }

        private void DetachEditRowHandlers()
        {
            foreach (var row in EditRows)
                row.PropertyChanged -= OnEditRowPropertyChanged;
        }

        private void OnEditRowPropertyChanged(object sender, PropertyChangedEventArgs e)
        {
            if (sender is not BatchPublishEditRow row || e.PropertyName != nameof(row.Revision))
                return;

            _editedRevisions[EditKey(row.BatchId, row.RepoPath, row.SubmodulePath)] = row.Revision;
        }

        private static string EditKey(string batchId, string repoPath, string submodulePath)
        {
            return $"{BatchRequest.Normalize(batchId)}|{BatchRequest.Normalize(repoPath)}|{BatchRequest.Normalize(submodulePath)}";
        }

        private static string ContainerDisplayName(string container, IEnumerable<Models.BatchCandidateBatch> batches)
        {
            var normalized = BatchRequest.Normalize(container);
            foreach (var batch in batches)
            {
                foreach (var root in batch.Repositories.Select(BatchRequest.Normalize))
                {
                    if (string.Equals(normalized, root, StringComparison.OrdinalIgnoreCase))
                        return Path.GetFileName(root);

                    if (normalized.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                        return $"{Path.GetFileName(root)}/{normalized[(root.Length + 1)..]}";
                }
            }

            return Path.GetFileName(normalized);
        }

        private static IReadOnlyList<RemoteRef> FindRefs(
            IReadOnlyList<RepositorySnapshot> snapshots, BatchPlanItem item)
        {
            return snapshots.FirstOrDefault(s => string.Equals(s.Path, item.RepoPath,
                StringComparison.OrdinalIgnoreCase))?.LocalRefs ?? [];
        }

        private void ApplyUserSelection(BatchPlan plan, IReadOnlyList<BatchCommitItemRow> rows)
        {
            var selectedContainers = rows
                .Where(r => r.IsSelected)
                .Select(r => BatchRequest.Normalize(r.ContainerPath))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            foreach (var item in plan.Items)
            {
                if (item.Status == BatchItemStatus.Ready &&
                    !selectedContainers.Contains(BatchRequest.Normalize(item.ContainerPath)))
                {
                    item.Status = BatchItemStatus.NoChange;
                    item.Action = BatchItemAction.None;
                    item.Reason = "用户取消该变更";
                }
            }

            plan.Recount();
        }

        private static int DepthOf(string containerPath, IReadOnlyList<string> roots)
        {
            var normalized = BatchRequest.Normalize(containerPath);
            var best = 1;
            foreach (var root in roots)
            {
                var normRoot = BatchRequest.Normalize(root);
                if (string.Equals(normalized, normRoot, StringComparison.OrdinalIgnoreCase))
                    best = Math.Max(best, 1);
                else if (normalized.StartsWith(normRoot + "/", StringComparison.OrdinalIgnoreCase))
                    best = Math.Max(best, normalized[(normRoot.Length + 1)..].Count(c => c == '/') + 2);
            }

            return best;
        }

        private static async Task PushCreatedCommitsAsync(
            ProcessBatchGitRunner runner,
            BatchReport report,
            Models.BatchCandidateBatch batch,
            ObservableCollection<BatchCommitResultRow> results)
        {
            var pushed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var failed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var commit in report.PendingPush.OrderByDescending(c =>
                DepthOf(c.ContainerPath, batch.Repositories)))
            {
                var container = BatchRequest.Normalize(commit.ContainerPath);
                var blocked = failed.Any(f =>
                    container.StartsWith(f + "/", StringComparison.OrdinalIgnoreCase));
                if (blocked)
                {
                    results.Add(new BatchCommitResultRow
                    {
                        Display = $"{commit.ContainerPath}: 内层提交未成功推送，跳过外层推送",
                        IsProblem = true,
                    });
                    continue;
                }

                if (string.IsNullOrEmpty(commit.Branch) || commit.Branch == "(detached)")
                {
                    results.Add(new BatchCommitResultRow
                    {
                        Display = $"{commit.ContainerPath}: detached HEAD 提交不能直接推送",
                        IsProblem = true,
                    });
                    failed.Add(container);
                    continue;
                }

                var rs = await runner.RunAsync(
                    commit.ContainerPath,
                    $"push --no-verify origin {GitArgs.Q(commit.Branch)}",
                    CancellationToken.None);
                results.Add(new BatchCommitResultRow
                {
                    Display = rs.Ok
                        ? $"{commit.ContainerPath}: 已推送 {commit.Branch} {commit.Sha}"
                        : $"{commit.ContainerPath}: 推送失败 {rs.Error}",
                    IsProblem = !rs.Ok,
                });

                if (rs.Ok)
                    pushed.Add(container);
                else
                    failed.Add(container);
            }
        }

        private static async Task PushTagsAsync(
            ProcessBatchGitRunner runner,
            IReadOnlyList<BatchCommitItemRow> rows,
            IReadOnlyList<string> roots,
            ObservableCollection<BatchCommitResultRow> results)
        {
            foreach (var row in rows.OrderByDescending(r => DepthOf(r.ContainerPath, roots)))
            {
                if (string.IsNullOrWhiteSpace(row.Tag))
                    continue;

                var rs = await runner.RunAsync(
                    row.ContainerPath,
                    $"push --no-verify origin {GitArgs.Q(row.Tag)}",
                    CancellationToken.None);
                results.Add(new BatchCommitResultRow
                {
                    Display = rs.Ok
                        ? $"{row.ContainerPath}: 已推送 tag {row.Tag}"
                        : $"{row.ContainerPath}: 推送 tag 失败 {rs.Error}",
                    IsProblem = !rs.Ok,
                });
            }
        }

    }
}
