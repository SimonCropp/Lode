/// <summary>
/// The Git menu's commands, run by the git installed on a repository made for the test, whose
/// origin is a bare one beside it: what each asks first, what it leaves in the repository and on
/// origin, and what it says where there is nothing for it to do.
/// </summary>
// One at a time, with every other test that runs a command for real: each is in the log of
// commands the process shares, which is used on one thread.
[NotInParallel(nameof(ActionLog))]
public class GitCommandTests
{
    const string pullRequestPage = "https://github.com/lode-tests/work/compare/feature?expand=1";

    // Of two items with one key AppKit runs the first it comes to, whatever the other says
    // beside its title.
    [Test]
    public async Task NoTwoItemsOfTheMenuBarHaveTheSameKey()
    {
        var shared = MenuBar.Build()
            .Where(_ => _.Key.Length > 0)
            .GroupBy(_ => (_.Key, _.KeyModifiers))
            .Where(_ => _.Count() > 1)
            .Select(_ => string.Join(" and ", _.Select(item => item.Title)))
            .ToList();

        await Assert.That(string.Join(" | ", shared)).IsEqualTo("");
    }

    [Test]
    public async Task TheGitMenuHasEveryGitCommand()
    {
        var items = MenuBar.Build();
        var git = items.FindIndex(_ => _.Title == "Git");

        var titles = items
            .Where(_ => _.Parent == git)
            .Select(Title);

        await Assert.That(string.Join(" | ", titles))
            .IsEqualTo("Fetch | Pull | Push | - | Commit… | Stash All Changes… | - | Switch Branch… | New Branch… | Worktrees… | - | Merge into Current Branch… | Squash and Merge into Current Branch… | Rebase Current Branch… | Clean Up Branches… | - | Sync Fork | Switch to Default Branch | Update from Default Branch | - | Tag… | Create Pull Request | - | Discard All Changes…");

        static string Title(MenuEntry entry)
        {
            if (entry.Separator)
            {
                return "-";
            }

            return entry.Title;
        }
    }

    [Test]
    public async Task OutsideARepositoryACommandSaysSo()
    {
        using var window = TestWindow.Open();
        window.Click("docs", clicks: 2);

        window.Run(Browser.Command.Push);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “docs” isn’t in a git repository"]);
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Push is for a folder in one. Once Settings has a code folder, it is for every repository in a folder of that too.");
    }

    [Test]
    public async Task PushCommitsWhatIsUncommittedFirst()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("readme.md", "Changed");
        await repo.Write("new.txt", "New");
        window.Head.PromptAnswers.Enqueue("Reworded the readme");

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Commit and Push [refs or cleanup]"]);
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Commits all changes in “work”, including 1 new file, and pushes to origin.");
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Reworded the readme\nInitial");
        await Assert.That(await repo.AtOrigin("show", "--format=", "--name-only", "main")).IsEqualTo("new.txt\nreadme.md");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
        await Assert.That(window.Svg()).Contains("Push done");
    }

    [Test]
    public async Task PushWithNothingUncommittedAsksNothing()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Commit("more.txt", "More", "Second");

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Second\nInitial");
    }

    [Test]
    public async Task PushPublishesABranchOriginHasNot()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Git("switch", "--quiet", "--create", "feature");
        await repo.Commit("feature.txt", "Feature", "On feature");

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "-1", "feature")).IsEqualTo("On feature");
        await Assert.That(await repo.Git("rev-parse", "--abbrev-ref", "feature@{upstream}")).IsEqualTo("origin/feature");
    }

    [Test]
    public async Task PushGivenNoMessageCommitsNothing()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("readme.md", "Changed");

        // The prompt cancelled, which is what the head answers with none queued.
        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Commit and Push [refs or cleanup]"]);
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo(" M readme.md");
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Initial");
    }

    // Nothing is asked as a command ends, as on Windows: its line in the Actions panel says how
    // it went, and stays where it failed.
    [Test]
    public async Task APushOriginRefusesSaysSoOnItsLine()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        await repo.Commit("mine.txt", "Mine", "Mine");

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(window.Status).IsEqualTo("Push failed");
        var drawn = window.Svg();
        await Assert.That(drawn).Contains("Push – work");
        await Assert.That(drawn).Contains("Refused: pull first");
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Theirs\nInitial");
        await Assert.That(repo.Has("theirs.txt")).IsFalse();
    }

    // What can be done about it is a button of its details: the second, after OK.
    [Test]
    public async Task APushOriginRefusesOffersToPullFirstFromItsLine()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        await repo.Commit("mine.txt", "Mine", "Mine");
        window.Run(Browser.Command.Push);
        await window.GitDone();
        window.Head.AskAnswers.Enqueue(1);

        window.Click("Push – work");
        await window.ActionsDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Push – work"]);
        await Assert.That(window.Head.Messages[^1]).StartsWith("Refused: pull first\n\nwork: FAILED");
        var subjects = (await repo.AtOrigin("log", "--format=%s", "main")).Split('\n');
        await Assert.That(subjects).Contains("Mine");
        await Assert.That(subjects).Contains("Theirs");

        // The line that offered it has gone with its one offer taken up, the pull's in its
        // place, and the folder is read again with what was pulled, though the pull was not
        // started from the window's own commands.
        var drawn = window.Svg();
        await Assert.That(drawn).DoesNotContain("Push – work");
        await Assert.That(drawn).Contains("Git pull and push – work");
        await Assert.That(window.Names).Contains("theirs.txt");
    }

    [Test]
    public async Task DiscardPutsBackWhatChangedOnceAsked()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("readme.md", "Changed");
        await repo.Write("stray.txt", "Stray");
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.Discard);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: Discard every uncommitted change in “work”?",
            "trash: readme.md",
            "trash: stray.txt"
        ]);
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("As committed");
        await Assert.That(repo.Has("stray.txt")).IsFalse();
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo("");
    }

    [Test]
    public async Task DiscardLeftAtCancelChangesNothing()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("readme.md", "Changed");

        // Cancel is the first button, so it is what Return picks.
        window.Run(Browser.Command.Discard);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Discard every uncommitted change in “work”?"]);
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Changed");
    }

    [Test]
    public async Task DiscardInAFolderLeavesTheRestOfTheRepository()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Commit("src/app.cs", "As committed", "Added the app");
        await repo.Write("src/app.cs", "Changed");
        await repo.Write("readme.md", "Changed");
        window.Browser.Open([Path.Combine(repo.Folder, "src")]);
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.Discard);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: Discard every uncommitted change in “src” in “work”?",
            "trash: app.cs"
        ]);
        await Assert.That(await repo.Read("src/app.cs")).IsEqualTo("As committed");
        await Assert.That(await repo.Read("readme.md")).IsEqualTo("Changed");
    }

    [Test]
    public async Task DiscardWithNothingChangedSaysSo()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.Discard);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Nothing to discard"]);
    }

    // The files go to the Trash part way through, which the test holds shut to catch it there.
    [Test]
    public async Task ACommandWaitsForTheOneUnderWayInItsRepository()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("stray.txt", "Stray");
        window.Head.AskAnswers.Enqueue(1);
        using var gate = new ManualResetEventSlim();
        window.Head.TrashGate = gate;

        window.Run(Browser.Command.Discard);
        var during = window.Svg();
        window.Run(Browser.Command.Fetch);
        gate.Set();
        await window.GitDone();

        await Assert.That(during).Contains("Discard – work: Running…");
        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: Discard every uncommitted change in “work”?",
            "ask: Discard is still under way in “work”",
            "trash: stray.txt"
        ]);
        await Assert.That(window.Svg()).Contains("Discard done");
    }

    [Test]
    public async Task TagOffersTheOneAfterTheLatestAndPushesIt()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Git("tag", "-m", "1.2.3", "1.2.3");
        await repo.Git("push", "--quiet", "origin", "1.2.3");
        await repo.Commit("more.txt", "More", "Second");
        window.Head.PromptAnswers.Enqueue("1.2.4");

        window.Run(Browser.Command.Tag);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Tag [1.2.4]"]);
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Tags the commit checked out in “work”, and pushes the tag to origin. Commits not yet pushed go with it.");
        await Assert.That(await repo.AtOrigin("tag", "--list")).IsEqualTo("1.2.3\n1.2.4");
        // The commit tagged went with its tag, onto origin's branch.
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "-1", "main")).IsEqualTo("Second");
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "-1", "1.2.4")).IsEqualTo("Second");
    }

    [Test]
    public async Task TagGivenNoNameTagsNothing()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);

        window.Run(Browser.Command.Tag);
        await window.GitDone();

        // With no tag before it there is none to offer the next of.
        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Tag []"]);
        await Assert.That(await repo.Git("tag", "--list")).IsEqualTo("");
    }

    [Test]
    public async Task TagSaysUncommittedChangesArentInIt()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);
        window.File("work/stray.txt", 10);

        window.Run(Browser.Command.Tag);
        await window.GitDone();

        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Tags the commit checked out in “work”, and pushes the tag to origin. Uncommitted changes aren’t in the tag.");
    }

    [Test]
    public async Task SyncForkIsForAFork()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.SyncFork);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: “work” isn’t a fork"]);
    }

    [Test]
    public async Task SyncForkBringsInWhatUpstreamHasAndPushesIt()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.MakeFork();
        await repo.CommitAtUpstream("theirs.txt", "Theirs");

        window.Run(Browser.Command.SyncFork);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(repo.Has("theirs.txt")).IsTrue();
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Theirs\nInitial");
        await Assert.That(window.Svg()).Contains("Sync fork done");
    }

    [Test]
    public async Task SwitchToDefaultBranchChecksItOut()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Git("switch", "--quiet", "--create", "feature");

        window.Run(Browser.Command.SwitchToDefault);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("main");
    }

    [Test]
    public async Task OnTheDefaultBranchThereIsNoneToSwitchToOrUpdateFrom()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.SwitchToDefault);
        window.Run(Browser.Command.UpdateFromDefault);

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: Already on the default branch",
            "ask: Already on the default branch"
        ]);
        await Assert.That(window.Head.Messages).IsEquivalentTo(
        [
            "“work” has it checked out.",
            "Pull brings it up to date."
        ]);
    }

    [Test]
    public async Task UpdateFromDefaultBranchMergesWhatOriginsHas()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Git("switch", "--quiet", "--create", "feature");
        await repo.Commit("feature.txt", "Feature", "On feature");
        await repo.CommitAtOrigin("theirs.txt", "Theirs");

        window.Run(Browser.Command.UpdateFromDefault);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await repo.Git("branch", "--show-current")).IsEqualTo("feature");
        await Assert.That(repo.Has("theirs.txt")).IsTrue();
        await Assert.That(repo.Has("feature.txt")).IsTrue();
    }

    [Test]
    public async Task CreatePullRequestOpensThePageForABranchOriginHas()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.OnGitHub();
        await repo.Git("switch", "--quiet", "--create", "feature");
        await repo.Commit("feature.txt", "Feature", "On feature");
        await repo.Git("push", "--quiet", "--set-upstream", "origin", "feature");

        window.Run(Browser.Command.PullRequest);

        await Assert.That(window.Head.Log).IsEquivalentTo([$"open: {pullRequestPage}"]);
    }

    [Test]
    public async Task ABranchOriginHasNotIsPushedBeforeItsPullRequest()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.OnGitHub();
        await repo.Git("switch", "--quiet", "--create", "feature");
        await repo.Commit("feature.txt", "Feature", "On feature");

        // Push, Then Create is the first button.
        window.Run(Browser.Command.PullRequest);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: feature isn’t on origin yet",
            $"open: {pullRequestPage}"
        ]);
        await Assert.That(await repo.AtOrigin("log", "--format=%s", "-1", "feature")).IsEqualTo("On feature");
    }

    [Test]
    public async Task ABranchLeftUnpushedHasNoPullRequestPageOpened()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.OnGitHub();
        await repo.Git("switch", "--quiet", "--create", "feature");
        await repo.Commit("feature.txt", "Feature", "On feature");
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.PullRequest);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: feature isn’t on origin yet"]);
        await Assert.That(await repo.AtOrigin("branch", "--list", "--format=%(refname:short)")).IsEqualTo("main");
    }

    [Test]
    public async Task WithOriginOnNoSiteCreatePullRequestSaysSo()
    {
        using var window = TestWindow.Open();
        await TestRepo.In(window);

        window.Run(Browser.Command.PullRequest);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Create pull request"]);
        await Assert.That(window.Head.Messages[^1]).StartsWith("Origin isn't on GitHub");
    }
}
