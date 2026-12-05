using System;
using System.Collections.Generic;
using System.Linq;

namespace SourceGit.Batch
{
    /// <summary>
    /// One row of the analysis preview. Purely declarative: computing a plan never
    /// touches a repository.
    /// </summary>
    public sealed class BatchPlanItem
    {
        public string RepoPath { get; set; } = string.Empty;

        public string RepoName { get; set; } = string.Empty;

        public BatchItemKind Kind { get; set; } = BatchItemKind.Submodule;

        /// <summary>.gitmodules name; empty for parent items.</summary>
        public string SubmoduleName { get; set; } = string.Empty;

        /// <summary>Path relative to the top-level repository; empty for parent items.</summary>
        public string SubmodulePath { get; set; } = string.Empty;

        /// <summary>Ancestor submodule path; empty at depth 1.</summary>
        public string ParentChain { get; set; } = string.Empty;

        /// <summary>0 for the parent repository, 1 for a direct child, 2+ for nested.</summary>
        public int Depth { get; set; }

        /// <summary>
        /// The repository whose index receives the gitlink for this item. For a nested
        /// submodule this is the intermediate submodule's directory, not the top level.
        /// </summary>
        public string ContainerPath { get; set; } = string.Empty;

        public string CurrentSha { get; set; } = string.Empty;

        /// <summary>The revision the user asked for (name/tag/branch/SHA).</summary>
        public string TargetRev { get; set; } = string.Empty;

        /// <summary>The SHA the revision resolved to on that item's own remote.</summary>
        public string TargetSha { get; set; } = string.Empty;

        /// <summary>
        /// That submodule's remote URL. Needed by the direct (no-clone) executor, which
        /// has no working copy to read `remote.origin.url` from.
        /// </summary>
        public string TargetUrl { get; set; } = string.Empty;

        public BatchItemAction Action { get; set; } = BatchItemAction.None;

        public BatchItemStatus Status { get; set; } = BatchItemStatus.Ready;

        public string Reason { get; set; } = string.Empty;

        public bool IsParent => Kind == BatchItemKind.ParentRepository;

        /// <summary>True when this item will move the recorded gitlink.</summary>
        public bool ChangesGitlink =>
            Kind == BatchItemKind.Submodule &&
            Status == BatchItemStatus.Ready &&
            !string.IsNullOrEmpty(TargetSha) &&
            !string.Equals(TargetSha, CurrentSha, StringComparison.OrdinalIgnoreCase);

        public string DisplayTarget => IsParent ? "（父自身）" : SubmodulePath;

        public string IdentityKey => BatchRequest.IdentityKey(RepoPath, SubmodulePath);
    }

    /// <summary>
    /// The preview: what would happen, before anything happens.
    /// </summary>
    public sealed class BatchPlan
    {
        public BatchOperation Operation { get; set; } = BatchOperation.UpdateLatest;

        public bool CheckoutEnabled { get; set; } = true;

        public bool TagAfterLock { get; set; }

        public List<BatchPlanItem> Items { get; } = [];

        public int ReadyCount { get; private set; }

        public int NoChangeCount { get; private set; }

        public int UnresolvedCount { get; private set; }

        public int SkippedCount { get; private set; }

        public int ParentCount { get; private set; }

        public int SubmoduleCount { get; private set; }

        public int RepositoryCount { get; private set; }

        /// <summary>Repositories (or nested containers) that will receive a lock commit.</summary>
        public List<string> CommitContainers { get; private set; } = [];

        /// <summary>Tag decisions for the outermost repositories, when tagging is on.</summary>
        public List<BatchTagPlan> TagPlans { get; } = [];

        /// <summary>
        /// Execution is allowed only when nothing failed to resolve, there is at least
        /// one item that changes something, and — when tagging is enabled — a bump
        /// level has been picked for every repository without a tag conflict.
        /// </summary>
        public bool CanExecute =>
            UnresolvedCount == 0 &&
            ReadyCount > 0 &&
            TagPlans.All(t => t.Selected != null && !t.HasConflict);

        public void Recount()
        {
            ReadyCount = Items.Count(i => i.Status == BatchItemStatus.Ready);
            NoChangeCount = Items.Count(i => i.Status == BatchItemStatus.NoChange);
            UnresolvedCount = Items.Count(i => i.Status == BatchItemStatus.Unresolved);
            SkippedCount = Items.Count(i => i.Status == BatchItemStatus.Skipped);
            ParentCount = Items.Count(i => i.Kind == BatchItemKind.ParentRepository);
            SubmoduleCount = Items.Count(i => i.Kind == BatchItemKind.Submodule);
            RepositoryCount = Items.Select(i => i.RepoPath).Distinct(StringComparer.OrdinalIgnoreCase).Count();

            // Lock commits propagate upward: committing inside a nested container moves
            // that container's HEAD, so the layer above must record the new commit too.
            var containers = new HashSet<string>(
                Items.Where(i => i.ChangesGitlink).Select(i => BatchRequest.Normalize(i.ContainerPath)),
                StringComparer.OrdinalIgnoreCase);

            var grew = true;
            while (grew)
            {
                grew = false;
                foreach (var item in Items)
                {
                    var full = BatchRequest.Normalize(BatchRequest.CombinePath(item.RepoPath, item.SubmodulePath));
                    if (containers.Contains(full) &&
                        containers.Add(BatchRequest.Normalize(item.ContainerPath)))
                    {
                        grew = true;
                    }
                }
            }

            CommitContainers = containers.ToList();
        }

        public string Summary()
        {
            return $"{RepositoryCount} 个仓库 · {SubmoduleCount} 个子模块项 · " +
                   $"预计 {CommitContainers.Count} 个提交 · 跳过 {SkippedCount + NoChangeCount} 项 · " +
                   $"解析失败 {UnresolvedCount} 项";
        }
    }
}
