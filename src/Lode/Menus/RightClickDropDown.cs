/// <summary>
/// A drop-down whose entries given a right-click of their own, the actions' that open their
/// options, do that when right-clicked: the drop-down, and any it is a submenu of, close, and
/// what was given runs. Otherwise a right-click on an entry of a right-click menu does what a
/// click does, and on a greyed out entry nothing. A greyed out entry has no mouse events of its
/// own, and an entry's own come after its click, so the right-click is taken from the
/// drop-down's, before it reaches the entry.
/// </summary>
sealed class RightClickDropDown : ToolStripDropDownMenu
{
    // WM_RBUTTONDOWN and WM_RBUTTONUP.
    const int rightButtonDown = 0x0204;
    const int rightButtonUp = 0x0205;

    /// <summary>
    /// Gives <paramref name="item"/> a right-click of its own, in a drop-down that takes it:
    /// this one, or <see cref="ExplorerMenu"/>. <paramref name="rightClicked"/> runs while the
    /// menu is still open, just before it closes, so leaves what it does till after.
    /// </summary>
    public static void OnRightClick(ToolStripItem item, Action rightClicked) =>
        item.Tag = new RightClick(rightClicked);

    sealed record RightClick(Action Action);

    protected override void WndProc(ref Message message)
    {
        if (Handled(this, message))
        {
            return;
        }

        base.WndProc(ref message);
    }

    /// <summary>
    /// Whether <paramref name="message"/> is a right-click over an entry of
    /// <paramref name="dropDown"/> that has one of its own, which the drop-down is to keep from
    /// its entry: the press, and the release, which runs it.
    /// </summary>
    internal static bool Handled(ToolStripDropDown dropDown, Message message)
    {
        if (message.Msg is not (rightButtonDown or rightButtonUp))
        {
            return false;
        }

        var packed = unchecked((int) message.LParam.ToInt64());
        var point = new Point((short) (packed & 0xFFFF), (short) ((packed >> 16) & 0xFFFF));
        if (dropDown.GetItemAt(point)?.Tag is not RightClick rightClick)
        {
            return false;
        }

        if (message.Msg == rightButtonUp)
        {
            rightClick.Action();
            Outermost(dropDown).Close(ToolStripDropDownCloseReason.ItemClicked);
        }

        return true;
    }

    // The menu a submenu is in, or the drop-down a menu opens from, all of which close together.
    static ToolStripDropDown Outermost(ToolStripDropDown dropDown)
    {
        var outermost = dropDown;
        while (outermost.OwnerItem?.Owner is ToolStripDropDown owner)
        {
            outermost = owner;
        }

        return outermost;
    }
}
