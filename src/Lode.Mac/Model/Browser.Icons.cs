// The rows as large icons: each file a thumbnail of what is in it, where macOS can make one, and
// its icon where not, over its name, with what git says of it under that. Across the width there
// is, and down from there. A folder shows as icons or as a list, which the settings keep for
// each folder, as they keep how each is sorted. There are no column headers over icons: what
// they are sorted by is picked from the menu of the space between them.

sealed partial class Browser
{
    const float cellWidth = 112;
    const float cellHeight = 118;
    const float thumbnailSide = 64;
    const float gridEdge = 8;

    // How the icons are laid out: how many go across, and how tall all of them are.
    readonly record struct Grid(int Across, float Height);

    bool ShowsIcons(BrowserTab tab) =>
        settings.ShowsLargeIcons(tab.Folder);

    /// <summary>
    /// Whether the folder shown is drawn as icons.
    /// </summary>
    public bool Icons => ShowsIcons(Tab);

    void ShowIcons(BrowserTab tab, bool icons)
    {
        if (ShowsIcons(tab) == icons)
        {
            return;
        }

        settings.SetLargeIcons(tab.Folder, icons);
        settings.Save();

        // What the keyboard is on is kept in view: it is somewhere else in the other layout.
        tab.Scroll = 0;
        if (tab.Focus is { } focus)
        {
            Reveal(tab, focus);
        }
    }

    // Narrower by the scrollbar where they don't all fit without one, which can be one fewer
    // across.
    Grid GridOf(BrowserTab tab)
    {
        var body = Body;
        var count = tab.Entries.Count;
        var grid = Lay(body.Width);
        if (grid.Height > body.Height)
        {
            return Lay(body.Width - head.ScrollerWidth);
        }

        return grid;

        Grid Lay(float width)
        {
            var across = Math.Max(1, (int) ((width - gridEdge * 2) / cellWidth));
            var down = (count + across - 1) / across;
            return new(across, down * cellHeight + gridEdge * 2);
        }
    }

    // Where the icon at an index is, down from the top of them all.
    static float CellTop(Grid grid, int index) =>
        gridEdge + index / grid.Across * cellHeight;

    void DrawIcons(Canvas canvas, BrowserTab tab)
    {
        var palette = Palette;
        var body = Body;
        var entries = tab.Entries;
        DrawEmpty(canvas, tab, body);

        var grid = GridOf(tab);
        var cells = tab.Git.Cells;
        var first = Math.Max(0, (int) ((tab.Scroll - gridEdge) / cellHeight)) * grid.Across;
        var last = Math.Min(entries.Count, ((int) ((tab.Scroll + body.Height - gridEdge) / cellHeight) + 1) * grid.Across);
        for (var index = first; index < last; index++)
        {
            var entry = entries[index];
            var cell = new RectangleF(
                body.X + gridEdge + index % grid.Across * cellWidth,
                body.Y + CellTop(grid, index) - tab.Scroll,
                cellWidth,
                cellHeight);
            var selected = tab.Selected.Contains(entry.FullPath);
            var lit = RectangleF.Inflate(cell, -3, -3);
            if (selected)
            {
                canvas.Fill(lit, palette.Selection, 8);
            }
            else if (Hovered(cell) && body.Contains(Pointer ?? default))
            {
                canvas.Fill(lit, palette.Hover, 8);
            }

            var change = cells.Change(entry);
            var name = palette.Text;
            if (selected)
            {
                name = palette.SelectedText;
            }
            else if (change is { } changed)
            {
                name = palette.Of(changed);
            }
            else if (entry.IsHidden)
            {
                name = palette.Dim;
            }

            canvas.Thumbnail(
                new(cell.X + (cellWidth - thumbnailSide) / 2, cell.Y + 10, thumbnailSide, thumbnailSide),
                IconPath(entry),
                Stamp(entry),
                entry.IsHidden);
            if (entry.Promoted)
            {
                DrawPromoted(canvas, new(cell.X + (cellWidth - thumbnailSide) / 2, cell.Y + 10 + thumbnailSide - 16, 16, 16), false);
            }

            canvas.Text(
                new(cell.X + 8, cell.Y + 78, cellWidth - 16, 18),
                FolderListing.NameOf(entry),
                name,
                flags: ItemFlags.Center | ItemFlags.TruncateMiddle);
            if (cells.Text(entry) is {Length: > 0} git)
            {
                canvas.Text(
                    new(cell.X + 8, cell.Y + 95, cellWidth - 16, 16),
                    git,
                    selected ? palette.SelectedText : palette.Dim,
                    FontRole.Small,
                    ItemFlags.Center);
            }

            // Only as much of an icon as is in the rows' area: the rest is under the toolbar or
            // the status line, where a click is for those.
            hits.Add(new(RectangleF.Intersect(cell, body), HitKind.Row, Path: entry.FullPath, Tab: tab));
        }

        var scroller = ScrollerWidth(tab);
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

    /// <summary>
    /// A number that is another once a file has changed, which the renderer keeps the thumbnail
    /// it made by: one saved again gets a new one.
    /// </summary>
    internal static uint Stamp(FileEntry entry) =>
        (uint) HashCode.Combine(entry.Modified.Ticks, entry.Size);

    // The arrow keys over icons: left and right to the one beside, up and down a line.
    bool IconKey(BrowserTab tab, InputEvent input, bool shift)
    {
        if (!ShowsIcons(tab))
        {
            return false;
        }

        var across = GridOf(tab).Across;
        var lines = Math.Max(1, (int) (Body.Height / cellHeight));
        switch (input.Id)
        {
            case KeyCodes.Left:
                Move(tab, -1, shift);
                return true;
            case KeyCodes.Right:
                Move(tab, 1, shift);
                return true;
            case KeyCodes.Up:
                MoveLines(tab, -1, across, shift);
                return true;
            case KeyCodes.Down:
                MoveLines(tab, 1, across, shift);
                return true;
            case KeyCodes.PageUp:
                MoveLines(tab, -lines, across, shift);
                return true;
            case KeyCodes.PageDown:
                MoveLines(tab, lines, across, shift);
                return true;
        }

        return false;
    }

    // Up or down by lines of icons, staying in the column: no further than the first line, or
    // the last that has an icon in that column, but for the very last line, which is gone to
    // the end of where it is shorter.
    void MoveLines(BrowserTab tab, int lines, int across, bool extend)
    {
        var count = tab.Entries.Count;
        var from = tab.IndexOf(tab.Focus);
        if (from < 0 ||
            count == 0)
        {
            Move(tab, lines, extend);
            return;
        }

        var to = from;
        for (var line = 0; line < Math.Abs(lines); line++)
        {
            var next = to + Math.Sign(lines) * across;
            if (next < 0)
            {
                break;
            }

            if (next >= count)
            {
                // On the line above the last, over where the last is shorter.
                if (to / across < (count - 1) / across)
                {
                    to = count - 1;
                }

                break;
            }

            to = next;
        }

        Move(tab, to - from, extend);
    }
}
