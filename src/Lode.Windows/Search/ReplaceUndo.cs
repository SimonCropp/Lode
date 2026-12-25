/// <summary>
/// A Replace in the undo history: Undo and Redo are <see cref="ReplaceInFiles.Replaced"/>'s,
/// gone from the history once neither wrote any file.
/// </summary>
sealed class ReplaceUndo(ReplaceInFiles.Replaced replaced) : UndoHistory.Entry(replaced.Name)
{
    public override UndoHistory.Outcome Undo(UndoHistory.IFileActions actions, IntPtr owner) =>
        Said(replaced.Undo());

    public override UndoHistory.Outcome Redo(UndoHistory.IFileActions actions, IntPtr owner) =>
        Said(replaced.Redo());

    static UndoHistory.Outcome Said((bool Any, string? Failure) put)
    {
        if (put.Any)
        {
            return new(UndoHistory.Result.Done, put.Failure);
        }

        return new(UndoHistory.Result.Gone, put.Failure);
    }
}
