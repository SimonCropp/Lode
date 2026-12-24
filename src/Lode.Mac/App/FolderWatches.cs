/// <summary>
/// Watches each tab's folder, so a file made, renamed or deleted by something else shows
/// without Refresh being asked for. The folder itself and not what is under it: its rows are
/// all that is listed.
/// </summary>
sealed class FolderWatches(Browser browser, MainQueue queue) : IDisposable
{
    Dictionary<BrowserTab, FileSystemWatcher> watchers = [];

    public void Watch(BrowserTab tab)
    {
        Unwatch(tab);
        try
        {
            var watcher = new FileSystemWatcher(tab.Folder)
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size
            };
            // Raised on a thread of the watcher's own, so the model is told on the main thread.
            void Changed(object sender, FileSystemEventArgs change) =>
                queue.Post(() => browser.Changed(tab));

            watcher.Created += Changed;
            watcher.Deleted += Changed;
            watcher.Changed += Changed;
            watcher.Renamed += Changed;
            watcher.EnableRaisingEvents = true;
            watchers[tab] = watcher;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            // A folder that can't be watched is still shown, and Refresh reads it again.
        }
    }

    public void Unwatch(BrowserTab tab)
    {
        if (watchers.Remove(tab, out var watcher))
        {
            watcher.Dispose();
        }
    }

    public void Dispose()
    {
        foreach (var watcher in watchers.Values)
        {
            watcher.Dispose();
        }

        watchers.Clear();
    }
}
