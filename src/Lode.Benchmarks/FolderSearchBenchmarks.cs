/// <summary>
/// The search box searching a folder of repositories as a word is typed, three letters, so three
/// searches, one after another: what each waits on in each repository is git listing what it
/// doesn't ignore, as the search leaves that out. Kept is whether what git listed is kept from
/// one search to the next, while a search goes on, as a folder's search keeps it now; without,
/// each search listed every repository again, as the folder searched held nothing that kept it.
/// The repositories are listed several at once, as the search lists them. Small is the git state
/// benchmark's 30 repositories of 50 files, and Large its one of 20,000; the folder is watched,
/// as only a repository whose changes are heard is kept.
/// </summary>
[MemoryDiagnoser]
public class FolderSearchBenchmarks
{
    [Params(false, true)]
    public bool Kept { get; set; }

    [Params("Small", "Large")]
    public string Set { get; set; } = "Small";

    List<string> repos = [];

    [GlobalSetup]
    public void Setup()
    {
        repos = GitStateBenchmarks.Repos(Set);
        GitCache.Watch(Path.GetDirectoryName(repos[0])!);
        foreach (var repo in repos)
        {
            GitCache.Changes(repo);
        }
    }

    // How many paths git listed, so each listing is used.
    [Benchmark]
    public int Typed()
    {
        IDisposable? keeper = null;
        if (Kept)
        {
            keeper = GitCache.KeepSearchable();
        }

        try
        {
            var listed = 0;
            for (var search = 0; search < 3; search++)
            {
                listed += Search();
            }

            return listed;
        }
        finally
        {
            keeper?.Dispose();
        }
    }

    int Search()
    {
        var listed = 0;
        Parallel.ForEach(
            repos,
            new ParallelOptions
            {
                MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount, 2, 8)
            },
            repo =>
            {
                var scope = GitCache.Searchable(repo, () => GitScope.List(repo, Cancel.None)) ??
                            throw new($"git couldn't list {repo}");
                Interlocked.Add(ref listed, scope.Count);
            });
        return listed;
    }
}
