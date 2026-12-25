// A zip gone into as a folder: double-clicked, it is shown as one, and so is each folder in it,
// without the zip being changed. Nothing is made, pasted, renamed or put in the Trash there, and
// no git command has anything to run on. What is opened or copied from it is extracted first,
// off the main thread, to a folder of Lode's own, and handed on from there. A tar, .tar, .tar.gz
// or .tgz, is gone into as a zip is.

sealed partial class Browser
{
    // How many extracts are under way, which the status line says.
    int extracting;

    /// <summary>
    /// Whether there is a folder at a path: one on disk, or a zip, or a folder in one.
    /// </summary>
    static bool IsFolder(string path)
    {
        if (Directory.Exists(path))
        {
            return true;
        }

        return Zip.Split(path) is { } inZip &&
               Zip.Find(inZip) == Zip.Kind.Folder;
    }

    // What is run in a zip: what goes somewhere, shows what is there another way, or opens or
    // copies what is picked. The rest change a folder, or are git's, and a zip is neither a
    // folder to them nor changed by Lode.
    static bool ForZip(int id) =>
        id is MenuEntry.Copy or MenuEntry.SelectAll or MenuEntry.Undo or MenuEntry.Redo ||
        (Command) id is
        Command.NewTab or
        Command.NewWindow or
        Command.CloseTab or
        Command.CloseWindow or
        Command.NextTab or
        Command.PreviousTab or
        Command.ReopenClosedTab or
        Command.DuplicateTab or
        Command.MoveTabLeft or
        Command.MoveTabRight or
        Command.MoveTabToNewWindow or
        Command.Options or
        Command.Palette or
        Command.Refresh or
        Command.ToggleHidden or
        Command.ViewAsIcons or
        Command.ViewAsList or
        Command.Search or
        Command.Open or
        Command.OpenInTab or
        Command.OpenInEditor or
        Command.Reveal or
        Command.CopyPath or
        Command.Back or
        Command.Forward or
        Command.Up or
        Command.Home or
        Command.GoTo or
        Command.Clone or
        Command.CheckForUpdates;

    // The path the renderer finds an item's icon by. What is in a zip is not on disk for it to
    // look at, so it goes by the name: a folder there is told from a file by a slash after it.
    static string IconPath(FileEntry entry)
    {
        if (entry is {InArchive: true, IsDirectory: true})
        {
            return $"{entry.FullPath}/";
        }

        return entry.FullPath;
    }

    // What Finder is asked to show for a tab: what is picked, or the folder. In a zip it is
    // the zip, which is all Finder has of what is in it.
    static string Revealed(BrowserTab tab, List<FileEntry> picked)
    {
        if (Zip.Split(tab.Folder) is { } inZip)
        {
            return inZip.Archive;
        }

        if (picked.Count == 0)
        {
            return tab.Folder;
        }

        return picked[0].FullPath;
    }

    /// <summary>
    /// Extracts items of a zip, a folder with all it holds, to a folder of Lode's own, off the
    /// main thread, and hands on where each is there. One that can't be extracted says why.
    /// </summary>
    void FromZip(IReadOnlyList<string> paths, Action<IReadOnlyList<string>> then)
    {
        extracting++;
        Read(
            () => Extracted(paths),
            read =>
            {
                extracting--;
                Dirty = true;
                var (extracted, problem) = read;
                if (problem != null)
                {
                    Tell("That couldn’t be taken out of the zip", problem);
                    return;
                }

                then(extracted);
            });
    }

    static (IReadOnlyList<string> Extracted, string? Problem) Extracted(IReadOnlyList<string> paths)
    {
        try
        {
            return (Zip.ExtractToTemp(paths), null);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException)
        {
            return ([], exception.Message);
        }
    }

    // Files of a zip are opened from copies extracted, so a change made to one stays out of the
    // zip. A zip in the zip is gone into where it was extracted to: in the tab, where one file
    // was opened and the tab is still where it was, and otherwise in a tab of its own.
    void OpenFromZip(BrowserTab tab, IReadOnlyList<FileEntry> entries)
    {
        var files = entries
            .Where(_ => _ is {InArchive: true, IsDirectory: false})
            .Select(_ => _.FullPath)
            .ToList();
        if (files.Count == 0)
        {
            return;
        }

        var folder = tab.Folder;
        FromZip(
            files,
            extracted =>
            {
                foreach (var path in extracted)
                {
                    if (!Zip.IsArchive(path))
                    {
                        head.Open(path);
                        continue;
                    }

                    if (extracted.Count == 1 &&
                        Tab == tab &&
                        tab.Folder == folder)
                    {
                        Navigate(path);
                        continue;
                    }

                    Show(AddTab(path));
                }
            });
    }

    // A zip's rows have the menu of what can be done there: nothing that changes it.
    static List<MenuEntry> ZipRowMenu(List<FileEntry> picked)
    {
        List<MenuEntry> items =
        [
            new((int) Command.Open, "Open")
        ];
        if (picked.Any(_ => _.IsDirectory))
        {
            items.Add(new((int) Command.OpenInTab, "Open in New Tab"));
        }

        items.Add(MenuEntry.Line());
        items.Add(new(MenuEntry.Copy, "Copy"));
        if (picked.Count == 1)
        {
            items.Add(new((int) Command.CopyPath, "Copy Path"));
        }
        else
        {
            items.Add(new((int) Command.CopyPath, "Copy Paths"));
        }

        return items;
    }

    List<MenuEntry> ZipListMenu(BrowserTab tab)
    {
        List<MenuEntry> items =
        [
            new((int) Command.Reveal, "Reveal the Zip in Finder"),
            new((int) Command.CopyPath, "Copy Path"),
            MenuEntry.Line(),
            new((int) Command.ToggleHidden, "Show Hidden Files", Checked: settings.ShowHidden),
            new((int) Command.Refresh, "Refresh"),
            MenuEntry.Line(),
            new((int) Command.ViewAsIcons, "as Icons", Checked: ShowsIcons(tab)),
            new((int) Command.ViewAsList, "as List", Checked: !ShowsIcons(tab)),
            MenuEntry.Line()
        ];
        AddSortMenu(items, tab);
        return items;
    }
}
