/// <summary>
/// Somewhere the sidebar lists, or with no path, the heading over those below it.
/// </summary>
sealed record Place(string Name, string Path, string Symbol)
{
    public bool IsHeading => Path.Length == 0;

    public static Place Heading(string name) =>
        new(name, "", "");
}

/// <summary>
/// What the sidebar lists: the folders of the user's own that Finder's does, then each volume.
/// Only those that are there, so a Mac with no Desktop folder doesn't list one that goes nowhere.
/// </summary>
static class Places
{
    public static List<Place> Read()
    {
        var home = Locations.Home;
        var places = new List<Place>
        {
            Place.Heading("Favourites")
        };
        Add(places, "Home", home, "house");
        Add(places, "Desktop", Path.Combine(home, "Desktop"), "menubar.dock.rectangle");
        Add(places, "Documents", Path.Combine(home, "Documents"), "doc");
        Add(places, "Downloads", Path.Combine(home, "Downloads"), "arrow.down.circle");
        Add(places, "Applications", "/Applications", "square.grid.2x2");

        places.Add(Place.Heading("Locations"));
        var volumes = Volumes();
        if (volumes.Count == 0)
        {
            Add(places, "Computer", Path.GetPathRoot(home) ?? "/", "desktopcomputer");
        }

        foreach (var volume in volumes)
        {
            Add(places, Path.GetFileName(volume), volume, "externaldrive");
        }

        return places;
    }

    // /Volumes lists every volume mounted, the one macOS started from among them, as a link to /.
    static List<string> Volumes()
    {
        try
        {
            return Directory.EnumerateDirectories("/Volumes")
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    static void Add(List<Place> places, string name, string path, string symbol)
    {
        if (Directory.Exists(path))
        {
            places.Add(new(name, path, symbol));
        }
    }
}
