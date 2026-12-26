/// <summary>
/// When a repository whose files are changing is read again, and what of git's own writing is
/// no reason to. The times are given, in milliseconds, so nothing waits.
/// </summary>
// The window tests of the Changes and History panes forget all GitCache knows when done, as
// PaneStubs does, so these take turns with them.
[NotInParallel("windows")]
public class GitCacheTests
{
    const long start = 100_000;

    static GitState Clean() =>
        new("main", null, 0, 0, []);

    static GitState OneChange() =>
        new("main", null, 0, 0, [new("tracked.txt", GitChange.Modified)]);

    // Read once, as a view going to it reads it, and found clean.
    static GitCache.Known ReadOnce()
    {
        var known = new GitCache.Known();
        known.Read(Clean(), null, known.Changes, start);
        return known;
    }

    // A change to its files every tenth of a second for as long as given, as a build's output
    // has it, read whenever it is due, each read finding what found gives for the time since
    // the start. When it was read, in seconds since the start.
    static List<long> Churn(GitCache.Known known, long length, Func<long, GitState> found)
    {
        var reads = new List<long>();
        for (var elapsed = 100L; elapsed <= length; elapsed += 100)
        {
            var now = start + elapsed;
            known.Changed(now, inGit: false);
            if (known.Due > now)
            {
                continue;
            }

            known.Told();
            known.Read(found(elapsed), null, known.Changes, now);
            reads.Add(elapsed / 1000);
        }

        return reads;
    }

    // Changes going on, a read finding nothing new is followed by the next twice as long after,
    // up to a minute, rather than every three seconds, each a read of every file.
    [Test]
    public async Task ChangesThatGoOnWithNothingNewAreReadLessAndLessOften()
    {
        var known = ReadOnce();

        var reads = Churn(known, 300_000, _ => Clean());

        await Assert.That(reads)
            .IsEquivalentTo([3L, 6, 12, 24, 48, 96, 156, 216, 276], CollectionOrdering.Matching);
    }

    // Something new found, at 24 seconds here, the next read is as soon after as the first was.
    // That finding the same again, they are further apart once more.
    [Test]
    public async Task SomethingNewFoundIsFollowedAsCloselyAsAtFirst()
    {
        var known = ReadOnce();

        var reads = Churn(
            known,
            40_000,
            elapsed =>
            {
                if (elapsed < 20_000)
                {
                    return Clean();
                }

                return OneChange();
            });

        await Assert.That(reads)
            .IsEquivalentTo([3L, 6, 12, 24, 27, 30, 36], CollectionOrdering.Matching);
    }

    // Held, it counts as fresh, so nothing reads it: not the views told, nor one gone to, nor
    // the folder read again as the build changes it.
    [Test]
    public async Task HeldItIsFresh()
    {
        var known = ReadOnce();
        Churn(known, 30_000, _ => Clean());
        var now = start + 30_100;

        known.Changed(now, inGit: false);

        await Assert.That(known.Fresh(now)).IsTrue();
    }

    // A commit, a stage or a pull is what a state is made of: however long it was held for, it
    // is read once that has settled.
    [Test]
    public async Task AChangeInGitEndsTheHold()
    {
        var known = ReadOnce();
        Churn(known, 30_000, _ => Clean());
        var now = start + 30_100;

        known.Changed(now, inGit: true);

        await Assert.That(known.Fresh(now)).IsFalse();
        await Assert.That(known.Due - now).IsEqualTo(1_000);
    }

    // Held until 48 seconds, its changes stopping at 30, it is read at 33: what a build left
    // is not waited another 15 seconds for.
    [Test]
    public async Task ItsChangesStoppedItIsReadHoweverLongItWasHeldFor()
    {
        var known = ReadOnce();

        Churn(known, 30_000, _ => Clean());

        await Assert.That(known.Due - start).IsEqualTo(33_000);
        await Assert.That(known.Fresh(start + 32_999)).IsTrue();
        await Assert.That(known.Fresh(start + 33_000)).IsFalse();
    }

    // A file saved once the build is over is read as soon as one ever is.
    [Test]
    public async Task ChangesBegunAgainAreReadAsSoonAsAtFirst()
    {
        var known = ReadOnce();
        Churn(known, 30_000, _ => Clean());
        known.Told();
        known.Read(Clean(), null, known.Changes, start + 33_000);
        var now = start + 40_000;

        known.Changed(now, inGit: false);

        await Assert.That(known.Fresh(now)).IsFalse();
        await Assert.That(known.Due - now).IsEqualTo(1_000);
    }

    // Two views showing the one repository each read it. The second finds what the first did,
    // which says nothing of whether its changes are ones a state shows.
    [Test]
    public async Task AnotherViewReadingTheSameDoesNotHoldIt()
    {
        var known = ReadOnce();
        var now = start + 10_000;
        known.Changed(now, inGit: false);
        known.Told();
        var changes = known.Changes;
        known.Read(OneChange(), null, changes, now + 500);

        known.Read(OneChange(), null, changes, now + 510);
        known.Changed(now + 1_000, inGit: false);

        await Assert.That(known.Fresh(now + 1_000)).IsFalse();
    }

    // The watch losing track, of too many changes at once say, the views are told once that has
    // settled, however long it was held for. Lost track of again and again, as it is while what
    // makes the changes goes on, they are told three seconds after the first, not for each.
    [Test]
    public async Task AnythingMayHaveChangedIsToldOfOnceSettled()
    {
        var known = ReadOnce();
        Churn(known, 30_000, _ => Clean());
        var now = start + 30_100;

        known.AnyChanged(now);
        var dueAfterOne = known.Due - now;
        for (var elapsed = 100; elapsed <= 5_000; elapsed += 100)
        {
            known.AnyChanged(now + elapsed);
        }

        await Assert.That(known.Fresh(now)).IsFalse();
        await Assert.That(dueAfterOne).IsEqualTo(1_000);
        await Assert.That(known.Due - now).IsEqualTo(3_000);
    }

    // A folder that isn't there, of this test's own: nothing is heard of it, nor read.
    static string Unreal() =>
        $@"C:\LodeTests.NotThere\{Guid.NewGuid():N}";

    // Two views showing the one repository, both told of a change in it, read it once between
    // them: the second waits for the first's read, and has what that found.
    [Test]
    public async Task AReadUnderWayIsShared()
    {
        var repo = Unreal();
        var state = Clean();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var reads = 0;
        (GitState? State, RemoteSite? Site) Read()
        {
            Interlocked.Increment(ref reads);
            started.Set();
            release.Wait();
            return (state, null);
        }

        var first = Task.Run(() => GitCache.Read(repo, Cancel.None, Read));
        started.Wait();
        var second = Task.Run(() => GitCache.Read(repo, Cancel.None, Read));

        // Long enough for the second to have begun, and so be waiting on the first.
        await Task.Delay(500);
        release.Set();
        var found = await Task.WhenAll(first, second);

        await Assert.That(reads).IsEqualTo(1);
        await Assert.That(ReferenceEquals(found[0].State, state)).IsTrue();
        await Assert.That(ReferenceEquals(found[1].State, state)).IsTrue();
    }

    // The site a repository's origin is on is kept with its state, and which it is turns on
    // the GitHub Enterprise servers named in Options: one added, or taken out, every repository
    // is read again, as one on that server had no site, and no View on GitHub, until something
    // in it changed. The same servers given again, as when Lode starts, nothing is.
    [Test]
    public async Task ChangingTheEnterpriseServersReadsEveryRepositoryAgain()
    {
        var repo = Unreal();
        var before = RemoteSite.GitHubEnterprise;
        try
        {
            RemoteSite.UseGitHubEnterprise([]);
            var read = GitCache.Changes(repo);
            RemoteSite.UseGitHubEnterprise([]);
            var same = GitCache.Changes(repo);

            RemoteSite.UseGitHubEnterprise(["github.example.com"]);
            var added = GitCache.Changes(repo);
            RemoteSite.UseGitHubEnterprise([]);
            var takenOut = GitCache.Changes(repo);

            await Assert.That(same).IsEqualTo(read);
            await Assert.That(added).IsGreaterThan(read);
            await Assert.That(takenOut).IsGreaterThan(added);
        }
        finally
        {
            RemoteSite.UseGitHubEnterprise(before);
        }
    }

    // A read begun before a change may have missed it, so is not waited for by one asked for
    // after: that reads for itself, and is done while the first is still at it.
    [Test]
    public async Task AReadBegunBeforeAChangeIsNotShared()
    {
        var repo = Unreal();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var first = Task.Run(
            () => GitCache.Read(
                repo,
                Cancel.None,
                () =>
                {
                    started.Set();
                    release.Wait();
                    return (Clean(), null);
                }));
        started.Wait();
        GitCache.MarkStale([repo]);

        var second = GitCache.Read(repo, Cancel.None, () => (OneChange(), null));
        var firstDone = first.IsCompleted;
        release.Set();
        var earlier = await first;

        await Assert.That(firstDone).IsFalse();
        await Assert.That(second.State).IsEqualTo(OneChange());
        await Assert.That(second.Changes).IsEqualTo(earlier.Changes + 1);
    }

    // A view that goes elsewhere lets go of its read, which may then have stopped short and
    // found nothing. Another waiting on it reads for itself rather than take that.
    [Test]
    public async Task AReadLetGoOfIsNotShared()
    {
        var repo = Unreal();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancel = new CancelSource();
        var first = Task.Run(
            () => GitCache.Read(
                repo,
                cancel.Token,
                () =>
                {
                    started.Set();
                    release.Wait(Cancel.None);
                    return (null, null);
                }),
            cancel.Token);
        started.Wait(cancel.Token);
        var second = Task.Run(() => GitCache.Read(repo, Cancel.None, () => (Clean(), null)), Cancel.None);
        await Task.Delay(100, cancel.Token);
        await cancel.CancelAsync();
        release.Set();
        await first;

        var found = await second;

        await Assert.That(found.State).IsEqualTo(Clean());
    }

    // A read let go of is still stopping, and keeps what it had found for the next: one asked
    // for meanwhile waits for it to stop, then reads, rather than read beside it, the same
    // files hashed by both.
    [Test]
    public async Task AReadLetGoOfHasStoppedBeforeTheNextBegins()
    {
        var repo = Unreal();
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancel = new CancelSource();
        var first = Task.Run(
            () => GitCache.Read(
                repo,
                cancel.Token,
                () =>
                {
                    started.Set();
                    release.Wait(Cancel.None);
                    return (null, null);
                }),
            Cancel.None);
        started.Wait(Cancel.None);
        await cancel.CancelAsync();
        var begun = false;
        var second = Task.Run(
            () => GitCache.Read(
                repo,
                Cancel.None,
                () =>
                {
                    begun = true;
                    return (Clean(), null);
                }),
            Cancel.None);

        await Task.Delay(300, Cancel.None);
        var begunBeside = begun;
        release.Set();
        await first;
        var found = await second;

        await Assert.That(begunBeside).IsFalse();
        await Assert.That(found.State).IsEqualTo(Clean());
    }

    // One that never stops holds the next only so long.
    [Test]
    public async Task AReadLetGoOfThatGoesOnHoldsTheNextOnlySoLong()
    {
        var repo = Unreal();
        var patience = GitCache.LetGoPatience;
        GitCache.LetGoPatience = TimeSpan.FromMilliseconds(100);
        using var started = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        using var cancel = new CancelSource();
        try
        {
            var first = Task.Run(
                () => GitCache.Read(
                    repo,
                    cancel.Token,
                    () =>
                    {
                        started.Set();
                        release.Wait(Cancel.None);
                        return (null, null);
                    }),
                Cancel.None);
            started.Wait(Cancel.None);
            await cancel.CancelAsync();

            var found = await Task.Run(() => GitCache.Read(repo, Cancel.None, () => (Clean(), null)), Cancel.None).WaitAsync(TimeSpan.FromSeconds(30), Cancel.None);

            await Assert.That(found.State).IsEqualTo(Clean());
            release.Set();
            await first;
        }
        finally
        {
            release.Set();
            GitCache.LetGoPatience = patience;
        }
    }

    [Test]
    public async Task WhatGitWritesForItselfIsNoise()
    {
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\objects")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\objects\3f\9a8b7c6d5e4f3a2b1c0d9e8f7a6b5c4d3e2f1a")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\objects\pack\tmp_pack_a1b2c3")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\logs\HEAD")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\logs\refs\heads\main")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\fsmonitor--daemon\cookies")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\fsmonitor--daemon\cookies\20376-1")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\index.lock")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\refs\heads\main.lock")).IsTrue();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.GIT\Objects\3f")).IsTrue();
    }

    // What a state is made of, in .git and out of it. Nor is what only looks like git's own:
    // a folder or a lock of the project's, and .git itself, made by init or deleted.
    [Test]
    public async Task WhatAStateIsMadeOfIsNotNoise()
    {
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\index")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\HEAD")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\refs\heads\main")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\refs\remotes\origin\main")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\packed-refs")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\config")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\info\exclude")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git\objectsmoved")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.git")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\.gitignore")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\src\Thing.cs")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\objects\Thing.cs")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\logs\today.log")).IsFalse();
        await Assert.That(GitCache.IsNoise(@"C:\Code\Repo\yarn.lock")).IsFalse();
    }

    // Which of two repositories a change at path is a change to, as the cache counts their
    // changes.
    static (bool, bool) ChangeAt(string path, string first, string second)
    {
        var firstBefore = GitCache.Changes(first);
        var secondBefore = GitCache.Changes(second);
        GitCache.ChangedAt(path);
        return (GitCache.Changes(first) != firstBefore, GitCache.Changes(second) != secondBefore);
    }

    // A repository in another, with a .git folder of its own, as a submodule cloned by an older
    // git has, or a clone the one it is in has added as one: a commit there, moving its branch or
    // its HEAD, is a change to it, and to the one it is in, which has it at a commit, as a
    // submodule's whose git folder is in that one's .git is. Known as a repository of its own,
    // its commit was a change to it alone, and the one it is in went on showing it as it had been.
    // What it stages, its objects and its files are its own, and no change to the one it is in.
    // The folders aren't there, so nothing is heard of them but what is said here.
    [Test]
    public async Task ACommitInARepositoryInAnotherIsAChangeToBoth()
    {
        var code = Unreal();
        var outer = Path.Combine(code, "Outer");
        var inner = Path.Combine(outer, "libs", "inner");
        var git = Path.Combine(inner, ".git");
        GitCache.Watch(code);
        try
        {
            var itsBranch = ChangeAt(Path.Combine(git, "refs", "heads", "main"), outer, inner);
            var itsHead = ChangeAt(Path.Combine(git, "HEAD"), outer, inner);
            var itsPackedRefs = ChangeAt(Path.Combine(git, "packed-refs"), outer, inner);
            var itsIndex = ChangeAt(Path.Combine(git, "index"), outer, inner);
            var itsObjects = ChangeAt(Path.Combine(git, "objects", "3f", "9a8b"), outer, inner);
            var itsFile = ChangeAt(Path.Combine(inner, "src", "Thing.cs"), outer, inner);
            var theOutersBranch = ChangeAt(Path.Combine(outer, ".git", "refs", "heads", "main"), outer, inner);

            await Assert.That(itsBranch).IsEqualTo((true, true));
            await Assert.That(itsHead).IsEqualTo((true, true));
            await Assert.That(itsPackedRefs).IsEqualTo((true, true));
            await Assert.That(itsIndex).IsEqualTo((false, true));
            await Assert.That(itsObjects).IsEqualTo((false, false));
            await Assert.That(itsFile).IsEqualTo((false, true));
            await Assert.That(theOutersBranch).IsEqualTo((true, false));
        }
        finally
        {
            GitCache.LetGo(code);
        }
    }

    // The commit of a repository in another is a change to the one it is in alone, the nearest
    // known, not to one that one is in, whose commit for it is as it was.
    [Test]
    public async Task ACommitInARepositoryInAnotherIsNoChangeToOneFurtherOut()
    {
        var code = Unreal();
        var outermost = Path.Combine(code, "Outermost");
        var outer = Path.Combine(outermost, "outer");
        var inner = Path.Combine(outer, "inner");
        GitCache.Watch(code);
        try
        {
            GitCache.Changes(outer);

            var itsBranch = ChangeAt(Path.Combine(inner, ".git", "refs", "heads", "main"), outermost, inner);

            await Assert.That(itsBranch).IsEqualTo((false, true));
        }
        finally
        {
            GitCache.LetGo(code);
        }
    }
}
