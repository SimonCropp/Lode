/// <summary>
/// The MSBuild and compiler processes a build leaves running, which Purge NuGet cache offers to
/// end. Only processes the tests start themselves are ended.
/// </summary>
public class BuildProcessesTests
{
    // A dotnet running a node a build left, or the compiler server, is one; dotnet running
    // anything else, a build still going or an app, isn't.
    [Test]
    public Task WhichServerADotnetRuns()
    {
        string?[] commandLines =
        [
            "\"C:\\Program Files\\dotnet\\dotnet.exe\" \"C:\\Program Files\\dotnet\\sdk\\11.0.100\\MSBuild.dll\" -nologo -nodemode:1 -nodeReuse:true -low:false",
            "\"C:\\Program Files\\dotnet\\dotnet.exe\" exec \"C:\\Program Files\\dotnet\\sdk\\11.0.100\\Roslyn\\bincore\\VBCSCompiler.dll\" \"-pipename:abc\"",
            "\"C:\\Program Files\\dotnet\\dotnet.exe\" build",
            "dotnet App.dll",
            null
        ];

        return Verify(commandLines.ToDictionary(_ => _ ?? "(no command line)", _ => BuildProcesses.ServerIn(_) ?? "(none)"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  "C:\Program Files\dotnet\dotnet.exe" "C:\Program Files\dotnet\sdk\11.0.100\MSBuild.dll" -nologo -nodemode:1 -nodeReuse:true -low:false: MSBuild,
                  "C:\Program Files\dotnet\dotnet.exe" exec "C:\Program Files\dotnet\sdk\11.0.100\Roslyn\bincore\VBCSCompiler.dll" "-pipename:abc": VBCSCompiler,
                  "C:\Program Files\dotnet\dotnet.exe" build: (none),
                  dotnet App.dll: (none),
                  (no command line): (none)
                }
                """);
    }

    // Read from the process itself, as Task Manager shows it.
    [Test]
    public async Task ReadsACommandLine()
    {
        var commandLine = BuildProcesses.CommandLine(Environment.ProcessId);

        await Assert.That(commandLine).Contains("Lode.Tests");
        await Assert.That(BuildProcesses.CommandLine(-1)).IsNull();
    }

    // Each kind once, with how many where there are several.
    [Test]
    public async Task DescribesWhatIsRunning()
    {
        var started = DateTime.Now;
        IReadOnlyList<BuildProcesses.Running> running =
        [
            new(1, started, "VBCSCompiler"),
            new(2, started, "MSBuild"),
            new(3, started, "MSBuild"),
            new(4, started, "MSBuild")
        ];

        await Assert.That(BuildProcesses.Describe(running)).IsEqualTo("MSBuild (3), VBCSCompiler");
    }

    // Ended, and gone once End returns. One whose id has since gone to another process, which
    // started at another time, is left alone. The purge tests replace End, so take turns with
    // this.
    [Test]
    [NotInParallel("windows")]
    public async Task EndsWhatWasFound()
    {
        using var ended = Wait();
        using var reused = Wait();
        try
        {
            BuildProcesses.End(
            [
                new(ended.Id, ended.StartTime, "MSBuild"),
                new(reused.Id, reused.StartTime.AddSeconds(-1), "MSBuild")
            ]);

            await Assert.That(ended.HasExited).IsTrue();
            await Assert.That(reused.HasExited).IsFalse();
        }
        finally
        {
            reused.Kill();
        }
    }

    static Process Wait() =>
        Process.Start(
            new ProcessStartInfo("ping", "-n 60 127.0.0.1")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            })!;
}
