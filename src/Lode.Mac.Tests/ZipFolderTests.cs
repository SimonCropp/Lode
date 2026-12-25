using System.Formats.Tar;
using System.IO.Compression;

/// <summary>
/// A zip gone into as a folder: listed, gone through, opened and copied from, and not changed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class ZipFolderTests
{
    static readonly DateTimeOffset written = new(2025, 6, 1, 10, 0, 0, TimeSpan.Zero);

    // pack.zip in a folder of the test's: a file, a folder with a file and a folder in it, and
    // a zip of one file. The folder shown is read again, to list it.
    internal static string Pack(TestWindow window, string relative = "pack.zip")
    {
        var path = Path.Combine(window.Root, relative);
        using (var archive = ZipFile.Open(path, ZipArchiveMode.Create))
        {
            Write(archive, "readme.txt", "hello");
            Write(archive, "src/app.cs", "class App;");
            Write(archive, "src/deep/notes.md", "# Notes");
            var nested = archive.CreateEntry("inner.zip");
            nested.LastWriteTime = written;
            using var inner = new ZipArchive(nested.Open(), ZipArchiveMode.Create);
            Write(inner, "in.txt", "in");
        }

        window.Run(Browser.Command.Refresh);
        return path;
    }

    static void Write(ZipArchive archive, string name, string text)
    {
        var entry = archive.CreateEntry(name);
        entry.LastWriteTime = written;
        using var writer = new StreamWriter(entry.Open());
        writer.Write(text);
    }

    // Into pack.zip, as a double click goes.
    static string Inside(TestWindow window)
    {
        var path = Pack(window);
        window.Click("pack.zip", clicks: 2);
        return path;
    }

    [Test]
    public async Task ADoubleClickGoesIntoAZipAsAFolder()
    {
        using var window = TestWindow.Open();
        Pack(window);

        window.Click("pack.zip", clicks: 2);

        await Assert.That(window.Where).IsEqualTo("pack.zip");
        await Assert.That(window.Names).IsEqualTo("src, inner.zip, readme.txt");
        await Assert.That(window.Tab.Title).IsEqualTo("pack.zip");
        await Assert.That(window.Tab.Problem).IsNull();
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task AFolderInItIsGoneIntoAndUpComesBackOutOfTheZip()
    {
        using var window = TestWindow.Open();
        Inside(window);

        window.Click("src", clicks: 2);
        window.Click("deep", clicks: 2);
        await Assert.That(window.Where).IsEqualTo("pack.zip/src/deep");
        await Assert.That(window.Names).IsEqualTo("notes.md");

        window.Run(Browser.Command.Up);
        window.Run(Browser.Command.Up);
        await Assert.That(window.Where).IsEqualTo("pack.zip");
        await Assert.That(window.Selected).IsEqualTo("src");

        window.Run(Browser.Command.Up);
        await Assert.That(window.Where).IsEqualTo(".");
        await Assert.That(window.Selected).IsEqualTo("pack.zip");

        window.Run(Browser.Command.Back);
        await Assert.That(window.Where).IsEqualTo("pack.zip");
    }

    [Test]
    public async Task AFileInItIsOpenedFromACopyExtracted()
    {
        using var window = TestWindow.Open();
        Inside(window);

        window.Click("readme.txt", clicks: 2);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: readme.txt"]);
        var opened = window.Head.Opened[0];
        await Assert.That(opened).StartsWith(Zip.TempRoot);
        await Assert.That(await File.ReadAllTextAsync(opened)).IsEqualTo("hello");
        await Assert.That(window.Where).IsEqualTo("pack.zip");
    }

    [Test]
    public async Task EveryFilePickedIsOpenedAndNoFolder()
    {
        using var window = TestWindow.Open();
        Inside(window);
        window.Click("src");
        window.Click("readme.txt", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.Open);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: readme.txt"]);
        await Assert.That(window.Where).IsEqualTo("pack.zip");
    }

    [Test]
    public async Task AZipInTheZipIsGoneIntoWhereItWasExtractedTo()
    {
        using var window = TestWindow.Open();
        Inside(window);

        window.Click("inner.zip", clicks: 2);

        await Assert.That(window.Tab.Folder).StartsWith(Zip.TempRoot);
        await Assert.That(window.Tab.Title).IsEqualTo("inner.zip");
        await Assert.That(window.Names).IsEqualTo("in.txt");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task CopyPutsTheCopiesExtractedOnTheClipboard()
    {
        using var window = TestWindow.Open();
        Inside(window);
        window.Click("src");
        window.Click("readme.txt", modifiers: InputModifiers.Command);

        window.Browser.Run(MenuEntry.Copy);

        var copied = window.Head.ClipboardFiles();
        await Assert.That(string.Join(", ", copied.Select(Path.GetFileName))).IsEqualTo("src, readme.txt");
        await Assert.That(copied.All(static _ => _.StartsWith(Zip.TempRoot))).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(copied[0], "deep", "notes.md"))).IsEqualTo("# Notes");
        await Assert.That(await File.ReadAllTextAsync(copied[1])).IsEqualTo("hello");
    }

    // What is copied from a zip is pasted like any files: into a folder on disk.
    [Test]
    public async Task WhatIsCopiedFromAZipIsPastedIntoAFolder()
    {
        using var window = TestWindow.Open();
        window.ReadTheLog();
        Inside(window);
        window.Click("readme.txt");
        window.Browser.Run(MenuEntry.Copy);

        window.Run(Browser.Command.Up);
        window.Click("docs", clicks: 2);
        window.Browser.Run(MenuEntry.Paste);
        await window.ActionsDone();

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(window.Root, "docs", "readme.txt"))).IsEqualTo("hello");
    }

    [Test]
    public async Task NothingIsChangedInAZip()
    {
        using var window = TestWindow.Open();
        var zip = Inside(window);
        var before = await File.ReadAllBytesAsync(zip);
        window.Head.CopyFiles([Path.Combine(window.Root, "notes.txt")]);
        window.Click("readme.txt");

        window.Run(Browser.Command.NewFolder);
        window.Run(Browser.Command.Rename);
        window.Run(Browser.Command.Trash);
        window.Run(Browser.Command.Compress);
        window.Run(Browser.Command.ExtractAll);
        window.Run(Browser.Command.Terminal);
        window.Run(Browser.Command.PinFolder);
        window.Run(Browser.Command.FindInFiles);
        window.Browser.Run(MenuEntry.Paste);
        window.Run(Browser.Command.MoveHere);

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await File.ReadAllBytesAsync(zip)).IsEquivalentTo(before);
        await Assert.That(window.Names).IsEqualTo("src, inner.zip, readme.txt");
        await Assert.That(window.Settings.PinnedFolders).IsEmpty();
        await Assert.That(window.Titles).DoesNotContain("Find Results");
    }

    [Test]
    public async Task ItsRowsMenuHasWhatCanBeDoneThere()
    {
        using var window = TestWindow.Open();
        Inside(window);

        window.RightClick("readme.txt");
        window.RightClick("src");
        window.Click("readme.txt", modifiers: InputModifiers.Command);
        window.RightClick("src");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Open | - | Copy | Copy Path",
            "menu: Open | Open in New Tab | - | Copy | Copy Path",
            "menu: Open | Open in New Tab | - | Copy | Copy Paths"
        ]);
    }

    [Test]
    public async Task TheListsMenuRevealsTheZipItself()
    {
        using var window = TestWindow.Open();
        Inside(window);
        window.Click("src", clicks: 2);
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.Reveal);

        window.RightClickAt(new(700, 500));

        await Assert.That(window.Head.Log[0]).StartsWith("menu: Reveal the Zip in Finder | Copy Path | - | Show Hidden Files (ticked) | Refresh | - | as Icons | as List (ticked) | - | Sort By");
        await Assert.That(window.Head.Log[1]).IsEqualTo("reveal: pack.zip");
    }

    // A zip in a repository is no folder of it: the tab has no repository, and so no branch,
    // no state and no git command.
    [Test]
    public async Task AZipInARepositoryHasNoneOfItsGit()
    {
        using var window = TestWindow.Open();
        Pack(window, Path.Combine("repo", "pack.zip"));
        window.Click("repo", clicks: 2);
        await Assert.That(window.Tab.Git.Repo).IsNotNull();

        window.Click("pack.zip", clicks: 2);
        window.Run(Browser.Command.Fetch);
        window.Run(Browser.Command.Commit);
        window.Run(Browser.Command.ShowChanges);

        await Assert.That(window.Where).IsEqualTo("repo/pack.zip");
        await Assert.That(window.Tab.Git.Repo).IsNull();
        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(window.Browser.Pane).IsEqualTo(Browser.GitPane.None);
    }

    [Test]
    public async Task NothingIsDraggedOutOfAZipOrDroppedIntoOne()
    {
        using var window = TestWindow.Open();
        Inside(window);
        var notes = Path.Combine(window.Root, "notes.txt");

        window.Press("readme.txt");
        await Assert.That(window.Held).IsEqualTo("");

        await Assert.That(window.DragOver(notes, new(700, 500))).IsEqualTo(DropKind.None);
        await Assert.That(window.DragOver(notes, window.Find("src"))).IsEqualTo(DropKind.None);
    }

    [Test]
    public async Task ATabClosedInAZipIsReopenedThere()
    {
        using var window = TestWindow.Open();
        Inside(window);
        window.Click("src", clicks: 2);
        window.Run(Browser.Command.NewTab);
        window.Run(Browser.Command.PreviousTab);
        window.Run(Browser.Command.CloseTab);

        window.Run(Browser.Command.ReopenClosedTab);

        await Assert.That(window.Where).IsEqualTo("pack.zip/src");
        await Assert.That(window.Names).IsEqualTo("deep, app.cs");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    [Test]
    public async Task TabsInAZipAreThereWhenLodeIsNextOpened()
    {
        using var window = TestWindow.Open();
        Inside(window);
        window.Click("src", clicks: 2);

        window.Browser.Remember(new(10, 20, 900, 600));
        var again = new Browser(window.Head, Work.Inline, window.Settings, [], window.Root, static (_, _) => null);
        again.Open([]);

        await Assert.That(again.Tab.Folder).IsEqualTo(Path.Combine(window.Root, "pack.zip", "src"));
        await Assert.That(string.Join(", ", again.Tab.Entries.Select(static _ => _.Name))).IsEqualTo("deep, app.cs");
    }

    [Test]
    public async Task GoToFolderTakesAPathInAZip()
    {
        using var window = TestWindow.Open();
        var zip = Pack(window);
        window.Head.PromptAnswers.Enqueue(Path.Combine(zip, "src", "deep"));
        window.Run(Browser.Command.GoTo);
        await Assert.That(window.Where).IsEqualTo("pack.zip/src/deep");

        // A file of it is shown in its folder.
        window.Head.PromptAnswers.Enqueue(Path.Combine(zip, "src", "app.cs"));
        window.Run(Browser.Command.GoTo);
        await Assert.That(window.Where).IsEqualTo("pack.zip/src");
        await Assert.That(window.Selected).IsEqualTo("app.cs");

        window.Head.PromptAnswers.Enqueue(Path.Combine(zip, "nowhere"));
        window.Run(Browser.Command.GoTo);
        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: There is nothing at that path");
    }

    // Nothing beneath is on disk to look through: the box filters what the folder lists.
    [Test]
    public async Task TheSearchBoxFiltersWhatTheZipsFolderLists()
    {
        using var window = TestWindow.Open();
        Inside(window);

        window.Run(Browser.Command.Search);
        window.Type("read");

        await Assert.That(window.Names).IsEqualTo("readme.txt");
        await Assert.That(window.Svg()).Contains(">1 found<");
        await Assert.That(window.Tab.Searching).IsFalse();
    }

    [Test]
    public async Task ATextFileInItIsEditedFromACopyExtracted()
    {
        using var window = TestWindow.Open();
        window.Browser.Editors = new(["/Applications"], static _ => _ == "/Applications/Zed.app");
        Inside(window);
        window.Click("readme.txt");

        window.Run(Browser.Command.OpenInEditor);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open with Zed.app: readme.txt"]);
    }

    [Test]
    public async Task AZipGoneIntoIsNotListedAmongRecentFolders()
    {
        using var window = TestWindow.Open();
        Inside(window);
        window.Click("src", clicks: 2);

        await Assert.That(window.Settings.RecentFolders.Where(static _ => _.Contains("pack.zip"))).IsEmpty();
        await Assert.That(window.Tree()).DoesNotContain("pack.zip");
    }

    [Test]
    public async Task AZipThatCantBeReadSaysSoInPlaceOfItsRows()
    {
        using var window = TestWindow.Open();
        window.Write("bad.zip", "this is no zip");
        window.Run(Browser.Command.Refresh);

        window.Click("bad.zip", clicks: 2);

        await Assert.That(window.Where).IsEqualTo("bad.zip");
        await Assert.That(window.Names).IsEqualTo("");
        await Assert.That(window.Tab.Problem).IsNotNull();
    }

    [Test]
    public async Task ATarIsGoneIntoAsAZipIs()
    {
        using var window = TestWindow.Open();
        var source = Path.Combine(window.Root, "docs");
        await TarFile.CreateFromDirectoryAsync(source, Path.Combine(window.Root, "docs.tar"), true);
        window.Run(Browser.Command.Refresh);

        window.Click("docs.tar", clicks: 2);
        window.Click("docs", clicks: 2);

        await Assert.That(window.Where).IsEqualTo("docs.tar/docs");
        await Assert.That(window.Names).IsEqualTo("guide.md");
    }

    [Test]
    public async Task AZipShownAsAFolder()
    {
        using var window = TestWindow.Open(name: "Home");
        Inside(window);
        window.Click("src");

        await Verify(window.Svg(), "svg");
    }
}
