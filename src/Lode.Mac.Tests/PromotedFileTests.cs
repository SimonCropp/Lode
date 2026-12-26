/// <summary>
/// The files just below a repository's root that Settings names, listed at the root too, as
/// shortcuts to them.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class PromotedFileTests
{
    // In the repository's root, with solutions and notes promoted: src has one of each, the
    // notes under the name the root's own have, and tools has another solution.
    internal static void Promoted(TestWindow window)
    {
        window.Settings.ShowHidden = false;
        window.Settings.PromotedFiles = ["*.slnx", "notes.txt"];
        window.File("repo/src/Lode.slnx", 900);
        window.File("repo/src/notes.txt", 50);
        window.Folder("repo/tools");
        window.File("repo/tools/Site.slnx", 10);
        window.Click("repo", clicks: 2);
    }

    [Test]
    public async Task AtARepositorysRootTheFilesNamedAreListedFromTheFoldersJustBelow()
    {
        using var window = TestWindow.Open(name: "Home");

        Promoted(window);

        // One with the name of another there has its folder after it.
        await Assert.That(window.Cells("Name")).IsEqualTo("src | tools | Lode.slnx | notes.txt | notes.txt (src) | readme.md | Site.slnx");
        await Assert.That(window.Cells("Size")).IsEqualTo(" |  | 900 bytes | 120 bytes | 50 bytes | 4.00 KB | 10 bytes");
    }

    [Test]
    public async Task TwoPromotedUnderOneNameEachHaveTheirFolder()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ShowHidden = false;
        window.Settings.PromotedFiles = ["Directory.*.props"];
        window.Folder("repo/tests");
        window.File("repo/src/Directory.Build.props", 10);
        window.File("repo/tests/Directory.Build.props", 10);
        window.File("repo/tests/Directory.props", 10);

        window.Click("repo", clicks: 2);

        // Both ends of a name with a * are its own: Directory.props is not named.
        await Assert.That(window.Cells("Name")).IsEqualTo("src | tests | Directory.Build.props (src) | Directory.Build.props (tests) | notes.txt | readme.md");
    }

    [Test]
    public async Task OnlyARepositorysRootHasThem()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ShowHidden = false;
        window.Settings.PromotedFiles = ["*.md", "*.cs"];
        window.Folder("repo/src/deep");
        window.File("repo/src/deep/far.cs", 10);

        // Home is no repository, though docs has a file named.
        window.Run(Browser.Command.Refresh);
        await Assert.That(window.Names).IsEqualTo("docs, repo, build.sh, notes.txt, photo 2.png, photo 10.png");

        // The root has what is a folder down, and not what is two.
        window.Click("repo", clicks: 2);
        await Assert.That(window.Names).IsEqualTo("src, app.cs, notes.txt, readme.md");

        // A folder in it has only its own.
        window.Click("src", clicks: 2);
        await Assert.That(window.Names).IsEqualTo("deep, app.cs");
    }

    [Test]
    public async Task WithNoneNamedNoneIsListed()
    {
        using var window = TestWindow.Open(name: "Home");
        window.File("repo/src/Lode.slnx", 900);

        window.Click("repo", clicks: 2);

        await Assert.That(window.Names).IsEqualTo(".git, src, notes.txt, readme.md");
    }

    [Test]
    public async Task OneIsOpenedAsTheFileItIs()
    {
        using var window = TestWindow.Open(name: "Home");
        Promoted(window);

        window.Click("Lode.slnx", clicks: 2);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: Lode.slnx"]);
    }

    // A shortcut to it there, which is not where to rename it or delete it.
    [Test]
    public async Task RenameAndMoveToTrashAreNotOfferedOnOne()
    {
        using var window = TestWindow.Open(name: "Home");
        Promoted(window);

        window.RightClick("Lode.slnx");
        await Assert.That(window.Head.Log[^1]).Contains("Rename… (greyed) | Move to Trash (greyed)");

        window.Run(Browser.Command.Trash);
        window.Run(Browser.Command.Rename);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "src", "Lode.slnx"))).IsTrue();
        await Assert.That(window.Head.Log.Count).IsEqualTo(1);

        // Nor with one of the root's own picked beside it.
        window.Click("readme.md", modifiers: InputModifiers.Command);
        window.Run(Browser.Command.Trash);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "readme.md"))).IsTrue();

        // The root's own alone still are.
        window.Click("readme.md");
        window.RightClick("readme.md");
        await Assert.That(window.Head.Log[^1]).Contains("Rename… | Move to Trash |");
    }

    // Never moved from where it is by a drag from where it is only shown.
    [Test]
    public async Task DraggedOntoAFolderOneIsCopiedThereThoughOnTheSameVolume()
    {
        using var window = TestWindow.Open(name: "Home");
        window.ReadTheLog();
        Promoted(window);

        var drop = window.Drag("Lode.slnx", "tools");
        await window.ActionsDone();

        await Assert.That(drop).IsEqualTo(DropKind.Copy);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "src", "Lode.slnx"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "tools", "Lode.slnx"))).IsTrue();

        // One of the root's own is still moved.
        var moved = window.Drag("readme.md", "tools");
        await window.ActionsDone();
        await Assert.That(moved).IsEqualTo(DropKind.Move);
        await Assert.That(File.Exists(Path.Combine(window.Root, "repo", "readme.md"))).IsFalse();
    }

    // The search beneath finds them where they are, with their folder: once, not twice.
    [Test]
    public async Task WhatTheSearchBoxFindsHasEachOnce()
    {
        using var window = TestWindow.Open(name: "Home");
        Promoted(window);
        window.Run(Browser.Command.Search);

        window.Type("slnx");

        await Assert.That(window.Names).IsEqualTo("Lode.slnx, Site.slnx");
        await Assert.That(window.Cells("Folder")).IsEqualTo("src | tools");
    }

    [Test]
    public async Task OneInAHiddenFolderShowsOnlyWhileHiddenFilesDo()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.PromotedFiles = ["*.yml"];
        window.Folder("repo/.github");
        window.File("repo/.github/ci.yml", 10);
        window.Click("repo", clicks: 2);
        await Assert.That(window.Names).IsEqualTo(".git, .github, src, ci.yml, notes.txt, readme.md");

        window.Run(Browser.Command.ToggleHidden);

        await Assert.That(window.Names).IsEqualTo("src, notes.txt, readme.md");
    }

    [Test]
    public async Task SettingsAsksWhichAndTheFolderIsReadAgain()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ShowHidden = false;
        window.File("repo/src/Lode.slnx", 900);
        window.Click("repo", clicks: 2);
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue(" *.slnx   Directory.*.props *.SLNX ");

        window.Click("Promoted files");

        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Promoted Files []"]);
        await Assert.That(window.Settings.PromotedFiles).IsEquivalentTo(["*.slnx", "Directory.*.props"]);
        await Assert.That(window.Svg()).Contains(">*.slnx Directory.*.props<");
        window.Click("Done");
        await Assert.That(window.Names).IsEqualTo("src, Lode.slnx, notes.txt, readme.md");

        // Emptied, none is promoted.
        window.Run(Browser.Command.Options);
        window.Head.PromptAnswers.Enqueue("");
        window.Click("Promoted files");
        window.Click("Done");
        await Assert.That(window.Settings.PromotedFiles).IsEmpty();
        await Assert.That(window.Names).IsEqualTo("src, notes.txt, readme.md");
    }

    [Test]
    public async Task ARootWithFilesPromotedToIt()
    {
        using var window = TestWindow.Open(name: "Home");
        Promoted(window);
        window.Click("Lode.slnx");

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task AsIconsOneHasItsArrowAndItsFolder()
    {
        using var window = TestWindow.Open(name: "Home");
        Promoted(window);

        window.Run(Browser.Command.ViewAsIcons);

        await Verify(window.Svg(), "svg");
    }
}
