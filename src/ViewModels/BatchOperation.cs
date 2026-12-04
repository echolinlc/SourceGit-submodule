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

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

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

        public bool IsSelected
        {
            get => _isSelected;
            set => SetProperty(ref _isSelected, value);
        }

        /// <summary>Revision for this exact pair; empty falls back to the per-name value.</summary>
        public string Revision
        {
            get => _revision;
            set => SetProperty(ref _revision, value);
        }

        private bool _isSelected = true;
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
        public string Level { get; init; } = string.Empty;
        public string Current { get; init; } = string.Empty;
        public string Target { get; init; } = string.Empty;
        public string Action { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public string Reason { get; init; } = string.Empty;
        public bool IsProblem { get; init; }

        public string Display =>
            $"{Repo} · {Item}" +
            (string.IsNullOrEmpty(Level) || Level == "—" ? "" : $" (L{Level})") +
            $"  {Short(Current)} → {Short(Target)}  {StatusText}" +
            (string.IsNullOrEmpty(Reason) ? "" : $"  {Reason}");

        public string StatusText => Status switch
        {
            "Ready" => "将变更",
            "NoChange" => "无变化",
            "Unresolved" => "✗ 无法解析",
            "Skipped" => "跳过",
            _ => Status,
        };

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

        public bool IsByNameMode => !_perItemMode;

        public bool IsPerItemVisible => _perItemMode;

        public bool TargetSpecified
        {
            get => _targetSpecified;
            set
            {
                if (SetProperty(ref _targetSpecified, value))
                    OnPropertyChanged(nameof(IsRevisionInputVisible));
            }
        }

        public bool IsRevisionInputVisible => _targetSpecified;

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

        public BatchOperation(List<string> repositories)
        {
            Repositories = repositories ?? [];
            foreach (var path in Repositories)
                RepositoryRows.Add(new BatchRepoRow { Path = path, Name = Path.GetFileName(path) });
            ProgressDescription = "读取仓库…";
        }

        /// <summary>Reads every selected repository and aggregates the submodule names.</summary>
        public async Task LoadAsync()
        {
            if (_loaded || Repositories.Count == 0)
                return;

            InProgress = true;
            try
            {
                var (builder, _) = CreateTools();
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
                        });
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
                var (_, probe) = CreateTools();

                var request = BuildRequest();
                var plan = await BatchPlanner.PlanAsync(request, _snapshots, probe, _cache, CancellationToken.None);

                Preview.Clear();
                foreach (var item in plan.Items)
                {
                    Preview.Add(new BatchPreviewRow
                    {
                        Repo = item.RepoName,
                        Item = item.IsParent ? "（父自身）" : item.SubmodulePath,
                        Level = item.IsParent ? "—" : item.Depth.ToString(),
                        Current = item.CurrentSha,
                        Target = item.TargetSha,
                        Action = item.Action.ToString(),
                        Status = item.Status.ToString(),
                        Reason = item.Reason,
                        IsProblem = item.Status is BatchItemStatus.Unresolved or BatchItemStatus.Skipped,
                    });
                }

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
            if (_plan == null || !_plan.CanExecute)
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
                foreach (var target in targets)
                {
                    ProgressDescription = $"推送 {target.RepoName} …";

                    if (string.IsNullOrEmpty(target.Branch) || target.Branch == "(detached)")
                    {
                        Results.Add($"✗ {target.RepoName}: detached HEAD，请手动推送");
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

        private static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? "-" : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        private BatchRequest BuildRequest()
        {
            var request = new BatchRequest
            {
                Repositories = [.. Repositories],
                Operation = ToOperation(),
                CheckoutMode = Checkout ? BatchCheckoutMode.Checkout : BatchCheckoutMode.NoCheckout,
                NameMatch = BatchNameMatch.IgnoreCase,
                VersionMode = BatchVersionMode.ByName,
                ParentRevision = ParentRevision ?? string.Empty,
                TagAfterLock = TagAfterLock,
            };

            // Which names to operate on is independent of the revision mode, and applies
            // to "更新到最新" just as much as to "到指定版本".
            foreach (var name in Names.Where(n => n.IsSelected))
            {
                if (!request.SubmoduleNames.Contains(name.Name, StringComparer.OrdinalIgnoreCase))
                    request.SubmoduleNames.Add(name.Name);

                if (IsByNameMode && !string.IsNullOrWhiteSpace(name.Revision))
                    request.VersionByName[name.Name] = name.Revision.Trim();
            }

            // Per-pair revisions override the per-name ones (逐项指定).
            if (PerItemMode)
            {
                foreach (var item in Items.Where(i => i.IsSelected))
                {
                    if (!request.SubmoduleNames.Contains(item.SubmoduleName, StringComparer.OrdinalIgnoreCase))
                        request.SubmoduleNames.Add(item.SubmoduleName);

                    if (!string.IsNullOrWhiteSpace(item.Revision))
                        request.VersionByPath[BatchRequest.IdentityKey(item.RepoPath, item.SubmodulePath)] = item.Revision.Trim();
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
            return (TargetSpecified, Lock, Recursive) switch
            {
                (false, false, false) => BatchOp.UpdateLatest,
                (false, true, false) => BatchOp.UpdateLatestAndLock,
                (false, false, true) => BatchOp.UpdateLatestRecursive,
                (false, true, true) => BatchOp.UpdateLatestAndLockRecursive,
                (true, false, false) => BatchOp.CheckoutRevision,
                (true, true, false) => BatchOp.CheckoutRevisionAndLock,
                (true, false, true) => BatchOp.CheckoutRevisionRecursive,
                _ => BatchOp.CheckoutRevisionAndLockRecursive,
            };
        }

        private static string GitExecutable => Native.OS.GitExecutable;

        private ProcessBatchGitRunner CreateRunner()
        {
            return new ProcessBatchGitRunner(GitExecutable, Native.OS.CredentialHelper);
        }

        private (BatchSnapshotBuilder Builder, IBatchProbe Probe) CreateTools()
        {
            var runner = CreateRunner();
            _cache ??= new BatchObjectCache(runner, Path.Combine(Path.GetTempPath(), "SourceGitBatchCache"));
            _probe ??= new LsRemoteProbe(runner);
            return (new BatchSnapshotBuilder(runner, _cache), _probe);
        }

        private readonly List<RepositorySnapshot> _snapshots = [];
        private BatchObjectCache _cache;
        private LsRemoteProbe _probe;
        private BatchPlan _plan;
        private BatchReport _report;
        private bool _loaded;
        private bool _executed;
        private bool _targetSpecified;
        private bool _perItemMode;
        private bool _lock = true;
        private bool _recursive;
        private bool _checkout = true;
        private bool _tagAfterLock;
        private int _bumpIndex = 1;
        private string _parentRevision = string.Empty;
        private string _previewSummary = string.Empty;
        private string _resultSummary = string.Empty;
    }
}
