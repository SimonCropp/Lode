using PlatformHeads;

/// <summary>
/// A scrollbar whose arrows always show, lying over one Windows draws in a control. Windows 11
/// draws its own with none till the mouse is over it. This shows when that one does, with its
/// range, page and position, however the control was scrolled. Moved, it scrolls the control: as
/// far as Windows' own would have for a click on an arrow or the track, or to wherever the thumb
/// is dragged. <see cref="ScrollCovers"/> has it follow.
/// </summary>
abstract class ScrollCover : PaletteScrollBar
{
    protected const int HorizontalScroll = 0x0114;
    protected const int VerticalScroll = 0x0115;
    const int mouseWheel = 0x020A;
    const int mouseHorizontalWheel = 0x020E;

    // SB_LINEUP, SB_LINEDOWN, SB_PAGEUP and SB_PAGEDOWN, and the same sideways.
    const int lineBack = 0;
    const int lineOn = 1;
    const int pageBack = 2;
    const int pageOn = 3;

    Control covered;

    protected ScrollCover(Control covered, Orientation orientation) :
        base(ExplorerStyle.ScrollBar, orientation)
    {
        this.covered = covered;
        Direction = orientation;
        Visible = false;
        Scrolled += OnScrolled;
    }

    /// <summary>
    /// Which of the control's scrollbars it lies over.
    /// </summary>
    protected Orientation Direction { get; }

    /// <summary>
    /// WM_HSCROLL or WM_VSCROLL, which scrolls the control its way.
    /// </summary>
    protected int ScrollMessage
    {
        get
        {
            if (Direction == Orientation.Horizontal)
            {
                return HorizontalScroll;
            }

            return VerticalScroll;
        }
    }

    /// <summary>
    /// The scrollbar lain over, or null while it does not show.
    /// </summary>
    internal ScrollState? State => ScrollState.Of(covered, Direction);

    /// <summary>
    /// How far an arrow moves, in what the scrollbar counts. Only about: the control scrolls by
    /// what it has a line as.
    /// </summary>
    protected abstract int Line { get; }

    /// <summary>
    /// Scrolls the control to a position, <paramref name="distance"/> from where it is.
    /// </summary>
    protected abstract void ScrollTo(int position, int distance);

    /// <summary>
    /// Where it lies, in the control's parent. The control has no border, so past its rows is
    /// only its scrollbars, each ending short of the other.
    /// </summary>
    protected virtual Rectangle Area
    {
        get
        {
            var client = covered.ClientSize;
            if (Direction == Orientation.Horizontal)
            {
                return new(covered.Left, covered.Top + client.Height, client.Width, covered.Height - client.Height);
            }

            return new(covered.Left + client.Width, covered.Top, covered.Width - client.Width, client.Height);
        }
    }

    public void Follow()
    {
        if (IsDisposed)
        {
            return;
        }

        if (State is not { } state)
        {
            Visible = false;
            return;
        }

        SmallChange = Line;
        Apply(state.Maximum - state.Minimum + 1, state.Page, state.Position - state.Minimum);
        Bounds = Area;
        Visible = true;
    }

    void OnScrolled(int value)
    {
        if (State is not { } state)
        {
            return;
        }

        var position = value + state.Minimum;
        var distance = position - state.Position;
        if (!dragging &&
            Code(distance, state.Page) is { } code)
        {
            SendMessage(covered.Handle, ScrollMessage, code, IntPtr.Zero);
        }
        else if (distance != 0)
        {
            ScrollTo(position, distance);
        }

        // Where the control got to.
        Follow();
    }

    // The thumb moves only as the mouse does, or to it as Shift is held, and an arrow or the track
    // only otherwise.
    bool dragging;

    protected override void OnMouseDown(MouseEventArgs args)
    {
        dragging = ModifierKeys.HasFlag(Keys.Shift) &&
                   Hit(args.Location) is (ScrollBarPart.BeforeThumb or ScrollBarPart.AfterThumb);
        base.OnMouseDown(args);
        dragging = false;
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        dragging = true;
        base.OnMouseMove(args);
        dragging = false;
    }

    // A line or a page is the control's to scroll, which may go less far than a whole page, to
    // keep a row of it in sight.
    int? Code(int distance, int page)
    {
        if (distance == SmallChange)
        {
            return lineOn;
        }

        if (distance == -SmallChange)
        {
            return lineBack;
        }

        if (distance == page)
        {
            return pageOn;
        }

        if (distance == -page)
        {
            return pageBack;
        }

        return null;
    }

    // The wheel over it is the control's, as it is over the control's own scrollbar: by as many
    // rows as Windows is set to, sideways, or zooming the folder's with Ctrl held.
    protected override void WndProc(ref Message message)
    {
        if (message.Msg is mouseWheel or mouseHorizontalWheel)
        {
            message.Result = SendMessage(covered.Handle, message.Msg, message.WParam, message.LParam);
            return;
        }

        base.WndProc(ref message);
    }
}
