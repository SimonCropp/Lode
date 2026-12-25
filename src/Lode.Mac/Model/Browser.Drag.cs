// Files dragged: the rows picked, pressed on and moved a little, are dragged out, to a folder
// here or to Finder or any app, and files dragged in from those are taken as they are from here.
// Let go on a folder's row, a tab, a folder of the path or of the sidebar, or on the rows for the
// folder shown, they are moved there where that is on the volume they are on, and copied where
// it is on another, as Finder does it. Option held copies wherever it is, and Command moves.
// Each is an action, and undone by Edit > Undo. Held over a closed folder of the sidebar, a drag
// opens it, and over a tab, brings it to the front; held near the top or bottom of the rows, or
// of the sidebar, it scrolls them.

sealed partial class Browser
{
    // The files a press on a row is holding, which a drag begun now would carry.
    IReadOnlyList<string> held = [];

    // Those of them promoted to a repository's root, which are copied wherever in the window
    // they are let go: never moved from where they are by a drag from where they are only shown.
    HashSet<string> heldPromoted = new(StringComparer.Ordinal);

    // The row a press was on where it was one of several picked: they stay picked for the
    // press, so that all can be dragged, and it alone is picked once the button is let go with
    // nothing dragged.
    string? pressedPicked;

    // What is being dragged over the window, where it is, and what is held with it. From this
    // window or from another app.
    sealed record Dragged(IReadOnlyList<string> Paths, float X, float Y, InputModifiers Modifiers);

    Dragged? dragged;

    // How long a drag is held over a closed folder of the sidebar before it opens, and over a
    // tab before that comes to the front.
    static readonly TimeSpan springAfter = TimeSpan.FromMilliseconds(800);

    // How often a drag held near the top or bottom of the rows, or of the sidebar, scrolls a
    // row, once it has been held there that long.
    static readonly TimeSpan dragScrollEvery = TimeSpan.FromMilliseconds(100);

    // How near an edge a drag scrolls: a row.
    const float dragScrollEdge = rowHeight;

    // The folder of the sidebar, or the tab, a drag is held over, and since when.
    object? heldOver;
    DateTime heldOverSince;

    enum DragScroll
    {
        None,
        RowsUp,
        RowsDown,
        SidebarUp,
        SidebarDown
    }

    // The way a drag near an edge scrolls, and when it last did, or since when it has been
    // there.
    DragScroll dragScroll;
    DateTime dragScrolledAt;

    // Whether two paths were on one volume, the last time it was asked: asked over and over as
    // the pointer moves over one folder.
    (string Source, string Target, bool Same) volumes = ("", "", false);

    // What letting go would do, to which folder, and what is drawn lit for it.
    readonly record struct DropAt(DropKind Kind, string Folder, RectangleF Lit, float Radius);

    // A press on a row holds what is picked after it, for a drag. Not one of two clicks, which
    // opens it, nor one that took the row out of what is picked.
    void Hold(BrowserTab tab, FileEntry entry)
    {
        heldPromoted.Clear();
        if (!tab.Selected.Contains(entry.FullPath))
        {
            held = [];
            return;
        }

        var picked = Picked(tab);

        // What is in a zip is no file to drag until it is taken out, which Copy does.
        if (picked.Any(_ => _.InArchive))
        {
            held = [];
            return;
        }

        held = picked
            .Select(_ => _.FullPath)
            .ToList();
        heldPromoted.UnionWith(picked.Where(_ => _.Promoted).Select(_ => _.FullPath));
    }

    // The button let go with nothing dragged.
    void Release()
    {
        if (pressedPicked is { } path &&
            Tab.IndexOf(path) >= 0)
        {
            var tab = Tab;
            tab.Selected.Clear();
            tab.Selected.Add(path);
            tab.Anchor = path;
            tab.Focus = path;
        }

        held = [];
        heldPromoted.Clear();
        pressedPicked = null;
    }

    void DragOver(InputEvent input)
    {
        // The first report of a drag says what it carries. One from here that didn't, carries
        // what the press holds.
        var paths = dragged?.Paths ?? [];
        if (input.Text.Length > 0)
        {
            paths = input.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }
        else if (paths.Count == 0 &&
                 input.Value != 0)
        {
            paths = held;
        }

        dragged = new(paths, input.X, input.Y, input.Modifiers);
        FollowDrag();
    }

    /// <summary>
    /// Follows what is dragged over the window while it is held where it is, as it is reported
    /// and each turn of the loop: held over a closed folder of the sidebar for a moment, it
    /// opens it, and over a tab, that tab comes to the front, so what is dragged can go on to a
    /// folder in either. Held near the top or bottom of the rows, or of the sidebar, it scrolls
    /// a row every so often, so a folder out of sight can be reached. Not at once, so a drag
    /// begun from the last row doesn't scroll the rows from under it.
    /// </summary>
    void FollowDrag()
    {
        if (dragged is not { } over ||
            picker != null)
        {
            heldOver = null;
            dragScroll = DragScroll.None;
            return;
        }

        var time = now();
        ScrollUnder(over, time);
        OpenUnder(over, time);
    }

    void ScrollUnder(Dragged over, DateTime time)
    {
        var way = DragScrollAt(over.X, over.Y);
        if (way != dragScroll)
        {
            dragScroll = way;
            dragScrolledAt = time;
            return;
        }

        if (way == DragScroll.None ||
            time - dragScrolledAt < dragScrollEvery)
        {
            return;
        }

        dragScrolledAt = time;
        switch (way)
        {
            case DragScroll.RowsUp:
                Tab.Scroll -= rowHeight;
                ClampScroll(Tab);
                break;
            case DragScroll.RowsDown:
                Tab.Scroll += rowHeight;
                ClampScroll(Tab);
                break;
            case DragScroll.SidebarUp:
                treeScroll = Math.Max(0, treeScroll - rowHeight);
                break;
            case DragScroll.SidebarDown:
                // Held to what there is when the sidebar is next drawn.
                treeScroll += rowHeight;
                break;
        }

        Dirty = true;
    }

    // Which way a drag at a point scrolls, if it is near the top or bottom of the rows, where
    // they show, or of the sidebar.
    DragScroll DragScrollAt(float x, float y)
    {
        var body = Body;
        if (!ShowingOptions &&
            ShownDiff == null &&
            Tab.Found == null &&
            body.Contains(x, y))
        {
            if (y < body.Y + dragScrollEdge)
            {
                return DragScroll.RowsUp;
            }

            if (y >= body.Bottom - dragScrollEdge)
            {
                return DragScroll.RowsDown;
            }

            return DragScroll.None;
        }

        var sidebar = SidebarBounds;
        if (!sidebar.Contains(x, y))
        {
            return DragScroll.None;
        }

        if (y < sidebar.Y + dragScrollEdge)
        {
            return DragScroll.SidebarUp;
        }

        if (y >= sidebar.Bottom - dragScrollEdge)
        {
            return DragScroll.SidebarDown;
        }

        return DragScroll.None;
    }

    void OpenUnder(Dragged over, DateTime time)
    {
        var under = Opens(HitAt(over.X, over.Y));
        if (!ReferenceEquals(under, heldOver))
        {
            heldOver = under;
            heldOverSince = time;
            return;
        }

        if (under == null ||
            time - heldOverSince < springAfter)
        {
            return;
        }

        heldOver = null;
        switch (under)
        {
            case BrowserTab tab:
                Show(Tabs.IndexOf(tab));
                break;
            case TreeNode node:
                ToggleNode(node);
                break;
        }

        Dirty = true;
    }

    // What a drag held where it is would open: a tab that isn't in front, or a folder of the
    // sidebar that is closed and may have folders in it.
    object? Opens(Hit hit)
    {
        switch (hit.Kind)
        {
            case HitKind.Tab when hit.Tab is { } tab && tab != Tab && Tabs.Contains(tab):
                return tab;
            case HitKind.TreeToggle when hit.Item is TreeNode {Expanded: false} toggled:
                return toggled;
            case HitKind.Place when hit.Item is TreeRow {Node: {Expanded: false, Children: not {Count: 0}} node}:
                return node;
        }

        return null;
    }

    void DragLeft() =>
        dragged = null;

    // A drag begun here is over, wherever it ended: let go on another app, the files may have
    // been moved out of the folders they were in.
    void DragEnded()
    {
        var folders = held
            .Select(Path.GetDirectoryName)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        held = [];
        heldPromoted.Clear();
        pressedPicked = null;
        dragged = null;
        Reread(folders);
    }

    void Drop(InputEvent input)
    {
        var paths = input.Text.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        dragged = null;
        if (paths.Length == 0 ||
            DropOf(new(paths, input.X, input.Y, input.Modifiers)) is not { } drop)
        {
            return;
        }

        // What the renderer says was done, which is what the app dragged from allowed of what
        // was asked for: a move asked for of one that only lets its files be copied is a copy.
        switch ((DropKind) input.Id)
        {
            case DropKind.Move:
                Transfer(paths, drop.Folder, true, "Move", "moved");
                break;
            case DropKind.Copy:
                Transfer(paths, drop.Folder, false, "Copy", "copied");
                break;
        }
    }

    /// <summary>
    /// What letting go of what is dragged would do where it is, in the window as last drawn:
    /// nothing where there is no folder under it, for a folder dragged onto itself or into
    /// itself, and for files moved to the folder they are in already.
    /// </summary>
    DropAt? DropOf(Dragged over)
    {
        if (picker != null ||
            ShowingOptions ||
            over.Paths.Count == 0 ||
            Under(HitAt(over.X, over.Y), over.Paths) is not var (folder, lit, radius))
        {
            return null;
        }

        foreach (var path in over.Paths)
        {
            if (Locations.IsWithin(folder, path))
            {
                return null;
            }
        }

        // Nothing is dropped into a zip, which Lode shows and doesn't change.
        if (Zip.IsArchivePath(folder))
        {
            return null;
        }

        var kind = DropKind.Copy;
        if (over.Modifiers.HasFlag(InputModifiers.Command) ||
            (!over.Modifiers.HasFlag(InputModifiers.Option) && SameVolume(over.Paths[0], folder)))
        {
            kind = DropKind.Move;
        }

        if (over.Paths.Any(heldPromoted.Contains))
        {
            kind = DropKind.Copy;
        }

        if (kind == DropKind.Move &&
            over.Paths.All(_ => Locations.IsChildOf(_, folder)))
        {
            return null;
        }

        return new(kind, folder, lit, radius);
    }

    // The folder under the pointer that would take what is dragged, and what is lit for it: a
    // folder's row, but for one that is itself dragged, or the rows as a whole for the folder
    // shown, a tab for its folder, and a folder of the path or of the sidebar.
    (string Folder, RectangleF Lit, float Radius)? Under(Hit hit, IReadOnlyList<string> paths)
    {
        switch (hit.Kind)
        {
            case HitKind.Row when hit.Tab == Tab && ShownDiff == null && Tab.Found == null:
                var index = Tab.IndexOf(hit.Path);
                if (index >= 0 &&
                    Tab.Entries[index] is {IsDirectory: true} entry &&
                    !IsBundle(entry.Name) &&
                    !paths.Any(_ => Locations.Same(_, entry.FullPath)))
                {
                    if (ShowsIcons(Tab))
                    {
                        return (entry.FullPath, RectangleF.Inflate(hit.Bounds, -3, -3), 8);
                    }

                    return (entry.FullPath, RectangleF.Inflate(hit.Bounds, -6, 0), 5);
                }

                return (Tab.Folder, RectangleF.Inflate(Body, -2, -2), 6);
            case HitKind.List when hit.Tab == Tab && ShownDiff == null && Tab.Found == null:
                return (Tab.Folder, RectangleF.Inflate(Body, -2, -2), 6);
            case HitKind.Tab when hit.Tab is { } tab && Tabs.Contains(tab):
                return (tab.Folder, RectangleF.Inflate(hit.Bounds, -3, -4), 6);
            case HitKind.Crumb or HitKind.Place when Directory.Exists(hit.Path):
                return (hit.Path, RectangleF.Inflate(hit.Bounds, -1, -1), 5);
        }

        return null;
    }

    bool SameVolume(string source, string target)
    {
        if (volumes.Source != source ||
            volumes.Target != target)
        {
            volumes = (source, target, FilePaste.SameVolume(source, target));
        }

        return volumes.Same;
    }

    // What a drag is told of the window as drawn: the files a drag begun now would carry, what
    // letting go of one over it would do, and the folder that would take it, lit.
    void DrawDrag(Canvas canvas)
    {
        if (picker == null &&
            !ShowingOptions)
        {
            canvas.Drag = held;
        }

        if (dragged is not { } over ||
            DropOf(over) is not { } drop)
        {
            return;
        }

        canvas.Drop = drop.Kind;
        canvas.Stroke(drop.Lit, Palette.Accent, drop.Radius);
        canvas.Stroke(RectangleF.Inflate(drop.Lit, -1, -1), Palette.Accent, Math.Max(0, drop.Radius - 1));
    }
}
