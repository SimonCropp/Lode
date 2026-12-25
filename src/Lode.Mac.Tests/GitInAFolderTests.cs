/// <summary>
/// The Git menu's commands in a folder of the code folder that is in no repository: each is for
/// every repository in it, as one action of the Actions panel, run by the git installed on
/// repositories made for the test.
/// </summary>
// One at a time, with every other test that runs a command for real: each is in the log of
// commands the process shares, which is used on one thread.
[NotInParallel(nameof(ActionLog))]
public class GitInAFolderTests
{
    // A code folder, code, shown in a tab: two repositories in it, each with an origin of its
    // own, and a folder that is no repository.
    static async Task<(TestRepo Alpha, TestRepo Beta)> Code(TestWindow window)
    {
        var alpha = await TestRepo.Under(window, "code", "alpha");
        var beta = await TestRepo.Under(window, "code", "beta");
        window.Folder("code/notes");
        Show(window, "code");
        return (alpha, beta);
    }

    // Makes a folder of the test's the code folder, and shows it in a tab.
    static void Show(TestWindow window, string code)
    {
        var folder = Path.Combine(window.Root, code);
        window.Settings.CodeDirectory = folder;
        window.Browser.Open([folder]);
    }

    [Test]
    public async Task FetchInAFolderOfRepositoriesFetchesEach()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.CommitAtOrigin("theirs.txt", "Theirs");
        await beta.CommitAtOrigin("theirs.txt", "Theirs");

        window.Run(Browser.Command.Fetch);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await alpha.Git("log", "--format=%s", "-1", "origin/main")).IsEqualTo("Theirs");
        await Assert.That(await beta.Git("log", "--format=%s", "-1", "origin/main")).IsEqualTo("Theirs");

        // One action, named for the folder the repositories are in.
        var drawn = window.Svg();
        await Assert.That(drawn).Contains("Fetch – code");
        await Assert.That(drawn).Contains("2 repositories done");
        await Assert.That(window.Status).IsEqualTo("Fetch done");
    }

    [Test]
    public async Task PullInAFolderOfRepositoriesPullsEach()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.CommitAtOrigin("theirs.txt", "Theirs");
        await beta.CommitAtOrigin("theirs.txt", "Theirs");

        window.Run(Browser.Command.Pull);
        await window.GitDone();

        await Assert.That(alpha.Has("theirs.txt")).IsTrue();
        await Assert.That(beta.Has("theirs.txt")).IsTrue();
        await Assert.That(window.Svg()).Contains("Pull – code");
    }

    [Test]
    public async Task PushInAFolderOfRepositoriesCommitsAndPushesEach()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.Write("readme.md", "Changed");
        await alpha.Write("new.txt", "New");
        await beta.Commit("more.txt", "More", "Second");
        window.Head.PromptAnswers.Enqueue("Both");

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["prompt: Commit and Push [refs or cleanup]"]);
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Commits all changes in the 2 repositories in “code”, including 1 new file, and pushes each to origin.");
        await Assert.That(await alpha.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Both\nInitial");
        await Assert.That(await beta.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Second\nInitial");
    }

    // One repository's push goes unasked. Several are asked about first, as on Windows: a key
    // pressed in the code folder would otherwise push every one of them.
    [Test]
    public async Task PushInAFolderWithNothingUncommittedAsksFirst()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.Commit("more.txt", "More", "Second");
        await beta.Commit("more.txt", "More", "Second");

        // Push is the first button, which is what the head presses with none queued.
        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: Push the 2 repositories in “code” to origin?"]);
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Nothing is uncommitted, so only what is committed goes: alpha, beta.");
        await Assert.That(await alpha.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Second\nInitial");
        await Assert.That(await beta.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Second\nInitial");
    }

    [Test]
    public async Task PushInAFolderLeftAtCancelPushesNothing()
    {
        using var window = TestWindow.Open();
        var (alpha, _) = await Code(window);
        await alpha.Commit("more.txt", "More", "Second");
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(await alpha.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Initial");
        await Assert.That(window.Svg()).DoesNotContain("Actions");
    }

    [Test]
    public async Task DiscardInAFolderOfRepositoriesDiscardsInEach()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.Write("readme.md", "Changed");
        await beta.Write("stray.txt", "Stray");
        window.Head.AskAnswers.Enqueue(1);

        window.Run(Browser.Command.Discard);
        await window.GitDone();

        await Assert.That(window.Head.Log).Contains("ask: Discard every uncommitted change in the 2 repositories in “code”?");
        await Assert.That(window.Head.Messages[0]).StartsWith("In alpha, beta. ");
        await Assert.That(await alpha.Read("readme.md")).IsEqualTo("As committed");
        await Assert.That(beta.Has("stray.txt")).IsFalse();
        await Assert.That(await alpha.Git("status", "--porcelain")).IsEqualTo("");
        await Assert.That(await beta.Git("status", "--porcelain")).IsEqualTo("");
    }

    // Only the forks among them, a fork being one with an upstream remote.
    [Test]
    public async Task SyncForkInAFolderIsForTheForksInIt()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.MakeFork();
        await alpha.CommitAtUpstream("theirs.txt", "Theirs");

        window.Run(Browser.Command.SyncFork);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(alpha.Has("theirs.txt")).IsTrue();
        await Assert.That(beta.Has("theirs.txt")).IsFalse();
        await Assert.That(window.Svg()).Contains("Sync fork – code");
    }

    [Test]
    public async Task SyncForkInAFolderWithNoForksSaysSoOnItsLine()
    {
        using var window = TestWindow.Open();
        await Code(window);

        window.Run(Browser.Command.SyncFork);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(window.Svg()).Contains("No forks: no repository has an upstream remote");
    }

    [Test]
    public async Task SwitchToDefaultBranchInAFolderSwitchesEach()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.Git("switch", "--quiet", "--create", "feature");
        await beta.Git("switch", "--quiet", "--create", "other");

        window.Run(Browser.Command.SwitchToDefault);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await alpha.Git("branch", "--show-current")).IsEqualTo("main");
        await Assert.That(await beta.Git("branch", "--show-current")).IsEqualTo("main");
    }

    // The folder holding one repository is that repository's: its action is named for it, and
    // nothing is asked that one repository isn't asked.
    [Test]
    public async Task AFolderHoldingOneRepositoryIsRunAsThatRepository()
    {
        using var window = TestWindow.Open();
        var alpha = await TestRepo.Under(window, "code", "alpha");
        await alpha.Commit("more.txt", "More", "Second");
        Show(window, "code");

        window.Run(Browser.Command.Push);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEmpty();
        await Assert.That(await alpha.AtOrigin("log", "--format=%s", "main")).IsEqualTo("Second\nInitial");
        await Assert.That(window.Svg()).Contains("Push – alpha");
    }

    [Test]
    public async Task AFolderOfTheCodeFolderWithNoRepositoriesSaysSo()
    {
        using var window = TestWindow.Open();
        await Code(window);
        window.Click("notes", clicks: 2);

        window.Run(Browser.Command.Fetch);

        await Assert.That(window.Head.Log).IsEquivalentTo(["ask: No git repositories in “notes”"]);
    }

    // Only in the code folder is a folder looked in for repositories: anywhere else it is a
    // folder that is in none.
    [Test]
    public async Task OutsideTheCodeFolderAFolderIsNotLookedInForRepositories()
    {
        using var window = TestWindow.Open();
        await Code(window);
        window.Browser.Open([window.Root]);

        window.Run(Browser.Command.Fetch);

        await Assert.That(window.Head.Log[^1]).EndsWith("isn’t in a git repository");
        await Assert.That(window.Head.Messages[^1]).IsEqualTo("Fetch is for a folder in one, or for a folder of the code folder, where it is for every repository in it.");
    }

    // Tag and Create pull request are for one repository: a folder of them has no one commit to
    // tag, nor one branch to make a pull request from.
    [Test]
    public async Task TagAndCreatePullRequestAreForOneRepository()
    {
        using var window = TestWindow.Open();
        await Code(window);

        window.Run(Browser.Command.Tag);
        window.Run(Browser.Command.PullRequest);

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "ask: “code” isn’t in a git repository",
            "ask: “code” isn’t in a git repository"
        ]);
        await Assert.That(window.Head.Messages).IsEquivalentTo(
        [
            "Tag is for a folder in one.",
            "Create pull request is for a folder in one."
        ]);
    }

    // A repository's own folder in the code folder is the one repository still, with the others
    // beside it left alone.
    [Test]
    public async Task InARepositoryOfTheCodeFolderACommandIsForThatOne()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.CommitAtOrigin("theirs.txt", "Theirs");
        await beta.CommitAtOrigin("theirs.txt", "Theirs");
        window.Click("alpha", clicks: 2);

        window.Run(Browser.Command.Pull);
        await window.GitDone();

        await Assert.That(alpha.Has("theirs.txt")).IsTrue();
        await Assert.That(beta.Has("theirs.txt")).IsFalse();
        await Assert.That(window.Svg()).Contains("Pull – alpha");
    }

    // The files go to the Trash part way through, which the test holds shut to catch it there:
    // the cross at the end of its line, there under the pointer, stops it.
    [Test]
    public async Task ACommandUnderWayIsCancelledFromItsLine()
    {
        using var window = TestWindow.Open();
        var (alpha, beta) = await Code(window);
        await alpha.Write("stray.txt", "Stray");
        await beta.Write("stray.txt", "Stray");
        window.Head.AskAnswers.Enqueue(1);
        using var gate = new ManualResetEventSlim();
        window.Head.TrashGate = gate;

        window.Run(Browser.Command.Discard);
        window.Hover("Discard – code");
        window.Click("xmark");
        var during = window.Svg();
        gate.Set();
        await window.GitDone();

        await Assert.That(during).Contains("Cancelling…");
        await Assert.That(window.Svg()).Contains("Cancelled");
        await Assert.That(window.Status).IsEqualTo("Discard cancelled");
    }

    // While a command is under way, closing the window, which ends Lode, asks first: it would
    // be stopped part way. Cancel is the first button, which the head presses with none queued.
    [Test]
    public async Task ClosingTheWindowAsksWhileACommandIsUnderWay()
    {
        using var window = TestWindow.Open();
        var (alpha, _) = await Code(window);
        await alpha.Write("stray.txt", "Stray");
        window.Head.AskAnswers.Enqueue(1);
        using var gate = new ManualResetEventSlim();
        window.Head.TrashGate = gate;

        window.Run(Browser.Command.Discard);
        window.Browser.Handle(new(InputKind.Quit));
        var left = window.Browser.Closed;
        gate.Set();
        await window.GitDone();
        window.Browser.Handle(new(InputKind.Quit));

        await Assert.That(window.Head.Log).Contains("ask: Quit Lode with this still under way?");
        await Assert.That(left).IsFalse();
        await Assert.That(window.Browser.Closed).IsTrue();
    }
}
