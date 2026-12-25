/// <summary>
/// The background fetch on the Mac: what the window says is showing, which is what is fetched,
/// and that a repository fetched is read again. When a repository is due is the fetch's own to
/// say, and is tested with it, in the core.
/// </summary>
// One at a time, with every other test that runs a command for real: what the background fetch
// leaves alone is read from the log of commands the process shares.
[NotInParallel(nameof(ActionLog))]
public class FetchInTheBackgroundTests
{
    // The fetch the app has, of what the window shows, telling the window what it fetched.
    static BackgroundFetch Fetcher(TestWindow window) =>
        new(window.Settings, window.Browser.Showing, window.Browser.Fetched);

    [Test]
    public async Task TheFolderShowingIsTheTabInFronts()
    {
        using var window = TestWindow.Open();
        window.Browser.Open([Path.Combine(window.Root, "docs"), Path.Combine(window.Root, "repo")]);

        var last = window.Browser.Showing();
        window.Click("docs", last: true);

        await Assert.That(last).IsEquivalentTo([Path.Combine(window.Root, "repo")]);
        await Assert.That(window.Browser.Showing()).IsEquivalentTo([Path.Combine(window.Root, "docs")]);
    }

    // What origin has since comes in, and the toolbar counts it, with nothing asked and nothing
    // in the Actions panel: nobody started it.
    [Test]
    public async Task TheRepositoryShowingIsFetchedAndReadAgain()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        window.Settings.CodeDirectory = window.Root;
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        var before = window.Svg();
        using var fetcher = Fetcher(window);

        await fetcher.Tick();

        await Assert.That(before).DoesNotContain("behind");
        await Assert.That(await repo.Git("log", "--format=%s", "-1", "origin/main")).IsEqualTo("Theirs");
        var after = window.Svg();
        await Assert.That(after).Contains("main · 1 behind");
        await Assert.That(after).DoesNotContain(">Actions<");
        await Assert.That(window.Head.Log).IsEmpty();
    }

    // From a folder inside it too: the folder showing stands for the repository it is in.
    [Test]
    public async Task AFolderInARepositoryHasItFetched()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        window.Settings.CodeDirectory = window.Root;
        await repo.Commit("src/app.cs", "App", "Added the app");
        await repo.Git("push", "--quiet");
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        window.Browser.Open([Path.Combine(repo.Folder, "src")]);
        using var fetcher = Fetcher(window);

        await fetcher.Tick();

        await Assert.That(await repo.Git("log", "--format=%s", "-1", "origin/main")).IsEqualTo("Theirs");
    }

    [Test]
    public async Task SwitchedOffInSettingsNothingIsFetched()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        window.Settings.CodeDirectory = window.Root;
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        using var fetcher = Fetcher(window);
        window.Run(Browser.Command.Options);
        window.Click("Fetch in the background");
        window.Click("Done");

        await fetcher.Tick();

        await Assert.That(await repo.Git("log", "--format=%s", "-1", "origin/main")).IsEqualTo("Initial");
    }

    // Only in the code folder, as all of Lode's git across repositories is: with none set, or
    // the repository outside it, nothing is fetched unasked.
    [Test]
    public async Task OutsideTheCodeFolderNothingIsFetched()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        using var fetcher = Fetcher(window);

        await fetcher.Tick();
        window.Settings.CodeDirectory = Path.Combine(window.Root, "docs");
        await fetcher.Tick();

        await Assert.That(await repo.Git("log", "--format=%s", "-1", "origin/main")).IsEqualTo("Initial");
    }

    // A command started from the Git menu has the repository to itself until it ends.
    [Test]
    public async Task ARepositoryACommandIsUnderWayInIsLeftAlone()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        window.Settings.CodeDirectory = window.Root;
        await repo.CommitAtOrigin("theirs.txt", "Theirs");
        await repo.Write("stray.txt", "Stray");
        window.Head.AskAnswers.Enqueue(1);
        using var gate = new ManualResetEventSlim();
        window.Head.TrashGate = gate;
        using var fetcher = Fetcher(window);

        // The files go to the Trash part way through a Discard, which is held there.
        window.Run(Browser.Command.Discard);
        await fetcher.Tick();
        var during = await repo.Git("log", "--format=%s", "-1", "origin/main");
        gate.Set();
        await window.GitDone();

        await Assert.That(during).IsEqualTo("Initial");
    }
}
