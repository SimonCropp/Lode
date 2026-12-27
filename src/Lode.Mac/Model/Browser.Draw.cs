// How the window is laid out and drawn: the tabs along the top, under them the path and what git
// says of the folder, the places down the left, the folder's rows, and a line of status.
sealed partial class Browser
{
    const float tabsHeight = 34;
    const float toolbarHeight = 40;
    const float headerHeight = 24;
    const float rowHeight = 24;
    const float statusHeight = 24;
    const float button = 28;
    const int listScroller = 1;

    // What each part of the last canvas drawn was, which is what a click is looked up in. First
    // listed wins, so what is on top of something is added before it.
    List<Hit> hits = [];

    // A row is known by its file's path and the tab it was drawn in, and a tab by itself,
    // rather than by how far down or along each was. The folder can be read again, or a tab
    // closed, between the window being drawn and a click on it, and the click is for what was
    // drawn under it: whatever has since moved into its place is not what was clicked.
    // An action's line is known by the action, as a row is by its file: the log can gain one,
    // or lose one, between the window being drawn and a click on it.
    // A line of a picker, or of a pane, is known by the thing it is of, in Item.
    readonly record struct Hit(RectangleF Bounds, HitKind Kind, int Index = 0, string Path = "", BrowserTab? Tab = null, ActionLog.Entry? Action = null, object? Item = null);

    enum HitKind
    {
        None,
        Tab,
        CloseTab,
        NewTab,
        Back,
        Forward,
        Up,
        Crumb,
        Fetch,
        Pull,
        Push,
        Place,
        Header,
        Row,
        List,
        Action,
        ActionClose,
        ClearActions,
        Actions,
        Option,
        OptionsDone,
        OptionsPage,
        OptionsTab,
        PickRow,
        PickAccept,
        PickCancel,
        PickButton,
        PickPanel,
        PickOutside,
        Pane,
        PaneTab,
        PaneClose,
        PaneLine,
        PaneTick,
        PaneTickAll,
        PaneButton,
        PaneCommit,
        PaneFile,
        UpdateNotice,
        TreeToggle,
        TreeHeading,
        SidebarEdge,
        Box,
        SearchClear,
        FindStrip,
        FindClose,
        FindRun,
        FindReplace,
        FindToggle,
        FoundRow,
        FoundArea,
        FoundButton,
        DiffArea,
        DiffClose,
        DiffButton,
        DiffTick,
        DiffRow,
        DiffOptions,
        DiffExpandUp,
        DiffExpandDown,
        DiffFindButton
    }

    readonly record struct Column(SortColumn Kind, string Title, float X, float Width);

    static float Top => tabsHeight + toolbarHeight;

    // The rows' own area, under their header, between the sidebar and a git pane where one is
    // shown, down to Find in Files' strip or the Actions panel where there is one, or the
    // status line.
    RectangleF Body =>
        new(ListLeft, Top + HeaderHeight, Math.Max(0, Size.Width - ListLeft - PaneWidth), Math.Max(0, Size.Height - Top - HeaderHeight - statusHeight - BottomHeight));

    // How much the column headers take over the rows: nothing over icons, which have none.
    float HeaderHeight
    {
        get
        {
            if (ShowsIcons(Tab))
            {
                return 0;
            }

            return headerHeight;
        }
    }

    float RowsHeight(BrowserTab tab)
    {
        if (ShowsIcons(tab))
        {
            return GridOf(tab).Height;
        }

        return tab.Entries.Count * rowHeight;
    }

    void ClampScroll(BrowserTab tab) =>
        tab.Scroll = Math.Clamp(tab.Scroll, 0, Math.Max(0, RowsHeight(tab) - Body.Height));

    // Scrolls no further than brings the row at a path into view.
    void Reveal(BrowserTab tab, string path)
    {
        var index = tab.IndexOf(path);
        if (index < 0)
        {
            return;
        }

        var top = index * rowHeight;
        var height = rowHeight;
        if (ShowsIcons(tab))
        {
            // With the space round the icons, so the first line is brought to the very top,
            // and the last to the very end.
            top = CellTop(GridOf(tab), index) - gridEdge;
            height = cellHeight + gridEdge * 2;
        }

        if (top < tab.Scroll)
        {
            tab.Scroll = top;
        }
        else if (top + height > tab.Scroll + Body.Height)
        {
            tab.Scroll = top + height - Body.Height;
        }

        ClampScroll(tab);
    }

    // Nothing under a picker is lit for the pointer: the picker has it.
    bool Hovered(RectangleF bounds) =>
        !covered &&
        Pointer is { } pointer &&
        bounds.Contains(pointer);

    /// <summary>
    /// Whether the pointer at one place and at another is over the same of what was last drawn,
    /// when the window is drawn the same for both. That rests on everything lit for the pointer
    /// being lit over the whole of something a click is looked up in, and nowhere else: a row,
    /// a tab and its close, a button, a header, a folder of the path, a place.
    /// </summary>
    bool SameUnder(PointF? one, PointF? other)
    {
        foreach (var hit in hits)
        {
            if (Over(hit, one) != Over(hit, other))
            {
                return false;
            }
        }

        return true;

        static bool Over(Hit hit, PointF? pointer) =>
            pointer is { } point &&
            hit.Bounds.Contains(point);
    }

    Hit HitAt(float x, float y)
    {
        foreach (var hit in hits)
        {
            if (hit.Bounds.Contains(x, y))
            {
                return hit;
            }
        }

        return default;
    }

    /// <summary>
    /// The window as it stands, which is also what the next click is looked up in.
    /// </summary>
    public Canvas Draw()
    {
        Dirty = false;
        hits.Clear();
        var tab = Tab;
        ClampScroll(tab);
        var canvas = new Canvas
        {
            Size = Size,
            Background = Palette.Background,
            Dark = Dark,
            Title = tab.Title
        };
        // The rows first: one scrolled part way off the top is drawn over by the header, and one
        // part way off the bottom by the Actions panel or the status line, so nothing needs
        // clipping. The settings are drawn in their place while they are shown.
        covered = picker != null;
        listed.Clear();
        if (ShowingOptions)
        {
            DrawOptions(canvas);
        }
        else if (tab.Found is { } found)
        {
            // What Replace would make of a file found, in the results' place while it is shown.
            if (ShownDiff is { } preview &&
                DiffHome is var (folder, previewed))
            {
                DrawDiff(canvas, tab, folder, previewed, preview);
            }
            else
            {
                DrawFound(canvas, tab, found);
            }
        }
        else
        {
            // Nothing of the rows where a pane has all the room there is, nor while the diff of
            // a file picked in the pane is shown in their place.
            if (ShownDiff is { } diff &&
                DiffHome is var (diffRepo, diffPanes))
            {
                DrawDiff(canvas, tab, diffRepo, diffPanes, diff);
            }
            else if (Body.Width >= 1)
            {
                if (ShowsIcons(tab))
                {
                    DrawIcons(canvas, tab);
                }
                else
                {
                    DrawRows(canvas, tab);
                    DrawHeader(canvas, tab);
                }
            }

            // What a pane draws is the tab's it was drawn for, as the rows are.
            var before = hits.Count;
            DrawPane(canvas, tab);
            for (var index = before; index < hits.Count; index++)
            {
                hits[index] = hits[index] with
                {
                    Tab = tab
                };
            }
        }

        DrawFind(canvas);
        DrawActions(canvas);
        DrawSidebar(canvas, tab);
        DrawToolbar(canvas, tab);
        DrawTabs(canvas);
        DrawDrag(canvas);
        DrawStatus(canvas, tab);
        covered = false;

        // A picker over all of it, with the scrollbars of what is under it gone: they would
        // answer the pointer through it.
        if (picker is { } shown)
        {
            canvas.Scrollers.Clear();
            DrawPicker(canvas, shown);
        }

        DrawTabOff(canvas);
        EndFields();
        return canvas;
    }

    void DrawTabs(Canvas canvas)
    {
        var palette = Palette;
        canvas.Fill(new(0, 0, Size.Width, tabsHeight), palette.Chrome);
        canvas.Fill(new(0, tabsHeight - 1, Size.Width, 1), palette.Edge);

        var width = TabWidth;
        for (var index = 0; index < Tabs.Count; index++)
        {
            var tab = Tabs[index];
            var bounds = new RectangleF(index * width, 0, width, tabsHeight);
            var active = index == Active;
            var hovered = Hovered(bounds);
            if (active)
            {
                canvas.Fill(new(bounds.X + 3, 4, width - 6, tabsHeight - 4), palette.Background, 6);
                // Squares the lit tab's lower corners off, into the edge it sits on.
                canvas.Fill(new(bounds.X + 3, tabsHeight - 8, width - 6, 8), palette.Background);
            }
            else if (hovered)
            {
                canvas.Fill(new(bounds.X + 3, 4, width - 6, tabsHeight - 9), palette.Hover, 6);
            }

            // Closed by a cross that shows on the tab in front and on one the pointer is over,
            // unless it is the only one, whose close is the window's.
            var closable = Tabs.Count > 1 && (active || hovered);
            var close = new RectangleF(bounds.Right - 26, 10, 16, 16);
            if (closable)
            {
                if (Hovered(close))
                {
                    canvas.Fill(close, palette.Hover, 4);
                }

                canvas.Symbol(RectangleF.Inflate(close, -3, -3), "xmark", palette.Dim);
                hits.Add(new(close, HitKind.CloseTab, Tab: tab));
                canvas.Tip(close, "Close tab");
            }

            var text = new RectangleF(bounds.X + 14, 2, width - 14 - (closable ? 30 : 10), tabsHeight);
            canvas.Text(text, tab.Title, active ? palette.Text : palette.Dim);
            hits.Add(new(bounds, HitKind.Tab, Tab: tab));
            canvas.Tip(text, tab.Folder);
        }

        var add = new RectangleF(Tabs.Count * width + 4, 4, button, button - 2);
        Tool(canvas, add, "plus", HitKind.NewTab, "New tab", true);

        // Where a tab dragged over from another window would go, let go here.
        if (TabComing is { } coming)
        {
            var at = Math.Clamp(coming * width, 1, Size.Width - 1);
            canvas.Fill(new(at - 1, 5, 2, tabsHeight - 10), palette.Accent, 1);
        }
    }

    // A button of the toolbar's: a symbol, lit under the pointer, greyed where it would do nothing.
    void Tool(Canvas canvas, RectangleF bounds, string symbol, HitKind kind, string tip, bool enabled)
    {
        var palette = Palette;
        if (enabled && Hovered(bounds))
        {
            canvas.Fill(bounds, palette.Hover, 6);
        }

        canvas.Symbol(RectangleF.Inflate(bounds, -6, -6), symbol, enabled ? palette.Text : palette.Edge);
        canvas.Tip(bounds, tip);
        if (enabled)
        {
            hits.Add(new(bounds, kind, Tab: Tab));
        }
    }

    void DrawToolbar(Canvas canvas, BrowserTab tab)
    {
        var palette = Palette;
        var bar = new RectangleF(0, tabsHeight, Size.Width, toolbarHeight);
        canvas.Fill(bar, palette.Background);
        canvas.Fill(new(0, bar.Bottom - 1, Size.Width, 1), palette.Edge);

        // Over what Find in Files found there is no folder to go about in: the bar says what
        // was looked for.
        if (tab.Found is { } found)
        {
            DrawFoundBar(canvas, tab, found, bar);
            return;
        }

        var y = bar.Y + (toolbarHeight - button) / 2;
        Tool(canvas, new(8, y, button, button), "chevron.left", HitKind.Back, "Back", tab.Back.Count > 0);
        Tool(canvas, new(8 + button + 2, y, button, button), "chevron.right", HitKind.Forward, "Forward", tab.Forward.Count > 0);
        Tool(canvas, new(8 + (button + 2) * 2, y, button, button), "arrow.up", HitKind.Up, "Enclosing folder", Path.GetDirectoryName(tab.Folder) is { Length: > 0 });

        var left = 8 + (button + 2) * 3 + 8;
        var right = DrawGit(canvas, tab, bar);

        // No box to search the rows with while the settings are in their place.
        if (!ShowingOptions)
        {
            right = DrawSearch(canvas, tab, bar, left, right);
        }

        DrawCrumbs(canvas, tab, new(left, bar.Y, right - left - 8, toolbarHeight));
    }

    /// <summary>
    /// What git says of the repository the folder is in, at the toolbar's right, with Fetch, Pull
    /// and Push beside it. Returns where it starts, which the path stops short of.
    /// </summary>
    float DrawGit(Canvas canvas, BrowserTab tab, RectangleF bar)
    {
        if (tab.Git.Repo == null)
        {
            return Size.Width;
        }

        var palette = Palette;
        var y = bar.Y + (toolbarHeight - button) / 2;
        var x = Size.Width - 8 - button;
        Tool(canvas, new(x, y, button, button), "arrow.up.to.line", HitKind.Push, "Push", true);
        x -= button + 2;
        Tool(canvas, new(x, y, button, button), "arrow.down.to.line", HitKind.Pull, "Pull", true);
        x -= button + 2;
        Tool(canvas, new(x, y, button, button), "arrow.triangle.2.circlepath", HitKind.Fetch, "Fetch", true);

        var state = tab.Git.State?.Describe() ?? "";
        // No wider than a third of the bar, so a long branch name leaves the path its room.
        var width = Math.Min(head.Width(state, FontRole.Body), bar.Width / 3);
        x -= width + 10;
        canvas.Text(new(x, bar.Y, width, toolbarHeight), state, palette.Dim);
        canvas.Tip(new(x, bar.Y, width, toolbarHeight), tab.Git.Repo);
        x -= 22;
        canvas.Symbol(new(x, bar.Y + 12, 16, 16), "arrow.triangle.branch", palette.Dim);
        return x;
    }

    /// <summary>
    /// The folders down to the one shown, from the home folder where it is under that, each one
    /// somewhere to click to.
    /// </summary>
    internal static List<(string Name, string Path)> Crumbs(string folder, string home)
    {
        var crumbs = new List<(string Name, string Path)>();
        for (var current = folder; !string.IsNullOrEmpty(current); current = Path.GetDirectoryName(current))
        {
            if (current == home)
            {
                crumbs.Add(("Home", current));
                break;
            }

            crumbs.Add((BrowserTab.NameOf(current), current));
        }

        crumbs.Reverse();
        return crumbs;
    }

    void DrawCrumbs(Canvas canvas, BrowserTab tab, RectangleF bounds)
    {
        const float padding = 8;
        const float chevron = 14;
        var palette = Palette;
        var crumbs = Crumbs(tab.Folder, home);
        var widths = crumbs
            .Select((crumb, index) => head.Width(crumb.Name, index == crumbs.Count - 1 ? FontRole.Bold : FontRole.Body) + padding * 2)
            .ToList();

        // The folders nearest the one shown are the ones worth their room: those furthest up
        // are left off until the rest fit.
        var first = 0;
        var total = widths.Sum() + chevron * (crumbs.Count - 1);
        while (first < crumbs.Count - 1 &&
               total > bounds.Width)
        {
            total -= widths[first] + chevron;
            first++;
        }

        var x = bounds.X;
        if (first > 0)
        {
            canvas.Text(new(x, bounds.Y, 18, bounds.Height), "…", palette.Dim);
            x += 18;
        }

        for (var index = first; index < crumbs.Count; index++)
        {
            var (name, path) = crumbs[index];
            var last = index == crumbs.Count - 1;
            var width = Math.Min(widths[index], bounds.Right - x);
            var crumb = new RectangleF(x, bounds.Y + 7, width, bounds.Height - 14);
            if (!last && Hovered(crumb))
            {
                canvas.Fill(crumb, palette.Hover, 5);
            }

            canvas.Text(new(x + padding, bounds.Y, width - padding * 2, bounds.Height), name, last ? palette.Text : palette.Dim, last ? FontRole.Bold : FontRole.Body);
            canvas.Tip(crumb, path);
            hits.Add(new(crumb, HitKind.Crumb, Path: path, Tab: tab));
            x += width;
            if (!last)
            {
                canvas.Symbol(new(x + 2, bounds.Y + 15, 10, 10), "chevron.right", palette.Dim);
                x += chevron;
            }
        }
    }

    // Whether the rows are taller than their area, and so have a scrollbar taking its width.
    float ScrollerWidth(BrowserTab tab) =>
        RowsHeight(tab) > Body.Height ? head.ScrollerWidth : 0;

    void DrawHeader(Canvas canvas, BrowserTab tab)
    {
        var palette = Palette;
        var body = Body;
        var header = new RectangleF(body.X, Top, body.Width, headerHeight);
        canvas.Fill(header, palette.Background);
        canvas.Fill(new(header.X, header.Bottom - 1, header.Width, 1), palette.Edge);
        var (sorted, ascending) = SortOf(tab);
        foreach (var column in Columns(tab, body.X, body.Width - ScrollerWidth(tab)))
        {
            var bounds = new RectangleF(column.X, header.Y, column.Width, headerHeight);
            if (Hovered(bounds))
            {
                canvas.Fill(bounds, palette.Hover);
            }

            var right = column.Kind == SortColumn.Size;
            var text = new RectangleF(bounds.X + (column.Kind == SortColumn.Name ? 36 : 8), bounds.Y, bounds.Width - 30, headerHeight);
            if (right)
            {
                text = new(bounds.X + 22, bounds.Y, bounds.Width - 34, headerHeight);
            }

            canvas.Text(text, column.Title, palette.Dim, FontRole.Small, right ? ItemFlags.Right : ItemFlags.None);
            if (column.Kind == sorted)
            {
                var arrow = right ? new RectangleF(bounds.X + 6, bounds.Y + 7, 10, 10) : new(bounds.Right - 18, bounds.Y + 7, 10, 10);
                canvas.Symbol(arrow, ascending ? "chevron.up" : "chevron.down", palette.Dim);
            }

            hits.Add(new(bounds, HitKind.Header, (int) column.Kind, Tab: tab));
        }
    }

    void DrawRows(Canvas canvas, BrowserTab tab)
    {
        var palette = Palette;
        var body = Body;
        var scroller = ScrollerWidth(tab);
        var columns = Columns(tab, body.X, body.Width - scroller);
        var entries = tab.Entries;
        DrawEmpty(canvas, tab, body);

        var first = Math.Max(0, (int) (tab.Scroll / rowHeight));
        var last = Math.Min(entries.Count - 1, (int) ((tab.Scroll + body.Height) / rowHeight));
        for (var index = first; index <= last; index++)
        {
            var entry = entries[index];
            var row = new RectangleF(body.X, body.Y + index * rowHeight - tab.Scroll, body.Width - scroller, rowHeight);
            var selected = tab.Selected.Contains(entry.FullPath);
            var lit = RectangleF.Inflate(row, -6, 0);
            if (selected)
            {
                canvas.Fill(lit, palette.Selection, 5);
            }
            else if (Hovered(row) && body.Contains(Pointer ?? default))
            {
                canvas.Fill(lit, palette.Hover, 5);
            }

            DrawRow(canvas, tab, entry, row, columns, selected);
            // Only as much of a row as is in the rows' area: the rest is under the header or
            // the status line, where a click is for those.
            hits.Add(new(RectangleF.Intersect(row, body), HitKind.Row, Path: entry.FullPath, Tab: tab));
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                listScroller,
                new(body.Right - scroller, body.Y, scroller, body.Height),
                (int) tab.Scroll,
                (int) body.Height,
                (int) RowsHeight(tab)));
        }

        hits.Add(new(body, HitKind.List, Tab: tab));
    }

    // What is said where a folder has nothing to show: why it couldn't be read, and what to do
    // about that where macOS wouldn't let it be, that it is empty, or that nothing in it matches
    // what is in the search box.
    void DrawEmpty(Canvas canvas, BrowserTab tab, RectangleF body)
    {
        if (tab.Entries.Count > 0)
        {
            return;
        }

        var message = tab.Problem ?? (tab.IsRead ? "This folder is empty" : "");
        if (tab.Problem == null &&
            tab.Filter.Length > 0)
        {
            message = $"Nothing here matches “{tab.Filter}”";
            if (tab.Searching)
            {
                message = "";
            }
        }

        var y = body.Y + 30;
        foreach (var line in message.Split('\n'))
        {
            canvas.Text(new(body.X + 20, y, body.Width - 40, 24), line, Palette.Dim, flags: ItemFlags.Center);
            y += 22;
        }
    }

    void DrawRow(Canvas canvas, BrowserTab tab, FileEntry entry, RectangleF row, List<Column> columns, bool selected)
    {
        var palette = Palette;
        var cells = tab.Git.Cells;
        var change = cells.Change(entry);
        var dim = selected ? palette.SelectedText : palette.Dim;
        var name = selected
            ? palette.SelectedText
            : change is { } changed
                ? palette.Of(changed)
                : entry.IsHidden
                    ? palette.Dim
                    : palette.Text;
        foreach (var column in columns)
        {
            var cell = new RectangleF(column.X + 8, row.Y, column.Width - 16, rowHeight);
            switch (column.Kind)
            {
                case SortColumn.Name:
                    canvas.Icon(new(column.X + 14, row.Y + 4, 16, 16), IconPath(entry), entry.IsHidden);
                    if (entry.Promoted)
                    {
                        DrawPromoted(canvas, new(column.X + 11, row.Y + 12, 10, 10), selected);
                    }

                    canvas.Text(new(column.X + 36, row.Y, column.Width - 44, rowHeight), FolderListing.NameOf(entry), name, flags: ItemFlags.TruncateMiddle);
                    break;
                case SortColumn.Git:
                    canvas.Text(cell, cells.Text(entry), selected ? palette.SelectedText : change is { } known ? palette.Of(known) : palette.Dim);
                    break;
                case SortColumn.Size:
                    canvas.Text(cell, Cell(tab, entry, column.Kind), dim, flags: ItemFlags.Right);
                    break;
                case SortColumn.Folder:
                    canvas.Text(cell, Cell(tab, entry, column.Kind), dim, flags: ItemFlags.TruncateMiddle);
                    break;
                default:
                    canvas.Text(cell, Cell(tab, entry, column.Kind), dim);
                    break;
            }
        }
    }

    // The arrow an alias has at the corner of its icon, over that of a file promoted to a
    // repository's root: it is listed there, and is a folder down.
    void DrawPromoted(Canvas canvas, RectangleF corner, bool selected)
    {
        var palette = Palette;
        canvas.Fill(corner, selected ? palette.Selection : palette.Background, 3);
        canvas.Symbol(corner, "arrow.up.forward", selected ? palette.SelectedText : palette.Text);
    }

    void DrawStatus(Canvas canvas, BrowserTab tab)
    {
        var palette = Palette;
        var bounds = new RectangleF(0, Size.Height - statusHeight, Size.Width, statusHeight);
        canvas.Fill(bounds, palette.Chrome);
        canvas.Fill(new(0, bounds.Y, Size.Width, 1), palette.Edge);

        var count = tab.Entries.Count;
        var text = count == 1 ? "1 item" : $"{count:N0} items";
        if (tab.Found is { } found)
        {
            text = FoundStatus(found);
        }
        else if (tab.Filter.Length > 0)
        {
            text = SearchStatus(tab);
        }

        if (tab.Selected.Count > 0)
        {
            text += $", {tab.Selected.Count:N0} selected";
        }

        if (extracting > 0)
        {
            text += ", extracting from the zip…";
        }

        var hidden = tab.Listed.Count(_ => _.IsHidden);
        if (hidden > 0 &&
            !settings.ShowHidden &&
            tab.Filter.Length == 0)
        {
            text += $", {hidden:N0} hidden";
        }

        var half = Size.Width / 2;
        canvas.Text(new(14, bounds.Y, half - 14, statusHeight), text, palette.Dim, FontRole.Small);

        // A newer Lode, after what the folder has: a click offers the update.
        if (UpdateNotice() is { } notice)
        {
            var x = 14 + head.Width(text, FontRole.Small) + 14;
            var width = head.Width(notice, FontRole.Small) + 16;
            var lit = new RectangleF(x, bounds.Y + 3, width, statusHeight - 5);
            if (x + width < half)
            {
                canvas.Fill(lit, Hovered(lit) ? palette.Selection : palette.Accent, lit.Height / 2);
                canvas.Text(lit, notice, palette.SelectedText, FontRole.Small, ItemFlags.Center);
                hits.Add(new(lit, HitKind.UpdateNotice));
            }
        }

        canvas.Text(new(half, bounds.Y, half - 14, statusHeight), Status(), palette.Dim, FontRole.Small, ItemFlags.Right);
    }
}
