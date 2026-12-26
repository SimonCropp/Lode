/// <summary>
/// More than one window: another opened, a tab moved to another window or to one of its own, by
/// a command or dragged there, and what closing one, and quitting, leave for the next start.
/// </summary>
public class WindowsTests
{
    static string Docs(TestWindow window) =>
        Path.Combine(window.Root, "docs");

    static string Repo(TestWindow window) =>
        Path.Combine(window.Root, "repo");

    // The button pressed on a tab, dragged to a point, and let go there.
    static void DragTab(TestWindow window, string tab, float x, float y)
    {
        PressTab(window, tab, x, y);
        window.Browser.Handle(new(InputKind.MouseUp, X: x, Y: y));
    }

    // The button pressed on a tab and dragged to a point, with the button still held.
    static void PressTab(TestWindow window, string tab, float x, float y)
    {
        var from = window.Find(tab, last: true);
        window.Browser.Handle(new(InputKind.MouseDown, X: from.X, Y: from.Y));
        window.Browser.Handle(new(InputKind.MouseDragged, X: x, Y: y));
    }

    [Test]
    public async Task NewWindowOpensAnotherOnTheFolderShown()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        several.First.Click("docs", clicks: 2);

        var second = several.New();

        await Assert.That(several.Windows.Open.Count).IsEqualTo(2);
        await Assert.That(second.Titles).IsEqualTo("docs");
        await Assert.That(second.Names).IsEqualTo("guide.md");
        await Assert.That(several.First.Titles).IsEqualTo("docs");

        // The new one is in front: the next command of the menu bar is for it.
        await Assert.That(several.Windows.Front).IsEqualTo(second.Browser);
    }

    [Test]
    public async Task ANewWindowIsALittleDownAndRightOfTheOneItWasAskedForIn()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        several.First.Browser.Placement = new(100, 80, 900, 628);

        several.New();

        await Assert.That(several.Places[^1]).IsEqualTo(new Rectangle(130, 110, 900, 628));
    }

    // Minimized, or full screen: the new one opens in the middle of the screen.
    [Test]
    public async Task WhereTheWindowIsIsNotKnownANewOneIsGivenNoPlace()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));

        several.New();

        await Assert.That(several.Places[^1]).IsNull();
    }

    // In turn with the other tests that search: see FindInFilesTests.
    [Test]
    [NotInParallel(nameof(ActionLog))]
    public async Task FromWhatFindInFilesFoundANewWindowIsOnTheHomeFolder()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        several.First.Write("docs/words.txt", "lode");
        several.First.Run(Browser.Command.FindInFiles);
        several.First.Type("lode");
        several.First.Key(KeyCodes.Return);
        await several.First.Searched();
        await Assert.That(several.First.Tab.Found).IsNotNull();

        var second = several.New();

        await Assert.That(second.Titles).IsEqualTo("Home");
    }

    // A window on its own, as a test of one is: there is no other to open.
    [Test]
    public async Task AWindowOnItsOwnOpensNoOther()
    {
        using var window = TestWindow.Open(name: "Home");
        Three(window);

        window.Run(Browser.Command.NewWindow);
        window.Run(Browser.Command.MoveTabToNewWindow);

        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
        await Assert.That(window.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task TheMenuBarHasTheWindowsCommands()
    {
        var items = MenuBar.Build();

        var opened = items.Single(_ => _.Id == (int) Browser.Command.NewWindow);
        await Assert.That(opened.Title).IsEqualTo("New Window");
        await Assert.That(Browser.KeyText(opened)).IsEqualTo("⌘N");
        await Assert.That(items[opened.Parent].Title).IsEqualTo("File");

        var closed = items.Single(_ => _.Id == (int) Browser.Command.CloseWindow);
        await Assert.That(Browser.KeyText(closed)).IsEqualTo("⇧⌘W");

        // The Window menu is the one macOS lists the open windows in, and no other is.
        var moved = items.Single(_ => _.Id == (int) Browser.Command.MoveTabToNewWindow);
        await Assert.That(items[moved.Parent].Title).IsEqualTo("Window");
        await Assert.That(items[moved.Parent].ListsWindows).IsTrue();
        await Assert.That(items.Count(_ => _.ListsWindows)).IsEqualTo(1);
    }

    [Test]
    public async Task ATabMovedToANewWindowTakesItsHistoryAndWhatIsPicked()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        first.Run(Browser.Command.NewTab);
        first.Click("docs", clicks: 2);
        first.Click("guide.md");
        first.Browser.Placement = new(100, 80, 900, 628);

        first.Run(Browser.Command.MoveTabToNewWindow);

        var second = several.Opened[^1];
        await Assert.That(first.Titles).IsEqualTo("Home");
        await Assert.That(second.Titles).IsEqualTo("docs");
        await Assert.That(second.Names).IsEqualTo("guide.md");
        await Assert.That(second.Selected).IsEqualTo("guide.md");
        await Assert.That(several.Places[^1]).IsEqualTo(new Rectangle(130, 110, 900, 628));
        await Assert.That(several.Raised).IsEquivalentTo([second.Browser]);

        // Back in the window it is now in goes where it had been.
        second.Run(Browser.Command.Back);
        await Assert.That(second.Where).IsEqualTo(".");

        // It was moved, not closed: there is nothing to bring back.
        first.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(first.Titles).IsEqualTo("Home");
    }

    // It would only swap one window for another.
    [Test]
    public async Task AWindowsOnlyTabIsNotMovedToANewWindow()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));

        several.First.Run(Browser.Command.MoveTabToNewWindow);

        await Assert.That(several.Opened.Count).IsEqualTo(1);
        await Assert.That(several.First.Titles).IsEqualTo("Home");
        await Assert.That(several.First.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task ATabsMenuMovesItToANewWindow()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        Three(first);
        first.Head.MenuAnswers.Enqueue(7);

        first.RightClick("docs", last: true);

        await Assert.That(first.Head.Log[^1]).StartsWith("menu: Duplicate Tab | Pin to Sidebar | Move to New Window | - | Close Tab");
        await Assert.That(first.Titles).IsEqualTo("Home, repo");
        await Assert.That(several.Opened[^1].Titles).IsEqualTo("docs");
    }

    [Test]
    public async Task ATabDraggedOntoAnotherWindowsTabsGoesBetweenTheTwoItWasLetGoOn()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        second.Browser.Open([Docs(first), Repo(first)]);
        first.Run(Browser.Command.NewTab);
        first.Click("docs", clicks: 2);
        first.Click("guide.md");
        await Assert.That(first.Titles).IsEqualTo("Home, docs");
        await Assert.That(second.Titles).IsEqualTo("Home, docs, repo");

        // Over the second window's row, nearest the edge between its first tab and its second.
        var edge = second.Find("docs", last: true).X - 100;
        several.Spot = new(second.Browser, new(edge, 17), new(700, 300));
        DragTab(first, "docs", 400, 300);

        await Assert.That(first.Titles).IsEqualTo("Home");
        await Assert.That(second.Titles).IsEqualTo("Home, docs, docs, repo");
        await Assert.That(second.Browser.Active).IsEqualTo(1);
        await Assert.That(second.Selected).IsEqualTo("guide.md");
        await Assert.That(several.Raised).IsEquivalentTo([second.Browser]);
        await Assert.That(several.Windows.Front).IsEqualTo(second.Browser);
        await Assert.That(several.Opened.Count).IsEqualTo(2);
    }

    [Test]
    public async Task LetGoOnAnotherWindowAwayFromItsTabsItGoesAfterThem()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        first.Browser.Open([Docs(first)]);

        several.Spot = new(second.Browser, new(300, 260), new(700, 300));
        DragTab(first, "docs", 400, 300);

        await Assert.That(first.Titles).IsEqualTo("Home");
        await Assert.That(second.Titles).IsEqualTo("Home, docs");
        await Assert.That(second.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task ATabDraggedOffTheRowAndLetGoOnNoOtherWindowGetsOneOfItsOwnUnderThePointer()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        first.Browser.Open([Docs(first)]);
        first.Browser.Size = new(900, 600);
        first.Browser.Placement = new(100, 80, 900, 628);

        // In the window it is from counts too: one that fills the screen leaves nowhere else.
        several.Spot = new(first.Browser, new(400, 300), new(500, 408));
        DragTab(first, "docs", 400, 300);

        await Assert.That(first.Titles).IsEqualTo("Home");
        var second = several.Opened[^1];
        await Assert.That(second.Titles).IsEqualTo("docs");

        // Its one tab, 220 wide under a title bar of 28, is where the pointer let go.
        await Assert.That(several.Places[^1]).IsEqualTo(new Rectangle(390, 363, 900, 628));
    }

    [Test]
    public async Task WithNothingToSayWhereItWasLetGoItsWindowIsBesideTheOneItLeft()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        first.Browser.Open([Docs(first)]);
        first.Browser.Placement = new(100, 80, 900, 628);
        several.Windows.SpotOf = null;

        DragTab(first, "docs", 400, 300);

        await Assert.That(several.Opened[^1].Titles).IsEqualTo("docs");
        await Assert.That(several.Places[^1]).IsEqualTo(new Rectangle(130, 110, 900, 628));
    }

    [Test]
    public async Task ATabDraggedALittleWayFromTheRowIsStillMovedAlongIt()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        Three(first);
        var home = first.Find("Home", last: true);

        // Twenty points under the row, which a hand moving along it strays by.
        DragTab(first, "repo", home.X, 34 + 20);

        await Assert.That(first.Titles).IsEqualTo("repo, Home, docs");
        await Assert.That(several.Opened.Count).IsEqualTo(1);
    }

    [Test]
    public async Task AWindowsOnlyTabLetGoAwayFromTheOthersStaysWhereItIs()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));

        several.Spot = new(null, default, new(500, 408));
        DragTab(several.First, "Home", 400, 300);
        several.Windows.Sweep();

        await Assert.That(several.Opened.Count).IsEqualTo(1);
        await Assert.That(several.First.Titles).IsEqualTo("Home");
        await Assert.That(several.Windows.Ended).IsFalse();
    }

    [Test]
    public async Task AWindowsOnlyTabLetGoOnAnotherWindowGoesThereAndItsWindowCloses()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        first.Click("docs", clicks: 2);
        var second = several.New();
        second.Run(Browser.Command.Home);
        several.Windows.Fronted(first.Browser);

        several.Spot = new(second.Browser, new(300, 260), new(700, 300));
        DragTab(first, "docs", 400, 300);
        several.Windows.Sweep();

        await Assert.That(second.Titles).IsEqualTo("Home, docs");
        await Assert.That(several.Shut).IsEquivalentTo([first.Browser]);
        await Assert.That(several.Windows.Open).IsEquivalentTo([second.Browser]);
        await Assert.That(several.Windows.Ended).IsFalse();

        // Left with no tabs, it is nothing to open on next time, and nothing to bring back.
        await Assert.That(first.Settings.Tabs).IsEmpty();
        second.Run(Browser.Command.ReopenClosedTab);
        await Assert.That(second.Titles).IsEqualTo("Home, docs");
    }

    [Test]
    public async Task WhileATabIsDraggedOverAnotherWindowThatWindowSaysWhereItWouldGo()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        second.Browser.Open([Docs(first), Repo(first)]);
        first.Browser.Open([Docs(first)]);

        several.Spot = new(second.Browser, new(second.Find("repo", last: true).X - 100, 17), new(700, 300));
        var docs = first.Find("docs", last: true);
        PressTab(first, "docs", 400, 300);

        await Assert.That(second.Browser.TabComing).IsEqualTo(2);
        await Assert.That(second.Browser.Dirty).IsTrue();
        await Assert.That(first.Browser.TabComing).IsNull();

        // Brought back to its own row, it is for none of them.
        first.Browser.Handle(new(InputKind.MouseDragged, X: docs.X, Y: docs.Y));
        await Assert.That(second.Browser.TabComing).IsNull();

        first.Browser.Handle(new(InputKind.MouseUp, X: docs.X, Y: docs.Y));
        await Assert.That(first.Titles).IsEqualTo("Home, docs");
        await Assert.That(second.Titles).IsEqualTo("Home, docs, repo");
    }

    [Test]
    public async Task ATabDraggedOffTheRowIsDrawnUnderThePointer()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        Three(first);

        PressTab(first, "docs", 420, 260);

        await Verify(first.Svg(), "svg");
    }

    [Test]
    public async Task WhereATabDraggedOverFromAnotherWindowWouldGoIsMarked()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;

        // The tabs and the rows, with Changes put away.
        first.Settings.GitPanePutAway = true;
        var second = several.New();
        second.Browser.Open([Docs(first), Repo(first)]);
        first.Browser.Open([Docs(first)]);

        several.Spot = new(second.Browser, new(second.Find("repo", last: true).X - 100, 17), new(700, 300));
        PressTab(first, "docs", 400, 300);

        await Verify(second.Svg(), "svg");
    }

    [Test]
    public async Task ATabClosedInOneWindowIsBroughtBackInAnother()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        first.Browser.Open([Docs(first)]);
        first.Run(Browser.Command.CloseTab);

        second.Run(Browser.Command.ReopenClosedTab);

        await Assert.That(first.Titles).IsEqualTo("Home");
        await Assert.That(second.Titles).IsEqualTo("Home, docs");
    }

    // Whatever is under way goes on, with the windows left to show it.
    [Test]
    public async Task ClosingOneOfSeveralAsksNothingAndLeavesTheOthers()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        second.Browser.Open([Docs(first)]);
        second.Browser.Placement = new(40, 50, 800, 500);
        first.Actions.Add(
            new("Pull", [Repo(first)])
            {
                Summary = "Running…",
                Cancellation = new()
            });

        second.Browser.Handle(new(InputKind.Close));
        several.Windows.Sweep();

        await Assert.That(first.Head.Log).IsEmpty();
        await Assert.That(several.Shut).IsEquivalentTo([second.Browser]);
        await Assert.That(several.Windows.Open).IsEquivalentTo([first.Browser]);
        await Assert.That(several.Windows.Ended).IsFalse();

        // Its tabs, and where it was, are what a start would open, until another closes.
        await Assert.That(first.Settings.Tabs).IsEquivalentTo([first.Root, Docs(first)]);
        await Assert.That(first.Settings.Left).IsEqualTo(40);
        await Assert.That(first.Settings.RestartWindows).IsEmpty();
    }

    [Test]
    public async Task TheTabsOfAWindowClosedAreBroughtBackInAnother()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        second.Browser.Open([Docs(first), Repo(first)]);

        second.Run(Browser.Command.CloseWindow);
        several.Windows.Sweep();
        first.Run(Browser.Command.ReopenClosedTab);
        first.Run(Browser.Command.ReopenClosedTab);

        await Assert.That(first.Titles).IsEqualTo("Home, repo, docs");
    }

    [Test]
    public async Task TheLastTabsCloseIsItsWindowsAlone()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var second = several.New();

        second.Run(Browser.Command.CloseTab);
        several.Windows.Sweep();

        await Assert.That(several.Windows.Open).IsEquivalentTo([several.First.Browser]);
        await Assert.That(several.Windows.Ended).IsFalse();
        await Assert.That(several.First.Browser.Closed).IsFalse();
    }

    [Test]
    public async Task TheLastWindowClosedEndsLodeAndAsksFirstWhileSomethingIsUnderWay()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        second.Browser.Handle(new(InputKind.Close));
        several.Windows.Sweep();
        first.Actions.Add(
            new("Pull", [Repo(first)])
            {
                Summary = "Running…",
                Cancellation = new()
            });

        // Cancel is the first button, and what is answered where the test says nothing.
        first.Browser.Handle(new(InputKind.Close));
        several.Windows.Sweep();
        await Assert.That(first.Head.Log).IsEquivalentTo(["ask: Quit Lode with this still under way?"]);
        await Assert.That(several.Windows.Ended).IsFalse();

        first.Head.AskAnswers.Enqueue(1);
        first.Browser.Handle(new(InputKind.Close));
        several.Windows.Sweep();

        await Assert.That(several.Windows.Ended).IsTrue();
        await Assert.That(several.Windows.Open).IsEmpty();
        await Assert.That(first.Settings.Tabs).IsEquivalentTo([first.Root]);
        await Assert.That(first.Settings.RestartWindows).IsEmpty();
    }

    [Test]
    public async Task QuitEndsLodeWithEveryWindowKeptForTheNextStart()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        first.Browser.Placement = new(100, 80, 900, 628);
        var second = several.New();
        second.Browser.Open([Docs(first), Repo(first)]);
        second.Run(Browser.Command.PreviousTab);
        second.Browser.Placement = new(130, 110, 800, 500);

        second.Browser.Handle(new(InputKind.Quit));
        several.Windows.Sweep();

        await Assert.That(several.Windows.Ended).IsTrue();
        await Assert.That(second.Browser.Quitting).IsTrue();

        // The one in front last, so it is the one a start opens in front, and its tabs are
        // what a start that opens one window opens.
        var saved = first.Settings.RestartWindows;
        await Assert.That(saved.Count).IsEqualTo(2);
        await Assert.That(saved[0].Tabs).IsEquivalentTo([first.Root]);
        await Assert.That(saved[0].Left).IsEqualTo(100);
        await Assert.That(saved[0].Width).IsEqualTo(900);
        await Assert.That(saved[1].Tabs).IsEquivalentTo([first.Root, Docs(first), Repo(first)]);
        await Assert.That(saved[1].ActiveTab).IsEqualTo(1);
        await Assert.That(saved[1].Top).IsEqualTo(110);
        await Assert.That(saved[1].Height).IsEqualTo(500);
        await Assert.That(first.Settings.Tabs).IsEquivalentTo([first.Root, Docs(first), Repo(first)]);
        await Assert.That(first.Settings.Left).IsEqualTo(130);
    }

    [Test]
    public async Task QuitWithOneWindowKeepsOnlyItsTabs()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        several.First.Browser.Open([Docs(several.First)]);

        several.First.Browser.Handle(new(InputKind.Quit));
        several.Windows.Sweep();

        await Assert.That(several.Windows.Ended).IsTrue();
        await Assert.That(several.First.Settings.RestartWindows).IsEmpty();
        await Assert.That(several.First.Settings.Tabs).IsEquivalentTo([several.First.Root, Docs(several.First)]);
    }

    [Test]
    public async Task QuitWhileSomethingIsUnderWayAsksOnceForThemAll()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        first.Actions.Add(
            new("Pull", [Repo(first)])
            {
                Summary = "Running…",
                Cancellation = new()
            });

        second.Browser.Handle(new(InputKind.Quit));
        several.Windows.Sweep();

        await Assert.That(first.Head.Log).IsEquivalentTo(["ask: Quit Lode with this still under way?"]);
        await Assert.That(several.Windows.Ended).IsFalse();
        await Assert.That(several.Windows.Open.Count).IsEqualTo(2);
    }

    [Test]
    public async Task AStartOpensEveryWindowLodeWasQuitWith()
    {
        using var first = TestWindow.Open(name: "Home");
        first.Settings.RestartWindows =
        [
            new()
            {
                Left = 100,
                Top = 80,
                Width = 900,
                Height = 628,
                Tabs = [first.Root]
            },
            new()
            {
                Tabs = [Docs(first), Path.Combine(first.Root, "gone"), Repo(first)],
                ActiveTab = 2
            }
        ];
        var several = new TestWindows(first, started: false);

        several.Windows.Start([]);

        await Assert.That(several.Opened.Count).IsEqualTo(2);
        await Assert.That(several.Opened[0].Titles).IsEqualTo("Home");
        await Assert.That(several.Places[0]).IsEqualTo(new Rectangle(100, 80, 900, 628));
        await Assert.That(several.Opened[0].Browser.Placement).IsEqualTo(new Rectangle(100, 80, 900, 628));

        // A folder gone since is no tab, and the one that showed is the one of those left that
        // is nearest where it was.
        await Assert.That(several.Opened[1].Titles).IsEqualTo("docs, repo");
        await Assert.That(several.Opened[1].Browser.Active).IsEqualTo(1);
        await Assert.That(several.Places[1]).IsNull();
        await Assert.That(several.Front).IsEqualTo("docs, repo");

        // Forgotten, so the start after this opens one window again.
        await Assert.That(first.Settings.RestartWindows).IsEmpty();
    }

    [Test]
    public async Task AStartGivenSomethingToOpenOpensOneWindowOnIt()
    {
        using var first = TestWindow.Open(name: "Home");
        first.Settings.RestartWindows =
        [
            new()
            {
                Tabs = [first.Root]
            },
            new()
            {
                Tabs = [Repo(first)]
            }
        ];
        var several = new TestWindows(first, started: false);

        several.Windows.Start([Docs(first)]);

        await Assert.That(several.Opened.Count).IsEqualTo(1);
        await Assert.That(several.Opened[0].Titles).IsEqualTo("docs");
        await Assert.That(first.Settings.RestartWindows).IsEmpty();
    }

    [Test]
    public async Task AStartWithNothingKeptOpensOneWindowWhereTheLastWas()
    {
        using var first = TestWindow.Open(name: "Home");
        first.Settings.Tabs = [Docs(first), Repo(first)];
        first.Settings.ActiveTab = 1;
        first.Settings.Left = 60;
        first.Settings.Top = 70;
        first.Settings.Width = 1000;
        first.Settings.Height = 640;
        var several = new TestWindows(first, started: false);

        several.Windows.Start([]);

        await Assert.That(several.Opened.Count).IsEqualTo(1);
        await Assert.That(several.Opened[0].Titles).IsEqualTo("docs, repo");
        await Assert.That(several.Opened[0].Where).IsEqualTo("repo");
        await Assert.That(several.Places[0]).IsEqualTo(new Rectangle(60, 70, 1000, 640));
    }

    [Test]
    public async Task TheWindowToldToBeInFrontIsTheOneInFront()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var second = several.New();
        await Assert.That(several.Windows.Front).IsEqualTo(second.Browser);

        several.Windows.Fronted(several.First.Browser);

        await Assert.That(several.Windows.Front).IsEqualTo(several.First.Browser);
        await Assert.That(several.Windows.Open.Count).IsEqualTo(2);

        // One that is no window of these is none of them.
        several.Windows.Fronted(several.First.Another().Browser);
        await Assert.That(several.Windows.Front).IsEqualTo(several.First.Browser);
        await Assert.That(several.Windows.Open.Count).IsEqualTo(2);
    }

    [Test]
    public async Task TheBackgroundFetchIsToldWhatEveryWindowShows()
    {
        using var several = new TestWindows(TestWindow.Open(name: "Home"));
        var first = several.First;
        var second = several.New();
        var third = several.New();
        second.Click("docs", clicks: 2);

        await Assert.That(several.Windows.Showing()).IsEquivalentTo([first.Root, Docs(first)]);
        await Assert.That(third.Where).IsEqualTo(".");
    }

    static void Three(TestWindow window) =>
        window.Browser.Open([Docs(window), Repo(window)]);
}
