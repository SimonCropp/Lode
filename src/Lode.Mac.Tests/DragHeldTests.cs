/// <summary>
/// A drag held where it is: over a closed folder of the sidebar, which opens, over a tab, which
/// comes to the front, and near the top or bottom of the rows or of the sidebar, which scroll.
/// </summary>
public class DragHeldTests
{
    static readonly TimeSpan moment = TimeSpan.FromMilliseconds(100);

    // A file from another app, held at a point.
    static void Hold(TestWindow window, PointF at) =>
        window.DragOver(Path.Combine(window.Root, "docs", "guide.md"), at);

    // Where a name is in the sidebar, which lists some of what the rows do.
    static PointF InSidebar(TestWindow window, string name)
    {
        var item = window.Browser.Draw().Items.First(_ => _.Kind == ItemKind.Text && _.Text == name && _.Bounds.Right <= window.Browser.SidebarBounds.Right);
        return new(item.Bounds.X + 4, item.Bounds.Y + item.Bounds.Height / 2);
    }

    // The rows' own place, which the sidebar's bottom is level with.
    static RectangleF Rows(TestWindow window)
    {
        var sidebar = window.Browser.SidebarBounds;
        return new(sidebar.Right, sidebar.Y + 24, window.Browser.Size.Width - sidebar.Right, sidebar.Height - 24);
    }

    static void Many(TestWindow window)
    {
        for (var index = 0; index < 60; index++)
        {
            window.File($"file {index:00}.txt", 10);
        }

        window.Run(Browser.Command.Refresh);
    }

    [Test]
    public async Task HeldOverAClosedFolderOfTheSidebarADragOpensIt()
    {
        using var window = TestWindow.Open(name: "Home");
        var repo = InSidebar(window, "repo");

        Hold(window, repo);
        window.Clock += 7 * moment;
        window.Browser.Tick();
        await Assert.That(window.Tree()).DoesNotContain("[folder]  src");

        window.Clock += moment;
        window.Browser.Tick();

        await Assert.That(window.Tree()).Contains("[chevron.down]  [externaldrive]  repo");
        await Assert.That(window.Tree()).Contains("[folder]  src");

        // And what is dragged can go on to a folder in it.
        var drop = window.DragOver(Path.Combine(window.Root, "docs", "guide.md"), InSidebar(window, "src"));
        await Assert.That(drop).IsEqualTo(DropKind.Move);
    }

    // Once open, it is left open however much longer the drag is held.
    [Test]
    public async Task OneOpenedStaysOpen()
    {
        using var window = TestWindow.Open(name: "Home");
        Hold(window, InSidebar(window, "repo"));
        window.Clock += 8 * moment;
        window.Browser.Tick();
        await Assert.That(window.Tree()).Contains("[folder]  src");

        window.Clock += 20 * moment;
        window.Browser.Tick();
        window.Clock += 20 * moment;
        window.Browser.Tick();

        await Assert.That(window.Tree()).Contains("[folder]  src");
    }

    [Test]
    public async Task MovedToAnotherFolderTheMomentStartsAgain()
    {
        using var window = TestWindow.Open(name: "Home");

        Hold(window, InSidebar(window, "repo"));
        window.Clock += 6 * moment;
        Hold(window, InSidebar(window, "docs"));
        window.Clock += 6 * moment;
        Hold(window, InSidebar(window, "repo"));
        window.Clock += 6 * moment;
        window.Browser.Tick();

        await Assert.That(window.Tree()).DoesNotContain("[folder]  src");
    }

    [Test]
    public async Task OnceTheDragHasLeftNothingOpens()
    {
        using var window = TestWindow.Open(name: "Home");

        Hold(window, InSidebar(window, "repo"));
        window.Browser.Handle(new(InputKind.DragLeft));
        window.Clock += 20 * moment;
        window.Browser.Tick();

        await Assert.That(window.Tree()).DoesNotContain("[folder]  src");
    }

    [Test]
    public async Task HeldOverATabADragBringsItToTheFront()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Open([Path.Combine(window.Root, "docs"), Path.Combine(window.Root, "repo")]);
        var home = window.Find("Home", last: true);

        Hold(window, home);
        window.Clock += 7 * moment;
        window.Browser.Tick();
        await Assert.That(window.Where).IsEqualTo("repo");

        window.Clock += moment;
        window.Browser.Tick();

        await Assert.That(window.Where).IsEqualTo(".");
        await Assert.That(window.Titles).IsEqualTo("Home, docs, repo");
    }

    [Test]
    public async Task HeldNearTheBottomOfTheRowsADragScrollsThemARowEverySoOften()
    {
        using var window = TestWindow.Open(name: "Home");
        Many(window);
        var rows = Rows(window);
        var bottom = new PointF(rows.X + 200, rows.Bottom - 6);

        // Not at once: a drag begun from the last row doesn't scroll the rows from under it.
        Hold(window, bottom);
        await Assert.That(window.Tab.Scroll).IsEqualTo(0);

        window.Clock += moment;
        window.Browser.Tick();
        await Assert.That(window.Tab.Scroll).IsEqualTo(24);

        // Nor faster than that, however often it is looked at.
        window.Browser.Tick();
        Hold(window, bottom);
        await Assert.That(window.Tab.Scroll).IsEqualTo(24);

        window.Clock += moment;
        Hold(window, bottom);
        await Assert.That(window.Tab.Scroll).IsEqualTo(48);
    }

    [Test]
    public async Task HeldNearTheTopTheyScrollBackAndInTheMiddleNotAtAll()
    {
        using var window = TestWindow.Open(name: "Home");
        Many(window);
        var rows = Rows(window);
        window.Browser.Handle(new(InputKind.Wheel, X: rows.X + 200, Y: rows.Y + 100, Amount: 10));
        var scrolled = window.Tab.Scroll;
        await Assert.That(scrolled).IsEqualTo(240);

        Hold(window, new(rows.X + 200, rows.Y + 100));
        window.Clock += 5 * moment;
        window.Browser.Tick();
        await Assert.That(window.Tab.Scroll).IsEqualTo(scrolled);

        Hold(window, new(rows.X + 200, rows.Y + 6));
        window.Clock += moment;
        window.Browser.Tick();
        window.Clock += moment;
        window.Browser.Tick();

        await Assert.That(window.Tab.Scroll).IsEqualTo(scrolled - 48);
    }

    [Test]
    public async Task TheRowsStopAtTheirEnds()
    {
        using var window = TestWindow.Open(name: "Home");
        var rows = Rows(window);

        // All of them show already.
        Hold(window, new(rows.X + 200, rows.Bottom - 6));
        window.Clock += moment;
        window.Browser.Tick();

        await Assert.That(window.Tab.Scroll).IsEqualTo(0);
    }

    [Test]
    public async Task HeldNearTheBottomOfTheSidebarADragScrollsIt()
    {
        using var window = TestWindow.Open(name: "Home");
        for (var index = 0; index < 40; index++)
        {
            window.Settings.PinnedFolders.Add(window.Folder($"pinned {index:00}"));
        }

        window.Run(Browser.Command.Refresh);
        var sidebar = window.Browser.SidebarBounds;
        await Assert.That(window.Browser.Draw().Scrollers.Single(_ => _.Id == 7).Top).IsEqualTo(0);

        Hold(window, new(sidebar.X + 60, sidebar.Bottom - 6));
        window.Clock += moment;
        window.Browser.Tick();
        window.Clock += moment;
        window.Browser.Tick();
        await Assert.That(window.Browser.Draw().Scrollers.Single(_ => _.Id == 7).Top).IsEqualTo(48);

        Hold(window, new(sidebar.X + 60, sidebar.Y + 6));
        window.Clock += moment;
        window.Browser.Tick();
        await Assert.That(window.Browser.Draw().Scrollers.Single(_ => _.Id == 7).Top).IsEqualTo(24);
    }

    [Test]
    public async Task OnceLetGoNothingMoreScrolls()
    {
        using var window = TestWindow.Open(name: "Home");
        Many(window);
        var rows = Rows(window);

        Hold(window, new(rows.X + 200, rows.Bottom - 6));
        window.Browser.Handle(new(InputKind.DragEnded));
        window.Clock += 5 * moment;
        window.Browser.Tick();

        await Assert.That(window.Tab.Scroll).IsEqualTo(0);
    }

    [Test]
    public async Task AFolderOfTheSidebarOpenedUnderADrag()
    {
        using var window = TestWindow.Open(name: "Home");
        Hold(window, InSidebar(window, "repo"));
        window.Clock += 8 * moment;
        window.Browser.Tick();

        Hold(window, InSidebar(window, "src"));

        await Verify(window.Svg(), "svg");
    }
}
