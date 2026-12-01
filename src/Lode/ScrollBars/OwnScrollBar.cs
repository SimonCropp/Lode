using PlatformHeads;

/// <summary>
/// A scrollbar whose arrows always show, of a control that draws what it scrolls itself, rather
/// than one lying over Windows' own.
/// </summary>
sealed class OwnScrollBar : PaletteScrollBar
{
    const int mouseWheel = 0x020A;
    const int mouseHorizontalWheel = 0x020E;

    int total;
    int page = 1;

    public OwnScrollBar(Orientation orientation, Func<Color> background) :
        base(() => ExplorerStyle.ScrollBar(background()), orientation) =>
        Scrolled += _ => Moved?.Invoke();

    /// <summary>
    /// Moved, by the user or in code.
    /// </summary>
    public event Action? Moved;

    /// <summary>
    /// Gives it what there is to scroll, and how much of that shows. It stays where it is, or at
    /// the end, where that is nearer.
    /// </summary>
    public void Fit(int total, int page)
    {
        this.total = total;
        this.page = page;
        Go(Value);
    }

    /// <summary>
    /// Moves it, as near as it goes.
    /// </summary>
    public void Go(int value)
    {
        var before = Value;
        Apply(total, page, value);
        if (Value != before)
        {
            Moved?.Invoke();
        }
    }

    // The wheel over it is the control's, as it is over the rest of the control.
    protected override void WndProc(ref Message message)
    {
        if (message.Msg is mouseWheel or mouseHorizontalWheel &&
            Parent is { } parent)
        {
            message.Result = SendMessage(parent.Handle, message.Msg, message.WParam, message.LParam);
            return;
        }

        base.WndProc(ref message);
    }
}
