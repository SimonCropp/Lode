// The search box, at the toolbar's right, and what typing in it finds.

sealed partial class Browser
{
    const float searchWidth = 200;

    // The search box, at the toolbar's right, with a cross to empty it while it says anything.
    // Returns where it starts, which the path stops short of. Left out where the toolbar has no
    // room for it beside the path.
    float DrawSearch(Canvas canvas, BrowserTab tab, RectangleF bar, float left, float right)
    {
        if (right - left < searchWidth + 120)
        {
            return right;
        }

        var palette = Palette;
        var box = new RectangleF(right - 8 - searchWidth, bar.Y + 7, searchWidth, toolbarHeight - 14);
        if (tab.Filter.Length > 0)
        {
            var clear = new RectangleF(box.Right - 22, box.Y + 5, 16, 16);
            hits.Add(new(clear, HitKind.SearchClear, Tab: tab));
            // What is typed stops short of the cross, which a box over it would take the clicks of.
            DrawBox(canvas, box, Typing.Search, "Search", "magnifyingglass", 18);
            if (Hovered(clear))
            {
                canvas.Fill(clear, palette.Hover, 4);
            }

            canvas.Symbol(RectangleF.Inflate(clear, -4, -4), "xmark", palette.Dim);
            canvas.Tip(clear, "Clear the search");
        }
        else
        {
            DrawBox(canvas, box, Typing.Search, "Search", "magnifyingglass");
            canvas.Tip(box, "Search this folder and every folder beneath it (⌘F). Option-Return looks inside their files");
        }

        return box.X;
    }

    /// <summary>
    /// What the search box says of a tab: its rows become those whose names match, at once,
    /// and those that match in every folder beneath it once they are found, off the main
    /// thread. Typed again before that, the search starts again and the one running is let go.
    /// </summary>
    void SetFilter(BrowserTab tab, string text)
    {
        tab.Search?.Cancel();
        tab.Search = null;
        tab.Searched++;
        tab.Filter = text;
        tab.Beneath = [];
        tab.FoundMost = false;
        tab.Searching = false;
        tab.Scroll = 0;
        if (text.Length == 0)
        {
            Arrange(tab);
            return;
        }

        // In a zip the box filters what the folder shown lists: nothing beneath is on disk
        // to look through.
        if (tab.InZip)
        {
            Arrange(tab);
            return;
        }

        var asked = tab.Searched;
        var source = new CancelSource();
        var cancel = source.Token;
        var folder = tab.Folder;
        var hidden = settings.ShowHidden;
        var ignored = settings.SearchIgnored;
        tab.Search = source;
        tab.Searching = true;
        Arrange(tab);
        work.Run(
            () =>
            {
                try
                {
                    return NameSearch.Beneath(folder, text, hidden, ignored, top => GitCache.Searchable(top, () => GitScope.List(top, cancel)), cancel);
                }
                catch (OperationCanceledException)
                {
                    return null;
                }
            },
            found =>
            {
                if (tab.Searched != asked ||
                    found == null)
                {
                    return;
                }

                tab.Beneath = found.Entries;
                tab.FoundMost = found.Stopped;
                tab.Searching = false;
                Arrange(tab);
                Dirty = true;
            },
            static () =>
            {
            });
    }

    // What the status line says of a search in place of how many items the folder has.
    static string SearchStatus(BrowserTab tab)
    {
        var count = tab.Entries.Count;
        var text = $"{count:N0} found";
        if (tab.Searching)
        {
            return $"{text}, searching the folders beneath…";
        }

        if (tab.FoundMost)
        {
            return $"{text}, stopped at {NameSearch.Most:N0}";
        }

        return text;
    }

    // Goes to where something found is: its folder, with it picked, and the box emptied, as
    // the folder is then all there is to see of it.
    void ShowInFolder(FileEntry entry)
    {
        var tab = Tab;
        if (Locations.Same(entry.Folder, tab.Folder))
        {
            SetFilter(tab, "");
            Select(tab, entry.FullPath);
            return;
        }

        Navigate(entry.Folder, entry.FullPath);
    }
}
