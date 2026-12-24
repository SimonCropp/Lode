/// <summary>
/// The platform as a test has it: text is as wide as its characters are many, a question is
/// answered with what the test queued for it, and everything asked is written down.
/// </summary>
sealed class FakeHead : IHead
{
    public List<string> Log { get; } = [];

    public Queue<int> MenuAnswers { get; } = [];

    public Queue<string?> PromptAnswers { get; } = [];

    public string? Copied { get; private set; }

    /// <summary>
    /// Called as a menu is put up, which is when a test can look at the window as it stands
    /// behind one.
    /// </summary>
    public Action? Showing { get; set; }

    public float ScrollerWidth => 15;

    public float Width(string text, FontRole font) =>
        text.Length * font switch
        {
            FontRole.Small => 6f,
            FontRole.Bold => 7.5f,
            _ => 7f
        };

    public int Menu(IReadOnlyList<MenuEntry> items, float x, float y)
    {
        Showing?.Invoke();
        Log.Add($"menu: {string.Join(" | ", items.Select(Describe))}");
        return MenuAnswers.Count > 0 ? MenuAnswers.Dequeue() : 0;
    }

    static string Describe(MenuEntry entry)
    {
        if (entry.Separator)
        {
            return "-";
        }

        return $"{entry.Title}{(entry.Disabled ? " (greyed)" : "")}{(entry.Checked ? " (ticked)" : "")}";
    }

    public int Ask(string title, string message, IReadOnlyList<string> buttons, bool warning)
    {
        Log.Add($"ask: {title}");
        return 0;
    }

    public string? Prompt(string title, string message, string initial, string accept)
    {
        Log.Add($"prompt: {title} [{initial}]");
        return PromptAnswers.Count > 0 ? PromptAnswers.Dequeue() : null;
    }

    // Gone from the folder, as the Trash takes it, so the folder read again is without it.
    public bool Trash(string path)
    {
        Log.Add($"trash: {Path.GetFileName(path)}");
        if (Directory.Exists(path))
        {
            Directory.Delete(path, true);
        }
        else
        {
            File.Delete(path);
        }

        return true;
    }

    public void CopyText(string text) =>
        Copied = text;

    public void Open(string path) =>
        Log.Add($"open: {Path.GetFileName(path)}");

    public void Reveal(string path) =>
        Log.Add($"reveal: {Path.GetFileName(path)}");

    public void OpenTerminal(string folder) =>
        Log.Add($"terminal: {Path.GetFileName(folder)}");
}
