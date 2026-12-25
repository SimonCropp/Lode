/// <summary>
/// Watches each tab's folder, so a file made, renamed or deleted by something else shows
/// without Refresh being asked for. The folder itself and not what is under it: its rows are
/// all that is listed. But for a repository's root with files promoted to it, which are a
/// folder down: that is watched all through, for changes to those alone.
/// </summary>
sealed class FolderWatches(Browser browser, MainQueue queue) : IDisposable
{
    Dictionary<BrowserTab, List<FileSystemWatcher>> watchers = [];

    public void Watch(BrowserTab tab)
    {
        Unwatch(tab);
        var watching = new List<FileSystemWatcher>();
        watchers[tab] = watching;
        var folder = tab.Folder;

        // A zip gone into is a file: the folder it is in is watched, for the zip alone.
        if (Zip.Split(folder) is { } inZip)
        {
            if (Path.GetDirectoryName(inZip.Archive) is { } holder)
            {
                Add(watching, holder, false, _ => Locations.Same(_, inZip.Archive));
            }

            return;
        }

        Add(watching, folder, false, _ => true);
        if (browser.Promoted is { } promoted &&
            CodeCommands.IsRepo(folder))
        {
            Add(watching, folder, true, _ => promoted.Promotes(folder, _));
        }

        // Raised on a thread of the watcher's own, so the model is told on the main thread.
        void Add(List<FileSystemWatcher> to, string path, bool beneath, Func<string, bool> matters)
        {
            try
            {
                var watcher = new FileSystemWatcher(path)
                {
                    IncludeSubdirectories = beneath,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
                };

                void Changed(object sender, FileSystemEventArgs change)
                {
                    if (matters(change.FullPath))
                    {
                        queue.Post(() => browser.Changed(tab));
                    }
                }

                // One renamed to a name that is promoted, or from one.
                void Renamed(object sender, RenamedEventArgs change)
                {
                    if (matters(change.FullPath) ||
                        matters(change.OldFullPath))
                    {
                        queue.Post(() => browser.Changed(tab));
                    }
                }

                watcher.Created += Changed;
                watcher.Deleted += Changed;
                watcher.Changed += Changed;
                watcher.Renamed += Renamed;
                watcher.EnableRaisingEvents = true;
                to.Add(watcher);
            }
            catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                // A folder that can't be watched is still shown, and Refresh reads it again.
            }
        }
    }

    public void Unwatch(BrowserTab tab)
    {
        if (watchers.Remove(tab, out var watching))
        {
            foreach (var watcher in watching)
            {
                watcher.Dispose();
            }
        }
    }

    public void Dispose()
    {
        foreach (var watcher in watchers.Values.SelectMany(_ => _))
        {
            watcher.Dispose();
        }

        watchers.Clear();
    }
}
