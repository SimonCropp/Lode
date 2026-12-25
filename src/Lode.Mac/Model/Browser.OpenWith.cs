// Open With, in the rows' menu: the apps macOS says can open the file picked, the one that
// opens it by default first, and Other… for any app at all. What is picked is opened in the one
// chosen, this once: which app is the default stays Finder's to set, in Get Info.

sealed partial class Browser
{
    // Ids of the menu's items that are apps, counted from here, and of Other…
    const int openWithBase = 4100;
    const int openWithOther = 4099;

    // No more than this many apps listed: an image can be opened by dozens.
    const int openWithMost = 12;

    /// <summary>
    /// Adds Open With and the apps under it for the files picked, and gives the apps back, in
    /// the order listed, for the one chosen to be looked up in. Nothing for a folder, which is
    /// gone into, or for an app, which is run.
    /// </summary>
    List<string> AddOpenWithMenu(List<MenuEntry> items, List<FileEntry> picked)
    {
        if (picked.Count == 0 ||
            picked.Any(_ => _.IsDirectory))
        {
            return [];
        }

        var apps = head.AppsFor(picked[0].FullPath)
            .Take(openWithMost)
            .ToList();
        var parent = items.Count;
        items.Add(new(0, "Open With"));
        for (var index = 0; index < apps.Count; index++)
        {
            var title = AppName(apps[index]);
            if (index == 0)
            {
                title += " (default)";
            }

            items.Add(new(openWithBase + index, title, parent));
        }

        if (apps.Count > 0)
        {
            items.Add(MenuEntry.Line(parent));
        }

        items.Add(new(openWithOther, "Other…", parent));
        return apps;
    }

    /// <summary>
    /// What an app is called: its bundle's name, without the .app.
    /// </summary>
    internal static string AppName(string app)
    {
        var name = BrowserTab.NameOf(app);
        if (IsBundle(name))
        {
            return name[..^4];
        }

        return name;
    }

    void OpenWith(string app, List<FileEntry> picked) =>
        head.OpenWith(
            app,
            picked
                .Select(_ => _.FullPath)
                .ToList());

    void OpenWithOther(List<FileEntry> picked)
    {
        if (picked.Count == 0)
        {
            return;
        }

        var what = picked.Count == 1 ? $"“{picked[0].Name}”" : $"{picked.Count:N0} items";
        if (head.ChooseApp($"Pick the app to open {what} with.") is {Length: > 0} app)
        {
            OpenWith(app, picked);
        }
    }
}
