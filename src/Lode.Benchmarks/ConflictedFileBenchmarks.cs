/// <summary>
/// Reading what there is to commit in a repository mid merge, as Changes reads it whenever the
/// repository changes: with a conflicted file of 30 MB, a line of it changed on each side, whose
/// markers are counted, so the pane can say how many are left to settle. The repository is made
/// once, in the temp folder, and kept for the next run, its merge left unsettled.
/// </summary>
[MemoryDiagnoser]
public class ConflictedFileBenchmarks
{
    const int lineCount = 300_000;

    static readonly string folder = Path.Combine(Path.GetTempPath(), "LodeBenchmarks", "ConflictedFile");
    static readonly string made = Path.Combine(folder, "Repo");

    string repo = "";

    [GlobalSetup]
    public void Setup()
    {
        Create();
        repo = made;
        if (Read() != 1)
        {
            throw new($"{repo} doesn't read as one conflict in big.txt");
        }
    }

    // How many conflicts big.txt has, so what was read is used.
    [Benchmark]
    public int Read() =>
        GitChanges.Read(repo, Cancel.None)?.Files.Single(_ => _.Path == "big.txt").Conflict?.Markers ?? -1;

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
        BenchmarkGit.Git(made, "config", "core.autocrlf", "false");
        Write("base");
        BenchmarkGit.Commit(made, "Base");
        BenchmarkGit.Git(made, "switch", "-c", "feature");
        Write("feature");
        BenchmarkGit.Commit(made, "Feature");
        BenchmarkGit.Git(made, "switch", "main");
        Write("main");
        BenchmarkGit.Commit(made, "Main");

        // Stopped by the conflict, as it should be, so not run as BenchmarkGit runs git.
        CodeCommands.Git(made, "-c", "user.name=Benchmark", "-c", "user.email=benchmark@example.com", "merge", "feature");
        if (!File.Exists(Path.Combine(made, ".git", "MERGE_HEAD")))
        {
            throw new($"Merging feature into main in {made} left nothing to settle");
        }

        File.WriteAllText(ready, "");
    }

    // The file, its first line as each side has it, added.
    static void Write(string first)
    {
        using (var writer = new StreamWriter(Path.Combine(made, "big.txt")))
        {
            writer.Write($"{first}\n");
            var line = new string('x', 99) + "\n";
            for (var index = 1; index < lineCount; index++)
            {
                writer.Write(line);
            }
        }

        BenchmarkGit.Git(made, "add", "big.txt");
    }
}
