public class GitCellsTests
{
    const string root = @"C:\Code\Repo";

    // Each folder above a file changed counts it, at every depth, as one folder however its name
    // is cased, and one whose name only starts with another's apart from it.
    [Test]
    public async Task CountsTheChangesInEachFolder()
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

        await Assert.That(cells.Text(Folder("src"))).IsEqualTo("4 changes");
        await Assert.That(cells.Text(Folder(@"src\App"))).IsEqualTo("3 changes");
        await Assert.That(cells.Text(Folder(@"src\App\Deep"))).IsEqualTo("2 changes");
        await Assert.That(cells.Text(Folder(@"src\Apple"))).IsEqualTo("1 change");
        await Assert.That(cells.Text(Folder("other"))).IsEmpty();
        await Assert.That(cells.Mark(Folder("Src"))).IsEqualTo("4");
        await Assert.That(cells.Change(Folder(@"src\app"))).IsEqualTo(GitChange.Modified);
        await Assert.That(cells.Text(Folder(@"src\App\Deep\one.cs") with
        {
            IsDirectory = false
        })).IsEqualTo("Modified");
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
