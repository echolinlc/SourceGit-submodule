using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SourceGit.Batch;

namespace P11Verify
{
    /// <summary>Returns a captured page for any URL, so discovery can be tested hermetically.</summary>
    internal sealed class FixtureFetcher : IBatchHttpFetcher
    {
        public FixtureFetcher(string html) { _html = html; }

        public Task<string> GetStringAsync(string url, string user, string password, CancellationToken ct = default)
            => Task.FromResult(_html);

        private readonly string _html;
    }

    internal sealed class StaticCredentials : IBatchCredentialProvider
    {
        public Task<(string User, string Password)?> GetAsync(string url, CancellationToken ct = default)
            => Task.FromResult<(string, string)?>(("admin", "admin"));
    }

    /// <summary>Reports "no refs" for ls-remote, so the URL is treated as a container.</summary>
    internal sealed class ContainerOnlyGit : IBatchGitRunner
    {
        public Task<GitResult> RunAsync(string workingDirectory, string arguments, CancellationToken ct = default)
            => Task.FromResult(new GitResult { Ok = true, ExitCode = 0, StdOut = string.Empty });
    }

    internal static class Program
    {
        private static int _fail;
        private static int _checks;
        private static readonly string Fixture = Path.Combine(AppContext.BaseDirectory, "fixture-onedev-projects.html");

        private static async Task<int> Main()
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("=== P11 verification: batch repository discovery ===\n");

            await PartFolderScanAsync();
            PartUrlParsing();
            PartHtmlParsing();
            await PartDiscoveryHermeticAsync();
            await PartDiscoveryLiveAsync();

            Console.WriteLine();
            Console.WriteLine($"{_checks} checks, {_fail} failed");
            Console.WriteLine(_fail == 0 ? "RESULT: ALL CHECKS PASSED" : $"RESULT: {_fail} CHECK(S) FAILED");
            return _fail == 0 ? 0 : 1;
        }

        // -------------------------------------------------------- local folder scan

        private static async Task PartFolderScanAsync()
        {
            Console.WriteLine("--- local folder scan ---");

            var root = Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p11scan-" + DateTime.Now.ToString("HHmmss"));
            try
            {
                MakeRepo(Path.Combine(root, "repoA"));
                MakeRepo(Path.Combine(root, "sub", "repoB"));
                Directory.CreateDirectory(Path.Combine(root, "notarepo"));
                File.WriteAllText(Path.Combine(root, "notarepo", "readme.txt"), "x");

                // A repository nested INSIDE another repository must not be reported as a peer.
                MakeRepo(Path.Combine(root, "repoA", "inner"));

                // A true bare repository has no ".git" and is deliberately not a target:
                // batch operations commit, check out and tag, which need a working tree.
                var bare = Path.Combine(root, "bare.git");
                Directory.CreateDirectory(bare);
                await RunGitAsync($"init --bare -q {GitArgs.Q(bare)}");

                var found = BatchRepositoryScanner.ScanFolder(root);
                Console.WriteLine("    found: " + string.Join(", ", found.Select(r => r.Name)));

                Check("scan finds repositories recursively",
                    found.Any(r => r.Name == "repoA") && found.Any(r => r.Name == "sub/repoB"));
                Check("scan does not descend into a found repository",
                    found.All(r => r.Name != "repoA/inner"));
                Check("scan reports the repository's own path",
                    found.First(r => r.Name == "sub/repoB").LocalPath.EndsWith("sub/repoB"));
                Check("a bare repository is not offered (it has no working tree)",
                    found.All(r => r.Name != "bare.git"));
                Check("plain folders are not reported", found.Count == 2);
                Check("missing root yields nothing",
                    BatchRepositoryScanner.ScanFolder(Path.Combine(root, "nope")).Count == 0);
            }
            finally
            {
                TryDelete(root);
            }

            Console.WriteLine();
        }

        private static async Task RunGitAsync(string args)
        {
            var runner = new ProcessBatchGitRunner();
            await runner.RunAsync(null, args);
        }

        private static void MakeRepo(string dir)
        {
            Directory.CreateDirectory(Path.Combine(dir, ".git"));
        }

        // ------------------------------------------------------------- URL parsing

        private static void PartUrlParsing()
        {
            Console.WriteLine("--- URL normalisation ---");

            foreach (var url in new[]
                     {
                         "http://127.0.0.1:6610/submodule-demo-project",
                         "http://127.0.0.1:6610/submodule-demo-project.git",
                         "http://127.0.0.1:6610/submodule-demo-project/",
                     })
            {
                var ok = RemotePageParser.TryParseBase(url, out var scheme, out var host, out var path);
                Console.WriteLine($"    {url,-52} -> ok={ok} scheme={scheme} host={host} path={path}");
                Check($"'{url}' parses to the same container",
                    ok && scheme == "http" && host == "127.0.0.1:6610" && path == "submodule-demo-project");
            }

            Check("a bare host is not a container",
                !RemotePageParser.TryParseBase("http://host", out _, out _, out _));
            Check("a non-URL is rejected",
                !RemotePageParser.TryParseBase(@"E:\local\folder", out _, out _, out _));
            Check("LastSegment strips .git and slashes",
                BatchRemoteDiscovery.LastSegment("http://h/p/repo.git") == "repo");
            Console.WriteLine();
        }

        // ------------------------------------------------------------ HTML parsing

        private static void PartHtmlParsing()
        {
            Console.WriteLine("--- page parsing (against a captured OneDev page) ---");

            if (!File.Exists(Fixture))
            {
                Check($"fixture present: {Fixture}", false);
                Console.WriteLine();
                return;
            }

            var html = File.ReadAllText(Fixture);
            var names = RemotePageParser.ExtractRepositoryNames(html, "submodule-demo-project");
            Console.WriteLine("    extracted: " + string.Join(", ", names));

            Check("the captured page yields all five repositories",
                names.Count == 5 &&
                names.Contains("parent-a") && names.Contains("parent-b") &&
                names.Contains("child-b") && names.Contains("child-c") && names.Contains("child-lib"));

            // Filtering of non-repository links is verified on a synthetic page, so the
            // behaviour does not depend on what the captured page happens to contain.
            var synthetic = "<html><body>" +
                "<a href=\"/proj/repo-one\">r1</a>" +
                "<a href=\"/proj/code\">code</a>" +
                "<a href=\"/proj/issues\">issues</a>" +
                "<a href=\"/proj/~projects\">p</a>" +
                "<a href=\"/proj/repo-two.git\">r2</a>" +
                "<a href=\"/other/repo-three\">not in this container</a>" +
                "</body></html>";
            var filtered = RemotePageParser.ExtractRepositoryNames(synthetic, "proj");
            Console.WriteLine("    synthetic: " + string.Join(", ", filtered));
            Check("names come back deduplicated, .git-stripped and container-scoped",
                filtered.Count == 2 && filtered[0] == "repo-one" && filtered[1] == "repo-two");
            Check("links outside the container are ignored", !filtered.Contains("repo-three"));
            Check("UI links are filtered out",
                !filtered.Contains("code") && !filtered.Contains("issues") && !filtered.Contains("~projects"));

            Console.WriteLine();
        }

        // -------------------------------------------------- discovery (hermetic)

        private static async Task PartDiscoveryHermeticAsync()
        {
            Console.WriteLine("--- remote discovery (hermetic, captured page) ---");

            var html = File.Exists(Fixture) ? File.ReadAllText(Fixture) : string.Empty;
            var discovery = new BatchRemoteDiscovery(new ContainerOnlyGit(), new FixtureFetcher(html), new StaticCredentials());

            var repos = await discovery.DiscoverAsync("http://127.0.0.1:6610/submodule-demo-project");
            Console.WriteLine($"    discovered {repos.Count}: " + string.Join(", ", repos.Select(r => r.Name)));
            foreach (var r in repos.Take(2))
                Console.WriteLine($"      {r.Name} -> {r.RemoteUrl}");

            Check("discovery lists every repository of the container", repos.Count == 5);
            Check("each entry gets a cloneable .git URL",
                repos.All(r => r.RemoteUrl.StartsWith("http://127.0.0.1:6610/submodule-demo-project/", StringComparison.Ordinal)
                            && r.RemoteUrl.EndsWith(".git", StringComparison.Ordinal)));
            Check("entries are marked as coming from a remote",
                repos.All(r => r.Source == DiscoverySource.Remote));
            Check("a URL with a trailing .git is handled the same",
                (await discovery.DiscoverAsync("http://127.0.0.1:6610/submodule-demo-project.git")).Count == 5);

            Console.WriteLine();
        }

        // --------------------------------------------------- discovery (live server)

        private static async Task PartDiscoveryLiveAsync()
        {
            Console.WriteLine("--- remote discovery (live demo server, optional) ---");

            var probe = new ProcessBatchGitRunner();
            var baseUrl = "http://127.0.0.1:6610/submodule-demo-project";

            var heads = await probe.RunAsync(null, $"ls-remote --heads {GitArgs.Q(baseUrl + "/parent-a.git")}");
            if (!heads.Ok || heads.StdOut.Trim().Length == 0)
            {
                Console.WriteLine("    SKIP: demo server not reachable (set it up with the OneDev watchdog to enable)");
                Console.WriteLine();
                return;
            }

            var discovery = new BatchRemoteDiscovery(probe, new HttpBatchFetcher(), new GitCredentialProvider());
            var repos = await discovery.DiscoverAsync(baseUrl, null, CancellationToken.None);
            Console.WriteLine($"    live discovered {repos.Count}: " + string.Join(", ", repos.Select(r => r.Name)));

            Check("live discovery finds the demo project's five repositories", repos.Count == 5);

            var single = await discovery.DiscoverAsync(baseUrl + "/parent-a.git", null, CancellationToken.None);
            Console.WriteLine($"    single-repo URL -> {single.Count}: " + string.Join(", ", single.Select(r => r.Name)));
            Check("pointing at one repository returns exactly that one",
                single.Count == 1 && single[0].Source == DiscoverySource.RemoteSingle);

            if (repos.Count > 0)
            {
                var cloneDir = Path.Combine(@"E:\ai_test\SourceGit-submodule\test\fixtures", "_p11clone-" + DateTime.Now.ToString("HHmmss"));
                try
                {
                    Directory.CreateDirectory(cloneDir);
                    var target = Path.Combine(cloneDir, "parent-a");
                    var rs = await probe.RunAsync(null, $"clone -q {GitArgs.Q(repos.First(r => r.Name == "parent-a").RemoteUrl)} {GitArgs.Q(target)}");
                    Check("a discovered URL really clones", rs.Ok && Directory.Exists(Path.Combine(target, ".git")));
                }
                finally
                {
                    TryDelete(cloneDir);
                }
            }

            Console.WriteLine();
        }

        // ------------------------------------------------------------------ helpers

        private static void TryDelete(string dir)
        {
            for (var i = 0; i < 8; i++)
            {
                try
                {
                    if (Directory.Exists(dir))
                        Directory.Delete(dir, true);
                    return;
                }
                catch (Exception)
                {
                    Thread.Sleep(400);
                }
            }
        }

        private static void Check(string what, bool ok)
        {
            _checks++;
            if (!ok)
                _fail++;
            Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {what}");
        }
    }
}
