// ReSharper disable RedundantUnsafeContext
/// <summary>
/// The exports of liblode_ui, one per entry in native/include/lode.h.
/// </summary>
static unsafe partial class LodeUi
{
    public const string Library = "lode_ui";

    /// <summary>
    /// Keep in sync with LODE_VERSION in lode.h.
    /// </summary>
    public const int ExpectedVersion = 5;

    /// <summary>
    /// Has the runtime find <see cref="Library"/> under runtimes/{rid}/native for these imports:
    /// it is shipped as plain content, in the repository and in the tool package, which the
    /// default probing doesn't look through.
    /// </summary>
    public static void Resolve() =>
        PlatformHeads.NativeResolver.Register(typeof(LodeUi).Assembly, Library);

    [LibraryImport(Library, EntryPoint = "lode_version")]
    public static partial int Version();

    [LibraryImport(Library, EntryPoint = "lode_init")]
    public static partial int Init(LodeMenuItem* menu, int menuCount, byte* menuStrings, int menuStringsLength);

    [LibraryImport(Library, EntryPoint = "lode_open_window", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int OpenWindow(int width, int height, string title, LodePlacement* placement);

    [LibraryImport(Library, EntryPoint = "lode_close_window")]
    public static partial void CloseWindow(int window);

    [LibraryImport(Library, EntryPoint = "lode_present")]
    public static partial int Present(int window, LodeScreen* screen);

    [LibraryImport(Library, EntryPoint = "lode_pump")]
    public static partial void Pump();

    [LibraryImport(Library, EntryPoint = "lode_draw")]
    public static partial int Draw(int window, LodeScreen* screen);

    [LibraryImport(Library, EntryPoint = "lode_poll_input")]
    public static partial void PollInput(LodeInput* input);

    [LibraryImport(Library, EntryPoint = "lode_window_state")]
    public static partial int WindowState(int window, LodeWindowState* state);

    [LibraryImport(Library, EntryPoint = "lode_spot")]
    public static partial int Spot(int window, float x, float y, LodeSpot* spot);

    [LibraryImport(Library, EntryPoint = "lode_on_resize")]
    public static partial void OnResize(delegate* unmanaged<int, float, float, void> resized);

    [LibraryImport(Library, EntryPoint = "lode_measure")]
    public static partial float Measure(byte* text, int length, int font);

    [LibraryImport(Library, EntryPoint = "lode_line_height")]
    public static partial float LineHeight(int font);

    [LibraryImport(Library, EntryPoint = "lode_scroller_width")]
    public static partial float ScrollerWidth();

    [LibraryImport(Library, EntryPoint = "lode_popup_menu")]
    public static partial int PopupMenu(int window, LodeMenuItem* items, int count, byte* strings, int stringsLength, float x, float y);

    [LibraryImport(Library, EntryPoint = "lode_alert", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Alert(string title, string message, string buttons, int warning);

    [LibraryImport(Library, EntryPoint = "lode_prompt", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Prompt(string title, string message, string initial, string accept, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_trash", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Trash(string path, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_set_clipboard", StringMarshalling = StringMarshalling.Utf8)]
    public static partial void SetClipboard(string text);

    [LibraryImport(Library, EntryPoint = "lode_set_clipboard_files")]
    public static partial void SetClipboardFiles(byte* paths, int length);

    [LibraryImport(Library, EntryPoint = "lode_clipboard")]
    public static partial int Clipboard(int what, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_apps_for", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int AppsFor(string path, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_choose", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Choose(int what, string title, string start, string accept, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_default_app", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int DefaultApp(int what, string? scheme, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_set_default_app", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int SetDefaultApp(int what, string? scheme, string app);

    [LibraryImport(Library, EntryPoint = "lode_register_app", StringMarshalling = StringMarshalling.Utf8)]
    public static partial void RegisterApp(string app);

    [LibraryImport(Library, EntryPoint = "lode_set_dock_menu")]
    public static partial void SetDockMenu(LodeMenuItem* items, int count, byte* strings, int stringsLength);

    [LibraryImport(Library, EntryPoint = "lode_focus")]
    public static partial void Focus(int window);

    [LibraryImport(Library, EntryPoint = "lode_capture", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Capture(LodeScreen* screen, int width, int height, string pngPath);

    [LibraryImport(Library, EntryPoint = "lode_on_session_end")]
    public static partial void OnSessionEnd(delegate* unmanaged<void> ended);

    [LibraryImport(Library, EntryPoint = "lode_shutdown")]
    public static partial void Shutdown();
}
