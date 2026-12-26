// The sidebar: the places, the folders pinned and those lately gone to, and under each the
// folders in it, a level at a time, opened down to the folder the tab shows.

sealed partial class Browser
{
    const int treeScroller = 7;
    const float treeIndent = 14;
    const float headingHeight = 26;
    const float narrowestTree = 140;
    const float defaultTree = 190;
    const int mostRecent = 8;
    const string pinnedSection = "Pinned";
    const string recentSection = "Recent";

    /// <summary>
    /// A folder in the sidebar: one of the places, or a folder under one. Its folders are read
    /// when it is first opened, and are null until then.
    /// </summary>
    sealed class TreeNode(string path, string name, string symbol, int depth)
    {
        public string Path => path;

        public string Name => name;

        public string Symbol => symbol;

        public int Depth => depth;

        public bool Expanded { get; set; }

        public List<TreeNode>? Children { get; set; }

        public bool Reading { get; set; }
    }

    // A line of the sidebar: a section's heading, or a folder in one.
    readonly record struct TreeRow(string Section, TreeNode? Node);

    // The folders at the top of each section, kept by section and path, so one stays open as
    // it was while others are pinned, unpinned or gone to around it.
    Dictionary<(string Section, string Path), TreeNode> treeRoots = [];

    float treeScroll;

    // The folder the tree was last opened down to, and the one it has yet to be: its folders
    // are read off the main thread, a level at a time, so it gets there over several drawings.
    string? followed;
    string? following;

    // The folder to scroll to, once the tree has opened down to it.
    TreeNode? reveal;

    bool resizingTree;

    // How wide the sidebar is: as it was dragged to, or as it starts, and never more than half
    // the window.
    float ListLeft
    {
        get
        {
            if (settings.TreeWidth <= 0)
            {
                return defaultTree;
            }

            return Math.Clamp(settings.TreeWidth, narrowestTree, Math.Max(narrowestTree, Size.Width / 2));
        }
    }

    internal RectangleF SidebarBounds =>
        new(0, Top, ListLeft, Math.Max(0, Size.Height - Top - statusHeight));

    TreeNode Root(string section, string path, string name, string symbol)
    {
        if (!treeRoots.TryGetValue((section, path), out var node))
        {
            node = new(path, name, symbol, 0);
            treeRoots[(section, path)] = node;
        }

        return node;
    }

    // The sections, in the order shown: the places as they come, with what is pinned, then
    // what was lately gone to, after the first of them.
    List<(string Name, List<TreeNode> Roots)> Sections()
    {
        var sections = new List<(string Name, List<TreeNode> Roots)>();
        foreach (var place in places)
        {
            if (place.IsHeading)
            {
                sections.Add((place.Name, []));
                continue;
            }

            if (sections.Count == 0)
            {
                sections.Add(("", []));
            }

            sections[^1].Roots.Add(Root(sections[^1].Name, place.Path, place.Name, place.Symbol));
        }

        var at = Math.Min(1, sections.Count);
        if (settings.PinnedFolders.Count > 0)
        {
            var pinned = settings.PinnedFolders
                .Select(_ => Root(pinnedSection, _, BrowserTab.NameOf(_), "pin"))
                .ToList();
            sections.Insert(at, (pinnedSection, pinned));
            at++;
        }

        if (settings is {ShowRecent: true, RecentFolders.Count: > 0})
        {
            var recent = settings.RecentFolders
                .Select(_ => Root(recentSection, _, BrowserTab.NameOf(_), "clock"))
                .ToList();
            sections.Insert(at, (recentSection, recent));
        }

        return sections;
    }

    bool IsCollapsed(string section) =>
        settings.CollapsedSections.Contains(section);

    List<TreeRow> TreeRows()
    {
        var rows = new List<TreeRow>();
        foreach (var (name, roots) in Sections())
        {
            if (name.Length > 0)
            {
                rows.Add(new(name, null));
            }

            if (IsCollapsed(name))
            {
                continue;
            }

            foreach (var root in roots)
            {
                Add(root);
            }

            void Add(TreeNode node)
            {
                rows.Add(new(name, node));
                if (node is {Expanded: true, Children: { } children})
                {
                    foreach (var child in children)
                    {
                        Add(child);
                    }
                }
            }
        }

        return rows;
    }

    static float HeightOf(TreeRow row)
    {
        if (row.Node == null)
        {
            return headingHeight;
        }

        return rowHeight;
    }

    // Every folder the tree has made, shown or not.
    IEnumerable<TreeNode> TreeNodes()
    {
        var pending = new Stack<TreeNode>(treeRoots.Values);
        while (pending.Count > 0)
        {
            var node = pending.Pop();
            yield return node;
            if (node.Children is { } children)
            {
                foreach (var child in children)
                {
                    pending.Push(child);
                }
            }
        }
    }

    // Whether a folder is another, or somewhere under it.
    static bool IsWithin(string folder, string above)
    {
        if (Locations.Same(folder, above))
        {
            return true;
        }

        var start = above;
        if (!Path.EndsInDirectorySeparator(start))
        {
            start += Path.DirectorySeparatorChar;
        }

        return folder.StartsWith(start, StringComparison.OrdinalIgnoreCase);
    }

    // A folder's folders, by name: not the hidden ones unless they are shown, nor apps, which
    // to the file system are folders. None where it can't be read.
    static List<string> Subfolders(string folder, bool hidden)
    {
        try
        {
            return new DirectoryInfo(folder)
                .EnumerateDirectories()
                .Where(_ => (hidden || (_.Attributes & FileAttributes.Hidden) == 0) && !IsBundle(_.Name))
                .Select(_ => _.FullName)
                .Order(Comparer<string>.Create(NaturalOrder.Compare))
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or SecurityException)
        {
            return [];
        }
    }

    void ReadChildren(TreeNode node)
    {
        if (node.Reading)
        {
            return;
        }

        node.Reading = true;
        var path = node.Path;
        var hidden = settings.ShowHidden;
        work.Run(
            () => Subfolders(path, hidden),
            _ =>
            {
                SetChildren(node, _);
                Dirty = true;
            },
            () => node.Reading = false);
    }

    // Those it had stay as they were, open or not, where they are still there.
    static void SetChildren(TreeNode node, List<string> folders)
    {
        var had = node.Children ?? [];
        node.Children = folders
            .Select(folder => had.FirstOrDefault(_ => _.Path == folder) ?? new TreeNode(folder, BrowserTab.NameOf(folder), "folder", node.Depth + 1))
            .ToList();
    }

    // A folder read for its rows is as read for the tree: what it has there is kept up with
    // what the rows show, with nothing read twice.
    void TreeListed(string folder, List<FileEntry> entries)
    {
        List<string>? folders = null;
        foreach (var node in TreeNodes())
        {
            if (node.Children == null ||
                !Locations.Same(node.Path, folder))
            {
                continue;
            }

            folders ??= entries
                .Where(_ => _.IsDirectory && (settings.ShowHidden || !_.IsHidden) && !IsBundle(_.Name))
                .Select(_ => _.FullPath)
                .Order(Comparer<string>.Create(NaturalOrder.Compare))
                .ToList();
            SetChildren(node, folders);
        }
    }

    // Every folder open in the tree read again: Refresh, and the hidden ones shown or not.
    void RereadTree()
    {
        foreach (var node in TreeNodes().Where(_ => _.Children != null).ToList())
        {
            ReadChildren(node);
        }
    }

    // A folder gone to is among Recent, the latest first, unless it is in the sidebar anyway.
    void NoteRecent(string folder)
    {
        // Not a zip, or a folder in one: the sidebar's are folders on disk.
        if (Locations.Same(folder, home) ||
            Zip.IsArchivePath(folder) ||
            IsPinned(folder) ||
            places.Any(_ => !_.IsHeading && Locations.Same(_.Path, folder)))
        {
            return;
        }

        settings.RecentFolders.RemoveAll(_ => Locations.Same(_, folder));
        settings.RecentFolders.Insert(0, folder);
        if (settings.RecentFolders.Count > mostRecent)
        {
            settings.RecentFolders.RemoveRange(mostRecent, settings.RecentFolders.Count - mostRecent);
        }
    }

    // Opens the tree down to the folder the tab shows, under the place nearest above it, as
    // far as its folders have been read: the rest once they are in. What was lately gone to is
    // no such place: the folder shown is always the first of those.
    void Follow(BrowserTab tab)
    {
        if (tab.Found == null &&
            followed != tab.Folder)
        {
            followed = tab.Folder;
            following = tab.Folder;
        }

        if (following is not { } folder)
        {
            return;
        }

        if (!settings.ExpandToOpenFolder)
        {
            following = null;
            return;
        }

        TreeNode? nearest = null;
        foreach (var (name, roots) in Sections())
        {
            if (IsCollapsed(name) ||
                name == recentSection)
            {
                continue;
            }

            foreach (var root in roots)
            {
                if (IsWithin(folder, root.Path) &&
                    (nearest == null || root.Path.Length > nearest.Path.Length))
                {
                    nearest = root;
                }
            }
        }

        if (nearest == null)
        {
            following = null;
            return;
        }

        var node = nearest;
        while (!Locations.Same(node.Path, folder))
        {
            if (node.Children == null)
            {
                ReadChildren(node);
                if (node.Children == null)
                {
                    // Still being read: taken up again when the window is next drawn.
                    return;
                }
            }

            // Not there: hidden, with the hidden ones not shown, or gone since.
            if (node.Children.FirstOrDefault(_ => IsWithin(folder, _.Path)) is not { } next)
            {
                break;
            }

            node.Expanded = true;
            node = next;
        }

        following = null;
        reveal = node;
    }

    void DrawSidebar(Canvas canvas, BrowserTab tab)
    {
        var palette = Palette;
        var bounds = SidebarBounds;
        var width = bounds.Width;
        canvas.Fill(bounds, palette.Chrome);
        canvas.Fill(new(width - 1, bounds.Y, 1, bounds.Height), palette.Edge);

        // Dragged, the edge makes the sidebar wider or narrower. Over whatever else is there.
        hits.Insert(0, new(new(width - 3, bounds.Y, 6, bounds.Height), HitKind.SidebarEdge));

        Follow(tab);
        var rows = TreeRows();
        var total = rows.Sum(HeightOf) + 12;
        if (reveal is { } shown)
        {
            reveal = null;
            var top = 6f;
            foreach (var row in rows)
            {
                if (row.Node == shown)
                {
                    if (top < treeScroll)
                    {
                        treeScroll = top;
                    }
                    else if (top + rowHeight > treeScroll + bounds.Height)
                    {
                        treeScroll = top + rowHeight - bounds.Height + 6;
                    }

                    break;
                }

                top += HeightOf(row);
            }
        }

        treeScroll = Math.Clamp(treeScroll, 0, Math.Max(0, total - bounds.Height));
        var scroller = 0f;
        if (total > bounds.Height)
        {
            scroller = head.ScrollerWidth;
        }

        // The folder the tab shows is lit once: where the tree has it, and under Recent only
        // where nothing else has it.
        TreeNode? current = null;
        if (tab.Found == null)
        {
            foreach (var row in rows)
            {
                if (row.Node is not { } node ||
                    node.Path != tab.Folder)
                {
                    continue;
                }

                if (row.Section != recentSection)
                {
                    current = node;
                    break;
                }

                current ??= node;
            }
        }

        var y = bounds.Y + 6 - treeScroll;
        foreach (var row in rows)
        {
            var height = HeightOf(row);
            if (y + height > bounds.Y &&
                y < bounds.Bottom)
            {
                if (row.Node is { } node)
                {
                    DrawNode(canvas, row, node, new(6, y, width - 13 - scroller, rowHeight), node == current);
                }
                else
                {
                    DrawHeading(canvas, row.Section, new(6, y, width - 13 - scroller, headingHeight));
                }
            }

            y += height;
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                treeScroller,
                new(width - 1 - scroller, bounds.Y, scroller, bounds.Height),
                (int) treeScroll,
                (int) bounds.Height,
                (int) total));
        }
    }

    // A section's heading: a click folds its folders away, or brings them back.
    void DrawHeading(Canvas canvas, string section, RectangleF row)
    {
        var palette = Palette;
        var collapsed = IsCollapsed(section);
        canvas.Text(new(14, row.Y + 4, row.Width - 30, 20), section, palette.Dim, FontRole.Small);
        if (collapsed ||
            Hovered(row))
        {
            var symbol = "chevron.down";
            if (collapsed)
            {
                symbol = "chevron.forward";
            }

            canvas.Symbol(new(row.Right - 16, row.Y + 9, 9, 9), symbol, palette.Dim);
        }

        hits.Add(new(row, HitKind.TreeHeading, Path: section));
    }

    void DrawNode(Canvas canvas, TreeRow row, TreeNode node, RectangleF bounds, bool current)
    {
        var palette = Palette;
        if (current)
        {
            canvas.Fill(bounds, palette.Current, 5);
        }
        else if (Hovered(bounds))
        {
            canvas.Fill(bounds, palette.Hover, 5);
        }

        // Nothing to open where it has been read and has no folders.
        var left = bounds.X + node.Depth * treeIndent;
        if (node.Children is not {Count: 0})
        {
            var toggle = new RectangleF(left, bounds.Y + 4, 16, 16);
            var symbol = "chevron.forward";
            if (node.Expanded)
            {
                symbol = "chevron.down";
            }

            canvas.Symbol(RectangleF.Inflate(toggle, -4, -4), symbol, palette.Dim);
            hits.Add(new(toggle, HitKind.TreeToggle, Item: node));
        }

        canvas.Symbol(new(left + 18, bounds.Y + 4, 16, 16), node.Symbol, palette.Accent);
        canvas.Text(new(left + 40, bounds.Y, bounds.Right - left - 44, rowHeight), node.Name, palette.Text);
        canvas.Tip(bounds, node.Path);
        hits.Add(new(bounds, HitKind.Place, Path: node.Path, Item: row));
    }

    void ToggleNode(TreeNode node)
    {
        node.Expanded = !node.Expanded;
        if (node is {Expanded: true, Children: null})
        {
            ReadChildren(node);
        }
    }

    void ToggleSection(string section)
    {
        if (!settings.CollapsedSections.Remove(section))
        {
            settings.CollapsedSections.Add(section);
        }

        settings.Save();
    }

    void ResizeTree(float x)
    {
        settings.TreeWidth = (int) Math.Clamp(x, narrowestTree, Math.Max(narrowestTree, Size.Width / 2));
        foreach (var tab in Tabs)
        {
            ClampScroll(tab);
        }
    }

    // A folder clicked in the sidebar or the address bar: gone to, or, with Command, in a tab
    // behind the one shown, as a link is in a browser, and with Shift in a window of its own.
    void ClickFolder(string folder, InputEvent input)
    {
        if (input.Modifiers.HasFlag(InputModifiers.Command))
        {
            AddTab(folder);
            return;
        }

        if (input.Modifiers.HasFlag(InputModifiers.Shift) &&
            Windows != null)
        {
            Windows.New(this, folder);
            return;
        }

        Navigate(folder);
    }

    // The menu of a folder of the sidebar or of the address bar: it in a tab or a window of its
    // own, in Finder or the Terminal, and pinned or not.
    void FolderMenu(Hit hit, InputEvent input)
    {
        var folder = hit.Path;
        var recent = hit.Item is TreeRow {Section: recentSection, Node.Depth: 0};

        // A zip, or a folder in one, is a folder to nothing but Lode.
        var inZip = Zip.IsArchivePath(folder);
        var items = new List<MenuEntry>
        {
            new(1, "Open in New Tab"),
            new(7, "Open in New Window", Disabled: Windows == null),
            MenuEntry.Line(),
            new(2, "Reveal in Finder", Disabled: inZip),
            new(3, "Open in Terminal", Disabled: inZip),
            new(4, "Copy Path"),
            MenuEntry.Line(),
            new(5, PinTitle(IsPinned(folder)), Disabled: inZip)
        };
        if (recent)
        {
            items.Add(new(6, "Remove from Recent"));
        }

        switch (head.Menu(items, input.X, input.Y))
        {
            case 1:
                Show(AddTab(folder));
                break;
            case 7:
                Windows?.New(this, folder);
                break;
            case 2:
                head.Reveal(folder);
                break;
            case 3:
                OpenTerminal(folder);
                break;
            case 4:
                head.CopyText(folder);
                break;
            case 5:
                TogglePin(folder);
                break;
            case 6:
                settings.RecentFolders.RemoveAll(_ => Locations.Same(_, folder));
                break;
        }
    }
}
