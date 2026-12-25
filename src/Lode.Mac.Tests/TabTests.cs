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

    // Home, docs and repo, each in a tab, the last in front.
    static void Three(TestWindow window) =>
        window.Browser.Open([Path.Combine(window.Root, "docs"), Path.Combine(window.Root, "repo")]);
}
