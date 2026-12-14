/// <summary>
/// Which programs have a folder open, found from the handles each has. Only processes the tests
/// start themselves are looked for.
/// </summary>
public class InUseTests
{
    // A command prompt in a folder has it open, as the folder it is in, and so stops it being
    // deleted, though it has no file in it open.
    [Test]
    public async Task FindsAProgramInTheFolder()
    {
        using var fixture = Fixture.Create();
        using var prompt = Prompt(fixture.At("Source"));
        try
        {
            var holders = InUse.FindHolders([fixture.At("Source")]);

            await Assert.That(holders.Select(_ => _.Id)).Contains(prompt.Id);
            var holder = holders.Single(_ => _.Id == prompt.Id);
            await Assert.That(holder.Build).IsFalse();
            await Assert.That(holder.Name).IsEqualTo("Windows Command Processor");
        }
        finally
        {
            End(prompt);
        }
    }

    // In a folder beneath it, it stops the one above being moved just the same.
    [Test]
    public async Task FindsAProgramInAFolderBeneath()
    {
        using var fixture = Fixture.Create();
        using var prompt = Prompt(fixture.At("Source"));
        try
        {
            var holders = InUse.FindHolders([fixture.Root]);

            await Assert.That(holders.Select(_ => _.Id)).Contains(prompt.Id);
        }
        finally
        {
            End(prompt);
        }
    }

    // One in the folder beside it has nothing of this one's open, however alike their names.
    [Test]
    public async Task LeavesOutAProgramElsewhere()
    {
        using var fixture = Fixture.Create();
        Directory.CreateDirectory(fixture.At("Sourced"));
        using var prompt = Prompt(fixture.At("Sourced"));
        try
        {
            var holders = InUse.FindHolders([fixture.At("Source")]);

            await Assert.That(holders.Select(_ => _.Id)).DoesNotContain(prompt.Id);
        }
        finally
        {
            End(prompt);
        }
    }

    // The test's own files are open in the test, which is Lode here, and Lode's own are let go
    // of for the operation rather than asked about.
    [Test]
    public async Task LeavesOutItself()
    {
        using var fixture = Fixture.Create();
        using var open = File.OpenRead(fixture.At("notes.aleph"));

        var holders = InUse.FindHolders([fixture.Root]);

        await Assert.That(holders.Select(_ => _.Id)).DoesNotContain(Environment.ProcessId);
    }

    // Each kind once, with how many where there are several, and those a build left picked out
    // to end.
    [Test]
    public async Task DescribesWhatHasItOpen()
    {
        var started = DateTime.Now;
        IReadOnlyList<InUse.Holder> holders =
        [
            new(1, started, "Windows Terminal", false),
            new(2, started, "MSBuild", true),
            new(3, started, "MSBuild", true),
            new(4, started, "VBCSCompiler", true)
        ];

        await Assert.That(InUse.Describe(holders)).IsEqualTo("MSBuild (2), VBCSCompiler, Windows Terminal");
        await Assert.That(InUse.Endable(holders).Select(_ => _.Id)).IsEquivalentTo([2, 3, 4]);
    }

    // Waits to be told to go, in the folder, with a window nobody sees.
    static Process Prompt(string folder)
    {
        var startInfo = new ProcessStartInfo("cmd.exe", "/k")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = folder
        };
        var process = Process.Start(startInfo)!;

        // Its prompt, by which time it is in the folder.
        process.StandardOutput.Read();
        return process;
    }

    static void End(Process process)
    {
        process.Kill();
        process.WaitForExit(TimeSpan.FromSeconds(10));
    }
}
