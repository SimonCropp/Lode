[WindowThread]
public class OpenWithTests
{
    // Open with lists apps for one extension at a time, and none for programs or shortcuts.
    [Test]
    public Task Extension() =>
        Verify(
            new Dictionary<string, string>
            {
                ["one file"] = Extension(@"C:\photo.png"),
                ["same type, any case"] = Extension(@"C:\photo.png", @"C:\other.PNG"),
                ["different types"] = Extension(@"C:\photo.png", @"C:\notes.txt"),
                ["no extension"] = Extension(@"C:\Makefile"),
                ["program"] = Extension(@"C:\setup.exe"),
                ["script"] = Extension(@"C:\build.cmd"),
                ["shortcut"] = Extension(@"C:\Notepad.lnk")
            })
            .Snapshot(
                """
                {
                  different types: no Open with,
                  no extension: "",
                  one file: ".png",
                  program: no Open with,
                  same type, any case: ".png",
                  script: no Open with,
                  shortcut: no Open with
                }
                """);

    // Quoted, so no extension shows as "" rather than nothing.
    static string Extension(params string[] paths)
    {
        if (OpenWith.Extension(paths) is { } extension)
        {
            return $"\"{extension}\"";
        }

        return "no Open with";
    }

    // What is installed differs between machines, so only the shape is checked.
    [Test]
    public async Task FindsTheRecommendedAppsByName()
    {
        var names = OpenWith.Find(".txt").Select(_ => _.Name).ToList();

        await Assert.That(names.All(_ => _.Length > 0)).IsTrue();
        await Assert.That(names).IsEquivalentTo(names.Order(StringComparer.CurrentCultureIgnoreCase), CollectionOrdering.Matching);
    }

    // The shell is asked once for each extension's apps, not on every right-click, and again
    // after Refresh.
    [Test]
    public async Task EachExtensionIsLookedUpOnce()
    {
        // Made up, so no other test running alongside looks it up.
        var extension = $".lode{Guid.NewGuid():N}";
        var first = OpenWith.Find(extension);
        var again = OpenWith.Find(extension.ToUpperInvariant());
        OpenWith.Forget();
        var afterRefresh = OpenWith.Find(extension);

        await Assert.That(again).IsSameReferenceAs(first);
        await Assert.That(afterRefresh).IsNotSameReferenceAs(first);
    }

    // The fixture's extensions are made up.
    [Test]
    public async Task NothingIsRecommendedForAnUnknownType() =>
        await Assert.That(OpenWith.Find(".aleph")).IsEmpty();

    // What an app is handed the files in.
    [Test]
    public async Task DataObjectForFiles()
    {
        using var fixture = Fixture.Create();

        var dataObject = ShellContextMenu.CreateDataObject(IntPtr.Zero, [fixture.At("notes.aleph"), fixture.At("summary.gamma")]);
        var created = dataObject != IntPtr.Zero;
        if (created)
        {
            Marshal.Release(dataObject);
        }

        await Assert.That(created).IsTrue();
    }

    // Files of one type picked from a search are in more than one folder, and are handed over
    // all the same, each named in full. Asked of the one folder, as files of one folder are,
    // there was nothing to hand over, and Open with said Windows could not find the files.
    [Test]
    public async Task DataObjectForFilesFromDifferentFolders()
    {
        using var fixture = Fixture.Create();
        string[] together = [fixture.At("notes.aleph"), fixture.At("summary.gamma")];
        string[] apart = [fixture.At("notes.aleph"), fixture.At("Docs", "guide.aleph")];

        await Assert.That(Handed(together)).IsEquivalentTo(together);
        await Assert.That(Handed(apart)).IsEquivalentTo(apart);
    }

    // The files in what an app is handed, none where there is nothing to hand it.
    static string[] Handed(string[] paths)
    {
        var pointer = OpenWith.DataObject(IntPtr.Zero, paths);
        if (pointer == IntPtr.Zero)
        {
            return [];
        }

        try
        {
            var dataObject = new DataObject(Marshal.GetObjectForIUnknown(pointer));
            if (dataObject.TryGetData(DataFormats.FileDrop, out string[]? files))
            {
                return files ?? [];
            }

            return [];
        }
        finally
        {
            Marshal.Release(pointer);
        }
    }
}
