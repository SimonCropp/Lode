/// <summary>
/// The sidebar's folders: the places, each opening to the folders in it, the tree following the
/// tab down to the folder it shows, and what is pinned or was lately gone to.
/// </summary>
public class FolderTreeTests
{
    [Test]
    public async Task ThePlacesEachWithAnArrowToOpenThem()
    {
        using var window = TestWindow.Open(name: "Home");

        await Assert.That(window.Tree()).IsEqualTo(
            """
                  Favourites
                > [chevron.forward]  [house]  Home
                  [chevron.forward]  [doc]  docs
                  Locations
                  [chevron.forward]  [externaldrive]  repo
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task AnArrowClickedShowsTheFoldersInIt()
    {
        using var window = TestWindow.Open(name: "Home");

        window.Click("chevron.forward");

        await Assert.That(window.Tree()).IsEqualTo(
            """
                  Favourites
                > [chevron.down]  [house]  Home
                    [chevron.forward]  [folder]  docs
                    [chevron.forward]  [folder]  repo
                  [chevron.forward]  [doc]  docs
                  Locations
                  [chevron.forward]  [externaldrive]  repo
                """.Replace("\r\n", "\n"));

        // And clicked again folds them away.
        window.Click("chevron.down");
        await Assert.That(window.Tree()).DoesNotContain("[folder]");
        await Assert.That(window.Where).IsEqualTo(".");
    }

    [Test]
    public async Task AFolderWithNoneInItLosesItsArrowOnceOpened()
    {
        using var window = TestWindow.Open(name: "Home");
        var docs = window.Find("docs", last: true);

        window.Browser.Handle(new(InputKind.MouseDown, X: 14, Y: docs.Y));

        await Assert.That(window.Tree()).Contains("\n  [doc]  docs\n");
    }

    [Test]
    public async Task AFolderOfTheTreeClickedIsGoneTo()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Click("chevron.forward");

        window.Click("folder");

        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task TheTreeOpensDownToTheFolderTheTabShows()
    {
        using var window = TestWindow.Open(name: "Home");

        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        // Under the place nearest above it, which is repo rather than Home.
        await Assert.That(window.Tree()).IsEqualTo(
            """
                  Favourites
                  [chevron.forward]  [house]  Home
                  [chevron.forward]  [doc]  docs
                  Recent
                  [chevron.forward]  [clock]  src
                  Locations
                  [chevron.down]  [externaldrive]  repo
                    [chevron.forward]  [folder]  .git
                >   [chevron.forward]  [folder]  src
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task WithTheSettingOffItStaysAsItIs()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ExpandToOpenFolder = false;

        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        await Assert.That(window.Tree()).DoesNotContain("[folder]");
    }

    [Test]
    public async Task HiddenFoldersAreLeftOutWhileTheyAreNotShown()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);
        await Assert.That(window.Tree()).Contains(".git");

        window.Run(Browser.Command.ToggleHidden);

        await Assert.That(window.Tree()).DoesNotContain(".git");
        await Assert.That(window.Tree()).Contains(">   [chevron.forward]  [folder]  src");
    }

    [Test]
    public async Task AFolderMadeShowsInTheTreeToo()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Click("chevron.forward");
        window.Head.PromptAnswers.Enqueue("archive");

        window.Run(Browser.Command.NewFolder);

        await Assert.That(window.Tree()).Contains("    [chevron.forward]  [folder]  archive\n    [chevron.forward]  [folder]  docs");
    }

    [Test]
    public async Task AHeadingClickedFoldsItsSectionAwayAndStaysSo()
    {
        using var window = TestWindow.Open(name: "Home");

        window.Click("Favourites");

        await Assert.That(window.Tree()).IsEqualTo(
            """
                  Favourites  [chevron.forward]
                  Locations
                  [chevron.forward]  [externaldrive]  repo
                """.Replace("\r\n", "\n"));
        await Assert.That(window.Settings.CollapsedSections).IsEquivalentTo(["Favourites"]);

        window.Click("Favourites");
        await Assert.That(window.Tree()).Contains("[house]  Home");
        await Assert.That(window.Settings.CollapsedSections).IsEmpty();
    }

    [Test]
    public async Task FoldersGoneToAreListedUnderRecentTheLatestFirst()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ExpandToOpenFolder = false;
        window.Folder("one");
        window.Folder("two");
        window.Run(Browser.Command.Refresh);

        window.Click("one", clicks: 2);
        window.Run(Browser.Command.Up);
        window.Click("two", clicks: 2);

        // Not Home, nor docs, which the sidebar has anyway.
        window.Run(Browser.Command.Up);
        window.Click("docs", clicks: 2);
        await Assert.That(window.Tree()).Contains("  Recent\n  [chevron.forward]  [clock]  two\n  [chevron.forward]  [clock]  one\n  Locations");
    }

    [Test]
    public async Task WithRecentOffNoneAreListed()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ShowRecent = false;
        window.Folder("one");
        window.Run(Browser.Command.Refresh);

        window.Click("one", clicks: 2);

        await Assert.That(window.Tree()).DoesNotContain("Recent");
    }

    [Test]
    public async Task AFoldersMenuInTheSidebar()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClick("docs", last: true);

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Open in New Tab | Open in New Window (greyed) | - | Reveal in Finder | Open in Terminal | Copy Path | - | Pin to Sidebar"]);
        await Assert.That(window.Titles).IsEqualTo("Home, docs");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task ARecentFolderCanBeRemovedFromRecent()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Settings.ExpandToOpenFolder = false;
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);
        window.Head.MenuAnswers.Enqueue(6);

        window.RightClick("clock");

        await Assert.That(window.Head.Log[0]).EndsWith("Pin to Sidebar | Remove from Recent");
        await Assert.That(window.Settings.RecentFolders).IsEmpty();
        await Assert.That(window.Tree()).DoesNotContain("Recent");
    }

    [Test]
    public async Task ARowsMenuPinsAFolder()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Head.MenuAnswers.Enqueue(4001);

        window.RightClick("docs");

        await Assert.That(window.Head.Log[0]).Contains("Copy Path | Pin to Sidebar | - | Compress “docs” | - | Rename…");
        await Assert.That(window.Tree()).Contains("  Pinned\n  [chevron.forward]  [pin]  docs\n  Locations");
    }

    [Test]
    public async Task PinOrUnpinThisFolderIsForTheFolderShown()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Click("repo", clicks: 2);

        window.Run(Browser.Command.PinFolder);
        await Assert.That(string.Join(", ", window.Settings.PinnedFolders.Select(Path.GetFileName))).IsEqualTo("repo");

        window.Run(Browser.Command.PinFolder);
        await Assert.That(window.Settings.PinnedFolders).IsEmpty();
    }

    [Test]
    public async Task TheEdgeDraggedMakesTheSidebarWiderAndTheRowsStartPastIt()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Draw();

        window.Browser.Handle(new(InputKind.MouseDown, X: 189, Y: 300));
        window.Browser.Handle(new(InputKind.MouseDragged, X: 260, Y: 310));
        window.Browser.Handle(new(InputKind.MouseUp, X: 260, Y: 310));

        await Assert.That(window.Settings.TreeWidth).IsEqualTo(260);
        await Assert.That(window.Browser.SidebarBounds.Width).IsEqualTo(260);
        var name = window.Browser.Draw().Items.First(_ => _.Text == "docs");
        await Assert.That(name.Bounds.X).IsEqualTo(296);

        // No narrower than its names need, nor wider than half the window.
        window.Browser.Handle(new(InputKind.MouseDown, X: 259, Y: 300));
        window.Browser.Handle(new(InputKind.MouseDragged, X: 20, Y: 300));
        await Assert.That(window.Settings.TreeWidth).IsEqualTo(140);
        window.Browser.Handle(new(InputKind.MouseDragged, X: 900, Y: 300));
        await Assert.That(window.Settings.TreeWidth).IsEqualTo(550);
    }

    [Test]
    public async Task TheWheelScrollsTheSidebarWhereItsFoldersRunPastTheBottom()
    {
        using var window = TestWindow.Open(name: "Home");
        for (var index = 0; index < 30; index++)
        {
            window.Folder($"docs/part {index}");
        }

        var docs = window.Find("docs", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: 14, Y: docs.Y));
        await Assert.That(window.Tree()).Contains("[house]  Home");

        window.Browser.Handle(new(InputKind.Wheel, X: 50, Y: 300, Amount: 10));

        await Assert.That(window.Tree()).DoesNotContain("[house]  Home");
        await Assert.That(window.Tree()).Contains("part 12");
        await Assert.That(window.Browser.Draw().Scrollers.Select(_ => _.Id)).Contains(7);
    }

    [Test]
    public async Task TheTreeOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        window.Settings.PinnedFolders.Add(Path.Combine(window.Root, "docs"));
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);

        await Verify(window.Svg(), "svg");
    }
}
