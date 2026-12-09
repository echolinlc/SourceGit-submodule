using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SourceGit.Models
{
    public enum SubmoduleStatus
    {
        Normal = 0,
        NotInited,
        RevisionChanged,
        Unmerged,
        Modified,
    }

    public partial class Submodule
    {
        /// <summary>
        /// The `name` key from .gitmodules. Cross-repository batch matching works on
        /// this value, not on the path (paths differ between repositories).
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Full path from the repository root, so a nested one reads as `b/lib`.</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>The owning submodule's path when this one is nested; empty at the first level.</summary>
        public string ParentPath { get; set; } = string.Empty;

        /// <summary>1 for the outermost submodules.</summary>
        public int Depth { get; set; } = 1;

        /// <summary>The commit the submodule's working tree is on. Kept for upstream callers.</summary>
        public string SHA { get; set; } = string.Empty;

        public string URL { get; set; } = string.Empty;
        public string Branch { get; set; } = string.Empty;
        public SubmoduleStatus Status { get; set; } = SubmoduleStatus.Normal;

        /// <summary>What the parent commit records for this submodule: the locked version.</summary>
        public string LockedSHA { get; set; } = string.Empty;

        /// <summary>What the working tree actually has, when this submodule is checked out.</summary>
        public string CheckedOutSHA { get; set; } = string.Empty;

        /// <summary>Tag name when one points at that commit, short SHA otherwise.</summary>
        public string LockedVersion { get; set; } = string.Empty;

        /// <summary>Same rule, for the checked-out commit.</summary>
        public string CheckedOutVersion { get; set; } = string.Empty;

        /// <summary>Set when the parent's repository is missing, so its own layers cannot be read.</summary>
        public string CannotExpandReason { get; set; } = string.Empty;

        /// <summary>True when the working tree sits on a different commit than the parent records.</summary>
        public bool VersionMismatch =>
            // A conflict is not a drift: git reports the conflicted gitlink as all zeroes, and
            // comparing that against the recorded commit would light the amber drift mark as
            // well as the red conflict one, saying two different things about one row.
            Status != SubmoduleStatus.NotInited &&
            Status != SubmoduleStatus.Unmerged &&
            !string.IsNullOrEmpty(LockedSHA) &&
            !string.IsNullOrEmpty(CheckedOutSHA) &&
            !string.Equals(LockedSHA, CheckedOutSHA, StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// One line for the tree. A tag is named directly; a commit with no tag falls back to a
        /// short SHA. A mismatch always spells out both sides, because "版本不一致" alone leaves
        /// the reader with nothing to act on.
        /// </summary>
        public string DisplayVersion
        {
            get
            {
                if (Status == SubmoduleStatus.NotInited || Status == SubmoduleStatus.Unmerged)
                    return string.IsNullOrEmpty(LockedVersion) ? string.Empty : $"锁定 {LockedVersion}";

                if (VersionMismatch)
                    return $"锁定 {LockedVersion} · 当前 {CheckedOutVersion}";

                return string.IsNullOrEmpty(CheckedOutVersion) ? LockedVersion : CheckedOutVersion;
            }
        }

        /// <summary>The version the row leads with: the checked-out one when there is one.</summary>
        public string LeadVersion =>
            Status != SubmoduleStatus.NotInited && !string.IsNullOrEmpty(CheckedOutVersion)
                ? CheckedOutVersion
                : LockedVersion;

        /// <summary>True when the leading version is a tag name rather than a bare SHA.</summary>
        public bool VersionIsTag => IsTagName(LeadVersion);

        public bool IsDirty => Status > SubmoduleStatus.NotInited;

        /// <summary>A short SHA, which is what a commit without a tag is called.</summary>
        public static string Short(string sha) =>
            string.IsNullOrEmpty(sha) ? string.Empty : (sha.Length > 7 ? sha.Substring(0, 7) : sha);

        public static bool IsTagName(string version) =>
            !string.IsNullOrEmpty(version) && !Regex.IsMatch(version, "^[0-9a-f]{7}$", RegexOptions.IgnoreCase);

        /// <summary>
        /// Which tag to name a commit by when several point at it. Tags are compared by their
        /// numeric parts, so v1.10.0 beats v1.9.0 instead of losing to it as plain text.
        /// </summary>
        public static string PickTag(IEnumerable<string> tags)
        {
            string best = null;
            var bestParts = Array.Empty<int>();

            foreach (var tag in tags)
            {
                if (string.IsNullOrEmpty(tag))
                    continue;

                var parts = VersionParts().Matches(tag).Select(m => int.Parse(m.Value)).ToArray();
                if (best == null || Compare(parts, bestParts) > 0)
                {
                    best = tag;
                    bestParts = parts;
                }
            }

            return best ?? string.Empty;
        }

        [GeneratedRegex(@"(\d+)")]
        private static partial Regex VersionParts();

        private static int Compare(int[] a, int[] b)
        {
            var count = Math.Max(a.Length, b.Length);
            for (var i = 0; i < count; i++)
            {
                var x = i < a.Length ? a[i] : 0;
                var y = i < b.Length ? b[i] : 0;
                if (x != y)
                    return x < y ? -1 : 1;
            }

            return 0;
        }
    }
}
