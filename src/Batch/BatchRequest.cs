using System;
using System.Collections.Generic;

namespace SourceGit.Batch
{
    /// <summary>
    /// The user's intent, exactly as assembled by the wizard.
    /// </summary>
    public sealed class BatchRequest
    {
        /// <summary>Absolute paths of the selected top-level repositories.</summary>
        public List<string> Repositories { get; set; } = [];

        /// <summary>
        /// Selected .gitmodules names. Matching is cross-repository: every repository
        /// containing a matching name becomes a target.
        /// </summary>
        public List<string> SubmoduleNames { get; set; } = [];

        public BatchOperation Operation { get; set; } = BatchOperation.UpdateLatestAndLock;

        public BatchCheckoutMode CheckoutMode { get; set; } = BatchCheckoutMode.Checkout;

        public bool UseRebase { get; set; }

        public BatchNameMatch NameMatch { get; set; } = BatchNameMatch.IgnoreCase;

        public BatchVersionMode VersionMode { get; set; } = BatchVersionMode.ByName;

        /// <summary>Revision per .gitmodules name (used by <see cref="BatchVersionMode.ByName"/>).</summary>
        public Dictionary<string, string> VersionByName { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Per-(repository, submodule path) override. Key = RepoPath|SubmodulePath.</summary>
        public Dictionary<string, string> VersionByPath { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Unified revision for every parent repository (empty = not specified).</summary>
        public string ParentRevision { get; set; } = string.Empty;

        /// <summary>Per-repository parent revision override. Key = repository path.</summary>
        public Dictionary<string, string> ParentRevisionByRepo { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// True under the scope-based wizard, where EVERY target carries its own intent:
        ///   absent        -> keep the version the parent's chosen revision records
        ///   "@latest"     -> resolve the remote's latest commit
        ///   anything else -> resolve it as a revision (tag / branch / SHA)
        /// </summary>
        public bool PerTargetVersions { get; set; }

        /// <summary>The value that means "resolve the remote's latest commit".</summary>
        public const string LatestSentinel = "@latest";

        /// <summary>Whether a tag is created on the outermost parent after locking.</summary>
        public bool TagAfterLock { get; set; }

        /// <summary>Identity for lock commits; empty falls back to the repository's own config.</summary>
        public string CommitAuthorName { get; set; } = string.Empty;

        public string CommitAuthorEmail { get; set; } = string.Empty;

        /// <summary>The bump the user picked, per outermost repository. Empty = not chosen yet.</summary>
        public Dictionary<string, VersionBump> TagBumpByRepo { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        public bool TagAnnotated { get; set; }

        public string TagMessageTemplate { get; set; } = "batch: {operation}";

        public VersionPolicy VersionPolicy { get; set; } = new();

        public static string IdentityKey(string repoPath, string submodulePath)
        {
            return $"{Normalize(repoPath)}|{Normalize(submodulePath)}";
        }

        public static string Normalize(string path)
        {
            return string.IsNullOrEmpty(path) ? string.Empty : path.Replace('\\', '/').TrimEnd('/');
        }

        public static string CombinePath(string parent, string child)
        {
            var a = Normalize(parent);
            if (string.IsNullOrEmpty(child))
                return a;
            return a + "/" + child.Replace('\\', '/').Trim('/');
        }
    }
}
