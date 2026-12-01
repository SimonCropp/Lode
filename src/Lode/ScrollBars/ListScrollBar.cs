/// <summary>
/// One of a list view's scrollbars. Down it, Details scrolls by rows, and icons by pixels. Across,
/// by pixels.
/// </summary>
class ListScrollBar(ListView list, Orientation orientation) :
    ScrollCover(list, orientation)
{
    const int listViewScroll = 0x1014;
    const int listViewGetItemRect = 0x100E;
    const int listViewGetItemSpacing = 0x1033;

    bool Rows => list.View == View.Details;

    // In icons, half as far as one row of them is from the next.
    protected override int Line
    {
        get
        {
            if (Direction == Orientation.Horizontal)
            {
                return 8;
            }

            if (Rows)
            {
                return 1;
            }

            return (int) (SendMessage(list.Handle, listViewGetItemSpacing, IntPtr.Zero, IntPtr.Zero) >> 16) / 2;
        }
    }

    protected override void ScrollTo(int position, int distance)
    {
        if (Direction == Orientation.Horizontal)
        {
            SendMessage(list.Handle, listViewScroll, distance, IntPtr.Zero);
            return;
        }

        if (Rows)
        {
            distance *= RowHeight;
        }

        SendMessage(list.Handle, listViewScroll, IntPtr.Zero, distance);
    }

    // LVIR_BOUNDS, the whole row, in Left. Asked of the list itself, which doesn't ask for the row.
    int RowHeight
    {
        get
        {
            var bounds = new NativeRect();
            SendMessage(list.Handle, listViewGetItemRect, IntPtr.Zero, ref bounds);
            return bounds.Bottom - bounds.Top;
        }
    }
}
