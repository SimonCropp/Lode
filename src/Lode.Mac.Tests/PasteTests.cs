/// <summary>
/// Edit > Copy and Edit > Paste with the rows under the keyboard: the files picked put on the
/// clipboard as files, and those on it copied into the folder shown.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class PasteTests
{
    [Test]
    public async Task CopyPutsTheFilesPickedOnTheClipboardAsFilesWithTheirPathsAsText()
    {
        using var window = TestWindow.Open();
        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));

        var build = Path.Combine(window.Root, "build.sh");
        var notes = Path.Combine(window.Root, "notes.txt");
        await Assert.That(string.Join('|', window.Head.Files)).IsEqualTo($"{build}|{notes}");
        await Assert.That(window.Head.Copied).IsEqualTo($"{build}\n{notes}");
    }

    [Test]
    public async Task WithNothingPickedCopyIsTheFoldersPathAsText()
    {
        using var window = TestWindow.Open();

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));

        await Assert.That(window.Head.Copied).IsEqualTo(window.Root);
        await Assert.That(window.Head.Files.Count).IsEqualTo(0);
    }

    [Test]
    public async Task PasteCopiesTheFilesOnTheClipboardIntoTheFolderShownAndPicksThem()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("docs", clicks: 2);

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();

        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Names).IsEqualTo("guide.md, notes.txt");
        await Assert.That(window.Selected).IsEqualTo("notes.txt");
        await Assert.That(File.Exists(Path.Combine(window.Root, "notes.txt"))).IsTrue();
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Paste");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("1 item pasted");
        await Assert.That(window.Status).IsEqualTo("Paste done");
    }

    [Test]
    public async Task OneNamedAsSomethingAlreadyThereIsKeptBesideItAsACopy()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();

        await Assert.That(window.Names).Contains("notes copy 2.txt, notes copy.txt, notes.txt");
        await Assert.That(window.Selected).IsEqualTo("notes copy 2.txt");
    }

    [Test]
    public async Task AFolderIsPastedWithAllThatIsInIt()
    {
        using var window = Logged();
        window.Click("repo");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("docs", clicks: 2);

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("repo, guide.md");
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "repo", "src", "app.cs"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "repo", "readme.md"))).IsTrue();
    }

    [Test]
    public async Task AFolderIsNotPastedIntoItselfNorIntoAFolderInsideIt()
    {
        using var window = Logged();
        window.Click("repo");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “repo” can’t be pasted into itself"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(window.Names).IsEqualTo("app.cs");
    }

    [Test]
    public async Task WithNoFilesOnTheClipboardPasteSaysSo()
    {
        using var window = Logged();
        window.Head.Text = "some words, not a path";

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to paste"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    // Copied in Finder, which the clipboard has as files, or as text in a terminal: nothing
    // but the paths of what is there, a line each.
    [Test]
    public async Task FilesCopiedElsewhereAndPathsCopiedAsTextArePastedToo()
    {
        using var window = Logged();
        var guide = Path.Combine(window.Root, "docs", "guide.md");
        window.Head.Files = [guide];

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();
        await Assert.That(window.Names).Contains("guide.md");

        window.Head.Files = [];
        window.Head.Text = $"{guide}\n{Path.Combine(window.Root, "repo", "notes.txt")}\n";
        window.Click("docs", clicks: 2);
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("guide copy.md, guide.md, notes.txt");
        await Assert.That(ActionLog.Entries[^1].Summary).IsEqualTo("2 items pasted");
    }

    [Test]
    public async Task AFileGoneSinceItWasCopiedIsNotPasted()
    {
        using var window = Logged();
        window.Head.Files = [Path.Combine(window.Root, "nowhere.txt")];

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to paste"]);
    }

    [Test]
    public async Task TheFoldersMenuHasPasteWhileThereAreFilesToPaste()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Head.MenuAnswers.Enqueue(MenuEntry.Paste);

        window.RightClickAt(new(window.Browser.Size.Width - 40, window.Browser.Size.Height - 60));
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).StartsWith("menu: New Folder… | Paste | Move Items Here | - | Reveal in Finder");
        await Assert.That(window.Names).Contains("notes copy.txt");
    }

    [Test]
    public async Task ANameThatIsTakenGetsTheNextCopyOfItFree()
    {
        using var window = TestWindow.Open();
        var root = window.Root;
        window.File("notes copy.txt", 1);
        window.Folder("docs copy");

        await Assert.That(Path.GetFileName(FilePaste.Free(root, "fresh.txt"))).IsEqualTo("fresh.txt");
        await Assert.That(Path.GetFileName(FilePaste.Free(root, "notes.txt"))).IsEqualTo("notes copy 2.txt");
        await Assert.That(Path.GetFileName(FilePaste.Free(root, "docs"))).IsEqualTo("docs copy 2");
        await Assert.That(Path.GetFileName(FilePaste.Free(root, ".hidden"))).IsEqualTo(".hidden copy");
        await Assert.That(Path.GetFileName(FilePaste.Free(root, "build.sh"))).IsEqualTo("build copy.sh");
    }

    // The log of actions is the process's one, which a paste is written to.
    static TestWindow Logged([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.ReadTheLog();
        return window;
    }
}
