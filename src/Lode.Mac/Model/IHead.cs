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

    bool Trash(string path);

    void CopyText(string text);

    /// <summary>
    /// Opens a file in the app that is the default for it, or an app itself.
    /// </summary>
    void Open(string path);

    void Reveal(string path);

    void OpenTerminal(string folder);
}

/// <summary>
/// One item of a menu. Keep the standard ids in step with LodeStandardCommand in lode.h.
/// </summary>
/// <param name="Id">What picking it reports: 0 for one that only holds a submenu.</param>
/// <param name="Parent">The index of the item whose submenu it is in, or -1.</param>
/// <param name="Key">The key that picks it with Command held, for the menu bar.</param>
sealed record MenuEntry(
    int Id,
    string Title,
    int Parent = -1,
    bool Separator = false,
    bool Disabled = false,
    bool Checked = false,
    string Key = "",
    InputModifiers KeyModifiers = InputModifiers.None)
{
    public const int Cut = -1;
    public const int Copy = -2;
    public const int Paste = -3;
    public const int SelectAll = -4;
    public const int Hide = -5;
    public const int Quit = -6;
    public const int Minimize = -7;

    public static MenuEntry Line(int parent = -1) =>
        new(0, "", parent, Separator: true);
}
