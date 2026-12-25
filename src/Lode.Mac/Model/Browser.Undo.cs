// Edit > Undo and Edit > Redo with the rows under the keyboard: what was last done to files
// here, a rename, a move, a copy, a new folder, something moved to the Trash, an archive made or
// extracted, is done back, and done again. A rename or a move is done the other way, what was
// made goes to the Trash, and what went to the Trash is put back where it was. The history is
// the window's own, and gone when Lode quits.

sealed partial class Browser
{
    MacFileActions files;
    UndoHistory history;

    internal UndoHistory History => history;

    /// <summary>
    /// Ends once the undo or redo asked for last is over, and the window has been told of it.
    /// </summary>
    internal Task UndoDone { get; private set; } = Task.CompletedTask;

    void Undo() =>
        Step(history.UndoName, "undo", "Undid", history.Undo);

    void Redo() =>
        Step(history.RedoName, "redo", "Redid", history.Redo);

    void Step(string? name, string verb, string done, Func<IntPtr, Task<string?>> step)
    {
        if (name == null)
        {
            lastOutcome = $"Nothing to {verb}";
            return;
        }

        lastOutcome = "";
        UndoDone = Run();

        async Task Run()
        {
            var failure = await step(IntPtr.Zero);
            var told = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            work.OnMain(() =>
            {
                try
                {
                    Stepped(name, verb, done, failure);
                }
                finally
                {
                    told.SetResult();
                }
            });
            await told.Task;
        }
    }

    // Every tab is read again, as what was undone may have been in any folder. What couldn't
    // be done, or not all of it, is said: an undo that did nothing would otherwise look done.
    void Stepped(string name, string verb, string done, string? failure)
    {
        foreach (var tab in Tabs)
        {
            Load(tab);
            SearchAgain(tab);
        }

        Dirty = true;
        if (failure == null)
        {
            lastOutcome = $"{done} {name}";
            return;
        }

        lastOutcome = $"The {name} couldn’t be {verb}ne";
        head.Ask(lastOutcome, failure, ["OK"], true);
    }

    /// <summary>
    /// Has what a command does to files recorded in this window's history, for as long as what
    /// is returned is kept: the archive code records what it makes in whichever history is in
    /// place where it runs.
    /// </summary>
    IDisposable Recording() =>
        UndoHistory.Scope(history);
}
