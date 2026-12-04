using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace SourceGit.Batch
{
    /// <summary>
    /// The contents of one revision's tree that matter to batch planning: the gitlinks
    /// it records and the submodules its .gitmodules declares.
    /// </summary>
    public sealed class RevisionTree
    {
        public string Rev { get; set; } = string.Empty;

        /// <summary>gitlink path (relative to that repository) -&gt; recorded commit SHA.</summary>
        public Dictionary<string, string> Gitlinks { get; set; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>.gitmodules entries, with URLs already resolved to absolute form.</summary>
        public List<SubmoduleRef> Submodules { get; set; } = [];

        public bool IsEmpty => Gitlinks.Count == 0 && Submodules.Count == 0;
    }

    /// <summary>
    /// Reads a revision's tree without needing a working copy.
    ///
    /// This exists because `git submodule status --recursive` cannot see nested layers
    /// while the intermediate submodule is un-initialised, which is exactly the state
    /// the "no-checkout" mode leaves behind.
    /// </summary>
    public interface IBatchTreeReader
    {
        Task<RevisionTree> ReadTreeAsync(string url, string rev, CancellationToken cancellationToken = default);
    }

    /// <summary>Shared parsing of `ls-tree` + `.gitmodules` output into a <see cref="RevisionTree"/>.</summary>
    public static class BatchTreeParser
    {
        public static RevisionTree Parse(string rev, string lsTreeOutput, string gitmodulesText, string superprojectUrl)
        {
            var tree = new RevisionTree { Rev = rev ?? string.Empty };

            if (!string.IsNullOrEmpty(lsTreeOutput))
            {
                foreach (var raw in lsTreeOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    var line = raw.TrimEnd('\r');
                    if (!line.StartsWith("160000 commit ", StringComparison.Ordinal))
                        continue;

                    var tab = line.IndexOf('\t');
                    if (tab < 0)
                        continue;

                    var sha = line.Substring("160000 commit ".Length, tab - "160000 commit ".Length).Trim();
                    tree.Gitlinks[line.Substring(tab + 1).Trim()] = sha;
                }
            }

            if (tree.Gitlinks.Count == 0)
                return tree;

            foreach (var entry in BatchObjectCache.ParseGitmodules(gitmodulesText ?? string.Empty))
            {
                var path = string.IsNullOrEmpty(entry.Path) ? entry.Name : entry.Path;
                if (!tree.Gitlinks.TryGetValue(path, out var sha))
                    continue;

                tree.Submodules.Add(new SubmoduleRef
                {
                    Name = entry.Name,
                    Path = path,
                    ParentChain = string.Empty,
                    Url = BatchObjectCache.ResolveUrl(superprojectUrl, entry.Url),
                    Branch = entry.Branch ?? string.Empty,
                    Depth = 1,
                    CurrentSha = sha,
                });
            }

            return tree;
        }
    }
}
