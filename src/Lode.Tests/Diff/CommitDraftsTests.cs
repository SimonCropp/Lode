/// <summary>
/// Which files are ticked to commit, as what is staged and what was ticked by hand have it.
/// </summary>
// The drafts are the UI thread's alone, with nothing to keep two threads apart, so these take
// turns with the tests of the windows that use them.
[NotInParallel("windows")]
public class CommitDraftsTests
{
    // One file staged in a terminal, in a new repository say, and the rest not: only that one is
    // ticked. All of them were, and Commit took the lot.
    [Test]
    public async Task OnlyWhatIsStagedIsTicked()
    {
        var draft = new CommitDrafts.Draft();

        draft.Keep([File("one"), File("two"), File("three")], startUnticked: false);
        await Assert.That(draft.Unticked).IsEmpty();

        var moved = draft.Keep([File("one"), File("two", staged: true), File("three")], startUnticked: false);
        await Assert.That(draft.Unticked).IsEquivalentTo(["one", "three"]);
        await Assert.That(moved).IsEquivalentTo(["one", "three"]);

        // Taken back out of what is staged, there is nothing to go by: all of them again.
        draft.Keep([File("one"), File("two"), File("three")], startUnticked: false);
        await Assert.That(draft.Unticked).IsEmpty();
    }

    [Test]
    public async Task StartingUntickedOnlyWhatIsStagedIsTicked()
    {
        var draft = new CommitDrafts.Draft();

        draft.Keep([File("one"), File("two")], startUnticked: true);
        await Assert.That(draft.Unticked).IsEquivalentTo(["one", "two"]);

        draft.Keep([File("one"), File("two", staged: true)], startUnticked: true);
        await Assert.That(draft.Unticked).IsEquivalentTo(["one"]);
    }

    // A tick set by hand stays, whatever is staged after, until the file has nothing to commit.
    [Test]
    public async Task ATickSetByHandStays()
    {
        var draft = new CommitDrafts.Draft();
        draft.Keep([File("one"), File("two"), File("three")], startUnticked: false);
        draft.SetTick("one", true);
        draft.SetTick("two", false);

        draft.Keep([File("one"), File("two", staged: true), File("three")], startUnticked: false);
        await Assert.That(draft.Unticked).IsEquivalentTo(["two", "three"]);

        // Committed elsewhere and changed again, it is as any other.
        draft.Keep([File("one")], startUnticked: false);
        draft.Keep([File("one"), File("two")], startUnticked: false);
        await Assert.That(draft.Unticked).IsEmpty();
    }

    // Staged from Lode's menu, its tick is what that makes it, though it was unticked by hand.
    [Test]
    public async Task FollowsWhatIsStagedAgainOnceAsked()
    {
        var repo = Unique();
        CommitDrafts.Keep(repo, [File("one"), File("two")], startUnticked: false);
        CommitDrafts.SetTicks(repo, ["one"], false);

        CommitDrafts.Follow(repo, ["one"]);
        CommitDrafts.Keep(repo, [File("one", staged: true), File("two")], startUnticked: false);

        await Assert.That(CommitDrafts.Of(repo).Unticked).IsEquivalentTo(["two"]);
    }

    // A commit refused, by a hook say, leaves the new files it told git of staged: those that
    // were ticked still are, not only the new ones.
    [Test]
    public async Task ARefusedCommitLeavesTheTicksAsTheyWere()
    {
        var repo = Unique();
        CommitDrafts.Keep(repo, [File("changed"), File("new")], startUnticked: false);

        CommitDrafts.Committing(repo, ["changed", "new"]);
        CommitDrafts.Keep(repo, [File("changed"), File("new", staged: true)], startUnticked: false);

        await Assert.That(CommitDrafts.Of(repo).Unticked).IsEmpty();
    }

    // What shows the ticks is told of those that moved, and of nothing when none did.
    [Test]
    public async Task TellsOfTheTicksThatMoved()
    {
        var repo = Unique();
        CommitDrafts.Keep(repo, [File("one"), File("two")], startUnticked: false);
        var told = new List<string>();

        void Told(string changedIn, IReadOnlySet<string> paths)
        {
            if (changedIn == repo)
            {
                told.Add(string.Join(' ', paths));
            }
        }

        CommitDrafts.PicksChanged += Told;
        try
        {
            IReadOnlyList<Change> staged = [File("one", staged: true), File("two")];
            CommitDrafts.Keep(repo, staged, startUnticked: false);
            CommitDrafts.Keep(repo, staged, startUnticked: false);
        }
        finally
        {
            CommitDrafts.PicksChanged -= Told;
        }

        await Assert.That(told).IsEquivalentTo(["two"]);
    }

    static Change File(string path, bool staged = false) =>
        new(path, null, GitChange.Modified)
        {
            Staged = staged,
            Unstaged = !staged
        };

    static string Unique() =>
        $@"C:\Repos\{Guid.NewGuid():N}";
}
