using System;
using System.Collections.Generic;

using Avalonia.Collections;

using CommunityToolkit.Mvvm.ComponentModel;

namespace SourceGit.ViewModels
{
    public class SubmoduleTreeNode : ObservableObject
    {
        public string FullPath { get; private set; } = string.Empty;
        public int Depth { get; private set; } = 0;
        public Models.Submodule Module { get; private set; } = null;
        public List<SubmoduleTreeNode> Children { get; private set; } = [];
        public int Counter = 0;

        public bool IsFolder
        {
            get => Module == null || Children.Count > 0;
        }

        public bool IsExpanded
        {
            get => _isExpanded;
            set => SetProperty(ref _isExpanded, value);
        }

        public string ChildCounter
        {
            get => Counter > 0 ? $"({Counter})" : string.Empty;
        }

        /// <summary>Tag name when one points at the commit, otherwise a short SHA or 锁定/当前.</summary>
        public string VersionText => Module?.DisplayVersion ?? string.Empty;

        /// <summary>True when the version text leads with a tag name rather than a bare SHA.</summary>
        public bool IsVersionTag => Module?.VersionIsTag ?? false;

        /// <summary>True when the checked-out commit differs from the one the parent records.</summary>
        public bool HasVersionMismatch => Module?.VersionMismatch ?? false;

        /// <summary>
        /// What the row tooltip says. It leads with the VERSION, because a tag is the thing a
        /// reader wants and a bare SHA is not: a tooltip that only repeated the path told them
        /// nothing they could not already see.
        /// </summary>
        public string Summary
        {
            get
            {
                if (Module == null)
                    return FullPath;

                var lines = new List<string> { Module.Path, $"版本：{VersionText}" };

                if (Module.VersionMismatch)
                    lines.Add($"锁定：{Module.LockedVersion}");
                else if (Module.Status == Models.SubmoduleStatus.NotInited)
                    lines.Add($"锁定：{Module.LockedVersion}");
                else
                    lines.Add($"当前：{Module.CheckedOutVersion}");

                if (!string.IsNullOrEmpty(Module.URL))
                    lines.Add($"URL：{Module.URL}");

                if (HasCannotExpandReason)
                    lines.Add(Module.CannotExpandReason);

                return string.Join("\n", lines);
            }
        }

        /// <summary>Why this submodule's own layers cannot be listed, when they cannot.</summary>
        public bool HasCannotExpandReason => !string.IsNullOrEmpty(Module?.CannotExpandReason);

        /// <summary>A merge conflict inside the submodule: red, not the amber of a drift.</summary>
        public bool IsUnmerged => Module?.Status == Models.SubmoduleStatus.Unmerged;

        /// <summary>Local uncommitted changes inside the submodule.</summary>
        public bool LocallyModified => Module?.Status == Models.SubmoduleStatus.Modified;

        /// <summary>True when there is a version to show at all.</summary>
        public bool HasVersion => !string.IsNullOrEmpty(VersionText);

        /// <summary>A version that came from a tag reads as a name.</summary>
        public bool ShowVersionAsTag => HasVersion && IsVersionTag;

        /// <summary>A version that is only a commit reads as a hash.</summary>
        public bool ShowVersionAsHash => HasVersion && !IsVersionTag;

        public bool IsDirty
        {
            get => Module?.IsDirty ?? false;
        }

        public SubmoduleTreeNode(Models.Submodule module, int depth)
        {
            FullPath = module.Path;
            Depth = depth;
            Module = module;
            IsExpanded = false;
        }

        public SubmoduleTreeNode(string path, int depth, bool isExpanded)
        {
            FullPath = path;
            Depth = depth;
            IsExpanded = isExpanded;
            Counter = 1;
        }

        public static List<SubmoduleTreeNode> Build(IList<Models.Submodule> submodules, HashSet<string> expanded)
        {
            var nodes = new List<SubmoduleTreeNode>();
            var folders = new Dictionary<string, SubmoduleTreeNode>();
            var byPath = new Dictionary<string, SubmoduleTreeNode>(StringComparer.Ordinal);

            foreach (var module in submodules)
            {
                // A nested submodule says which submodule owns it, so it hangs there directly
                // instead of being split back out of its path. That is what makes a
                // submodule's own submodules appear underneath it.
                if (module.ParentPath.Length > 0 && byPath.TryGetValue(module.ParentPath, out var owner))
                {
                    var nested = new SubmoduleTreeNode(module, owner.Depth + 1);
                    owner.Children.Add(nested);
                    owner.Counter++;
                    byPath[module.Path] = nested;
                    continue;
                }

                var sepIdx = module.Path.IndexOf('/');
                if (sepIdx == -1)
                {
                    var leaf = new SubmoduleTreeNode(module, 0);
                    nodes.Add(leaf);
                    byPath[module.Path] = leaf;
                }
                else
                {
                    SubmoduleTreeNode lastFolder = null;
                    int depth = 0;

                    while (sepIdx != -1)
                    {
                        var folder = module.Path.Substring(0, sepIdx);
                        if (folders.TryGetValue(folder, out var value))
                        {
                            lastFolder = value;
                            lastFolder.Counter++;
                        }
                        else if (lastFolder == null)
                        {
                            lastFolder = new SubmoduleTreeNode(folder, depth, expanded.Contains(folder));
                            folders.Add(folder, lastFolder);
                            InsertFolder(nodes, lastFolder);
                        }
                        else
                        {
                            var cur = new SubmoduleTreeNode(folder, depth, expanded.Contains(folder));
                            folders.Add(folder, cur);
                            InsertFolder(lastFolder.Children, cur);
                            lastFolder = cur;
                        }

                        depth++;
                        sepIdx = module.Path.IndexOf('/', sepIdx + 1);
                    }

                    var nestedLeaf = new SubmoduleTreeNode(module, depth);
                    lastFolder?.Children.Add(nestedLeaf);
                    byPath[module.Path] = nestedLeaf;
                }
            }

            folders.Clear();
            return nodes;
        }

        private static void InsertFolder(List<SubmoduleTreeNode> collection, SubmoduleTreeNode subFolder)
        {
            for (int i = 0; i < collection.Count; i++)
            {
                if (!collection[i].IsFolder)
                {
                    collection.Insert(i, subFolder);
                    return;
                }
            }

            collection.Add(subFolder);
        }

        private bool _isExpanded = false;
    }

    public class SubmoduleCollectionAsTree
    {
        public List<SubmoduleTreeNode> Tree
        {
            get;
            set;
        } = [];

        public AvaloniaList<SubmoduleTreeNode> Rows
        {
            get;
            set;
        } = [];

        public static SubmoduleCollectionAsTree Build(List<Models.Submodule> submodules, SubmoduleCollectionAsTree old)
        {
            var oldExpanded = new HashSet<string>();
            if (old != null)
            {
                foreach (var row in old.Rows)
                {
                    if (row.IsFolder && row.IsExpanded)
                        oldExpanded.Add(row.FullPath);
                }
            }

            var collection = new SubmoduleCollectionAsTree();
            collection.Tree = SubmoduleTreeNode.Build(submodules, oldExpanded);

            var rows = new List<SubmoduleTreeNode>();
            MakeTreeRows(rows, collection.Tree);
            collection.Rows.AddRange(rows);

            return collection;
        }

        public void ToggleExpand(SubmoduleTreeNode node)
        {
            node.IsExpanded = !node.IsExpanded;

            var rows = Rows;
            var depth = node.Depth;
            var idx = rows.IndexOf(node);
            if (idx == -1)
                return;

            if (node.IsExpanded)
            {
                var subrows = new List<SubmoduleTreeNode>();
                MakeTreeRows(subrows, node.Children);
                rows.InsertRange(idx + 1, subrows);
            }
            else
            {
                var removeCount = 0;
                for (int i = idx + 1; i < rows.Count; i++)
                {
                    var row = rows[i];
                    if (row.Depth <= depth)
                        break;

                    removeCount++;
                }
                rows.RemoveRange(idx + 1, removeCount);
            }
        }

        private static void MakeTreeRows(List<SubmoduleTreeNode> rows, List<SubmoduleTreeNode> nodes)
        {
            foreach (var node in nodes)
            {
                rows.Add(node);

                if (!node.IsExpanded || !node.IsFolder)
                    continue;

                MakeTreeRows(rows, node.Children);
            }
        }
    }

    public class SubmoduleCollectionAsList
    {
        public List<Models.Submodule> Submodules
        {
            get;
            set;
        } = [];
    }
}
