/// <summary>
/// What the git panes' file menus offer for a file that is on disk, as the file list's menu
/// offers it for a file: open, edit, run and Open with, its folder, copying it and its path, and
/// its properties, then Windows' own menu for it.
/// </summary>
static class DiskFileCommands
{
    /// <summary>
    /// The commands for <paramref name="path"/>, which exists. <paramref name="showInFolder"/>
    /// opens its folder with it selected; <paramref name="copyPath"/> puts its path, with those of
    /// any others selected with it, on the clipboard.
    /// </summary>
    public static List<QuickMenu.Command?> For(Control owner, Settings settings, string path, Action showInFolder, Action copyPath)
    {
        List<string> paths = [path];
        var commands = new List<QuickMenu.Command?>
        {
            LodeActions.Command("open", () => FileOperations.Open(owner, path))
        };
        if (PowerShellScripts.AreScripts(paths))
        {
            commands.Add(LodeActions.Command("run", () => PowerShellScripts.Run(paths)));
        }

        if (TextEditors.IsText(path))
        {
            commands.Add(LodeActions.Command("edit", () => TextEditors.Open(owner, settings, paths)));
        }

        if (OpenWith.Extension(paths) is { } extension)
        {
            commands.Add(LodeActions.Submenu("openWith", QuickMenu.Deferred(() => OpenWithCommands(owner, extension, path))));
        }

        commands.AddRange(
        [
            new("Show in folder", showInFolder)
            {
                Glyph = Icons.Folder
            },
            null,
            LodeActions.Command("copy", () => FileOperations.CopyToClipboard(paths, false)),
            new("Copy path", copyPath)
            {
                Glyph = Icons.CopyAsPath
            },
            LodeActions.Command("properties", () => ShellContextMenu.ShowProperties(Handle(owner), paths))
        ]);
        return commands;
    }

    /// <summary>
    /// Windows' own menu for <paramref name="path"/>, at <paramref name="location"/> on the
    /// screen, as the file list's "Windows Explorer menu" opens it. Not renamed in place, there
    /// being no name in the pane to edit.
    /// </summary>
    public static void ShowShellMenu(Control owner, string path, Point location)
    {
        using var menu = new ShellContextMenu();
        menu.ShowForItems(Handle(owner), [path], location, [], _ => false, canRename: false);
    }

    // The apps Windows recommends for the file, each with its icon, then its dialog for choosing
    // another.
    static List<QuickMenu.Command?> OpenWithCommands(Control owner, string extension, string path)
    {
        var commands = new List<QuickMenu.Command?>();
        foreach (var app in OpenWith.Find(extension))
        {
            commands.Add(
                new(app.Name, () => OpenWith.Open(owner, app, [path]))
                {
                    ShellIcon = app.Icon
                });
        }

        commands.Add(new("Choose another app", () => OpenWith.Choose(Handle(owner), path)));
        return commands;
    }

    static IntPtr Handle(Control owner) =>
        owner.FindForm()?.Handle ?? owner.Handle;
}
