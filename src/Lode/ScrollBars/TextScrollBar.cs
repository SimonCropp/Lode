/// <summary>
/// One of a text box's scrollbars. Across it scrolls by pixels, and down by lines, a rich text
/// box by pixels too.
/// </summary>
sealed class TextScrollBar(TextBoxBase text, Orientation orientation) :
    ScrollCover(text, orientation)
{
    // EM_LINESCROLL, and EM_GETSCROLLPOS and EM_SETSCROLLPOS of a rich text box.
    const int lineScroll = 0x00B6;
    const int getScrollPosition = 0x0400 + 221;
    const int setScrollPosition = 0x0400 + 222;

    // SB_THUMBPOSITION, with the position in its high word.
    const int thumbPosition = 4;

    protected override int Line
    {
        get
        {
            if (Direction == Orientation.Horizontal ||
                text is RichTextBox)
            {
                return text.Font.Height;
            }

            return 1;
        }
    }

    protected override unsafe void ScrollTo(int position, int distance)
    {
        if (text is RichTextBox)
        {
            var point = new Point();
            SendMessage(text.Handle, getScrollPosition, IntPtr.Zero, (IntPtr) (&point));
            if (Direction == Orientation.Horizontal)
            {
                point.X = position;
            }
            else
            {
                point.Y = position;
            }

            SendMessage(text.Handle, setScrollPosition, IntPtr.Zero, (IntPtr) (&point));
            return;
        }

        if (Direction == Orientation.Vertical)
        {
            SendMessage(text.Handle, lineScroll, IntPtr.Zero, distance);
            return;
        }

        SendMessage(text.Handle, ScrollMessage, (position << 16) | thumbPosition, IntPtr.Zero);
    }
}
