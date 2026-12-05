using System.Reflection;

/// <summary>
/// The parts the Changes and History panes are made of, as the mouse, a screen reader and the
/// eye meet them: the header's tabs, the Commit button, the lists' rows, their tooltip, the
/// panes' right-click menu, the framed text box and the tick boxes.
/// </summary>
[WindowThread]
[NotInParallel("windows")]
public class PanePartsTests
{
    // Tabbed, the other pane's tab is shaded under the pointer, and a left click on it shows
    // that pane. The pane's own tab is neither, nor is a right click; untabbed, nothing is.
    [Test]
    public async Task TheHeadersTabsHoveredAndClicked()
    {
        using var form = Quiet();
        var header = new PaneHeader(GitPane.Changes)
        {
            Tabbed = true
        };
        form.Controls.Add(header);
        form.Show();
        Application.DoEvents();
        var clicked = new List<GitPane>();
        header.TabClicked += clicked.Add;
        var tabs = header.Tabs();
        var own = Middle(tabs[0].Bounds);
        var other = Middle(tabs[1].Bounds);
        var otherCorner = new Point(tabs[1].Bounds.Right - 2, 2);
        var ownCorner = new Point(tabs[0].Bounds.Right - 2, 2);

        Raise(header, "OnMouseMove", Mouse(MouseButtons.None, own));
        var onOwn = PixelAt(header, ownCorner);
        Raise(header, "OnMouseMove", Mouse(MouseButtons.None, other));
        Raise(header, "OnMouseMove", Mouse(MouseButtons.None, other with { X = other.X + 1 }));
        var onOther = PixelAt(header, otherCorner);
        Raise(header, "OnMouseLeave", EventArgs.Empty);
        var left = PixelAt(header, otherCorner);
        Raise(header, "OnMouseLeave", EventArgs.Empty);

        Raise(header, "OnMouseClick", Mouse(MouseButtons.Left, own));
        Raise(header, "OnMouseClick", Mouse(MouseButtons.Right, other));
        Raise(header, "OnMouseClick", Mouse(MouseButtons.Left, other));
        Raise(header, "OnMouseClick", Mouse(MouseButtons.Left, new(header.Width - 2, other.Y)));
        Raise(header, "OnMouseMove", Mouse(MouseButtons.None, other));
        header.Tabbed = false;
        var untabbed = PixelAt(header, otherCorner);
        Raise(header, "OnMouseClick", Mouse(MouseButtons.Left, other));

        await Assert.That(onOwn).IsEqualTo(DesktopStyle.Background.ToArgb());
        await Assert.That(onOther).IsEqualTo(DesktopStyle.Hover.ToArgb());
        await Assert.That(left).IsEqualTo(DesktopStyle.Background.ToArgb());
        await Assert.That(untabbed).IsEqualTo(DesktopStyle.Background.ToArgb());
        await Assert.That(clicked).IsEquivalentTo([GitPane.History]);
    }

    // To a screen reader, a tab for each pane the header has, its own chosen, Changes saying how
    // many files have changed, each where it is on the screen; the other's default action shows
    // it, the own's does nothing. A tab no longer shown has no bounds.
    [Test]
    public async Task TheHeadersTabsToAScreenReader()
    {
        using var form = Quiet();
        var header = new PaneHeader(GitPane.History)
        {
            Tabbed = true,
            ChangesCount = 1234
        };
        form.Controls.Add(header);
        form.Show();
        Application.DoEvents();
        var clicked = new List<GitPane>();
        header.TabClicked += clicked.Add;
        var accessible = header.AccessibilityObject;

        var count = accessible.GetChildCount();
        var tabs = Enumerable.Range(0, count).Select(_ => accessible.GetChild(_)!).ToList();
        var described = tabs.Select(_ => (_.Name!, _.Role, _.State, _.DefaultAction!, _.Parent == accessible)).ToList();
        var bounds = tabs.Select(_ => _.Bounds).ToList();
        var expected = header.Tabs().Select(_ => header.RectangleToScreen(_.Bounds)).ToList();
        tabs[1].DoDefaultAction();
        tabs[0].DoDefaultAction();
        header.ChangesCount = 0;
        var named = tabs[0].Name;
        header.Tabbed = false;
        var afterUntabbed = tabs[0].Bounds;

        await Assert.That(header.ChangesCount).IsEqualTo(0);
        await Assert.That(described).IsEquivalentTo(
            [
                ("Changes (1,234)", AccessibleRole.PageTab, AccessibleStates.Selectable, "Show", true),
                ("History", AccessibleRole.PageTab, AccessibleStates.Selectable | AccessibleStates.Selected, "Show", true)
            ],
            CollectionOrdering.Matching);
        await Assert.That(bounds).IsEquivalentTo(expected, CollectionOrdering.Matching);
        await Assert.That(accessible.GetChild(-1)).IsNull();
        await Assert.That(accessible.GetChild(count)).IsNull();
        await Assert.That(clicked).IsEquivalentTo([GitPane.Changes]);
        await Assert.That(named).IsEqualTo("Changes");
        await Assert.That(afterUntabbed).IsEqualTo(Rectangle.Empty);
        await Assert.That(accessible.GetChildCount()).IsEqualTo(1);
    }

    // A larger font widens the header's tab for its name.
    [Test]
    public async Task TheHeaderInALargerFont()
    {
        using var form = Quiet();
        var header = new PaneHeader(GitPane.Changes);
        form.Controls.Add(header);
        form.Show();
        var before = header.Tabs()[0].Bounds.Width;

        header.Font = new(header.Font.FontFamily, 20);

        await Assert.That(header.Tabs()[0].Bounds.Width).IsGreaterThan(before);
    }

    // The Commit button a shade lighter under the pointer, back as it was once the pointer has
    // left, and faded while it does nothing, under the pointer or not.
    [Test]
    public async Task TheCommitButtonHoveredAndDisabled()
    {
        using var form = Quiet();
        var button = new AccentButton
        {
            Text = "Commit to ",
            Bold = "main",
            Size = new(200, 40),
            BesideButtons = false
        };
        form.Controls.Add(button);
        form.Show();
        Application.DoEvents();
        var corner = new Point(button.Width / 2, 4);

        var resting = PixelAt(button, corner);
        Raise(button, "OnMouseEnter", EventArgs.Empty);
        var hovered = PixelAt(button, corner);
        button.Enabled = false;
        var disabled = PixelAt(button, corner);
        Raise(button, "OnMouseLeave", EventArgs.Empty);
        var left = PixelAt(button, corner);

        await Assert.That(button.BesideButtons).IsFalse();
        await Assert.That(resting).IsEqualTo(DesktopStyle.Blue.ToArgb());
        await Assert.That(hovered).IsEqualTo(DesktopStyle.BlueHover.ToArgb());
        await Assert.That(disabled).IsEqualTo(ExplorerStyle.Blend(DesktopStyle.Blue, form.BackColor, 0.4f).ToArgb());
        await Assert.That(left).IsEqualTo(disabled);
    }

    // The row under the pointer is the one hovered, shaded as Desktop shades it, none once the
    // pointer has left; a list that doesn't shade it, as History's commits don't, has none. A row
    // picked in a list without the focus is grey.
    [Test]
    public async Task ARowHovered()
    {
        using var form = Quiet();
        var list = new RowList(30);
        form.Controls.Add(list);
        form.Show();
        list.SetRows(5);
        Application.DoEvents();
        var second = Middle(list.GetItemRect(1));
        var below = new Point(second.X, list.GetItemRect(4).Bottom + 10);

        Raise(list, "OnMouseMove", Mouse(MouseButtons.None, second));
        var onSecond = list.Hovered;
        var colours = list.Colours(1);
        Raise(list, "OnMouseMove", Mouse(MouseButtons.None, below));
        var belowRows = list.Hovered;
        Raise(list, "OnMouseMove", Mouse(MouseButtons.None, second));
        Raise(list, "OnMouseLeave", EventArgs.Empty);
        var afterLeaving = list.Hovered;
        list.ShadesHovered = false;
        Raise(list, "OnMouseMove", Mouse(MouseButtons.None, second));
        var unshaded = list.Hovered;
        list.SelectedIndices.Add(2);
        var picked = list.Colours(2);

        await Assert.That(onSecond).IsEqualTo(1);
        await Assert.That(colours).IsEqualTo((DesktopStyle.Hover, DesktopStyle.Text, DesktopStyle.SecondaryText, false));
        await Assert.That(belowRows).IsEqualTo(-1);
        await Assert.That(afterLeaving).IsEqualTo(-1);
        await Assert.That(unshaded).IsEqualTo(-1);
        await Assert.That(picked).IsEqualTo((DesktopStyle.SelectedUnfocused, DesktopStyle.Text, DesktopStyle.Text, false));
    }

    // A button let go of with no press on it before, as when the press was on the row rather
    // than its button, does nothing; the list has it as it would any.
    [Test]
    public async Task AButtonLetGoOfWithoutAPress()
    {
        using var form = Quiet();
        var list = new RowList(30);
        var acted = 0;
        list.ButtonAt = _ => () => acted++;
        form.Controls.Add(list);
        form.Show();
        list.SetRows(3);
        Application.DoEvents();
        var point = Middle(list.GetItemRect(1));

        NativeMethods.SendMessage(list.Handle, 0x0202, IntPtr.Zero, LParam(point));

        await Assert.That(acted).IsEqualTo(0);
    }

    // In a list where a click on the row picked picks none, a button let go of on it with no
    // press before, or a double-click on it, leaves it picked.
    [Test]
    public async Task ThePickedRowLetGoOfOrDoubleClicked()
    {
        using var form = Quiet();
        var list = new RowList(30)
        {
            DeselectsOnClick = true
        };
        var deselected = 0;
        list.Deselected += () => deselected++;
        form.Controls.Add(list);
        form.Show();
        list.SetRows(3);
        list.SelectedIndices.Add(1);
        Application.DoEvents();
        var point = LParam(Middle(list.GetItemRect(1)));

        NativeMethods.SendMessage(list.Handle, 0x0202, IntPtr.Zero, point);
        NativeMethods.SendMessage(list.Handle, 0x0203, 1, point);
        NativeMethods.SendMessage(list.Handle, 0x0202, IntPtr.Zero, point);
        Application.DoEvents();

        await Assert.That(deselected).IsEqualTo(0);
        await Assert.That(list.Selected()).IsEquivalentTo([1]);
    }

    // A list with no column, as it has none while being taken down, is given rows without one.
    [Test]
    public async Task RowsWithNoColumn()
    {
        using var form = Quiet();
        var list = new RowList(30);
        form.Controls.Add(list);
        form.Show();
        list.Columns.Clear();

        list.SetRows(3);

        await Assert.That(list.VirtualListSize).IsEqualTo(3);
    }

    // The tooltip for the row under the pointer waits to show; the same row again keeps it
    // waiting, a point with none, a press, a key or the wheel puts it away. Shown only with the
    // pointer over the list, which it isn't here, so once waited for it stays unshown.
    [Test]
    public async Task ARowsTooltip()
    {
        using var form = Quiet();
        var list = new Panel
        {
            Size = new(200, 200)
        };
        form.Controls.Add(list);
        form.Show();
        using var tip = new RowTip(list, _ => _.Y < 100 ? $"row {_.Y / 20}" : null);
        var pending = new List<string?>();

        tip.Moved(new(5, 5));
        pending.Add(tip.Pending);
        tip.Moved(new(6, 6));
        pending.Add(tip.Pending);
        tip.Moved(new(5, 150));
        pending.Add(tip.Pending);
        tip.Moved(new(5, 45));
        pending.Add(tip.Pending);
        Raise(list, "OnKeyDown", new KeyEventArgs(Keys.A));
        pending.Add(tip.Pending);
        tip.Moved(new(5, 65));
        await Pump.Until(() => tip.Pending == null || !Waiting(tip));
        pending.Add(tip.Pending);
        Raise(list, "OnMouseDown", Mouse(MouseButtons.Left, new(5, 65)));
        pending.Add(tip.Pending);

        await Assert.That(pending).IsEquivalentTo(new string?[] { "row 0", "row 0", null, "row 2", null, "row 3", null }, CollectionOrdering.Matching);
    }

    // A pane's right-click menu with nothing in it isn't shown, nor the pane told; one ending in
    // Windows Explorer menu opens Windows' own at the point on the screen clicked, once the menu
    // has closed, the pane told as it opens and closes.
    [Test]
    public async Task APanesMenu()
    {
        using var form = Quiet();
        var owner = new Panel
        {
            Size = new(200, 200)
        };
        form.Controls.Add(owner);
        form.Show();
        var told = new List<bool>();
        var more = new List<Point>();
        var location = new Point(30, 40);

        PaneMenu.Show(owner, location, [], told.Add, more.Add);
        var empty = told.ToList();
        PaneMenu.Show(owner, location, [new QuickMenu.Command("Something", () => { })], told.Add, more.Add);
        var menu = ShownMenu();
        var items = menu!.Items.OfType<ToolStripMenuItem>().Select(_ => _.Text!).ToList();
        menu.Items.OfType<ToolStripMenuItem>().Single(_ => _.Text == "Windows Explorer menu").PerformClick();
        menu.Close(ToolStripDropDownCloseReason.ItemClicked);
        await Pump.Until(() => more.Count > 0);

        await Assert.That(empty).IsEmpty();
        await Assert.That(items).IsEquivalentTo(["Something", "Windows Explorer menu"], CollectionOrdering.Matching);
        await Assert.That(more).IsEquivalentTo([owner.PointToScreen(location)]);
        await Assert.That(told).IsEquivalentTo([true, false], CollectionOrdering.Matching);
    }

    // The framed text box drawn as the address bar is, its text box in the text box's fill, or
    // as Desktop draws its text boxes, in the window's.
    [Test]
    public async Task TheFramedTextBox()
    {
        using var form = Quiet();
        var area = new FramedArea
        {
            Size = new(200, 60)
        };
        form.Controls.Add(area);
        form.Show();
        Application.DoEvents();

        var framed = Draw(area);
        var framedFill = area.Box.BackColor;
        area.Desktop = true;
        var desktop = Draw(area);

        await Assert.That(area.Desktop).IsTrue();
        await Assert.That(framedFill).IsEqualTo(ExplorerStyle.TextBoxFill);
        await Assert.That(area.Box.BackColor).IsEqualTo(ExplorerStyle.Window);
        await Assert.That(framed.SequenceEqual(desktop)).IsFalse();
    }

    // A tick box: an empty box, white inside; for some of several, a dash across the accent; for
    // all, the accent with a tick; and faded while nothing can be ticked.
    [Test]
    public async Task TickBoxes()
    {
        using var control = new Control();
        var size = control.LogicalToDeviceUnits(Ticks.Size);
        var box = new Rectangle(0, 0, size, size);
        var middle = new Point(size / 2, size / 2);
        var side = new Point(control.LogicalToDeviceUnits(2), size / 2);

        var empty = Tick(control, box, false, true);
        var some = Tick(control, box, null, true);
        var all = Tick(control, box, true, true);
        var faded = Tick(control, box, null, false);

        await Assert.That(empty.GetPixel(middle.X, middle.Y).ToArgb()).IsEqualTo(DesktopStyle.Background.ToArgb());
        await Assert.That(some.GetPixel(middle.X, middle.Y).ToArgb()).IsEqualTo(Color.White.ToArgb());
        await Assert.That(some.GetPixel(side.X, side.Y).ToArgb()).IsEqualTo(DesktopStyle.Tick.ToArgb());
        await Assert.That(all.GetPixel(side.X, side.Y).ToArgb()).IsEqualTo(DesktopStyle.Tick.ToArgb());
        await Assert.That(faded.GetPixel(side.X, side.Y).ToArgb()).IsEqualTo(ExplorerStyle.Blend(DesktopStyle.Tick, ExplorerStyle.Window, 0.55f).ToArgb());
        foreach (var bitmap in (Bitmap[]) [empty, some, all, faded])
        {
            bitmap.Dispose();
        }
    }

    static Bitmap Tick(Control control, Rectangle box, bool? ticked, bool enabled)
    {
        var bitmap = new Bitmap(box.Width, box.Height);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.Clear(Color.Magenta);
        Ticks.Draw(graphics, control, box, ticked, enabled);
        return bitmap;
    }

    // Whether the tip's timer is still waiting to show it.
    static bool Waiting(RowTip tip) =>
        ((System.Windows.Forms.Timer) typeof(RowTip).GetField("wait", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tip)!).Enabled;

    static byte[] Draw(Control control)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new(Point.Empty, control.Size));
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    static int PixelAt(Control control, Point point)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new(Point.Empty, control.Size));
        return bitmap.GetPixel(point.X, point.Y).ToArgb();
    }

    static Point Middle(Rectangle bounds) =>
        new(bounds.Left + bounds.Width / 2, bounds.Top + bounds.Height / 2);

    static IntPtr LParam(Point point) =>
        point.Y << 16 | (point.X & 0xFFFF);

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
