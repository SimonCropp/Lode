// Files dragged: the rows picked, pressed on and moved a little, are dragged out, to a folder
// here or to Finder or any app, and files dragged in from those are taken as they are from here.
// Let go on a folder's row, a tab, a folder of the path or of the sidebar, or on the rows for the
// folder shown, they are moved there where that is on the volume they are on, and copied where
// it is on another, as Finder does it. Option held copies wherever it is, and Command moves.
// Each is an action, and undone by Edit > Undo.

sealed partial class Browser
{
    // The files a press on a row is holding, which a drag begun now would carry.
    IReadOnlyList<string> held = [];

    // The row a press was on where it was one of several picked: they stay picked for the
    // press, so that all can be dragged, and it alone is picked once the button is let go with
    // nothing dragged.
    string? pressedPicked;

    // What is being dragged over the window, where it is, and what is held with it. From this
    // window or from another app.
    sealed record Dragged(IReadOnlyList<string> Paths, float X, float Y, InputModifiers Modifiers);

    Dragged? dragged;

    // Whether two paths were on one volume, the last time it was asked: asked over and over as
    // the pointer moves over one folder.
    (string Source, string Target, bool Same) volumes = ("", "", false);

    // What letting go would do, to which folder, and what is drawn lit for it.
    readonly record struct DropAt(DropKind Kind, string Folder, RectangleF Lit, float Radius);

    // A press on a row holds what is picked after it, for a drag. Not one of two clicks, which
    // opens it, nor one that took the row out of what is picked.
    void Hold(BrowserTab tab, FileEntry entry)
    {
        if (!tab.Selected.Contains(entry.FullPath))
        {
            held = [];
            return;
        }

        held = tab.Entries
            .Where(_ => tab.Selected.Contains(_.FullPath))
            .Select(_ => _.FullPath)
            .ToList();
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

        var kind = DropKind.Copy;
        if (over.Modifiers.HasFlag(InputModifiers.Command) ||
            (!over.Modifiers.HasFlag(InputModifiers.Option) && SameVolume(over.Paths[0], folder)))
        {
            kind = DropKind.Move;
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
