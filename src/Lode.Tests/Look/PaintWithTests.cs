/// <summary>
/// The pens and brushes Lode paints with, made for each paint, leave System.Drawing nothing to
/// keep track of, as it would one made from a system colour.
/// </summary>
[WindowThread]
// What System.Drawing keeps track of is counted for the whole run, so nothing else paints
// meanwhile.
[NotInParallel]
public class PaintWithTests
{
    // The tabs painted again and again, as they are as the mouse moves over their crosses, each
    // drawn in the system's colour for text, on the system's for a window.
    [Test]
    public async Task PaintingLeavesNothingToKeepTrackOf()
    {
        using var tabs = new ClosableTabControl
        {
            Size = new(600, 300)
        };
        tabs.TabPages.Add("First");
        tabs.TabPages.Add("Second");
        _ = tabs.Handle;
        using var bitmap = new Bitmap(tabs.Width, tabs.Height);
        using var graphics = Graphics.FromImage(bitmap);
        var before = Tracked();

        for (var paint = 0; paint < 50; paint++)
        {
            tabs.PaintTabs(graphics);
        }

        await Assert.That(Tracked() - before).IsEqualTo(0);
    }

    // Of the colour as it is now.
    [Test]
    public async Task OfTheColourAsItIs()
    {
        using var pen = PaintWith.Pen(SystemColors.Highlight, 2);
        using var brush = PaintWith.Brush(SystemColors.Window);

        await Assert.That(pen.Color.ToArgb()).IsEqualTo(SystemColors.Highlight.ToArgb());
        await Assert.That(pen.Color.IsSystemColor).IsFalse();
        await Assert.That(pen.Width).IsEqualTo(2);
        await Assert.That(brush.Color.ToArgb()).IsEqualTo(SystemColors.Window.ToArgb());
        await Assert.That(brush.Color.IsSystemColor).IsFalse();
    }

    // Every pen and brush is made through PaintWith.
    [Test]
    public async Task NoneMadeAnyOtherWay()
    {
        var source = Path.Combine(AttributeReader.GetSolutionDirectory(), "Lode");
        var direct = new List<string>();
        foreach (var file in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(source, file);
            if (relative.StartsWith(@"obj\") ||
                relative.StartsWith(@"bin\") ||
                relative == @"Look\PaintWith.cs")
            {
                continue;
            }

            var lines = await File.ReadAllLinesAsync(file);
            for (var i = 0; i < lines.Length; i++)
            {
                if (lines[i].Contains("new Pen(") ||
                    lines[i].Contains("new SolidBrush("))
                {
                    direct.Add($"{relative}:{i + 1}");
                }
            }
        }

        await Assert.That(direct).IsEmpty();
    }

    // How many pens and brushes made from a system colour System.Drawing keeps track of: every
    // one made, till its list of them fills and it lets go of those collected.
    static int Tracked() =>
        (int) trackedCount.GetValue(null)!;

    static FieldInfo trackedCount = typeof(Pen).Assembly
        .GetType("System.Drawing.Internal.SystemColorTracker")!
        .GetField("s_count", BindingFlags.Static | BindingFlags.NonPublic)!;
}
