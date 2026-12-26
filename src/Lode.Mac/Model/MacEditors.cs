/// <summary>
/// The text editors installed on a Mac, and how each is asked to open a file at a line. An
/// editor is found as its app in an Applications folder, by its bundle's name, and is told a
/// line through the command line tool its bundle has. One without the tool, or one Lode doesn't
/// know, is handed the file alone.
/// </summary>
/// <param name="folders">
/// The folders apps are looked for in. Passed in so tests can describe the machine.
/// </param>
/// <param name="exists">
/// Whether there is an app, or a tool of one, at a path.
/// </param>
sealed class MacEditors(IReadOnlyList<string> folders, Func<string, bool> exists)
{
    public sealed record Editor(string Name, string Path);

    // How an editor's tool is told the line: VS Code and those made from it take
    // -g file:line:column, Zed and Sublime Text file:line:column, BBEdit +line, and TextMate
    // and Xcode -l line.
    enum Line
    {
        Goto,
        Colon,
        Plus,
        Flag
    }

    // An editor's app, by its bundle's name, and where its tool is: in the bundle, or, a path
    // from the root, wherever macOS has it.
    sealed record Definition(string Name, string Bundle, string[] Tools, Line Line);

    static Definition[] definitions =
    [
        new("Visual Studio Code", "Visual Studio Code.app", ["Contents/Resources/app/bin/code"], Line.Goto),
        new("Visual Studio Code (Insiders)", "Visual Studio Code - Insiders.app", ["Contents/Resources/app/bin/code"], Line.Goto),
        new("VSCodium", "VSCodium.app", ["Contents/Resources/app/bin/codium"], Line.Goto),
        new("Cursor", "Cursor.app", ["Contents/Resources/app/bin/cursor", "Contents/Resources/app/bin/code"], Line.Goto),
        new("Windsurf", "Windsurf.app", ["Contents/Resources/app/bin/windsurf"], Line.Goto),
        new("Zed", "Zed.app", ["Contents/MacOS/cli"], Line.Colon),
        new("Sublime Text", "Sublime Text.app", ["Contents/SharedSupport/bin/subl"], Line.Colon),
        new("BBEdit", "BBEdit.app", ["Contents/Helpers/bbedit_tool"], Line.Plus),
        new("TextMate", "TextMate.app", ["Contents/MacOS/mate", "Contents/Resources/mate"], Line.Flag),
        new("Xcode", "Xcode.app", ["/usr/bin/xed"], Line.Flag)
    ];

    /// <summary>
    /// The editors of this Mac: those in Applications, and in the Applications of the home
    /// folder.
    /// </summary>
    public MacEditors() :
        this(
            ["/Applications", $"{Locations.Home}/Applications"],
            static path => Directory.Exists(path) || File.Exists(path))
    {
    }

    /// <summary>
    /// Whether an app is still where it was picked.
    /// </summary>
    public bool Exists(string app) =>
        exists(app);

    /// <summary>
    /// Where an app is, by its bundle's name, or null where it isn't installed.
    /// </summary>
    public string? PathOf(string bundle) =>
        folders
            .Select(_ => $"{_}/{bundle}")
            .FirstOrDefault(exists);

    /// <summary>
    /// The editors installed, in the order listed above.
    /// </summary>
    public List<Editor> Find()
    {
        var found = new List<Editor>();
        foreach (var definition in definitions)
        {
            foreach (var folder in folders)
            {
                var path = $"{folder}/{definition.Bundle}";
                if (exists(path))
                {
                    found.Add(new(definition.Name, path));
                    break;
                }
            }
        }

        return found;
    }

    /// <summary>
    /// The editor to use: the one chosen in Settings while it is still there, otherwise the
    /// first one installed. Null with neither, when a file is opened as macOS opens it.
    /// </summary>
    public Editor? Chosen(Settings settings)
    {
        var found = Find();
        if (settings.TextEditor is { } chosen)
        {
            foreach (var editor in found)
            {
                if (editor.Path == chosen)
                {
                    return editor;
                }
            }

            // Any app at all, picked in the panel.
            if (exists(chosen))
            {
                return new(Browser.AppName(chosen), chosen);
            }
        }

        return found.FirstOrDefault();
    }

    /// <summary>
    /// What is run to open a file in an editor with the cursor at a line and column: the
    /// editor's own tool, told as it takes them. Null for an editor with no tool Lode knows,
    /// which is handed the file alone.
    /// </summary>
    public (string Program, IReadOnlyList<string> Arguments)? AtLine(string editor, string path, int line, int column)
    {
        var bundle = Path.GetFileName(Path.TrimEndingDirectorySeparator(editor));
        foreach (var definition in definitions)
        {
            if (!definition.Bundle.Equals(bundle, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var tool in definition.Tools)
            {
                var program = tool;
                if (!tool.StartsWith('/'))
                {
                    program = $"{editor}/{tool}";
                }

                if (exists(program))
                {
                    return (program, Arguments(definition.Line, path, line, column));
                }
            }
        }

        return null;
    }

    static IReadOnlyList<string> Arguments(Line told, string path, int line, int column) =>
        told switch
        {
            Line.Goto => ["-g", $"{path}:{line}:{column}"],
            Line.Colon => [$"{path}:{line}:{column}"],
            Line.Plus => [$"+{line}", path],
            _ => ["-l", $"{line}", path]
        };
}
