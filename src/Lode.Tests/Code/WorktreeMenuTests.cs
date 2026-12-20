using Scratch = CodeCommandsTests.Scratch;

/// <summary>
/// What is offered for a worktree, and what New worktree, Delete and Remove say, made up, so no
/// repository is needed but where a folder is looked in.
/// </summary>
public class WorktreeMenuTests
{
    static GitBranches.Branch Branch(string name, bool remote = false, string? worktree = null) =>
        new(name, remote, null, false, Worktree: worktree);

    static readonly GitBranches.Listing listing = new(
        "main",
        Branch("main"),
        [],
        [Branch("feature"),Branch("agent", worktree: @"C:\Code\Lode\.claude\worktrees\agent")],
        [Branch("origin/remote-only", remote: true)]);

    // What New worktree would do with what is typed, as it says under the branch.
    [Test]
    public Task Plans() =>
        Verify(
                new[]
                    {
                        "",
                        "feature",
                        "origin/remote-only",
                        "fix",
                        "fix the bug",
                        "main",
                        "agent",
                        "..."
                    }
                    .Select(_ =>
                    {
                        var plan = WorktreeMenu.PlanFor(listing, _);
                        return $"\"{_}\" -> {plan.Branch} {(plan.Existing == null ? "new" : "existing")}{(plan.CanCreate ? "" : " can't")}: {plan.Note}";
                    }))
            .Snapshot(
                """
                [
                  "" ->  new can't: ,
                  "feature" -> feature existing: Will check out feature.,
                  "origin/remote-only" -> remote-only existing: Will check out origin/remote-only, as remote-only tracking it.,
                  "fix" -> fix new: Will make fix at the commit checked out.,
                  "fix the bug" -> fix-the-bug new: Will make fix-the-bug at the commit checked out, as a branch's name can't be fix the bug.,
                  "main" -> main existing can't: main is checked out here, and git won't check a branch out in two worktrees.,
                  "agent" -> agent existing can't: agent is checked out in agent already.,
                  "..." ->  new can't: ... is not a valid name.
                ]
                """);

    // Git makes a worktree only in a folder that isn't there yet, or is empty.
    [Test]
    public async Task SaysWhereAFolderHasFilesInIt()
    {
        using var code = new Scratch();
        var empty = code.At("Empty");
        var full = code.At("Full");
        Directory.CreateDirectory(empty);
        Directory.CreateDirectory(full);
        await File.WriteAllTextAsync(Path.Combine(full, "file.txt"), "");
        string[] folders = [code.At("New"), empty, full, Path.Combine(full, "file.txt")];

        await Verify(folders.ToDictionary(code.Relative, Note))
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  Empty: (none),
                  Full: {Code}\Full has files in it already.,
                  Full/file.txt: {Code}\Full\file.txt is a file.,
                  New: (none)
                }
                """);

        static string Note(string folder)
        {
            var note = WorktreeMenu.FolderNote(folder);
            if (note.Length == 0)
            {
                return "(none)";
            }

            return note;
        }
    }

    static readonly GitWorktrees.Worktree main = new(@"C:\Code\Lode", "1", "main", Main: true);
    static readonly GitWorktrees.Worktree added = new(@"C:\Code\Lode-feature", "2", "feature", Main: false);
    static readonly GitWorktrees.Worktree locked = added with
    {
        Path = @"C:\Code\Lode-locked",
        Locked = true
    };
    static readonly GitWorktrees.Worktree missing = added with
    {
        Path = @"C:\Code\Lode-gone",
        Missing = true
    };

    static IEnumerable<string?> Texts(GitWorktrees.Worktree worktree, string shown = @"C:\Code\Lode")
    {
        using var owner = new Control();
        return WorktreeMenu.Commands(owner, shown, @"C:\Code\Lode", worktree, _ => { }, _ => { })
            .Select(_ =>
            {
                if (_ == null)
                {
                    return null;
                }

                if (_.Enabled)
                {
                    return _.Text;
                }

                return $"{_.Text} (greyed)";
            })
            .ToList();
    }

    // The main worktree is neither renamed nor deleted, one locked can be neither till it is
    // unlocked, and one missing can only be removed. The one shown isn't opened in a new tab,
    // being open already.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public Task Commands() =>
        Verify(
                new
                {
                    main = Texts(main, shown: added.Path),
                    added = Texts(added),
                    shown = Texts(added, shown: added.Path),
                    locked = Texts(locked),
                    missing = Texts(missing)
                })
            .Snapshot(
                """
                {
                  main: [
                    Open in new tab,
                    Copy worktree name,
                    Copy worktree path
                  ],
                  added: [
                    Open in new tab,
                    Copy worktree name,
                    Copy worktree path,
                    null,
                    Rename…,
                    Delete…
                  ],
                  shown: [
                    Copy worktree name,
                    Copy worktree path,
                    null,
                    Rename…,
                    Delete…
                  ],
                  locked: [
                    Open in new tab,
                    Copy worktree name,
                    Copy worktree path,
                    null,
                    Rename… (greyed),
                    Delete… (greyed)
                  ],
                  missing: [
                    Copy worktree name,
                    Copy worktree path,
                    null,
                    Remove…
                  ]
                }
                """);

    // What isn't committed is said to be lost; with none, only that its folder goes and its
    // branch stays.
    [Test]
    public async Task DeleteSaysWhatIsLost()
    {
        var changed = new GitState("feature", "2", 0, 0, [new("a.txt", GitChange.Modified), new("b.txt", GitChange.Untracked)]);
        var clean = new GitState("feature", "2", 0, 0, []);

        await Assert.That(WorktreeMenu.DeleteText(added, changed)).IsEqualTo(@"Its folder, C:\Code\Lode-feature, is deleted. It has 2 changes not committed, which are lost. This can't be undone. Its branch, feature, is kept, with what is committed on it.");
        await Assert.That(WorktreeMenu.DeleteText(added, clean)).IsEqualTo(@"Its folder, C:\Code\Lode-feature, is deleted. Its branch, feature, is kept, with what is committed on it.");
    }

    [Test]
    public async Task RemoveMissingSaysWhatGitStillHas()
    {
        await Assert.That(WorktreeMenu.RemoveMissingText(missing, switching: false)).IsEqualTo(@"Its folder, C:\Code\Lode-gone, no longer exists. Git counts feature as checked out in it till it is removed.");
        await Assert.That(WorktreeMenu.RemoveMissingText(missing, switching: true)).IsEqualTo(@"Its folder, C:\Code\Lode-gone, no longer exists. Git counts feature as checked out in it till it is removed. Once it is, feature is switched to here.");
    }
}
