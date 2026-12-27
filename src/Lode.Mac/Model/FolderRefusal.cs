/// <summary>
/// macOS keeping a folder from Lode, and what has it let Lode in. macOS asks the first time an
/// app reads the Desktop, Documents or Downloads folder, or a removable or network volume, and
/// once the answer is Don't Allow it doesn't ask again: the folder can't be read from then on,
/// and only System Settings changes that. Some others, the Trash and Mail's say, it keeps from
/// every app not given the whole disk, without asking.
/// </summary>
static class FolderRefusal
{
    // EPERM, which is how macOS says it. A folder kept from the user by its own permissions is
    // EACCES, which nothing in System Settings changes. .NET throws the same for both, with
    // the number in what it wraps.
    const int notPermitted = 1;

    public static bool Is(Exception exception) =>
        exception is UnauthorizedAccessException {InnerException: IOException {HResult: notPermitted}};

    /// <summary>
    /// What to do to have <paramref name="folder"/> read, in lines short enough for a small
    /// window.
    /// </summary>
    /// <param name="fromApp">
    /// Whether this Lode is Lode.app's. One that isn't is, to macOS, part of the app it was
    /// started from, a terminal say, and it is that app that is let in or not.
    /// </param>
    public static string HowToAllow(string folder, string home, bool fromApp)
    {
        var lines = new List<string>
        {
            "macOS isn’t letting Lode read this folder.",
            "To allow it, open System Settings and go to"
        };
        if (SwitchFor(folder, home) is { } name)
        {
            lines.Add("Privacy & Security > Files and Folders.");
            if (fromApp)
            {
                lines.Add($"Under Lode, turn on {name}.");
            }
            else
            {
                lines.Add("Under the app Lode was started from, such as");
                lines.Add($"Terminal, turn on {name}.");
            }
        }
        else
        {
            lines.Add("Privacy & Security > Full Disk Access.");
            if (fromApp)
            {
                lines.Add("Turn on Lode, adding it with + if it isn’t there.");
            }
            else
            {
                lines.Add("Turn on the app Lode was started from, such as");
                lines.Add("Terminal, adding it with + if it isn’t there.");
            }
        }

        lines.Add("Then choose Refresh (Cmd+R). If that isn’t enough,");
        if (fromApp)
        {
            lines.Add("quit Lode and start it again.");
        }
        else
        {
            lines.Add("quit Lode and that app, and start them again.");
        }

        return string.Join('\n', lines);
    }

    // What System Settings calls the switch that lets an app read a folder, or null for one that
    // has none, which takes the whole disk.
    static string? SwitchFor(string folder, string home)
    {
        var path = folder;
        const string volumes = "/Volumes/";
        var volume = folder.StartsWith(volumes, StringComparison.Ordinal);
        if (volume &&
            folder.IndexOf('/', volumes.Length) is > 0 and var end)
        {
            // The volume macOS started from is listed among the others, as a link to /: the
            // Desktop come to through it is still the Desktop.
            path = folder[end..];
        }

        var inHome = Path.GetRelativePath(home, path).Split(Path.DirectorySeparatorChar)[0];
        foreach (var name in (string[]) ["Desktop", "Documents", "Downloads"])
        {
            if (string.Equals(inHome, name, StringComparison.OrdinalIgnoreCase))
            {
                return $"{name} Folder";
            }
        }

        if (volume)
        {
            return "Removable Volumes or Network Volumes";
        }

        return null;
    }
}
