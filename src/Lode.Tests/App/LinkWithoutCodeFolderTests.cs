/// <summary>
/// A repository link opened with no code folder to look in, and links handed on to the app they
/// were for, as Windows would have before Lode took them over, against a throwaway key standing
/// in for the classes, with the apps Windows has for them made up.
/// </summary>
// MessageBoxes is swapped, which is every window test's too.
[NotInParallel("windows")]
public class LinkWithoutCodeFolderTests
{
    const string lodeLink = "x-github-client://openRepo/https://github.com/SimonCropp/Lode";

    // No code folder chosen, or one gone, it says why it can't look, and offers the link to the
    // app it was for, opening it there only if asked. Its app missing, it says so instead. Nothing
    // is cloned, so there is nothing to open in Lode.
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task SaysWhyAndOffersTheApp(bool chosen)
    {
        using var scratch = new RegistryScratch();
        var link = RepositoryLink.Parse(lodeLink)!;
        string? codeFolder = null;
        var why = "No code folder is chosen, so Lode can't look for SimonCropp/Lode. Choose one on the Code page of Options.";
        if (chosen)
        {
            codeFolder = Path.Combine(Path.GetTempPath(), "LodeTests", $"Gone.{Guid.NewGuid():N}");
            why = $"Lode can't find the code folder, {codeFolder}, to look for SimonCropp/Lode in. Choose another on the Code page of Options.";
        }

        var asked = new List<string>();
        var answer = DialogResult.No;
        var showing = MessageBoxes.Showing;
        MessageBoxes.Showing = (_, text, _, _, _, _) =>
        {
            asked.Add(text);
            return answer;
        };
        try
        {
            var declined = Program.NotInCodeFolder(link, codeFolder, scratch.Links());
            answer = DialogResult.Yes;
            var accepted = Program.NotInCodeFolder(link, codeFolder, scratch.Links());
            var noApp = Program.NotInCodeFolder(link, codeFolder, WithApp(scratch, null));

            await Assert.That((declined, accepted, noApp)).IsEqualTo(((string?) null, (string?) null, (string?) null));
        }
        finally
        {
            MessageBoxes.Showing = showing;
        }

        // The app is made up, so the one asked for wouldn't start.
        await Assert.That(asked).IsEquivalentTo(
            [
                $"{why}\n\nOpen the link in GitHub Desktop instead?".ReplaceLineEndings(),
                $"{why}\n\nOpen the link in GitHub Desktop instead?".ReplaceLineEndings(),
                "GitHub Desktop wouldn't start.",
                $"{why}\n\nGitHub Desktop isn't there to open the link instead.".ReplaceLineEndings()
            ],
            CollectionOrdering.Matching);
    }

    // Handed on, the link goes to the app as the one argument it was. Not where there is no app,
    // nor one that won't start, nor back to Lode, which would only ask again.
    [Test]
    public async Task HandsTheLinkToTheApp()
    {
        using var scratch = new RegistryScratch();
        var written = Path.Combine(Path.GetTempPath(), "LodeTests", $"Forwarded.{Guid.NewGuid():N}.txt");
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        var link = RepositoryLink.Parse(lodeLink)!;
        Directory.CreateDirectory(Path.GetDirectoryName(written)!);
        try
        {
            var started = link.Forward(WithApp(scratch, $"\"{cmd}\" /c echo %1> \"{written}\""));
            await Pump.Until(() => TryRead(written) is { Length: > 0 });

            await Assert.That(started).IsTrue();
            await Assert.That(TryRead(written)!.Trim().Trim('"')).IsEqualTo(lodeLink);
            await Assert.That(link.Forward(WithApp(scratch, null))).IsFalse();
            await Assert.That(link.Forward(WithApp(scratch, "\"C:\\Apps\\Missing.exe\" \"%1\""))).IsFalse();
            await Assert.That(link.Forward(WithApp(scratch, "\"C:\\Tools\\lode.exe\" \"%1\""))).IsFalse();
            await Assert.That(link.Forward(WithApp(scratch, "\"C:\\dotnet\\dotnet.exe\" \"C:\\Tools\\Lode.dll\" \"%1\""))).IsFalse();
        }
        finally
        {
            File.Delete(written);
        }
    }

    // The links for the scratch classes, Windows having command for every app's links, or none.
    static RepositoryLinks WithApp(RegistryScratch scratch, string? command) =>
        new(
            scratch.ClassesPath,
            "\"C:\\Tools\\lode.exe\"",
            $@"{scratch.Root}\Associations",
            (_, what) => what == NativeMethods.AssocCommand ? command : "GitHub Desktop");

    static string? TryRead(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
    }
}
