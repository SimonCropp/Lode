/// <summary>
/// The tabs' own commands: the ones closed and brought back, a tab's menu, moving one along the
/// row, and pinning its folder.
/// </summary>
public class TabTests
{
    [Test]
    public async Task ATabClosedIsBroughtBack()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Click("docs", clicks: 2);
        window.Run(Browser.Command.NewTab);
        window.Run(Browser.Command.Home);
        await Assert.That(window.Titles).IsEqualTo("docs, Home");

        window.Run(Browser.Command.PreviousTab);
        window.Run(Browser.Command.CloseTab);
        await Assert.That(window.Titles).IsEqualTo("Home");

        window.Run(Browser.Command.ReopenClosedTab);

        await Assert.That(window.Titles).IsEqualTo("Home, docs");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task TheLastClosedComesBackFirst()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Run(Browser.Command.CloseTab);
        window.Run(Browser.Command.CloseTab);
        await Assert.That(window.Titles).IsEqualTo("Home");

        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("Home, docs");

        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");

        // No more to bring back.
        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
    }

    [Test]
    public async Task OneWhoseFolderHasGoneSaysSo()
    {
        using var window = TestWindow.Open(name: "Home");
        var gone = window.Folder("gone");
        window.Browser.Open([gone]);
        window.Run(Browser.Command.CloseTab);
        Directory.Delete(gone);

        window.Run(Browser.Command.ReopenClosedTab);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “gone” is no longer there"]);
        await Assert.That(window.Titles).IsEqualTo("Home");
    }

    [Test]
    public async Task ATabsMenu()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Run(Browser.Command.CloseTab);

        window.RightClick("Home", last: true);

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Duplicate Tab | Pin to Sidebar | Move to New Window (greyed) | - | Close Tab | Close Other Tabs | Close Tabs to the Right | - | Reopen Closed Tab | Recently Closed | repo"]);
    }

    [Test]
    public async Task WithOneTabAndNoneClosedTheRestIsGreyed()
    {
        using var window = TestWindow.Open(name: "Home");

        window.RightClick("Home", last: true);

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Duplicate Tab | Pin to Sidebar | Move to New Window (greyed) | - | Close Tab | Close Other Tabs (greyed) | Close Tabs to the Right (greyed) | - | Reopen Closed Tab (greyed)"]);
    }

    [Test]
    public async Task DuplicatePutsAnotherBesideIt()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClick("Home", last: true);

        await Assert.That(window.Titles).IsEqualTo("Home, Home, docs, repo");
        await Assert.That(window.Browser.Active).IsEqualTo(1);
    }

    [Test]
    public async Task CloseOtherTabsLeavesTheOneClicked()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Head.MenuAnswers.Enqueue(4);

        window.RightClick("docs", last: true);

        await Assert.That(window.Titles).IsEqualTo("docs");
        await Assert.That(window.Where).IsEqualTo("docs");

        // Each is there to bring back.
        window.Run(Browser.Command.ReopenClosedTab);
        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("docs, repo, Home");
    }

    [Test]
    public async Task CloseTabsToTheRightLeavesThoseBefore()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Head.MenuAnswers.Enqueue(5);

        window.RightClick("Home", last: true);

        await Assert.That(window.Titles).IsEqualTo("Home");
        await Assert.That(window.Where).IsEqualTo(".");
    }

    [Test]
    public async Task RecentlyClosedBringsBackTheOnePicked()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Run(Browser.Command.CloseTab);
        window.Run(Browser.Command.CloseTab);

        // The last closed first: docs, then repo.
        window.Head.MenuAnswers.Enqueue(101);
        window.RightClick("Home", last: true);

        await Assert.That(window.Head.Log[0]).EndsWith("Recently Closed | docs | repo");
        await Assert.That(window.Titles).IsEqualTo("Home, repo");

        window.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(window.Titles).IsEqualTo("Home, repo, docs");
    }

    [Test]
    public async Task ATabDraggedAlongTheRowGoesWhereItIsLetGo()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        var repo = window.Find("repo", last: true);
        var home = window.Find("Home", last: true);

        window.Browser.Handle(new(InputKind.MouseDown, X: repo.X, Y: repo.Y));
        window.Browser.Handle(new(InputKind.MouseDragged, X: home.X, Y: home.Y));
        window.Browser.Handle(new(InputKind.MouseUp, X: home.X, Y: home.Y));

        await Assert.That(window.Titles).IsEqualTo("repo, Home, docs");
        await Assert.That(window.Where).IsEqualTo("repo");
    }

    [Test]
    public async Task APressThatBarelyMovesIsAClick()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        var docs = window.Find("docs", last: true);

        window.Browser.Handle(new(InputKind.MouseDown, X: docs.X, Y: docs.Y));
        window.Browser.Handle(new(InputKind.MouseDragged, X: docs.X + 3, Y: docs.Y));
        window.Browser.Handle(new(InputKind.MouseUp, X: docs.X + 3, Y: docs.Y));

        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task ADragAfterTheButtonIsUpMovesNothing()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        var repo = window.Find("repo", last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: repo.X, Y: repo.Y));
        window.Browser.Handle(new(InputKind.MouseUp, X: repo.X, Y: repo.Y));

        window.Browser.Handle(new(InputKind.MouseDragged, X: 20, Y: repo.Y));

        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
    }

    [Test]
    public async Task MoveTabLeftAndRightKeepItInFront()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);

        window.Run(Browser.Command.MoveTabLeft);
        await Assert.That(window.Titles).IsEqualTo("Home, repo, docs");
        await Assert.That(window.Where).IsEqualTo("repo");

        window.Run(Browser.Command.MoveTabLeft);
        window.Run(Browser.Command.MoveTabLeft);
        await Assert.That(window.Titles).IsEqualTo("repo, Home, docs");

        window.Run(Browser.Command.MoveTabRight);
        await Assert.That(window.Titles).IsEqualTo("Home, repo, docs");
        await Assert.That(window.Where).IsEqualTo("repo");
    }

    [Test]
    public async Task PinningATabsFolderPutsItInTheSidebar()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Click("repo", clicks: 2);
        window.Click("src", clicks: 2);
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClick("src", last: true);

        await Assert.That(string.Join(", ", window.Settings.PinnedFolders.Select(Path.GetFileName))).IsEqualTo("src");
        await Assert.That(window.Tree()).Contains("  Pinned\n> [chevron.forward]  [pin]  src");

        // Its menu then unpins it.
        window.Head.MenuAnswers.Enqueue(2);
        window.RightClick("src", last: true);
        await Assert.That(window.Head.Log[^1]).StartsWith("menu: Duplicate Tab | Unpin from Sidebar");
        await Assert.That(window.Settings.PinnedFolders).IsEmpty();
        await Assert.That(window.Tree()).DoesNotContain("Pinned");
    }

    // The button pressed on a tab and dragged to a point, with the button still held.
    static void PressTab(TestWindow window, string tab, float x, float y)
    {
        var from = window.Find(tab, last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: from.X, Y: from.Y));
        window.Browser.Handle(new(InputKind.MouseDragged, X: x, Y: y));
    }

    [Test]
    public async Task ATabLetGoOverTheSidebarPinsItsFolderAndStaysWhereItWas()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Open([Path.Combine(window.Root, "repo", "src"), Path.Combine(window.Root, "repo")]);

        PressTab(window, "src", 60, 300);
        window.Browser.Handle(new(InputKind.MouseUp, X: 60, Y: 300));

        await Assert.That(string.Join(", ", window.Settings.PinnedFolders.Select(Path.GetFileName))).IsEqualTo("src");
        await Assert.That(window.Tree()).Contains("  Pinned\n> [chevron.forward]  [pin]  src");
        await Assert.That(window.Titles).IsEqualTo("Home, src, repo");

        // In front, as any tab pressed is.
        await Assert.That(window.Where).IsEqualTo("repo/src");
    }

    // Let go there a second time, it is pinned still: a drop is no toggle.
    [Test]
    public async Task ATabWhoseFolderIsPinnedAlreadyLeavesItPinned()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        window.Settings.PinnedFolders.Add(Path.Combine(window.Root, "docs"));

        PressTab(window, "docs", 60, 300);
        window.Browser.Handle(new(InputKind.MouseUp, X: 60, Y: 300));

        await Assert.That(string.Join(", ", window.Settings.PinnedFolders.Select(Path.GetFileName))).IsEqualTo("docs");
    }

    [Test]
    public async Task ATabDraggedOverTheSidebarAndBackToTheRowPinsNothing()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);
        var home = window.Find("Home", last: true);

        PressTab(window, "repo", 60, 300);
        window.Browser.Handle(new(InputKind.MouseDragged, X: home.X, Y: home.Y));
        window.Browser.Handle(new(InputKind.MouseUp, X: home.X, Y: home.Y));

        await Assert.That(window.Settings.PinnedFolders).IsEmpty();
        await Assert.That(window.Titles).IsEqualTo("repo, Home, docs");
    }

    // With other windows to go to, the sidebar is still for pinning: the tab stays in its own.
    [Test]
    public async Task OverTheSidebarATabIsNotOnItsWayToAnotherWindow()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        Three(first);

        PressTab(first, "docs", 60, 300);
        first.Browser.Handle(new(InputKind.MouseUp, X: 60, Y: 300));

        await Assert.That(several.Opened.Count).IsEqualTo(1);
        await Assert.That(first.Titles).IsEqualTo("Home, docs, repo");
        await Assert.That(string.Join(", ", first.Settings.PinnedFolders.Select(Path.GetFileName))).IsEqualTo("docs");
    }

    // What Find in Files found is of no folder to pin.
    [Test]
    public async Task FindResultsDraggedOverTheSidebarPinsNothing()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Write("docs/one.txt", "alpha one\n");
        window.Run(Browser.Command.FindInFiles);
        window.Type("alpha");
        window.Key(KeyCodes.Return);
        await window.Searched();

        PressTab(window, "Find Results", 60, 300);
        window.Browser.Handle(new(InputKind.MouseUp, X: 60, Y: 300));

        await Assert.That(window.Settings.PinnedFolders).IsEmpty();
    }

    [Test]
    public async Task ATabDraggedOverTheSidebarEdgesItToSayItWouldBePinned()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);

        PressTab(window, "docs", 90, 260);

        await Verify(window.Svg(), "svg");
    }

    // Home, docs and repo, each in a tab, the last in front.
    static void Three(TestWindow window) =>
        window.Browser.Open([Path.Combine(window.Root, "docs"), Path.Combine(window.Root, "repo")]);
}
