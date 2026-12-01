/// <summary>
/// One of the folder tree's scrollbars. Down it scrolls by rows, and across by pixels.
/// </summary>
sealed class TreeScrollBar(FolderTree tree, Orientation orientation) :
    ScrollCover(tree, orientation)
{
    // SB_THUMBTRACK, with the position in its high word.
    const int thumbTrack = 5;

    protected override int Line
    {
        get
        {
            if (Direction == Orientation.Horizontal)
            {
                return 5;
            }

            return 1;
        }
    }

    protected override void ScrollTo(int position, int distance)
    {
        if (Direction == Orientation.Horizontal)
        {
            SendMessage(tree.Handle, ScrollMessage, (position << 16) | thumbTrack, IntPtr.Zero);
            return;
        }

        // The position sent is ignored down the tree, which looks for its own thumb's. So the row
        // that far from the first showing is made the first.
        if (tree.TopNode is not { } top)
        {
            return;
        }

        for (var moved = 0; moved < Math.Abs(distance); moved++)
        {
            var next = distance > 0 ? top.NextVisibleNode : top.PrevVisibleNode;
            if (next == null)
            {
                break;
            }

            top = next;
        }

        tree.TopNode = top;
    }
}
