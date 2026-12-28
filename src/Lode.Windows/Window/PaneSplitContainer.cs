/// <summary>
/// The line down a <see cref="PaneSplitContainer"/>'s splitter, or the band it is filled with.
/// </summary>
enum SplitterLine
{
    Faint,
    Plain,
    Band
}

/// <summary>
/// A split container whose splitter works like File Explorer's: dragging it resizes the panes as
/// the mouse moves, and pressing it leaves the focus where it was, so a click that does not drag
/// changes nothing. SplitContainer's own splitter takes the focus when pressed and is dragged as
/// a hatched bar, and a click without a drag left it focused and drawn as selected. Over the
/// splitter it shows Explorer's resize arrows too, rather than SplitContainer's split cursor, the
/// arrows with a bar between them.
/// </summary>
sealed class PaneSplitContainer : SplitContainer
{
    const int setCursorMessage = 0x0020;
    const int clientArea = 1;
    const uint redrawAllChildren = 0x0080;
    const uint redrawUpdateNow = 0x0100;

    // A band's grip, in pixels at 100% scale.
    const int gripLength = 36;
    const int gripThickness = 3;

    // While the splitter is being dragged, how far into it the mouse pressed it, and whether it
    // has moved it yet.
    int? grip;
    bool moved;

    public PaneSplitContainer()
    {
        // Nor does Tab stop on the splitter.
        TabStop = false;

        // The splitter white, as the panes either side are, with only a faint line down it
        // (see OnPaint), as Explorer has between its panes. In the window's gray, it joined
        // the gray track of the tree's scrollbar into a wide gray bar.
        BackColor = ExplorerStyle.Window;

        // The splitter painted again wherever it goes. SplitContainer leaves it to Windows to
        // paint what moving the panes uncovers, which it didn't always: dragged, or the container
        // resized, the line could be missing, and nothing between what was above and below it.
        SplitterMoved += (_, _) => Invalidate(SplitterRectangle);
        Resize += (_, _) => Invalidate(SplitterRectangle);
    }

    /// <summary>
    /// The line down the splitter: barely there, as between the tree and the list; plain, in the
    /// colour of the line under the command bar, as between the list and the Changes and History
    /// panes beside it, and between those two; or a grey band with a grip in the middle of it, as
    /// between History's commits and the one picked, where the rows either side have lines of
    /// their own that a line alone was lost among.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal SplitterLine Line { get; set; }

    protected override void OnPaint(PaintEventArgs args)
    {
        base.OnPaint(args);
        var bounds = SplitterRectangle;
        if (Line == SplitterLine.Band)
        {
            DrawBand(args.Graphics, bounds);
            return;
        }

        var colour = ExplorerStyle.PaneDivider;
        if (Line == SplitterLine.Plain)
        {
            colour = ExplorerStyle.Divider;
        }

        using var pen = PaintWith.Pen(colour);
        if (Orientation == Orientation.Vertical)
        {
            var x = bounds.Left + bounds.Width / 2;
            args.Graphics.DrawLine(pen, x, bounds.Top, x, bounds.Bottom - 1);
            return;
        }

        var y = bounds.Top + bounds.Height / 2;
        args.Graphics.DrawLine(pen, bounds.Left, y, bounds.Right - 1, y);
    }

    // Filled, with a line along the edge the first pane ends at, and a grip in the middle of what
    // is left.
    void DrawBand(Graphics graphics, Rectangle bounds)
    {
        using (var fill = PaintWith.Brush(ExplorerStyle.SplitterBand))
        {
            graphics.FillRectangle(fill, bounds);
        }

        var length = LogicalToDeviceUnits(gripLength);
        var thickness = LogicalToDeviceUnits(gripThickness);
        using var edge = PaintWith.Pen(ExplorerStyle.Divider);
        using var ink = PaintWith.Brush(ExplorerStyle.SplitterGrip);
        if (Orientation == Orientation.Vertical)
        {
            graphics.DrawLine(edge, bounds.Left, bounds.Top, bounds.Left, bounds.Bottom - 1);
            graphics.FillRectangle(
                ink,
                bounds.Left + 1 + (bounds.Width - 1 - thickness) / 2,
                bounds.Top + (bounds.Height - length) / 2,
                thickness,
                length);
            return;
        }

        graphics.DrawLine(edge, bounds.Left, bounds.Top, bounds.Right - 1, bounds.Top);
        graphics.FillRectangle(
            ink,
            bounds.Left + (bounds.Width - length) / 2,
            bounds.Top + 1 + (bounds.Height - 1 - thickness) / 2,
            length,
            thickness);
    }

    /// <summary>
    /// The cursor over a point of the container: Explorer's resize arrows over the splitter, and
    /// null elsewhere, for whatever SplitContainer would show.
    /// </summary>
    internal Cursor? CursorAt(Point point)
    {
        if (IsSplitterFixed ||
            !SplitterRectangle.Contains(point))
        {
            return null;
        }

        if (Orientation == Orientation.Vertical)
        {
            return Cursors.SizeWE;
        }

        return Cursors.SizeNS;
    }

    // SplitContainer picks its split cursor whenever the mouse moves over the splitter, and
    // keeps it to itself, so the cursor is put right as Windows asks for it instead. Not asked
    // for while the mouse is captured, so the arrows stay through a drag, as in Explorer.
    protected override void WndProc(ref Message message)
    {
        // Only when the mouse is over the container itself, not over a pane inside it, which
        // asks its parents too.
        if (message.Msg == setCursorMessage &&
            message.WParam == message.HWnd &&
            (message.LParam & 0xFFFF) == clientArea &&
            CursorAt(PointToClient(Cursor.Position)) is { } cursor)
        {
            Cursor.Current = cursor;
            message.Result = 1;
            return;
        }

        base.WndProc(ref message);
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        if (args.Button != MouseButtons.Left ||
            IsSplitterFixed ||
            !SplitterRectangle.Contains(args.Location))
        {
            base.OnMouseDown(args);
            return;
        }

        // Not base, which is what takes the focus and starts the hatched bar. WinForms has
        // already captured the mouse, so the moves keep coming wherever it goes.
        grip = Along(args.Location) - SplitterDistance;
        moved = false;
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        if (grip is not { } offset)
        {
            base.OnMouseMove(args);
            return;
        }

        // Not base either, which would put the arrow back when the mouse runs on past where a
        // pane stops shrinking.
        var length = Orientation == Orientation.Vertical ? Width : Height;
        var furthest = Math.Max(Panel1MinSize, length - SplitterWidth - Panel2MinSize);
        var distance = Math.Clamp(Along(args.Location) - offset, Panel1MinSize, furthest);
        if (distance == SplitterDistance)
        {
            return;
        }

        SplitterDistance = distance;
        moved = true;
        // The panes painted now, before the next move is taken. Windows paints only once no
        // other message is waiting, and while the mouse keeps moving one always is, so until it
        // stopped, what a pane grew into showed what was there before: for the folder tree,
        // which paints through a buffer and so does not wipe its background first, its
        // scrollbar at every width it passed through. Only what the resize left to be painted,
        // in the container and every pane in it.
        RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, redrawUpdateNow | redrawAllChildren);
    }

    /// <summary>
    /// Raised once a drag of the splitter ends, for the size it was dragged to to be kept.
    /// SplitterMoved is raised too as the window resizes, or the distance is set.
    /// </summary>
    internal event Action? Dragged;

    protected override void OnMouseUp(MouseEventArgs args)
    {
        var dragged = EndDrag();
        base.OnMouseUp(args);
        if (dragged)
        {
            Dragged?.Invoke();
        }
    }

    // Ends the drag under way, if any, and says whether it moved the splitter.
    bool EndDrag()
    {
        var dragged = grip != null && moved;
        grip = null;
        moved = false;
        return dragged;
    }

    /// <summary>
    /// Makes the second pane <paramref name="size"/> wide, or tall, as far as the panes' least
    /// sizes let it. Nothing while the container has no room, minimized say, where SplitContainer
    /// would throw for a distance that doesn't fit.
    /// </summary>
    internal void SetPanel2Size(int size)
    {
        var length = Orientation == Orientation.Vertical ? Width : Height;
        var room = length - SplitterWidth;
        if (room <= Panel1MinSize + Panel2MinSize)
        {
            return;
        }

        var distance = Math.Clamp(room - size, Panel1MinSize, room - Panel2MinSize);
        if (distance != SplitterDistance)
        {
            SplitterDistance = distance;
        }
    }

    // The mouse taken by another window part way through (Alt+Tab, say) ends the drag, the
    // splitter where it was dragged to: told as one ended by letting go, for that size to be
    // kept, rather than the pane going back to its old one when next arranged.
    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        var dragged = EndDrag();
        base.OnMouseCaptureChanged(args);
        if (dragged)
        {
            Dragged?.Invoke();
        }
    }

    // A point's position along the direction the splitter moves.
    int Along(Point point)
    {
        if (Orientation == Orientation.Vertical)
        {
            return point.X;
        }

        return point.Y;
    }
}
