using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;

using SourceGit.Batch;

using BatchOp = SourceGit.Batch.BatchOperation;

namespace SourceGit.ViewModels
{
    /// <summary>One selectable .gitmodules name, unified across every repository containing it.</summary>
    public class BatchNameOption : ObservableObject
    {
        public string Name { get; init; } = string.Empty;

        /// <summary>Which repositories / depths it was found in, for display.</summary>
        public string Where { get; init; } = string.Empty;

        /// <summary>Shown inside the version box while nothing is chosen.</summary>
        public string Placeholder { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        /// <summary>
        /// Everything this target can be set to: 最新 first, then that remote's branches and
        /// tags. The selector stays editable, so a raw SHA can still be pasted.
        /// </summary>
        public System.Collections.ObjectModel.ObservableCollection<string> Choices
        {
            get => _choices;
            set
            {
                if (SetProperty(ref _choices, value))
                    OnPropertyChanged(nameof(HasChoices));
            }
        }

        public bool HasChoices => _choices != null;

        private System.Collections.ObjectModel.ObservableCollection<string> _choices;
        /// <summary>Revision used when the target is "到指定版本"; empty means latest.</summary>
        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private bool _isSelected = true;
        private string _revision = string.Empty;
    }

    /// <summary>One (repository, submodule) pair, used by the per-item version mode.</summary>
    public class BatchItemOption : ObservableObject
    {
        public string RepoName { get; init; } = string.Empty;

        public string RepoPath { get; init; } = string.Empty;

        public string SubmoduleName { get; init; } = string.Empty;

        public string SubmodulePath { get; init; } = string.Empty;

        public string Display => $"{RepoName} / {SubmodulePath}";

        /// <summary>Shown inside the version box while nothing is chosen.</summary>
        public string Placeholder { get; set; } = string.Empty;

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        /// <summary>
        /// Everything this target can be set to: 最新 first, then that remote's branches and
        /// tags. The selector stays editable, so a raw SHA can still be pasted.
        /// </summary>
        public System.Collections.ObjectModel.ObservableCollection<string> Choices
        {
            get => _choices;
            set
            {
                if (SetProperty(ref _choices, value))
                    OnPropertyChanged(nameof(HasChoices));
            }
        }

        public bool HasChoices => _choices != null;

        private System.Collections.ObjectModel.ObservableCollection<string> _choices;
        /// <summary>Revision for this exact pair; empty falls back to the per-name value.</summary>
        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private bool _isSelected = true;
        private string _revision = string.Empty;
    }

    /// <summary>One outermost repository, for the per-repository parent version mode.</summary>
    public class BatchParentOption : ObservableObject
    {
        public string RepoName { get; init; } = string.Empty;

        public string RepoPath { get; init; } = string.Empty;

        /// <summary>Shown inside the version box while nothing is chosen.</summary>
        public string Placeholder { get; set; } = string.Empty;

        public System.Collections.ObjectModel.ObservableCollection<string> Choices
        {
            get => _choices;
            set
            {
                if (SetProperty(ref _choices, value))
                    OnPropertyChanged(nameof(HasChoices));
            }
        }

        public bool HasChoices => _choices != null;

        /// <summary>Chosen version; empty means latest.</summary>
        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private System.Collections.ObjectModel.ObservableCollection<string> _choices;
        private string _revision = string.Empty;
    }
    /// <summary>A lock commit waiting for a manually confirmed push.</summary>
    public class BatchPendingPush : ObservableObject
    {
        public string ContainerPath { get; init; } = string.Empty;

        public string RepoName { get; init; } = string.Empty;

        public string Branch { get; init; } = string.Empty;

        public string Sha { get; init; } = string.Empty;

        public string Subject { get; init; } = string.Empty;

        /// <summary>Container nesting depth; deeper layers must be pushed first.</summary>
        public int Depth { get; init; }

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        public string Display =>
            $"{RepoName}  [{Branch}]  {Short(Sha)}  {Subject}" +
            (Depth > 1 ? $"   (第 {Depth} 层，需先推送内层)" : string.Empty);

        /// <summary>
        /// What the preview shows for a target: the version, never a raw SHA. A blank choice
        /// means "keep", and the sentinel means "the remote's latest commit".
        /// </summary>
        private static string VersionText(BatchPlanItem item)
        {
            var rev = item.TargetRev ?? string.Empty;

            if (item.IsParent)
            {
                if (rev.Length == 0)
                    return "最后 tag 版本";

                return rev == BatchRequest.LatestSentinel ? "最新提交" : rev;
            }

            if (rev.Length == 0)
                return "保持锁定版本";

            return rev == BatchRequest.LatestSentinel ? "最新提交" : rev;
        }

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        private bool _isSelected = true;
    }

    /// <summary>One selected repository, for display.</summary>
    public class BatchRepoRow
    {
        public string Path { get; init; } = string.Empty;

        public string Name { get; init; } = string.Empty;
    }

    /// <summary>One row of the analysis preview.</summary>
    public class BatchPreviewRow
    {
        public string Repo { get; init; } = string.Empty;
        public string Item { get; init; } = string.Empty;
        public string Source { get; init; } = string.Empty;
        public string Level { get; init; } = string.Empty;
        public string Current { get; init; } = string.Empty;

        /// <summary>The version name the current value maps to, when a tag or branch points at it.</summary>
        public string CurrentVersion { get; init; } = string.Empty;

        /// <summary>True when this row will actually change something.</summary>
        public bool IsChanged { get; init; }
        public string Target { get; init; } = string.Empty;
        public string Action { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string Reason { get; init; } = string.Empty;
        public bool IsProblem { get; init; }

        /// <summary>
        /// Reads as a decision, not as a diff of hashes:
        ///   变更：v1.0.0（父锁定值） → 最新提交（非锁定值，随远端变化）
        ///   不变更：v1.0.0（沿用父锁定值）
        /// </summary>
        public string Display
        {
            get
            {
                var current = string.IsNullOrEmpty(CurrentVersion) ? "未命名提交" : CurrentVersion;
                var target = string.IsNullOrEmpty(Target) ? "-" : Target;

                var head = IsChanged
                    ? $"变更：{current}（父锁定值） → {target}{TargetMark}"
                    : $"不变更：{current}{KeepMark}";

                var where = $"{Repo} · {Item}" +
                            (string.IsNullOrEmpty(Level) || Level == "—" ? "" : $" (L{Level})");

                var notes = new List<string>();
                if (!string.IsNullOrEmpty(Source))
                    notes.Add($"来源：{Source}");
                if (string.IsNullOrEmpty(CurrentVersion) && !string.IsNullOrEmpty(Current))
                    notes.Add("当前值无对应标签/分支");
                if (!string.IsNullOrEmpty(Reason) && Status != "Ready")
                    notes.Add(Reason);

                return notes.Count == 0
                    ? $"{head}    {where}"
                    : $"{head}    {where}    ({string.Join("；", notes)})";
            }
        }

        /// <summary>Whether the target is a pinned version or a moving one.</summary>
        private string TargetMark => Target switch
        {
            "" or null => "（未指定）",
            "最新提交" => "（非锁定值，随远端变化）",
            "保持锁定版本" => "（沿用父锁定值）",
            "最后 tag 版本" => "（父仓库最后 tag）",
            _ => "（锁定值）",
        };

        private string KeepMark => Target == "保持锁定版本" ? "（沿用父锁定值）" : "（无变化）";

        public string StatusText => Status switch
        {
            "Ready" => "将变更",
            "NoChange" => "无变化",
            "Unresolved" => "✗ 无法解析",
            "Skipped" => "跳过",
            _ => Status,
        };

        /// <summary>
        /// What the preview shows for a target: the version, never a raw SHA. A blank choice
        /// means "keep", and the sentinel means "the remote's latest commit".
        /// </summary>
        private static string VersionText(BatchPlanItem item)
        {
            var rev = item.TargetRev ?? string.Empty;

            if (item.IsParent)
            {
                if (rev.Length == 0)
                    return "最后 tag 版本";

                return rev == BatchRequest.LatestSentinel ? "最新提交" : rev;
            }

            if (rev.Length == 0)
                return "保持锁定版本";

            return rev == BatchRequest.LatestSentinel ? "最新提交" : rev;
        }

        private static string Short(string sha)
        {
            if (string.IsNullOrEmpty(sha))
                return "-";
            return sha.Length > 7 ? sha.Substring(0, 7) : sha;
        }
    }

    /// <summary>
    /// The batch-operation wizard.
    ///
    /// It is deliberately staged: the popup's primary action analyses first, executes
    /// second, and only then closes — so the user always sees the predicted outcome
    /// before anything is written.
    /// </summary>
    public class BatchOperation : Popup
    {
        public List<string> Repositories { get; }

        public ObservableCollection<BatchRepoRow> RepositoryRows { get; } = [];

        public ObservableCollection<BatchNameOption> Names { get; } = [];

        /// <summary>Every (repository, submodule) pair, for the per-item version mode.</summary>
        public ObservableCollection<BatchItemOption> Items { get; } = [];

        public ObservableCollection<BatchPreviewRow> Preview { get; } = [];

        public ObservableCollection<string> Results { get; } = [];

        /// <summary>Lock commits created by the last run, awaiting a human-confirmed push.</summary>
        public ObservableCollection<BatchPendingPush> PendingPushes { get; } = [];

        /// <summary>True: one revision per name (default). False: one revision per pair.</summary>
        public bool PerItemMode
        {
            get => _perItemMode;
            set
            {
                if (SetProperty(ref _perItemMode, value))
                {
                    OnPropertyChanged(nameof(IsByNameMode));
                    OnPropertyChanged(nameof(IsPerItemVisible));
                }
            }
        }

        public bool IsByNameMode
        {
            get => !_perItemMode;
            set
            {
                // Both radio buttons are clickable, so either one must be able to win.
                if (value && _perItemMode)
                    PerItemMode = false;
            }
        }

        public bool IsPerItemVisible => _perItemMode;

        /// <summary>
        /// Operate straight on the remotes instead of a local clone. The run builds the commits
        /// on the remote and pushes them, so a dry run and an explicit confirmation come first.
        /// </summary>
        public bool DirectRemote
        {
            get => _directRemote;
            set
            {
                if (SetProperty(ref _directRemote, value))
                    OnPropertyChanged(nameof(DirectHint));
            }
        }

        public string DirectHint => _directRemote
            ? "直连：在远端直接生成提交并推送。先出预演，确认后才推送；已推送的无法回滚。"
            : "克隆到工作区：在本地提交，人工确认后再推送，可回滚。";

        /// <summary>A direct dry run finished and its commits are waiting for confirmation.</summary>
        public bool HasDirectPending
        {
            get => _hasDirectPending;
            private set
            {
                if (SetProperty(ref _hasDirectPending, value))
                    OnPropertyChanged(nameof(DirectPendingSummary));
            }
        }

        public string DirectPendingSummary => _hasDirectPending
            ? "预演完成：确认后才会真正推送到远端，已推送的无法回滚。"
            : string.Empty;

        /// <summary>The commits a direct run would push, one per line.</summary>
        public ObservableCollection<string> DirectPendingRows { get; } = [];

        public bool TargetSpecified
        {
            get => _targetSpecified;
            set
            {
                if (SetProperty(ref _targetSpecified, value))
                {
                    OnPropertyChanged(nameof(IsRevisionInputVisible));
                    OnPropertyChanged(nameof(ParentNeedsRevision));
                    OnPropertyChanged(nameof(ParentHint));
                }
            }
        }

        public bool IsRevisionInputVisible => _targetSpecified;

        /// <summary>
        /// Whether the chosen operation actually uses the parent's revision. "更新到最新" only
        /// rewrites the recorded submodule links and leaves the parent on its own branch, so the
        /// parent selector is shown disabled with the reason, not removed.
        /// </summary>
        public bool ParentNeedsRevision => true;

        public string ParentHint => true
            ? "不填 = 停在它自己的最后 tag 版本（没有 tag 则保持不动）。"
            : "不填 = 停在它自己的最后 tag 版本（没有 tag 则保持不动）。";

        /// <summary>Every outermost repository, for the per-repository parent version mode.</summary>
        public ObservableCollection<BatchParentOption> ParentRows { get; } = [];

        /// <summary>Version choices shared by all parents when the value is set once.</summary>
        public ObservableCollection<string> ParentChoices
        {
            get => _parentChoices;
            set
            {
                if (SetProperty(ref _parentChoices, value))
                    OnPropertyChanged(nameof(HasParentChoices));
            }
        }

        public bool HasParentChoices => _parentChoices != null;

        /// <summary>Filter for the per-repository list, because it can get long.</summary>
        public string ItemFilter
        {
            get => _itemFilter;
            set
            {
                if (SetProperty(ref _itemFilter, value))
                    ApplyItemFilter();
            }
        }

        /// <summary>The per-repository rows the filter currently admits.</summary>
        public ObservableCollection<BatchItemOption> VisibleItems { get; } = [];

        public bool Lock
        {
            get => _lock;
            set => SetProperty(ref _lock, value);
        }

        public bool Recursive
        {
            get => _recursive;
            set => SetProperty(ref _recursive, value);
        }

        public bool Checkout
        {
            get => _checkout;
            set => SetProperty(ref _checkout, value);
        }

        public bool TagAfterLock
        {
            get => _tagAfterLock;
            set => SetProperty(ref _tagAfterLock, value);
        }

        public int BumpIndex
        {
            get => _bumpIndex;
            set => SetProperty(ref _bumpIndex, value);
        }

        public string ParentRevision
        {
            get => _parentRevision;
            set => SetProperty(ref _parentRevision, value);
        }

        /// <summary>
        /// Layers that will be re-locked, one line each. A deeper layer can only be moved by
        /// creating a commit INSIDE the submodule that contains it, and that commit is not a
        /// release of that submodule -- so it is called out rather than done quietly.
        /// </summary>
        public ObservableCollection<string> ReLockedLayers { get; } = [];

        public bool HasReLockedWarning => ReLockedLayers.Count > 0;

        public bool HasPreview => Preview.Count > 0;

        public string PreviewSummary
        {
            get => _previewSummary;
            private set => SetProperty(ref _previewSummary, value);
        }

        public bool HasRun => Results.Count > 0;

        public bool HasPendingPush => PendingPushes.Count > 0;

        public string ResultSummary
        {
            get => _resultSummary;
            private set => SetProperty(ref _resultSummary, value);
        }

        public BatchOperation(List<string> repositories, IEnumerable<string> preselectNames = null)
        {
            Repositories = repositories ?? [];
            _preselectNames = preselectNames?
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .ToList() ?? [];

            foreach (var path in Repositories)
                RepositoryRows.Add(new BatchRepoRow { Path = path, Name = Path.GetFileName(path) });
            ProgressDescription = "读取仓库…";

            // Set here rather than in LoadAsync: the shell lays the popup out before the
            // load finishes, and a width applied afterwards never reached it.
            PreferredWidth = 860;
        }

        /// <summary>Reads every selected repository and aggregates the submodule names.</summary>
        public BatchOperation() : this([])
        {
            // Set at construction so the shell sizes the popup on its first layout,
            // instead of resizing after the load finished.
            PreferredWidth = 860;
        }

        public async Task LoadAsync()
        {
            if (_loaded || Repositories.Count == 0)
                return;

            InProgress = true;
            try
            {
                var (builder, probe) = CreateTools();
                var byName = new Dictionary<string, (int Repos, HashSet<string> Where)>(StringComparer.OrdinalIgnoreCase);

                foreach (var path in Repositories)
                {
                    ProgressDescription = $"读取 {Path.GetFileName(path)} …";

                    RepositorySnapshot snapshot;
                    try
                    {
                        snapshot = await builder.BuildAsync(path, true, CancellationToken.None);
                    }
                    catch (Exception e)
                    {
                        Results.Add($"✗ {Path.GetFileName(path)}: {e.Message}");
                        continue;
                    }

                    _snapshots.Add(snapshot);

                    foreach (var sub in snapshot.Submodules)
                    {
                        if (!byName.TryGetValue(sub.Name, out var entry))
                        {
                            entry = (0, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                            byName[sub.Name] = entry;
                        }

                        entry.Where.Add($"{snapshot.Name}/{sub.Path}");
                        entry.Repos++;
                        byName[sub.Name] = entry;
                    }
                }

                foreach (var kv in byName.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    Names.Add(new BatchNameOption
                    {
                        Name = kv.Key,
                        Where = string.Join(", ", kv.Value.Where.Take(4)) +
                                (kv.Value.Where.Count > 4 ? $" +{kv.Value.Where.Count - 4}" : string.Empty),
                        IsSelected = _preselectNames.Count == 0 || _preselectNames.Any(n =>
                            string.Equals(n, kv.Key, StringComparison.OrdinalIgnoreCase)),
                        Placeholder = SubmodulePlaceholder,
                    });
                }

                foreach (var snapshot in _snapshots)
                {
                    foreach (var sub in snapshot.Submodules)
                    {
                        Items.Add(new BatchItemOption
                        {
                            RepoName = snapshot.Name,
                            RepoPath = snapshot.Path,
                            SubmoduleName = sub.Name,
                            SubmodulePath = sub.Path,
                            Placeholder = SubmodulePlaceholder,
                        });
                    }
                }

                foreach (var snapshot in _snapshots)
                {
                    ParentRows.Add(new BatchParentOption
                    {
                        RepoName = snapshot.Name,
                        RepoPath = snapshot.Path,
                        Placeholder = ParentPlaceholder,
                    });
                }

                ApplyItemFilter();

                // Fill every version selector from that target's OWN remote, so the values are
                // picked from real branches and tags instead of being typed by hand.
                ProgressDescription = "读取各目标的版本列表 …";
                foreach (var snapshot in _snapshots)
                {
                    var parentRaw = await SafeRefsAsync(probe, ResolveRemoteUrl(snapshot.UpstreamUrl, snapshot.UpstreamUrl));
                    _refsByItem[BatchRequest.IdentityKey(snapshot.Path, string.Empty)] = parentRaw;
                    var parentRefs = BuildChoices(parentRaw);
                    ParentChoices ??= parentRefs;

                    foreach (var row in ParentRows)
                    {
                        if (string.Equals(row.RepoPath, snapshot.Path, StringComparison.OrdinalIgnoreCase))
                            row.Choices = parentRefs;
                    }

                    foreach (var sub in snapshot.Submodules)
                    {
                        var subRefs = await SafeRefsAsync(probe, ResolveRemoteUrl(sub.Url, snapshot.UpstreamUrl));
                        _refsByItem[BatchRequest.IdentityKey(snapshot.Path, sub.Path)] = subRefs;
                        var itemChoices = BuildChoices(subRefs);
                        var nameChoices = BuildChoices(subRefs, includeFollowParent: true);

                        foreach (var item in Items)
                        {
                            if (string.Equals(item.RepoPath, snapshot.Path, StringComparison.OrdinalIgnoreCase) &&
                                string.Equals(item.SubmodulePath, sub.Path, StringComparison.OrdinalIgnoreCase))
                                item.Choices = itemChoices;
                        }

                        foreach (var name in Names)
                        {
                            if (string.Equals(name.Name, sub.Name, StringComparison.OrdinalIgnoreCase) &&
                                (name.Choices == null || name.Choices.Count <= 1))
                                name.Choices = nameChoices;
                        }
                    }
                }

                _loaded = true;
                ProgressDescription = Names.Count > 0
                    ? $"发现 {Names.Count} 个子模块名称"
                    : "未发现子模块";
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>Builds the plan and fills the preview. Never touches a repository.</summary>
        public async Task AnalyzeAsync()
        {
            if (!_loaded)
                await LoadAsync();

            InProgress = true;
            try
            {
                ProgressDescription = "分析中…";
                var request = BuildRequest();
                var (_, probe) = CreateTools();

                var plan = await BatchPlanner.PlanAsync(request, _snapshots, probe, _cache, CancellationToken.None);

                Preview.Clear();
                foreach (var item in plan.Items)
                {
                    Preview.Add(new BatchPreviewRow
                    {
                        Repo = item.RepoName,
                        Item = item.IsParent ? "（父自身）" : item.SubmodulePath,
                        Source = item.IsParent
                            ? "父仓库目标"
                            : (IsByNameMode ? "按名称统一" : "逐仓库指定"),
                        Level = item.IsParent ? "—" : item.Depth.ToString(),
                        Current = item.CurrentSha,
                        CurrentVersion = VersionNameFor(BatchRequest.IdentityKey(item.RepoPath, item.SubmodulePath), item.CurrentSha),
                        IsChanged = item.Status == BatchItemStatus.Ready,
                        Target = VersionText(item),
                        Action = item.Action.ToString(),
                        Status = item.Status.ToString(),
                        Reason = item.Reason,
                        IsProblem = item.Status is BatchItemStatus.Unresolved or BatchItemStatus.Skipped,
                    });
                }

                ReLockedLayers.Clear();
                foreach (var item in plan.Items)
                {
                    if (item.Status != BatchItemStatus.Ready || item.Depth < 2)
                        continue;

                    ReLockedLayers.Add($"{item.SubmodulePath}   {VersionText(item)}");
                }

                OnPropertyChanged(nameof(HasReLockedWarning));

                foreach (var tagPlan in plan.TagPlans)
                {
                    var chosen = tagPlan.ResolvedTag;
                    Preview.Add(new BatchPreviewRow
                    {
                        Repo = tagPlan.RepoName,
                        Item = "tag",
                        Level = "—",
                        Current = tagPlan.CurrentTag,
                        Target = chosen,
                        Action = "Tag",
                        Status = tagPlan.Selected == null || tagPlan.HasConflict
                            ? BatchItemStatus.Unresolved.ToString()
                            : BatchItemStatus.Ready.ToString(),
                        Reason = tagPlan.Selected == null
                            ? "未选择版本级别"
                            : (tagPlan.HasConflict ? "候选 tag 已存在" : string.Empty),
                        IsProblem = tagPlan.Selected == null || tagPlan.HasConflict,
                    });
                }

                _plan = plan;
                _previewRequest = request;
                OnPropertyChanged(nameof(HasPreview));
                PreviewSummary = plan.Summary() + (plan.CanExecute ? "  ·  可执行" : "  ·  ✗ 被阻止");
                ProgressDescription = plan.CanExecute ? "预览已生成，确认后执行" : "存在无法解析项，已阻止执行";
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>Executes the analysed plan, isolating failures per repository.</summary>
        public async Task ExecuteAsync()
        {
            if (_directRemote)
            {
                await ExecuteDirectAsync(false);
                return;
            }

            if (_plan == null || !_plan.CanExecute || !LocalRequestMatchesPreview())
            {
                await AnalyzeAsync();
                if (_plan == null || !_plan.CanExecute)
                    return;
            }

            InProgress = true;
            try
            {
                ProgressDescription = "执行中…";
                var progress = new Progress<BatchProgress>(p => ProgressDescription = $"[{p.PhaseName}] {p.Detail}");

                var request = BuildRequest();
                var report = await new BatchExecutor(CreateRunner()).ExecuteAsync(_plan, request, progress, CancellationToken.None);

                Results.Clear();
                Results.Add(report.Summary());
                foreach (var r in report.Results)
                {
                    var mark = r.Status switch
                    {
                        BatchRepoStatus.Success => "✓",
                        BatchRepoStatus.Skipped => "○",
                        BatchRepoStatus.RolledBack => "↩",
                        _ => "✗",
                    };

                    var line = $"{mark} {r.RepoName}: {r.Status}";
                    if (r.Commits.Count > 0)
                        line += $"  ({r.Commits.Count} 个提交待推送)";
                    if (r.Tags.Count > 0)
                        line += $"  tag: {string.Join(", ", r.Tags)}";
                    if (r.RolledBack)
                        line += "  已回滚";
                    if (!string.IsNullOrEmpty(r.Message) && r.Status != BatchRepoStatus.Success)
                        line += $"  {r.Message}";
                    Results.Add(line);
                }

                foreach (var failure in report.VerifyFailures)
                    Results.Add($"⚠ 验证不一致 {failure.DisplayPath}: 期望 {failure.Expected} 实际 {failure.Actual}");

                _report = report;
                _executed = true;

                // Deeper layers are pushed first: an outer gitlink must never be published
                // before the commit it references exists on the inner remote.
                var pending = report.PendingPush
                    .Select(c => new BatchPendingPush
                    {
                        ContainerPath = c.ContainerPath,
                        RepoName = Path.GetFileName(c.ContainerPath),
                        Branch = c.Branch,
                        Sha = c.Sha,
                        Subject = c.Subject,
                        Depth = DepthOf(c.ContainerPath),
                    })
                    .OrderByDescending(p => p.Depth)
                    .ToList();

                PendingPushes.Clear();
                foreach (var p in pending)
                    PendingPushes.Add(p);

                OnPropertyChanged(nameof(HasRun));
                OnPropertyChanged(nameof(HasPendingPush));
                ResultSummary = report.Summary();
                ProgressDescription = "执行完成。提交未推送，点击确定关闭。";
            }
            finally
            {
                InProgress = false;
            }
        }

        public override async Task<bool> Sure()
        {
            if (_executed)
                return true;

            // First press analyses, second press executes; the popup stays open so the
            // outcome is always visible.
            if (_plan == null || !_plan.CanExecute)
            {
                await AnalyzeAsync();
                return false;
            }

            await ExecuteAsync();
            return false;
        }

        /// <summary>
        /// Pushes the lock commits the user ticked. Never runs automatically — this is the
        /// human confirmation step after an automatic commit.
        /// </summary>
        public async Task PushSelectedAsync()
        {
            var targets = PendingPushes.Where(p => p.IsSelected).ToList();
            if (targets.Count == 0)
                return;

            InProgress = true;
            try
            {
                var git = CreateRunner();
                // Tags the run created are as much a result as the commits are. Pushing only
                // the branch left them on this machine alone, which reads as "tagged" while
                // nobody else can see the tag at all.
                var tagsByRepo = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
                if (_report != null)
                {
                    foreach (var r in _report.Results)
                    {
                        if (r.Tags.Count > 0)
                            tagsByRepo[Batch.BatchRequest.Normalize(r.RepoPath)] = r.Tags;
                    }
                }

                foreach (var target in targets)
                {
                    ProgressDescription = $"推送 {target.RepoName} …";
                    if (string.IsNullOrEmpty(target.Branch) || target.Branch == "(detached)")
                    {
                        // A lock commit made INSIDE a submodule sits on a detached HEAD, because
                        // the run had to move that submodule to a specific revision first. It
                        // still has to reach a ref on its own remote: the parent records this
                        // commit as the submodule gitlink, and a gitlink pointing at a commit
                        // nobody else can fetch breaks every clone of the parent.
                        var published = "refs/heads/sourcegit-batch-lock";
                        var prs = await git.RunAsync(
                            target.ContainerPath,
                            $"push --no-verify --force origin HEAD:{published}",
                            CancellationToken.None);

                        if (prs.Ok)
                        {
                            Results.Add($"↑ 已推送 {target.RepoName} 内层提交到 {published} {Short(target.Sha)}");
                            target.IsSelected = false;
                        }
                        else
                        {
                            Results.Add($"✗ 内层提交推送失败 {target.RepoName}: {prs.Error}");
                        }

                        continue;
                    }

                    var rs = await git.RunAsync(
                        target.ContainerPath,
                        $"push --no-verify origin {GitArgs.Q(target.Branch)}",
                        CancellationToken.None);

                    if (rs.Ok)
                    {
                        Results.Add($"↑ 已推送 {target.RepoName} [{target.Branch}] {Short(target.Sha)}");
                        target.IsSelected = false;

                        var key = Batch.BatchRequest.Normalize(target.ContainerPath);
                        if (tagsByRepo.TryGetValue(key, out var tags))
                        {
                            foreach (var tag in tags)
                            {
                                var trs = await git.RunAsync(
                                    target.ContainerPath,
                                    $"push --no-verify origin {GitArgs.Q(tag)}",
                                    CancellationToken.None);

                                Results.Add(trs.Ok ? $"↑ 已推送 tag {tag}" : $"✗ tag 推送失败 {tag}: {trs.Error}");
                            }

                            tagsByRepo.Remove(key);
                        }
                    }
                    else
                    {
                        Results.Add($"✗ 推送失败 {target.RepoName}: {rs.Error}");
                    }
                }

                for (var i = PendingPushes.Count - 1; i >= 0; i--)
                {
                    if (!PendingPushes[i].IsSelected)
                        PendingPushes.RemoveAt(i);
                }

                OnPropertyChanged(nameof(HasPendingPush));
                ProgressDescription = "推送完成";
            }
            finally
            {
                InProgress = false;
            }
        }

        /// <summary>Nesting depth of a container: 1 for a top-level repository, 2 for a nested one.</summary>
        private int DepthOf(string containerPath)
        {
            var norm = BatchRequest.Normalize(containerPath);
            foreach (var repo in Repositories)
            {
                var root = BatchRequest.Normalize(repo);
                if (string.Equals(norm, root, StringComparison.OrdinalIgnoreCase))
                    return 1;

                if (norm.StartsWith(root + "/", StringComparison.OrdinalIgnoreCase))
                    return norm.Substring(root.Length + 1).Count(c => c == '/') + 2;
            }

            return 1;
        }

        /// <summary>
        /// What the preview shows for a target: the version, never a raw SHA. A blank choice
        /// means "keep", and the sentinel means "the remote's latest commit".
        /// </summary>
        private static string VersionText(BatchPlanItem item)
        {
            var rev = item.TargetRev ?? string.Empty;

            if (item.IsParent)
            {
                if (rev.Length == 0)
                    return "最后 tag 版本";

                return rev == BatchRequest.LatestSentinel ? "最新提交" : rev;
            }

            if (rev.Length == 0)
                return "保持锁定版本";

            return rev == BatchRequest.LatestSentinel ? "最新提交" : rev;
        }

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        /// <summary>Rebuilds the filtered per-repository rows.</summary>
        private void ApplyItemFilter()
        {
            VisibleItems.Clear();
            foreach (var item in Items)
            {
                if (string.IsNullOrWhiteSpace(_itemFilter) ||
                    item.Display.Contains(_itemFilter, StringComparison.OrdinalIgnoreCase))
                {
                    VisibleItems.Add(item);
                }
            }
        }

        /// <summary>The first entry of every version selector: it means "the remote's branch".</summary>
        public const string LatestLabel = "最新（拉取最新提交）";

        /// <summary>The first entry in by-name mode: every same-name submodule keeps its parent lock.</summary>
        public const string FollowParentLabel = "跟随父级锁定值";

        /// <summary>
        /// Shown INSIDE the version box while nothing is chosen — not an entry in the list.
        /// Leaving a submodule blank keeps the value locked by the parent's chosen version.
        /// </summary>
        public string SubmodulePlaceholder => "不填 = 父仓库所选版本锁定值";

        /// <summary>Shown inside the parent's box while nothing is chosen: it stops at its last tag.</summary>
        public string ParentPlaceholder => "不填 = 最后 tag 版本";

        private const string BranchPrefix = "分支：";
        private const string TagPrefix = "标签：";

        /// <summary>Turns a selector entry back into something the planner understands.</summary>
        private static string MapChoice(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return string.Empty;

            var value = text.Trim();
            if (value.StartsWith("不填", StringComparison.Ordinal))
                return string.Empty;      // 不填：不作为版本下发，交给默认规则
            if (value == FollowParentLabel)
                return string.Empty;
            if (value == LatestLabel)
                return BatchRequest.LatestSentinel;
            if (value.StartsWith(BranchPrefix, StringComparison.Ordinal))
                return value.Substring(BranchPrefix.Length).Trim();
            if (value.StartsWith(TagPrefix, StringComparison.Ordinal))
                return value.Substring(TagPrefix.Length).Trim();

            // A hand-typed ref or SHA is passed through untouched.
            return value;
        }

        /// <summary>Builds a selector's entries from a remote's refs.</summary>
        private static ObservableCollection<string> BuildChoices(IReadOnlyList<Batch.RemoteRef> refs, bool includeFollowParent = false)
        {
            var list = new ObservableCollection<string>();
            if (includeFollowParent)
                list.Add(FollowParentLabel);
            list.Add(LatestLabel);
            if (refs == null)
                return list;

            var branches = new List<string>();
            var tags = new List<string>();

            foreach (var r in refs)
            {
                if (r.Name.EndsWith("^{}", StringComparison.Ordinal))
                    continue;
                if (r.IsHead)
                    branches.Add(r.ShortName);
                else if (r.IsTag)
                    tags.Add(r.ShortName);
            }

            branches.Sort(StringComparer.OrdinalIgnoreCase);
            tags.Sort((a, b) => string.Compare(b, a, StringComparison.OrdinalIgnoreCase));

            foreach (var b in branches)
                list.Add(BranchPrefix + b);
            foreach (var t in tags)
                list.Add(TagPrefix + t);

            return list;
        }

        /// <summary>
        /// <summary>
        /// Resolves a `.gitmodules` URL the way git does. `../child-b.git` is relative to
        /// the repository own origin, NOT to whatever directory the process happens to sit
        /// in. Probing it unresolved returned nothing, so the version dropdown offered no
        /// branches and no tags -- only 最新 -- for every submodule of a project that
        /// uses relative URLs.
        /// </summary>
        private static string ResolveRemoteUrl(string url, string origin)
        {
            if (string.IsNullOrEmpty(url))
                return string.Empty;

            if (!url.StartsWith("./", StringComparison.Ordinal) && !url.StartsWith("../", StringComparison.Ordinal))
                return url;

            if (string.IsNullOrEmpty(origin))
                return string.Empty;

            var cut = origin.LastIndexOf('/');
            if (cut <= 0)
                return string.Empty;

            var dir = origin.Substring(0, cut);
            foreach (var part in url.Split('/'))
            {
                if (part.Length == 0 || part == ".")
                    continue;

                if (part == "..")
                {
                    var at = dir.LastIndexOf('/');
                    if (at <= 0)
                        return string.Empty;

                    dir = dir.Substring(0, at);
                }
                else
                {
                    dir = $"{dir}/{part}";
                }
            }

            return dir;
        }

        private static async Task<IReadOnlyList<Batch.RemoteRef>> SafeRefsAsync(Batch.IBatchProbe probe, string url)
        {
            if (probe == null || string.IsNullOrWhiteSpace(url))
                return [];

            try
            {
                return await probe.ListRemoteRefsAsync(url, CancellationToken.None);
            }
            catch (Exception)
            {
                return [];
            }
        }
        private BatchRequest BuildRequest()
        {
            var request = new BatchRequest
            {
                Repositories = [.. Repositories],
                Operation = ToOperation(),
                CheckoutMode = Checkout ? BatchCheckoutMode.Checkout : BatchCheckoutMode.NoCheckout,
                NameMatch = BatchNameMatch.IgnoreCase,
                VersionMode = BatchVersionMode.ByName,
                ParentRevision = MapChoice(ParentRevision),
                PerTargetVersions = true,
                TagAfterLock = TagAfterLock,
            };

            // Which names to operate on is independent of the revision mode, and applies
            // to "更新到最新" just as much as to "到指定版本".
            foreach (var name in Names.Where(n => n.IsSelected))
            {
                if (!request.SubmoduleNames.Contains(name.Name, StringComparer.OrdinalIgnoreCase))
                    request.SubmoduleNames.Add(name.Name);

                // 不填不下发：内核会把该目标当作"沿用以父仓库所选版本锁定的值"。
                var mapped = MapChoice(name.Revision);
                if (IsByNameMode && mapped.Length > 0)
                    request.VersionByName[name.Name] = mapped;
            }

            // Per-pair revisions override the per-name ones (逐项指定).
            if (PerItemMode)
            {
                foreach (var item in Items.Where(i => i.IsSelected))
                {
                    if (!request.SubmoduleNames.Contains(item.SubmoduleName, StringComparer.OrdinalIgnoreCase))
                        request.SubmoduleNames.Add(item.SubmoduleName);

                    var parentMapped = MapChoice(ParentRows.FirstOrDefault(r =>
                        string.Equals(r.RepoPath, item.RepoPath, StringComparison.OrdinalIgnoreCase))?.Revision);
                    if (!string.IsNullOrEmpty(parentMapped))
                        request.ParentRevisionByRepo[BatchRequest.Normalize(item.RepoPath)] = parentMapped;

                    var mappedItem = MapChoice(item.Revision);
                    if (mappedItem.Length > 0)
                        request.VersionByPath[BatchRequest.IdentityKey(item.RepoPath, item.SubmodulePath)] = mappedItem;
                }
            }

            if (TagAfterLock)
            {
                var bump = BumpIndex switch
                {
                    2 => VersionBump.Major,
                    1 => VersionBump.Minor,
                    _ => VersionBump.Patch,
                };

                foreach (var path in Repositories)
                    request.TagBumpByRepo[BatchRequest.Normalize(path)] = bump;
            }

            return request;
        }

        private BatchOp ToOperation()
        {
            return BatchOperationFactory.From(TargetSpecified, Lock, Recursive);
        }

        private static string GitExecutable => Native.OS.GitExecutable;

        private ProcessBatchGitRunner CreateRunner()
        {
            return new ProcessBatchGitRunner(GitExecutable, Native.OS.CredentialHelper);
        }

        /// <summary>Pushes the commits a direct dry run produced.</summary>
        public async Task ConfirmDirectPushAsync()
        {
            if (!RequestMatchesPreview(_directPreviewRequest))
            {
                Results.Add("设置已变更，先重新预演；确认界面里的版本就是将要推送的版本。");
                await ExecuteDirectAsync(false);
                return;
            }

            await ExecuteDirectAsync(true);
        }

        /// <summary>
        /// The direct (no-clone) path: snapshots are built from each remote's URL, the plan is
        /// made against them, and the commits are built on the remote. A dry run reports what
        /// would be pushed; only a confirmation actually pushes.
        /// </summary>
        private async Task ExecuteDirectAsync(bool push)
        {
            InProgress = true;
            try
            {
                var runner = CreateRunner();
                var (_, probe) = CreateTools();

                var builder = new BatchDirectSnapshotBuilder(runner, _cache, probe);
                var snapshots = new List<RepositorySnapshot>();

                foreach (var local in Repositories)
                {
                    var known = _snapshots.Find(s =>
                        string.Equals(s.Path, Batch.BatchRequest.Normalize(local), StringComparison.OrdinalIgnoreCase));

                    var url = known?.UpstreamUrl ?? string.Empty;
                    if (string.IsNullOrEmpty(url))
                        continue;

                    ProgressDescription = $"连接 {url} …";
                    var snap = await builder.BuildAsync(url, known.UpstreamBranch, Recursive, CancellationToken.None);
                    if (snap != null)
                        snapshots.Add(snap);
                }

                if (snapshots.Count == 0)
                {
                    Results.Add("✗ 没有可用于直连的远端地址");
                    return;
                }

                var request = BuildRequest();
                var directPreviewRequest = BuildRequest();
                request.Repositories = [.. snapshots.ConvertAll(s => s.Path)];
                _previewRequest = request;
                _directPreviewRequest = directPreviewRequest;

                var plan = await BatchPlanner.PlanAsync(request, snapshots, probe, _cache, CancellationToken.None);
                if (!plan.CanExecute)
                {
                    Results.Add($"✗ {plan.Summary()}");
                    return;
                }

                ProgressDescription = push ? "直连推送中…" : "直连预演中…";
                var outcome = await new BatchDirectExecutor(runner, _cache, probe).ExecuteAsync(
                    request, plan, snapshots,
                    new BatchDirectOptions { DryRun = !push }, CancellationToken.None);

                Results.Clear();
                Results.Add(push
                    ? $"直连推送：{outcome.PushedCount} 个远端已更新"
                    : $"直连预演：将推送 {outcome.Commits.Count(c => c.Ok)} 个远端");

                foreach (var c in outcome.Commits)
                {
                    if (c.Ok)
                        Results.Add($"· {c.Url}  {ShortSha(c.BaseSha)} → {ShortSha(c.NewSha)}  {string.Join(", ", c.Updated)}  {(push ? "已推送" : "待确认")}");
                    else
                        Results.Add($"✗ {c.Url}: {c.Error}");
                }

                DirectPendingRows.Clear();

                if (!push)
                {
                    foreach (var c in outcome.Commits)
                    {
                        if (c.Ok)
                            DirectPendingRows.Add($"{c.Url}  →  {c.NewSha}");
                    }

                    HasDirectPending = outcome.Commits.Exists(c => c.Ok);
                    Results.Add(HasDirectPending
                        ? "以上为预演结果，尚未推送任何远端。点「确认推送」才会真正推送。"
                        : "预演没有产生需要推送的提交。");
                }
                else
                {
                    HasDirectPending = false;
                    Results.Add(outcome.Ok
                        ? "直连推送完成。"
                        : $"直连推送有 {outcome.Failures.Count} 个失败。");
                }

                _executed = true;
            }
            catch (Exception e)
            {
                Results.Add($"✗ 直连执行失败：{e.Message}");
            }
            finally
            {
                InProgress = false;
            }
        }

        private static string ShortSha(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        /// <summary>
        /// A preview only authorises the request it was made from. This closes the gap
        /// where settings are changed after the preview but before confirm/execute.
        /// </summary>
        private bool RequestMatchesPreview(BatchRequest expected)
        {
            if (expected == null)
                return false;

            var current = BuildRequest();
            return SameRepositories(expected.Repositories, current.Repositories) &&
                   SameNames(expected.SubmoduleNames, current.SubmoduleNames) &&
                   expected.Operation == current.Operation &&
                   expected.CheckoutMode == current.CheckoutMode &&
                   expected.VersionMode == current.VersionMode &&
                   expected.ParentRevision == current.ParentRevision &&
                   expected.TagAfterLock == current.TagAfterLock &&
                   SameStringMap(expected.VersionByName, current.VersionByName) &&
                   SameStringMap(expected.VersionByPath, current.VersionByPath) &&
                   SameStringMap(expected.ParentRevisionByRepo, current.ParentRevisionByRepo) &&
                   SameBumpMap(expected.TagBumpByRepo, current.TagBumpByRepo);
        }

        private bool LocalRequestMatchesPreview() => RequestMatchesPreview(_previewRequest);

        private static bool SameRepositories(List<string> a, List<string> b)
        {
            return a.Count == b.Count && a.Zip(b, (x, y) => string.Equals(
                BatchRequest.Normalize(x), BatchRequest.Normalize(y), StringComparison.OrdinalIgnoreCase)).All(v => v);
        }

        private static bool SameNames(IReadOnlyList<string> a, IReadOnlyList<string> b)
        {
            return a.Count == b.Count && a.Zip(b, (x, y) => string.Equals(
                x, y, StringComparison.OrdinalIgnoreCase)).All(v => v);
        }

        private static bool SameStringMap(Dictionary<string, string> a, Dictionary<string, string> b)
        {
            if (a.Count != b.Count)
                return false;

            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var value) ||
                    !string.Equals(kv.Value, value, StringComparison.Ordinal))
                    return false;
            }

            return true;
        }

        private static bool SameBumpMap(Dictionary<string, VersionBump> a, Dictionary<string, VersionBump> b)
        {
            if (a.Count != b.Count)
                return false;

            foreach (var kv in a)
            {
                if (!b.TryGetValue(kv.Key, out var value) || kv.Value != value)
                    return false;
            }

            return true;
        }

        private (BatchSnapshotBuilder Builder, IBatchProbe Probe) CreateTools()
        {
            var runner = CreateRunner();
            _cache ??= new BatchObjectCache(runner, Path.Combine(Path.GetTempPath(), "SourceGitBatchCache"));
            _probe ??= new LsRemoteProbe(runner);
            return (new BatchSnapshotBuilder(runner, _cache), _probe);
        }

        /// <summary>Refs of each submodule's own remote, kept for name lookups in the preview.</summary>
        private readonly Dictionary<string, IReadOnlyList<Batch.RemoteRef>> _refsByItem = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// The tag or branch name a recorded value corresponds to, or "" when nothing points at
        /// it. Tags win over branches: a tag is the more meaningful version name.
        /// </summary>
        private string VersionNameFor(string key, string sha)
        {
            if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(sha))
                return string.Empty;

            if (!_refsByItem.TryGetValue(key, out var refs) || refs == null)
                return string.Empty;

            string branch = null;
            foreach (var r in refs)
            {
                if (!string.Equals(r.Sha, sha, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (r.Name.EndsWith("^{}", StringComparison.Ordinal))
                    continue;

                if (r.IsTag)
                    return r.ShortName;

                branch ??= r.ShortName;
            }

            return branch ?? string.Empty;
        }

        private readonly List<RepositorySnapshot> _snapshots = [];
        private readonly List<string> _preselectNames = [];
        private BatchObjectCache _cache;
        private LsRemoteProbe _probe;
        private BatchPlan _plan;
        private BatchRequest _previewRequest;
        private BatchRequest _directPreviewRequest;
        private BatchReport _report;
        private bool _loaded;
        private bool _executed;
        private bool _targetSpecified;
        private bool _perItemMode;
        private bool _directRemote;
        private bool _hasDirectPending;
        private ObservableCollection<string> _parentChoices;
        private string _itemFilter = string.Empty;
        private bool _lock;
        private bool _recursive;
        private bool _checkout = true;
        private bool _tagAfterLock;
        private int _bumpIndex = 1;
        private string _parentRevision = string.Empty;
        private string _previewSummary = string.Empty;
        private string _resultSummary = string.Empty;
    }
}
