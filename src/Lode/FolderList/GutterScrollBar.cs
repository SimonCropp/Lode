/// <summary>
/// The folder list's horizontal scrollbar, run from the left edge of the view as Explorer's is.
/// The list's own starts where the list does, past the margin left of it, which left a gap
/// beside it. So this is as wide again as the margin.
/// </summary>
sealed class GutterScrollBar(ShellListView list) :
    ScrollCover(list, Orientation.Horizontal)
{
    const int listViewScroll = 0x1014;

    protected override int Line => 8;

    protected override Rectangle Area =>
        Rectangle.FromLTRB(
            0,
            list.Top + list.ClientSize.Height,
            list.Left + list.ClientSize.Width,
            list.Bottom);

    protected override void ScrollTo(int position, int distance) =>
        SendMessage(list.Handle, listViewScroll, distance, IntPtr.Zero);
}
