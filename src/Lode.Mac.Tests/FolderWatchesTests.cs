/// <summary>
/// What is done to a repository in a terminal shows without Refresh or going away and back: git
/// writes it in its own folder, which is watched with the one shown. The watchers here are real,
/// over a repository of the test's.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class FolderWatchesTests
{
    [Test]
    public async Task AFileStagedInATerminalShowsAsStaged()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("new.txt", "new");
        window.Run(Browser.Command.Refresh);
        var queue = new MainQueue();
        using var watches = new FolderWatches(window.Browser, queue);
        watches.Watch(window.Tab);
        await Assert.That(Kind(window, "new.txt")).IsEqualTo(GitChange.Untracked);

        await repo.Git("add", "new.txt");

        await Until(window, queue, () => Kind(window, "new.txt") == GitChange.Added);
    }

    [Test]
    public async Task ACommitMadeInATerminalEmptiesChanges()
    {
        using var window = TestWindow.Open();
        var repo = await ChangesPaneTests.Changed(window);
        window.Run(Browser.Command.ShowChanges);
        var queue = new MainQueue();
        using var watches = new FolderWatches(window.Browser, queue);
        watches.Watch(window.Tab);

        await repo.Git("add", "--all");
        await repo.Git("commit", "--quiet", "-m", "Elsewhere");

        await Until(window, queue, () => window.Pane().Contains("No uncommitted changes"));
    }

    [Test]
    public async Task ABranchMadeInATerminalShows()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var queue = new MainQueue();
        using var watches = new FolderWatches(window.Browser, queue);
        watches.Watch(window.Tab);

        await repo.Git("checkout", "--quiet", "-b", "elsewhere");

        await Until(window, queue, () => window.Tab.Git.State?.Branch == "elsewhere");
    }

    // git init in the folder shown: what it makes is watched from then on.
    [Test]
    public async Task AFolderMadeARepositoryInATerminalIsWatchedAsOne()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var folder = window.Folder("fresh");
        window.Browser.Open([folder]);
        var queue = new MainQueue();
        using var watches = new FolderWatches(window.Browser, queue);
        watches.Watch(window.Tab);

        await repo.Git("init", "--quiet", "--initial-branch=main", folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "first.txt"), "first");
        await Until(window, queue, () => Kind(window, "first.txt") == GitChange.Untracked);

        await repo.Git("-C", folder, "add", "first.txt");
        await Until(window, queue, () => Kind(window, "first.txt") == GitChange.Added);
    }

    [Test]
    [Arguments("index", true)]
    [Arguments("HEAD", true)]
    [Arguments("MERGE_HEAD", true)]
    [Arguments("packed-refs", true)]
    [Arguments("index.lock", false)]
    [Arguments("FETCH_HEAD", false)]
    [Arguments("COMMIT_EDITMSG", false)]
    [Arguments("logs", false)]
    public async Task OnlyWhatChangesWhatIsSaidOfTheRepositoryMatters(string name, bool matters)
    {
        var git = Path.Combine(Path.GetTempPath(), "repo", ".git");

        await Assert.That(GitFolders.Matters(git, Path.Combine(git, name))).IsEqualTo(matters);
    }

    [Test]
    public async Task ABranchMattersAndItsLockDoesNot()
    {
        var refs = Path.Combine(Path.GetTempPath(), "repo", ".git", "refs");

        await Assert.That(GitFolders.Matters(refs, Path.Combine(refs, "heads", "main"))).IsTrue();
        await Assert.That(GitFolders.Matters(refs, Path.Combine(refs, "heads", "main.lock"))).IsFalse();
    }

    // Its index and HEAD are in a folder of its own, and the branches in the repository's.
    [Test]
    public async Task AWorktreeIsWatchedInItsOwnFolderAndTheRepositorys()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var worktree = Path.Combine(window.Root, "beside");
        await repo.Git("worktree", "add", "--quiet", "-b", "beside", worktree);

        var folders = GitFolders
            .Of(worktree)
            .Select(_ => $"{Path.GetRelativePath(repo.Folder, _.Path).Replace('\\', '/')} {_.Beneath}");

        await Assert.That(folders).IsEquivalentTo([".git/worktrees/beside False", ".git False", ".git/refs True"]);
        await Assert.That(GitFolders.Of(Path.Combine(window.Root, "docs")).Count).IsEqualTo(0);
    }

    static GitChange? Kind(TestWindow window, string path) =>
        window.Tab.Git.State?.Files.FirstOrDefault(_ => _.Path == path)?.Change;

    // The loop the window is run from: what the watchers posted, then a turn of the window's, a
    // second on, as it waits for a folder to have settled before reading it.
    static async Task Until(TestWindow window, MainQueue queue, Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (!done())
        {
            if (DateTime.UtcNow > until)
            {
                throw new TimeoutException("What was done in the terminal never showed.");
            }

            await Task.Delay(20);
            queue.Drain();
            window.Clock = window.Clock.AddSeconds(1);
            window.Browser.Tick();
        }
    }
}
