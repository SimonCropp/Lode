/// <summary>
/// Reading the diff of a new text file of 200 MB, more than the 70 MB a diff is shown up to, as
/// the diff over the folder list reads one picked, to be told it is too big to show. The
/// repository is made once, in the temp folder, and kept for the next run, the file in it not yet
/// added.
/// </summary>
[MemoryDiagnoser]
[InvocationCount(1)]
[WarmupCount(1)]
[IterationCount(5)]
public class BigDiffBenchmarks
{
    const int lineCount = 2_000_000;

    static readonly string folder = Path.Combine(Path.GetTempPath(), "LodeBenchmarks", "BigDiff");
    static readonly string made = Path.Combine(folder, "Repo");

    string repo = "";

    [GlobalSetup]
    public void Setup()
    {
        Create();
        repo = made;
        if (!Read())
        {
            throw new($"big.txt in {repo} doesn't read as too big to show");
        }
    }

    // Whether it is too big to show, as it is, so what was read is used.
    [Benchmark]
    public bool Read() =>
        GitFileDiff.Read(new(repo, new("big.txt", null, GitChange.Untracked)), false, false, Cancel.None) is UnrenderableDiff;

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
        File.WriteAllText(Path.Combine(made, "readme.md"), "readme\n");
        BenchmarkGit.Git(made, "add", ".");
        BenchmarkGit.Commit(made, "Initial");
        using (var writer = new StreamWriter(Path.Combine(made, "big.txt")))
        {
            var line = new string('x', 99) + "\n";
            for (var index = 0; index < lineCount; index++)
            {
                writer.Write(line);
            }
        }

        File.WriteAllText(ready, "");
    }
}
