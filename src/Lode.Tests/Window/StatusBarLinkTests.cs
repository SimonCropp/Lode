/// <summary>
/// The status bar's links, the site origin is on, a newer Lode, and searching inside the files,
/// are in the colours Windows Forms gives a LinkLabel's. A tool strip's it leaves light mode's
/// blue in dark, navy on the dark bar, which barely read.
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
}
