/// <summary>
/// The rows as large icons: a folder's own view, kept for it, with the keys that move over it.
/// </summary>
public class IconsTests
{
    [Test]
    public async Task AFolderShownAsIcons()
    {
        using var window = Narrow();
        window.Run(Browser.Command.ViewAsIcons);
        window.Click("notes.txt");
        window.Hover("docs");

        await Assert.That(window.Browser.Icons).IsTrue();
        await Verify(window.Svg(), "svg");
    }

    // What git says of each is under its name, and its name is in the colour of its change.
    [Test]
    public async Task ARepositoryShownAsIcons()
    {
        using var window = Narrow();
        window.Click("repo", clicks: 2);
        window.Run(Browser.Command.ViewAsIcons);

        await Verify(window.Svg(), "svg");
    }

    // The view is the folder's, as its sort is: another folder is a list still, and this one
    // is icons when come back to, and in every tab that shows it.
    [Test]
    public async Task TheViewIsKeptForTheFolder()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.ViewAsIcons);

        await Assert.That(window.Settings.LargeIconFolders).IsEquivalentTo([window.Root]);

        window.Click("docs", clicks: 2);
        await Assert.That(window.Browser.Icons).IsFalse();
        await Assert.That(window.Headers).StartsWith("Name");

        window.Run(Browser.Command.Up);
        await Assert.That(window.Browser.Icons).IsTrue();

        window.Run(Browser.Command.ViewAsList);
        await Assert.That(window.Browser.Icons).IsFalse();
        await Assert.That(window.Settings.LargeIconFolders.Count).IsEqualTo(0);
    }

    [Test]
    public async Task TheSpaceBetweenTheIconsHasTheViewsAndTheSortInItsMenu()
    {
        using var window = TestWindow.Open();
        window.Run(Browser.Command.ViewAsIcons);
        window.Head.MenuAnswers.Enqueue((int) Browser.Command.ViewAsList);

        window.RightClickAt(new(window.Browser.Size.Width - 40, window.Browser.Size.Height - 60));

        await Assert.That(window.Head.Log[0]).Contains("| as Icons (ticked) | as List | - | Sort By | Name (ticked) | Git |");
        await Assert.That(window.Browser.Icons).IsFalse();
    }

    // No headers over icons: the icons start where the headers would have been.
    [Test]
    public async Task IconsHaveNoColumnHeaders()
    {
        using var window = TestWindow.Open();
        await Assert.That(window.Svg()).Contains(">Date Modified<");

        window.Run(Browser.Command.ViewAsIcons);

        await Assert.That(window.Headers).IsEqualTo("");
        await Assert.That(window.Svg()).DoesNotContain(">Date Modified<");
    }

    // Three across: docs, repo and .hidden, then build.sh, notes.txt and photo 2.png, then
    // photo 10.png alone.
    [Test]
    public async Task TheArrowKeysMoveAcrossAndDownTheIcons()
    {
        using var window = Narrow();
        window.Run(Browser.Command.ViewAsIcons);

        window.Key(KeyCodes.Right);
        await Assert.That(window.Selected).IsEqualTo("docs");
        window.Key(KeyCodes.Right);
        await Assert.That(window.Selected).IsEqualTo("repo");
        window.Key(KeyCodes.Down);
        await Assert.That(window.Selected).IsEqualTo("notes.txt");
        window.Key(KeyCodes.Left);
        await Assert.That(window.Selected).IsEqualTo("build.sh");
        window.Key(KeyCodes.Down);
        await Assert.That(window.Selected).IsEqualTo("photo 10.png");
        window.Key(KeyCodes.Up);
        await Assert.That(window.Selected).IsEqualTo("build.sh");
        window.Key(KeyCodes.Up);
        window.Key(KeyCodes.Up);
        await Assert.That(window.Selected).IsEqualTo("docs");
    }

    // Down from over where the last line is short goes to its end, and no further.
    [Test]
    public async Task DownOverAShortLastLineGoesToItsEnd()
    {
        using var window = Narrow();
        window.Run(Browser.Command.ViewAsIcons);
        window.Click("photo 2.png");

        window.Key(KeyCodes.Down);
        await Assert.That(window.Selected).IsEqualTo("photo 10.png");

        window.Key(KeyCodes.Down);
        await Assert.That(window.Selected).IsEqualTo("photo 10.png");
    }

    [Test]
    public async Task ShiftWithAnArrowPicksTheRunToWhereItGoes()
    {
        using var window = Narrow();
        window.Run(Browser.Command.ViewAsIcons);
        window.Click("repo");

        window.Key(KeyCodes.Down, InputModifiers.Shift);

        await Assert.That(window.Selected).IsEqualTo("repo, .hidden, build.sh, notes.txt");
    }

    [Test]
    public async Task AClickPicksAnIconAndTwoOpenIt()
    {
        using var window = Narrow();
        window.Run(Browser.Command.ViewAsIcons);

        window.Click("build.sh");
        window.Click("photo 10.png", modifiers: InputModifiers.Command);
        await Assert.That(window.Selected).IsEqualTo("build.sh, photo 10.png");

        window.Click("docs", clicks: 2);
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    // More icons than fit: the wheel scrolls them, and a key brings the one it goes to into view.
    [Test]
    public async Task TheIconsScrollAndTheKeyboardsIsKeptInView()
    {
        using var window = Narrow();
        for (var index = 0; index < 30; index++)
        {
            window.File($"file {index:00}.txt", 1);
        }

        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ViewAsIcons);
        var canvas = window.Browser.Draw();
        await Assert.That(canvas.Scrollers.Count).IsEqualTo(1);
        await Assert.That(canvas.Scrollers[0].Total).IsGreaterThan(canvas.Scrollers[0].Visible);

        window.Key(KeyCodes.Right);
        window.Key(KeyCodes.End);

        await Assert.That(window.Selected).IsEqualTo("photo 10.png");
        await Assert.That(window.Tab.Scroll).IsGreaterThan(0);
        var last = window.Find("photo 10.png");
        await Assert.That(last.Y).IsLessThan(window.Browser.Size.Height - 24);

        window.Key(KeyCodes.Home);
        await Assert.That(window.Tab.Scroll).IsEqualTo(0);
    }

    // A thumbnail is made again once its file has changed: the number given with it is another.
    [Test]
    public async Task AFilesStampChangesWithTheFile()
    {
        var entry = new FileEntry("a.png", "/a.png", false, 10, new(2026, 1, 1), FileAttributes.Normal);

        await Assert.That(Browser.Stamp(entry)).IsEqualTo(Browser.Stamp(entry with
        {
            Name = "b.png"
        }));
        await Assert.That(Browser.Stamp(entry)).IsNotEqualTo(Browser.Stamp(entry with
        {
            Size = 11
        }));
        await Assert.That(Browser.Stamp(entry)).IsNotEqualTo(Browser.Stamp(entry with
        {
            Modified = new(2026, 1, 2)
        }));
    }

    // Wide enough for three icons across, with the sidebar.
    static TestWindow Narrow([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(member: member);
        window.Browser.Size = new(560, 520);
        return window;
    }
}
