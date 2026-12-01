/// <summary>
/// The folder list's vertical scrollbar. Details scrolls by rows, and icons by pixels.
/// </summary>
sealed class RowScrollBar(ShellListView list) :
    ScrollCover(list, Orientation.Vertical)
{
    const int listViewScroll = 0x1014;
    const int listViewGetItemSpacing = 0x1033;

    bool Rows => list.View == View.Details;

    // In icons, half as far as one row of them is from the next.
    protected override int Line
    {
        get
        {
            if (Rows)
            {
                return 1;
            }

            return (int) (SendMessage(list.Handle, listViewGetItemSpacing, IntPtr.Zero, IntPtr.Zero) >> 16) / 2;
        }
    }

    protected override void ScrollTo(int position, int distance)
    {
        if (Rows)
        {
            distance *= list.GetItemRect(0).Height;
        }

        SendMessage(list.Handle, listViewScroll, IntPtr.Zero, distance);
    }
}
