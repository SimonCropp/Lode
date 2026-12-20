using ModelContextProtocol;

/// <summary>
/// Clean up branches as MCP tools, against the clone BranchCleanupTests makes, with a branch for
/// each way one can stand, in a scratch code folder: which look done with, and why, then those
/// named deleted, and those Clean up branches wouldn't list refused.
/// </summary>
public class BranchToolsTests
{
    static BranchTools Tools(string? codeFolder, TimeProvider? time = null, int staleDays = 90) =>
        new(
            new(
                () => new()
                {
                    CodeDirectory = codeFolder,
                    BranchStaleDays = staleDays
                },
                time ?? TimeProvider.System));

    static string Git(string repo, params string[] arguments) =>
        CodeCommandsTests.Scratch.Git(repo, arguments);

    // A branch as the tests show it: all but the day it was committed to, which a test can't fix.
    static string Describe(BranchTools.StaleBranch branch) =>
        $"{branch.Name}: {branch.FromDefault}; suggested {branch.Suggested}, {branch.Why}; loses {branch.LosesCommits}; remote {branch.RemoteToDelete ?? "none"}";

    static IEnumerable<BranchTools.StaleBranch> Branches(BranchTools.StaleBranches listing) =>
        listing.Repositories.SelectMany(_ => _.Branches);

    // Merged, squashed, and gone from origin look done with, whatever their age. The rest, each
    // committed to just now, are counted, as is nothing only on origin. The repository's worktree
    // shares its branches, so it is read once.
    [Test]
    public async Task ListsThoseThatLookDoneWithInTheCodeFolder()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await BranchCleanupTests.Repo(code);

        var listing = await Tools(code.Root).ListStaleBranches();

        await Assert.That(listing.Folder).IsEqualTo(code.Root);
        await Assert.That(listing.StaleDays).IsEqualTo(90);
        await Assert.That(listing.NotSuggestedLeftOut).IsEqualTo(3);
        await Assert.That(listing.RemoteOnlyLeftOut).IsEqualTo(0);
        var repository = listing.Repositories.Single();
        await Assert.That(repository.Repository).IsEqualTo(repo);
        await Assert.That(repository.DefaultBranch).IsEqualTo("main");
        await Assert.That(repository.Error).IsNull();
        await Assert.That(repository.Branches.All(_ => Regex.IsMatch(_.LastCommit!, @"^\d{4}-\d{2}-\d{2}$"))).IsTrue();
        await Assert.That(repository.Branches.Select(Describe)).IsEquivalentTo(
            [
                "gone: 1 commit, 1 file; suggested True, Deleted from origin; loses True; remote none",
                "merged: Merged; suggested True, Merged into main; loses False; remote none",
                "squashed: Changes merged; suggested True, Its changes are already in main, likely squash-merged; loses False; remote none"
            ]);
    }

    // The rest too, each saying why it doesn't look done with.
    [Test]
    public async Task IncludeAllSaysWhyTheRestDont()
    {
        using var code = new CodeCommandsTests.Scratch();
        await BranchCleanupTests.Repo(code);

        var listing = await Tools(code.Root).ListStaleBranches(includeAll: true);

        await Assert.That(listing.NotSuggestedLeftOut).IsEqualTo(0);
        await Assert.That(Branches(listing).Where(_ => !_.Suggested).Select(Describe)).IsEquivalentTo(
            [
                "ahead: 2 commits, 2 files; suggested False, Committed to within 3 months; loses True; remote origin/ahead",
                "local: 1 commit, 1 file; suggested False, Committed to within 3 months; loses True; remote none",
                "pushed: 1 commit, 1 file; suggested False, Committed to within 3 months; loses False; remote origin/pushed"
            ]);
    }

    // Stale after, from Lode's options, unless the call gives another: a year on, pushed, which
    // origin has every commit of, is stale after three months, but not after two years. Ahead,
    // with a commit not pushed, and local, never pushed, never look done with by their age.
    [Test]
    public async Task StaleAfterIsLodesUnlessGiven()
    {
        using var code = new CodeCommandsTests.Scratch();
        await BranchCleanupTests.Repo(code);
        var tools = Tools(code.Root, new Clock(DateTimeOffset.UtcNow.AddYears(1)));

        var byOption = await tools.ListStaleBranches(includeAll: true);
        var given = await tools.ListStaleBranches(staleDays: 730, includeAll: true);

        await Assert.That(byOption.StaleDays).IsEqualTo(90);
        await Assert.That(Branches(byOption).Where(_ => _.Name is "ahead" or "local" or "pushed").Select(_ => $"{_.Name}: {_.Suggested}, {_.Why}")).IsEquivalentTo(
            [
                "ahead: False, No commits in 3 months, but 1 commit isn't pushed",
                "local: False, No commits in 3 months, but never published",
                "pushed: True, No commits in 3 months, and origin has every one"
            ]);
        await Assert.That(given.StaleDays).IsEqualTo(730);
        await Assert.That(Branches(given).Single(_ => _.Name == "pushed").Why).IsEqualTo("Committed to within 2 years");
    }

    // Origin's branches no local branch tracks are counted, unweighed, unless asked for, then
    // listed by their remote name, which deleting from the remote deletes.
    [Test]
    public async Task RemoteOnlyBranchesAreCountedUnlessAskedFor()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await BranchCleanupTests.Repo(code);
        Git(repo, "push", "origin", "main:refs/heads/spare");
        Git(repo, "fetch", "origin");
        var tools = Tools(code.Root);

        var counted = await tools.ListStaleBranches();
        var listed = await tools.ListStaleBranches(includeRemoteOnly: true);

        await Assert.That(counted.RemoteOnlyLeftOut).IsEqualTo(1);
        await Assert.That(Branches(counted).Any(_ => _.Name == "origin/spare")).IsFalse();
        await Assert.That(listed.RemoteOnlyLeftOut).IsEqualTo(0);
        await Assert.That(Describe(Branches(listed).Single(_ => _.Name == "origin/spare"))).IsEqualTo(
            "origin/spare: Merged; suggested True, Merged into main; loses False; remote origin/spare");
    }

    [Test]
    public async Task WithoutACodeFolderAFolderIsAskedFor()
    {
        var thrown = await Assert.That(() => Tools(null).ListStaleBranches()).Throws<McpException>();

        await Assert.That(thrown!.Message).StartsWith("No code folder is chosen in Lode's Options");
    }

    [Test]
    public async Task AFolderHoldingNoRepositoryIsSaidSo()
    {
        using var code = new CodeCommandsTests.Scratch();
        var empty = code.At("Empty");
        Directory.CreateDirectory(empty);

        var thrown = await Assert.That(() => Tools(code.Root).ListStaleBranches(empty)).Throws<McpException>();

        await Assert.That(thrown!.Message).IsEqualTo($"{empty} is no git repository, and holds none, up to two levels down.");
    }

    // Those Clean up branches lists are deleted, here only, git saying the commit each was at,
    // whether they look done with or not: pushed is still on origin. The default branch, the one
    // checked out, the one another worktree has, and one that isn't there, are refused, each
    // with why, and left.
    [Test]
    public async Task DeletesThoseNamedRefusingTheRest()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await BranchCleanupTests.Repo(code);

        var deleted = await BranchTools.DeleteBranches(
            [
                new(repo, "merged"),
                new(repo, "squashed"),
                new(repo, "pushed"),
                new(repo, "main"),
                new(repo, "current"),
                new(repo, "worktree"),
                new(repo, "nosuch")
            ]);

        await Assert.That(deleted.Summary).IsEqualTo("3 branches deleted");
        var inRepo = deleted.Repositories.Single();
        await Assert.That(inRepo.Repository).IsEqualTo(repo);
        await Assert.That(inRepo.Succeeded).IsTrue();
        await Assert.That(inRepo.Output).Contains("Deleted branch merged (was ");
        await Assert.That(inRepo.Output).Contains("Deleted branch pushed (was ");
        await Assert.That(deleted.Refused.Select(_ => $"{_.Name}: {_.Why.Split(',')[0]}")).IsEquivalentTo(
            [
                "main: Kept for good",
                "current: Kept for good",
                "worktree: Kept for good",
                "nosuch: No branch of that name. Names are case sensitive"
            ]);
        await Assert.That(Git(repo, "branch", "--list", "merged", "squashed", "pushed")).IsEmpty();
        await Assert.That(Git(repo, "branch", "--list", "main", "current", "worktree")).IsNotEmpty();
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin", "pushed")).IsNotEmpty();
    }

    // From the remote too, only when asked: a branch only on origin is refused without it, then
    // deleted from there with it, as is pushed's own branch on origin, once it is deleted here.
    [Test]
    public async Task FromRemoteDeletesThemThereToo()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await BranchCleanupTests.Repo(code);
        Git(repo, "push", "origin", "main:refs/heads/spare");
        Git(repo, "fetch", "origin");

        var refused = await BranchTools.DeleteBranches([new(repo, "origin/spare")]);
        var deleted = await BranchTools.DeleteBranches([new(repo, "origin/spare"), new(repo, "pushed")], fromRemote: true);

        await Assert.That(refused.Summary).IsEqualTo("Nothing deleted");
        await Assert.That(refused.Refused.Single().Why).IsEqualTo("A remote branch, which can only be deleted from the remote: pass fromRemote.");
        await Assert.That(deleted.Summary).IsEqualTo("2 branches deleted, 2 from the remote too");
        await Assert.That(deleted.Refused).IsEmpty();
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin", "spare", "pushed")).IsEmpty();
        await Assert.That(Git(repo, "branch", "--list", "pushed")).IsEmpty();
    }

    [Test]
    public async Task ARepositoryThatIsntOneIsRefused()
    {
        using var code = new CodeCommandsTests.Scratch();
        var folder = code.At("NotARepository");
        Directory.CreateDirectory(folder);

        var thrown = await Assert.That(() => BranchTools.DeleteBranches([new(folder, "feature")])).Throws<McpException>();

        await Assert.That(thrown!.Message).StartsWith($"{folder} isn't a git repository");
    }
}
