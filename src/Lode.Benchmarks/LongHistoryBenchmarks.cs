/// <summary>
/// Reading, in process, a repository of long history, as History and the status bar read it.
/// Page is the first 100 commits, as History lists them when it opens. NeverPushed is whether the
/// branch checked out, which tracks none, was ever pushed, which History asks to say what isn't.
/// State is the repository's state, as the status bar reads it whenever the repository changes,
/// how far behind upstream the fork is with it.
/// The repository has 130,000 commits on main, pushed to origin; upstream has 20,000 more, so the
/// fork is that far behind; origin has a gh-pages branch of 20,000 of its own, sharing nothing;
/// and feature, checked out, has three commits on main, never pushed. Its commit graph is written,
/// as git gc leaves it. It is made once, with git fast-import, in the temp folder, and kept for
/// the next run. Before timing, each is checked to read what it should.
/// </summary>
[MemoryDiagnoser]
public class LongHistoryBenchmarks
{
    const int mainCount = 130_000;
    const int upstreamCount = 20_000;
    const int pagesCount = 20_000;

    static readonly string folder = Path.Combine(Path.GetTempPath(), "LodeBenchmarks", "LongHistory");
    static readonly string made = Path.Combine(folder, "Repo");

    string repo = "";

    [GlobalSetup]
    public void Setup()
    {
        Create();
        repo = made;
        if (Page() != GitHistory.Page ||
            !NeverPushed() ||
            InProcessState.FromFiles(repo, Cancel.None) is not {ForkBehind: upstreamCount})
        {
            throw new($"{repo} doesn't read as made");
        }
    }

    [Benchmark]
    public int Page() =>
        InProcessHistory.Read(repo, 0, GitHistory.Page, Cancel.None)?.Count ?? -1;

    [Benchmark]
    public bool NeverPushed() =>
        InProcessHistory.NeverPushed(repo, Cancel.None) ?? false;

    // How far behind, as the state is Lode's own type, and so it is used.
    [Benchmark]
    public int State() =>
        InProcessState.FromFiles(repo, Cancel.None)?.ForkBehind ?? -1;

    static void Create()
    {
        var ready = Path.Combine(folder, "ready");
        if (File.Exists(ready))
        {
            return;
        }

        if (Directory.Exists(folder))
        {
            BenchmarkGit.Delete(folder);
        }

        Directory.CreateDirectory(made);
        BenchmarkGit.Git(made, "init", "--initial-branch=main");

        // A minute apart, from 2020-01-01; gh-pages over the same time; feature's after all.
        const long first = 1_577_836_800;
        var history = new StringBuilder();
        Commits(history, "refs/heads/main", mainCount, first, null, "M 644 inline readme.md\ndata 7\nreadme\n");
        Commits(history, "refs/remotes/upstream/main", upstreamCount, first + mainCount * 60, "refs/heads/main", null);
        Commits(history, "refs/remotes/origin/gh-pages", pagesCount, first + 30, null, "M 644 inline index.html\ndata 5\npage\n");
        Commits(history, "refs/heads/feature", 3, first + (mainCount + upstreamCount) * 60, "refs/heads/main", null);
        history.Append("reset refs/remotes/origin/main\nfrom refs/heads/main\n\n");
        HistoryBenchmarks.Import(made, history.ToString());
        BenchmarkGit.Git(made, "config", "branch.main.remote", "origin");
        BenchmarkGit.Git(made, "config", "branch.main.merge", "refs/heads/main");
        BenchmarkGit.Git(made, "symbolic-ref", "refs/remotes/upstream/HEAD", "refs/remotes/upstream/main");
        BenchmarkGit.Git(made, "symbolic-ref", "HEAD", "refs/heads/feature");
        BenchmarkGit.Git(made, "reset", "--hard", "--quiet");
        BenchmarkGit.Git(made, "gc", "--quiet");
        File.WriteAllText(ready, "");
    }

    // So many commits on the ref, a minute apart from at: the first on what from names, or
    // starting a history of its own, with what files are given.
    static void Commits(StringBuilder history, string reference, int count, long at, string? from, string? files)
    {
        for (var index = 0; index < count; index++)
        {
            history.Append($"commit {reference}\ncommitter Benchmark <benchmark@example.com> {at + index * 60L} +0000\ndata 7\nCommit\n");
            if (index != 0)
            {
                history.Append('\n');
                continue;
            }

            if (from != null)
            {
                history.Append($"from {from}\n");
            }

            history.Append(files);
            history.Append('\n');
        }
    }
}
