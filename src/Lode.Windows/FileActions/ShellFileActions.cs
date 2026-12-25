/// <summary>
/// The real file system: Windows' copy engine, without adding to its own undo record, and
/// the Recycle Bin.
/// </summary>
sealed class ShellFileActions : UndoHistory.IFileActions
{
    const uint recycle = ShellFileOperation.AllowUndo | ShellFileOperation.RecycleOnDelete;

    public string? Rename(IntPtr owner, string path, string newName)
    {
        var outcome = ShellFileOperation.Run(owner, ShellFileOperation.Kind.Rename, [path], newName, 0);
        return RenamedTo(outcome);
    }

    /// <summary>
    /// What a rename made of the one item it was asked to rename, or null where it wasn't
    /// renamed. A folder renamed to the name of one beside it, as Undo renames one back to
    /// a name a folder has taken since, merges into it, and is that folder: the changes
    /// are then what was in it, moved item by item, none where it was empty, and the first
    /// of them is no folder renamed.
    /// </summary>
    internal static string? RenamedTo(ShellFileOperation.Outcome outcome)
    {
        if (outcome.Merged is [{Result: { } merged}, ..])
        {
            return merged;
        }

        if (outcome.Changes is [{Result: { } renamed}, ..])
        {
            return renamed;
        }

        return null;
    }

    public IReadOnlyList<(string From, string To)> Move(IntPtr owner, IReadOnlyList<(string From, string Folder, string Name)> items)
    {
        var outcome = ShellFileOperation.Run(
            owner,
            ShellFileOperation.Kind.Move,
            items.Select(_ => new ShellFileOperation.Item(_.From, _.Folder, _.Name)).ToList(),
            0);
        return Pairs(outcome);
    }

    // Every item deleted: one with no place in the Recycle Bin was deleted outright.
    public IReadOnlyList<(string Original, string? InBin)> Recycle(IntPtr owner, IReadOnlyList<string> paths) =>
        ShellFileOperation.Run(owner, ShellFileOperation.Kind.Delete, paths, null, recycle)
            .Changes
            .Select(_ => (_.Source, _.Result))
            .ToList();

    /// <summary>
    /// The Recycle Bin's Restore, given every item of one restore at once. Tests count it.
    /// </summary>
    internal Action<IntPtr, IReadOnlyList<string>> Undelete { get; init; } = RecycleBin.Undelete;

    public IReadOnlyCollection<string> Restore(IntPtr owner, IReadOnlyList<string> inBin) =>
        RecycleBin.Restore(owner, inBin, Undelete);

    // On a thread of its own, as the shell's copy engine needs.
    public Task<UndoHistory.Outcome> Run(Func<UndoHistory.Outcome> work) =>
        FileOperations.OnStaThread(work);

    public bool Exists(string path) =>
        Path.Exists(path);

    public void CreateFolder(string path) =>
        Directory.CreateDirectory(path);

    public void DeleteIfEmpty(string path)
    {
        try
        {
            if (Directory.Exists(path) &&
                !Directory.EnumerateFileSystemEntries(path).Any())
            {
                Directory.Delete(path);
            }
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            // Left there: an empty folder does no harm, and the move itself was done.
        }
    }

    static List<(string, string)> Pairs(ShellFileOperation.Outcome outcome) =>
        outcome.Changes
            .Where(_ => _.Result != null)
            .Select(_ => (_.Source, _.Result!))
            .ToList();
}
