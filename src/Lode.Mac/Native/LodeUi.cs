/// <summary>
/// The exports of liblode_ui, one per entry in native/include/lode.h.
/// </summary>
static unsafe partial class LodeUi
{
    public const string Library = "lode_ui";

    /// <summary>
    /// Keep in sync with LODE_VERSION in lode.h.
    /// </summary>
    public const int ExpectedVersion = 1;

    /// <summary>
    /// Has the runtime find <see cref="Library"/> under runtimes/{rid}/native for these imports:
    /// it is shipped as plain content, in the repository and in the tool package, which the
    /// default probing doesn't look through.
    /// </summary>
    public static void Resolve() =>
        PlatformHeads.NativeResolver.Register(typeof(LodeUi).Assembly, Library);

    [LibraryImport(Library, EntryPoint = "lode_version")]
    public static partial int Version();

    [LibraryImport(Library, EntryPoint = "lode_init", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Init(int width, int height, string title, LodePlacement* placement, LodeMenuItem* menu, int menuCount, byte* menuStrings, int menuStringsLength);

    [LibraryImport(Library, EntryPoint = "lode_present")]
    public static partial int Present(LodeScreen* screen);

    [LibraryImport(Library, EntryPoint = "lode_draw")]
    public static partial int Draw(LodeScreen* screen);

    [LibraryImport(Library, EntryPoint = "lode_poll_input")]
    public static partial void PollInput(LodeInput* input);

    [LibraryImport(Library, EntryPoint = "lode_on_resize")]
    public static partial void OnResize(delegate* unmanaged<float, float, void> resized);

    [LibraryImport(Library, EntryPoint = "lode_measure")]
    public static partial float Measure(byte* text, int length, int font);

    [LibraryImport(Library, EntryPoint = "lode_line_height")]
    public static partial float LineHeight(int font);

    [LibraryImport(Library, EntryPoint = "lode_scroller_width")]
    public static partial float ScrollerWidth();

    [LibraryImport(Library, EntryPoint = "lode_popup_menu")]
    public static partial int PopupMenu(LodeMenuItem* items, int count, byte* strings, int stringsLength, float x, float y);

    [LibraryImport(Library, EntryPoint = "lode_alert", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Alert(string title, string message, string buttons, int warning);

    [LibraryImport(Library, EntryPoint = "lode_prompt", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Prompt(string title, string message, string initial, string accept, byte* buffer, int bufferLength);

    [LibraryImport(Library, EntryPoint = "lode_trash", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Trash(string path);

    [LibraryImport(Library, EntryPoint = "lode_set_clipboard", StringMarshalling = StringMarshalling.Utf8)]
    public static partial void SetClipboard(string text);

    [LibraryImport(Library, EntryPoint = "lode_focus")]
    public static partial void Focus();

    [LibraryImport(Library, EntryPoint = "lode_capture", StringMarshalling = StringMarshalling.Utf8)]
    public static partial int Capture(LodeScreen* screen, int width, int height, string pngPath);

    [LibraryImport(Library, EntryPoint = "lode_on_session_end")]
    public static partial void OnSessionEnd(delegate* unmanaged<void> ended);

    [LibraryImport(Library, EntryPoint = "lode_shutdown")]
    public static partial void Shutdown();
}
