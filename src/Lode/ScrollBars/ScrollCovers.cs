/// <summary>
/// The scrollbars lying over a control's own, and the corner between them. The control tells it of
/// each message it has answered, and when it prints.
/// </summary>
sealed class ScrollCovers
{
    const int printMessage = 0x0317;
    const int printNonClient = 0x0002;
    const int printClient = 0x0004;
    const int printBackground = 0x0008;

    Control covered;
    ScrollCover vertical;
    ScrollCover horizontal;

    // Over the size grip Windows draws where its two scrollbars meet.
    Control corner = new()
    {
        Visible = false,
        TabStop = false,
        BackColor = ExplorerStyle.ScrollBar().Track
    };

    // The scrollbars, how the control shows its rows, which an arrow's move goes with, and where
    // the control was, when last looked at.
    (ScrollState?, ScrollState?, Rectangle, Size, View?) seen;

    /// <summary>
    /// Lies the scrollbars over those of <paramref name="covered"/>, in the same parent.
    /// </summary>
    public ScrollCovers(Control covered, ScrollCover vertical, ScrollCover horizontal)
    {
        this.covered = covered;
        this.vertical = vertical;
        this.horizontal = horizontal;
        foreach (var cover in All)
        {
            covered.Parent!.Controls.Add(cover);
            cover.BringToFront();

            // Moved to a monitor at another scale, it is scaled itself, maybe after the control.
            cover.DpiChangedAfterParent += (_, _) => Place();
        }

        Look();
    }

    Control[] All => [corner, vertical, horizontal];

    /// <summary>
    /// Follows the control's own scrollbars. Whatever showed, moved or resized one did it in
    /// answer to a message to the control: a key, the wheel, a column widened, rows put in, the
    /// control resized. So they are looked at after each, which costs two quick questions of
    /// Windows for each scrollbar.
    /// </summary>
    public void Look()
    {
        var view = (covered as ListView)?.View;
        var state = (vertical.State, horizontal.State, covered.Bounds, covered.ClientSize, view);
        if (state == seen)
        {
            return;
        }

        seen = state;
        Place();
    }

    void Place()
    {
        vertical.Follow();
        horizontal.Follow();
        corner.Bounds = Rectangle.FromLTRB(
            covered.Left + covered.ClientSize.Width,
            covered.Top + covered.ClientSize.Height,
            covered.Right,
            covered.Bottom);
        corner.Visible = vertical.State != null && horizontal.State != null;
    }

    /// <summary>
    /// Whether a message has the control print itself, as DrawToBitmap, which captures a window
    /// as an image, does.
    /// </summary>
    public static bool IsPrint(Message message) =>
        message.Msg == printMessage;

    /// <summary>
    /// Prints them over the control. DrawToBitmap prints windows that overlap in the opposite
    /// order to how they are stacked, so the control's own scrollbars print over the ones lying
    /// on them, which on screen hide them.
    /// </summary>
    public void Print(IntPtr dc)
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
