/// <summary>
/// How the package manager is started, with a script standing in for it: nothing is installed.
/// In the npm lane, as the other npm tests replace what runs it: beside one of them the script
/// would not be run, and would be counted among what that test started.
/// </summary>
[NotInParallel("npm")]
public class NpmTests
{
    // npm, pnpm and yarn are .cmd scripts, which Windows runs with cmd, and cmd can't have a
    // folder on a share as the one it is in: it said so and ran the script in C:\Windows, where
    // the install failed, after the package.json files had been written. On a share, cmd is
    // started with a folder it can be in, and goes to the share by pushd, which gives it a
    // drive letter for as long as the script runs. Whatever the folder's name holds.
    [Test]
    public async Task AScriptIsRunInAFolderOnAShare()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var folder = scratch.At("has & 100% (odd) ^name");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "package.json"), "{}");
        var script = scratch.At("tools & more", "npm.cmd");
        Directory.CreateDirectory(Path.GetDirectoryName(script)!);
        await File.WriteAllTextAsync(script, "@echo off\r\nif exist package.json (echo found) else (echo missing)\r\necho [%~1] [%~2]\r\nexit /b 3\r\n");
        var share = $@"\\localhost\{folder[0]}${folder[2..]}";

        var startInfo = Npm.StartInfo(script, share, "run", "two words");
        var local = Npm.StartInfo(script, folder, "install");
        var program = Npm.StartInfo(@"C:\Program Files\nodejs\bun.exe", share, "install");

        await Assert.That(Directory.Exists(startInfo.WorkingDirectory)).IsTrue();
        await Assert.That(startInfo.WorkingDirectory).DoesNotStartWith(@"\\");
        await Assert.That((local.FileName, local.WorkingDirectory)).IsEqualTo((script, folder));
        await Assert.That((program.FileName, program.WorkingDirectory)).IsEqualTo((@"C:\Program Files\nodejs\bun.exe", share));

        // Run for real where this machine shares its drive, as Windows does to its administrators.
        if (!Directory.Exists(share))
        {
            return;
        }

        var (exitCode, output) = Npm.Run(startInfo);

        await Assert.That(output.ReplaceLineEndings("\n")).IsEqualTo("found\n[run] [two words]");
        await Assert.That(exitCode).IsEqualTo(3);
    }
}
