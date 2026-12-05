using static CodeCommandsTests;
using static CodeCommandsTests.Scratch;

/// <summary>
/// What showing a change opens: an uncommitted one, from Changes, or a commit's, from History, in
/// the editor chosen in Options, side by side where it shows changes, in git's diff tool where
/// one is set, or else the file on its own. The editor is a script standing in for one, named as
/// VS Code is, or as one Lode doesn't know, that writes down what it was given; the diff tool,
/// set in the repository's config, likewise. Nothing real is started.
/// </summary>
// One at a time: each test points GitDiff.Folder, which is shared, at a scratch folder of its own.
[WindowThread]
[NotInParallel("GitDiff.Folder")]
public class GitDiffShowingTests
{
    // An uncommitted change to a file shows the last commit's beside the file itself; a file
    // deleted, the last commit's alone; a new one, itself alone.
    [Test]
    public async Task AnUncommittedChange()
    {
        using var scratch = new Scratch();
        using var diffs = new Diffs(scratch);
        var repo = scratch.CreateRepo("Repo");
        var editor = new Editor(scratch, "Code");
        var tracked = Path.Combine(repo, "tracked.txt");
        await File.WriteAllTextAsync(tracked, "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");

        var modified = await editor.Given(() => GitDiff.OfWorkingFile(editor.Owner, editor.Settings, repo, new("tracked.txt", null, GitChange.Modified)));
        var added = await editor.Given(() => GitDiff.OfWorkingFile(editor.Owner, editor.Settings, repo, new("new.txt", null, GitChange.Untracked)));
        File.Delete(tracked);
        var deleted = await editor.Given(() => GitDiff.OfWorkingFile(editor.Owner, editor.Settings, repo, new("tracked.txt", null, GitChange.Deleted)));

        await Assert.That(modified.Count).IsEqualTo(3);
        await Assert.That(modified[0]).IsEqualTo("--diff");
        await Assert.That(await File.ReadAllTextAsync(modified[1])).IsEqualTo("original");
        await Assert.That(modified[2]).IsEqualTo(tracked);
        await Assert.That(added).IsEquivalentTo([Path.Combine(repo, "new.txt")]);
        await Assert.That(deleted.Count).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync(deleted[0])).IsEqualTo("original");
    }

    // A commit's change shows the file as the commit before had it beside the file as the commit
    // left it; the first commit's, the file alone, with nothing before it; a file the commit
    // deleted, as it was before.
    [Test]
    public async Task ACommitsChange()
    {
        using var scratch = new Scratch();
        using var diffs = new Diffs(scratch);
        var repo = scratch.CreateRepo("Repo");
        var editor = new Editor(scratch, "Code");
        var initial = Commit(repo);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Git(repo, "commit", "-am", "Change");
        var change = Commit(repo);
        Git(repo, "rm", "tracked.txt");
        Git(repo, "commit", "-m", "Delete");
        var delete = Commit(repo);

        var modified = await editor.Given(() => GitDiff.OfCommit(editor.Owner, editor.Settings, repo, change, new("tracked.txt", null, GitChange.Modified)));
        var first = await editor.Given(() => GitDiff.OfCommit(editor.Owner, editor.Settings, repo, initial, new("tracked.txt", null, GitChange.Added)));
        var deleted = await editor.Given(() => GitDiff.OfCommit(editor.Owner, editor.Settings, repo, delete, new("tracked.txt", null, GitChange.Deleted)));

        await Assert.That(modified.Count).IsEqualTo(3);
        await Assert.That(modified[0]).IsEqualTo("--diff");
        await Assert.That(await File.ReadAllTextAsync(modified[1])).IsEqualTo("original");
        await Assert.That(await File.ReadAllTextAsync(modified[2])).IsEqualTo("changed");
        await Assert.That(first.Count).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync(first[0])).IsEqualTo("original");
        await Assert.That(deleted.Count).IsEqualTo(1);
        await Assert.That(await File.ReadAllTextAsync(deleted[0])).IsEqualTo("changed");
    }

    // An editor that doesn't show changes leaves them to git's diff tool, where the repository
    // has one; with none, which would leave git trying tools that wait in a console nobody sees,
    // the file is opened on its own.
    [Test]
    public async Task AnEditorThatDoesntShowChanges()
    {
        using var scratch = new Scratch();
        using var diffs = new Diffs(scratch);
        var repo = scratch.CreateRepo("Repo");
        var editor = new Editor(scratch, "Edit");
        var tracked = Path.Combine(repo, "tracked.txt");
        await File.WriteAllTextAsync(tracked, "changed");
        var change = new Change("tracked.txt", null, GitChange.Modified);

        // Set here, empty, so none set for the user is used.
        Git(repo, "config", "diff.guitool", "");
        Git(repo, "config", "diff.tool", "");
        var withoutTool = await editor.Given(() => GitDiff.OfWorkingFile(editor.Owner, editor.Settings, repo, change));

        var ran = scratch.At("tool.txt");
        Git(repo, "config", "diff.tool", "record");
        Git(repo, "config", "difftool.record.cmd", $"echo \"$REMOTE\" > '{ran.Replace('\\', '/')}'");
        File.Delete(editor.Record);
        GitDiff.OfWorkingFile(editor.Owner, editor.Settings, repo, change);
        await Pump.Until(() => Read(ran) is { Length: > 0 });

        await Assert.That(withoutTool).IsEquivalentTo([tracked]);
        await Assert.That(Read(ran)!.Trim()).EndsWith("tracked.txt");
        await Assert.That(File.Exists(editor.Record)).IsFalse();
    }

    static GitCommit Commit(string repo) =>
        GitHistory.Read(repo, 0, 1, Cancel.None)!.Single();

    static string? Read(string path)
    {
        try
        {
            return File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }
    }

    // GitDiff.Folder pointed at the scratch's, and put back.
    sealed class Diffs : IDisposable
    {
        string folder = GitDiff.Folder;

        public Diffs(Scratch scratch) =>
            GitDiff.Folder = scratch.At("Diffs");

        public void Dispose() =>
            GitDiff.Folder = folder;
    }

    // A script standing in for the editor chosen in Options, named as the editor, that writes
    // what it was given, one argument a line.
    sealed class Editor
    {
        public string Record { get; }
        public Settings Settings { get; }
        public Control Owner { get; } = new();

        public Editor(Scratch scratch, string name)
        {
            var folder = scratch.At("Editor");
            Directory.CreateDirectory(folder);
            Record = Path.Combine(folder, "given.txt");
            var script = Path.Combine(folder, $"{name}.cmd");
            File.WriteAllText(
                script,
                $"""
                 @echo off
                 (for %%a in (%*) do echo %%~a) > "{Record}.writing"
                 move /y "{Record}.writing" "{Record}" > nul
                 """);
            Settings = new()
            {
                TextEditor = script
            };
        }

        // What the editor was given by what opening did.
        public async Task<List<string>> Given(Action open)
        {
            File.Delete(Record);
            open();
            await Pump.Until(() => Read(Record) is { Length: > 0 });
            return Read(Record)!
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        }
    }
}
