using static CodeCommandsTests;

/// <summary>
/// Submodules brought along to the commits recorded for them by Sync fork, a pull and a switch,
/// for real, in throwaway repositories in the temp folder, with bare ones standing in for each
/// origin.
/// </summary>
public class GitSubmodulesTests
{
    // Library, a repository of its own, added to Repo as the submodule library, committed and
    // pushed to Repo's origin; and Clone, a clone of that with the submodule checked out.
    // Gives Clone.
    static string CloneWithLibrary(Scratch code)
    {
        var repo = code.CreateRepo("Repo");
        AddLibrary(code, repo);
        var clone = code.Clone("Repo", "Clone");
        CheckOutLibrary(clone);
        return clone;
    }

    // Library, a repository of its own, added to repo as the submodule library, committed and
    // pushed to repo's origin.
    static void AddLibrary(Scratch code, string repo)
    {
        code.CreateRepo("Library");
        Scratch.Git(repo, "-c", "protocol.file.allow=always", "submodule", "add", "-q", code.Origin("Library").Replace('\\', '/'), "library");
        Scratch.Git(repo, "commit", "-m", "Library");
        Scratch.Git(repo, "push", "-q", "origin", "main");
    }

    // Checks the submodule out, and lets git fetch it from where the tests keep it, a folder,
    // which git submodule update does only where told it may.
    static void CheckOutLibrary(string repo)
    {
        Scratch.Git(repo, "-c", "protocol.file.allow=always", "submodule", "update", "--init", "-q");
        Scratch.Git(Path.Combine(repo, "library"), "config", "protocol.file.allow", "always");
    }

    // A commit made to Library and pushed, which repo's library is then checked out at, and
    // that committed in repo. Gives the commit.
    static string MoveLibraryOn(Scratch code, string repo)
    {
        var library = code.At("Library");
        File.WriteAllText(Path.Combine(library, "new.txt"), "new");
        Scratch.Git(library, "add", "new.txt");
        Scratch.Git(library, "commit", "-m", "New");
        Scratch.Git(library, "push", "-q", "origin", "main");
        var commit = Scratch.Git(library, "rev-parse", "HEAD");

        var submodule = Path.Combine(repo, "library");
        Scratch.Git(submodule, "fetch", "-q");
        Scratch.Git(submodule, "checkout", "-q", commit);
        Scratch.Git(repo, "add", "library");
        Scratch.Git(repo, "commit", "-m", "Library moved on");
        return commit;
    }

    static string Head(string repo) =>
        Scratch.Git(repo, "rev-parse", "HEAD");

    static GitBranches.Branch Local(string name) =>
        new(name, false, null, false);

    // The submodule comes along to the commit pulled, fetched, where it was left at the one it
    // had, listed as changed.
    [Test]
    public async Task PullChecksTheSubmoduleOutAtTheCommitPulled()
    {
        using var code = new Scratch();
        var clone = CloneWithLibrary(code);
        var repo = code.At("Repo");
        var moved = MoveLibraryOn(code, repo);
        Scratch.Git(repo, "push", "-q", "origin", "main");

        var result = (await CodeCommands.Pull([clone])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).Contains("Submodule path 'library': checked out");
        await Assert.That(Head(Path.Combine(clone, "library"))).IsEqualTo(moved);
        await Assert.That(Scratch.Git(clone, "status", "--porcelain")).IsEmpty();
    }

    // One checked out at a commit of its own, to try something say, is left there.
    [Test]
    public async Task PullLeavesASubmoduleAtAnotherCommit()
    {
        using var code = new Scratch();
        var clone = CloneWithLibrary(code);
        var library = Path.Combine(clone, "library");
        Scratch.Identify(library);
        await File.WriteAllTextAsync(Path.Combine(library, "mine.txt"), "mine");
        Scratch.Git(library, "add", "mine.txt");
        Scratch.Git(library, "commit", "-m", "Mine");
        var mine = Head(library);
        var repo = code.At("Repo");
        MoveLibraryOn(code, repo);
        Scratch.Git(repo, "push", "-q", "origin", "main");

        var result = (await CodeCommands.Pull([clone])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Head(library)).IsEqualTo(mine);
    }

    // Upstream moving its submodule on, the fork's comes along, as upstream's merged in has it.
    [Test]
    public async Task SyncForkChecksTheSubmoduleOutAtTheCommitUpstreamHas()
    {
        using var code = new Scratch();
        var fork = code.CreateFork("Repo");
        var upstream = code.At("RepoUpstream");
        AddLibrary(code, upstream);
        await CodeCommands.SyncFork([fork]);
        CheckOutLibrary(fork);
        var moved = MoveLibraryOn(code, upstream);
        Scratch.Git(upstream, "push", "-q", "origin", "main");

        var result = (await CodeCommands.SyncFork([fork])).Single();

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Head(Path.Combine(fork, "library"))).IsEqualTo(moved);
        await Assert.That(Scratch.Git(fork, "status", "--porcelain")).IsEmpty();
    }

    // Each way, the submodule is checked out at the commit the branch switched to has for it.
    [Test]
    public async Task SwitchingChecksTheSubmoduleOutAtTheCommitTheBranchHas()
    {
        using var code = new Scratch();
        var clone = CloneWithLibrary(code);
        var library = Path.Combine(clone, "library");
        var onMain = Head(library);
        Scratch.Git(clone, "switch", "-q", "-c", "feature");
        var onFeature = MoveLibraryOn(code, clone);

        var toMain = GitBranches.Switch(clone, "feature", Local("main"), leave: false, Cancel.None);
        var atMain = Head(library);
        var toFeature = GitBranches.Switch(clone, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(toMain.Succeeded).IsTrue();
        await Assert.That(atMain).IsEqualTo(onMain);
        await Assert.That(toFeature.Succeeded).IsTrue();
        await Assert.That(Head(library)).IsEqualTo(onFeature);
        await Assert.That(Scratch.Git(clone, "status", "--porcelain")).IsEmpty();
    }
}
