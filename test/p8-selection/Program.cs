using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using SourceGit.Batch;

namespace P8Verify
{
    internal static class Program
    {
        private static int _fail;
        private static int _checks;

        private static int Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== P8 verification: batch repository selection (E1/E2/E3) ===\n");

            // Tree shaped like the real demo environment:
            //   submodule-demo-project/  (group)
            //       parent-a, parent-b, child-b, child-c
            //   ISA ƽ̨��/              (group, nested group inside)
            //       ISA-367GAA
            //       ����/ ISA-367GAB
            var tree = new List<BatchRepositoryNode>
            {
                Group("submodule-demo-project",
                    Repo("parent-a"), Repo("parent-b"), Repo("child-b"), Repo("child-c")),
                Group("ISA ƽ̨��",
                    Repo("ISA-367GAA"),
                    Group("����", Repo("ISA-367GAB"))),
            };

            var demoGroup = tree[0];
            var isaGroup = tree[1];
            var subGroup = isaGroup.Children.First(c => !c.IsRepository);
            var parentA = tree[0].Children[0];
            var parentB = tree[0].Children[1];
            var isaA = isaGroup.Children[0];
            var isaB = subGroup.Children[0];

            // --- E1: multi-select repositories ---------------------------------
            var e1 = BatchRepositorySelection.ResolveSelected([parentA, parentB]);
            Console.WriteLine("E1 select {parent-a, parent-b} -> " + string.Join(", ", e1));
            Check("E1 resolves exactly the two selected repositories",
                e1.Count == 2 && e1.Contains("E:/demo/parent-a") && e1.Contains("E:/demo/parent-b"));

            // --- E2: all repositories ------------------------------------------
            var e2 = BatchRepositorySelection.ResolveAll(tree);
            Console.WriteLine("E2 all -> " + string.Join(", ", e2));
            Check("E2 resolves every repository in the tree", e2.Count == 6);
            Check("E2 includes nested-group repositories", e2.Contains("E:/demo/ISA-367GAB"));

            // --- E3: a group node ----------------------------------------------
            var e3 = BatchRepositorySelection.ResolveSelected([demoGroup]);
            Console.WriteLine("E3 select group 'submodule-demo-project' -> " + string.Join(", ", e3));
            Check("E3 expands a group to its subtree only",
                e3.Count == 4 && !e3.Contains("E:/demo/ISA-367GAA"));

            var e3nested = BatchRepositorySelection.ResolveSelected([isaGroup]);
            Console.WriteLine("E3 select group 'ISA ƽ̨��' (nested) -> " + string.Join(", ", e3nested));
            Check("E3 expands nested groups recursively", e3nested.Count == 2);

            // --- dedup / overlap ------------------------------------------------
            var dup = BatchRepositorySelection.ResolveSelected([parentA, parentA, demoGroup]);
            Console.WriteLine("mixed select {parent-a, parent-a, demoGroup} -> " + string.Join(", ", dup));
            Check("overlapping selections are de-duplicated", dup.Count == 4);

            // --- ordering & normalisation ----------------------------------------
            var messy = BatchRepositorySelection.ResolveSelected(
            [
                new BatchRepositoryNode { IsRepository = true, Path = @"E:\demo\parent-a\" },
            ]);
            Check("paths are normalised to forward slashes without a trailing slash",
                messy.Count == 1 && messy[0] == "E:/demo/parent-a");

            // --- group with no repositories --------------------------------------
            var emptyGroup = Group("����");
            Check("an empty group contributes nothing",
                BatchRepositorySelection.ResolveSelected([emptyGroup]).Count == 0);
            Check("an empty selection contributes nothing",
                BatchRepositorySelection.ResolveSelected([]).Count == 0);
            Check("null selection is tolerated",
                BatchRepositorySelection.ResolveSelected(null).Count == 0);

            // --- a repository node with children still resolves as a repository ---
            var repoWithKids = Repo("parent-x");
            repoWithKids.Children.Add(Repo("should-not-be-added"));
            Check("a repository node does not descend into children",
                BatchRepositorySelection.ResolveSelected([repoWithKids]).Count == 1);

            // --- group not expanding when asked not to ---------------------------
            Check("expandGroups=false ignores group nodes",
                BatchRepositorySelection.ResolveSelected([demoGroup], false).Count == 0);

            // --- the 8-operation factory the wizard drives -----------------------
            Console.WriteLine();
            Console.WriteLine("--- 8-operation factory (wizard toggles -> operation) ---");
            var produced = new HashSet<BatchOperation>();
            var allConsistent = true;
            foreach (var spec in new[] { false, true })
            {
                foreach (var lk in new[] { false, true })
                {
                    foreach (var rec in new[] { false, true })
                    {
                        var op = BatchOperationFactory.From(spec, lk, rec);
                        produced.Add(op);

                        var expectedTarget = spec ? BatchTarget.SpecifiedRevision : BatchTarget.Latest;
                        var ok = op.Target() == expectedTarget && op.IsLock() == lk && op.IsRecursive() == rec;
                        allConsistent &= ok;

                        Console.WriteLine($"    spec={spec,-5} lock={lk,-5} rec={rec,-5} -> {op,-34} {op.DisplayName()}");
                    }
                }
            }

            Check("factory honours all three toggles for every combination", allConsistent);
            Check("factory produces all 8 distinct operations (bijection)",
                produced.Count == 8 && Enum.GetValues<BatchOperation>().All(produced.Contains));

            Console.WriteLine();
            Console.WriteLine($"{_checks} checks, {_fail} failed");
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        private static BatchRepositoryNode Repo(string name) => new()
        {
            IsRepository = true,
            DisplayName = name,
            Path = $"E:/demo/{name}",
        };

        private static BatchRepositoryNode Group(string name, params BatchRepositoryNode[] children) => new()
        {
            IsRepository = false,
            DisplayName = name,
            Children = children.ToList(),
        };

        private static void Check(string what, bool ok)
        {
            _checks++;
            if (!ok) _fail++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }
    }
}
