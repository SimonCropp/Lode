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
        base(() => ExplorerStyle.ScrollBar(covered.BackColor), orientation)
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
    /// Where it lies, in the control's parent: where Windows draws the one it covers.
    /// </summary>
    protected virtual Rectangle Area =>
        covered.Parent!.RectangleToClient(ScrollState.ScreenBounds(covered, Direction));

    /// <summary>
    /// Whether it lies over a scrollbar that shows, with somewhere to scroll to. Text scrolled
    /// down its side always has a scrollbar, which Windows greys while all of it fits.
    /// </summary>
    internal bool Covers =>
        State is { } state &&
        state.Maximum - state.Minimum + 1 > state.Page;

    /// <summary>
    /// Goes where the scrollbar it covers is, and shows where that does, if the control
    /// <paramref name="shows"/>.
    /// </summary>
    public void Follow(bool shows)
    {
        if (IsDisposed ||
            covered.Disposing ||
            covered.IsDisposed)
        {
            return;
        }

        if (!Covers ||
            !shows ||
            State is not { } state)
        {
            Visible = false;
            return;
        }

        SmallChange = Line;
        Apply(state.Maximum - state.Minimum + 1, state.Page, state.Position - state.Minimum);
        Bounds = Area;
        Visible = true;
    }

    /// <summary>
    /// It scrolled the control, which may not have gone as far, and may not have been sent a
    /// message to be followed by: a panel that scrolls isn't.
    /// </summary>
    public event Action? Moved;

    // A line or a page is the control's to scroll, which may go less far than a whole page, to
    // keep a row of it in sight.
    void OnScrolled(ScrollMove move)
    {
        if (State is not { } state)
        {
            return;
        }

        switch (move.Kind)
        {
            case ScrollKind.LineBack:
                Send(lineBack);
                break;
            case ScrollKind.LineOn:
                Send(lineOn);
                break;
            case ScrollKind.PageBack:
                Send(pageBack);
                break;
            case ScrollKind.PageOn:
                Send(pageOn);
                break;
            default:
                var position = move.Value + state.Minimum;
                if (position != state.Position)
                {
                    ScrollTo(position, position - state.Position);
                }

                break;
        }

        Moved?.Invoke();
    }

    void Send(int code) =>
        SendMessage(covered.Handle, ScrollMessage, code, IntPtr.Zero);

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
