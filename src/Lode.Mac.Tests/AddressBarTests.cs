/// <summary>
/// The folders of the address bar and the sidebar opened somewhere else than the tab shown: with
/// Command in a tab, with Shift in a window, or from their menu.
/// </summary>
public class AddressBarTests
{
    [Test]
    public async Task CommandClickOpensAFolderOfTheAddressBarInATabBehind()
    {
        using var window = TestWindow.Open(name: "home");
        window.Click("docs", clicks: 2);

        window.Browser.Draw();
        window.Click("Home", modifiers: InputModifiers.Command, last: true);

        await Assert.That(window.Titles).IsEqualTo("docs, home");
        await Assert.That(window.Where).IsEqualTo("docs");
    }

    [Test]
    public async Task ShiftClickOpensAFolderOfTheAddressBarInAWindow()
    {
        using var windows = new TestWindows(TestWindow.Open(name: "home"));
        var window = windows.First;
        window.Click("docs", clicks: 2);

        window.Click("Home", modifiers: InputModifiers.Shift, last: true);

        await Assert.That(windows.Opened.Count).IsEqualTo(2);
        await Assert.That(windows.Opened[1].Titles).IsEqualTo("home");
        await Assert.That(window.Titles).IsEqualTo("docs");
    }

    [Test]
    public async Task ARightClickOnTheAddressBarOffersATabAndAWindow()
    {
        using var windows = new TestWindows(TestWindow.Open(name: "home"));
        var window = windows.First;
        window.Click("docs", clicks: 2);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClick("Home", last: true);

        await Assert.That(window.Head.Log[0]).StartsWith("menu: Open in New Tab | Open in New Window | - | Reveal in Finder | Open in Terminal | Copy Path | - | Pin");
        await Assert.That(window.Titles).IsEqualTo("docs, home");
        await Assert.That(window.Where).IsEqualTo(".");

        window.Head.MenuAnswers.Enqueue(7);
        window.RightClick("Home", last: true);
        await Assert.That(windows.Opened.Count).IsEqualTo(2);
    }

    [Test]
    public async Task ThePlacesOfTheSidebarOpenElsewhereToo()
    {
        using var windows = new TestWindows(TestWindow.Open(name: "home"));
        var window = windows.First;
        var docs = Place(window, "docs");

        Click(docs, InputModifiers.Command);
        await Assert.That(window.Titles).IsEqualTo("home, docs");
        await Assert.That(window.Where).IsEqualTo(".");

        Click(docs, InputModifiers.Shift);
        await Assert.That(windows.Opened[^1].Titles).IsEqualTo("docs");

        void Click(PointF at, InputModifiers modifiers) =>
            window.Browser.Handle(new(InputKind.MouseDown, X: at.X, Y: at.Y, Clicks: 1, Modifiers: modifiers));
    }

    // Where the sidebar has a folder: at its left, where the rows are not.
    static PointF Place(TestWindow window, string name)
    {
        var bounds = window.Browser.SidebarBounds;
        var item = window.Browser.Draw().Items.First(_ => _.Text == name && bounds.Contains(_.Bounds.X, _.Bounds.Y));
        return new(item.Bounds.X + 4, item.Bounds.Y + item.Bounds.Height / 2);
    }
}
