/// <summary>
/// One of a list box's scrollbars. Down it scrolls by entries, and across by pixels.
/// </summary>
sealed class ListBoxScrollBar(ListBox list, Orientation orientation) :
    ScrollCover(list, orientation)
{
    // SB_THUMBPOSITION, with the position in its high word.
    const int thumbPosition = 4;

    protected override int Line => 1;

    protected override void ScrollTo(int position, int distance)
    {
        if (Direction == Orientation.Horizontal)
        {
            SendMessage(list.Handle, ScrollMessage, (position << 16) | thumbPosition, IntPtr.Zero);
            return;
        }

        list.TopIndex = position;
    }
}
