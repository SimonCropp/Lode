using System.Reflection;

/// <summary>
/// The strip down the window's right edge as the mouse, a screen reader and the display use it:
/// a tab hovered, left and clicked, the right-click menu choosing how the tabs are labelled, each
/// tab to a screen reader, and the strip as wide as its labels when its font or scale changes.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class EdgeStripTests
{
    // Coming onto a tab says so, once however far the pointer moves on it; onto the other says
    // so again; off them, onto the strip below, or out of the strip, says it has left. Leaving
    // the strip from below the tabs says nothing more.
    [Test]
    public async Task ATabHoveredAndLeft()
    {
        using var form = Quiet();
        var strip = Add(form);
        var said = new List<string>();
        strip.TabEntered += _ => said.Add($"entered {_}");
        strip.TabLeft += () => said.Add("left");
        var changes = Middle(strip, GitPane.Changes);
        var history = Middle(strip, GitPane.History);
        var below = Below(strip);

        Raise(strip, "OnMouseMove", Mouse(MouseButtons.None, changes));
        Raise(strip, "OnMouseMove", Mouse(MouseButtons.None, changes with { Y = changes.Y + 1 }));
        Raise(strip, "OnMouseMove", Mouse(MouseButtons.None, history));
        Raise(strip, "OnMouseMove", Mouse(MouseButtons.None, below));
        Raise(strip, "OnMouseLeave", EventArgs.Empty);
        Raise(strip, "OnMouseMove", Mouse(MouseButtons.None, changes));
        Raise(strip, "OnMouseLeave", EventArgs.Empty);

        await Assert.That(said).IsEquivalentTo(["entered Changes", "entered History", "left", "entered Changes", "left"], CollectionOrdering.Matching);
    }

    // A left click on a tab opens its pane; a right click, or a click below the tabs, opens none.
    [Test]
    public async Task ATabClicked()
    {
        using var form = Quiet();
        var strip = Add(form);
        var clicked = new List<GitPane>();
        strip.TabClicked += clicked.Add;

        Raise(strip, "OnMouseClick", Mouse(MouseButtons.Left, Middle(strip, GitPane.History)));
        Raise(strip, "OnMouseClick", Mouse(MouseButtons.Right, Middle(strip, GitPane.Changes)));
        Raise(strip, "OnMouseClick", Mouse(MouseButtons.Left, Below(strip)));
        Raise(strip, "OnMouseClick", Mouse(MouseButtons.Left, Middle(strip, GitPane.Changes)));

        await Assert.That(clicked).IsEquivalentTo([GitPane.History, GitPane.Changes], CollectionOrdering.Matching);
    }

    // Where each tab is on the screen, for the pane slid out from it to stay out while the
    // pointer is on it.
    [Test]
    public async Task WhereEachTabIsOnTheScreen()
    {
        using var form = Quiet();
        var strip = Add(form);
        var tabs = strip.Tabs();

        await Assert.That(strip.ScreenBoundsOf(GitPane.Changes)).IsEqualTo(strip.RectangleToScreen(tabs[0].Bounds));
        await Assert.That(strip.ScreenBoundsOf(GitPane.History)).IsEqualTo(strip.RectangleToScreen(tabs[1].Bounds));
        await Assert.That(strip.ScreenBoundsOf((GitPane) 5)).IsEqualTo(Rectangle.Empty);
    }

    // A right click shows how the tabs can be labelled, the one they are ticked; one picked is
    // told once the menu has closed.
    [Test]
    public async Task TheRightClickMenu()
    {
        using var form = Quiet();
        var strip = Add(form);
        strip.Labels = StripLabels.Horizontal;
        var chosen = new List<StripLabels>();
        strip.LabelsChosen += chosen.Add;

        Raise(strip, "OnMouseUp", Mouse(MouseButtons.Left, Middle(strip, GitPane.Changes)));
        var afterLeft = ShownMenu();
        Raise(strip, "OnMouseUp", Mouse(MouseButtons.Right, Middle(strip, GitPane.Changes)));
        var menu = ShownMenu();
        var items = menu!.Items.OfType<ToolStripMenuItem>().ToList();
        var listed = items.Select(_ => (_.Text!, _.Checked)).ToList();
        items.Single(_ => _.Text == "Icons only").PerformClick();
        menu.Close(ToolStripDropDownCloseReason.ItemClicked);
        await Pump.Until(() => chosen.Count > 0);

        await Assert.That(afterLeft).IsNull();
        await Assert.That(listed).IsEquivalentTo(
            [
                ("Vertical names", false),
                ("Horizontal names", true),
                ("Icons only", false)
            ],
            CollectionOrdering.Matching);
        await Assert.That(chosen).IsEquivalentTo([StripLabels.IconsOnly]);
    }

    // To a screen reader, a tab for each pane, named as it is written, Changes with how many
    // files have changed, where it is on the screen, and opened by its default action.
    [Test]
    public async Task EachTabToAScreenReader()
    {
        using var form = Quiet();
        var strip = Add(form);
        strip.Changes = 3;
        var clicked = new List<GitPane>();
        strip.TabClicked += clicked.Add;
        var accessible = strip.AccessibilityObject;

        var count = accessible.GetChildCount();
        var tabs = Enumerable.Range(0, count).Select(_ => accessible.GetChild(_)!).ToList();
        var described = tabs.Select(_ => (_.Name!, _.Role, _.DefaultAction!, _.Parent == accessible)).ToList();
        tabs[1].DoDefaultAction();

        await Assert.That(strip.Changes).IsEqualTo(3);
        await Assert.That(described).IsEquivalentTo(
            [
                ("Changes (3)", AccessibleRole.PageTab, "Open", true),
                ("History", AccessibleRole.PageTab, "Open", true)
            ],
            CollectionOrdering.Matching);
        await Assert.That(tabs[0].Bounds).IsEqualTo(strip.ScreenBoundsOf(GitPane.Changes));
        await Assert.That(accessible.GetChild(-1)).IsNull();
        await Assert.That(accessible.GetChild(count)).IsNull();
        await Assert.That(clicked).IsEquivalentTo([GitPane.History]);
    }

    // A larger font widens the strip for the names written down it, and a change of scale keeps
    // it as wide as its labels need rather than its width scaled.
    [Test]
    public async Task AsWideAsItsLabels()
    {
        using var form = Quiet();
        var strip = Add(form);
        var before = strip.Width;

        strip.Font = new(strip.Font.FontFamily, 24);
        var larger = strip.Width;
        strip.Width = 5;
        const int dpiChangedAfterParent = 0x02E3;
        NativeMethods.SendMessage(strip.Handle, dpiChangedAfterParent, IntPtr.Zero, IntPtr.Zero);

        await Assert.That(larger).IsGreaterThan(before);
        await Assert.That(larger).IsEqualTo(strip.FitWidth());
        await Assert.That(strip.Width).IsEqualTo(larger);
    }

    // The pane slid out, set again, as it is each time the panes are laid out, stays as it was.
    [Test]
    public async Task TheOpenPane()
    {
        using var form = Quiet();
        var strip = Add(form);

        strip.Open = GitPane.History;
        strip.Open = GitPane.History;

        await Assert.That(strip.Open).IsEqualTo(GitPane.History);
    }

    // The badge's count in black on a light accent, white on a dark one.
    [Test]
    public async Task TheBadgesText()
    {
        await Assert.That(EdgeStrip.ContrastingText(Color.FromArgb(0, 120, 212))).IsEqualTo(Color.White);
        await Assert.That(EdgeStrip.ContrastingText(Color.FromArgb(153, 235, 255))).IsEqualTo(Color.Black);
    }

    static Point Middle(EdgeStrip strip, GitPane pane)
    {
        var bounds = strip.Tabs().Single(_ => _.Pane == pane).Bounds;
        return new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);
    }

    static Point Below(EdgeStrip strip) =>
        new(strip.Width / 2, strip.Tabs()[^1].Bounds.Bottom + 20);

    static MouseEventArgs Mouse(MouseButtons button, Point at) =>
        new(button, 1, at.X, at.Y, 0);

    // Raises the event as Windows Forms does on input, through the control's own handler of it.
    static void Raise(Control control, string handler, EventArgs args) =>
        typeof(Control)
            .GetMethod(handler, BindingFlags.Instance | BindingFlags.NonPublic, [args.GetType()])!
            .Invoke(control, [args]);

    // The menu showing on this thread, if any.
    static ToolStripDropDown? ShownMenu()
    {
        ToolStripDropDown? found = null;
        EnumThreadWindows(
            GetCurrentThreadId(),
            (window, _) =>
            {
                if (Control.FromHandle(window) is ToolStripDropDown { Visible: true } menu)
                {
                    found = menu;
                    return false;
                }

                return true;
            },
            IntPtr.Zero);
        return found;
    }

    static EdgeStrip Add(Form form)
    {
        var strip = new EdgeStrip();
        form.Controls.Add(strip);
        form.Show();
        Application.DoEvents();
        return strip;
    }

    static QuietForm Quiet() =>
        new()
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            Size = new(400, 500)
        };

    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }

    delegate bool WindowVisitor(IntPtr window, IntPtr parameter);

    [DllImport("kernel32.dll")]
    static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    static extern bool EnumThreadWindows(uint thread, WindowVisitor visit, IntPtr parameter);
}
