// Edit > Copy and Edit > Paste with the rows under the keyboard: the files picked go on the
// clipboard as files, for Finder or any app to paste, and those on it, copied here or in Finder,
// are copied into the folder shown. Edit > Move Items Here moves them there instead, as Finder's
// Option-Command-V does: nothing is cut first. Files dragged to a folder go the same way.

sealed partial class Browser
{
    void CopyPicked(BrowserTab tab, List<FileEntry> picked)
    {
        if (picked.Count == 0)
        {
            head.CopyText(tab.Folder);
            return;
        }

        var paths = picked
            .Select(_ => _.FullPath)
            .ToList();

        // What is in a zip is no file until it is taken out: the copies extracted are what go
        // on the clipboard.
        if (picked.Any(_ => _.InArchive))
        {
            FromZip(paths, head.CopyFiles);
            return;
        }

        head.CopyFiles(paths);
    }

    // The files on the clipboard that are still there. With none, text that is nothing but
    // paths of what is there, a line each, as Copy Path and a terminal leave them.
    List<string> PastedFiles()
    {
        var files = head.ClipboardFiles()
            .Where(IsThere)
            .ToList();
        if (files.Count > 0)
        {
            return files;
        }

        var lines = head.ClipboardText().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length == 0 ||
            !lines.All(_ => Path.IsPathFullyQualified(_) && IsThere(_)))
        {
            return [];
        }

        return lines.ToList();

        static bool IsThere(string path) =>
            File.Exists(path) ||
            Directory.Exists(path);
    }

    /// <summary>
    /// Copies the files on the clipboard into the folder shown, as an action, off the main
    /// thread, and picks them once they are in. One named as something already there is kept
    /// beside it, as a copy. With <paramref name="move"/> they are moved there instead, and one
    /// named as something already there is left where it was.
    /// </summary>
    void Paste(BrowserTab tab, bool move = false)
    {
        var sources = PastedFiles();
        if (sources.Count == 0)
        {
            Tell($"Nothing to {(move ? "move" : "paste")}", "The clipboard has no files on it. Copy some here, or in Finder, first.");
            return;
        }

        if (move)
        {
            Transfer(sources, tab.Folder, true, "Move", "moved");
            return;
        }

        Transfer(sources, tab.Folder, false, "Paste", "pasted");
    }

    /// <summary>
    /// Copies files into a folder, or moves them there, as an action, off the main thread, and
    /// picks them in the tab that shows that folder once they are in. Undo takes a copy away,
    /// and moves what was moved back.
    /// </summary>
    /// <param name="did">What each is said to have been: pasted, copied or moved.</param>
    void Transfer(IReadOnlyList<string> sources, string folder, bool move, string title, string did)
    {
        // A folder put into itself, or into a folder inside it, would be copied into its own
        // copy without end, and can't be moved there at all.
        foreach (var source in sources)
        {
            if (Directory.Exists(source) &&
                Locations.IsWithin(folder, source))
            {
                Tell($"“{BrowserTab.NameOf(source)}” can’t be {did} into itself", "Pick another folder for it.");
                return;
            }
        }

        // Moved to where it already is, there is nothing to do, and nothing to say went wrong.
        if (move)
        {
            sources = sources
                .Where(_ => !Locations.IsChildOf(_, folder))
                .ToList();
            if (sources.Count == 0)
            {
                return;
            }
        }

        // The folders the move takes them out of are read again too.
        var folders = new List<string>
        {
            folder
        };
        if (move)
        {
            folders.AddRange(sources
                .Select(Path.GetDirectoryName)
                .OfType<string>()
                .Distinct(StringComparer.OrdinalIgnoreCase));
        }

        List<string> placed = [];
        Action record = static () =>
        {
        };
        Act(
            title,
            folders,
            (progress, cancel) => Task.Run(
                () =>
                {
                    if (move)
                    {
                        var moved = FilePaste.Move(sources, folder, progress, cancel);
                        placed = moved.Done.Select(_ => _.To).ToList();
                        record = () => history.RecordMove(moved.Done);
                        return Outcome(placed.Count, moved.Failed, did);
                    }

                    var copied = FilePaste.Copy(sources, folder, progress, cancel);
                    placed = copied.Pasted.ToList();
                    record = () => history.RecordCreated("copy", copied.Pasted);
                    return Outcome(placed.Count, copied.Failed, did);
                },
                cancel),
            entry =>
            {
                record();
                if (placed.Count > 0 &&
                    Tabs.FirstOrDefault(_ => _.Found == null && Locations.Same(_.Folder, folder)) is { } tab)
                {
                    tab.SelectWhenRead = placed[0];
                }

                Finished(entry, null);
            });
    }

    static ActionLog.Outcome Outcome(int done, IReadOnlyList<string> failed, string did)
    {
        var summary = $"{GitState.CountOf(done, "item")} {did}";
        if (failed.Count == 0)
        {
            return new(true, summary, "");
        }

        return new(false, $"{summary}, {failed.Count:N0} couldn’t be", string.Join('\n', failed));
    }
}
