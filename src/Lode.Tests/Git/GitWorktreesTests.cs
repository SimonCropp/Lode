using Scratch = CodeCommandsTests.Scratch;

/// <summary>
/// A repository's worktrees, as git lists them, counted from the files git keeps, and added,
/// moved and removed, against repositories made for each test.
/// </summary>
public class GitWorktreesTests
{
    // What git worktree list --porcelain -z says, made up: the main worktree, one with a branch,
    // one detached, one locked, one git says is prunable, one whose folder isn't there though
    // git hasn't noticed, then what git warned of after it. Git writes forward slashes.
    [Test]
    public Task Parse()
    {
        using var code = new Scratch();
        foreach (var name in (string[]) ["Lode", "Lode-feature", "Lode-detached", "Lode-locked", "Lode-gone"])
        {
            Directory.CreateDirectory(code.At(name));
        }

        string Folder(string name) =>
            code.At(name).Replace('\\', '/');

        var output = string.Join(
            '\0',
            $"worktree {Folder("Lode")}",
            "HEAD 1111111111111111111111111111111111111111",
            "branch refs/heads/main",
            "",
            $"worktree {Folder("Lode-feature")}",
            "HEAD 2222222222222222222222222222222222222222",
            "branch refs/heads/feature/sign-in",
            "",
            $"worktree {Folder("Lode-detached")}",
            "HEAD 3333333333333333333333333333333333333333",
            "detached",
            "",
            $"worktree {Folder("Lode-locked")}",
            "HEAD 4444444444444444444444444444444444444444",
            "branch refs/heads/locked",
            "locked on a drive not always there",
            "",
            $"worktree {Folder("Lode-gone")}",
            "HEAD 5555555555555555555555555555555555555555",
            "branch refs/heads/gone",
            "prunable gitdir file points to non-existent location",
            "",
            $"worktree {Folder("Lode-deleted")}",
            "HEAD 6666666666666666666666666666666666666666",
            "branch refs/heads/deleted",
            "",
            "\nwarning: something");

        return Verify(
                GitWorktrees.Parse(output)
                    .Select(_ => $"{(_.Main ? "main " : "")}{code.Relative(_.Path)} [{_.CheckedOut}]{(_.Locked ? " locked" : "")}{(_.Missing ? " missing" : "")}"))
            .Snapshot(
                """
                [
                  main Lode [main],
                  Lode-feature [feature/sign-in],
                  Lode-detached [Detached at 3333333],
                  Lode-locked [locked] locked,
                  Lode-gone [gone] missing,
                  Lode-deleted [deleted] missing
                ]
                """);
    }

    // A bare repository's main worktree is its git folder, which has no branch checked out to
    // say, and is there.
    [Test]
    public async Task ParseABareMain()
    {
        using var code = new Scratch();
        var bare = code.At("Bare.git");
        Directory.CreateDirectory(bare);
        var output = $"worktree {bare.Replace('\\', '/')}\0bare\0\0";

        var worktrees = GitWorktrees.Parse(output);

        await Assert.That(worktrees.Single()).IsEqualTo(new(bare, null, null, Main: true));
    }

    // The repository itself, then those added to it, in the order of their git folders, from it
    // or from any of them, with what each has checked out, or the commit it is detached at.
    [Test]
    public async Task ReadsTheMainWorktreeThenThoseAdded()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var feature = code.At("Feature");
        var detached = code.At("Detached");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);
        Scratch.Git(repo, "worktree", "add", "--detach", detached);
        var head = Scratch.Git(repo, "rev-parse", "HEAD");

        var fromMain = GitWorktrees.Read(repo, Cancel.None);
        var fromFeature = GitWorktrees.Read(feature, Cancel.None);

        await Assert.That(fromMain.Error).IsNull();
        await Assert.That(fromMain.Worktrees.Select(_ => (code.Relative(_.Path), _.Branch, _.Main, _.Missing)))
            .IsEquivalentTo<IEnumerable<(string, string? Branch, bool Main, bool Missing)>, (string, string?, bool, bool)>(
                [
                    ("Repo", "main", true, false),
                    ("Detached", null, false, false),
                    ("Feature", "feature", false, false)
                ],
                CollectionOrdering.Matching);
        await Assert.That(fromMain.Worktrees[1].CheckedOut).IsEqualTo($"Detached at {head[..7]}");
        await Assert.That(fromFeature.Worktrees.Select(_ => code.Relative(_.Path)))
            .IsEquivalentTo(["Repo", "Detached", "Feature"], CollectionOrdering.Matching);
        await Assert.That(fromMain.At(feature)?.Name).IsEqualTo("Feature");
        await Assert.That(fromMain.Main?.Name).IsEqualTo("Repo");
    }

    // A repository reached through a link, a junction here, as a code folder kept on another
    // drive is: git has each worktree's folder, and writes where a worktree's git folder is,
    // with the link followed. Each is listed as it is reached, so the one asked from is among
    // them, a worktree's main one is the repository as it is reached, the two share the one git
    // folder by name, and a branch says the worktree it is in as that is reached.
    [Test]
    public async Task ThroughALinkEachIsAsItIsReached()
    {
        using var code = new Scratch();
        using var links = new Scratch();
        code.CreateRepo("Repo");
        var link = await FolderLinksTests.Junction(links.At("Code"), code.Root);
        var repo = Path.Combine(link, "Repo");
        var feature = Path.Combine(link, "Feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);

        var fromMain = GitWorktrees.Read(repo, Cancel.None);
        var fromFeature = GitWorktrees.Read(feature, Cancel.None);
        var branches = GitBranches.Read(repo, Cancel.None).All.ToDictionary(_ => _.Name);

        await Assert.That(fromMain.Worktrees.Select(_ => Path.GetRelativePath(link, _.Path)))
            .IsEquivalentTo(["Repo", "Feature"], CollectionOrdering.Matching);
        await Assert.That(fromFeature.Worktrees.Select(_ => Path.GetRelativePath(link, _.Path)))
            .IsEquivalentTo(["Repo", "Feature"], CollectionOrdering.Matching);
        await Assert.That(fromMain.At(repo)?.Main).IsTrue();
        await Assert.That(fromFeature.At(feature)?.Branch).IsEqualTo("feature");
        await Assert.That(Path.GetRelativePath(link, GitWorktrees.MainFolder(feature))).IsEqualTo("Repo");
        await Assert.That(GitWorktrees.IsAdded(repo)).IsFalse();
        await Assert.That(GitWorktrees.IsAdded(feature)).IsTrue();
        await Assert.That(CodeCommands.SharedDirectory(feature)).IsEqualTo(CodeCommands.SharedDirectory(repo));
        await Assert.That(CodeCommands.SharingRepository([repo, feature]).Select(_ => string.Join(',', _))).IsEquivalentTo(["0,1"]);
        await Assert.That(Path.GetRelativePath(link, branches["feature"].Worktree!)).IsEqualTo("Feature");
    }

    // Its folder deleted by hand, git still counts it, and its branch as checked out, till it is
    // removed.
    [Test]
    public async Task OneWhoseFolderHasGoneIsMissing()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var gone = code.At("Gone");
        Scratch.Git(repo, "worktree", "add", "-b", "gone", gone);
        Directory.Delete(gone, recursive: true);

        var worktree = GitWorktrees.Read(repo, Cancel.None).Worktrees[1];

        await Assert.That((worktree.Name, worktree.Branch, worktree.Missing)).IsEqualTo(("Gone", "gone", true));
    }

    [Test]
    public async Task OutsideARepositoryItSaysWhy()
    {
        using var code = new Scratch();

        var listing = GitWorktrees.Read(code.Root, Cancel.None);

        await Assert.That(listing.Worktrees).IsEmpty();
        await Assert.That(listing.Error).Contains("not a git repository");
    }

    // One, then one more for each added, from the repository or any of its worktrees, a missing
    // one among them, as git lists them.
    [Test]
    public async Task Counts()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var alone = GitWorktrees.Count(repo);
        var feature = code.At("Feature");
        var gone = code.At("Gone");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);
        Scratch.Git(repo, "worktree", "add", "-b", "gone", gone);
        Directory.Delete(gone, recursive: true);

        await Assert.That(alone).IsEqualTo(1);
        await Assert.That(GitWorktrees.Count(repo)).IsEqualTo(3);
        await Assert.That(GitWorktrees.Count(feature)).IsEqualTo(3);
        await Assert.That(GitWorktrees.Count(code.Root)).IsEqualTo(1);
    }

    // The folder the shared .git is in, from the repository or any of its worktrees.
    [Test]
    public async Task FindsTheMainFolder()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var feature = code.At("Feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);

        await Assert.That(GitWorktrees.MainFolder(repo)).IsEqualTo(repo);
        await Assert.That(GitWorktrees.MainFolder(feature)).IsEqualTo(repo);
        await Assert.That(GitWorktrees.MainFolder(code.Root)).IsEqualTo(code.Root);
    }

    // One added, but not the main one, a submodule, or a folder that isn't a repository.
    [Test]
    public async Task TellsAWorktreeAdded()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var feature = code.At("Feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);
        Directory.CreateDirectory(Path.Combine(repo, ".git", "modules", "lib"));
        var submodule = Path.Combine(repo, "lib");
        Directory.CreateDirectory(submodule);
        await File.WriteAllTextAsync(Path.Combine(submodule, ".git"), "gitdir: ../.git/modules/lib\n");
        (string Folder, string Path)[] folders =
        [
            ("a worktree added", feature),
            ("the main one", repo),
            ("a submodule", submodule),
            ("no repository", code.Root)
        ];

        await Verify(folders.ToDictionary(_ => _.Folder, _ => GitWorktrees.IsAdded(_.Path)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a worktree added: true,
                  the main one: false,
                  a submodule: false,
                  no repository: false
                }
                """);
    }

    // Read from the files, for the status bar's menu: the main one, one added, and one locked.
    [Test]
    public async Task OfTheFolderShown()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var feature = code.At("Feature");
        var locked = code.At("Locked");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);
        Scratch.Git(repo, "worktree", "add", "-b", "locked", locked);
        Scratch.Git(repo, "worktree", "lock", locked);
        var state = new GitState("feature", null, 0, 0, []);

        var main = GitWorktrees.Of(repo, null);
        var added = GitWorktrees.Of(feature, state);
        var isLocked = GitWorktrees.Of(locked, null);

        await Assert.That((main.Main, main.Locked)).IsEqualTo((true, false));
        await Assert.That((added.Main, added.Locked, added.Branch, added.Name)).IsEqualTo((false, false, "feature", "Feature"));
        await Assert.That((isLocked.Main, isLocked.Locked)).IsEqualTo((false, true));
    }

    [Test]
    public async Task NamesAFolderForABranch()
    {
        await Assert.That(GitWorktrees.FolderFor(@"C:\Code\Lode", "feature/sign-in")).IsEqualTo(@"C:\Code\Lode-feature-sign-in");
        await Assert.That(GitBranches.WorktreeFolder(@"C:\Code\Lode", new("origin/fix", true, null, false))).IsEqualTo(@"C:\Code\Lode-fix");
    }

    // Beside the main worktree, though asked from another.
    [Test]
    public async Task ANewWorktreesFolderIsBesideTheMainOne()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var nested = code.At("Repo", ".claude", "worktrees", "agent");
        Scratch.Git(repo, "worktree", "add", "-b", "agent", nested);

        var folder = GitBranches.WorktreeFolder(nested, new("feature", false, null, false));

        await Assert.That(code.Relative(folder)).IsEqualTo("Repo-feature");
    }

    // A new branch, at the commit checked out where git ran, with what is uncommitted left
    // where it is.
    [Test]
    public async Task AddsOneWithANewBranch()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "new.txt"), "new");
        var folder = code.At("Repo-fix");

        var result = GitWorktrees.AddWithNewBranch(repo, "fix", folder, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(folder, "branch", "--show-current")).IsEqualTo("fix");
        await Assert.That(Scratch.Git(folder, "rev-parse", "HEAD")).IsEqualTo(Scratch.Git(repo, "rev-parse", "HEAD"));
        await Assert.That(File.Exists(Path.Combine(folder, "new.txt"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(repo, "new.txt"))).IsTrue();
    }

    // Renamed, with its branch and changes, run from the main worktree.
    [Test]
    public async Task MovesOne()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var from = code.At("Feature");
        var to = code.At("Renamed");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", from);
        await File.WriteAllTextAsync(Path.Combine(from, "new.txt"), "new");

        var result = GitWorktrees.Move(repo, from, to, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Directory.Exists(from)).IsFalse();
        await Assert.That(File.Exists(Path.Combine(to, "new.txt"))).IsTrue();
        await Assert.That(Scratch.Git(to, "branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(GitWorktrees.Read(repo, Cancel.None).Worktrees.Select(_ => code.Relative(_.Path)))
            .IsEquivalentTo(["Repo", "Renamed"], CollectionOrdering.Matching);
    }

    // A worktree of a repository with a submodule is removed where nothing in it is uncommitted:
    // git refuses every such worktree unless forced, "working trees containing submodules
    // cannot be moved or removed", so one could be deleted only once it had a change to lose.
    // With something uncommitted, it is still refused.
    [Test]
    public async Task RemovesACleanOneOfARepositoryWithASubmodule()
    {
        using var code = new Scratch();
        var other = code.CreateRepo("Other");
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "-c", "protocol.file.allow=always", "submodule", "add", other, "sub");
        Scratch.Git(repo, "commit", "-m", "Submodule");
        var clean = code.At("Clean");
        var changed = code.At("Changed");
        Scratch.Git(repo, "worktree", "add", "-b", "clean", clean);
        Scratch.Git(repo, "worktree", "add", "-b", "changed", changed);
        Scratch.Git(clean, "-c", "protocol.file.allow=always", "submodule", "update", "--init");
        Scratch.Git(changed, "-c", "protocol.file.allow=always", "submodule", "update", "--init");
        await File.WriteAllTextAsync(Path.Combine(changed, "new.txt"), "new");
        var git = CodeCommands.GitToItsEnd(repo, Cancel.None, "worktree", "remove", "--", clean);

        var removed = GitWorktrees.Remove(repo, clean, force: false, Cancel.None);
        var kept = GitWorktrees.Remove(repo, changed, force: false, Cancel.None);

        await Assert.That(git.Output).Contains("containing submodules");

        await Assert.That(removed.Succeeded).IsTrue();
        await Assert.That(Directory.Exists(clean)).IsFalse();
        await Assert.That(kept.Succeeded).IsFalse();
        await Assert.That(File.Exists(Path.Combine(changed, "new.txt"))).IsTrue();
    }

    // A worktree, its submodule checked out, in a repository with one: the submodule's
    // repository is in the worktree's own git folder, Repo\.git\worktrees\Feature\modules\sub,
    // which is deleted with the worktree.
    static string WithASubmodule(Scratch code, out string repo)
    {
        var other = code.CreateRepo("Other");
        repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "-c", "protocol.file.allow=always", "submodule", "add", other, "sub");
        Scratch.Git(repo, "commit", "-m", "Submodule");
        var folder = code.At("Feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", folder);
        Scratch.Git(folder, "-c", "protocol.file.allow=always", "submodule", "update", "--init");
        Scratch.Identify(Path.Combine(folder, "sub"));
        return folder;
    }

    static string OnlyIn(string name) =>
        $"Its submodule {name} has commits, or a stash, that none of its remotes has, which would be lost with it. Push them from {name}, then delete it.";

    // A commit made in a worktree's submodule, and recorded in the worktree, leaves its status
    // clean, so it was forced, the submodule's repository going with it: the branch stayed, at a
    // commit naming one of the submodule's that was nowhere any more. It stays, forced or not,
    // and says why, till the submodule's commit is pushed.
    [Test]
    public async Task KeepsOneWhoseSubmoduleHasACommitNoRemoteHas()
    {
        using var code = new Scratch();
        var folder = WithASubmodule(code, out var repo);
        var submodule = Path.Combine(folder, "sub");
        await File.WriteAllTextAsync(Path.Combine(submodule, "new.txt"), "new");
        Scratch.Git(submodule, "add", "new.txt");
        Scratch.Git(submodule, "commit", "-m", "Only here");
        var commit = Scratch.Git(submodule, "rev-parse", "HEAD");
        Scratch.Git(folder, "commit", "-am", "The submodule's commit");
        await Assert.That(Scratch.Git(folder, "status", "--porcelain")).IsEmpty();

        var kept = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);
        var keptForced = GitWorktrees.Remove(repo, folder, force: true, Cancel.None);

        await Assert.That((kept.Succeeded, kept.Output)).IsEqualTo((false, OnlyIn("sub")));
        await Assert.That((keptForced.Succeeded, keptForced.Output)).IsEqualTo((false, OnlyIn("sub")));
        await Assert.That(Scratch.Git(submodule, "cat-file", "-t", commit)).IsEqualTo("commit");

        Scratch.Git(submodule, "push", "origin", "HEAD:refs/heads/pushed");
        var removed = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That(removed.Succeeded).IsTrue();
        await Assert.That(Directory.Exists(folder)).IsFalse();
        await Assert.That(Scratch.Git(code.At("Other"), "cat-file", "-t", commit)).IsEqualTo("commit");
    }

    // So does one whose submodule has a stash, which no remote has, and which the worktree's
    // status says nothing of.
    [Test]
    public async Task KeepsOneWhoseSubmoduleHasAStash()
    {
        using var code = new Scratch();
        var folder = WithASubmodule(code, out var repo);
        var submodule = Path.Combine(folder, "sub");
        await File.WriteAllTextAsync(Path.Combine(submodule, "tracked.txt"), "changed");
        Scratch.Git(submodule, "stash");
        await Assert.That(Scratch.Git(folder, "status", "--porcelain")).IsEmpty();

        var kept = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That((kept.Succeeded, kept.Output)).IsEqualTo((false, OnlyIn("sub")));
        await Assert.That(Scratch.Git(submodule, "stash", "list")).IsNotEmpty();
    }

    // And one whose submodule isn't checked out any more, deinitialized: its repository, and the
    // commit made in it, are still in the worktree's git folder.
    [Test]
    public async Task KeepsOneWhoseSubmoduleIsNotCheckedOutButHasACommitNoRemoteHas()
    {
        using var code = new Scratch();
        var folder = WithASubmodule(code, out var repo);
        var submodule = Path.Combine(folder, "sub");
        await File.WriteAllTextAsync(Path.Combine(submodule, "new.txt"), "new");
        Scratch.Git(submodule, "add", "new.txt");
        Scratch.Git(submodule, "commit", "-m", "Only here");
        Scratch.Git(folder, "commit", "-am", "The submodule's commit");
        Scratch.Git(folder, "submodule", "deinit", "--force", "sub");
        await Assert.That(Scratch.Git(folder, "status", "--porcelain")).IsEmpty();

        var kept = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That((kept.Succeeded, kept.Output)).IsEqualTo((false, OnlyIn("sub")));
        await Assert.That(Directory.Exists(folder)).IsTrue();
    }

    // A change in a submodule keeps its worktree, though the config says to leave submodules
    // out of a status, which then says the worktree has nothing to commit.
    [Test]
    public async Task KeepsOneWhoseSubmoduleHasAChangeTheConfigLeavesOutOfStatus()
    {
        using var code = new Scratch();
        var folder = WithASubmodule(code, out var repo);
        Scratch.Git(repo, "config", "diff.ignoreSubmodules", "all");
        var changed = Path.Combine(folder, "sub", "tracked.txt");
        await File.WriteAllTextAsync(changed, "changed");
        await Assert.That(Scratch.Git(folder, "status", "--porcelain")).IsEmpty();

        var kept = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That(kept.Succeeded).IsFalse();
        await Assert.That(await File.ReadAllTextAsync(changed)).IsEqualTo("changed");
    }

    // The repositories that go with a worktree: its submodule's, in the worktree's git folder,
    // and one cloned by hand into a folder of the worktree and committed as a submodule is,
    // which keeps its own. One of those with a commit no remote has keeps the worktree too.
    [Test]
    public async Task ARepositoryClonedIntoAWorktreeIsOneOfItsSubmodules()
    {
        using var code = new Scratch();
        var folder = WithASubmodule(code, out var repo);
        var cloned = Path.Combine(folder, "lib");
        Scratch.Git(folder, "clone", code.At("Other"), cloned);
        Scratch.Identify(cloned);
        Scratch.Git(folder, "add", "lib");
        Scratch.Git(folder, "commit", "-m", "A repository cloned here");

        var submodules = GitWorktrees.SubmoduleRepositories(folder, Cancel.None);

        await Assert.That(submodules.Error).IsNull();
        await Assert.That(submodules.Repositories.Select(_ => (_.Name, code.Relative(_.Repository))))
            .IsEquivalentTo<IEnumerable<(string, string)>, (string, string)>(
                [
                    ("sub", "Repo/.git/worktrees/Feature/modules/sub"),
                    ("lib", "Feature/lib/.git")
                ],
                CollectionOrdering.Matching);

        await File.WriteAllTextAsync(Path.Combine(cloned, "new.txt"), "new");
        Scratch.Git(cloned, "add", "new.txt");
        Scratch.Git(cloned, "commit", "-m", "Only here");
        Scratch.Git(folder, "commit", "-am", "The cloned repository's commit");

        var kept = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That((kept.Succeeded, kept.Output)).IsEqualTo((false, OnlyIn("lib")));
    }

    // Renamed to its own name in another case, Feature to feature: the folder there already
    // is itself, which git would move it into, and can't, "failed to move ... Invalid
    // argument". It goes by way of a name nothing has.
    [Test]
    public async Task MovesOneToItsNameInAnotherCase()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var from = code.At("Feature");
        var to = code.At("feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", from);
        await File.WriteAllTextAsync(Path.Combine(from, "new.txt"), "new");

        var result = GitWorktrees.Move(repo, from, to, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Directory.GetDirectories(code.Root, "feature").Select(code.Relative)).IsEquivalentTo(["feature"]);
        await Assert.That(File.Exists(Path.Combine(to, "new.txt"))).IsTrue();
        await Assert.That(Scratch.Git(to, "branch", "--show-current")).IsEqualTo("feature");
    }

    // Renamed to the name of a folder already there, it stays where it is, and says why: git
    // moves a worktree into a folder that is there, as mv does, rather than to it, so it went
    // inside the other folder, Other\Feature, a repository's say, with the tab sent to Other.
    [Test]
    public async Task OneIsNotMovedIntoAFolderAlreadyThere()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var from = code.At("Feature");
        var to = code.At("Other");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", from);
        Directory.CreateDirectory(to);
        await File.WriteAllTextAsync(Path.Combine(to, "kept.txt"), "kept");

        var result = GitWorktrees.Move(repo, from, to, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).IsEqualTo("There is a folder named Other there already.");
        await Assert.That(Directory.GetFileSystemEntries(to).Select(code.Relative)).IsEquivalentTo(["Other/kept.txt"]);
        await Assert.That(Scratch.Git(from, "branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(GitWorktrees.Read(repo, Cancel.None).Worktrees.Select(_ => code.Relative(_.Path)))
            .IsEquivalentTo(["Repo", "Feature"], CollectionOrdering.Matching);
    }

    // Git won't lose what isn't committed unless made to. Removed, its folder goes and its
    // branch stays.
    [Test]
    public async Task RemovesOne()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var clean = code.At("Clean");
        var changed = code.At("Changed");
        Scratch.Git(repo, "worktree", "add", "-b", "clean", clean);
        Scratch.Git(repo, "worktree", "add", "-b", "changed", changed);
        await File.WriteAllTextAsync(Path.Combine(changed, "new.txt"), "new");

        var removed = GitWorktrees.Remove(repo, clean, force: false, Cancel.None);
        var refused = GitWorktrees.Remove(repo, changed, force: false, Cancel.None);
        var stillThere = Directory.Exists(changed);
        var forced = GitWorktrees.Remove(repo, changed, force: true, Cancel.None);

        await Assert.That(removed.Succeeded).IsTrue();
        await Assert.That(Directory.Exists(clean)).IsFalse();
        await Assert.That(refused.Succeeded).IsFalse();
        await Assert.That(stillThere).IsTrue();
        await Assert.That(forced.Succeeded).IsTrue();
        await Assert.That(Directory.Exists(changed)).IsFalse();
        await Assert.That(GitWorktrees.Count(repo)).IsEqualTo(1);
        await Assert.That(Scratch.Git(repo, "branch", "--list", "clean", "changed", "--format=%(refname:short)").Split('\n').Select(_ => _.Trim()))
            .IsEquivalentTo(["changed", "clean"]);
    }

    // One whose folder has gone is forgotten, so its branch can be checked out again.
    [Test]
    public async Task RemovesAMissingOne()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var gone = code.At("Gone");
        Scratch.Git(repo, "worktree", "add", "-b", "gone", gone);
        Directory.Delete(gone, recursive: true);

        var result = GitWorktrees.Remove(repo, gone, force: false, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(GitWorktrees.Count(repo)).IsEqualTo(1);
        Scratch.Git(repo, "switch", "gone");
        await Assert.That(Scratch.Git(repo, "branch", "--show-current")).IsEqualTo("gone");
    }

    // One whose folder has gone still has its submodule's repository, kept by git in the main
    // worktree's git folder, which git deletes as it forgets the worktree, unforced. With a
    // commit no remote has it stays, saying where that is kept, till the commit is pushed from
    // there.
    [Test]
    public async Task KeepsAMissingOneWhoseSubmoduleHasACommitNoRemoteHas()
    {
        using var code = new Scratch();
        var folder = WithASubmodule(code, out var repo);
        var submodule = Path.Combine(folder, "sub");
        await File.WriteAllTextAsync(Path.Combine(submodule, "new.txt"), "new");
        Scratch.Git(submodule, "add", "new.txt");
        Scratch.Git(submodule, "commit", "-m", "Only here");
        var commit = Scratch.Git(submodule, "rev-parse", "HEAD");
        var kept = Scratch.Git(submodule, "rev-parse", "--absolute-git-dir");
        Directory.Delete(folder, recursive: true);

        var result = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("Its submodule sub has commits, or a stash, that none of its remotes has");
        await Assert.That(result.Output).Contains("as its folder has gone, then remove it.");
        await Assert.That(GitWorktrees.Count(repo)).IsEqualTo(2);
        await Assert.That(Scratch.Git(repo, "--git-dir", kept, "--work-tree", kept, "cat-file", "-t", commit)).IsEqualTo("commit");

        Scratch.Git(repo, "--git-dir", kept, "--work-tree", kept, "push", "origin", $"{commit}:refs/heads/pushed");
        var removed = GitWorktrees.Remove(repo, folder, force: false, Cancel.None);

        await Assert.That(removed.Succeeded).IsTrue();
        await Assert.That(GitWorktrees.Count(repo)).IsEqualTo(1);
        await Assert.That(Scratch.Git(code.At("Other"), "cat-file", "-t", commit)).IsEqualTo("commit");
    }

    // As the one before, its repository reached through a link: git names the worktree, in
    // the files it keeps for it, with the link followed, and the one asked about is as it is
    // reached, which is the same worktree, so its submodule's commit stays.
    [Test]
    public async Task KeepsAMissingOneReachedThroughALinkWhoseSubmoduleHasACommitNoRemoteHas()
    {
        using var code = new Scratch();
        using var links = new Scratch();
        var folder = WithASubmodule(code, out _);
        var submodule = Path.Combine(folder, "sub");
        await File.WriteAllTextAsync(Path.Combine(submodule, "new.txt"), "new");
        Scratch.Git(submodule, "add", "new.txt");
        Scratch.Git(submodule, "commit", "-m", "Only here");
        Directory.Delete(folder, recursive: true);
        var link = await FolderLinksTests.Junction(links.At("Code"), code.Root);
        var repo = Path.Combine(link, "Repo");
        var gone = GitWorktrees.Read(repo, Cancel.None).Worktrees.Single(_ => _.Missing);

        var result = GitWorktrees.Remove(repo, gone.Path, force: false, Cancel.None);

        await Assert.That(Path.GetRelativePath(link, gone.Path)).IsEqualTo("Feature");
        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("Its submodule sub has commits, or a stash, that none of its remotes has");
        await Assert.That(GitWorktrees.Count(repo)).IsEqualTo(2);
    }

    // Both readers count them, the main one and the one added alike.
    [Test]
    public async Task TheStateCountsThem()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var alone = (GitState.FromGit(repo, Cancel.None)!.Worktrees, InProcessState.FromFiles(repo, Cancel.None)!.Worktrees);
        var feature = code.At("Feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);

        await Assert.That(alone).IsEqualTo((1, 1));
        await Assert.That(GitState.FromGit(repo, Cancel.None)!.Worktrees).IsEqualTo(2);
        await Assert.That(InProcessState.FromFiles(repo, Cancel.None)!.Worktrees).IsEqualTo(2);
        await Assert.That(GitState.FromGit(feature, Cancel.None)!.Worktrees).IsEqualTo(2);
        await Assert.That(InProcessState.FromFiles(feature, Cancel.None)!.Worktrees).IsEqualTo(2);
    }

    // A branch checked out in another worktree says which, so switching to it goes there; the
    // one checked out here doesn't.
    [Test]
    public async Task BranchesSayTheWorktreeTheyAreCheckedOutIn()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var feature = code.At("Feature");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", feature);
        Scratch.Git(repo, "branch", "free");

        var listing = GitBranches.Read(repo, Cancel.None);
        var fromFeature = GitBranches.Read(feature, Cancel.None);
        var branches = listing.All.ToDictionary(_ => _.Name);
        var fromThere = fromFeature.All.ToDictionary(_ => _.Name);

        await Assert.That(branches["main"].Worktree).IsNull();
        await Assert.That(branches["free"].Worktree).IsNull();
        await Assert.That(code.Relative(branches["feature"].Worktree!)).IsEqualTo("Feature");
        await Assert.That(code.Relative(fromThere["main"].Worktree!)).IsEqualTo("Repo");
        await Assert.That(fromThere["feature"].Worktree).IsNull();
    }

    // The listing's own, for tests made up: the fifth field, where it is, is the worktree's
    // folder, empty for none, and the one checked out here has none.
    [Test]
    public async Task ParsesTheWorktreeOfEachBranch()
    {
        var refs = string.Join(
            '\n',
            "*\0refs/heads/main\0\0100\0C:/Code/Lode",
            " \0refs/heads/feature\0\0200\0C:/Code/Lode-feature",
            " \0refs/heads/free\0\0300\0",
            " \0refs/heads/old\0\0400");

        var listing = GitBranches.Parse(refs, null, "", "");
        var branches = listing.All.ToDictionary(_ => _.Name, _ => _.Worktree);

        await Assert.That(listing.Current).IsEqualTo("main");
        await Assert.That(branches["main"]).IsNull();
        await Assert.That(branches["feature"]).IsEqualTo(@"C:\Code\Lode-feature");
        await Assert.That(branches["free"]).IsNull();
        await Assert.That(branches["old"]).IsNull();
    }
}
