// The rows' columns: which are shown, how each folder is sorted, and the menus that say.

sealed partial class Browser
{
    // A column as the settings know it, by the key the Windows head keeps for the same column,
    // and how wide it is drawn. The name takes what the others leave.
    sealed record ColumnKind(SortColumn Kind, string Key, string Title, float Width);

    // In the order drawn.
    static readonly ColumnKind[] columnKinds =
    [
        new(SortColumn.Name, "Name", "Name", 0),
        new(SortColumn.Git, "Git", "Git", 260),
        new(SortColumn.Tag, "Tag", "Tag", 120),
        new(SortColumn.Version, "Version", "Version", 100),
        new(SortColumn.Folder, "Folder", "Folder", 220),
        new(SortColumn.Modified, "Date", "Date Modified", 150),
        new(SortColumn.Age, "Age", "Age", 90),
        new(SortColumn.Kind, "Type", "Kind", 120),
        new(SortColumn.Size, "Size", "Size", 100)
    ];

    // The columns that go, in this order, where the name would be left too little to read:
    // beside a git pane, say.
    static readonly SortColumn[] dropped = [SortColumn.Kind, SortColumn.Age, SortColumn.Version, SortColumn.Tag, SortColumn.Size, SortColumn.Modified];

    // Menu ids past every command's, for the columns of Sort By.
    const int sortBase = 5000;

    static ColumnKind KindOf(SortColumn column) =>
        columnKinds.First(_ => _.Kind == column);

    /// <summary>
    /// How a tab's folder is sorted: as it was last sorted, which the settings keep for each
    /// folder, or by name from the top.
    /// </summary>
    (SortColumn Column, bool Ascending) SortOf(BrowserTab tab)
    {
        if (settings.SortOf(tab.Folder) is { } sort &&
            columnKinds.FirstOrDefault(_ => _.Key == sort.Column) is { } kind)
        {
            return (kind.Kind, sort.Ascending);
        }

        return (SortColumn.Name, true);
    }

    public SortColumn SortedBy => SortOf(Tab).Column;

    public bool Ascending => SortOf(Tab).Ascending;

    void SortBy(SortColumn column)
    {
        var tab = Tab;
        var (sorted, ascending) = SortOf(tab);

        // The column already sorted by turns round. A new one starts as it reads best: names,
        // kinds and git from the top, ages with the youngest first, and dates and sizes with
        // the newest and biggest first.
        if (sorted == column)
        {
            ascending = !ascending;
        }
        else
        {
            ascending = column is not (SortColumn.Modified or SortColumn.Size);
        }

        settings.SetSort(tab.Folder, KindOf(column).Key, ascending);

        // The sort is the folder's, so every tab showing it is sorted by it.
        foreach (var each in Tabs.Where(_ => Locations.Same(_.Folder, tab.Folder)))
        {
            Arrange(each);
        }
    }

    bool IsHidden(ColumnKind kind) =>
        settings.HiddenColumns.Contains(kind.Key, StringComparer.OrdinalIgnoreCase);

    // Whether a column is one a tab can show at all: Git only where git has something to say of
    // the folder, and Folder only for what the search box found, which is from many. Tag and
    // Version are for a folder listing repositories, one of which has a tag, or a version: in
    // a repository the files and folders have none of their own, nor has what a search finds
    // inside the repositories.
    static bool Applies(BrowserTab tab, SortColumn column) =>
        column switch
        {
            SortColumn.Git => tab.Git.Cells != GitCells.None,
            SortColumn.Tag => tab.Git.Tagged && tab.Filter.Length == 0,
            SortColumn.Version => tab.Git.Versioned && tab.Filter.Length == 0,
            SortColumn.Folder => tab.Filter.Length > 0,
            _ => true
        };

    // Whether a column is ticked: Age is hidden until it is, the rest shown until hidden.
    bool IsTicked(ColumnKind kind)
    {
        if (kind.Kind == SortColumn.Age)
        {
            return settings.AgeColumn;
        }

        return !IsHidden(kind);
    }

    // One not ticked still shows for as long as the folder is sorted by it, so what the rows
    // are in order of can be seen.
    bool Shows(BrowserTab tab, ColumnKind kind) =>
        kind.Kind == SortColumn.Name ||
        Applies(tab, kind.Kind) &&
        (kind.Kind == SortColumn.Folder ||
         IsTicked(kind) ||
         SortOf(tab).Column == kind.Kind);

    /// <summary>
    /// The columns, across <paramref name="width"/>: the name takes what the others leave. Where
    /// that would be too little to read, beside a git pane say, the kind goes, then the age,
    /// the size and the date.
    /// </summary>
    List<Column> Columns(BrowserTab tab, float left, float width)
    {
        const float least = 140;
        var shown = columnKinds
            .Where(_ => _.Kind != SortColumn.Name && Shows(tab, _))
            .Select(_ => (Kind: _, Width: WidthOf(_, width)))
            .ToList();
        foreach (var column in dropped)
        {
            if (width - shown.Sum(_ => _.Width) >= least)
            {
                break;
            }

            shown.RemoveAll(_ => _.Kind.Kind == column);
        }

        var name = Math.Max(least, width - shown.Sum(_ => _.Width));
        var columns = new List<Column>
        {
            new(SortColumn.Name, "Name", left, name)
        };
        var x = left + name;
        foreach (var (kind, wide) in shown)
        {
            columns.Add(new(kind.Kind, kind.Title, x, wide));
            x += wide;
        }

        return columns;
    }

    // Git and Folder are no wider than a share of the room, so a narrow window keeps its names.
    static float WidthOf(ColumnKind kind, float width) =>
        kind.Kind switch
        {
            SortColumn.Git => Math.Min(kind.Width, width * 0.3f),
            SortColumn.Folder => Math.Min(kind.Width, width * 0.25f),
            _ => kind.Width
        };

    // A header's menu: the columns there are to show, each ticked while it is, for every tab.
    void HeaderMenu(InputEvent input)
    {
        var tab = Tab;
        var kinds = columnKinds
            .Where(_ => _.Kind is not (SortColumn.Name or SortColumn.Folder) && Applies(tab, _.Kind))
            .ToList();
        var items = kinds
            .Select((kind, index) => new MenuEntry(index + 1, kind.Title, Checked: IsTicked(kind)))
            .ToList();
        var chosen = head.Menu(items, input.X, input.Y);
        if (chosen < 1 ||
            chosen > kinds.Count)
        {
            return;
        }

        var picked = kinds[chosen - 1];
        if (picked.Kind == SortColumn.Age)
        {
            settings.AgeColumn = !settings.AgeColumn;
            return;
        }

        if (settings.HiddenColumns.RemoveAll(_ => string.Equals(_, picked.Key, StringComparison.OrdinalIgnoreCase)) == 0)
        {
            settings.HiddenColumns.Add(picked.Key);
        }
    }

    // Sort By, for the menu over the rows: every column the tab can show, a hidden one too,
    // with the one sorted by ticked.
    void AddSortMenu(List<MenuEntry> items, BrowserTab tab)
    {
        var (sorted, _) = SortOf(tab);
        var parent = items.Count;
        items.Add(new(0, "Sort By"));
        foreach (var kind in columnKinds.Where(_ => Applies(tab, _.Kind)))
        {
            items.Add(new(sortBase + (int) kind.Kind, kind.Title, parent, Checked: kind.Kind == sorted));
        }
    }

    // What a row says in a column.
    string Cell(BrowserTab tab, FileEntry entry, SortColumn column) =>
        column switch
        {
            SortColumn.Git => tab.Git.Cells.Text(entry),
            SortColumn.Tag => tab.Git.Cells.Tag(entry),
            SortColumn.Version => tab.Git.Cells.Version(entry),
            SortColumn.Folder => FolderCell(tab, entry),
            SortColumn.Modified => ModifiedCell(entry),
            SortColumn.Age => AgeCell(entry),
            SortColumn.Kind => FolderListing.Kind(entry),
            SortColumn.Size => SizeCell(entry),
            _ => FolderListing.NameOf(entry)
        };

    // Where what was found is, from the folder searched: nothing for one in the folder itself.
    static string FolderCell(BrowserTab tab, FileEntry entry)
    {
        var relative = Path.GetRelativePath(tab.Folder, entry.Folder);
        if (relative == ".")
        {
            return "";
        }

        return relative;
    }

    static string ModifiedCell(FileEntry entry)
    {
        if (entry.Modified == default)
        {
            return "";
        }

        return Formatting.Modified(entry.Modified);
    }

    string AgeCell(FileEntry entry)
    {
        if (entry.Modified == default)
        {
            return "";
        }

        return Formatting.Age(entry.Modified, now().ToLocalTime());
    }

    static string SizeCell(FileEntry entry)
    {
        if (entry.IsDirectory)
        {
            return "";
        }

        return Formatting.Size(entry.Size);
    }
}
