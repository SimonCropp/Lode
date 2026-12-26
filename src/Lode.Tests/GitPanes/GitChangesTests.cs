using static CodeCommandsTests;
using static CodeCommandsTests.Scratch;

public class GitChangesTests
{
    // Each file on its own, a renamed one with where it was, a copied one without, a conflicted
    // one, and the branch.
    [Test]
    public async Task Parse()
    {
        var output = string.Join(
            '\0',
            "# branch.oid 0123456789abcdef0123456789abcdef01234567",
            "# branch.head main",
            "1 .M N... 100644 100644 100644 aaa bbb Docs/guide.aleph",
            "2 R. N... 100644 100644 100644 aaa bbb R100 report one.beta",
            "report2.beta",
            "2 C. N... 100644 100644 100644 aaa bbb C75 copy.beta",
            "original.beta",
            "u UU N... 100644 100644 100644 100644 aaa bbb ccc both.aleph",
            "? Source/Deep/new.aleph",
            "? Source/Deep/other.aleph",
            "1 D. N... 100644 000000 000000 aaa 000 gone.aleph",
            "");

        var changes = GitChanges.Parse(output, merging: false);

        await Assert.That(changes.Branch).IsEqualTo("main");
        await Assert.That(changes.Head).IsEqualTo("0123456789abcdef0123456789abcdef01234567");
        await Assert.That(changes.HasCommits).IsTrue();
        await Assert.That(changes.Conflicted).IsTrue();
        await Assert.That(changes.Files.Select(_ => $"{_.Kind} {_.Path} {_.OldPath}".Trim()))
            .IsEquivalentTo(
                [
                    "Added copy.beta",
                    "Modified Docs/guide.aleph",
                    "Conflicted both.aleph",
                    "Deleted gone.aleph",
                    "Renamed report one.beta report2.beta",
                    "Untracked Source/Deep/new.aleph",
                    "Untracked Source/Deep/other.aleph"
                ]);
    }

    [Test]
    public async Task ParseBeforeTheFirstCommit()
    {
        var changes = GitChanges.Parse("# branch.oid (initial)\0# branch.head main\0? a.txt\0", merging: false);

        await Assert.That(changes.HasCommits).IsFalse();
        await Assert.That(changes.Head).IsNull();
        await Assert.That(changes.Files.Count).IsEqualTo(1);
    }

    [Test]
    public async Task ParseDetached()
    {
        var changes = GitChanges.Parse("# branch.oid 0123\0# branch.head (detached)\0", merging: false);

        await Assert.That(changes.Branch).IsNull();
    }

    // What is staged of each file, and what isn't: both, of one changed again since.
    [Test]
    public async Task ParseSaysWhatIsStaged()
    {
        var output = string.Join(
            '\0',
            "1 .M N... 100644 100644 100644 aaa bbb changed.aleph",
            "1 M. N... 100644 100644 100644 aaa bbb staged.aleph",
            "1 MM N... 100644 100644 100644 aaa bbb both.aleph",
            "2 R. N... 100644 100644 100644 aaa bbb R100 to.beta",
            "from.beta",
            "? new.aleph",
            "");

        var changes = GitChanges.Parse(output, merging: false);

        await Assert.That(changes.Files.Select(_ => $"{_.Path} {_.Staged} {_.Unstaged}"))
            .IsEquivalentTo(
                [
                    "changed.aleph False True",
                    "staged.aleph True False",
                    "both.aleph True True",
                    "to.beta True False",
                    "new.aleph False True"
                ]);
    }

    // Before the first commit there is nothing to put a file back to but git not knowing it, so
    // taking it out of what is staged is another command, which mustn't delete the file.
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task StagesAndUnstages(bool hasCommits)
    {
        using var scratch = new Scratch();
        var repo = scratch.At("Repo");
        if (hasCommits)
        {
            repo = scratch.CreateRepo("Repo");
        }
        else
        {
            Directory.CreateDirectory(repo);
            Git(repo, "init", "--initial-branch=main");
        }

        // As a pattern, the first is the second too.
        await File.WriteAllTextAsync(Path.Combine(repo, "[o]ne.txt"), "bracketed");
        await File.WriteAllTextAsync(Path.Combine(repo, "one.txt"), "one");

        List<Change> Bracketed() =>
            GitChanges.Read(repo, Cancel.None)!.Files
                .Where(_ => _.Path == "[o]ne.txt")
                .ToList();

        string Staged() =>
            Git(repo, "diff", "--cached", "--name-only");

        await Assert.That(GitChanges.Stage(repo, Bracketed(), Cancel.None).Succeeded).IsTrue();
        await Assert.That(Staged()).IsEqualTo("[o]ne.txt");

        // Changed since, it still comes out, and stays as it is on disk.
        await File.WriteAllTextAsync(Path.Combine(repo, "[o]ne.txt"), "changed since");
        await Assert.That(GitChanges.Unstage(repo, Bracketed(), hasCommits, Cancel.None).Succeeded).IsTrue();
        await Assert.That(Staged()).IsEqualTo("");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "[o]ne.txt"))).IsEqualTo("changed since");

        // With nothing to do, nothing is done, rather than all of it.
        await Assert.That(GitChanges.Stage(repo, [], Cancel.None).Succeeded).IsTrue();
        await Assert.That(Staged()).IsEqualTo("");
    }

    // One deleted is staged as gone, and staged again with another isn't refused for it.
    [Test]
    public async Task StagesADeletion()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        File.Delete(Path.Combine(repo, "tracked.txt"));
        GitChanges.Stage(repo, GitChanges.Read(repo, Cancel.None)!.Files, Cancel.None);
        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");

        var result = GitChanges.Stage(repo, GitChanges.Read(repo, Cancel.None)!.Files, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "diff", "--cached", "--name-status", "--no-renames").Split('\n').Select(_ => _.Replace('\t', ' ').Trim()))
            .IsEquivalentTo(["A new.txt", "D tracked.txt"]);
    }

    // Where git can't read what is uncommitted, what it said, for Changes to show in place of the
    // files, with nothing else read; Read, for the rest, has nothing. Of a .git file pointing
    // nowhere, git before 2.56 says it isn't a repository, naming where it points; from 2.56,
    // that the .git file doesn't point to one, naming the file.
    [Test]
    public async Task ReadSaysWhatGitSaidWhereItCouldNot()
    {
        using var scratch = new Scratch();
        var repo = scratch.At("Broken");
        Directory.CreateDirectory(repo);
        await File.WriteAllTextAsync(Path.Combine(repo, ".git"), "gitdir: nowhere\n");

        var read = GitChanges.ReadOrWhyNot(repo, Cancel.None);

        await Assert.That(read.Failure).StartsWith("fatal: not a git repository").Or.StartsWith("fatal: gitfile does not point to a valid repository");
        await Assert.That(read.Files).IsEmpty();
        await Assert.That(GitChanges.Read(repo, Cancel.None)).IsNull();
        await Assert.That(GitChanges.ReadOrWhyNot(scratch.CreateRepo("Repo"), Cancel.None).Failure).IsNull();
    }

    [Test]
    public async Task Message()
    {
        await Assert.That(GitChanges.Message("  Summary ", "")).IsEqualTo("Summary");
        await Assert.That(GitChanges.Message("Summary", "\nThe why.\n")).IsEqualTo("Summary\n\nThe why.");
    }

    // A commit's message back as a summary and description: its first paragraph on one line, as
    // git's subject is, then the rest.
    [Test]
    public async Task SplitMessage()
    {
        await Assert.That(GitChanges.SplitMessage("Summary\n")).IsEqualTo(("Summary", ""));
        await Assert.That(GitChanges.SplitMessage("Summary\n\nThe why.\n\nMore.\n")).IsEqualTo(("Summary", "The why.\n\nMore."));
        await Assert.That(GitChanges.SplitMessage("A summary\r\nover two lines\r\n\r\nThe why.")).IsEqualTo(("A summary over two lines", "The why."));
    }

    // Amending, the ticked files go in the last commit, in its place, with the message given and
    // its author; what else is changed or staged stays so.
    [Test]
    public async Task AmendsTheLastCommit()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var parent = Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "first.txt"), "first");
        Git(repo, "add", ".");
        Git(repo, "commit", "--author=Ada <ada@example.com>", "-m", "First");
        await File.WriteAllTextAsync(Path.Combine(repo, "second.txt"), "second");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "left");
        await File.WriteAllTextAsync(Path.Combine(repo, "staged.txt"), "staged");
        Git(repo, "add", "staged.txt");

        var changes = GitChanges.Read(repo, Cancel.None)!;
        var result = GitChanges.Commit(repo, changes.Files.Where(_ => _.Path == "second.txt").ToList(), false, "First and second", Cancel.None, amend: true);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "rev-parse", "HEAD^")).IsEqualTo(parent);
        await Assert.That(Git(repo, "log", "-1", "--format=%an: %s")).IsEqualTo("Ada: First and second");
        await Assert.That(Git(repo, "show", "--name-only", "--format=", "HEAD").Split('\n')).IsEquivalentTo(["first.txt", "second.txt"]);
        await Assert.That(Git(repo, "diff", "--name-only")).IsEqualTo("tracked.txt");
        await Assert.That(Git(repo, "diff", "--cached", "--name-only")).IsEqualTo("staged.txt");
    }

    // Amending with nothing ticked changes only the message; what is staged stays staged, out
    // of it.
    [Test]
    public async Task AmendsOnlyTheMessage()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var parent = Git(repo, "rev-parse", "HEAD");
        await File.WriteAllTextAsync(Path.Combine(repo, "first.txt"), "first");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "Frist");
        await File.WriteAllTextAsync(Path.Combine(repo, "staged.txt"), "staged");
        Git(repo, "add", "staged.txt");

        var result = GitChanges.Commit(repo, [], false, "First\n\nThe why.", Cancel.None, amend: true);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "rev-parse", "HEAD^")).IsEqualTo(parent);
        await Assert.That(Git(repo, "log", "-1", "--format=%B")).IsEqualTo("First\n\nThe why.");
        await Assert.That(Git(repo, "show", "--name-only", "--format=", "HEAD")).IsEqualTo("first.txt");
        await Assert.That(Git(repo, "diff", "--cached", "--name-only")).IsEqualTo("staged.txt");
    }

    // A line matching the file alone, from the top, what a pattern takes as more escaped.
    [Test]
    public Task IgnoreLine()
    {
        string[] paths = ["bin/out.txt", "[x]*?.txt", "trailing  ", "#hash"];

        return Verify(paths.ToDictionary(_ => $"[{_}]", _ => $"[{GitChanges.IgnoreLine(_)}]"))
            .Snapshot(
                """
                {
                  [#hash]: [/#hash],
                  [bin/out.txt]: [/bin/out.txt],
                  [trailing  ]: [/trailing \ ],
                  [[x]*?.txt]: [/\[x]\*\?.txt]
                }
                """);
    }

    // A line matching every file of a type, wherever it is, and one matching a folder alone,
    // from the top, and only as a folder, each escaped as a file's line is.
    [Test]
    public Task IgnoreExtensionAndFolderLines()
    {
        string[] extensions = [".log", ".[x]*?", ".trailing "];
        string[] folders = ["Source/Deep", "[x]/sp ace "];

        return Verify(
                new
                {
                    extensions = extensions.ToDictionary(_ => $"[{_}]", _ => $"[{GitChanges.IgnoreExtensionLine(_)}]"),
                    folders = folders.ToDictionary(_ => $"[{_}]", _ => $"[{GitChanges.IgnoreFolderLine(_)}]")
                })
            .Snapshot(
                """
                {
                  extensions: {
                    [.log]: [*.log],
                    [.trailing ]: [*.trailing\ ],
                    [.[x]*?]: [*.\[x]\*\?]
                  },
                  folders: {
                    [Source/Deep]: [/Source/Deep/],
                    [[x]/sp ace ]: [/\[x]/sp ace /]
                  }
                }
                """);
    }

    // The extension, from the last dot of the name, as GitHub Desktop takes it, none for a name
    // whose only dot starts or ends it; and the folders a file is in, the nearest first.
    [Test]
    public Task ExtensionAndFoldersOf()
    {
        string[] extensions =
        [
            "out.log",
            "Source/archive.tar.gz",
            "LICENSE",
            ".env",
            "Source/.env",
            "trailing.",
            "folder.d/README"
        ];
        string[] folders =
        [
            "Source/Deep/new.aleph",
            "top.aleph"
        ];

        return Verify(
                new
                {
                    extensions = extensions.ToDictionary(_ => _, _ => GitChanges.ExtensionOf(_) ?? "(none)"),
                    folders = folders.ToDictionary(_ => _, GitChanges.FoldersOf)
                })
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  extensions: {
                    .env: (none),
                    folder.d/README: (none),
                    LICENSE: (none),
                    out.log: .log,
                    Source/.env: (none),
                    Source/archive.tar.gz: .gz,
                    trailing.: (none)
                  },
                  folders: {
                    Source/Deep/new.aleph: [
                      Source/Deep,
                      Source
                    ],
                    top.aleph: []
                  }
                }
                """);
    }

    // Each line as git reads it, at the end of the .gitignore: every .log, wherever it is, but
    // not a name only ending in log; the folder from the top, and all in it, but neither a folder
    // of its name elsewhere nor a file of its name.
    [Test]
    public async Task IgnoreAllOfATypeOrAFolder()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "bin/");
        foreach (var path in (string[]) ["out.log", "Logs/deep.log", "catalog", "Source/Deep/new.aleph", "Source/kept.aleph", "Other/Source/Deep/kept.aleph", "Deep"])
        {
            var file = Path.Combine(repo, path.Replace('/', '\\'));
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            await File.WriteAllTextAsync(file, path);
        }

        GitChanges.AddIgnoreLine(repo, GitChanges.IgnoreExtensionLine(".log"));
        GitChanges.AddIgnoreLine(repo, GitChanges.IgnoreFolderLine("Source/Deep"));
        GitChanges.AddIgnoreLine(repo, GitChanges.IgnoreFolderLine("Deep"));

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, ".gitignore"))).IsEqualTo("bin/\n*.log\n/Source/Deep/\n/Deep/\n");
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Files.Select(_ => _.Path)).IsEquivalentTo([".gitignore", "catalog", "Deep", "Other/Source/Deep/kept.aleph", "Source/kept.aleph"]);
    }

    // Only the files ticked go in the commit, a rename both where it went and where it was, a
    // staged deletion, a file in a new folder, and names a pattern would read otherwise. What
    // else is changed stays changed, what else is staged staged.
    [Test]
    public async Task CommitsOnlyTheTickedFiles()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "moved.txt"), "moved");
        await File.WriteAllTextAsync(Path.Combine(repo, "staged.txt"), "staged");
        await File.WriteAllTextAsync(Path.Combine(repo, "deleted.txt"), "deleted");
        await File.WriteAllTextAsync(Path.Combine(repo, "left.txt"), "left");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "More");

        Git(repo, "mv", "moved.txt", "renamed.txt");
        Git(repo, "rm", "-q", "deleted.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "staged.txt"), "staged, changed");
        Git(repo, "add", "staged.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "left.txt"), "left, changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        Directory.CreateDirectory(Path.Combine(repo, "new"));
        await File.WriteAllTextAsync(Path.Combine(repo, "new", "[x].txt"), "new");
        await File.WriteAllTextAsync(Path.Combine(repo, "-dash.txt"), "dash");

        var changes = GitChanges.Read(repo, Cancel.None)!;
        string[] ticked = ["renamed.txt", "deleted.txt", "tracked.txt", "new/[x].txt", "-dash.txt"];
        var result = GitChanges.Commit(repo, changes.Files.Where(_ => ticked.Contains(_.Path)).ToList(), false, "Some\n\n# kept", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "show", "--name-status", "--format=", "HEAD").Split('\n').Order())
            .IsEquivalentTo(["A\t-dash.txt", "A\tnew/[x].txt", "D\tdeleted.txt", "M\ttracked.txt", "R100\tmoved.txt\trenamed.txt"]);
        await Assert.That(Git(repo, "log", "-1", "--format=%B")).IsEqualTo("Some\n\n# kept");
        await Assert.That(Git(repo, "diff", "--name-only")).IsEqualTo("left.txt");
        await Assert.That(Git(repo, "diff", "--cached", "--name-only")).IsEqualTo("staged.txt");
    }

    // A repository with no commit yet commits what is ticked.
    [Test]
    public async Task CommitsTheFirstCommit()
    {
        using var scratch = new Scratch();
        var repo = scratch.At("Fresh");
        Directory.CreateDirectory(repo);
        Git(repo, "init", "--initial-branch=main");
        Git(repo, "config", "user.name", "Test");
        Git(repo, "config", "user.email", "test@example.com");
        Git(repo, "config", "commit.gpgsign", "false");
        await File.WriteAllTextAsync(Path.Combine(repo, "one.txt"), "one");
        await File.WriteAllTextAsync(Path.Combine(repo, "two.txt"), "two");

        var changes = GitChanges.Read(repo, Cancel.None)!;
        await Assert.That(changes.HasCommits).IsFalse();
        var result = GitChanges.Commit(repo, changes.Files.Where(_ => _.Path == "one.txt").ToList(), false, "First", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "show", "--name-only", "--format=", "HEAD")).IsEqualTo("one.txt");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("?? two.txt");
    }

    // Part way through a merge git commits everything, so the commit does.
    [Test]
    public async Task CommitsAMergeWhole()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "switch", "-q", "-c", "side");
        await File.WriteAllTextAsync(Path.Combine(repo, "side.txt"), "side");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "Side");
        Git(repo, "switch", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "main.txt"), "main");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "Main");
        Git(repo, "merge", "--no-commit", "--no-ff", "side");
        await File.WriteAllTextAsync(Path.Combine(repo, "extra.txt"), "extra");

        var changes = GitChanges.Read(repo, Cancel.None)!;
        await Assert.That(changes.Merging).IsTrue();
        var result = GitChanges.Commit(repo, [changes.Files[0]], changes.Merging, "Merge side", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "rev-list", "--parents", "-n", "1", "HEAD").Split(' ').Length).IsEqualTo(3);
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // A merge left part way by conflicts, as Changes reads it: each file in conflict with how
    // many conflicts are marked in it, the branch merged in, and git's message for the merge,
    // with no description, the conflicts it lists being commented out; one a side deleted has a
    // side to pick.
    [Test]
    public async Task ReadsConflicts()
    {
        using var scratch = new Scratch();
        var repo = await Conflicting(scratch);

        var changes = GitChanges.Read(repo, Cancel.None)!;

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, ".git", "MERGE_MSG"))).Contains("# Conflicts:");
        await Assert.That((changes.Merging, changes.MergingFrom, changes.MergeSummary, changes.MergeDescription, changes.ConflictsLeft)).IsEqualTo((true, "feature", "Merge branch 'feature'", (string?) null, 2));
        await Assert.That(changes.Files.Select(_ => $"{_.Path}: {_.Conflict?.Note}"))
            .IsEquivalentTo(["gone.txt: Pick a side", "tracked.txt: 2 conflicts"]);
        await Assert.That(ChangesPane.MergeBarText(changes)).IsEqualTo("Merging feature into main: 2 conflicted files left. Right-click one to pick a side, or settle its markers in the editor.");
    }

    // Settled in its text, no markers left, a file can go in the commit as it is; one side's
    // file picked, or a deletion, settles it with git; the merge then commits.
    [Test]
    public async Task SettlesConflictsAndCommitsTheMerge()
    {
        using var scratch = new Scratch();
        var repo = await Conflicting(scratch);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled\n");
        var read = GitChanges.Read(repo, Cancel.None)!;
        await Assert.That((read.ConflictsLeft, read.Files.Single(_ => _.Path == "tracked.txt").Settled)).IsEqualTo((1, true));

        var gone = read.Files.Single(_ => _.Path == "gone.txt");
        var deleted = GitChanges.UseSide(repo, gone, ours: false, Cancel.None);
        var settled = GitChanges.Read(repo, Cancel.None)!;

        await Assert.That(deleted.Succeeded).IsTrue();
        await Assert.That(File.Exists(Path.Combine(repo, "gone.txt"))).IsFalse();
        await Assert.That((settled.Conflicted, ChangesPane.MergeBarText(settled))).IsEqualTo((false, "Merging feature into main: no conflicts left. Commit the merge."));

        var commit = GitChanges.Commit(repo, settled.Files, merging: true, "Merge branch 'feature'", Cancel.None);

        await Assert.That(commit.Succeeded).IsTrue();
        await Assert.That(Git(repo, "rev-list", "--parents", "-n", "1", "HEAD").Split(' ').Length).IsEqualTo(3);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("settled\n");
    }

    // A pre-commit hook that rewrites what is being committed and adds it, a formatter say,
    // has the commit hold the files as it left them, and nothing shows as changed after. Git
    // gives such a hook an index of the commit's own, so the repository's kept the files as
    // they were before the hook, and each showed as modified still, staged, after its commit.
    [Test]
    public async Task ACommitAHookRewroteLeavesNothingChanged()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "as  typed\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "as  typed\n");
        await File.WriteAllTextAsync(
            Path.Combine(repo, ".git", "hooks", "pre-commit"),
            "#!/bin/sh\nfor file in tracked.txt new.txt\ndo\n  printf 'formatted\\n' > $file\n  git add $file\ndone\n");
        var read = GitChanges.Read(repo, Cancel.None)!;

        var commit = GitChanges.Commit(repo, read.Files, merging: false, "Formatted", Cancel.None);

        await Assert.That(commit.Succeeded).IsTrue();
        await Assert.That(Git(repo, "show", "HEAD:tracked.txt")).IsEqualTo("formatted");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // A file one side renamed to one name and the other to another is in conflict at each
    // name, with a file from one side only: the other has none there, which is a deletion, as
    // where it deleted it. It was read as having a file on both, so Use the file from the side
    // without one was offered, and failed, git having no version of it to check out.
    [Test]
    public async Task ASideWithNoFileIsADeletion()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "first.txt"), "one\ntwo\nthree\nfour\n");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "First");
        Git(repo, "switch", "-c", "feature");
        Git(repo, "mv", "first.txt", "theirs.txt");
        Git(repo, "commit", "-m", "Theirs");
        Git(repo, "switch", "main");
        Git(repo, "mv", "first.txt", "ours.txt");
        Git(repo, "commit", "-m", "Ours");
        CodeCommands.Git(repo, "merge", "feature");

        var read = GitChanges.Read(repo, Cancel.None)!;
        var ours = read.Files.Single(_ => _.Path == "ours.txt");
        var theirs = read.Files.Single(_ => _.Path == "theirs.txt");
        var deleted = GitChanges.UseSide(repo, ours, ours: false, Cancel.None);
        var kept = GitChanges.UseSide(repo, theirs, ours: false, Cancel.None);

        await Assert.That((ours.Conflict!.OursDeleted, ours.Conflict.TheirsDeleted, ours.Conflict.Manual)).IsEqualTo((false, true, true));
        await Assert.That((theirs.Conflict!.OursDeleted, theirs.Conflict.TheirsDeleted, theirs.Conflict.Manual)).IsEqualTo((true, false, true));
        await Assert.That((deleted.Succeeded, kept.Succeeded)).IsEqualTo((true, true));
        await Assert.That(File.Exists(Path.Combine(repo, "ours.txt"))).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "theirs.txt"))).Contains("three");
    }

    // The branch checked out's file whole, or the branch merged in's, and Mark as resolved
    // taking a file as it is. Each is checked out with the line endings git gives it.
    [Test]
    public async Task UsesEitherSidesFile()
    {
        using var scratch = new Scratch();
        var repo = await Conflicting(scratch);
        var read = GitChanges.Read(repo, Cancel.None)!;
        var tracked = read.Files.Single(_ => _.Path == "tracked.txt");

        var theirs = GitChanges.UseSide(repo, tracked, ours: false, Cancel.None);
        var afterTheirs = await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"));
        var gone = read.Files.Single(_ => _.Path == "gone.txt");
        var ours = GitChanges.UseSide(repo, gone, ours: true, Cancel.None);
        var afterOurs = await File.ReadAllTextAsync(Path.Combine(repo, "gone.txt"));

        await Assert.That((theirs.Succeeded, ours.Succeeded)).IsEqualTo((true, true));
        await Assert.That(afterTheirs.ReplaceLineEndings("\n")).IsEqualTo("feature one\na\nb\nc\nd\nfeature two\n");
        await Assert.That(afterOurs.ReplaceLineEndings("\n")).IsEqualTo("main changed it\n");
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Conflicted).IsFalse();
        await Assert.That(Git(repo, "diff", "--name-only", "--diff-filter=U")).IsEqualTo("");
    }

    // Abort merge puts the branch and its files back as they were before it.
    [Test]
    public async Task AbortsTheMerge()
    {
        using var scratch = new Scratch();
        var repo = await Conflicting(scratch);
        var head = Git(repo, "rev-parse", "HEAD");

        var result = GitChanges.Abort(repo, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Merging).IsFalse();
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);
    }

    // A rebase stopped by conflicts, as git rebase or git pull --rebase from a terminal leaves
    // one, is read as part way: the branch being rebased, what it goes onto, and the file in
    // conflict, the summary not starting as the message of the commit being replayed, which it
    // keeps. Git's sides are named for what they are then, ours what it goes onto and theirs the
    // branch's own commit being replayed, so Use the file from feature takes feature's.
    [Test]
    public async Task ReadsARebase()
    {
        using var scratch = new Scratch();
        var repo = await Rebasing(scratch);

        var changes = GitChanges.Read(repo, Cancel.None)!;
        var tracked = changes.Files.Single(_ => _.Path == "tracked.txt");
        var theirs = GitChanges.UseSide(repo, tracked, ours: false, Cancel.None);

        await Assert.That((changes.Merging, changes.Rebasing, changes.MergeSummary, changes.ConflictsLeft)).IsEqualTo((true, new Rebase("feature", "main"), (string?) null, 1));
        await Assert.That(changes.Files.Select(_ => $"{_.Path}: {_.Kind}")).IsEquivalentTo(["stray.txt: Untracked", "tracked.txt: Conflicted"]);
        await Assert.That(ChangesPane.MergeBarText(changes)).IsEqualTo("Rebasing feature onto main: 1 conflicted file left. Right-click one to pick a side, or settle its markers in the editor.");
        await Assert.That(ChangesPane.SideNames(changes)).IsEqualTo(("main", "feature"));
        await Assert.That(theirs.Succeeded).IsTrue();
        await Assert.That((await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).ReplaceLineEndings("\n")).IsEqualTo("feature\n");
    }

    // Git pull --rebase stopped by conflicts rebases main onto origin's main, which is what it
    // goes onto, by name: main itself stays where it was till the rebase is done.
    [Test]
    public async Task ReadsAPullRebase()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var other = scratch.Clone("Repo", "Other");
        await File.WriteAllTextAsync(Path.Combine(other, "tracked.txt"), "theirs\n");
        Git(other, "commit", "-qam", "Theirs");
        Git(other, "push", "-q", "origin", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "ours\n");
        Git(repo, "commit", "-qam", "Ours");

        var pull = CodeCommands.Git(repo, "pull", "--rebase");
        var changes = GitChanges.Read(repo, Cancel.None)!;

        await Assert.That(pull.Succeeded).IsFalse();
        await Assert.That(changes.Rebasing).IsEqualTo(new("main", "origin/main"));
        await Assert.That(ChangesPane.MergeBarText(changes)).IsEqualTo("Rebasing main onto origin/main: 1 conflicted file left. Right-click one to pick a side, or settle its markers in the editor.");
        await Assert.That(ChangesPane.SideNames(changes)).IsEqualTo(("origin/main", "main"));
    }

    // Committed part way through a rebase, the rebase goes on, rather than a commit being made of
    // its own: the files git tracks, settled, go in the commit being replayed, with its own
    // message, no editor waited for, and the branch, done, is checked out again on top of what
    // it went onto. The file git doesn't track stays out of it, untracked.
    [Test]
    public async Task CommitContinuesARebase()
    {
        using var scratch = new Scratch();
        var repo = await Rebasing(scratch);
        var main = Git(repo, "rev-parse", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled\n");
        var changes = GitChanges.Read(repo, Cancel.None)!;

        var result = GitChanges.Commit(repo, changes.Files, changes.Merging, "Not this", Cancel.None);

        await Assert.That(changes.Conflicted).IsFalse();
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Merging).IsFalse();
        await Assert.That(Git(repo, "symbolic-ref", "--short", "HEAD")).IsEqualTo("feature");
        await Assert.That(Git(repo, "rev-parse", "HEAD^")).IsEqualTo(main);
        await Assert.That(Git(repo, "log", "-1", "--format=%s")).IsEqualTo("Feature");
        await Assert.That(Git(repo, "show", "HEAD:tracked.txt")).IsEqualTo("settled");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("?? stray.txt");
    }

    // The commit being replayed keeps its message whole, the lines starting with # too, an
    // issue's number say, or one with a ; where # has been used: they went as comments of git's,
    // with the conflicts it had listed at the message's end, which still go.
    [Test]
    public async Task CommitContinuingARebaseKeepsTheMessagesOwnLines()
    {
        const string message = "#123 Feature\n\nBody.\n#456 too\n; and this";
        using var scratch = new Scratch();
        var repo = await Rebasing(scratch, message);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled\n");
        var changes = GitChanges.Read(repo, Cancel.None)!;

        var result = GitChanges.Commit(repo, changes.Files, changes.Merging, "Not this", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Merging).IsFalse();
        await Assert.That(Git(repo, "log", "-1", "--format=%B")).IsEqualTo(message);
    }

    // As does a commit being cherry-picked.
    [Test]
    public async Task CommitContinuingACherryPickKeepsTheMessagesOwnLines()
    {
        const string message = "#123 Feature\n\nBody.\n#456 too";
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "switch", "-q", "-c", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "feature\n");
        Git(repo, "commit", "-qam", message);
        Git(repo, "switch", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "main\n");
        Git(repo, "commit", "-qam", "Main");
        var pick = CodeCommands.Git(repo, "cherry-pick", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "settled\n");
        var changes = GitChanges.Read(repo, Cancel.None)!;

        var result = GitChanges.Commit(repo, changes.Files, changes.Merging, "Not this", Cancel.None);

        await Assert.That(pick.Succeeded).IsFalse();
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Merging).IsFalse();
        await Assert.That(Git(repo, "log", "-1", "--format=%B")).IsEqualTo(message);
    }

    // Git is given another comment character only for a message with a line it would take for a
    // comment, the conflicts it listed then taken off the message here, as it would no longer
    // take them off itself. A message with none is left to git as it is, as is one whose lines
    // start with every character there is to pick from.
    [Test]
    public async Task AMessageKeepsItsOwnLinesByAnotherCommentCharacter()
    {
        using var scratch = new Scratch();
        var file = scratch.At("message");

        async Task<(string Options, string Left)> Keeping(string message)
        {
            await File.WriteAllTextAsync(file, message);
            var options = string.Join(' ', GitChanges.KeepingItsOwnLines(file));
            return (options, await File.ReadAllTextAsync(file));
        }

        await Assert.That(await Keeping("Subject\n\n# Conflicts:\n#\ttracked.txt\n")).IsEqualTo(("", "Subject\n\n# Conflicts:\n#\ttracked.txt\n"));
        await Assert.That(await Keeping("#1 Subject\n\nBody\n\n# Conflicts:\n#\ta.txt\n#\tb.txt\n")).IsEqualTo(("-c core.commentChar=;", "#1 Subject\n\nBody\n"));
        await Assert.That(await Keeping(";1 Subject\n\n; Conflicts:\n;\ta.txt\n")).IsEqualTo(("-c core.commentChar=#", ";1 Subject\n"));
        await Assert.That(await Keeping("#1 Subject\n; two\n")).IsEqualTo(("-c core.commentChar=@", "#1 Subject\n; two\n"));
        await Assert.That(await Keeping("Subject\n\nBody\n")).IsEqualTo(("", "Subject\n\nBody\n"));
        await Assert.That(await Keeping("#\n;\n@\n!\n$\n%\n^\n&\n|\n:\n")).IsEqualTo(("", "#\n;\n@\n!\n$\n%\n^\n&\n|\n:\n"));
        await Assert.That(GitChanges.KeepingItsOwnLines(scratch.At("missing"))).IsEmpty();
    }

    // Abort part way through a rebase gives it up, the branch and its files back as they were
    // before it, though a side was picked meanwhile: ours, what it goes onto, main's file.
    [Test]
    public async Task AbortsARebase()
    {
        using var scratch = new Scratch();
        var repo = await Rebasing(scratch);
        var before = Git(repo, "rev-parse", "feature");
        var tracked = GitChanges.Read(repo, Cancel.None)!.Files.Single(_ => _.Path == "tracked.txt");
        var ours = GitChanges.UseSide(repo, tracked, ours: true, Cancel.None);
        var afterOurs = await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"));

        var result = GitChanges.Abort(repo, Cancel.None);

        await Assert.That((ours.Succeeded, afterOurs.ReplaceLineEndings("\n"))).IsEqualTo((true, "main\n"));
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Merging).IsFalse();
        await Assert.That(Git(repo, "symbolic-ref", "--short", "HEAD")).IsEqualTo("feature");
        await Assert.That(Git(repo, "rev-parse", "HEAD")).IsEqualTo(before);
        await Assert.That((await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).ReplaceLineEndings("\n")).IsEqualTo("feature\n");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("?? stray.txt");
    }

    // Main and feature both changed tracked.txt, then feature rebased onto main, as git rebase
    // main from a terminal rebases it, stopped by the conflict, with a file git doesn't track
    // lying about.
    static async Task<string> Rebasing(Scratch scratch, string message = "Feature")
    {
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "switch", "-q", "-c", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "feature\n");
        Git(repo, "commit", "-qam", message);
        Git(repo, "switch", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "main\n");
        Git(repo, "commit", "-qam", "Main");
        Git(repo, "switch", "-q", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "stray.txt"), "stray\n");
        var rebase = CodeCommands.Git(repo, "rebase", "main");
        await Assert.That(rebase.Succeeded).IsFalse();
        return repo;
    }

    // A conflicted file is read a piece at a time for its markers, however big, rather than
    // whole, on every read of the changes; and one with a NUL in it, binary, no further than
    // that, the first of which is near its start.
    [Test]
    public async Task ConflictedFilesAreReadAPieceAtATime()
    {
        using var scratch = new Scratch();
        var repo = await Conflicting(scratch);
        var tracked = Path.Combine(repo, "tracked.txt");
        var line = new string('x', 99) + "\n";
        await using (var writer = new StreamWriter(tracked))
        {
            for (var index = 0; index < 200_000; index++)
            {
                if (index % 70_000 == 0)
                {
                    await writer.WriteAsync("<<<<<<< HEAD\n");
                }

                await writer.WriteAsync(line);
            }
        }

        var (text, textAllocated) = Read(repo);
        await File.WriteAllBytesAsync(tracked, [1, 0, .. Enumerable.Repeat((byte) 'x', 20_000_000)]);
        var (binary, binaryAllocated) = Read(repo);

        await Assert.That(text.Files.Single(_ => _.Path == "tracked.txt").Conflict!.Markers).IsEqualTo(3);
        await Assert.That(binary.Files.Single(_ => _.Path == "tracked.txt").Conflict!.Manual).IsTrue();
        await Assert.That(textAllocated).IsLessThan(4_000_000);
        await Assert.That(binaryAllocated).IsLessThan(4_000_000);
    }

    static (GitChanges Changes, long Allocated) Read(string repo)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        var changes = GitChanges.Read(repo, Cancel.None)!;
        return (changes, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // Markers are counted however the text is read a piece at a time: one across where a piece
    // ends, and a line of only the marker; six of its characters aren't one.
    [Test]
    public async Task CountsMarkersAcrossThePiecesRead()
    {
        var text = new string('x', 4093) + "\n<<<<<<< HEAD\r\n" + new string('y', 5000) + "\n<<<<<<<\n<<<<<< not\n";

        await Assert.That(GitChanges.CountMarkers(text)).IsEqualTo(2);
        await Assert.That(GitChanges.CountMarkers(new StringReader(text))).IsEqualTo(2);
        await Assert.That(GitChanges.CountMarkers(new StringReader(text + "\0"))).IsNull();
    }

    [Test]
    public Task CountsMarkersAndNamesTheBranch()
    {
        string[] texts = ["a\n<<<<<<< HEAD\nb\n=======\nc\n>>>>>>> x\n<<<<<<< HEAD\n", "no <<<<<<< at the start\n"];
        string[] messages = ["Merge remote-tracking branch 'origin/main'", "Merge branch 'feature' of https://example.com/repo", "Revert \"x\""];

        return Verify(
                new
                {
                    markers = texts.ToDictionary(_ => _.Replace("\n", "\\n"), GitChanges.CountMarkers),
                    mergedBranch = messages.ToDictionary(_ => _, _ => GitChanges.MergedBranch(_) ?? "(none)")
                })
            .Snapshot(
                """
                {
                  markers: {
                    a\n<<<<<<< HEAD\nb\n=======\nc\n>>>>>>> x\n<<<<<<< HEAD\n: 2,
                    no <<<<<<< at the start\n: 0
                  },
                  mergedBranch: {
                    Merge branch 'feature' of https://example.com/repo: feature,
                    Merge remote-tracking branch 'origin/main': origin/main,
                    Revert "x": (none)
                  }
                }
                """);
    }

    // Main and feature both changed tracked.txt, twice apart, and feature deleted gone.txt that
    // main changed, then feature merged into main, left part way. Line endings are changed as
    // git for Windows has them unless told otherwise, as CI's does, so git warns of gone.txt's,
    // which is no file in conflict.
    static async Task<string> Conflicting(Scratch scratch)
    {
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "core.autocrlf", "true");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "one\na\nb\nc\nd\ntwo\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "gone.txt"), "gone\n");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "Base");
        Git(repo, "switch", "-q", "-c", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "feature one\na\nb\nc\nd\nfeature two\n");
        Git(repo, "rm", "-q", "gone.txt");
        Git(repo, "commit", "-am", "Feature");
        Git(repo, "switch", "-q", "main");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "main one\na\nb\nc\nd\nmain two\n");
        await File.WriteAllTextAsync(Path.Combine(repo, "gone.txt"), "main changed it\n");
        Git(repo, "commit", "-am", "Main");
        var merge = GitMerging.Merge(repo, "feature", squash: false, Cancel.None);
        await Assert.That(merge.Output).StartsWith("Merging feature left 2 conflicted files, to settle in Changes");
        return repo;
    }

    // Puts tracked files back as committed, takes a staged new file out of the index, and
    // leaves a file git doesn't track to the Recycle Bin, which the pane sends it to.
    [Test]
    public async Task Restore()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "added.txt"), "added");
        Git(repo, "add", "added.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "untracked");

        var changes = GitChanges.Read(repo, Cancel.None)!;
        var result = GitChanges.Restore(repo, changes.Files, changes.HasCommits, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("original");
        await Assert.That(Git(repo, "status", "--porcelain").Split('\n').Order())
            .IsEquivalentTo(["?? untracked.txt"]);
    }

    // A file taken out of the index alone, by git rm --cached, is Deleted, and listed again as
    // not tracked, but still on disk, edited since: putting it back as committed writes over it,
    // so it goes to the Recycle Bin first, once for the two rows. Deleting stands in for that.
    [Test]
    public async Task DiscardRecyclesAFileRemovedFromTheIndexOnly()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        Git(repo, "rm", "--quiet", "--cached", "tracked.txt");
        await File.WriteAllTextAsync(tracked, "edited");
        var files = GitChanges.Read(repo, Cancel.None)!.Files;
        var deleted = files.Where(_ => _.Kind == GitChange.Deleted).ToList();

        var onDisk = GitChanges.OnDisk(repo, deleted);
        var bothRows = GitChanges.OnDisk(repo, files);
        File.Delete(tracked);
        var result = GitChanges.Restore(repo, deleted, hasCommits: true, Cancel.None);

        await Assert.That(files.Select(_ => (_.Path, _.Kind))).IsEquivalentTo([("tracked.txt", GitChange.Deleted), ("tracked.txt", GitChange.Untracked)]);
        await Assert.That(onDisk).IsEquivalentTo([tracked]);
        await Assert.That(bothRows).IsEquivalentTo([tracked]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(tracked)).IsEqualTo("original");
    }

    // Where a rename was from can hold a new file, which putting the rename back writes over.
    [Test]
    public async Task DiscardRecyclesANewFileWhereARenameWasFrom()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        var renamedTo = Path.Combine(repo, "renamed.txt");
        Git(repo, "mv", "tracked.txt", "renamed.txt");
        await File.WriteAllTextAsync(tracked, "new");
        var renamed = GitChanges.Read(repo, Cancel.None)!.Files.Single(_ => _.Kind == GitChange.Renamed);

        var onDisk = GitChanges.OnDisk(repo, [renamed]);
        foreach (var file in onDisk)
        {
            File.Delete(file);
        }

        var result = GitChanges.Restore(repo, [renamed], hasCommits: true, Cancel.None);

        await Assert.That(onDisk).IsEquivalentTo([renamedTo, tracked]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(tracked)).IsEqualTo("original");
        await Assert.That(File.Exists(renamedTo)).IsFalse();
    }

    // The message goes in as typed where commit.cleanup is strip, which takes every line
    // starting with # for a comment: a summary of #123 Fix it had the commit refused, "Aborting
    // commit due to empty commit message", and such a line of the description was dropped.
    [Test]
    public async Task ASummaryStartingWithAHashIsCommittedWhereCommentsAreStripped()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "config", "commit.cleanup", "strip");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        var files = GitChanges.Read(repo, Cancel.None)!.Files;

        var result = GitChanges.Commit(repo, files, merging: false, "#123 Fix it\n\n# not a comment", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "log", "-1", "--format=%B").ReplaceLineEndings("\n").Trim()).IsEqualTo("#123 Fix it\n\n# not a comment");
    }

    // A submodule checked out at another commit than the one recorded is a row like any file's,
    // and its folder is the submodule, not a folder in the way of a file the last commit has:
    // discarding the row leaves it to git, and nothing of it goes to the Recycle Bin. The
    // whole folder went, with whatever was uncommitted in it, and was left empty.
    [Test]
    public async Task DiscardLeavesASubmodulesFolderWhereItIs()
    {
        using var scratch = new Scratch();
        var other = scratch.CreateRepo("Other");
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "-c", "protocol.file.allow=always", "submodule", "add", other, "sub");
        Git(repo, "commit", "-m", "Submodule");
        var sub = Path.Combine(repo, "sub");
        await File.WriteAllTextAsync(Path.Combine(sub, "more.txt"), "more");
        Git(sub, "add", ".");
        Git(sub, "-c", "user.name=Test", "-c", "user.email=test@example.com", "commit", "-m", "More");
        await File.WriteAllTextAsync(Path.Combine(sub, "uncommitted.txt"), "uncommitted");
        var files = GitChanges.Read(repo, Cancel.None)!.Files;

        var onDisk = GitChanges.OnDisk(repo, files);

        await Assert.That(files.Select(_ => _.Path)).IsEquivalentTo(["sub"]);
        await Assert.That(onDisk).IsEmpty();
    }

    // A file deleted, with a folder of its name there since, holding a file git doesn't track,
    // and a file in a folder deleted, with a file of the folder's name there since: git putting
    // either back takes away what is in its way, the folder with all that is in it, and the
    // file, though neither was ticked to discard. Those go to the Recycle Bin first too, the
    // folder whole, once, when the file in it is ticked as well. Deleting stands in for that.
    [Test]
    public async Task DiscardRecyclesWhatIsInTheWayOfAFilePutBack()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        var tracked = Path.Combine(repo, "tracked.txt");
        var folder = Path.Combine(repo, "folder");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "inner.txt"), "inner");
        Git(repo, "add", ".");
        Git(repo, "commit", "-m", "Folder");
        File.Delete(tracked);
        Directory.CreateDirectory(tracked);
        await File.WriteAllTextAsync(Path.Combine(tracked, "new.txt"), "new");
        Directory.Delete(folder, true);
        await File.WriteAllTextAsync(folder, "a file now");
        var files = GitChanges.Read(repo, Cancel.None)!.Files;
        var deleted = files.Where(_ => _.Kind == GitChange.Deleted).ToList();

        var onDisk = GitChanges.OnDisk(repo, deleted);
        var everyRow = GitChanges.OnDisk(repo, files);
        Directory.Delete(tracked, true);
        File.Delete(folder);
        var result = GitChanges.Restore(repo, deleted, hasCommits: true, Cancel.None);

        await Assert.That(files.Select(_ => (_.Path, _.Kind))).IsEquivalentTo([("folder", GitChange.Untracked), ("folder/inner.txt", GitChange.Deleted), ("tracked.txt", GitChange.Deleted), ("tracked.txt/new.txt", GitChange.Untracked)]);
        await Assert.That(onDisk).IsEquivalentTo([folder, tracked]);
        await Assert.That(everyRow).IsEquivalentTo([folder, tracked]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(tracked)).IsEqualTo("original");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(folder, "inner.txt"))).IsEqualTo("inner");
    }

    // Renamed, by git mv or an editor, then edited, a file is Modified, as what is on disk says
    // most of it, and still a rename: committed, where it was goes from the commit, not left in
    // beside it, a copy, its deletion still staged.
    [Test]
    public async Task ARenamedFileEditedSinceIsCommittedAsARename()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "mv", "tracked.txt", "renamed.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "renamed.txt"), "edited");
        var renamed = GitChanges.Read(repo, Cancel.None)!.Files.Single();

        var result = GitChanges.Commit(repo, [renamed], merging: false, "Renamed and edited", Cancel.None);

        await Assert.That(renamed).IsEqualTo(new("renamed.txt", "tracked.txt", GitChange.Modified) {Staged = true, Unstaged = true});
        await Assert.That(ChangeRows.Describe(renamed)).IsEqualTo("renamed.txt, modified, renamed from tracked.txt");
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "ls-tree", "-r", "--name-only", "HEAD")).IsEqualTo("renamed.txt");
        await Assert.That(Git(repo, "show", "HEAD:renamed.txt")).IsEqualTo("edited");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // Discarded, it is back where it was, as committed, not deleted.
    [Test]
    public async Task ARenamedFileEditedSinceIsDiscardedBackWhereItWas()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "mv", "tracked.txt", "renamed.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "renamed.txt"), "edited");
        var renamed = GitChanges.Read(repo, Cancel.None)!.Files.Single();
        foreach (var file in GitChanges.OnDisk(repo, [renamed]))
        {
            File.Delete(file);
        }

        var result = GitChanges.Restore(repo, [renamed], hasCommits: true, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("original");
        await Assert.That(File.Exists(Path.Combine(repo, "renamed.txt"))).IsFalse();
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // Taken out of tracking, by git rm --cached, and ignored, a file is Deleted, still on disk:
    // committed, it goes from the commit, and stays untracked, where commit --only took it back
    // in from disk, the commit holding the .gitignore alone.
    [Test]
    public async Task AFileTakenOutOfTrackingIsCommittedDeleted()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "rm", "--quiet", "--cached", "tracked.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "tracked.txt\n");
        var files = GitChanges.Read(repo, Cancel.None)!.Files;

        var result = GitChanges.Commit(repo, files, merging: false, "Untrack", Cancel.None);

        await Assert.That(files.Select(_ => (_.Path, _.Kind))).IsEquivalentTo([(".gitignore", GitChange.Untracked), ("tracked.txt", GitChange.Deleted)]);
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "ls-tree", "-r", "--name-only", "HEAD")).IsEqualTo(".gitignore");
        await Assert.That(Git(repo, "ls-files")).IsEqualTo(".gitignore");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("original");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // A new file where a renamed one was, not ticked, isn't taken into the rename's commit.
    [Test]
    public async Task ANewFileWhereARenameWasFromStaysOutOfItsCommit()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "mv", "tracked.txt", "renamed.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "new");
        var renamed = GitChanges.Read(repo, Cancel.None)!.Files.Single(_ => _.Kind == GitChange.Renamed);

        var result = GitChanges.Commit(repo, [renamed], merging: false, "Rename", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "ls-tree", "-r", "--name-only", "HEAD")).IsEqualTo("renamed.txt");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("new");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("?? tracked.txt");
    }

    // Renamed only in the case of its name, by git mv, a file is on disk by the name it had too,
    // as Windows finds it by either: committed, it is a rename, where only its removal went in,
    // the file left on disk as one git doesn't track.
    [Test]
    public async Task AFileRenamedOnlyInCaseIsCommittedAsARename()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "mv", "tracked.txt", "Tracked.txt");
        var renamed = GitChanges.Read(repo, Cancel.None)!.Files.Single();

        var result = GitChanges.Commit(repo, [renamed], merging: false, "Rename", Cancel.None);

        await Assert.That(renamed).IsEqualTo(new("Tracked.txt", "tracked.txt", GitChange.Renamed) {Staged = true});
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "ls-tree", "-r", "--name-only", "HEAD")).IsEqualTo("Tracked.txt");
        await Assert.That(Git(repo, "show", "HEAD:Tracked.txt")).IsEqualTo("original");
        await Assert.That(Git(repo, "ls-files")).IsEqualTo("Tracked.txt");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // Not ignored, it is listed again as not tracked, the two rows sharing a tick: ticked, both
    // go, so it is committed as it is on disk, as a new file ticked is.
    [Test]
    public async Task AFileTakenOutOfTrackingAndTickedAsNewIsCommittedAsOnDisk()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "rm", "--quiet", "--cached", "tracked.txt");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "edited");
        var files = GitChanges.Read(repo, Cancel.None)!.Files;

        var result = GitChanges.Commit(repo, files, merging: false, "Edit", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "show", "HEAD:tracked.txt")).IsEqualTo("edited");
        await Assert.That(Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    [Test]
    public async Task Ignore()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, ".gitignore"), "bin/");
        await File.WriteAllTextAsync(Path.Combine(repo, "out.log"), "log");

        GitChanges.Ignore(repo, "out.log");

        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, ".gitignore"))).IsEqualTo("bin/\n/out.log\n");
        await Assert.That(GitChanges.Read(repo, Cancel.None)!.Files.Select(_ => _.Path)).IsEquivalentTo([".gitignore"]);
    }
}
