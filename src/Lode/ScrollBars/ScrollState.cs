/// <summary>
/// The range, page and position of a scrollbar, as Windows has them.
/// </summary>
readonly record struct ScrollState(int Minimum, int Maximum, int Page, int Position)
{
    /// <summary>
    /// The scrollbar Windows draws in a control, or null while it does not show.
    /// </summary>
    public static ScrollState? Of(Control control, Orientation orientation)
    {
        var style = WindowStyleVerticalScroll;
        var bar = ScrollBarVertical;
        if (orientation == Orientation.Horizontal)
        {
            style = WindowStyleHorizontalScroll;
            bar = ScrollBarHorizontal;
        }

        if (!control.IsHandleCreated ||
            (GetWindowLong(control.Handle, WindowStyle) & style) == 0)
        {
            return null;
        }

        var info = new ScrollInfo
        {
            Size = (uint)Marshal.SizeOf<ScrollInfo>(),
            Mask = ScrollInfoRange | ScrollInfoPage | ScrollInfoPosition
        };
        GetScrollInfo(control.Handle, bar, ref info);
        return new(info.Minimum, info.Maximum, (int)info.Page, info.Position);
    }
}
