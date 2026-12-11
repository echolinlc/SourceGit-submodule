using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace SourceGit.Batch
{
    /// <summary>Bump level: 小 / 中 / 大, mapped onto patch / minor / major.</summary>
    public enum VersionBump
    {
        /// <summary>小+1 — the third number.</summary>
        Patch = 1,

        /// <summary>中+1 — the second number.</summary>
        Minor = 2,

        /// <summary>大+1 — the first number.</summary>
        Major = 3,
    }

    public enum VersionOrdering
    {
        /// <summary>Highest semantic version wins (v1.10.0 &gt; v1.9.0).</summary>
        Semantic,

        /// <summary>Most recently created tag wins.</summary>
        CreatedAt,
    }

    /// <summary>A tag as reported by the repository.</summary>
    public sealed class TagRef
    {
        public string Name { get; set; } = string.Empty;

        public string Sha { get; set; } = string.Empty;

        public long CreatedAtUnix { get; set; }
    }

    /// <summary>A parsed semantic version.</summary>
    public sealed class VersionNumber : IComparable<VersionNumber>
    {
        public int Major { get; set; }

        public int Minor { get; set; }

        public int Patch { get; set; }

        /// <summary>Leading decoration, usually "v".</summary>
        public string Prefix { get; set; } = string.Empty;

        /// <summary>Pre-release / build suffix, e.g. "-rc1".</summary>
        public string Suffix { get; set; } = string.Empty;

        public string Original { get; set; } = string.Empty;

        public override string ToString()
        {
            return $"{Prefix}{Major}.{Minor}.{Patch}{Suffix}";
        }

        public int CompareTo(VersionNumber other)
        {
            if (other == null)
                return 1;

            var c = Major.CompareTo(other.Major);
            if (c != 0)
                return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0)
                return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0)
                return c;

            // A release sorts above its pre-releases.
            var selfPre = string.IsNullOrEmpty(Suffix) ? 1 : 0;
            var otherPre = string.IsNullOrEmpty(other.Suffix) ? 1 : 0;
            if (selfPre != otherPre)
                return selfPre.CompareTo(otherPre);

            return string.Compare(Suffix, other.Suffix, StringComparison.Ordinal);
        }
    }

    public sealed class VersionPolicy
    {
        /// <summary>Regex with named groups: prefix, major, minor, patch, suffix.</summary>
        public string Pattern { get; set; } = DefaultPattern;

        public VersionOrdering Ordering { get; set; } = VersionOrdering.Semantic;

        /// <summary>Drop any pre-release suffix when bumping (v1.0.1-rc1 -&gt; v1.0.2).</summary>
        public bool StripPrereleaseOnBump { get; set; } = true;

        public const string DefaultPattern =
            @"^(?<prefix>[vV]?)(?<major>\d+)\.(?<minor>\d+)\.(?<patch>\d+)(?<suffix>[-+][0-9A-Za-z.\-+]*)?$";
    }

    /// <summary>One of the three bump candidates offered in the preview.</summary>
    public sealed class VersionCandidate
    {
        public VersionBump Bump { get; set; }

        public string Tag { get; set; } = string.Empty;

        /// <summary>True when this tag already exists, so it must be blocked.</summary>
        public bool Conflict { get; set; }

        public string Label => Bump switch
        {
            VersionBump.Patch => "小+1",
            VersionBump.Minor => "中+1",
            VersionBump.Major => "大+1",
            _ => string.Empty,
        };
    }

    /// <summary>
    /// The tagging decision for one outermost parent repository.
    /// Tags are only ever created on the outermost repositories.
    /// </summary>
    public sealed class BatchTagPlan
    {
        public string RepoPath { get; set; } = string.Empty;

        public string RepoName { get; set; } = string.Empty;

        /// <summary>Latest existing tag, empty when the repository has none.</summary>
        public string CurrentTag { get; set; } = string.Empty;

        public List<VersionCandidate> Candidates { get; set; } = [];

        /// <summary>The bump the user picked; null until chosen.</summary>
        public VersionBump? Selected { get; set; }

        public string ResolvedTag
        {
            get
            {
                if (Selected == null)
                    return string.Empty;
                var hit = Candidates.FirstOrDefault(c => c.Bump == Selected.Value);
                return hit?.Tag ?? string.Empty;
            }
        }

        public bool HasConflict
        {
            get
            {
                if (Selected == null)
                    return false;
                var hit = Candidates.FirstOrDefault(c => c.Bump == Selected.Value);
                return hit?.Conflict ?? false;
            }
        }
    }

    public static class VersionParser
    {
        public static VersionNumber Parse(string tag, VersionPolicy policy = null)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return null;

            var pattern = policy?.Pattern ?? VersionPolicy.DefaultPattern;
            Match match;
            try
            {
                match = Regex.Match(tag, pattern);
            }
            catch
            {
                return null;
            }

            if (!match.Success)
                return null;

            if (!int.TryParse(match.Groups["major"].Value, out var major) ||
                !int.TryParse(match.Groups["minor"].Value, out var minor) ||
                !int.TryParse(match.Groups["patch"].Value, out var patch))
                return null;

            return new VersionNumber
            {
                Major = major,
                Minor = minor,
                Patch = patch,
                Prefix = match.Groups["prefix"].Success ? match.Groups["prefix"].Value : string.Empty,
                Suffix = match.Groups["suffix"].Success ? match.Groups["suffix"].Value : string.Empty,
                Original = tag,
            };
        }
    }

    public static class VersionBumper
    {
        /// <summary>Newest existing version, or null when nothing parses.</summary>
        public static VersionNumber Latest(IEnumerable<TagRef> tags, VersionPolicy policy = null)
        {
            policy ??= new VersionPolicy();
            var parsed = new List<(VersionNumber Version, TagRef Tag)>();
            foreach (var tag in tags ?? [])
            {
                var version = VersionParser.Parse(tag.Name, policy);
                if (version != null)
                    parsed.Add((version, tag));
            }

            if (parsed.Count == 0)
                return null;

            return policy.Ordering == VersionOrdering.CreatedAt
                ? parsed.OrderByDescending(p => p.Tag.CreatedAtUnix).First().Version
                : parsed.OrderByDescending(p => p.Version).First().Version;
        }

        /// <summary>Applies a bump to a base version.</summary>
        public static VersionNumber Bump(VersionNumber baseVersion, VersionBump bump, VersionPolicy policy = null)
        {
            policy ??= new VersionPolicy();
            if (baseVersion == null)
                return null;

            var next = new VersionNumber
            {
                Prefix = baseVersion.Prefix,
                Suffix = policy.StripPrereleaseOnBump ? string.Empty : baseVersion.Suffix,
            };

            switch (bump)
            {
                case VersionBump.Major:
                    next.Major = baseVersion.Major + 1;
                    break;
                case VersionBump.Minor:
                    next.Major = baseVersion.Major;
                    next.Minor = baseVersion.Minor + 1;
                    break;
                default:
                    next.Major = baseVersion.Major;
                    next.Minor = baseVersion.Minor;
                    next.Patch = baseVersion.Patch + 1;
                    break;
            }

            return next;
        }

        /// <summary>
        /// Builds the three candidates shown in the preview, marking any that would
        /// collide with an existing tag.
        /// </summary>
        public static List<VersionCandidate> Candidates(
            VersionNumber baseVersion,
            IEnumerable<TagRef> existingTags,
            VersionPolicy policy = null)
        {
            var result = new List<VersionCandidate>();
            if (baseVersion == null)
                return result;

            var taken = new HashSet<string>(
                (existingTags ?? []).Select(t => t.Name),
                StringComparer.OrdinalIgnoreCase);

            foreach (var bump in new[] { VersionBump.Patch, VersionBump.Minor, VersionBump.Major })
            {
                var next = Bump(baseVersion, bump, policy);
                var name = next?.ToString() ?? string.Empty;
                result.Add(new VersionCandidate
                {
                    Bump = bump,
                    Tag = name,
                    Conflict = !string.IsNullOrEmpty(name) && taken.Contains(name),
                });
            }

            return result;
        }

        public static string MakePrerelease(
            VersionNumber latest,
            IEnumerable<TagRef> existingTags,
            VersionBump bump,
            string channel)
        {
            if (latest == null || string.IsNullOrWhiteSpace(channel))
                return string.Empty;

            var baseVersion = Bump(latest, bump);
            if (baseVersion == null)
                return string.Empty;

            var prefix = $"{baseVersion.Major}.{baseVersion.Minor}.{baseVersion.Patch}-{channel}";
            var next = existingTags?
                .Select(t => VersionParser.Parse(t.Name))
                .Where(v => v != null && v.Major == baseVersion.Major &&
                            v.Minor == baseVersion.Minor && v.Patch == baseVersion.Patch)
                .Select(v => v.Suffix)
                .Where(s => s.StartsWith($"-{channel}.", StringComparison.OrdinalIgnoreCase) ||
                            string.Equals(s, $"-{channel}", StringComparison.OrdinalIgnoreCase))
                .Select(s =>
                {
                    var value = s.TrimStart('-');
                    var dot = value.IndexOf('.');
                    return dot < 0 ? "0" : value[(dot + 1)..];
                })
                .Where(s => int.TryParse(s, out _))
                .Select(int.Parse)
                .DefaultIfEmpty(0)
                .Max() + 1;

            return $"{baseVersion.ToString()}-{channel}.{next}";
        }

        public static string FinalizePrerelease(VersionNumber latest)
        {
            if (latest == null || string.IsNullOrEmpty(latest.Suffix))
                return string.Empty;

            return $"{latest.Prefix}{latest.Major}.{latest.Minor}.{latest.Patch}";
        }
    }
}
