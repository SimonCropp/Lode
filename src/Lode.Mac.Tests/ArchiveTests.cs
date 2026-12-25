using System.IO.Compression;

/// <summary>
/// Compress, and the three ways to extract: each an action, which Edit > Undo takes back.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class ArchiveTests
{
    [Test]
    public async Task CompressMakesAZipOfWhatIsPickedNamedForTheFirstAndPicksIt()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Click("docs", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.Compress);
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, docs.zip, notes.txt, photo 2.png, photo 10.png");
        await Assert.That(window.Selected).IsEqualTo("docs.zip");
        await Assert.That(Entries(Path.Combine(window.Root, "docs.zip"))).IsEqualTo("docs/guide.md, notes.txt");
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Compress");
        await Assert.That(window.Status).IsEqualTo("Compress done");
    }

    [Test]
    public async Task ACompressUndoneSendsTheZipToTheTrash()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Run(Browser.Command.Compress);
        await window.GitDone();
        await Assert.That(window.Names).Contains("notes.zip");

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Undo));
        await window.Browser.UndoDone;

        await Assert.That(window.Names).DoesNotContain("notes.zip");
        await Assert.That(File.Exists(Path.Combine(window.Trash, "notes.zip"))).IsTrue();
        await Assert.That(window.Status).IsEqualTo("Undid compress");
    }

    [Test]
    public async Task WithNothingPickedCompressSaysSo()
    {
        using var window = Logged();

        window.Run(Browser.Command.Compress);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to compress"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ExtractAllMakesAFolderNamedForTheArchiveAndPicksIt()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        window.Click("pack.zip");

        window.Run(Browser.Command.ExtractAll);
        await window.GitDone();

        await Assert.That(window.Names).StartsWith("docs, pack, repo, ");
        await Assert.That(window.Selected).IsEqualTo("pack");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "pack", "one.txt"))).IsEqualTo("one");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "pack", "inner", "two.txt"))).IsEqualTo("two");
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Extract");
        await Assert.That(window.Status).IsEqualTo("Extract done");
    }

    [Test]
    public async Task AnExtractUndoneSendsWhatItMadeToTheTrash()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        window.Click("pack.zip");
        window.Run(Browser.Command.ExtractAll);
        await window.GitDone();

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Undo));
        await window.Browser.UndoDone;

        await Assert.That(Directory.Exists(Path.Combine(window.Root, "pack"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(window.Trash, "pack", "inner", "two.txt"))).IsTrue();
        await Assert.That(window.Names).Contains("pack.zip");
        await Assert.That(window.Status).IsEqualTo("Undid extract");
    }

    [Test]
    public async Task ExtractHerePutsWhatTheArchiveHoldsInTheFolderItIsIn()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        window.Click("pack.zip");

        window.Run(Browser.Command.ExtractHere);
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("docs, inner, repo, .hidden, build.sh, notes.txt, one.txt, pack.zip, photo 2.png, photo 10.png");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "inner", "two.txt"))).IsEqualTo("two");
    }

    // There is nobody to ask whether to replace it, so nothing is written over.
    [Test]
    public async Task ExtractedHereAFileAlreadyThereIsKeptAndTheRestExtracted()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        await File.WriteAllTextAsync(Path.Combine(window.Root, "one.txt"), "mine");
        window.Browser.Handle(new(InputKind.Command, (int) Browser.Command.Refresh));
        window.Click("pack.zip");

        window.Run(Browser.Command.ExtractHere);
        await window.GitDone();

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "one.txt"))).IsEqualTo("mine");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "inner", "two.txt"))).IsEqualTo("two");
        await Assert.That(ActionLog.Entries[0].Details).Contains("one.txt");
        await Assert.That(Directory.EnumerateDirectories(window.Root, ".Lode extracting*").Any()).IsFalse();
    }

    [Test]
    public async Task ExtractToAsksForTheFolderAndExtractsIntoIt()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        window.Click("pack.zip");
        window.Head.Chosen.Enqueue(Path.Combine(window.Root, "docs"));

        window.Run(Browser.Command.ExtractTo);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo([$"choose folder: Pick the folder to extract into. [{Path.GetFileName(window.Root)}] (Extract)"]);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "docs", "one.txt"))).IsEqualTo("one");
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "inner", "two.txt"))).IsTrue();
        await Assert.That(window.Names).DoesNotContain("one.txt");
    }

    [Test]
    public async Task ExtractToWithNoFolderPickedExtractsNothing()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        window.Click("pack.zip");

        window.Run(Browser.Command.ExtractTo);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task SeveralArchivesAreExtractedAsOneAction()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        Pack(window, "more.zip");
        window.Click("pack.zip");
        window.Click("more.zip", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.ExtractAll);
        await window.GitDone();

        await Assert.That(window.Names).StartsWith("docs, more, pack, repo, ");
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(1);
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("Extracted 2 archives");
    }

    [Test]
    public async Task WithNoArchivePickedExtractSaysSo()
    {
        using var window = Logged();
        window.Click("notes.txt");

        window.Run(Browser.Command.ExtractAll);
        window.Run(Browser.Command.ExtractTo);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to extract", "ask: Nothing to extract"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AnArchivesMenuExtractsAndAnyRowsMenuCompresses()
    {
        using var window = Logged();
        Pack(window, "pack.zip");
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.ExtractAll);

        window.RightClick("pack.zip");
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).Contains(" | - | Extract All | Extract Here | Extract to… | Compress “pack.zip” | - | Rename… | Move to Trash");
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "pack"))).IsTrue();

        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);
        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log[^1]).Contains("Copy Paths | - | Compress 2 Items | - | Rename… (greyed) | Move to Trash");
    }

    static string Entries(string zip)
    {
        using var archive = ZipFile.OpenRead(zip);
        return string.Join(", ", archive.Entries.Select(_ => _.FullName).Order(StringComparer.Ordinal));
    }

    // A zip in the folder shown, of a file and a folder with a file in it, and the folder read
    // again to show it.
    static void Pack(TestWindow window, string name)
    {
        using (var archive = ZipFile.Open(Path.Combine(window.Root, name), ZipArchiveMode.Create))
        {
            Write(archive, "one.txt", "one");
            Write(archive, "inner/two.txt", "two");
        }

        window.Browser.Handle(new(InputKind.Command, (int) Browser.Command.Refresh));
    }

    static void Write(ZipArchive archive, string name, string text)
    {
        using var writer = new StreamWriter(archive.CreateEntry(name).Open());
        writer.Write(text);
    }

    // The log of actions is the process's one, which each of these is written to.
    static TestWindow Logged([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.ReadTheLog();
        return window;
    }
}
