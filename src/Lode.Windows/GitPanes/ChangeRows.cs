/// <summary>
/// How a changed file is drawn in a row, in the Changes pane and under a commit in History, as
/// GitHub Desktop draws it: its folder dimmed, then its name, a renamed file's old name before it
/// with an arrow, and at the right Desktop's icon for what happened to it, in its colour. A folder
/// too long for the row is cut short at its start, where Desktop cuts its end, as it is the end
/// that tells apart files of one name: the readmes of Scry.Server.Redis and Scry.Server.Rebus.
/// </summary>
static class ChangeRows
{
    const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding;

    // Pixels at 100% scale.
    const int iconSize = 16;

    /// <summary>
    /// What happened to a file, in words, for a screen reader and the row's tooltip.
    /// </summary>
    public static string Describe(Change change) =>
        change.Kind switch
        {
            GitChange.Added => $"{change.Path}, added",
            GitChange.Deleted => $"{change.Path}, deleted{RenamedFrom(change)}",
            GitChange.Renamed => $"{change.Path}, renamed from {change.OldPath}",
            GitChange.Untracked => $"{change.Path}, not tracked",
            GitChange.Conflicted => $"{change.Path}, conflicted",
            _ => $"{change.Path}, modified{RenamedFrom(change)}"
        };

    // A file renamed, then edited or deleted.
    static string RenamedFrom(Change change)
    {
        if (change.OldPath is { } old)
        {
            return $", renamed from {old}";
        }

        return "";
    }

    /// <summary>
    /// What the status icon stands for, for its tooltip.
    /// </summary>
    public static string Meaning(Change change) =>
        change.Kind switch
        {
            GitChange.Added => "Added",
            GitChange.Deleted => "Deleted",
            GitChange.Renamed => $"Renamed from {change.OldPath}",
            GitChange.Untracked => "Untracked: new to git",
            GitChange.Conflicted => $"Conflicted: {change.Conflict?.Note ?? "left to resolve"}",
            _ => "Modified"
        };

    /// <summary>
    /// Where the status icon is in a row drawn in <paramref name="bounds"/>: as far in from the
    /// right as Desktop's rows are padded, the height of the row, for its tooltip to show
    /// anywhere across it.
    /// </summary>
    public static Rectangle StatusBounds(Control control, Rectangle bounds)
    {
        var size = control.LogicalToDeviceUnits(iconSize);
        var inset = control.LogicalToDeviceUnits(DesktopStyle.Inset);
        return new(bounds.Right - inset - size, bounds.Top, size, bounds.Height);
    }

    /// <summary>
    /// The tooltip at a point of a list of changed files: what the status icon stands for over
    /// it, and the file and what happened to it elsewhere on its row, where the name may be cut
    /// short. Null off the rows.
    /// </summary>
    public static string? TipAt(RowList list, Point point, IReadOnlyList<Change> changes)
    {
        if (list.HitTest(point).Item is not { } item ||
            item.Index >= changes.Count)
        {
            return null;
        }

        var change = changes[item.Index];
        var row = list.GetItemRect(item.Index);
        row.Width = list.Columns[0].Width;
        if (StatusBounds(list, row).Contains(point))
        {
            return Meaning(change);
        }

        return Describe(change);
    }

    /// <param name="onBlue">The row is picked in a list with the focus, so its icon is drawn in the
    /// text's colour, white on the blue, as Desktop draws it.</param>
    public static void Draw(Graphics graphics, Control control, Font font, Rectangle bounds, Change change, Color text, Color secondary, bool onBlue)
    {
        var gap = control.LogicalToDeviceUnits(5);
        var status = StatusBounds(control, bounds);
        var size = control.LogicalToDeviceUnits(iconSize);
        var icon = new Rectangle(status.Left, status.Top + (status.Height - size) / 2, size, size);
        var iconColour = DesktopStyle.StatusColor(change.Kind);
        if (onBlue)
        {
            iconColour = text;
        }

        StatusIcons.Draw(graphics, icon, change.Kind, iconColour);

        var room = Rectangle.FromLTRB(bounds.Left, bounds.Top, status.Left - gap, bounds.Bottom);

        // In conflict, how it is left to settle, before the icon, as GitHub Desktop says it: how
        // many conflicts, none left, or a side to pick. The name has what room it leaves.
        if (change.Conflict is { } conflict)
        {
            var note = conflict.Note;
            var noteWidth = Math.Min(room.Width / 2, Width(graphics, font, note));
            var noteColour = iconColour;
            if (conflict is { Manual: false, Markers: 0 })
            {
                noteColour = secondary;
            }

            TextRenderer.DrawText(graphics, note, font, Rectangle.FromLTRB(room.Right - noteWidth, room.Top, room.Right, room.Bottom), noteColour, flags | TextFormatFlags.EndEllipsis);
            room = Rectangle.FromLTRB(room.Left, room.Top, room.Right - noteWidth - control.LogicalToDeviceUnits(10), room.Bottom);
        }

        // A renamed file: where it was, an arrow, then where it is, as Desktop shows one. Edited
        // since, it is Modified, and still renamed.
        if (change.OldPath is { } old)
        {
            var (oldFolder, oldName) = Split(old);
            var oldWidth = Math.Min(room.Width / 2, Width(graphics, font, oldFolder) + Width(graphics, font, oldName));
            DrawPath(graphics, font, new(room.Left, room.Top, oldWidth, room.Height), old, text, secondary);
            var arrowSize = control.LogicalToDeviceUnits(12);
            var arrowLeft = room.Left + oldWidth + gap;
            graphics.DrawImage(Icons.Bitmap(Icons.ArrowRight, arrowSize, secondary), arrowLeft, room.Top + (room.Height - arrowSize) / 2, arrowSize, arrowSize);
            room = Rectangle.FromLTRB(arrowLeft + arrowSize + gap, room.Top, room.Right, room.Bottom);
        }

        var colour = text;
        if (change.Kind == GitChange.Deleted)
        {
            colour = secondary;
        }

        DrawPath(graphics, font, room, change.Path, colour, secondary);
    }

    // The folder dimmed, then the name, the name whole where it can be, the folder giving way
    // first.
    static void DrawPath(Graphics graphics, Font font, Rectangle room, string path, Color text, Color secondary)
    {
        if (room.Width <= 0)
        {
            return;
        }

        var (folder, name) = Split(path);
        folder = FitFolder(folder, room.Width - Width(graphics, font, name), _ => Width(graphics, font, _));
        var nameLeft = room.Left;
        if (folder.Length > 0)
        {
            nameLeft += Width(graphics, font, folder);
            TextRenderer.DrawText(graphics, folder, font, Rectangle.FromLTRB(room.Left, room.Top, nameLeft, room.Bottom), secondary, flags);
        }

        TextRenderer.DrawText(graphics, name, font, Rectangle.FromLTRB(nameLeft, room.Top, room.Right, room.Bottom), text, flags | TextFormatFlags.EndEllipsis);
    }

    // The folder with the slash after it, which is drawn with it, then the name.
    static (string Folder, string Name) Split(string path)
    {
        var slash = path.LastIndexOf('/');
        return (path[..(slash + 1)], path[(slash + 1)..]);
    }

    static int Width(Graphics graphics, Font font, string text) =>
        TextRenderer.MeasureText(graphics, text, font, Size.Empty, flags).Width;

    /// <summary>
    /// A folder, with the slash after it, as it is drawn in <paramref name="width"/>: whole where
    /// it fits, otherwise an ellipsis then as much of its end as does, never less than the slash.
    /// Empty where there is no room for that.
    /// </summary>
    internal static string FitFolder(string folder, int width, Func<string, int> measure)
    {
        if (folder.Length == 0 ||
            measure(folder) <= width)
        {
            return folder;
        }

        // Cut only between characters as they are read, never within a surrogate pair, or between
        // a letter and its accent. The less that is cut the wider it is, so the least that fits
        // is searched for by halves.
        var starts = StringInfo.ParseCombiningCharacters(folder);
        var low = 0;
        var high = starts.Length - 1;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (measure(CutAt(middle)) <= width)
            {
                high = middle;
                continue;
            }

            low = middle + 1;
        }

        var cut = CutAt(low);
        if (measure(cut) <= width)
        {
            return cut;
        }

        return "";

        string CutAt(int index) =>
            $"…{folder[starts[index]..]}";
    }
}
