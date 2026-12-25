/// <summary>
/// Edit > Move Items Here, Finder's way to move files: copied first, then moved to the folder
/// shown, where a paste would have copied them.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class MoveTests
{
    [Test]
    public async Task MoveItemsHereMovesWhatWasCopiedAndPicksIt()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Click("build.sh", modifiers: InputModifiers.Command);
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.MoveHere);
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("build.sh, guide.md, notes.txt");
        await Assert.That(window.Selected).IsEqualTo("build.sh");
        await Assert.That(File.Exists(Path.Combine(window.Root, "notes.txt"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(window.Root, "build.sh"))).IsFalse();
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Move");
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("2 items moved");
        await Assert.That(window.Status).IsEqualTo("Move done");
    }

    [Test]
    public async Task AMoveIsUndoneAndRedone()
    {
        using var window = Logged();
        window.Click("repo");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.MoveHere);
        await window.GitDone();
        await Assert.That(window.Names).IsEqualTo("repo, guide.md");

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Undo));
        await window.Browser.UndoDone;

        await Assert.That(window.Names).IsEqualTo("guide.md");
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "src", "app.cs"))).IsTrue();
        await Assert.That(window.Status).IsEqualTo("Undid move");

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Redo));
        await window.Browser.UndoDone;

        await Assert.That(window.Names).IsEqualTo("repo, guide.md");
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "repo"))).IsFalse();
    }

    // Nothing is written over, and nobody is asked: it stays where it was, and the action says.
    [Test]
    public async Task OneNamedAsSomethingAlreadyThereIsLeftWhereItWas()
    {
        using var window = Logged();
        window.File("guide.md", 7);
        window.Browser.Handle(new(InputKind.Command, (int) Browser.Command.Refresh));
        window.Click("guide.md");
        window.Click("notes.txt", modifiers: InputModifiers.Command);
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.MoveHere);
        await window.GitDone();

        await Assert.That(window.Names).IsEqualTo("guide.md, notes.txt");
        await Assert.That(new FileInfo(Path.Combine(window.Root, "guide.md")).Length).IsEqualTo(7);
        await Assert.That(ActionLog.Entries[0].Summary).IsEqualTo("1 item moved, 1 couldn’t be");
        await Assert.That(ActionLog.Entries[0].Details).IsEqualTo("guide.md: something of that name is there already");
        await Assert.That(window.Status).IsEqualTo("Move failed");
    }

    [Test]
    public async Task MovedToTheFolderItIsAlreadyInNothingIsDone()
    {
        using var window = Logged();
        window.Click("notes.txt");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));

        window.Run(Browser.Command.MoveHere);

        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(window.Head.Log.Count).IsEqualTo(0);
        await Assert.That(window.Browser.History.CanUndo).IsFalse();
    }

    [Test]
    public async Task AFolderIsNotMovedIntoItself()
    {
        using var window = Logged();
        window.Click("repo");
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        window.Run(Browser.Command.MoveHere);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “repo” can’t be moved into itself"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task WithNoFilesOnTheClipboardMoveSaysSo()
    {
        using var window = Logged();

        window.Run(Browser.Command.MoveHere);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to move"]);
    }

    [Test]
    public async Task AFolderIsMovedWithAllThatIsInIt()
    {
        using var window = TestWindow.Open();
        var target = window.Folder("target");

        var moved = FilePaste.Move([Path.Combine(window.Root, "repo"), Path.Combine(window.Root, "nowhere.txt")], target, new Progress<string>(), Cancel.None);

        await Assert.That(moved.Done.Count).IsEqualTo(1);
        await Assert.That(moved.Done[0].To).IsEqualTo(Path.Combine(target, "repo"));
        await Assert.That(moved.Failed.Count).IsEqualTo(1);
        await Assert.That(moved.Failed[0]).StartsWith("nowhere.txt: ");
        await Assert.That(File.Exists(Path.Combine(target, "repo", "src", "app.cs"))).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(window.Root, "repo"))).IsFalse();
    }

    // A path is on the volume mounted deepest of those it is under, which is where a move
    // within is a rename, and from where one to another is a copy.
    [Test]
    public async Task APathIsOnTheVolumeMountedDeepestOfThoseItIsUnder()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var stick = Path.Combine(root, "Volumes", "Stick");
        string[] mounted = [root, stick, Path.Combine(root, "Volumes", "Other")];

        await Assert.That(FilePaste.VolumeOf(Path.Combine(root, "Users", "alex", "notes.txt"), mounted)).IsEqualTo(root);
        await Assert.That(FilePaste.VolumeOf(Path.Combine(stick, "photos", "one.png"), mounted)).IsEqualTo(stick);
        await Assert.That(FilePaste.VolumeOf(Path.Combine(root, "Volumes", "Stick2", "one.png"), mounted)).IsEqualTo(root);
        await Assert.That(FilePaste.SameVolume(Path.GetTempPath(), Path.Combine(Path.GetTempPath(), "inner"))).IsTrue();
    }

    // The log of actions is the process's one, which a move is written to.
    static TestWindow Logged([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.ReadTheLog();
        return window;
    }
}
