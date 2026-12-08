using PlatformHeads;

/// <summary>
/// The mouse on a scrollbar, at places along it.
/// </summary>
static partial class ScrollBarMouse
{
    const int move = 0x0200;
    const int down = 0x0201;
    const int up = 0x0202;

    public static void Click(PaletteScrollBar bar, int along)
    {
        Send(bar, down, along, 1);
        Send(bar, up, along, 0);
    }

    /// <summary>
    /// A click with Shift held, on this thread only.
    /// </summary>
    public static void ShiftClick(PaletteScrollBar bar, int along)
    {
        var before = new byte[256];
        GetKeyboardState(before);
        var held = (byte[]) before.Clone();
        held[(int) Keys.ShiftKey] = 0x80;
        SetKeyboardState(held);
        try
        {
            Click(bar, along);
        }
        finally
        {
            SetKeyboardState(before);
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetKeyboardState([Out] byte[] state);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetKeyboardState(byte[] state);

    public static void Drag(PaletteScrollBar bar, int from, int to)
    {
        Send(bar, down, from, 1);
        Send(bar, move, to, 1);
        Send(bar, up, to, 0);
    }

    static void Send(PaletteScrollBar bar, int message, int along, int button)
    {
        var point = (along << 16) | (bar.Width / 2);
        if (bar.Width > bar.Height)
        {
            point = ((bar.Height / 2) << 16) | along;
        }

        NativeMethods.SendMessage(bar.Handle, message, button, point);
    }
}
