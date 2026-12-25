// The text editor: the app text files are edited in, chosen in Settings from those installed,
// or any app at all. Open in Editor, on text files, opens them in it, and Find Results opens a
// file in it at the line. With none chosen and none Lode knows installed, a file opens in the
// app macOS has for it, as Open opens it.

sealed partial class Browser
{
    /// <summary>
    /// The editors of the Mac. Replaced in tests, which describe the machine.
    /// </summary>
    internal MacEditors Editors { get; set; } = new();

    // Ids of the menu's items that are editors, counted from here, and of Other…
    const int editorBase = 4300;
    const int editorOther = 4299;

    // Text is what is edited: a file whose name says it is.
    static bool IsText(FileEntry entry) =>
        !entry.IsDirectory &&
        TextFiles.HasTextExtension(entry.Name);

    // Open in Editor is for text files alone: every one picked is one.
    static bool AllText(List<FileEntry> picked) =>
        picked.Count > 0 &&
        picked.All(IsText);

    void EditPicked(List<FileEntry> picked)
    {
        if (!AllText(picked))
        {
            return;
        }

        var paths = picked
            .Select(_ => _.FullPath)
            .ToList();

        // Those of a zip from copies extracted, as they are opened.
        if (picked.Any(_ => _.InArchive))
        {
            FromZip(paths, Edit);
            return;
        }

        Edit(paths);
    }

    void Edit(IReadOnlyList<string> paths)
    {
        if (Editors.Chosen(settings) is { } editor)
        {
            head.OpenWith(editor.Path, paths);
            return;
        }

        foreach (var path in paths)
        {
            head.Open(path);
        }
    }

    /// <summary>
    /// Opens a file in the editor with the cursor at a line and column, as the editor is told
    /// to: in one that can't be told, the file alone.
    /// </summary>
    void EditAt(string path, int line, int column)
    {
        if (Editors.Chosen(settings) is not { } editor)
        {
            head.Open(path);
            return;
        }

        if (Editors.AtLine(editor.Path, path, line, column) is var (program, arguments))
        {
            head.Run(program, arguments);
            return;
        }

        head.OpenWith(editor.Path, [path]);
    }

    string EditorText()
    {
        if (Editors.Chosen(settings) is { } editor)
        {
            return editor.Name;
        }

        return "As macOS opens each";
    }

    // The editors installed, the one in use ticked, and Other… for any app at all.
    void ChooseEditor(InputEvent input)
    {
        var editors = Editors.Find();
        var chosen = Editors.Chosen(settings);

        // One picked in the panel, that is none of those found, is listed with them.
        if (chosen != null &&
            editors.All(_ => _.Path != chosen.Path))
        {
            editors.Add(chosen);
        }

        var items = editors
            .Select((editor, index) => new MenuEntry(editorBase + index, editor.Name, Checked: editor.Path == chosen?.Path))
            .ToList();
        if (items.Count > 0)
        {
            items.Add(MenuEntry.Line());
        }

        items.Add(new(editorOther, "Other…"));
        var picked = head.Menu(items, input.X, input.Y);
        if (picked == editorOther)
        {
            if (head.ChooseApp("Pick the app to edit text files in.") is {Length: > 0} app)
            {
                settings.TextEditor = app;
            }

            return;
        }

        if (picked >= editorBase &&
            picked - editorBase < editors.Count)
        {
            settings.TextEditor = editors[picked - editorBase].Path;
        }
    }
}
