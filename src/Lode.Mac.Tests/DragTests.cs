/// <summary>
/// Files dragged: out of the rows, and onto a folder here, from here or from another app.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class DragTests
{
    [Test]
    public async Task APressOnARowHoldsItForADragUntilTheButtonIsLetGo()
    {
        using var window = TestWindow.Open();

        window.Press("notes.txt");
        await Assert.That(window.Held).IsEqualTo("notes.txt");
        await Assert.That(window.Selected).IsEqualTo("notes.txt");

        window.Browser.Handle(new(InputKind.MouseUp));
        await Assert.That(window.Held).IsEqualTo("");
    }

    // They stay picked for the press, which may be the start of dragging them all, and the one
    // pressed is picked alone once the button is let go with nothing dragged.
    [Test]
    public async Task APressOnOneOfSeveralPickedHoldsThemAll()
    {
        using var window = TestWindow.Open();
        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);
        window.Click("docs", modifiers: InputModifiers.Command);

        window.Press("notes.txt");

        await Assert.That(window.Selected).IsEqualTo("docs, build.sh, notes.txt");
        await Assert.That(window.Held).IsEqualTo("docs, build.sh, notes.txt");

        window.Browser.Handle(new(InputKind.MouseUp));

        await Assert.That(window.Selected).IsEqualTo("notes.txt");
        await Assert.That(window.Held).IsEqualTo("");
    }

    // Nothing is held by a press that took the row out of what is picked, by two clicks, which
    // open it, or by one on the space under the rows.
    [Test]
    public async Task NothingIsHeldByAPressThatPicksNothing()
    {
        using var window = TestWindow.Open();
        window.Click("notes.txt");

        var notes = window.Find("notes.txt");
        window.Browser.Handle(new(InputKind.MouseDown, X: notes.X, Y: notes.Y, Modifiers: InputModifiers.Command));
        await Assert.That(window.Held).IsEqualTo("");

        window.Browser.Handle(new(InputKind.MouseDown, X: window.Browser.Size.Width - 40, Y: window.Browser.Size.Height - 60));
        await Assert.That(window.Held).IsEqualTo("");
    }

    [Test]
    public async Task DraggedOntoAFoldersRowAFileIsMovedIntoIt()
    {
        using var window = Logged();

        var drop = window.Drag("notes.txt", "docs");
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Move);
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, photo 2.png, photo 10.png");
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "notes.txt"))).IsTrue();
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Move");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("1 item moved");
        await Assert.That(window.Held).IsEqualTo("");
    }

    [Test]
    public async Task EverythingPickedIsDraggedWithTheRowPressed()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);

        window.Drag("notes.txt", "docs");
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, photo 2.png, photo 10.png");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("2 items moved");
    }

    [Test]
    public async Task WithOptionHeldTheFileIsCopied()
    {
        using var window = Logged();

        var drop = window.Drag("notes.txt", "docs", InputModifiers.Option);
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Copy);
        await Assert.That(window.Names).Contains("notes.txt");
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "notes.txt"))).IsTrue();
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Copy");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("1 item copied");
    }

    [Test]
    public async Task ADragIsUndone()
    {
        using var window = Logged();
        window.Drag("notes.txt", "docs");
        await window.GitDone();

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Undo));
        await window.Browser.UndoDone;

        await Assert.That(window.Names).Contains("notes.txt");
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "notes.txt"))).IsFalse();
        await Assert.That(window.Status).IsEqualTo("Undid move");
    }

    // Onto itself, onto a file beside it, or onto the space under the rows: all of which are
    // the folder it is in already.
    [Test]
    public async Task AFileIsNotMovedToTheFolderItIsIn()
    {
        using var window = Logged();

        await Assert.That(window.Drag("notes.txt", "build.sh")).IsEqualTo(DropKind.None);
        await Assert.That(window.Drag("docs", "docs")).IsEqualTo(DropKind.None);
        await Assert.That(window.Drag("notes.txt", "notes.txt")).IsEqualTo(DropKind.None);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(window.Names).Contains("notes.txt");
    }

    // But copied there it can be, beside itself, as Finder copies one dragged with Option held.
    [Test]
    public async Task WithOptionHeldAFileIsCopiedBesideItself()
    {
        using var window = Logged();

        var drop = window.Drag("notes.txt", "build.sh", InputModifiers.Option);
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Copy);
        await Assert.That(window.Names).Contains("notes copy.txt, notes.txt");
    }

    // The sidebar's docs is the last thing drawn that reads so.
    [Test]
    public async Task DraggedOntoAFolderOfTheSidebarAFileIsMovedThere()
    {
        using var window = Logged();

        var drop = window.Drag("notes.txt", "docs", last: true);
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Move);
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "notes.txt"))).IsTrue();
    }

    [Test]
    public async Task DraggedOntoATabAFileIsMovedToTheFolderItShows()
    {
        using var window = Logged();
        window.Browser.Open([Path.Combine(window.Root, "repo", "src")]);
        window.Run(Browser.Command.PreviousTab);

        var drop = window.Drag("notes.txt", "src");
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Move);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "src", "notes.txt"))).IsTrue();
        await Assert.That(window.Browser.Tabs[1].Entries.Select(_ => _.Name)).Contains("notes.txt");
    }

    [Test]
    public async Task DraggedOntoAFolderOfThePathAFileIsMovedUpToIt()
    {
        using var window = Logged();
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        var drop = window.Drag("app.cs", "repo", last: true);
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Move);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "app.cs"))).IsTrue();
        await Assert.That(window.Names).IsEqualTo("");
    }

    // A folder can't go into itself, nor into a folder inside it.
    [Test]
    public async Task AFolderIsNotDroppedIntoItselfNorIntoAFolderInsideIt()
    {
        using var window = Logged();
        window.Browser.Open([Path.Combine(window.Root, "repo", "src")]);
        window.Run(Browser.Command.PreviousTab);

        await Assert.That(window.Drag("repo", "src")).IsEqualTo(DropKind.None);
        await Assert.That(window.Drag("repo", "src", InputModifiers.Option)).IsEqualTo(DropKind.None);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    // From Finder, say: over a file's row, which is the folder shown.
    [Test]
    public async Task FilesDraggedInFromAnotherAppAreTakenAsThoseFromHereAre()
    {
        using var window = Logged();
        var readme = Path.Combine(window.Root, "repo", "readme.md");

        var drop = window.DragIn([readme], "notes.txt");
        await window.GitDone();

        await Assert.That(drop).IsEqualTo(DropKind.Move);
        await Assert.That(window.Names).Contains("readme.md");
        await Assert.That(window.Selected).IsEqualTo("readme.md");
        await Assert.That(File.Exists(readme)).IsFalse();
    }

    // The app dragged from lets its files be copied and no more: what was done is what the
    // renderer says of the drop, whatever was offered.
    [Test]
    public async Task AMoveOfferedOfWhatCanOnlyBeCopiedIsACopy()
    {
        using var window = Logged();
        var readme = Path.Combine(window.Root, "repo", "readme.md");
        var point = window.Find("docs");
        await Assert.That(window.DragOver(readme, point)).IsEqualTo(DropKind.Move);

        window.Browser.Handle(new(InputKind.Drop, (int) DropKind.Copy, point.X, point.Y, Text: readme));
        await window.GitDone();

        await Assert.That(File.Exists(readme)).IsTrue();
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "readme.md"))).IsTrue();
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Copy");
    }

    // What letting go would do is said for as long as the files are over the window, and no
    // longer: gone from over it, the folder is no longer lit.
    [Test]
    public async Task TheFolderUnderWhatIsDraggedIsLitUntilItLeaves()
    {
        using var window = TestWindow.Open();
        var readme = Path.Combine(window.Root, "repo", "readme.md");
        var before = window.Svg();

        await Assert.That(window.DragOver(readme, window.Find("docs"))).IsEqualTo(DropKind.Move);
        var over = window.Svg();
        await Assert.That(over).IsNotEqualTo(before);

        // Moved on, with nothing said again of what is carried.
        await Assert.That(window.DragOver("", window.Find("notes.txt"))).IsEqualTo(DropKind.Move);
        await Assert.That(window.Svg()).IsNotEqualTo(over);

        window.Browser.Handle(new(InputKind.DragLeft));

        await Assert.That(window.Browser.Draw().Drop).IsEqualTo(DropKind.None);
        await Assert.That(window.Svg()).IsEqualTo(before);
    }

    [Test]
    public async Task AFolderLitForADrop()
    {
        using var window = TestWindow.Open();
        window.Browser.Size = new(760, 420);
        window.Press("notes.txt");
        window.DragOver(Path.Combine(window.Root, "notes.txt"), window.Find("docs"), own: 1);

        await Verify(window.Svg(), "svg");
    }

    // Nothing takes a drop under a picker, nor do the settings.
    [Test]
    public async Task NothingIsDroppedWhileAPickerIsUpOrTheSettingsAreShown()
    {
        using var window = TestWindow.Open();
        var readme = Path.Combine(window.Root, "repo", "readme.md");
        var docs = window.Find("docs");

        window.Run(Browser.Command.Palette);
        await Assert.That(window.DragOver(readme, docs)).IsEqualTo(DropKind.None);
        window.Key(KeyCodes.Escape);

        window.Run(Browser.Command.Options);
        await Assert.That(window.DragOver(readme, docs)).IsEqualTo(DropKind.None);
    }

    // Let go on another app, which may have moved the files out: the folder is read again.
    [Test]
    public async Task AfterADragEndedElsewhereTheFolderIsReadAgain()
    {
        using var window = TestWindow.Open();
        window.Press("notes.txt");
        File.Delete(Path.Combine(window.Root, "notes.txt"));

        window.Browser.Handle(new(InputKind.DragEnded));

        await Assert.That(window.Names).DoesNotContain("notes.txt");
        await Assert.That(window.Held).IsEqualTo("");
    }

    // The log of actions is the process's one, which a move is written to.
    static TestWindow Logged([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.ReadTheLog();
        return window;
    }
}
