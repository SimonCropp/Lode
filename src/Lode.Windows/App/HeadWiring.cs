/// <summary>
/// What Lode.Core asks of whichever head it runs under, answered by this one, Windows': a box
/// for what it has to say, the clipboard, an issue offered for a bug. Core's own answers write to
/// the error stream, which nobody watching a window reads.
/// </summary>
static class HeadWiring
{
    /// <summary>
    /// As the assembly loads, so before anything in Core is asked for, by the app or by a test:
    /// what a test stands in for one of these is put there after, and stays.
    /// </summary>
    [ModuleInitializer]
    internal static void Apply()
    {
        ActionDefinition.Find = LodeActions.Find;
        HeadServices.Warn = static message => MessageBoxes.Show(message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        HeadServices.Tell = static message => MessageBoxes.Show(message, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Information);
        HeadServices.CopyText = Clipboard.SetText;
        HeadServices.Unexpected = IssueLauncher.LaunchForException;
        HeadServices.UnexpectedLater = IssueLauncher.LaunchForExceptionLater;
        Assistants.Installed = static () => Assistants.Find(ClaudeDesktop.HasApp);

        // Undo and redo through Windows' copy engine and its Recycle Bin.
        UndoHistory.Instance = new(new ShellFileActions());

        // What an extract wrote beside where it goes is moved into place by the shell's
        // IFileOperation, on a thread of its own, as the shell needs.
        Zip.MoveIntoPlace = static (owner, sources, destination) =>
            FileOperations.OnStaThread(() => ShellFileOperation.Run(owner, ShellFileOperation.Kind.Move, sources, destination, ShellFileOperation.AllowUndo))
                .GetAwaiter()
                .GetResult()
                .Placed();
    }
}
