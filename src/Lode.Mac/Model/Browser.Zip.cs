// Archives: Compress makes a zip of what is picked, in the folder shown, named for the first of
// them. Extract All puts what a zip or a tar holds in a new folder beside it, named for it,
// Extract Here in the folder it is in, and Extract to… in a folder picked. Each is an action,
// with how far it has got and a Cancel, and each is undone by Edit > Undo, which sends what it
// made to the Trash. Extracted into a folder holding something of the same name, a file there
// is kept, and the one extracted said to have been skipped: nothing is written over.

sealed partial class Browser
{
    static bool IsArchive(FileEntry entry) =>
        !entry.IsDirectory &&
        Zip.IsArchive(entry.FullPath);

    void Compress(BrowserTab tab, List<FileEntry> picked)
    {
        if (picked.Count == 0)
        {
            Tell("Nothing to compress", "Pick the files and folders to put in a zip first.");
            return;
        }

        var folder = tab.Folder;
        var sources = picked
            .Select(_ => _.FullPath)
            .ToList();
        var zip = Zip.FreePath(folder, Zip.Stem(sources[0]));
        Act(
            "Compress",
            [folder],
            (progress, cancel) =>
            {
                using var recording = Recording();
                return Task.Run(() => Zip.Compress(zip, sources, progress, cancel), cancel);
            },
            entry =>
            {
                if (entry.State == ActionLog.State.Succeeded &&
                    Tabs.Contains(tab) &&
                    Locations.Same(tab.Folder, folder))
                {
                    tab.SelectWhenRead = zip;
                }

                Finished(entry, null);
            });
    }

    /// <summary>
    /// Extracts each archive picked, one after another: to a new folder beside it named for it,
    /// with <paramref name="here"/> into the folder it is in, or into <paramref name="into"/>.
    /// </summary>
    void Extract(BrowserTab tab, List<FileEntry> picked, bool here, string? into = null)
    {
        var archives = picked
            .Where(IsArchive)
            .Select(_ => _.FullPath)
            .ToList();
        if (archives.Count == 0)
        {
            Tell("Nothing to extract", "Pick a zip, or a tar, first.");
            return;
        }

        var folders = archives
            .Select(_ => into ?? Path.GetDirectoryName(_)!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        List<string> placed = [];
        Act(
            "Extract",
            folders,
            (progress, cancel) =>
            {
                using var recording = Recording();
                return Task.Run(
                    () =>
                    {
                        var outcomes = new List<ActionLog.Outcome>();
                        foreach (var archive in archives)
                        {
                            cancel.ThrowIfCancellationRequested();
                            var (outcome, top) = Zip.ExtractTo(archive, into ?? Path.GetDirectoryName(archive)!, here || into != null, progress, cancel);
                            outcomes.Add(outcome);
                            placed.AddRange(top);
                        }

                        return Together(outcomes);
                    },
                    cancel);
            },
            entry =>
            {
                if (placed.Count > 0 &&
                    Tabs.Contains(tab) &&
                    Locations.IsChildOf(placed[0], tab.Folder))
                {
                    tab.SelectWhenRead = placed[0];
                }

                Finished(entry, null);
            });
    }

    // How several archives went, as one: well where every one did, with what each said.
    static ActionLog.Outcome Together(List<ActionLog.Outcome> outcomes)
    {
        if (outcomes is [var only])
        {
            return only;
        }

        var failed = outcomes.Count(_ => !_.Succeeded);
        var summary = $"Extracted {GitState.CountOf(outcomes.Count - failed, "archive")}";
        if (failed > 0)
        {
            summary += $", {failed:N0} couldn’t be";
        }

        return new(failed == 0, summary, string.Join($"{Environment.NewLine}{Environment.NewLine}", outcomes.Select(_ => _.Details)));
    }

    void ExtractTo(BrowserTab tab, List<FileEntry> picked)
    {
        if (!picked.Any(IsArchive))
        {
            Tell("Nothing to extract", "Pick a zip, or a tar, first.");
            return;
        }

        if (head.ChooseFolder("Pick the folder to extract into.", tab.Folder, "Extract") is {Length: > 0} folder)
        {
            Extract(tab, picked, true, folder);
        }
    }

    // What the rows' menu offers of archives: Compress for anything picked, and the three ways
    // to extract where every file picked is one.
    static void AddArchiveMenu(List<MenuEntry> items, List<FileEntry> picked)
    {
        if (picked.Count > 0 &&
            picked.All(IsArchive))
        {
            items.Add(new((int) Command.ExtractAll, "Extract All"));
            items.Add(new((int) Command.ExtractHere, "Extract Here"));
            items.Add(new((int) Command.ExtractTo, "Extract to…"));
        }

        if (picked is [var one])
        {
            items.Add(new((int) Command.Compress, $"Compress “{one.Name}”"));
            return;
        }

        items.Add(new((int) Command.Compress, $"Compress {picked.Count:N0} Items"));
    }
}
