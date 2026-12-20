public class GitCellsTests
{
    const string root = @"C:\Code\Repo";

    // Each folder above a file changed counts it, at every depth, as one folder however its name
    // is cased, and one whose name only starts with another's apart from it.
    [Test]
    public Task CountsTheChangesInEachFolder()
    {
        var state = new GitState(
            "main",
            null,
            0,
            0,
            [
                new("readme.md", GitChange.Modified),
                new("src/App/Deep/one.cs", GitChange.Modified),
                new("src/App/Deep/two.cs", GitChange.Added),
                new("SRC/app/three.cs", GitChange.Untracked),
                new("src/Apple/four.cs", GitChange.Deleted)
            ]);
        var cells = new GitCells(new Dictionary<string, GitState>(), root, state);
        string[] folders = ["src", @"src\App", @"src\App\Deep", @"src\Apple", "other"];
        var file = Folder(@"src\App\Deep\one.cs") with
        {
            IsDirectory = false
        };

        return Verify(
                new
                {
                    text = folders.ToDictionary(_ => _, _ => cells.Text(Folder(_))),
                    markOfSrc = cells.Mark(Folder("Src")),
                    changeOfSrcApp = cells.Change(Folder(@"src\app")),
                    textOfAFile = cells.Text(file)
                })
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  text: {
                    src: 4 changes,
                    src\App: 3 changes,
                    src\App\Deep: 2 changes,
                    src\Apple: 1 change,
                    other:
                  },
                  markOfSrc: 4,
                  changeOfSrcApp: Modified,
                  textOfAFile: Modified
                }
                """);
    }

    // A folder being cloned into says so, however its name is cased, whatever has been read of
    // it; the rest say what was read of them.
    [Test]
    public async Task AFolderBeingClonedSaysSo()
    {
        var states = new Dictionary<string, GitState>
        {
            [Path.Combine(root, "Cloned")] = new("main", null, 0, 0, []),
            [Path.Combine(root, "Read")] = new("main", null, 0, 0, [])
        };
        var cells = new GitCells(states, null, null)
        {
            Cloning = new HashSet<string>([Path.Combine(root, "cloned"), Path.Combine(root, "New")], StringComparer.OrdinalIgnoreCase)
        };

        await Assert.That(cells.Text(Folder("Cloned"))).IsEqualTo("Cloning…");
        await Assert.That(cells.Text(Folder("New"))).IsEqualTo("Cloning…");
        await Assert.That(cells.Text(Folder("Read"))).IsEqualTo("main · no commits yet");
    }

    static FileEntry Folder(string path) =>
        new(Path.GetFileName(path), Path.Combine(root, path), true, 0, default, FileAttributes.Directory);
}
