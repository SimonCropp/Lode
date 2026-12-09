/// <summary>
/// The status bar's links, the site origin is on, a newer Lode, and searching inside the files,
/// are in the colours Windows Forms gives a LinkLabel's, and drawn in them. A tool strip's it
/// leaves light mode's blue in dark, navy on the dark bar, which barely read, and its toolbar
/// drawing darkens a lighter one there.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns, so none paints in
// the theme this one puts in for a moment.
[NotInParallel("windows")]
public class StatusBarLinkTests
{
    // In light, a LinkLabel's own; in dark, the lighter blue, and lighter red pressed, a LinkLabel
    // has there; with high contrast on, the system's colour for links.
    [Test]
    public async Task ReadInEveryTheme()
    {
        var dark = ExplorerStyle.IsDark;
        var highContrast = ExplorerStyle.HighContrast;
        try
        {
            ExplorerStyle.HighContrast = () => false;
            ExplorerStyle.IsDark = false;
            var light = Colours();
            ExplorerStyle.IsDark = true;
            var inDark = Colours();
            ExplorerStyle.HighContrast = () => true;
            var contrast = Colours();

            using var label = new LinkLabel();
            var linkLabel = (label.LinkColor.ToArgb(), label.ActiveLinkColor.ToArgb());
            var hotTrack = SystemColors.HotTrack.ToArgb();

            await Assert.That(light).IsEquivalentTo([linkLabel, linkLabel, linkLabel]);
            await Assert.That(inDark.Distinct()).IsEquivalentTo([(Color.FromArgb(0x66, 0xB2, 0xFF).ToArgb(), Color.FromArgb(0xFF, 0x80, 0x80).ToArgb())]);
            await Assert.That(contrast.Distinct()).IsEquivalentTo([(hotTrack, hotTrack)]);
        }
        finally
        {
            ExplorerStyle.IsDark = dark;
            ExplorerStyle.HighContrast = highContrast;
        }
    }

    // Each link's colour, and its colour pressed, on a bar made in the theme as it is now.
    static List<(int Link, int Pressed)> Colours()
    {
        using var window = new Form();
        using var bar = new StatusBar(window, new(), Updates.Instance, () => null, _ => { }, _ => { }, _ => { }, _ => { });
        return ((string[]) ["site", "update", "searchInside"])
            .Select(_ => (ToolStripLabel) bar.Strip.Items[_]!)
            .Select(_ => (_.LinkColor.ToArgb(), _.ActiveLinkColor.ToArgb()))
            .ToList();
    }

    // Drawn in that lighter blue in dark: Windows Forms' toolbar drawing darkens a light colour
    // of an item's own there, as though for a light bar, which drew the link in a blue that
    // barely read on the dark bar.
    [Test]
    public async Task DrawnInTheirColourInDark()
    {
        var highContrast = ExplorerStyle.HighContrast;
        try
        {
            ExplorerStyle.HighContrast = () => false;
            using var dark = new DarkMode();
            using var window = Window();
            using var bar = Showing(window);
            var site = bar.Strip.Items["site"]!;
            using var bitmap = new Bitmap(bar.Strip.Width, bar.Strip.Height);
            bar.Strip.DrawToBitmap(bitmap, new(Point.Empty, bar.Strip.Size));
            var drawn = new HashSet<int>();
            for (var x = site.Bounds.Left; x < site.Bounds.Right; x++)
            {
                for (var y = site.Bounds.Top; y < site.Bounds.Bottom; y++)
                {
                    drawn.Add(bitmap.GetPixel(x, y).ToArgb());
                }
            }

            await Assert.That(drawn).Contains(ExplorerStyle.Link.ToArgb());
        }
        finally
        {
            ExplorerStyle.HighContrast = highContrast;
        }
    }

    static Form Window() =>
        new()
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            ClientSize = new(720, 60)
        };

    // The bar in the window, for a repository on Azure DevOps, with a newer Lode out.
    static StatusBar Showing(Form window)
    {
        var updates = TestUpdates.Installed(
            new()
            {
                AvailableUpdate = "0.4.0"
            });
        var bar = new StatusBar(window, new(), updates, () => null, _ => { }, _ => { }, _ => { }, _ => { });
        window.Controls.Add(bar.Strip);
        window.Show();
        bar.ShowRepo(
            @"C:\Code\OfficeHost",
            new("main", "1234567", 0, 0, []),
            new("Azure DevOps", "https://dev.azure.com/contoso/OfficeHost/_git/OfficeHost"));
        Application.DoEvents();
        return bar;
    }

#if DEBUG
    // The bar in light, for a repository on Azure DevOps, with a newer Lode out: the site and the
    // update in a LinkLabel's blue. Pixels depend on the machine, so only in Debug, as
    // MainFormTests are.
    [Test]
    public Task Light() =>
        Capture();

    // As Light, in dark: the links in the lighter blue a LinkLabel has there, where they were
    // light mode's navy, which barely read on the dark bar.
    [Test]
    public async Task Dark()
    {
        using var dark = new DarkMode();
        await Capture();
    }

    static async Task Capture()
    {
        using var window = Window();
        using var bar = Showing(window);

        await Verify(bar.Strip);
    }
#endif
}
