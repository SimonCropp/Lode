public class BrowserTests
{
    [Test]
    public async Task Folder()
    {
        using var window = TestWindow.Open();
        window.Click("notes.txt");

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task RepositoryInDark()
    {
        using var window = TestWindow.Open();
        window.Settings.Theme = Theme.Dark;
        window.Click("repo", clicks: 2);
        window.Click("readme.md");

        await Verify(window.Svg(), "svg");
    }

    // Too narrow for the whole path and too short for every row: the folders furthest up give
    // way, and the rows scroll.
    [Test]
    public async Task SmallWindow()
    {
        using var window = TestWindow.Open();
        var deep = window.Folder("docs/a rather long folder name/another one below it");
        for (var index = 1; index <= 30; index++)
        {
            window.File($"docs/a rather long folder name/another one below it/file {index}.txt", index * 100);
        }

        window.Browser.Size = new(560, 360);
        window.Browser.Navigate(deep);
        window.Key(KeyCodes.End);

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task FoldersFirstThenByNameWithNumbersAsNumbers()
    {
        using var window = TestWindow.Open();

        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, notes.txt, photo 2.png, photo 10.png");
    }

    [Test]
    public async Task DoubleClickGoesInAndBackForwardAndUpReturn()
    {
        using var window = TestWindow.Open();

        window.Click("repo", clicks: 2);
        await Assert.That(window.Where).IsEqualTo("repo");

        window.Click("src", clicks: 2);
        await Assert.That(window.Where).IsEqualTo("repo/src");

        window.Click("chevron.left");
        await Assert.That(window.Where).IsEqualTo("repo");
        // Back from a folder leaves it picked, to go straight back into.
        await Assert.That(window.Selected).IsEqualTo("src");

        window.Click("chevron.right");
        await Assert.That(window.Where).IsEqualTo("repo/src");

        window.Click("arrow.up");
        await Assert.That(window.Where).IsEqualTo("repo");
        await Assert.That(window.Selected).IsEqualTo("src");
    }

    [Test]
    public async Task ThePathAndTheSidebarGoPlaces()
    {
        using var window = TestWindow.Open();
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        // The folder above, in the path.
        window.Click("repo", last: true);
        await Assert.That(window.Where).IsEqualTo("repo");

        // And a place, in the sidebar, which is drawn before the path and after the rows.
        window.Click("docs");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task AFileOpensInItsAppAndSoDoesAnApp()
    {
        using var window = TestWindow.Open();
        window.Folder("Preview.app");
        window.Run(Browser.Command.Refresh);

        window.Click("notes.txt", clicks: 2);
        window.Click("Preview.app", clicks: 2);

        await Assert.That(window.Head.Log).IsEquivalentTo(["open: notes.txt", "open: Preview.app"]);
        await Assert.That(window.Where).IsEqualTo(".");
    }

    [Test]
    public async Task OpenedOnAFileShowsItsFolderWithItPicked()
    {
        using var window = TestWindow.Open();

        window.Browser.Open([Path.Combine(window.Root, "docs", "guide.md")]);

        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(2);
        await Assert.That(window.Where).IsEqualTo("docs");
        await Assert.That(window.Selected).IsEqualTo("guide.md");
    }

    [Test]
    public async Task CommandTogglesAndShiftPicksARun()
    {
        using var window = TestWindow.Open();

        window.Click("build.sh");
        window.Click("photo 2.png", modifiers: InputModifiers.Command);
        await Assert.That(window.Selected).IsEqualTo("build.sh, photo 2.png");

        window.Click("build.sh", modifiers: InputModifiers.Command);
        await Assert.That(window.Selected).IsEqualTo("photo 2.png");

        window.Click("docs");
        window.Click("build.sh", modifiers: InputModifiers.Shift);
        await Assert.That(window.Selected).IsEqualTo("docs, repo, .hidden, build.sh");
    }

    [Test]
    public async Task TheKeyboardMovesExtendsTypesAndOpens()
    {
        using var window = TestWindow.Open();

        window.Key(KeyCodes.Down);
        await Assert.That(window.Selected).IsEqualTo("docs");

        window.Key(KeyCodes.Down);
        window.Key(KeyCodes.Down, InputModifiers.Shift);
        await Assert.That(window.Selected).IsEqualTo("repo, .hidden");

        window.Key(KeyCodes.End);
        await Assert.That(window.Selected).IsEqualTo("photo 10.png");

        window.Type("no");
        await Assert.That(window.Selected).IsEqualTo("notes.txt");

        // After a pause the next letter starts a new name, rather than adding to the last.
        window.Clock += TimeSpan.FromSeconds(2);
        window.Type("r");
        await Assert.That(window.Selected).IsEqualTo("repo");

        window.Key(KeyCodes.Return);
        await Assert.That(window.Where).IsEqualTo("repo");
    }

    [Test]
    public async Task AColumnsHeaderSortsByItAndThenTurnsItRound()
    {
        using var window = TestWindow.Open();

        window.Click("Size");
        await Assert.That(window.Names).IsEqualTo("repo, docs, photo 10.png, photo 2.png, notes.txt, build.sh, .hidden");

        window.Click("Size");
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, notes.txt, photo 2.png, photo 10.png");
    }

    [Test]
    public async Task HiddenFilesAreLeftOutWhenAskedAndCounted()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.ToggleHidden);

        await Assert.That(window.Names).IsEqualTo("docs, repo, build.sh, notes.txt, photo 2.png, photo 10.png");
        await Assert.That(window.Svg()).Contains("6 items, 1 hidden");
    }

    [Test]
    public async Task ARowsMenuRenames()
    {
        using var window = TestWindow.Open();
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.Rename);
        window.Head.PromptAnswers.Enqueue("renamed.txt");

        window.RightClick("notes.txt");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Open | - | Reveal in Finder | Open in Terminal | Copy Path | - | Rename… | Move to Trash",
            "prompt: Rename [notes.txt]"
        ]);
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, photo 2.png, photo 10.png, renamed.txt");
        await Assert.That(window.Selected).IsEqualTo("renamed.txt");
    }

    [Test]
    public async Task ARenameOntoAnotherIsRefused()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("build.sh");
        window.Click("notes.txt");

        window.Run(Browser.Command.Rename);

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: “build.sh” is already here");
        await Assert.That(System.IO.File.Exists(Path.Combine(window.Root, "notes.txt"))).IsTrue();
    }

    [Test]
    public async Task TheRowsOwnMenuMakesAFolderAndPicksIt()
    {
        using var window = TestWindow.Open();
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.NewFolder);
        window.Head.PromptAnswers.Enqueue("new one");
        window.Browser.Draw();

        // Below the last row, where there is only the rows' own background.
        window.Browser.Handle(new(InputKind.RightDown, X: 600, Y: 500));

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: New Folder… | - | Reveal in Finder | Open in Terminal | Copy Path | - | Show Hidden Files (ticked) | Refresh");
        await Assert.That(window.Names).StartsWith("docs, new one, repo");
        await Assert.That(window.Selected).IsEqualTo("new one");
    }

    [Test]
    public async Task WhatIsPickedGoesToTheTrash()
    {
        using var window = TestWindow.Open();
        window.Click("build.sh");
        window.Click("docs", modifiers: InputModifiers.Command);

        window.Run(Browser.Command.Trash);

        await Assert.That(window.Head.Log).IsEquivalentTo(["trash: docs", "trash: build.sh"]);
        await Assert.That(window.Names).IsEqualTo("repo, .hidden, notes.txt, photo 2.png, photo 10.png");
    }

    [Test]
    public async Task CopyTakesThePathsPickedOrTheFolders()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.CopyPath);
        await Assert.That(window.Head.Copied).IsEqualTo(window.Root);

        window.Click("build.sh");
        window.Click("notes.txt", modifiers: InputModifiers.Command);
        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));
        await Assert.That(window.Head.Copied).IsEqualTo($"{Path.Combine(window.Root, "build.sh")}\n{Path.Combine(window.Root, "notes.txt")}");
    }

    [Test]
    public async Task GoToFolderTakesAPathFromHomeOrAFileToShow()
    {
        using var window = TestWindow.Open();

        window.Head.PromptAnswers.Enqueue("~/repo/src");
        window.Run(Browser.Command.GoTo);
        await Assert.That(window.Where).IsEqualTo("repo/src");

        window.Head.PromptAnswers.Enqueue("../notes.txt");
        window.Run(Browser.Command.GoTo);
        await Assert.That(window.Where).IsEqualTo("repo");
        await Assert.That(window.Selected).IsEqualTo("notes.txt");

        window.Head.PromptAnswers.Enqueue("nowhere");
        window.Run(Browser.Command.GoTo);
        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: There is nothing at that path");
    }

    [Test]
    public async Task TabsOpenCloseAndAreRemembered()
    {
        using var window = TestWindow.Open();

        window.Run(Browser.Command.NewTab);
        window.Click("docs", clicks: 2);
        await Assert.That(window.Browser.Tabs.Select(_ => _.Title)).IsEquivalentTo([Path.GetFileName(window.Root), "docs"]);

        window.Browser.Remember(new(10, 20, 900, 600));
        await Assert.That(window.Settings.Tabs).IsEquivalentTo([window.Root, Path.Combine(window.Root, "docs")]);
        await Assert.That(window.Settings.ActiveTab).IsEqualTo(1);
        await Assert.That(window.Settings.Width).IsEqualTo(900);

        // The tabs of last time are what a window opened on nothing shows.
        var again = new Browser(window.Head, Work.Inline, window.Settings, [], window.Root, static (_, _) => null);
        again.Open([]);
        await Assert.That(again.Tabs.Select(_ => _.Title)).IsEquivalentTo([Path.GetFileName(window.Root), "docs"]);
        await Assert.That(again.Active).IsEqualTo(1);

        window.Run(Browser.Command.CloseTab);
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
        await Assert.That(window.Browser.Closed).IsFalse();

        // The last tab's close is the window's.
        window.Run(Browser.Command.CloseTab);
        await Assert.That(window.Browser.Closed).IsTrue();
    }

    [Test]
    public async Task AChangedFolderIsReadAgainOnceItSettles()
    {
        using var window = TestWindow.Open();
        window.Click("notes.txt");
        window.File("made since.txt", 1);

        window.Browser.Changed(window.Tab);
        window.Clock += TimeSpan.FromMilliseconds(100);
        window.Browser.Tick();
        await Assert.That(window.Names).DoesNotContain("made since.txt");

        window.Clock += TimeSpan.FromMilliseconds(300);
        window.Browser.Tick();
        await Assert.That(window.Names).Contains("made since.txt");
        // And what was picked still is.
        await Assert.That(window.Selected).IsEqualTo("notes.txt");
    }

    [Test]
    public async Task AFolderThatCannotBeReadSaysWhy()
    {
        using var window = TestWindow.Open();

        window.Browser.Navigate(Path.Combine(window.Root, "not there"));

        await Assert.That(window.Tab.Problem).IsNotNull();
        await Assert.That(window.Names).IsEqualTo("");
    }

    [Test]
    public async Task ThePathStartsAtHomeOnlyUnderIt()
    {
        var root = Path.GetPathRoot(Path.GetTempPath())!;
        var home = Path.Combine(root, "Users", "me");

        var under = Browser.Crumbs(Path.Combine(home, "Code", "Lode"), home);
        await Assert.That(under.Select(_ => _.Name)).IsEquivalentTo(["Home", "Code", "Lode"]);

        var outside = Browser.Crumbs(Path.Combine(root, "Applications"), home);
        await Assert.That(outside.Select(_ => _.Name)).IsEquivalentTo([root, "Applications"]);
    }
}
