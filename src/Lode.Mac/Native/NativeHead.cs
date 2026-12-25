/// <summary>
/// The platform, as the window's model asks for it, over liblode_ui and the programs macOS has
/// for the rest: open, which opens a file as Finder would, shows one in Finder, and starts an app.
/// </summary>
sealed unsafe class NativeHead :
    IHead,
    IDefaultApps
{
    /// <summary>
    /// The window this is the platform for, as the renderer numbers it: where a menu is shown.
    /// 0 for none, which measures, asks and opens as any does.
    /// </summary>
    public int Window { get; set; }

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
            return LodeUi.PopupMenu(Window, itemsStart, payload.Items.Length, stringsStart, payload.Strings.Length, x, y);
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

    public string? Trash(string path)
    {
        // A path is at most 1024 bytes. One that somehow didn't fit is moved all the same, with
        // where to not known.
        var buffer = new byte[4096];
        fixed (byte* start = buffer)
        {
            var length = LodeUi.Trash(path, start, buffer.Length);
            if (length < 0)
            {
                return null;
            }

            if (length > buffer.Length)
            {
                return "";
            }

            return Encoding.UTF8.GetString(buffer, 0, length);
        }
    }

    public void CopyText(string text) =>
        LodeUi.SetClipboard(text);

    public void CopyFiles(IReadOnlyList<string> paths)
    {
        var bytes = Encoding.UTF8.GetBytes(string.Join('\0', paths));
        fixed (byte* start = bytes)
        {
            LodeUi.SetClipboardFiles(start, bytes.Length);
        }
    }

    public IReadOnlyList<string> ClipboardFiles() =>
        Clipboard(clipboardFiles).Split('\0', StringSplitOptions.RemoveEmptyEntries);

    public string ClipboardText() =>
        Clipboard(clipboardText);

    // Keep in step with LodeClipboard in lode.h.
    const int clipboardText = 0;
    const int clipboardFiles = 1;

    // Asked again with room for it where what is held is more than the first buffer: the answer
    // is how many bytes there are, whether or not they were written. Twice at most, as what is
    // held can have been changed for something bigger still in between.
    static string Clipboard(int what)
    {
        var buffer = new byte[16 * 1024];
        for (var attempt = 0; attempt < 3; attempt++)
        {
            int length;
            fixed (byte* start = buffer)
            {
                length = LodeUi.Clipboard(what, start, buffer.Length);
            }

            if (length <= 0)
            {
                return "";
            }

            if (length <= buffer.Length)
            {
                return Encoding.UTF8.GetString(buffer, 0, length);
            }

            buffer = new byte[length];
        }

        return "";
    }

    public void Open(string path) =>
        Start(path);

    public void Reveal(string path) =>
        Start("-R", path);

    public void OpenTerminal(string folder) =>
        Start("-a", "Terminal", folder);

    public IReadOnlyList<string> AppsFor(string path)
    {
        var buffer = new byte[16 * 1024];
        for (var attempt = 0; attempt < 3; attempt++)
        {
            int length;
            fixed (byte* start = buffer)
            {
                length = LodeUi.AppsFor(path, start, buffer.Length);
            }

            if (length <= 0)
            {
                return [];
            }

            if (length <= buffer.Length)
            {
                return Encoding.UTF8.GetString(buffer, 0, length).Split('\0', StringSplitOptions.RemoveEmptyEntries);
            }

            buffer = new byte[length];
        }

        return [];
    }

    public void OpenWith(string app, IReadOnlyList<string> paths) =>
        Start(["-a", app, .. paths]);

    public void Run(string program, IReadOnlyList<string> arguments) =>
        Start(program, arguments);

    public string? ChooseFolder(string title, string start, string accept) =>
        Choose(chooseFolder, title, start, accept);

    public string? ChooseApp(string title) =>
        Choose(chooseApp, title, "", "Open");

    // Keep in step with LodeChoose in lode.h.
    const int chooseFolder = 0;
    const int chooseApp = 1;

    static string? Choose(int what, string title, string start, string accept)
    {
        var buffer = new byte[4096];
        fixed (byte* first = buffer)
        {
            var length = LodeUi.Choose(what, title, start, accept, first, buffer.Length);
            if (length < 0)
            {
                return null;
            }

            return Encoding.UTF8.GetString(buffer, 0, length);
        }
    }

    // Keep in step with LodeOpens in lode.h.
    const int opensLinks = 0;
    const int opensFolders = 1;

    public string? ForLinks(string scheme) =>
        DefaultApp(opensLinks, scheme);

    public bool SetForLinks(string scheme, string app) =>
        LodeUi.SetDefaultApp(opensLinks, scheme, app) != 0;

    public string? ForFolders() =>
        DefaultApp(opensFolders, null);

    public bool SetForFolders(string app) =>
        LodeUi.SetDefaultApp(opensFolders, null, app) != 0;

    public void Changed(string app) =>
        LodeUi.RegisterApp(app);

    // A path is at most 1024 bytes.
    static string? DefaultApp(int what, string? scheme)
    {
        var buffer = new byte[4096];
        fixed (byte* start = buffer)
        {
            var length = LodeUi.DefaultApp(what, scheme, start, buffer.Length);
            if (length <= 0 ||
                length > buffer.Length)
            {
                return null;
            }

            return Encoding.UTF8.GetString(buffer, 0, length);
        }
    }

    /// <summary>
    /// Runs macOS's open with each argument as its own, so a path with a space or a quote in it
    /// is the path it is. One that could not be started says so, rather than a click doing
    /// nothing.
    /// </summary>
    void Start(params string[] arguments) =>
        Start("/usr/bin/open", arguments);

    void Start(string program, IReadOnlyList<string> arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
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
