/// <summary>
/// Edit > Undo and Edit > Redo with the rows under the keyboard: what was last done to files in
/// the window is done back, and done again.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class UndoTests
{
    const string names = "docs, repo, .hidden, build.sh, notes.txt, photo 2.png, photo 10.png";

    [Test]
    public async Task ARenameIsUndoneAndRedone()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("renamed.txt");
        window.Click("notes.txt");
        window.Run(Browser.Command.Rename);

        await Undo(window);

        await Assert.That(window.Names).IsEqualTo(names);
        await Assert.That(window.Status).IsEqualTo("Undid rename");

        await Redo(window);

        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, photo 2.png, photo 10.png, renamed.txt");
        await Assert.That(window.Status).IsEqualTo("Redid rename");
    }

    [Test]
    public async Task ANewFolderUndoneGoesToTheTrashAndRedoneIsPutBack()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("fresh");
        window.Run(Browser.Command.NewFolder);
        await Assert.That(window.Names).Contains("fresh");

        await Undo(window);

        await Assert.That(window.Names).IsEqualTo(names);
        await Assert.That(Directory.Exists(Path.Combine(window.Trash, "fresh"))).IsTrue();
        await Assert.That(window.Status).IsEqualTo("Undid new folder");

        await Redo(window);

        await Assert.That(window.Names).Contains("fresh");
        await Assert.That(Directory.Exists(Path.Combine(window.Trash, "fresh"))).IsFalse();
    }

    [Test]
    public async Task WhatWentToTheTrashIsPutBackWhereItWas()
    {
        using var window = TestWindow.Open();
        window.Click("build.sh");
        window.Click("docs", modifiers: InputModifiers.Command);
        window.Run(Browser.Command.Trash);
        await Assert.That(window.Names).IsEqualTo("repo, .hidden, notes.txt, photo 2.png, photo 10.png");

        await Undo(window);

        await Assert.That(window.Names).IsEqualTo(names);
        await Assert.That(File.Exists(Path.Combine(window.Root, "docs", "guide.md"))).IsTrue();
        await Assert.That(Directory.EnumerateFileSystemEntries(window.Trash).Any()).IsFalse();

        await Redo(window);

        await Assert.That(window.Names).IsEqualTo("repo, .hidden, notes.txt, photo 2.png, photo 10.png");
        await Assert.That(Directory.Exists(Path.Combine(window.Trash, "docs"))).IsTrue();
    }

    // macOS moved it and couldn't say where to: there is nowhere to put it back from, so
    // nothing is offered. It is in the Trash, for Finder's Put Back.
    [Test]
    public async Task WhatWentToTheTrashWithNothingSaidOfWhereIsNotOfferedForUndo()
    {
        using var window = TestWindow.Open();
        window.Head.TrashFolder = null;
        window.Click("build.sh");
        window.Run(Browser.Command.Trash);

        await Undo(window);

        await Assert.That(window.Status).IsEqualTo("Nothing to undo");
        await Assert.That(window.Names).DoesNotContain("build.sh");
    }

    [Test]
    public async Task WhatTheTrashWouldNotTakeIsSaidAndIsNotUndone()
    {
        using var window = TestWindow.Open();
        window.Head.Untrashable.Add("build.sh");
        window.Click("build.sh");
        window.Click("notes.txt", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.Trash);

        await Assert.That(window.Head.Log).Contains("ask: “build.sh” couldn’t be moved to the Trash");
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, photo 2.png, photo 10.png");

        await Undo(window);

        await Assert.That(window.Names).IsEqualTo(names);
    }

    [Test]
    public async Task APasteUndoneSendsTheCopyToTheTrashAndRedonePutsItBack()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("docs", clicks: 2);
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Paste));
        await window.GitDone();
        await Assert.That(window.Names).IsEqualTo("guide.md, notes.txt");

        await Undo(window);

        await Assert.That(window.Names).IsEqualTo("guide.md");
        await Assert.That(File.Exists(Path.Combine(window.Root, "notes.txt"))).IsTrue();
        await Assert.That(window.Status).IsEqualTo("Undid copy");

        await Redo(window);

        await Assert.That(window.Names).IsEqualTo("guide.md, notes.txt");
    }

    // The newest first, and each redone in the order it was first done.
    [Test]
    public async Task SeveralAreUndoneNewestFirst()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("fresh");
        window.Run(Browser.Command.NewFolder);
        window.Head.PromptAnswers.Enqueue("renamed.txt");
        window.Click("notes.txt");
        window.Run(Browser.Command.Rename);

        await Undo(window);
        await Assert.That(window.Status).IsEqualTo("Undid rename");
        await Undo(window);
        await Assert.That(window.Status).IsEqualTo("Undid new folder");
        await Assert.That(window.Names).IsEqualTo(names);

        await Redo(window);
        await Assert.That(window.Status).IsEqualTo("Redid new folder");
        await Redo(window);
        await Assert.That(window.Names).IsEqualTo("docs, fresh, repo, .hidden, build.sh, photo 2.png, photo 10.png, renamed.txt");
    }

    [Test]
    public async Task WithNothingToUndoOrRedoTheStatusLineSaysSo()
    {
        using var window = TestWindow.Open();

        await Undo(window);
        await Assert.That(window.Status).IsEqualTo("Nothing to undo");

        await Redo(window);
        await Assert.That(window.Status).IsEqualTo("Nothing to redo");
        await Assert.That(window.Head.Log.Count).IsEqualTo(0);
    }

    // Its old name taken by another file since: nothing is written over, and why is said.
    [Test]
    public async Task AnUndoThatCouldNotBeDoneSaysWhy()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("renamed.txt");
        window.Click("notes.txt");
        window.Run(Browser.Command.Rename);
        window.File("notes.txt", 3);

        await Undo(window);

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: The rename couldn’t be undone");
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Lode couldn't rename 'renamed.txt' back.");
        await Assert.That(window.Status).IsEqualTo("The rename couldn’t be undone");
        await Assert.That(new FileInfo(Path.Combine(window.Root, "notes.txt")).Length).IsEqualTo(3);
        await Assert.That(window.Names).Contains("renamed.txt");
    }

    // The keys are the picker's while one is up, as Copy and Paste are.
    [Test]
    public async Task NothingIsUndoneWhileAPickerIsUp()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("fresh");
        window.Run(Browser.Command.NewFolder);
        window.Run(Browser.Command.Palette);

        await Undo(window);

        await Assert.That(window.Browser.History.CanUndo).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "fresh"))).IsTrue();
    }

    // Another window's history, and the one the Windows head keeps, are not this window's.
    [Test]
    public async Task EachWindowHasItsOwnHistory()
    {
        using var window = TestWindow.Open();
        using var other = TestWindow.Open(name: "other");
        window.Head.PromptAnswers.Enqueue("fresh");
        window.Run(Browser.Command.NewFolder);

        await Assert.That(window.Browser.History.UndoName).IsEqualTo("new folder");
        await Assert.That(other.Browser.History.CanUndo).IsFalse();
        await Assert.That(UndoHistory.Instance).IsNotSameReferenceAs(window.Browser.History);
    }

    static Task Undo(TestWindow window)
    {
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Undo));
        return window.Browser.UndoDone;
    }

    static Task Redo(TestWindow window)
    {
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Redo));
        return window.Browser.UndoDone;
    }

    // The log of actions is the process's one, which a paste is written to.
    static TestWindow Logged([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.ReadTheLog();
        return window;
    }
}
