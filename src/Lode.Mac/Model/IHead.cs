/// <summary>
/// How wide text is, which the layout needs before anything is drawn: where a tab ends, where
/// the path's next folder starts.
/// </summary>
interface ITextMeasure
{
    float Width(string text, FontRole font);

    float ScrollerWidth { get; }
}

/// <summary>
/// What the window's model asks of the platform: the questions that wait for an answer, and what
/// only macOS can do. The model does everything else itself, so a test hands it one of these
/// that answers as the test says and records what was asked.
/// </summary>
interface IHead : ITextMeasure
{
    /// <summary>
    /// Shows a menu at a point of the window and waits for it. The id picked, or 0 for none.
    /// </summary>
    int Menu(IReadOnlyList<MenuEntry> items, float x, float y);

    /// <summary>
    /// Asks a question and waits. The index of the button pressed, the first being the default.
    /// </summary>
    int Ask(string title, string message, IReadOnlyList<string> buttons, bool warning);

    /// <summary>
    /// Asks for a line of text and waits. Null when cancelled.
    /// </summary>
    string? Prompt(string title, string message, string initial, string accept);

    /// <summary>
    /// Moves a file or folder to the Trash. Where it now is there, which it is put back from by
    /// an undo, empty where macOS didn't say, or null when it could not be moved there.
    /// </summary>
    string? Trash(string path);

    void CopyText(string text);

    /// <summary>
    /// Puts files on the clipboard, for Finder or any app to paste, with their paths as text.
    /// </summary>
    void CopyFiles(IReadOnlyList<string> paths);

    /// <summary>
    /// The files on the clipboard, copied here or in Finder. None where what it holds is not files.
    /// </summary>
    IReadOnlyList<string> ClipboardFiles();

    /// <summary>
    /// The text on the clipboard, or nothing.
    /// </summary>
    string ClipboardText();

    /// <summary>
    /// Opens a file in the app that is the default for it, an app itself, or a page on the web
    /// in the browser.
    /// </summary>
    void Open(string path);

    void Reveal(string path);

    void OpenTerminal(string folder);

    /// <summary>
    /// The apps that can open a file, as their paths, the one that opens it by default first.
    /// </summary>
    IReadOnlyList<string> AppsFor(string path);

    /// <summary>
    /// Opens files in an app, by the app's path.
    /// </summary>
    void OpenWith(string app, IReadOnlyList<string> paths);

    /// <summary>
    /// Runs a program, each argument its own, without waiting for it: an editor's own tool,
    /// which is how one is told the line to open a file at.
    /// </summary>
    void Run(string program, IReadOnlyList<string> arguments);

    /// <summary>
    /// Asks for a folder in macOS's own panel, opened at <paramref name="start"/>, and waits.
    /// Null when cancelled.
    /// </summary>
    string? ChooseFolder(string title, string start, string accept);

    /// <summary>
    /// Asks for an app in macOS's own panel, and waits. Null when cancelled.
    /// </summary>
    string? ChooseApp(string title);
}

/// <summary>
/// One item of a menu. Keep the standard ids in step with LodeStandardCommand in lode.h.
/// </summary>
/// <param name="Id">What picking it reports: 0 for one that only holds a submenu.</param>
/// <param name="Parent">The index of the item whose submenu it is in, or -1.</param>
/// <param name="Key">The key that picks it with Command held, for the menu bar.</param>
/// <param name="ListsWindows">Whether it is the menu of the menu bar that macOS lists the open
/// windows at the end of.</param>
sealed record MenuEntry(
    int Id,
    string Title,
    int Parent = -1,
    bool Separator = false,
    bool Disabled = false,
    bool Checked = false,
    string Key = "",
    InputModifiers KeyModifiers = InputModifiers.None,
    bool ListsWindows = false)
{
    public const int Cut = -1;
    public const int Copy = -2;
    public const int Paste = -3;
    public const int SelectAll = -4;
    public const int Hide = -5;
    public const int Quit = -6;
    public const int Minimize = -7;
    public const int Undo = -8;
    public const int Redo = -9;

    public static MenuEntry Line(int parent = -1) =>
        new(0, "", parent, Separator: true);
}
