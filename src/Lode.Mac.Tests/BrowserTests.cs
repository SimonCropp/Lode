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

    // While a git command runs the status line names it and what it is run on, in a line, and
    // counts several. It had what is asked before Lode exits with one still running, which is
    // paragraphs, drawn into its one line.
    [Test]
    public async Task TheStatusLineSaysWhatIsRunningInALine()
    {
        using var window = TestWindow.Open();

        window.Actions.Add(new("Fetch", [Path.Combine(window.Root, "repo")]));
        await Assert.That(window.Status).IsEqualTo("Fetch – repo: Running…");

        window.Actions.Add(new("Pull", [Path.Combine(window.Root, "docs")]));
        await Assert.That(window.Status).IsEqualTo("2 actions running…");

        // One that has finished is no longer among them.
        window.Actions[0].State = ActionLog.State.Succeeded;
        await Assert.That(window.Status).IsEqualTo("Pull – docs: Running…");
    }

    // The window is drawn again for the pointer only where what it is over changes, which is
    // all that is lit for it. Drawn again at every move, the whole window was laid out and
    // handed to the renderer for each point the pointer crossed.
    [Test]
    public async Task ThePointerDrawsTheWindowAgainOnlyWhereWhatItIsOverChanges()
    {
        using var window = TestWindow.Open();
        var row = window.Find("notes.txt");
        var other = window.Find("build.sh");
        window.Browser.Pointer = row;
        var lit = window.Svg();

        // Along the row it is on, which is drawn the same.
        window.Browser.Pointer = new(row.X + 40, row.Y + 5);
        await Assert.That(window.Browser.Dirty).IsFalse();
        await Assert.That(window.Svg()).IsEqualTo(lit);

        // Onto another row, which is lit in its place.
        window.Browser.Pointer = other;
        await Assert.That(window.Browser.Dirty).IsTrue();
        await Assert.That(window.Svg()).IsNotEqualTo(lit);

        // And off the window, which leaves none lit.
        window.Browser.Pointer = null;
        await Assert.That(window.Browser.Dirty).IsTrue();
    }

    // And wherever a move is taken to change nothing, nothing drawn does change. The pointer is
    // walked along the tabs, the toolbar, the headers and a row, and down the places and the
    // rows, and the window after each step it was not drawn again for is as it was before it.
    [Test]
    public async Task AMoveOfThePointerNotDrawnForWouldHaveDrawnTheSame()
    {
        using var window = TestWindow.Open();
        // Two tabs, for each to have a close, and a repository, for all the toolbar has.
        window.Run(Browser.Command.NewTab);
        window.Click("repo", clicks: 2);
        var size = window.Browser.Size;
        var walk = new List<PointF>();
        foreach (var top in new[] { 17, 54, 86, 110 })
        {
            for (var x = 0; x < size.Width; x += 3)
            {
                walk.Add(new(x, top));
            }
        }

        foreach (var left in new[] { 60, 500 })
        {
            for (var y = 0; y < size.Height; y += 3)
            {
                walk.Add(new(left, y));
            }
        }

        var notDrawnFor = 0;
        var changed = new List<PointF>();
        var drawn = window.Browser.Draw();
        foreach (var point in walk)
        {
            window.Browser.Pointer = point;
            var drawnFor = window.Browser.Dirty;
            var before = drawn;
            drawn = window.Browser.Draw();
            if (drawnFor)
            {
                continue;
            }

            notDrawnFor++;
            if (!before.Items.SequenceEqual(drawn.Items) ||
                !before.Tips.SequenceEqual(drawn.Tips))
            {
                changed.Add(point);
            }
        }

        await Assert.That(changed).IsEmpty();
        // Most of the steps, which are short beside what they cross.
        await Assert.That(notDrawnFor).IsGreaterThan(walk.Count * 3 / 4);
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
            "menu: Open | Open With | Other… | - | Reveal in Finder | Open in Terminal | Copy Path | - | Compress “notes.txt” | - | Rename… | Move to Trash | - | Command Palette…",
            "prompt: Rename [notes.txt]"
        ]);
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, build.sh, photo 2.png, photo 10.png, renamed.txt");
        await Assert.That(window.Selected).IsEqualTo("renamed.txt");
    }

    // A right click picks the row under it, and the window is drawn with that row picked before
    // its menu is put up. The menu is waited on, with nothing drawn until it is answered, so it
    // stood over a window that showed the row picked before, as if it were for that one.
    [Test]
    public async Task ARightClickedRowIsDrawnPickedBehindItsMenu()
    {
        using var window = TestWindow.Open();
        window.Click("build.sh");
        var point = window.Find("notes.txt");
        // What is on the screen: the window as last drawn.
        var shown = window.Browser.Draw();
        window.Browser.DrawNow = () => shown = window.Browser.Draw();
        var behind = "";
        window.Head.Showing = () => behind = TestWindow.PickedIn(shown);

        window.RightClickAt(point);

        await Assert.That(behind).IsEqualTo("notes.txt");
    }

    [Test]
    public async Task ARenameOntoAnotherIsRefused()
    {
        using var window = TestWindow.Open();
        window.Head.PromptAnswers.Enqueue("build.sh");
        window.Click("notes.txt");

        window.Run(Browser.Command.Rename);

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: “build.sh” is already here");
        await Assert.That(File.Exists(Path.Combine(window.Root, "notes.txt"))).IsTrue();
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

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: New Folder… | Paste (greyed) | Move Items Here (greyed) | - | Reveal in Finder | Open in Terminal | Copy Path | - | Show Hidden Files (ticked) | Refresh | - | as Icons | as List (ticked) | - | Sort By | Name (ticked) | Git | Date Modified | Age | Kind | Size | - | Command Palette…");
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

    // Each change puts the read off again, so a run of them is read once, after the last. Timed
    // from the first of them, a folder was read every third of a second for as long as a build
    // wrote to it.
    [Test]
    public async Task AFolderStillChangingIsNotReadUntilTheChangesStop()
    {
        using var window = TestWindow.Open();
        var asked = window.Tab.Asked;

        // A second of changes, a fifth of one apart.
        for (var index = 0; index < 5; index++)
        {
            window.Browser.Changed(window.Tab);
            window.Clock += TimeSpan.FromMilliseconds(200);
            window.Browser.Tick();
        }

        await Assert.That(window.Tab.Asked).IsEqualTo(asked);

        window.Clock += TimeSpan.FromMilliseconds(100);
        window.Browser.Tick();
        await Assert.That(window.Tab.Asked).IsEqualTo(asked + 1);
    }

    // But not put off for ever: a folder that never stops changing is still read every couple of
    // seconds, so its rows are never far behind it.
    [Test]
    public async Task AFolderThatKeepsChangingIsStillReadEveryCoupleOfSeconds()
    {
        using var window = TestWindow.Open();
        var asked = window.Tab.Asked;

        // Five seconds of changes, a tenth of one apart.
        for (var index = 0; index < 50; index++)
        {
            window.Browser.Changed(window.Tab);
            window.Clock += TimeSpan.FromMilliseconds(100);
            window.Browser.Tick();
        }

        await Assert.That(window.Tab.Asked).IsEqualTo(asked + 2);
    }

    // A folder that changes while it is being read is read again once that read is in, not
    // before. Started over the one still running, a second read had the first's rows dropped
    // when they came, so a folder slow to read showed none of them while it kept changing.
    [Test]
    public async Task AFolderChangedWhileItIsBeingReadIsReadAgainOnceThatIsIn()
    {
        // Each read waits here until the test has it land.
        var reads = new Queue<Action>();
        using var window = TestWindow.Open(work: new(reads.Enqueue, static _ => _()));
        Land();
        window.File("made since.txt", 1);
        window.Browser.Changed(window.Tab);
        window.Clock += TimeSpan.FromMilliseconds(400);
        window.Browser.Tick();
        var asked = window.Tab.Asked;

        window.Browser.Changed(window.Tab);
        window.Clock += TimeSpan.FromMilliseconds(400);
        window.Browser.Tick();
        await Assert.That(window.Tab.Asked).IsEqualTo(asked);

        Land();
        await Assert.That(window.Names).Contains("made since.txt");

        window.Browser.Tick();
        await Assert.That(window.Tab.Asked).IsEqualTo(asked + 1);

        void Land()
        {
            while (reads.TryDequeue(out var read))
            {
                read();
            }
        }
    }

    // A read that threw is over too: taken to be still under way, it left the folder waiting on
    // it for good, with no change to it read.
    [Test]
    public async Task AFolderWhoseReadThrewIsStillReadWhenItChanges()
    {
        using var window = TestWindow.Open();
        // As the app runs a read: what it throws is reported there, and the window goes on.
        var work = new Work(
            static _ =>
            {
                try
                {
                    _();
                }
                catch (AggregateException)
                {
                }
            },
            static _ => _());
        var browser = new Browser(window.Head, work, window.Settings, [], window.Root, static (_, _) => throw new InvalidDataException(), () => window.Clock);
        browser.Open([window.Root]);
        window.File("made since.txt", 1);

        browser.Changed(browser.Tab);
        window.Clock += TimeSpan.FromMilliseconds(400);
        browser.Tick();

        await Assert.That(browser.Tab.Entries.Select(_ => _.Name)).Contains("made since.txt");
    }

    // A click is for the row drawn under it. With the folder read again since it was drawn, and
    // files gone from it, the row is found by the file it was drawn for: found by how far down
    // the rows it was, the click was for whichever file had moved up into its place, and one on
    // a row past the end of the shorter list threw.
    [Test]
    public async Task AClickIsForTheRowDrawnUnderItThoughTheFolderWasReadSince()
    {
        using var window = TestWindow.Open();
        var last = window.Find("photo 10.png");
        var kept = window.Find("notes.txt");
        var gone = window.Find("build.sh");
        File.Delete(Path.Combine(window.Root, ".hidden"));
        File.Delete(Path.Combine(window.Root, "build.sh"));
        // Drawn, and then read: what a click is looked up in is the rows of before.
        window.Run(Browser.Command.Refresh);
        await Assert.That(window.Names).IsEqualTo("docs, repo, notes.txt, photo 2.png, photo 10.png");

        window.ClickAt(last);
        await Assert.That(window.Selected).IsEqualTo("photo 10.png");

        window.ClickAt(kept);
        await Assert.That(window.Selected).IsEqualTo("notes.txt");

        // On a row whose file has gone, it is for nothing.
        window.ClickAt(gone, clicks: 2);
        await Assert.That(window.Selected).IsEqualTo("notes.txt");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    // So is a right click, whose menu was otherwise for another file than the one it was over,
    // Move to Trash among it.
    [Test]
    public async Task ARightClickIsForTheRowDrawnUnderItThoughTheFolderWasReadSince()
    {
        using var window = TestWindow.Open();
        var kept = window.Find("notes.txt");
        var gone = window.Find("build.sh");
        File.Delete(Path.Combine(window.Root, "build.sh"));
        window.Run(Browser.Command.Refresh);
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.Trash);

        // A row whose file has gone has no menu.
        window.RightClickAt(gone);
        await Assert.That(window.Head.Log).IsEmpty();

        window.RightClickAt(kept);
        await Assert.That(window.Head.Log[^1]).IsEqualTo("trash: notes.txt");
        await Assert.That(window.Names).IsEqualTo("docs, repo, .hidden, photo 2.png, photo 10.png");
    }

    // And a tab's close is for the tab it was drawn on. A second press of it, come before the
    // window was drawn without that tab, closed the tab that had taken its place, or with one
    // tab left, the window.
    [Test]
    public async Task ATabsCloseIsForTheTabItWasDrawnOn()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.NewTab);
        var close = window.Find("xmark");

        window.ClickAt(close);
        window.ClickAt(close);

        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    // And the toolbar is for the tab it was drawn for. Enclosing folder pressed after a tab's
    // close, before the window was drawn for the tab that took its place, took that one up a
    // folder, as Push would have pushed its repository.
    [Test]
    public async Task TheToolbarIsForTheTabItWasDrawnFor()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.NewTab);
        var close = window.Find("xmark", last: true);
        var up = window.Find("arrow.up");
        var front = window.Tab;
        var other = window.Browser.Tabs.Single(_ => _ != front);
        var folder = other.Folder;

        window.ClickAt(close);
        window.ClickAt(up);

        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(1);
        await Assert.That(window.Tab).IsEqualTo(other);
        await Assert.That(other.Folder).IsEqualTo(folder);

        // Drawn for it, it is that tab's.
        window.Click("arrow.up");
        await Assert.That(other.Folder).IsEqualTo(Path.GetDirectoryName(folder)!);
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
