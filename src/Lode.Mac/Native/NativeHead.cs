/// <summary>
/// The platform, as the window's model asks for it, over liblode_ui and the programs macOS has
/// for the rest: open, which opens a file as Finder would, shows one in Finder, and starts an app.
/// </summary>
sealed unsafe class NativeHead : IHead
{
    // How wide each string measured so far is. The same few hundred, the names of the tabs and
    // of the path's folders, are asked for at every frame.
    Dictionary<(string Text, FontRole Font), float> widths = [];

    public float ScrollerWidth { get; } = LodeUi.ScrollerWidth();

    public float Width(string text, FontRole font)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        if (widths.TryGetValue((text, font), out var width))
        {
            return width;
        }

        // Started again rather than left to grow for as long as the window is open.
        if (widths.Count > 4096)
        {
            widths.Clear();
        }

        var bytes = Encoding.UTF8.GetBytes(text);
        fixed (byte* start = bytes)
        {
            width = LodeUi.Measure(start, bytes.Length, (int) font);
        }

        widths[(text, font)] = width;
        return width;
    }

    public int Menu(IReadOnlyList<MenuEntry> items, float x, float y)
    {
        var payload = new MenuPayload(items);
        fixed (LodeMenuItem* itemsStart = payload.Items)
        fixed (byte* stringsStart = payload.Strings)
        {
            return LodeUi.PopupMenu(itemsStart, payload.Items.Length, stringsStart, payload.Strings.Length, x, y);
        }
    }

    public int Ask(string title, string message, IReadOnlyList<string> buttons, bool warning) =>
        LodeUi.Alert(title, message, string.Join('\n', buttons), warning ? 1 : 0);

    public string? Prompt(string title, string message, string initial, string accept)
    {
        // A file's name is at most 255 bytes and a path 1024, so nothing typed here is cut off.
        var buffer = new byte[4096];
        fixed (byte* start = buffer)
        {
            var length = LodeUi.Prompt(title, message, initial, accept, start, buffer.Length);
            return length < 0 ? null : Encoding.UTF8.GetString(buffer, 0, length);
        }
    }

    public bool Trash(string path) =>
        LodeUi.Trash(path) != 0;

    public void CopyText(string text) =>
        LodeUi.SetClipboard(text);

    public void Open(string path) =>
        Start(path);

    public void Reveal(string path) =>
        Start("-R", path);

    public void OpenTerminal(string folder) =>
        Start("-a", "Terminal", folder);

    /// <summary>
    /// Runs macOS's open with each argument as its own, so a path with a space or a quote in it
    /// is the path it is. One that could not be started says so, rather than a click doing
    /// nothing.
    /// </summary>
    void Start(params string[] arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo("/usr/bin/open", arguments)
            {
                UseShellExecute = false
            });
        }
        catch (Exception exception) when (exception is Win32Exception or IOException)
        {
            Ask("That couldn’t be opened", exception.Message, ["OK"], true);
        }
    }
}
