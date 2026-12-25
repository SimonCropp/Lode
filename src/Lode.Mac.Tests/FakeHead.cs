/// <summary>
/// The platform as a test has it: text is as wide as its characters are many, a question is
/// answered with what the test queued for it, and everything asked is written down.
/// </summary>
sealed class FakeHead :
    IHead,
    IDefaultApps
{
    /// <summary>
    /// The app macOS is taken to hand each scheme's links to, as its path.
    /// </summary>
    public Dictionary<string, string> LinkApps { get; } = [];

    /// <summary>
    /// The app folders are taken to open in.
    /// </summary>
    public string? FolderApp { get; set; } = "/System/Library/CoreServices/Finder.app";

    /// <summary>
    /// Whether macOS is taken to refuse a change of which app something is handed to.
    /// </summary>
    public bool RefusesDefaults { get; set; }

    public string? ForLinks(string scheme) =>
        LinkApps.GetValueOrDefault(scheme);

    public bool SetForLinks(string scheme, string app)
    {
        Log.Add($"links: {scheme} to {Path.GetFileName(app)}");
        if (RefusesDefaults)
        {
            return false;
        }

        LinkApps[scheme] = app;
        return true;
    }

    public string? ForFolders() =>
        FolderApp;

    public bool SetForFolders(string app)
    {
        Log.Add($"folders: to {Path.GetFileName(app)}");
        if (RefusesDefaults)
        {
            return false;
        }

        FolderApp = app;
        return true;
    }

    public void Changed(string app) =>
        Log.Add($"registered: {Path.GetFileName(app)}");

    public List<string> Log { get; } = [];

    public Queue<int> MenuAnswers { get; } = [];

    // The button pressed at each question, by its place among them: the first where none is queued.
    public Queue<int> AskAnswers { get; } = [];

    public Queue<string?> PromptAnswers { get; } = [];

    // What each question and prompt said under its title, in the order asked.
    public List<string> Messages { get; } = [];

    /// <summary>
    /// The buttons of each question asked, in the order asked.
    /// </summary>
    public List<string> Buttons { get; } = [];

    // Shut by a test that wants a command caught part way: what goes to the Trash waits on it.
    public ManualResetEventSlim? TrashGate { get; set; }

    /// <summary>
    /// Where what goes to the Trash is moved to, and can be put back from. With none, it is
    /// deleted, and nothing is said of where it went.
    /// </summary>
    public string? TrashFolder { get; set; }

    /// <summary>
    /// The names of what the Trash won't take.
    /// </summary>
    public HashSet<string> Untrashable { get; } = [];

    /// <summary>
    /// The apps that can open any file, the default first.
    /// </summary>
    public List<string> Apps { get; set; } = [];

    /// <summary>
    /// What is picked in each panel asked to choose a folder or an app: nothing where none is
    /// queued, as a panel cancelled picks nothing.
    /// </summary>
    public Queue<string?> Chosen { get; } = [];

    public string? Copied { get; private set; }

    /// <summary>
    /// The files on the clipboard: those last copied, or what a test put there as Finder would.
    /// </summary>
    public List<string> Files { get; set; } = [];

    /// <summary>
    /// The text on the clipboard where a test put some there, in place of what was last copied.
    /// </summary>
    public string? Text { get; set; }

    /// <summary>
    /// Called as a menu is put up, which is when a test can look at the window as it stands
    /// behind one.
    /// </summary>
    public Action? Showing { get; set; }

    /// <summary>
    /// What says how wide text is, where it is not to be as wide as its characters are many: the
    /// renderer, for a picture of the window, with text as wide as AppKit draws it. Everything
    /// else is still answered here, so a picture's test puts up no menu or alert of the machine's
    /// own, and moves nothing to its Trash.
    /// </summary>
    public ITextMeasure? Measure { get; set; }

    public float ScrollerWidth =>
        Measure?.ScrollerWidth ?? 15;

    public float Width(string text, FontRole font)
    {
        if (Measure is { } measure)
        {
            return measure.Width(text, font);
        }

        return text.Length * font switch
        {
            FontRole.Small => 6f,
            FontRole.Bold => 7.5f,
            FontRole.Mono => 7.2f,
            _ => 7f
        };
    }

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
        Buttons.Add(string.Join(" | ", buttons));
        Messages.Add(message);
        if (AskAnswers.TryDequeue(out var answer))
        {
            return answer;
        }

        return 0;
    }

    public string? Prompt(string title, string message, string initial, string accept)
    {
        Log.Add($"prompt: {title} [{initial}]");
        Messages.Add(message);
        return PromptAnswers.Count > 0 ? PromptAnswers.Dequeue() : null;
    }

    // Gone from the folder, as the Trash takes it, so the folder read again is without it. One
    // at a time: a command run on a folder of repositories discards in several at once, each
    // from a thread of its own here, where the window's loop would take them in turn.
    public string? Trash(string path)
    {
        TrashGate?.Wait(TimeSpan.FromMinutes(1));
        lock (Log)
        {
            var name = Path.GetFileName(path);
            Log.Add($"trash: {name}");
            if (Untrashable.Contains(name))
            {
                return null;
            }

            if (TrashFolder is { } trash)
            {
                return MoveTo(trash, path, name);
            }

            if (Directory.Exists(path))
            {
                Directory.Delete(path, true);
            }
            else
            {
                File.Delete(path);
            }
        }

        return "";
    }

    // Under its own name, or with a number after it where the Trash has one of that name.
    static string MoveTo(string trash, string path, string name)
    {
        Directory.CreateDirectory(trash);
        var target = Path.Combine(trash, name);
        for (var number = 2; Path.Exists(target); number++)
        {
            target = Path.Combine(trash, $"{name} {number}");
        }

        if (Directory.Exists(path))
        {
            Directory.Move(path, target);
        }
        else
        {
            File.Move(path, target);
        }

        return target;
    }

    public IReadOnlyList<string> AppsFor(string path) =>
        Apps;

    public void OpenWith(string app, IReadOnlyList<string> paths) =>
        Log.Add($"open with {Path.GetFileName(app)}: {string.Join(", ", paths.Select(Path.GetFileName))}");

    // A path among the arguments by its name alone, as the files opened are: the test's own
    // folder is somewhere else each time.
    public void Run(string program, IReadOnlyList<string> arguments) =>
        Log.Add($"run {Path.GetFileName(program)}: {string.Join(' ', arguments.Select(Path.GetFileName))}");

    public string? ChooseFolder(string title, string start, string accept)
    {
        Log.Add($"choose folder: {title} [{Path.GetFileName(start)}] ({accept})");
        return NextChosen();
    }

    public string? ChooseApp(string title)
    {
        Log.Add($"choose app: {title}");
        return NextChosen();
    }

    string? NextChosen()
    {
        if (Chosen.TryDequeue(out var chosen))
        {
            return chosen;
        }

        return null;
    }

    public void CopyText(string text)
    {
        Copied = text;
        Files = [];
    }

    // With their paths as text, a line each, as the Mac's clipboard has them.
    public void CopyFiles(IReadOnlyList<string> paths)
    {
        Copied = string.Join('\n', paths);
        Files = paths.ToList();
    }

    public IReadOnlyList<string> ClipboardFiles() =>
        Files;

    public string ClipboardText() =>
        Text ?? Copied ?? "";

    /// <summary>
    /// What was opened, each by its path whole, where the log has its name alone.
    /// </summary>
    public List<string> Opened { get; } = [];

    // A page on the web whole, as its last part alone says little of where it is.
    public void Open(string path)
    {
        Opened.Add(path);
        if (path.StartsWith("https://", StringComparison.Ordinal))
        {
            Log.Add($"open: {path}");
            return;
        }

        Log.Add($"open: {Path.GetFileName(path)}");
    }

    public void Reveal(string path) =>
        Log.Add($"reveal: {Path.GetFileName(path)}");

    public void OpenTerminal(string folder) =>
        Log.Add($"terminal: {Path.GetFileName(folder)}");
}
