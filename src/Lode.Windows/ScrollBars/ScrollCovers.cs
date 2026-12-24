/// <summary>
/// The scrollbars lying over a control's own, and the corner between them. They follow it by the
/// messages it is sent, once it has a window and a parent to be in.
/// </summary>
sealed class ScrollCovers : NativeWindow
{
    const int printMessage = 0x0317;
    const int printNonClient = 0x0002;
    const int printClient = 0x0004;
    const int printBackground = 0x0008;
    const int windowPositionChanged = 0x0047;
    const int showWindow = 0x0018;

    Control covered;
    ScrollCover vertical;
    ScrollCover horizontal;

    // Over the size grip Windows draws where its two scrollbars meet.
    Control corner = new()
    {
        Visible = false,
        TabStop = false
    };

    // The scrollbars, whether the control shows, how it shows its rows, which an arrow's move
    // goes with, and where it was, when last looked at.
    (ScrollState?, ScrollState?, bool, Rectangle, Size, View?) seen;

    // Whether the control shows, where what it is in does. Its own setting, where Visible is false
    // too while its window is hidden, and shown again nothing is sent to what is in it. As it was
    // last told, as it is told before its style says so.
    bool shows;

    // Being placed, which moves nothing of the control's, but has messages sent.
    bool placing;

    ScrollCovers(Control covered, ScrollCover vertical, ScrollCover horizontal)
    {
        this.covered = covered;
        this.vertical = vertical;
        this.horizontal = horizontal;
        foreach (var cover in All)
        {
            // Moved to a monitor at another scale, it is scaled itself, maybe after the control.
            cover.DpiChangedAfterParent += (_, _) => Place();
        }

        vertical.Moved += LookAgain;
        horizontal.Moved += LookAgain;
        covered.HandleCreated += (_, _) => Listen();
        covered.ParentChanged += (_, _) => Join();
        covered.Disposed += (_, _) => Dispose();
        if (covered.IsHandleCreated)
        {
            Listen();
        }
    }

    Control[] All => [corner, vertical, horizontal];

    /// <summary>
    /// Lies scrollbars whose arrows always show over a control's own, in the same parent, which
    /// is not one that lays out all that is in it: see <see cref="Wrap"/>.
    /// </summary>
    public static ScrollCovers Over(Control covered, ScrollCover vertical, ScrollCover horizontal) =>
        new(covered, vertical, horizontal);

    public static void Over(ListView list) =>
        Over(list, new ListScrollBar(list, Orientation.Vertical), new ListScrollBar(list, Orientation.Horizontal));

    public static void Over(ListBox list) =>
        Over(list, new ListBoxScrollBar(list, Orientation.Vertical), new ListBoxScrollBar(list, Orientation.Horizontal));

    public static void Over(TextBoxBase text) =>
        Over(text, new TextScrollBar(text, Orientation.Vertical), new TextScrollBar(text, Orientation.Horizontal));

    public static void Over(ScrollableControl panel) =>
        Over(panel, new PanelScrollBar(panel, Orientation.Vertical), new PanelScrollBar(panel, Orientation.Horizontal));

    /// <summary>
    /// A control in a panel of its size, to go in a table in its place: a table gives each of
    /// what is in it a cell, its scrollbars too.
    /// </summary>
    public static Panel Wrap(Control control)
    {
        var panel = new Panel
        {
            Size = control.Size,
            Margin = control.Margin,
            Dock = control.Dock
        };
        control.Dock = DockStyle.Fill;
        panel.Controls.Add(control);
        return panel;
    }

    void Listen()
    {
        // The one before, where the control's window is made again.
        ReleaseHandle();
        AssignHandle(covered.Handle);
        shows = (GetWindowLong(Handle, WindowStyle) & WindowStyleVisible) != 0;
        Join();
    }

    void Join()
    {
        if (Handle == IntPtr.Zero ||
            covered.Parent is not { } parent)
        {
            return;
        }

        foreach (var cover in All)
        {
            if (cover.Parent != parent)
            {
                parent.Controls.Add(cover);
            }
        }

        LookAgain();
    }

    // Whether or not anything differs from when last looked at.
    void LookAgain()
    {
        seen = default;
        Look();
    }

    void Dispose()
    {
        ReleaseHandle();
        foreach (var cover in All)
        {
            cover.Dispose();
        }
    }

    // DrawToBitmap, which captures a window as an image, prints windows that overlap in the
    // opposite order to how they are stacked, so the control's own scrollbars print over the ones
    // lying on them, which on screen hide them. So those are printed again, over the control.
    protected override void WndProc(ref Message message)
    {
        if (message.Msg == showWindow)
        {
            shows = message.WParam != IntPtr.Zero;
        }

        base.WndProc(ref message);
        if (Handle == IntPtr.Zero)
        {
            return;
        }

        if (message.Msg == printMessage)
        {
            Print(message.WParam);
            return;
        }

        // Hidden by being placed, it is told no other way. And brought to the front, the control
        // is over them.
        if (message.Msg == windowPositionChanged)
        {
            shows = (GetWindowLong(Handle, WindowStyle) & WindowStyleVisible) != 0;
            Raise();
        }

        Look();
    }

    // Whatever showed, moved or resized a scrollbar did it in answer to a message to the control:
    // a key, the wheel, a column widened, rows put in, the control resized. So they are looked at
    // after each, which costs a few quick questions of Windows.
    void Look()
    {
        if (placing ||
            covered.Parent == null ||
            vertical.Parent != covered.Parent)
        {
            return;
        }

        var state = (
            vertical.State,
            horizontal.State,
            shows,
            covered.Bounds,
            covered.ClientSize,
            (covered as ListView)?.View);
        if (state == seen)
        {
            return;
        }

        seen = state;
        Place();
    }

    void Place()
    {
        if (placing ||
            covered.Disposing ||
            covered.IsDisposed ||
            covered.Parent == null ||
            vertical.Parent != covered.Parent)
        {
            return;
        }

        placing = true;
        try
        {
            vertical.Follow(shows);
            horizontal.Follow(shows);
            var both = shows &&
                       vertical.Covers &&
                       horizontal.Covers;
            if (both)
            {
                corner.BackColor = ExplorerStyle.ScrollBar(covered.BackColor).Track;
                corner.Bounds = new(vertical.Left, horizontal.Top, vertical.Width, horizontal.Height);
            }

            corner.Visible = both;
            Raise();
        }
        finally
        {
            placing = false;
        }

        Look();
    }

    // Those showing go just in front of the control, behind whatever is in front of it.
    void Raise()
    {
        if (covered.Parent is not { } parent)
        {
            return;
        }

        foreach (var cover in All)
        {
            var index = parent.Controls.GetChildIndex(covered);
            if (cover.Visible &&
                cover.Parent == parent &&
                parent.Controls.GetChildIndex(cover) > index)
            {
                parent.Controls.SetChildIndex(cover, index);
            }
        }
    }

    void Print(IntPtr dc)
    {
        foreach (var cover in All)
        {
            if (!cover.Visible ||
                !cover.IsHandleCreated)
            {
                continue;
            }

            var saved = SaveDC(dc);
            OffsetViewportOrgEx(dc, cover.Left - covered.Left, cover.Top - covered.Top, IntPtr.Zero);
            SendMessage(cover.Handle, printMessage, dc, printClient | printNonClient | printBackground);
            RestoreDC(dc, saved);
        }
    }
}
