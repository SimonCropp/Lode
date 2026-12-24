/// <summary>
/// Clean up branches' weighing: each local branch read for real in throwaway repositories in the
/// temp folder, with a bare repository standing in for origin, and whether one looks done with,
/// and why, from how long ago it was last committed to, how it stands with its remote, and how
/// far it is from the default branch.
/// </summary>
public class BranchCleanupTests
{
    static DateTimeOffset now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    static string Git(string repo, params string[] arguments) =>
        CodeCommandsTests.Scratch.Git(repo, arguments);

    static async Task Commit(string repo, string file)
    {
        await File.WriteAllTextAsync(Path.Combine(repo, file), file);
        Git(repo, "add", file);
        Git(repo, "commit", "-m", file);
    }

    // A branch made from main, with a commit of its own.
    static Task Branch(string repo, string name)
    {
        Git(repo, "switch", "-c", name, "main");
        return Commit(repo, $"{name}.txt");
    }

    /// <summary>
    /// A clone tracking origin, with a branch for each way one can stand, each made from main:
    /// merged, merged into main and pushed with it; squashed, squashed into main and pushed with
    /// it; gone, pushed, then deleted from origin; pushed, pushed and tracking origin's; ahead,
    /// pushed, then committed to again; and local, never pushed. Current is checked out, and
    /// worktree checked out in another worktree.
    /// </summary>
    internal static async Task<string> Repo(CodeCommandsTests.Scratch code, string name = "Repo")
    {
        var repo = code.CopyRepo(await Template.Made.Value, name);

        // Made in each copy, as a worktree and its repository each name the other by its path.
        Git(repo, "worktree", "add", code.At($"{name}-worktree"), "worktree");
        return repo;
    }

    // What Repo makes, all but the worktree, made with git once a run and copied from then on,
    // as Scratch makes its: some thirty processes, each held up by every test around running git
    // too, and in CleanUpBranchesFormTests by a window test, which every other window test waits
    // for. A class of its own, as TUnit keeps hooks for the whole run out of test classes.
    public static class Template
    {
        // Made on the pool, rather than on the thread of the test that first asks, a window
        // test's among them, which the tests asking after it would wait on.
        public static readonly Lazy<Task<CodeCommandsTests.Scratch>> Made = new(() => Task.Run(Make));

        [After(TestSession)]
        public static void Delete()
        {
            if (Made is
                {
                    IsValueCreated: true,
                    Value.IsCompletedSuccessfully: true
                })
            {
                Made.Value.Result.Dispose();
            }
        }

        static async Task<CodeCommandsTests.Scratch> Make()
        {
            var made = new CodeCommandsTests.Scratch();
            var repo = made.CreateRepo("Repo");
            await Branch(repo, "merged");
            Git(repo, "switch", "main");
            Git(repo, "merge", "--ff-only", "merged");
            await Branch(repo, "squashed");
            Git(repo, "switch", "main");
            Git(repo, "merge", "--squash", "squashed");
            Git(repo, "commit", "-m", "Squashed");
            Git(repo, "push", "origin", "main");

            await Branch(repo, "gone");
            Git(repo, "push", "-u", "origin", "gone");
            Git(repo, "push", "origin", "--delete", "gone");

            await Branch(repo, "pushed");
            Git(repo, "push", "-u", "origin", "pushed");

            await Branch(repo, "ahead");
            Git(repo, "push", "-u", "origin", "ahead");
            await Commit(repo, "ahead-again.txt");

            await Branch(repo, "local");

            Git(repo, "branch", "worktree", "main");
            Git(repo, "switch", "-c", "current", "main");
            return made;
        }
    }

    // A branch as the tests show it: all but its repository and when it was committed to,
    // which a test can't fix.
    static string Describe(BranchCleanup.Branch branch) =>
        $"{branch.Name}: upstream {branch.Upstream ?? "none"}, gone {branch.Gone}, unpushed {branch.Unpushed}, default {branch.Default ?? "none"}, ahead {Text(branch.Ahead)}, files {Text(branch.Files)}, stashed {branch.Stashed}";

    static string Text(int? count) =>
        count?.ToString(CultureInfo.InvariantCulture) ?? "unknown";

    // Merged has nothing main hasn't; squashed has a commit, but merging it changes nothing, as
    // its change is on main already; the rest have a file of their own to bring, ahead two
    // commits, one not pushed. Gone has gone from origin, and local never went. The default
    // branch, the branch checked out, and the one another worktree has, aren't weighed.
    [Test]
    public async Task ReadsHowEachBranchStands()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Error).IsNull();
        await Assert.That(listing.Branches.All(_ => _.Repo == repo && _.Committed != null)).IsTrue();
        await Assert.That(listing.Branches.OrderBy(_ => _.Name, StringComparer.Ordinal).Select(Describe)).IsEquivalentTo(
            [
                "ahead: upstream origin/ahead, gone False, unpushed 1, default main, ahead 2, files 2, stashed False",
                "gone: upstream origin/gone, gone True, unpushed 0, default main, ahead 1, files 1, stashed False",
                "local: upstream none, gone False, unpushed 0, default main, ahead 1, files 1, stashed False",
                "merged: upstream none, gone False, unpushed 0, default main, ahead 0, files unknown, stashed False",
                "pushed: upstream origin/pushed, gone False, unpushed 0, default main, ahead 1, files 1, stashed False",
                "squashed: upstream none, gone False, unpushed 0, default main, ahead 1, files 0, stashed False"
            ],
            CollectionOrdering.Matching);
    }

    // A branch merged here, into main not yet pushed, is merged all the same, though origin's main
    // hasn't it.
    [Test]
    public async Task MergedIntoTheLocalDefaultBranchIsMerged()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo, "feature");
        Git(repo, "switch", "main");
        Git(repo, "merge", "--no-ff", "-m", "Merge feature", "feature");
        Git(repo, "switch", "-c", "current");

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Branches.Select(Describe)).IsEquivalentTo(
            ["feature: upstream none, gone False, unpushed 0, default main, ahead 0, files unknown, stashed False"]);
    }

    // Changes left on a branch, stashed when it was switched off, are read, as the status bar's
    // branches read them.
    [Test]
    public async Task ReadsChangesLeftStashed()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await Branch(repo, "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "feature.txt"), "changed");
        Git(repo, "stash", "push", "-m", $"{GitBranches.StashMarker}feature");
        Git(repo, "switch", "main");

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Branches.Single().Stashed).IsTrue();
    }

    // With no default branch, a repository made by init on trunk say, the branches are weighed by
    // their remote and their age alone.
    [Test]
    public async Task WithoutADefaultBranchNothingIsMerged()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.At("Repo");
        Directory.CreateDirectory(repo);
        Git(repo, "init", "--initial-branch=trunk");
        CodeCommandsTests.Scratch.Identify(repo);
        await Commit(repo, "trunk.txt");
        Git(repo, "branch", "feature");

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Branches.Select(Describe)).IsEquivalentTo(
            ["feature: upstream none, gone False, unpushed 0, default none, ahead unknown, files unknown, stashed False"]);
    }

    // Where git flow isn't set up, branches kept for good are known by their names, as master and
    // develop are beside each other, and aren't weighed, published or not, however merged,
    // whatever their case: develop, on origin, and Dev, never pushed. Master,
    // deleted from origin, as it is once renamed main there, is, as are the rest.
    [Test]
    public async Task LongLivedBranchesAreLeftOut()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        Git(repo, "branch", "develop");
        Git(repo, "push", "-u", "origin", "develop");
        Git(repo, "branch", "Dev");
        Git(repo, "branch", "master");
        Git(repo, "push", "-u", "origin", "master");
        Git(repo, "push", "origin", "--delete", "master");
        Git(repo, "branch", "feature");

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Branches.Select(_ => _.Name).Order(StringComparer.Ordinal)).IsEquivalentTo(["feature", "master"], CollectionOrdering.Matching);
        await Assert.That(listing.Branches.Single(_ => _.Name == "master").Gone).IsTrue();
    }

    // Kept for good as git says: stable, the default branch of upstream, as a fork's is beside
    // origin's, and next, git flow's develop. With git flow set up, those named as such branches
    // usually are aren't kept for it: master and dev are weighed.
    [Test]
    public async Task KeptForGoodAsGitSays()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        Git(repo, "update-ref", "refs/remotes/upstream/stable", "main");
        Git(repo, "symbolic-ref", "refs/remotes/upstream/HEAD", "refs/remotes/upstream/stable");
        Git(repo, "config", "gitflow.branch.master", "main");
        Git(repo, "config", "gitflow.branch.develop", "next");
        foreach (var name in (string[]) ["stable", "next", "master", "dev"])
        {
            Git(repo, "branch", name);
        }

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Branches.Select(_ => _.Name).Order(StringComparer.Ordinal)).IsEquivalentTo(["dev", "master"], CollectionOrdering.Matching);
    }

    // Only the default branch, checked out, there is nothing to weigh.
    [Test]
    public async Task OnlyTheDefaultBranchIsNothingToWeigh()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");

        var listing = BranchCleanup.Read(repo, Cancel.None);

        await Assert.That(listing.Error).IsNull();
        await Assert.That(listing.Branches).IsEmpty();
    }

    [Test]
    public async Task ReadingNoRepositorySaysWhy()
    {
        using var code = new CodeCommandsTests.Scratch();

        var listing = BranchCleanup.Read(code.Root, Cancel.None);

        await Assert.That(listing.Branches).IsEmpty();
        await Assert.That(listing.Error).Contains("not a git repository");
    }

    // Each branch's ref, how it stands with what it tracks, then ahead and behind against the
    // default branch, and against the local one, each after a NUL. A line of anything else is
    // passed over.
    [Test]
    public async Task ParsesForEachRef()
    {
        var counts = BranchCleanup.ParseRefs(
            string.Join(
                '\n',
                "refs/heads/feature\0ahead 2, behind 1\03 40\00 41",
                "refs/heads/gone\0gone\01 2",
                "refs/heads/plain\0",
                "refs/tags/v1\0\00 0"));

        await Assert.That(counts.Keys).IsEquivalentTo(["feature", "gone", "plain"]);
        await Assert.That(counts["feature"]).IsEqualTo(new("ahead 2, behind 1", 3, 0));
        await Assert.That(counts["gone"]).IsEqualTo(new("gone", 1, null));
        await Assert.That(counts["plain"]).IsEqualTo(new("", null, null));
    }

    [Test]
    public async Task UnpushedIsHowFarAheadOfWhatItTracks() =>
        await Assert.That(new[]
            {
                "",
                "gone",
                "behind 3",
                "ahead 2",
                "ahead 12, behind 1"
            }.Select(BranchCleanup.UnpushedOf))
            .IsEquivalentTo([0, 0, 0, 2, 12], CollectionOrdering.Matching);

    static BranchCleanup.Branch Weighed(string name, int daysAgo, string? upstream = null, bool gone = false, int unpushed = 0, int? ahead = 1, int? files = 1, bool stashed = false, string? defaultBranch = "main") =>
        new(@"C:\Code\Lode", name, now.AddDays(-daysAgo), upstream, gone, unpushed, defaultBranch, ahead, files, stashed);

    static string Suggest(BranchCleanup.Branch branch, int staleDays = 90)
    {
        var suggestion = BranchCleanup.Suggest(branch, staleDays, now);
        var mark = " ";
        if (suggestion.Delete)
        {
            mark = "x";
        }

        return $"[{mark}] {branch.Name}: {suggestion.Why}";
    }

    // Done with where nothing would be lost, or its remote let it go, whatever its age: merged,
    // its changes in main, deleted from origin. Otherwise, only once stale, and only where origin
    // has every commit. Never with changes left on it, stashed.
    [Test]
    public Task SuggestsThoseDoneWith() =>
        Verify(
                string.Join(
                    '\n',
                    Suggest(Weighed("merged", 1, ahead: 0, files: null)),
                    Suggest(Weighed("squashed", 1, ahead: 3, files: 0)),
                    Suggest(Weighed("gone", 1, "origin/gone", gone: true, ahead: 2, files: 4)),
                    Suggest(Weighed("stale-pushed", 120, "origin/stale-pushed")),
                    Suggest(Weighed("stale-local", 120)),
                    Suggest(Weighed("stale-ahead", 120, "origin/stale-ahead", unpushed: 1)),
                    Suggest(Weighed("stale-further-ahead", 120, "origin/stale-further-ahead", unpushed: 3)),
                    Suggest(Weighed("recent", 89, "origin/recent")),
                    Suggest(Weighed("stashed", 1, ahead: 0, files: null, stashed: true)),
                    Suggest(Weighed("no-default", 1, "upstream/no-default", gone: true, ahead: null, files: null, defaultBranch: null)),
                    Suggest(Weighed("no-default-recent", 1, ahead: null, files: null, defaultBranch: null))))
            .Snapshot(
                """
                [x] merged: Merged into main
                [x] squashed: Its changes are already in main, likely squash-merged
                [x] gone: Deleted from origin
                [x] stale-pushed: No commits in 3 months, and origin has every one
                [ ] stale-local: No commits in 3 months, but never published
                [ ] stale-ahead: No commits in 3 months, but 1 commit isn't pushed
                [ ] stale-further-ahead: No commits in 3 months, but 3 commits aren't pushed
                [ ] recent: Committed to within 3 months
                [ ] stashed: Has changes left on it, stashed
                [x] no-default: Deleted from upstream
                [ ] no-default-recent: Committed to within 3 months
                """);

    // Stale once as long as picked has passed since its last commit, to the minute.
    [Test]
    public async Task StaleToTheMinute()
    {
        var justShort = Weighed("feature", 0) with
        {
            Committed = now.AddDays(-90).AddMinutes(1)
        };
        var justStale = justShort with
        {
            Committed = now.AddDays(-90)
        };
        var unknown = justShort with
        {
            Committed = null
        };

        await Assert.That(BranchCleanup.IsStale(justShort, 90, now)).IsFalse();
        await Assert.That(BranchCleanup.IsStale(justStale, 90, now)).IsTrue();
        await Assert.That(BranchCleanup.IsStale(unknown, 1, now)).IsFalse();
    }

    // Commits would be lost where neither main nor origin has them: never pushed, gone from
    // origin, or with commits not pushed, and neither merged nor with its changes in main.
    [Test]
    public Task LosesCommitsNowhereElse()
    {
        BranchCleanup.Branch[] branches =
        [
            Weighed("local", 1),
            Weighed("gone", 1, "origin/gone", gone: true),
            Weighed("ahead", 1, "origin/ahead", unpushed: 1),
            Weighed("no-default", 1, ahead: null, files: null, defaultBranch: null),
            Weighed("pushed", 1, "origin/pushed"),
            Weighed("merged", 1, ahead: 0, files: null),
            Weighed("squashed", 1, "origin/squashed", gone: true, files: 0)
        ];

        return Verify(branches.ToDictionary(_ => _.Name, BranchCleanup.LosesCommits))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  local: true,
                  gone: true,
                  ahead: true,
                  no-default: true,
                  pushed: false,
                  merged: false,
                  squashed: false
                }
                """);
    }

    [Test]
    public Task Columns() =>
        Verify(
                new
                {
                    lastCommit = new[]
                    {
                        BranchCleanup.LastCommit(Weighed("a", 400), now),
                        BranchCleanup.LastCommit(Weighed("b", 0) with { Committed = now.AddSeconds(-5) }, now),
                        BranchCleanup.LastCommit(Weighed("c", 0) with { Committed = null }, now)
                    },
                    remote = new[]
                    {
                        BranchCleanup.RemoteText(Weighed("a", 1)),
                        BranchCleanup.RemoteText(Weighed("b", 1, "origin/b")),
                        BranchCleanup.RemoteText(Weighed("c", 1, "origin/c", unpushed: 2)),
                        BranchCleanup.RemoteText(Weighed("d", 1, "upstream/d", gone: true))
                    },
                    difference = new[]
                    {
                        BranchCleanup.Difference(Weighed("a", 1, ahead: 0, files: null)),
                        BranchCleanup.Difference(Weighed("b", 1, ahead: 3, files: 0)),
                        BranchCleanup.Difference(Weighed("c", 1, ahead: 1, files: 1)),
                        BranchCleanup.Difference(Weighed("d", 1, ahead: 12, files: 40)),
                        BranchCleanup.Difference(Weighed("e", 1, ahead: 2, files: null)),
                        BranchCleanup.Difference(Weighed("f", 1, ahead: null, files: null)),
                        BranchCleanup.Difference(Weighed("g", 1, ahead: null, files: null, defaultBranch: null))
                    }
                })
            .Snapshot(
                """
                {
                  lastCommit: [
                    1 year ago,
                    just now,
                    Unknown
                  ],
                  remote: [
                    Not published,
                    origin/b,
                    origin/c, 2 not pushed,
                    Deleted from upstream
                  ],
                  difference: [
                    Merged,
                    Changes merged,
                    1 commit, 1 file,
                    12 commits, 40 files,
                    2 commits,
                    Unknown,
                    No default branch
                  ]
                }
                """);

    [Test]
    public async Task StaleText() =>
        await Assert.That(new[]
            {
                1,
                5,
                14,
                30,
                90,
                365,
                730,
                45
            }.Select(BranchCleanup.StaleText))
            .IsEquivalentTo(["1 day", "5 days", "2 weeks", "1 month", "3 months", "1 year", "2 years", "45 days"], CollectionOrdering.Matching);

    // Each repository's branches go in one git branch -D, which says the commit each was at;
    // what they track on origin is left there.
    [Test]
    public async Task DeletesThoseOfEachRepositoryTogether()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        var other = code.CreateRepo("Other");
        Git(other, "branch", "feature");
        var gone = Git(repo, "rev-parse", "--short", "gone");

        var results = await BranchCleanup.Delete(
            [
                Weighed("gone", 1) with { Repo = repo },
                Weighed("pushed", 1) with { Repo = repo },
                Weighed("feature", 1) with { Repo = other }
            ],
            fromRemote: false,
            null,
            Cancel.None);

        await Assert.That(results.Select(_ => (_.Repo, _.Succeeded))).IsEquivalentTo([(repo, true), (other, true)]);
        await Assert.That(results[0].Output).Contains($"Deleted branch gone (was {gone}).");
        await Assert.That(Git(repo, "branch", "--format=%(refname:short)").Split('\n')).IsEquivalentTo(["ahead", "current", "local", "main", "merged", "squashed", "worktree"]);
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin", "pushed")).Contains("refs/heads/pushed");
        await Assert.That(Git(other, "branch", "--format=%(refname:short)")).IsEqualTo("main");
    }

    // Deleted from the remote too, pushed and ahead go from origin with the branches here; gone,
    // which origin has deleted already, and local, never pushed, have nothing there to delete.
    [Test]
    public async Task DeletesFromTheRemoteTooWhereAsked()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        var listing = BranchCleanup.Read(repo, Cancel.None);
        var picked = listing.Branches
            .Where(_ => _.Name is "pushed" or "ahead" or "gone" or "local")
            .ToList();

        var results = await BranchCleanup.Delete(picked, fromRemote: true, null, Cancel.None);

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Git(repo, "branch", "--format=%(refname:short)").Split('\n')).IsEquivalentTo(["current", "main", "merged", "squashed", "worktree"]);
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin").Split('\n').Select(_ => _.Split('\t')[1])).IsEquivalentTo(["refs/heads/main"]);
    }

    // Weighed only to be deleted, what merging each into the default branch would change isn't
    // found, by git merge-tree for each branch ahead of it, as deleting doesn't ask it: the rest
    // is weighed as ever.
    [Test]
    public async Task WeighedToDeleteWhatMergingWouldChangeIsntFound()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);

        var weighed = BranchCleanup.Read(repo, Cancel.None).Branches.Single(_ => _.Name == "local");
        var toDelete = BranchCleanup.Read(repo, Cancel.None, weighMerging: false).Branches.Single(_ => _.Name == "local");
        var filled = toDelete with
        {
            Files = weighed.Files
        };

        await Assert.That(weighed.Files).IsNotNull();
        await Assert.That(toDelete.Files).IsNull();
        await Assert.That(filled).IsEqualTo(weighed);
    }

    // The changes left on a branch deleted are kept, in Stashed changes, as no branch's, as a
    // branch's own Delete keeps them: a branch made later with the same name had them put back on
    // it, on first coming to it.
    [Test]
    public async Task ChangesLeftOnABranchDeletedAreNoLaterBranchs()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        Git(repo, "switch", "local");
        await File.WriteAllTextAsync(Path.Combine(repo, "local.txt"), "changed");
        GitBranches.Switch(repo, "local", new("current", false, null, false), leave: true, Cancel.None);
        var local = Weighed("local", 1) with
        {
            Repo = repo
        };

        var results = await BranchCleanup.Delete([local], fromRemote: false, null, Cancel.None);

        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Git(repo, "stash", "list", "--format=%gs")).IsEqualTo("On local: Lode deleted:local");
    }

    // One pushed to on its remote since it was last fetched, by someone else say, stays there,
    // as the commits pushed, never seen here, would go with it, deleted. The others picked go
    // from both.
    [Test]
    public async Task ARemoteBranchChangedSinceFetchedIsLeftOnTheRemote()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        var picked = BranchCleanup.Read(repo, Cancel.None)
            .Branches
            .Where(_ => _.Name is "pushed" or "ahead")
            .ToList();
        Git(code.Origin("Repo"), "update-ref", "refs/heads/pushed", "main");

        var results = await BranchCleanup.Delete(picked, fromRemote: true, null, Cancel.None);

        await Assert.That(results.Single().Succeeded).IsFalse();
        await Assert.That(results.Single().Output).Contains("origin/pushed has changed on origin since it was last fetched, so it wasn't deleted");
        await Assert.That(Git(repo, "branch", "--format=%(refname:short)").Split('\n')).IsEquivalentTo(["current", "gone", "local", "main", "merged", "squashed", "worktree"]);
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin").Split('\n').Select(_ => _.Split('\t')[1])).IsEquivalentTo(["refs/heads/main", "refs/heads/pushed"]);
    }

    // A branch git refuses to delete here, checked out in another worktree since the branches
    // were read say, is left on its remote too: it went from origin all the same, though it was
    // still here. The others picked go from both.
    [Test]
    public async Task ABranchNotDeletedHereIsLeftOnItsRemote()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        var listing = BranchCleanup.Read(repo, Cancel.None);
        var picked = listing.Branches
            .Where(_ => _.Name is "pushed" or "ahead")
            .ToList();
        Git(repo, "worktree", "add", code.At("Repo-pushed"), "pushed");

        var results = await BranchCleanup.Delete(picked, fromRemote: true, null, Cancel.None);

        await Assert.That(results.Single().Succeeded).IsFalse();
        await Assert.That(Git(repo, "branch", "--format=%(refname:short)").Split('\n')).IsEquivalentTo(["current", "gone", "local", "main", "merged", "pushed", "squashed", "worktree"]);
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin").Split('\n').Select(_ => _.Split('\t')[1])).IsEquivalentTo(["refs/heads/main", "refs/heads/pushed"]);
    }

    // One already gone from the remote, deleted there by someone else since the last fetch,
    // has nothing left to delete: git refuses the whole push for it, deleting none, so the
    // others were left on the remote, and the lot said to have failed. Each is then deleted
    // alone, the one gone counted as deleted, and dropped from what is known of the remote.
    [Test]
    public async Task ARemoteBranchAlreadyGoneLeavesTheOthersDeleted()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        Git(repo, "push", "origin", "main:spare", "main:other");
        var picked = BranchCleanup.Read(repo, Cancel.None)
            .Branches
            .Where(_ => _.OnlyRemote)
            .ToList();
        Git(code.Origin("Repo"), "branch", "-D", "spare");

        var results = await BranchCleanup.Delete(picked, fromRemote: true, null, Cancel.None);

        await Assert.That(picked.Select(_ => _.Name).Order()).IsEquivalentTo(["origin/other", "origin/spare"]);
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin").Split('\n').Select(_ => _.Split('\t')[1])).DoesNotContain("refs/heads/other");
        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Git(repo, "branch", "-r", "--format=%(refname:short)").Split('\n')).DoesNotContain("origin/spare");
    }

    // In a fork whose main tracks upstream's, as one set to follow the repository it was
    // forked from does, the branches only on a remote are still origin's, the fork's own.
    // Upstream's were taken, as the default branch is weighed against upstream's: others'
    // branches, listed to delete from a repository that isn't the user's.
    [Test]
    public async Task InAForkTrackingUpstreamTheRemotesBranchesAreOrigins()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateFork("Repo");
        Git(repo, "push", "origin", "main:mine");
        Git(repo, "push", "upstream", "main:theirs");
        Git(repo, "fetch", "--multiple", "origin", "upstream");
        Git(repo, "branch", "--set-upstream-to=upstream/main", "main");

        var onlyRemote = BranchCleanup.Read(repo, Cancel.None)
            .Branches
            .Where(_ => _.OnlyRemote)
            .Select(_ => _.Name)
            .ToList();

        await Assert.That(onlyRemote).IsEquivalentTo(["origin/mine"]);
    }

    // Remote branches no local branch tracks are read too, each only on the remote: spare, at
    // main, merged; feature, local's commit, ahead one. Develop, a name kept for good, origin's
    // main, and pushed, which a local branch tracks, aren't. Deleted from the remote, they go
    // from origin, with nothing here to delete.
    [Test]
    public async Task ReadsAndDeletesThoseOnlyOnTheRemote()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        Git(repo, "push", "origin", "main:spare", "local:feature", "main:develop");

        var listing = BranchCleanup.Read(repo, Cancel.None);
        var onlyRemote = listing.Branches
            .Where(_ => _.OnlyRemote)
            .OrderBy(_ => _.Name, StringComparer.Ordinal)
            .ToList();

        await Assert.That(onlyRemote.Select(Describe)).IsEquivalentTo(
            [
                "origin/feature: upstream origin/feature, gone False, unpushed 0, default main, ahead 1, files 1, stashed False",
                "origin/spare: upstream origin/spare, gone False, unpushed 0, default main, ahead 0, files unknown, stashed False"
            ],
            CollectionOrdering.Matching);
        await Assert.That(BranchCleanup.RemoteText(onlyRemote[0])).IsEqualTo("Remote only");
        await Assert.That(BranchCleanup.LosesCommits(onlyRemote[0])).IsTrue();
        await Assert.That(BranchCleanup.LosesCommits(onlyRemote[1])).IsFalse();
        var feature = Git(repo, "rev-parse", "--short", "origin/feature");

        var results = await BranchCleanup.Delete(onlyRemote, fromRemote: true, null, Cancel.None);

        await Assert.That(results.Single().Succeeded).IsTrue();
        // As git's push doesn't say it, and nothing else has it once deleted
        await Assert.That(results.Single().Output).Contains($"origin/feature was at {feature}.");
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin", "spare", "feature")).IsEqualTo("");
        await Assert.That(Git(repo, "branch", "--format=%(refname:short)")).Contains("local");
    }

    // Only on the remote and stale, it isn't suggested, as deleting it deletes its commits for
    // everyone; merged, it is.
    [Test]
    public async Task OnlyOnTheRemoteIsSuggestedOnlyOnceMerged()
    {
        var stale = Weighed("origin/feature", 120, upstream: "origin/feature") with { OnlyRemote = true };
        await Assert.That(Suggest(stale)).IsEqualTo("[ ] origin/feature: No commits in 3 months, but its commits are only on origin");
        await Assert.That(Suggest(stale with { Ahead = 0 })).IsEqualTo("[x] origin/feature: Merged into main");
    }

    // A branch made from another's remote branch tracks it, as git sets one up: git branch fix
    // origin/release say. Deleted from its remote too, that remote branch stays, as it is not
    // the branch's own, which is the one of its name: it went, deleted for everyone, with fix.
    [Test]
    public async Task ARemoteBranchOfAnotherNameIsLeftOnTheRemote()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await Repo(code);
        Git(repo, "branch", "fix", "origin/pushed");
        var listing = BranchCleanup.Read(repo, Cancel.None);
        var picked = listing.Branches
            .Where(_ => _.Name is "fix" or "ahead")
            .ToList();

        var results = await BranchCleanup.Delete(picked, fromRemote: true, null, Cancel.None);

        await Assert.That(picked.Select(_ => $"{_.Name} tracks {_.Upstream}")).IsEquivalentTo(["ahead tracks origin/ahead", "fix tracks origin/pushed"]);
        await Assert.That(results.Single().Succeeded).IsTrue();
        await Assert.That(Git(repo, "branch", "--format=%(refname:short)").Split('\n')).IsEquivalentTo(["current", "gone", "local", "main", "merged", "pushed", "squashed", "worktree"]);
        await Assert.That(Git(repo, "ls-remote", "--heads", "origin").Split('\n').Select(_ => _.Split('\t')[1])).IsEquivalentTo(["refs/heads/main", "refs/heads/pushed"]);
    }

    // The remote branch deleting one from its remote too would delete: the one it tracks, while
    // the remote has it, where that is the branch's own, of its name, but never the default
    // branch or one of the usual long-lived names, whatever tracks it. One only on the remote
    // is its own.
    [Test]
    public Task WhichRemoteBranchWouldBeDeleted()
    {
        BranchCleanup.Branch[] branches =
        [
            Weighed("origin/feature", 1, upstream: "origin/feature") with
            {
                OnlyRemote = true
            },
            Weighed("fix", 1, upstream: "origin/release/2.0"),
            Weighed("Feature", 1, upstream: "origin/feature"),
            Weighed("feature", 1, upstream: "origin/feature"),
            Weighed("feature", 1, upstream: "origin/feature", gone: true),
            Weighed("feature", 1),
            Weighed("feature", 1, upstream: "origin/main"),
            Weighed("feature", 1, upstream: "upstream/Develop"),
            Weighed("feature", 1, upstream: "origin/release", defaultBranch: "release")
        ];

        return Verify(branches.ToDictionary(Tracking, _ => BranchCleanup.RemoteToDelete(_) ?? "(none)"))
            .Snapshot(
                """
                {
                  feature tracking nothing: (none),
                  Feature tracking origin/feature: (none),
                  feature tracking origin/feature: origin/feature,
                  feature tracking origin/feature, gone: (none),
                  feature tracking origin/main: (none),
                  feature tracking origin/release, release the default: (none),
                  feature tracking upstream/Develop: (none),
                  fix tracking origin/release/2.0: (none),
                  origin/feature tracking origin/feature, only on the remote: origin/feature
                }
                """);

        static string Tracking(BranchCleanup.Branch branch)
        {
            var text = $"{branch.Name} tracking {branch.Upstream ?? "nothing"}";
            if (branch.Gone)
            {
                text += ", gone";
            }

            if (branch.OnlyRemote)
            {
                text += ", only on the remote";
            }

            if (branch.Default != "main")
            {
                text += $", {branch.Default} the default";
            }

            return text;
        }
    }

    // A branch's own Delete… offers to delete the branch it tracks from its remote too only
    // where Clean up branches would: the remote branch of its name, while the remote has it, but
    // never one of the default branch's name, release here, of any case, nor one of the usual
    // long-lived names. One only on the remote goes from there anyway, so is offered nothing.
    [Test]
    public Task WhichRemoteBranchDeleteOffers()
    {
        var listing = new GitBranches.Listing("feature", new("release", false, null, false, "origin/release"), [], [], []);
        GitBranches.Branch[] branches =
        [
            new("feature", false, null, false, "origin/feature"),
            new("feature", false, null, false, "origin/feature", Gone: true),
            new("feature", false, null, false),
            new("fix", false, null, false, "origin/release/2.0"),
            new("feature", false, null, false, "origin/main"),
            new("Release", false, null, false, "origin/Release"),
            new("develop", false, null, false, "origin/develop"),
            new("origin/feature", true, null, false)
        ];

        return Verify(branches.ToDictionary(Tracking, _ => BranchCleanup.RemoteToDelete(listing, _) ?? "(none)"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  feature tracking origin/feature: origin/feature,
                  feature tracking origin/feature, gone: (none),
                  feature tracking nothing: (none),
                  fix tracking origin/release/2.0: (none),
                  feature tracking origin/main: (none),
                  Release tracking origin/Release: (none),
                  develop tracking origin/develop: (none),
                  origin/feature tracking nothing, only on the remote: (none)
                }
                """);

        static string Tracking(GitBranches.Branch branch)
        {
            var text = $"{branch.Name} tracking {branch.Upstream ?? "nothing"}";
            if (branch.Gone)
            {
                text += ", gone";
            }

            if (branch.Remote)
            {
                text += ", only on the remote";
            }

            return text;
        }
    }
}
