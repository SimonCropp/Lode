/// <summary>
/// What Core does through the operating system, on whichever one the tests are run on: the
/// parts that were written for Windows alone, and take another road everywhere else.
/// </summary>
public class PlatformTests
{
    // Off Windows the two launches meet over a socket in the temp folder, where on Windows it
    // is a named pipe.
    [Test]
    public async Task ASecondLaunchHandsItsFoldersToTheFirst()
    {
        var name = $"lode-test-{Guid.NewGuid():N}"[..24];
        using var first = new SingleInstance(name);
        await Assert.That(first.IsFirst).IsTrue();
        first.Listen();
        var received = new TaskCompletionSource<string[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        first.HandTo(_ => received.TrySetResult(_));

        using var second = new SingleInstance(name);
        await Assert.That(second.IsFirst).IsFalse();
        string[] paths = [Path.Combine(Path.GetTempPath(), "one"), Path.Combine(Path.GetTempPath(), "two with a space")];
        await Assert.That(second.TryHandOff(paths)).IsTrue();

        var got = await received.Task.WaitAsync(TimeSpan.FromSeconds(20));
        await Assert.That(got).IsEquivalentTo(paths);
    }

    // The MCP server answers on the standard streams it was started with, which it takes for
    // itself and points everything else away from: at NUL on Windows, at /dev/null elsewhere.
    [Test]
    public async Task TheMcpServerAnswersOverStandardStreams()
    {
        var startInfo = new ProcessStartInfo("dotnet", [Path.Combine(AppContext.BaseDirectory, "Lode.dll"), "--mcp"])
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        using var process = Process.Start(startInfo)!;
        // Read as it comes, so a server that logs a lot never waits on a full pipe.
        var errors = process.StandardError.ReadToEndAsync();
        try
        {
            await process.StandardInput.WriteLineAsync(
                """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2024-11-05","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
            await process.StandardInput.FlushAsync();
            var line = await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60));

            using var answer = JsonDocument.Parse(line!);
            var name = answer.RootElement.GetProperty("result").GetProperty("serverInfo").GetProperty("name").GetString();
            await Assert.That(name).IsEqualTo("Lode");

            // Its input closed is its cue to end.
            process.StandardInput.Close();
            await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(30));
            await Assert.That(process.ExitCode).IsEqualTo(0);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(true);
            }
        }
    }

    // What Lode reads of a repository from its files is what git says of it, on a file system
    // whose paths have / in them and whose names differ by case. Only with core.fileMode off,
    // as git for Windows sets it: with it on, as it is in a repository made on a Mac, whether a
    // file runs is part of what has changed, which Lode leaves to git to say.
    [Test]
    public async Task ARepositoryReadFromItsFilesIsAsGitSaysItIs()
    {
        var repo = Path.Combine(Path.GetTempPath(), "LodeMacTests", "PlatformTests.Repository");
        if (Directory.Exists(repo))
        {
            ClearReadOnly(repo);
            Directory.Delete(repo, true);
        }

        Directory.CreateDirectory(Path.Combine(repo, "src"));
        Git(repo, "init", "--quiet", "--initial-branch=main");
        Git(repo, "config", "user.name", "Lode Tests");
        Git(repo, "config", "user.email", "tests@lode.invalid");
        Git(repo, "config", "commit.gpgsign", "false");
        Git(repo, "config", "core.fileMode", "false");
        await File.WriteAllTextAsync(Path.Combine(repo, "readme.md"), "one\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "src", "app.cs"), "class App;\n");
        Git(repo, "add", ".");
        Git(repo, "commit", "--quiet", "-m", "first");
        await File.WriteAllTextAsync(Path.Combine(repo, "readme.md"), "one\ntwo\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "src", "new.cs"), "class New;\n");
        File.Delete(Path.Combine(repo, "src", "app.cs"));
        const string changes = "readme.md Modified, src/app.cs Deleted, src/new.cs Untracked";

        var fromGit = GitState.FromGit(repo, CancellationToken.None);
        var fromFiles = InProcessState.FromFiles(repo, CancellationToken.None);

        await Assert.That(fromGit).IsNotNull();
        await Assert.That(fromFiles).IsNotNull();
        await Assert.That(fromFiles!.Branch).IsEqualTo("main");
        await Assert.That(Describe(fromFiles)).IsEqualTo(changes);
        await Assert.That(Describe(fromGit!)).IsEqualTo(changes);

        // With it on, the files are not read here, and what the window is told is still git's.
        Git(repo, "config", "core.fileMode", "true");
        await Assert.That(InProcessState.FromFiles(repo, CancellationToken.None)).IsNull();
        var reading = GitReading.Read(Path.Combine(repo, "src"), InProcessState.FromFaster);
        await Assert.That(reading.Repo).IsEqualTo(repo);
        await Assert.That(Describe(reading.State!)).IsEqualTo(changes);

        // And the Git column says so of each file, through the same paths.
        var added = new FileEntry("new.cs", Path.Combine(repo, "src", "new.cs"), false, 11, default, FileAttributes.Normal);
        await Assert.That(reading.Cells.Change(added)).IsEqualTo(GitChange.Untracked);
    }

    static string Describe(GitState state) =>
        string.Join(", ", state.Files.OrderBy(_ => _.Path, StringComparer.Ordinal).Select(_ => $"{_.Path} {_.Change}"));

    static void Git(string repo, params string[] arguments)
    {
        var startInfo = new ProcessStartInfo("git", arguments)
        {
            WorkingDirectory = repo,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false
        };
        using var process = Process.Start(startInfo)!;
        var errors = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"git {string.Join(' ', arguments)} failed: {errors}");
        }
    }

    // Git's objects are read only, which on Windows is enough to stop a folder being deleted.
    static void ClearReadOnly(string folder)
    {
        foreach (var file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
        {
            File.SetAttributes(file, FileAttributes.Normal);
        }
    }

    [Test]
    public async Task NamesAreOrderedWithTheirNumbersAsNumbers()
    {
        string[] names = ["file 10.txt", "File 2.txt", "file 1.txt", "b.txt", "A.txt", ".config"];

        var ordered = names.Order(Comparer<string>.Create(NaturalOrder.Compare));

        await Assert.That(string.Join(", ", ordered)).IsEqualTo(".config, A.txt, b.txt, file 1.txt, File 2.txt, file 10.txt");
    }

    [Test]
    public async Task TheHeadForThisMachineIsLookedForByItsRuntime()
    {
        var mac = HeadLocator.Rids("osx-arm64", Architecture.Arm64, "osx");
        await Assert.That(mac.First()).IsEqualTo("osx-arm64");

        // A distribution's own identifier falls back to the one the heads are published for.
        var linux = HeadLocator.Rids("ubuntu.24.04-x64", Architecture.X64, "linux");
        await Assert.That(linux).Contains("linux-x64");
    }

    // A package built before the Mac window's renderer was has no head for a Mac in it, where
    // being told Lode has a window for macOS would only send its reader looking for it.
    [Test]
    public async Task WithNoHeadToStartTheLauncherSaysWhatIsTrueOfTheSystem()
    {
        await Assert.That(Launcher.NoHead("osx-arm64", true))
            .IsEqualTo("This build of Lode has no window for this system (osx-arm64) in it. lode --mcp runs all the same.");
        await Assert.That(Launcher.NoHead("linux-x64", false))
            .IsEqualTo("Lode has no window for this system (linux-x64): it has one for Windows and one for macOS. lode --mcp runs here all the same.");
    }
}
