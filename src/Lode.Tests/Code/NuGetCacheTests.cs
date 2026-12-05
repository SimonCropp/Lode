/// <summary>
/// Purge NuGet cache. Dotnet is never run for real here, which would clear this machine's
/// caches: it is replaced with what it would say. The window tests replace it too, so these
/// take turns with them.
/// </summary>
[NotInParallel("windows")]
public class NuGetCacheTests
{
    // As the script it stands in for: dotnet nuget locals all --clear, the dotnet running Lode,
    // in the temp folder.
    [Test]
    public async Task RunsDotnetNugetLocalsAllClear()
    {
        var startInfo = NuGetCache.StartInfo();

        await Assert.That(startInfo.FileName).IsEqualTo(ToolUpdate.RunningDotnet());
        await Assert.That(Path.GetFileName(startInfo.FileName)).IsEqualTo("dotnet.exe");
        await Assert.That(startInfo.ArgumentList).IsEquivalentTo(["nuget", "locals", "all", "--clear"], CollectionOrdering.Matching);
        await Assert.That(startInfo.WorkingDirectory).IsEqualTo(Path.GetTempPath());
        await Assert.That(startInfo.CreateNoWindow).IsTrue();
    }

    // What dotnet said is the details: each cache cleared, or what it couldn't delete. A dotnet
    // that won't start fails too. The summary says how much the caches' folders shrank.
    [Test]
    public async Task Outcomes()
    {
        var run = NuGetCache.Run;
        var folders = NuGetCache.Folders;
        using var scratch = new CodeCommandsTests.Scratch();
        var packages = scratch.At("packages");
        var http = scratch.At("http-cache");
        Directory.CreateDirectory(packages);
        Directory.CreateDirectory(http);
        await File.WriteAllBytesAsync(Path.Combine(packages, "lib.dll"), new byte[3 * 1024 * 1024]);
        await File.WriteAllBytesAsync(Path.Combine(http, "list.json"), new byte[512 * 1024]);
        NuGetCache.Folders = () => [packages, http, scratch.At("missing")];
        try
        {
            NuGetCache.Run = _ =>
            {
                File.Delete(Path.Combine(packages, "lib.dll"));
                File.Delete(Path.Combine(http, "list.json"));
                return (0, "Clearing NuGet global packages folder: C:\\packages\nLocal resources cleared.");
            };
            var cleared = await NuGetCache.Purge();
            NuGetCache.Run = _ => (0, "Local resources cleared.");
            var empty = await NuGetCache.Purge();
            NuGetCache.Run = _ => (1, "Failed to delete 'C:\\packages\\verify\\lib.dll'.\nClearing local resources failed: Unable to delete one or more files.");
            var failed = await NuGetCache.Purge();
            NuGetCache.Run = _ => throw new System.ComponentModel.Win32Exception("The system cannot find the file specified.");
            var missing = await NuGetCache.Purge();

            await Verify(
                    new
                    {
                        cleared,
                        empty,
                        failed,
                        missing
                    })
                .Snapshot(
                    """
                    {
                      cleared: {
                        Succeeded: true,
                        Summary: Cleared 3.50 MB,
                        Details:
                    Clearing NuGet global packages folder: C:\packages
                    Local resources cleared.
                      },
                      empty: {
                        Succeeded: true,
                        Summary: Cleared,
                        Details: Local resources cleared.
                      },
                      failed: {
                        Succeeded: false,
                        Summary: Failed,
                        Details:
                    Failed to delete 'C:\packages\verify\lib.dll'.
                    Clearing local resources failed: Unable to delete one or more files.
                      },
                      missing: {
                        Succeeded: false,
                        Summary: Failed,
                        Details: The system cannot find the file specified.
                      }
                    }
                    """);
        }
        finally
        {
            NuGetCache.Run = run;
            NuGetCache.Folders = folders;
        }
    }

    // MSBuild and the compiler server, asked to be ended, are ended before dotnet clears, saying
    // so; without asking, nothing is ended.
    [Test]
    public async Task EndsBuildProcessesFirst()
    {
        var run = NuGetCache.Run;
        var folders = NuGetCache.Folders;
        var end = BuildProcesses.End;
        var happened = new List<string>();
        var reports = new Reports();
        var started = DateTime.Now;
        IReadOnlyList<BuildProcesses.Running> running =
        [
            new(1, started, "MSBuild"),
            new(2, started, "MSBuild")
        ];
        NuGetCache.Folders = () => [];
        NuGetCache.Run = _ =>
        {
            happened.Add("cleared");
            return (0, "Local resources cleared.");
        };
        BuildProcesses.End = ended => happened.Add($"ended {ended.Count}");
        try
        {
            var outcome = await NuGetCache.Purge(reports, running);
            await NuGetCache.Purge(reports, []);

            await Assert.That(outcome.Summary).IsEqualTo("Cleared");
            await Assert.That(happened).IsEquivalentTo(["ended 2", "cleared", "cleared"], CollectionOrdering.Matching);
            await Assert.That(reports.Lines).IsEquivalentTo(["Ending MSBuild (2)"]);
        }
        finally
        {
            NuGetCache.Run = run;
            NuGetCache.Folders = folders;
            BuildProcesses.End = end;
        }
    }

    // The caches dotnet nuget locals all --clear clears: the packages folder among them.
    [Test]
    public async Task MeasuresEachCache()
    {
        var folders = NuGetCache.Folders();

        await Assert.That(folders.Count).IsEqualTo(4);
        await Assert.That(folders[0]).IsEqualTo(NuGetCache.PackagesFolder());
    }

    // An update restores packages from the cache, so the purge waits for it to finish, saying
    // so, and runs dotnet only then.
    [Test]
    public async Task WaitsForAnUpdate()
    {
        var run = NuGetCache.Run;
        var folders = NuGetCache.Folders;
        var gate = CodeCommands.NugetGate;
        var ran = false;
        var reports = new Reports();
        NuGetCache.Folders = () => [];
        NuGetCache.Run = _ =>
        {
            ran = true;
            return (0, "Local resources cleared.");
        };
        try
        {
            Task<ActionLog.Outcome> purging;
            await gate.WaitAsync();
            try
            {
                purging = NuGetCache.Purge(reports);
                await Task.Delay(100);

                await Assert.That(ran).IsFalse();
                await Assert.That(reports.Lines).IsEquivalentTo(["Waiting for Update NuGets to finish"]);
            }
            finally
            {
                gate.Release();
            }

            var outcome = await purging;

            await Assert.That(ran).IsTrue();
            await Assert.That(outcome.Summary).IsEqualTo("Cleared");
        }
        finally
        {
            NuGetCache.Run = run;
            NuGetCache.Folders = folders;
        }
    }

    // Kept as they are made, on the thread that made them.
    sealed class Reports : IProgress<string>
    {
        public List<string> Lines { get; } = [];

        public void Report(string value) =>
            Lines.Add(value);
    }
}
