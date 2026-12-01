/// <summary>
/// The scrollbars lying over the ones Windows draws, in each kind of control Lode has them over:
/// moved, each scrolls the control as far as the control's own would, and the control scrolled
/// another way, they follow.
/// </summary>
[WindowThread]
// WinForms keeps one unlocked table of every window it creates, so windows made on two
// threads at once can corrupt it. Every test that makes windows takes turns.
[NotInParallel("windows")]
public class ScrollCoversTests
{
    const int lineOn = 1;
    const int pageOn = 3;
    const int toStart = 6;
    const int toEnd = 7;

    public enum Kind
    {
        ListBox,
        BorderedListBox,
        RowList,
        TextBox,
        RichTextBox,
        Panel
    }

    static Control Make(Kind kind)
    {
        var lines = Enumerable.Range(0, 200).Select(_ => $"Line {_} {new string('x', 200)}").ToArray();
        switch (kind)
        {
            case Kind.ListBox:
            case Kind.BorderedListBox:
                var box = new ListBox
                {
                    IntegralHeight = false,
                    BorderStyle = BorderStyle.None
                };
                if (kind == Kind.BorderedListBox)
                {
                    box.BorderStyle = BorderStyle.Fixed3D;
                }

                box.Items.AddRange([.. lines]);
                ScrollCovers.Over(box);
                return box;
            case Kind.RowList:
                var list = new RowList(20);
                list.SetRows(200);
                return list;
            case Kind.TextBox:
                var text = new TextBox
                {
                    Multiline = true,
                    WordWrap = false,
                    ScrollBars = ScrollBars.Both,
                    Text = string.Join(Environment.NewLine, lines)
                };
                ScrollCovers.Over(text);
                return text;
            case Kind.RichTextBox:
                var rich = new RichTextBox
                {
                    WordWrap = true,
                    ScrollBars = RichTextBoxScrollBars.Vertical,
                    Text = string.Join('\n', lines)
                };
                ScrollCovers.Over(rich);
                return rich;
            default:
                var panel = new Panel
                {
                    AutoScroll = true
                };
                panel.Controls.Add(
                    new Label
                    {
                        Size = new(2000, 3000)
                    });
                ScrollCovers.Over(panel);
                return panel;
        }
    }

    static Form Show(Control control)
    {
        control.Dock = DockStyle.Fill;
        var form = new QuietForm
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new(-20000, -20000),
            ClientSize = new(260, 200)
        };
        var inset = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new(11, 7, 5, 3)
        };
        inset.Controls.Add(control);
        form.Controls.Add(inset);
        form.Show();
        Application.DoEvents();
        return form;
    }

    static ScrollCover Bar(Control control, Orientation orientation) =>
        control.Parent!.Controls
            .OfType<ScrollCover>()
            .Single(_ => _.AccessibleName == orientation.ToString());

    [Test]
    [Arguments(Kind.ListBox, Orientation.Vertical)]
    [Arguments(Kind.BorderedListBox, Orientation.Vertical)]
    [Arguments(Kind.RowList, Orientation.Vertical)]
    [Arguments(Kind.TextBox, Orientation.Vertical)]
    [Arguments(Kind.TextBox, Orientation.Horizontal)]
    [Arguments(Kind.RichTextBox, Orientation.Vertical)]
    [Arguments(Kind.Panel, Orientation.Vertical)]
    [Arguments(Kind.Panel, Orientation.Horizontal)]
    public async Task GoesWithTheControls(Kind kind, Orientation orientation)
    {
        var control = Make(kind);
        using var form = Show(control);
        var bar = Bar(control, orientation);
        var message = 0x0115;
        if (orientation == Orientation.Horizontal)
        {
            message = 0x0114;
        }

        var length = Math.Max(bar.Width, bar.Height);
        var thickness = Math.Min(bar.Width, bar.Height);
        int Position() => bar.State!.Value.Position;

        void Scroll(int code) =>
            NativeMethods.SendMessage(control.Handle, message, code, IntPtr.Zero);

        // Over Windows' own, whatever the control's border.
        await Assert.That(bar.Visible).IsTrue();
        await Assert.That(bar.RectangleToScreen(bar.ClientRectangle))
            .IsEqualTo(ScrollState.ScreenBounds(control, orientation));
        await Assert.That(control.Parent!.Controls.GetChildIndex(bar))
            .IsLessThan(control.Parent.Controls.GetChildIndex(control));

        // The control scrolled as the keyboard would, to its end too.
        Scroll(toStart);
        await Assert.That(bar.Value).IsEqualTo(0);
        Scroll(lineOn);
        var line = Position();
        await Assert.That(line).IsGreaterThan(0);
        await Assert.That(bar.Value).IsEqualTo(line);
        Scroll(toEnd);
        var end = Position();
        await Assert.That(end).IsGreaterThan(line);
        await Assert.That(bar.Value).IsEqualTo(Math.Min(end, bar.MaxValue));

        // Its arrow and its track.
        Scroll(toStart);
        ScrollBarMouse.Click(bar, length - 2);
        await Assert.That(Position()).IsEqualTo(line);
        await Assert.That(bar.Value).IsEqualTo(line);
        Scroll(toStart);
        Scroll(pageOn);
        var page = Position();
        Scroll(toStart);
        ScrollBarMouse.Click(bar, length - thickness - 2);
        await Assert.That(Position()).IsEqualTo(page);
        await Assert.That(bar.Value).IsEqualTo(page);

        // Its thumb, dragged part way and to the end.
        Scroll(toStart);
        ScrollBarMouse.Drag(bar, thickness + 2, thickness + 22);
        await Assert.That(Position()).IsGreaterThan(line);
        await Assert.That(Position()).IsLessThan(bar.MaxValue);
        await Assert.That(bar.Value).IsEqualTo(Position());
        Scroll(toStart);
        ScrollBarMouse.Drag(bar, thickness + 2, length);
        await Assert.That(Math.Abs(Position() - bar.MaxValue)).IsLessThanOrEqualTo(1);

        // Its track with Shift held, near the end.
        Scroll(toStart);
        ScrollBarMouse.ShiftClick(bar, length - thickness - 2);
        await Assert.That(Position()).IsGreaterThan(bar.MaxValue / 2);
        await Assert.That(bar.Value).IsEqualTo(Math.Min(Position(), bar.MaxValue));
    }

    // Hidden and shown, moved and brought to the front, it goes with the control.
    [Test]
    public async Task GoesWhereTheControlDoes()
    {
        var control = Make(Kind.BorderedListBox);
        using var form = Show(control);
        var bar = Bar(control, Orientation.Vertical);
        Rectangle Own() => ScrollState.ScreenBounds(control, Orientation.Vertical);
        Rectangle Cover() => bar.RectangleToScreen(bar.ClientRectangle);

        control.Visible = false;
        await Assert.That(bar.Visible).IsFalse();
        control.Visible = true;
        await Assert.That(bar.Visible).IsTrue();

        control.Dock = DockStyle.None;
        control.SetBounds(30, 20, 150, 120);
        await Assert.That(Cover()).IsEqualTo(Own());

        control.BringToFront();
        await Assert.That(control.Parent!.Controls.GetChildIndex(bar))
            .IsLessThan(control.Parent.Controls.GetChildIndex(control));

        // Its window made again.
        ((ListBox) control).Sorted = true;
        Recreate(control);
        await Assert.That(bar.Visible).IsTrue();
        await Assert.That(Cover()).IsEqualTo(Own());
        NativeMethods.SendMessage(control.Handle, 0x0115, lineOn, IntPtr.Zero);
        await Assert.That(bar.Value).IsEqualTo(1);

        // In a parent of its own, the cover with it.
        var other = new Panel
        {
            Bounds = new(5, 5, 200, 180)
        };
        form.Controls.Add(other);
        other.Controls.Add(control);
        await Assert.That(bar.Parent).IsEqualTo(other);
        await Assert.That(bar.Visible).IsTrue();
        await Assert.That(Cover()).IsEqualTo(Own());

        // With all of it fitting there is nothing to cover, and with the control gone, no cover.
        ((ListBox) control).Items.Clear();
        await Assert.That(bar.Visible).IsFalse();
        control.Dispose();
        await Assert.That(bar.IsDisposed).IsTrue();
    }

    // Something over the control stays over it, as the suggested co-authors do over the changes.
    [Test]
    public async Task StaysBehindWhatIsOverTheControl()
    {
        var control = Make(Kind.ListBox);
        using var form = Show(control);
        var bar = Bar(control, Orientation.Vertical);
        var over = new Panel
        {
            Bounds = new(20, 20, 300, 60)
        };
        control.Parent!.Controls.Add(over);
        over.BringToFront();
        control.Visible = false;
        control.Visible = true;

        var controls = control.Parent.Controls;
        await Assert.That(bar.Visible).IsTrue();
        await Assert.That(controls.GetChildIndex(over)).IsEqualTo(0);
        await Assert.That(controls.GetChildIndex(bar)).IsLessThan(controls.GetChildIndex(control));
    }

    static void Recreate(Control control) =>
        typeof(Control)
            .GetMethod("RecreateHandle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(control, null);

    // Text with nothing to scroll has a scrollbar, greyed, which is left as it is.
    [Test]
    public async Task AGreyedScrollbarIsntCovered()
    {
        var text = new TextBox
        {
            Multiline = true,
            ScrollBars = ScrollBars.Vertical,
            Text = "Short"
        };
        ScrollCovers.Over(text);
        using var form = Show(text);
        var bar = Bar(text, Orientation.Vertical);
        await Assert.That(bar.Visible).IsFalse();

        text.Text = string.Join(Environment.NewLine, Enumerable.Range(0, 100));
        await Assert.That(bar.Visible).IsTrue();
        text.Text = "Short";
        await Assert.That(bar.Visible).IsFalse();
    }

    // Showing a window normally takes the focus from whatever the developer is doing.
    sealed class QuietForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
