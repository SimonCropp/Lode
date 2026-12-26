/// <summary>
/// Watches each tab's folder, so a file made, renamed or deleted by something else shows
/// without Refresh being asked for. The folder itself and not what is under it: its rows are
/// all that is listed. But for a repository's root with files promoted to it, which are a
/// folder down: that is watched all through, for changes to those alone. And, in a repository,
/// for what git keeps of it, so what is done to it in a terminal shows too.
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

        // Where git keeps what is staged, which commit is checked out and the branches: a file
        // staged in a terminal changes nothing in the folder itself.
        foreach (var (git, beneath) in GitFolders.Of(folder))
        {
            Add(watching, git, beneath, _ => GitFolders.Matters(git, _));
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

                // The folder made a repository, by git init in a terminal: what git keeps of it is
                // there to be watched from now on, its refs a moment after the rest.
                void Created(object sender, FileSystemEventArgs change)
                {
                    if (Path.GetFileName(change.FullPath) is ".git" or "refs" &&
                        Locations.Same(Path.GetDirectoryName(change.FullPath), path))
                    {
                        queue.Post(() =>
                        {
                            if (watchers.TryGetValue(tab, out var current) &&
                                current == to)
                            {
                                Watch(tab);
                                browser.Changed(tab);
                            }
                        });
                    }
                }

                watcher.Created += Created;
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
