using System;
using System.Collections.Generic;

namespace SourceGit.Batch
{
    /// <summary>
    /// One ref reported by `git ls-remote` on a remote.
    /// </summary>
    public sealed class RemoteRef
    {
        /// <summary>Full ref name, e.g. refs/heads/main, refs/tags/v1.0.0 or HEAD.</summary>
        public string Name { get; set; } = string.Empty;

        public string Sha { get; set; } = string.Empty;

        public bool IsTag => Name.StartsWith("refs/tags/", StringComparison.Ordinal);

        public bool IsHead => Name.StartsWith("refs/heads/", StringComparison.Ordinal);

        /// <summary>Short name without the refs/... prefix. Annotated-tag deref suffix is stripped.</summary>
        public string ShortName
        {
            get
            {
                var name = Name;
                if (name.EndsWith("^{}", StringComparison.Ordinal))
                    name = name.Substring(0, name.Length - 3);

                if (name.StartsWith("refs/heads/", StringComparison.Ordinal))
                    return name.Substring("refs/heads/".Length);
                if (name.StartsWith("refs/tags/", StringComparison.Ordinal))
                    return name.Substring("refs/tags/".Length);
                return name;
            }
        }
    }

    /// <summary>
    /// One submodule occurrence inside a repository. Flattened: nested submodules
    /// appear as their own entries with Depth &gt; 1 and a non-empty ParentChain.
    /// </summary>
    public sealed class SubmoduleRef
    {
        /// <summary>The .gitmodules `name`. This is what cross-repository matching uses.</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>Path relative to the containing top-level repository, e.g. "SoftPlat/lib".</summary>
        public string Path { get; set; } = string.Empty;

        /// <summary>Ancestor submodule path, e.g. "SoftPlat" for "SoftPlat/lib"; empty at depth 1.</summary>
        public string ParentChain { get; set; } = string.Empty;

        public string Url { get; set; } = string.Empty;

        /// <summary>`.gitmodules` branch, may be empty (then the remote default branch is used).</summary>
        public string Branch { get; set; } = string.Empty;

        /// <summary>1 for a direct child of the top-level repository.</summary>
        public int Depth { get; set; } = 1;

        /// <summary>The gitlink SHA recorded right now.</summary>
        public string CurrentSha { get; set; } = string.Empty;

        /// <summary>False when the submodule is recorded but not initialised on disk.</summary>
        public bool IsInitialized { get; set; }

        public bool IsDirty { get; set; }
    }

    /// <summary>
    /// Everything the planner needs to know about one selected repository.
    /// Produced by the integration layer (Repository + QuerySubmodules + object cache).
    /// </summary>
    public sealed class RepositorySnapshot
    {
        public string Path { get; set; } = string.Empty;

        public string Name { get; set; } = string.Empty;

        public string CurrentBranch { get; set; } = string.Empty;

        public string HeadSha { get; set; } = string.Empty;

        /// <summary>Remote URL of the current branch's upstream; empty when there is none.</summary>
        public string UpstreamUrl { get; set; } = string.Empty;

        /// <summary>Upstream branch name, e.g. "main".</summary>
        public string UpstreamBranch { get; set; } = string.Empty;

        public bool IsDirty { get; set; }

        /// <summary>
        /// Local refs (tags/branches) of this repository, used as a fallback when a
        /// specified revision cannot be resolved on the remote.
        /// </summary>
        public List<RemoteRef> LocalRefs { get; set; } = [];

        /// <summary>Existing tags, used to pick the base version for auto-bumping.</summary>
        public List<TagRef> Tags { get; set; } = [];

        public List<SubmoduleRef> Submodules { get; set; } = [];
    }
}
