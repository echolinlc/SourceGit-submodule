using System;
using System.Collections.Generic;

namespace SourceGit.Batch
{
    /// <summary>
    /// A node of the managed-repository tree, detached from the UI so the selection
    /// rules can be exercised on their own.
    /// </summary>
    public sealed class BatchRepositoryNode
    {
        /// <summary>Absolute repository path; empty for group nodes.</summary>
        public string Path { get; set; } = string.Empty;

        public bool IsRepository { get; set; }

        public string DisplayName { get; set; } = string.Empty;

        public List<BatchRepositoryNode> Children { get; set; } = [];
    }

    /// <summary>
    /// Turns a tree selection into the set of repositories a batch run covers.
    ///
    ///   E1  multi-select repositories  -> the selected repositories
    ///   E2  "all repositories"         -> every repository in the tree
    ///   E3  a group node               -> every repository inside that group
    /// </summary>
    public static class BatchRepositorySelection
    {
        /// <summary>Repositories for a multi-selection; group nodes expand to their subtree.</summary>
        public static List<string> ResolveSelected(IEnumerable<BatchRepositoryNode> nodes, bool expandGroups = true)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (nodes == null)
                return result;

            foreach (var node in nodes)
            {
                if (node == null)
                    continue;

                if (node.IsRepository)
                {
                    Add(node.Path, result, seen);
                }
                else if (expandGroups)
                {
                    Collect(node, result, seen);
                }
            }

            return result;
        }

        /// <summary>Every repository in the tree (the "all repositories" entry).</summary>
        public static List<string> ResolveAll(IEnumerable<BatchRepositoryNode> roots)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (roots == null)
                return result;

            foreach (var root in roots)
                Collect(root, result, seen);

            return result;
        }

        /// <summary>Every repository inside one subtree, the node itself included.</summary>
        public static List<string> ResolveSubtree(BatchRepositoryNode node)
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Collect(node, result, seen);
            return result;
        }

        private static void Collect(BatchRepositoryNode node, List<string> result, HashSet<string> seen)
        {
            if (node == null)
                return;

            if (node.IsRepository)
            {
                Add(node.Path, result, seen);
                return;
            }

            foreach (var child in node.Children)
                Collect(child, result, seen);
        }

        private static void Add(string path, List<string> result, HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;

            var normalized = BatchRequest.Normalize(path);
            if (seen.Add(normalized))
                result.Add(normalized);
        }
    }
}
