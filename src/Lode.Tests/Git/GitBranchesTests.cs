using static CodeCommandsTests;

/// <summary>
/// The status bar's branches, read and switched to for real in throwaway repositories in the
/// temp folder, with a bare repository standing in for origin.
/// </summary>
public class GitBranchesTests
{
    // One line of for-each-ref's output: "*" for the branch checked out, its ref, its upstream,
    // and when its last commit was made, each after a NUL.
    static string Ref(string name, string upstream = "", bool current = false, long committed = 1_700_000_000)
    {
        var head = " ";
        if (current)
        {
            head = "*";
        }

        return string.Join('\0', head, name, upstream, committed.ToString(CultureInfo.InvariantCulture));
    }

    // A remote's HEAD's line, which names the branch it is, after the worktree's empty field.
    static string Head(string name, string named) =>
        string.Join('\0', Ref(name), "", named);

    static string Lines(params string[] lines) =>
        string.Join('\n', lines);

    // A branch as the tests show it: its name, and whether it is only on a remote, or has
    // changes stashed, waiting for it.
    static string Describe(GitBranches.Branch branch)
    {
        var text = branch.Name;
        if (branch.Remote)
        {
            text += " (remote)";
        }

        if (branch.Stashed)
        {
            text += " (stashed)";
        }

        return text;
    }

    static object Describe(GitBranches.Listing listing) =>
        new
        {
            listing.Current,
            Default = listing.Default?.Name,
            LongLived = listing.LongLived.Select(Describe),
            Recent = listing.Recent.Select(Describe),
            Other = listing.Other.Select(Describe)
        };

    // The names of the branches a branch dialog, Merge into another branch say, lists to pick
    // from, in order.
    static List<string> ToPick(GitBranches.Listing listing) =>
        BranchActionForm.BranchesOf(listing)
            .Select(_ => _.Name)
            .ToList();

    // Origin's default branch on its own; then those switched to, newest first, each once, not
    // the default again, nor a commit HEAD was detached at, nor a branch since deleted; then the
    // rest, local before remote. A remote branch a local one tracks is listed as the local one.
    [Test]
    public Task ParseGroupsAsGitHubDesktopDoes()
    {
        var refs = Lines(
            Ref("refs/heads/feature-a", "refs/remotes/origin/feature-a"),
            Ref("refs/heads/feature-b", current: true),
            Ref("refs/heads/main", "refs/remotes/origin/main"),
            Ref("refs/heads/zebra"),
            Ref("refs/remotes/origin/HEAD"),
            Ref("refs/remotes/origin/feature-a"),
            Ref("refs/remotes/origin/main"),
            Ref("refs/remotes/origin/only-remote"));
        var reflog = Lines(
            "checkout: moving from feature-a to feature-b",
            "commit: More",
            "checkout: moving from main to feature-a",
            "checkout: moving from feature-b to main",
            "checkout: moving from 1a2b3c4 to feature-b",
            "checkout: moving from main to 1a2b3c4",
            "checkout: moving from deleted to main",
            "checkout: moving from main to deleted");
        var stashes = Lines(
            "On feature-a: Lode:feature-a",
            "WIP on main: 1a2b3c4 Initial",
            "On main: something of the user's own");

        return Verify(Describe(GitBranches.Parse(refs, "main", reflog, stashes)))
            .Snapshot(
                """
                {
                  Current: feature-b,
                  Default: main,
                  LongLived: [],
                  Recent: [
                    feature-b,
                    feature-a (stashed)
                  ],
                  Other: [
                    zebra,
                    origin/only-remote (remote)
                  ]
                }
                """);
    }

    // GitHub Desktop lists five.
    [Test]
    public async Task RecentHoldsFive()
    {
        var names = Enumerable.Range(1, 7).Select(_ => $"branch-{_}").ToList();
        var refs = Lines([.. names.Select(_ => Ref($"refs/heads/{_}"))]);
        var reflog = Lines([.. names.Select(_ => $"checkout: moving from main to {_}")]);

        var listing = GitBranches.Parse(refs, null, reflog, "");

        await Assert.That(listing.Recent.Select(_ => _.Name)).IsEquivalentTo(names.Take(5), CollectionOrdering.Matching);
        await Assert.That(listing.Other.Select(_ => _.Name)).IsEquivalentTo(names.Skip(5), CollectionOrdering.Matching);
    }

    // With no default recorded, as in a repository made by init, main or master, whichever
    // there is; recorded, but with no local branch of it yet, origin's.
    [Test]
    public async Task DefaultWithoutALocalBranchOrARecord()
    {
        var master = GitBranches.Parse(Lines(Ref("refs/heads/feature"), Ref("refs/heads/master")), null, "", "");
        var none = GitBranches.Parse(Ref("refs/heads/feature"), null, "", "");
        var remote = GitBranches.Parse(Lines(Ref("refs/heads/feature"), Ref("refs/remotes/origin/trunk")), "trunk", "", "");

        await Assert.That(master.Default?.Name).IsEqualTo("master");
        await Assert.That(none.Default).IsNull();
        await Assert.That(remote.Default).IsEqualTo(new("origin/trunk", true, DateTimeOffset.FromUnixTimeSeconds(1_700_000_000), false));
        await Assert.That(remote.Other.Select(_ => _.Name)).IsEquivalentTo(["feature"]);
    }

    // Origin's default branch renamed, master to main say, and the local branch still master,
    // tracking it: master is the default, though not of its name. There was none: origin's main
    // isn't listed, as master tracks it, and no local branch has its name.
    [Test]
    public Task TheDefaultIsTheLongLivedBranchTrackingOriginsThoughNamedOtherwise()
    {
        var refs = Lines(
            Ref("refs/heads/feature", "refs/remotes/origin/feature", current: true),
            Ref("refs/heads/master", "refs/remotes/origin/main"),
            Ref("refs/remotes/origin/HEAD"),
            Ref("refs/remotes/origin/feature"),
            Ref("refs/remotes/origin/main"),
            Ref("refs/remotes/origin/master"));
        var reflog = Lines(
            "checkout: moving from master to feature",
            "checkout: moving from feature to master");

        return Verify(Describe(GitBranches.Parse(refs, "main", reflog, "")))
            .Snapshot(
                """
                {
                  Current: feature,
                  Default: master,
                  LongLived: [
                    origin/master (remote)
                  ],
                  Recent: [
                    feature
                  ],
                  Other: []
                }
                """);
    }

    // A branch made from origin's default branch tracks it too, as git switch -c fix origin/main
    // has it, and is no default branch, whichever comes first: with no local branch of the
    // default, origin's is, listed though the fixes track it, to be switched to. There was none.
    [Test]
    public async Task ABranchMadeFromOriginsDefaultIsNotTheDefault()
    {
        var refs = Lines(
            Ref("refs/heads/fix", "refs/remotes/origin/main", current: true),
            Ref("refs/heads/other-fix", "refs/remotes/origin/main"),
            Ref("refs/remotes/origin/HEAD"),
            Ref("refs/remotes/origin/main"));

        var listing = GitBranches.Parse(refs, "main", "", "");

        await Verify(Describe(listing))
            .Snapshot(
                """
                {
                  Current: fix,
                  Default: origin/main,
                  LongLived: [],
                  Recent: [],
                  Other: [
                    fix,
                    other-fix
                  ]
                }
                """);
        await Assert.That(listing.All.Where(listing.IsKeptForGood).Select(_ => _.Name)).IsEquivalentTo(["origin/main"]);
    }

    // In a clone whose main was renamed master, still tracking origin's main: master is the
    // default, and Clean up branches weighs the others against it, rather than say there is none.
    [Test]
    public async Task ReadsADefaultNamedOtherwiseThanOrigins()
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        Scratch.Git(clone, "branch", "-m", "main", "master");
        Scratch.Git(clone, "branch", "feature");

        var listing = GitBranches.Read(clone, Cancel.None);
        var feature = BranchCleanup.Read(clone, Cancel.None).Branches.Single();

        await Assert.That(listing.Default).IsNotNull();
        await Assert.That(listing.Default!.Name).IsEqualTo("master");
        await Assert.That(listing.Default.Upstream).IsEqualTo("origin/main");
        await Assert.That(listing.All.Select(Describe)).IsEquivalentTo(["master", "feature"], CollectionOrdering.Matching);
        await Assert.That(feature.Name).IsEqualTo("feature");
        await Assert.That(feature.Default).IsEqualTo("master");
        await Assert.That(BranchCleanup.Difference(feature)).IsEqualTo("Merged");
    }

    // Git-flow's: origin's HEAD is develop, and develop is checked out, so a branch dialog lists
    // master first, long-lived, before the fixes switched to recently. Switched to more recently
    // than them, it takes none of their five places.
    [Test]
    public async Task GitFlowListsMasterBeforeTheRecent()
    {
        var refs = Lines(
            Ref("refs/heads/develop", "refs/remotes/origin/develop", current: true),
            Ref("refs/heads/fix/access-group-membership-scope"),
            Ref("refs/heads/fix/commitment-link-lists"),
            Ref("refs/heads/fix/filter-permission-guard"),
            Ref("refs/heads/master", "refs/remotes/origin/master"),
            Ref("refs/remotes/origin/HEAD"),
            Ref("refs/remotes/origin/batch-read-checks"),
            Ref("refs/remotes/origin/develop"),
            Ref("refs/remotes/origin/master"));
        var reflog = Lines(
            "checkout: moving from master to develop",
            "checkout: moving from fix/filter-permission-guard to master",
            "checkout: moving from fix/access-group-membership-scope to fix/filter-permission-guard",
            "checkout: moving from fix/commitment-link-lists to fix/access-group-membership-scope",
            "checkout: moving from develop to fix/commitment-link-lists");

        var listing = GitBranches.Parse(refs, "develop", reflog, "");

        await Verify(Describe(listing))
            .Snapshot(
                """
                {
                  Current: develop,
                  Default: develop,
                  LongLived: [
                    master
                  ],
                  Recent: [
                    fix/filter-permission-guard,
                    fix/access-group-membership-scope,
                    fix/commitment-link-lists
                  ],
                  Other: [
                    origin/batch-read-checks (remote)
                  ]
                }
                """);
        await Assert.That(ToPick(listing)[0]).IsEqualTo("master");
    }

    // With main checked out, the default, develop is first to pick, before feature, switched to
    // more recently.
    [Test]
    public async Task DevelopFirstToPickOnMain()
    {
        var refs = Lines(
            Ref("refs/heads/develop"),
            Ref("refs/heads/feature"),
            Ref("refs/heads/main", current: true));
        var reflog = Lines(
            "checkout: moving from feature to main",
            "checkout: moving from develop to feature");

        foreach (var recorded in (string?[]) ["main", null])
        {
            var listing = GitBranches.Parse(refs, recorded, reflog, "");

            await Assert.That(ToPick(listing)).IsEquivalentTo(["develop", "feature"], CollectionOrdering.Matching);
        }
    }

    // With both main and master: recorded nowhere, main is the default and master long-lived;
    // with master recorded, master is, and main long-lived.
    [Test]
    public async Task MainAndMaster()
    {
        var refs = Lines(
            Ref("refs/heads/feature", current: true),
            Ref("refs/heads/main"),
            Ref("refs/heads/master"));

        var unrecorded = GitBranches.Parse(refs, null, "", "");
        var recorded = GitBranches.Parse(refs, "master", "", "");

        await Assert.That(unrecorded.Default?.Name).IsEqualTo("main");
        await Assert.That(unrecorded.LongLived.Select(_ => _.Name)).IsEquivalentTo(["master"]);
        await Assert.That(recorded.Default?.Name).IsEqualTo("master");
        await Assert.That(recorded.LongLived.Select(_ => _.Name)).IsEquivalentTo(["main"]);
        await Assert.That(ToPick(recorded)).IsEquivalentTo(["master", "main"], CollectionOrdering.Matching);
    }

    // Long-lived branches only on origin are listed as origin's, in the order of their names,
    // after a local branch of the name that tracks nothing; another remote's stay with the rest.
    [Test]
    public Task LongLivedOnlyOnOrigin()
    {
        var refs = Lines(
            Ref("refs/heads/develop", current: true),
            Ref("refs/heads/feature", "refs/remotes/origin/feature"),
            Ref("refs/remotes/origin/HEAD"),
            Ref("refs/remotes/origin/develop"),
            Ref("refs/remotes/origin/feature"),
            Ref("refs/remotes/origin/main"),
            Ref("refs/remotes/origin/trunk"),
            Ref("refs/remotes/upstream/master"));

        return Verify(Describe(GitBranches.Parse(refs, "main", "", "")))
            .Snapshot(
                """
                {
                  Current: develop,
                  Default: origin/main,
                  LongLived: [
                    develop,
                    origin/develop (remote),
                    origin/trunk (remote)
                  ],
                  Recent: [],
                  Other: [
                    feature,
                    upstream/master (remote)
                  ]
                }
                """);
    }

    // Kept for good: each remote's default branch, from the branch its HEAD names, and git
    // flow's, as git flow AVH and git-flow-next keep them, its kinds of branch, feature say,
    // passed over. A HEAD that names no branch of its remote is passed over too. Where git flow
    // keeps none, as it isn't set up, those named as such branches usually are.
    [Test]
    public async Task ParsesWhatIsKeptForGood()
    {
        var refs = Lines(
            Ref("refs/heads/main", current: true),
            Head("refs/remotes/origin/HEAD", "refs/remotes/origin/develop"),
            Head("refs/remotes/upstream/HEAD", "refs/remotes/upstream/stable"),
            Head("refs/remotes/odd/HEAD", "refs/remotes/other/main"),
            Head("refs/remotes/bare/HEAD", ""));
        var gitFlow = Lines(
            "gitflow.branch.master main",
            "gitflow.branch.develop develop",
            "gitflow.branch.Production.type base",
            "gitflow.branch.production.parent main",
            "gitflow.branch.feature.type topic",
            "gitflow.branch.feature.prefix feature/");

        var kept = GitBranches.Parse(refs, null, "", "", gitFlow).KeptNames;
        var unset = GitBranches.Parse(Ref("refs/heads/main", current: true), null, "", "").KeptNames;

        await Assert.That(kept.Order(StringComparer.Ordinal)).IsEquivalentTo(["Production", "develop", "main", "stable"], CollectionOrdering.Matching);
        await Assert.That(unset.Order(StringComparer.Ordinal)).IsEquivalentTo(["dev", "develop", "development", "main", "master", "trunk"], CollectionOrdering.Matching);
    }

    // Kept for good, so never deleted from here, by a branch's Delete… or by Clean up branches:
    // the default branch, develop; those of a name kept for good, of any case, Dev; and a
    // remote's branch of such a name, origin/main and upstream's develop. Not master, deleted
    // from origin, as it is once renamed main there, nor the rest.
    [Test]
    public async Task WhichAreKeptForGood()
    {
        var refs = Lines(
            Ref("refs/heads/Dev"),
            Ref("refs/heads/develop", "refs/remotes/origin/develop", current: true),
            Ref("refs/heads/feature", "refs/remotes/origin/feature"),
            Ref("refs/heads/master", "refs/remotes/origin/master"),
            Head("refs/remotes/origin/HEAD", "refs/remotes/origin/develop"),
            Ref("refs/remotes/origin/develop"),
            Ref("refs/remotes/origin/feature"),
            Ref("refs/remotes/origin/main"),
            Ref("refs/remotes/origin/spare"),
            Ref("refs/remotes/upstream/develop"));

        var listing = GitBranches.Parse(refs, "develop", "", "");

        await Assert.That(listing.All.Where(_ => _.Gone).Select(_ => _.Name)).IsEquivalentTo(["master"]);
        await Assert.That(listing.All.Where(listing.IsKeptForGood).Select(_ => _.Name).Order(StringComparer.Ordinal))
            .IsEquivalentTo(["Dev", "develop", "origin/main", "upstream/develop"], CollectionOrdering.Matching);
    }

    // The default branch only on origin, no local branch of it made yet, is kept for good, as is
    // another remote's branch of its name.
    [Test]
    public async Task TheDefaultOnlyOnOriginIsKeptForGood()
    {
        var refs = Lines(
            Ref("refs/heads/feature", current: true),
            Ref("refs/remotes/origin/release"),
            Ref("refs/remotes/upstream/release"),
            Ref("refs/remotes/upstream/spare"));
        var gitFlow = "gitflow.branch.develop next";

        var listing = GitBranches.Parse(refs, "release", "", "", gitFlow);

        await Assert.That(listing.Default?.Name).IsEqualTo("origin/release");
        await Assert.That(listing.All.Where(listing.IsKeptForGood).Select(_ => _.Name).Order(StringComparer.Ordinal))
            .IsEquivalentTo(["origin/release", "upstream/release"], CollectionOrdering.Matching);
    }

    [Test]
    public Task Ago()
    {
        var now = new DateTimeOffset(2026, 11, 21, 12, 0, 0, TimeSpan.Zero);
        return Verify(
            new[]
                {
                    TimeSpan.FromSeconds(-5),
                    TimeSpan.FromSeconds(30),
                    TimeSpan.FromMinutes(1),
                    TimeSpan.FromMinutes(59),
                    TimeSpan.FromHours(1),
                    TimeSpan.FromHours(15),
                    TimeSpan.FromDays(1),
                    TimeSpan.FromDays(29),
                    TimeSpan.FromDays(45),
                    TimeSpan.FromDays(364),
                    TimeSpan.FromDays(800)
                }
                .Select(_ => $"{_} -> {GitBranches.Ago(now - _, now)}"))
                .Snapshot(
                    """
                    [
                      -00:00:05 -> just now,
                      00:00:30 -> just now,
                      00:01:00 -> 1 min,
                      00:59:00 -> 59 min,
                      01:00:00 -> 1 hour,
                      15:00:00 -> 15 hours,
                      1.00:00:00 -> 1 day,
                      29.00:00:00 -> 29 days,
                      45.00:00:00 -> 1 month,
                      364.00:00:00 -> 12 months,
                      800.00:00:00 -> 2 years
                    ]
                    """);
    }

    // A repository made by init has no default recorded, so main is; a branch pushed without
    // tracking is listed both ways, and one whose local branch was deleted only as origin's.
    [Test]
    public async Task ReadsARepository()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "tracked");
        Scratch.Git(repo, "push", "-u", "origin", "tracked");
        Scratch.Git(repo, "switch", "-c", "gone");
        Scratch.Git(repo, "push", "origin", "gone");
        Scratch.Git(repo, "switch", "-c", "untracked");
        Scratch.Git(repo, "push", "origin", "untracked");
        Scratch.Git(repo, "branch", "-D", "gone");

        var listing = GitBranches.Read(repo, Cancel.None);

        await Assert.That(listing.Error).IsNull();
        await Assert.That(listing.Current).IsEqualTo("untracked");
        await Assert.That(listing.Default?.Name).IsEqualTo("main");
        await Assert.That(listing.Recent.Select(Describe)).IsEquivalentTo(["untracked", "tracked"], CollectionOrdering.Matching);
        await Assert.That(listing.Other.Select(Describe)).IsEquivalentTo(["origin/gone (remote)", "origin/untracked (remote)"], CollectionOrdering.Matching);
        await Assert.That(listing.Recent[0].Committed).IsNotNull();
    }

    // A folder git doesn't know is no repository: it says why, rather than listing nothing.
    [Test]
    public async Task ReadingNoRepositorySaysWhy()
    {
        using var code = new Scratch();

        var listing = GitBranches.Read(code.Root, Cancel.None);

        await Assert.That(listing.Error).IsNotNull();
        await Assert.That(listing.IsEmpty).IsTrue();
    }

    // With log.showSignature set, as it can be for every git log of the user's own, the
    // branches are read without a signature checked: git ran gpg for each entry of HEAD's
    // reflog whose commit is signed, a thousand of them at most, to find the branches switched
    // to, and wrote what gpg said among them. A stand-in signs, as gpg would, and would check,
    // here a script noting each time it is run.
    [Test]
    public async Task ReadingChecksNoSignature()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var ran = code.At("gpg.log");
        var gpg = code.At("gpg.sh");
        await File.WriteAllTextAsync(
            gpg,
            $"""
                #!/bin/sh
                echo "$*" >> '{ran.Replace('\\', '/')}'
                cat > /dev/null
                printf -- '-----BEGIN PGP SIGNATURE-----\nstand-in\n-----END PGP SIGNATURE-----\n'
                printf '\n[GNUPG:] SIG_CREATED D 1 8 00 0 STAND-IN\n' >&2
                """.ReplaceLineEndings("\n"));
        Scratch.Git(repo, "config", "gpg.program", gpg.Replace('\\', '/'));
        Scratch.Git(repo, "config", "log.showSignature", "true");
        Scratch.Git(repo, "-c", "commit.gpgSign=true", "commit", "--allow-empty", "-m", "Signed");
        Scratch.Git(repo, "switch", "-c", "feature");
        Scratch.Git(repo, "switch", "main");
        var signing = (await File.ReadAllLinesAsync(ran)).Length;

        var listing = GitBranches.Read(repo, Cancel.None);

        await Assert.That(Scratch.Git(repo, "cat-file", "commit", "HEAD")).Contains("gpgsig ");
        await Assert.That(signing).IsEqualTo(1);
        await Assert.That((await File.ReadAllLinesAsync(ran)).Length).IsEqualTo(1);
        await Assert.That(listing.Error).IsNull();
        await Assert.That(listing.Recent.Select(_ => _.Name)).IsEquivalentTo(["feature"]);
    }

    static GitBranches.Branch Local(string name) =>
        new(name, false, null, false);

    static string Branch(string repo) =>
        Scratch.Git(repo, "branch", "--show-current");

    static string Read(string repo, string file) =>
        File.ReadAllText(Path.Combine(repo, file));

    static void Write(string repo, string file, string text) =>
        File.WriteAllText(Path.Combine(repo, file), text);

    static string Stashes(string repo) =>
        Scratch.Git(repo, "stash", "list", "--format=%gs");

    [Test]
    public async Task SwitchesToALocalBranch()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");

        var result = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("feature");
    }

    // As GitHub Desktop does: a local branch of its name, tracking it.
    [Test]
    public async Task SwitchingToARemoteBranchMakesALocalOneTrackingIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Scratch.Git(repo, "push", "origin", "feature");
        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "branch", "-D", "feature");

        var result = GitBranches.Switch(repo, "main", new("origin/feature", true, null, false), leave: false, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Scratch.Git(repo, "rev-parse", "--abbrev-ref", "feature@{upstream}")).IsEqualTo("origin/feature");
    }

    // The changes left on a branch go with it when it is renamed, to be put back on coming
    // back to it under its new name. They are kept for it by its name, so they stayed for a
    // branch there no longer was, never put back.
    [Test]
    public async Task ChangesLeftOnABranchGoWithItRenamed()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "changed");
        GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);

        var renamed = GitBranches.Rename(repo, "feature", "renamed", Cancel.None);
        var stashes = Stashes(repo);
        var back = GitBranches.Switch(repo, "main", Local("renamed"), leave: false, Cancel.None);

        await Assert.That(renamed.Succeeded).IsTrue();
        await Assert.That(stashes).IsEqualTo("On renamed: Lode:renamed");
        await Assert.That(back.Succeeded).IsTrue();
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
        await Assert.That(Stashes(repo)).IsEqualTo("");
    }

    // The changes left on a branch deleted are kept, in Stashed changes, as no branch's: a
    // branch made later with the same name had them put back on it, on first coming to it.
    // Stashed changes says what they are, changes left on a branch since deleted: marked as
    // those a switch couldn't stash are, they were said to be those, of a switch never made.
    [Test]
    public async Task ChangesLeftOnABranchDeletedAreNoLaterBranchs()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "changed");
        GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);

        var deleted = GitBranches.Delete(repo, Local("feature"), alsoOnRemote: false, switchTo: null, Cancel.None);
        Scratch.Git(repo, "branch", "feature");
        var back = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(deleted.Succeeded).IsTrue();
        await Assert.That(back.Succeeded).IsTrue();
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("original");
        await Assert.That(Stashes(repo)).IsEqualTo("On feature: Lode deleted:feature");
        await Assert.That(GitStashes.Read(repo, Cancel.None).Single().Text).IsEqualTo("Changes left on feature, since deleted");
    }

    // Left, a change and a file git doesn't track are stashed, and the branch switched to has
    // neither; back on the branch they were left on, both are put back, and the stash is gone.
    [Test]
    public async Task ChangesLeftOnABranchComeBackWithIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "changed");
        Write(repo, "new.txt", "new");

        var away = GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);

        await Assert.That(away.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("original");
        await Assert.That(File.Exists(Path.Combine(repo, "new.txt"))).IsFalse();
        await Assert.That(Stashes(repo)).IsEqualTo("On feature: Lode:feature");
        await Assert.That(GitBranches.Read(repo, Cancel.None).Recent.Single(_ => _.Name == "feature").Stashed).IsTrue();

        var back = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(back.Succeeded).IsTrue();
        await Assert.That(back.Output).Contains("Put back the changes left on feature.");
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
        await Assert.That(Read(repo, "new.txt")).IsEqualTo("new");
        await Assert.That(Stashes(repo)).IsEqualTo("");
    }

    // The stashes are the repository's, shared by its worktrees: one made in another, while
    // this one's is waiting to be put back, takes its place as the newest. What is put back is
    // the stash it was, by its commit, and that is the one dropped: by its place, the other
    // worktree's changes came back here, and this one's were left hidden in a stash.
    [Test]
    public async Task AStashIsPutBackByItsCommitNotItsPlace()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "mine");
        Scratch.Git(repo, "stash", "push", "-m", "mine");
        var mine = Scratch.Git(repo, "rev-parse", "refs/stash");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "another worktree's");
        Scratch.Git(repo, "stash", "push", "-m", "theirs");

        var popped = GitBranches.Pop(repo, mine, Cancel.None);

        await Assert.That(popped.Succeeded).IsTrue();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("mine");
        await Assert.That(Scratch.Git(repo, "stash", "list", "--format=%gs")).IsEqualTo("On main: theirs");
    }

    // The changes are never left hidden in a stash on a branch that wasn't left.
    [Test]
    public async Task ChangesLeftAreBackWhenTheSwitchFails()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Write(repo, "tracked.txt", "changed");

        var result = GitBranches.Switch(repo, "main", Local("missing"), leave: true, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("The changes were put back.");
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
        await Assert.That(Stashes(repo)).IsEqualTo("");
    }

    // Asked to leave changes there turn out to be none of, there is nothing to put back: a stash
    // of the user's own is left alone.
    [Test]
    public async Task LeavingNoChangesTouchesNoStash()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Write(repo, "tracked.txt", "theirs");
        Scratch.Git(repo, "stash", "push", "-m", "their own");

        var result = GitBranches.Switch(repo, "main", Local("missing"), leave: true, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("original");
        await Assert.That(Stashes(repo)).IsEqualTo("On main: their own");
    }

    [Test]
    public async Task ChangesBroughtComeAlong()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        Write(repo, "tracked.txt", "changed");

        var result = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
    }

    // Git refuses to overwrite a change with the branch's own, so nothing is switched and the
    // change is as it was.
    [Test]
    public async Task ChangesThatWouldBeOverwrittenStopTheSwitch()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "feature's");
        Scratch.Git(repo, "commit", "-am", "Feature");
        Scratch.Git(repo, "switch", "main");
        Write(repo, "tracked.txt", "changed");

        var result = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("would be overwritten");
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
    }

    // The branch moved on since, in a way that clashes with the changes left on it: switched all
    // the same, it says so, and the changes are still stashed, though no longer as the branch's
    // to put back. With the clash settled and committed, coming back again leaves them there,
    // rather than putting them back to clash again.
    [Test]
    public async Task ChangesThatClashStayStashed()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "left");
        GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);
        Scratch.Git(repo, "switch", "feature");
        Write(repo, "tracked.txt", "moved on");
        Scratch.Git(repo, "commit", "-am", "Moved on");
        Scratch.Git(repo, "switch", "main");

        var result = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);
        var stashes = Stashes(repo);
        Write(repo, "tracked.txt", "settled");
        Scratch.Git(repo, "commit", "-am", "Settled");
        Scratch.Git(repo, "switch", "main");
        var again = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("couldn't all be put back, so they are still stashed, in stash@{0}");
        await Assert.That(stashes).IsEqualTo("On feature: Lode clashed:feature");
        await Assert.That(again.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("settled");
        await Assert.That(Stashes(repo)).IsEqualTo("On feature: Lode clashed:feature");
    }

    // Git keeps the stash before it clears what it stashed from the folder, the files it doesn't
    // track first. With one of those that another program has open, sharing reading but not
    // deleting, as an editor might, the clearing fails, and so does the stash, though the changes
    // are in it by then: the other new files are gone from the folder, and the changes to the
    // files git tracks are still there, as git stopped before them. Not switched, the folder is
    // as it was, the new files back, and no stash is left, to be put back on coming back to the
    // branch later, onto whatever is there then. Open sharing nothing, git couldn't read it to
    // stash it, and nothing changes at all.
    [Test]
    public async Task AStashGitCouldNotFinishLeavesTheChangesAsTheyWere()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "changed");
        Write(repo, "staged.txt", "staged");
        Scratch.Git(repo, "add", "staged.txt");
        Write(repo, "new.txt", "new");
        Directory.CreateDirectory(Path.Combine(repo, "folder"));
        Write(repo, @"folder\deep.txt", "deep");
        Write(repo, "open.txt", "open");
        var status = Scratch.Git(repo, "status", "--porcelain");
        CodeCommands.RepoResult result;
        await using (new FileStream(Path.Combine(repo, "open.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);
        }

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("Couldn't stash the changes, so not switched");
        await Assert.That(result.Output).Contains("Nothing is left stashed: the changes are here, as they were.");
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo(status);
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
        await Assert.That(Read(repo, "new.txt")).IsEqualTo("new");
        await Assert.That(Read(repo, @"folder\deep.txt")).IsEqualTo("deep");
        await Assert.That(Read(repo, "open.txt")).IsEqualTo("open");
        await Assert.That(Stashes(repo)).IsEqualTo("");

        // The changes discarded since, and feature left and come back to, they aren't put back.
        Scratch.Git(repo, "reset", "--hard");
        Scratch.Git(repo, "clean", "-fd");
        GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);
        var back = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(back.Succeeded).IsTrue();
        await Assert.That(back.Output).DoesNotContain("Put back");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("original");
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo("");
    }

    // A file git tracks that another program has open, as a spreadsheet open in Excel is: git
    // stashes it, reading it, clears the new files from the folder, then puts back the files it
    // tracks as the last commit has them, every one but that, which it can't replace, and fails.
    // Not switched, the folder is as it was, what is staged staged still, and no stash is left.
    [Test]
    public async Task AStashGitCouldNotFinishOverAnOpenTrackedFileLeavesTheChangesAsTheyWere()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Write(repo, "open.txt", "original");
        Write(repo, "staged.txt", "original");
        Scratch.Git(repo, "add", "open.txt", "staged.txt");
        Scratch.Git(repo, "commit", "-m", "More");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "changed");
        Write(repo, "open.txt", "changed");
        Write(repo, "staged.txt", "staged");
        Scratch.Git(repo, "add", "staged.txt");
        Write(repo, "staged.txt", "staged, then changed");
        Write(repo, "new.txt", "new");
        var status = Scratch.Git(repo, "status", "--porcelain");
        CodeCommands.RepoResult result;
        await using (new FileStream(Path.Combine(repo, "open.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);
        }

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("Couldn't stash the changes, so not switched");
        await Assert.That(result.Output).Contains("Nothing is left stashed: the changes are here, as they were.");
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo(status);
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
        await Assert.That(Read(repo, "open.txt")).IsEqualTo("changed");
        await Assert.That(Read(repo, "staged.txt")).IsEqualTo("staged, then changed");
        await Assert.That(Scratch.Git(repo, "show", ":staged.txt")).IsEqualTo("staged");
        await Assert.That(Read(repo, "new.txt")).IsEqualTo("new");
        await Assert.That(Stashes(repo)).IsEqualTo("");
    }

    // Should a change of a stash git couldn't finish not go back, a file another program opened
    // since, say, the stash is kept, but not as changes left on the branch, which coming back to
    // it would put back: Stashed changes has it, to restore.
    [Test]
    public async Task AStashGitCouldNotFinishThatCantAllGoBackIsKeptButNotAsTheBranchs()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "changed");
        Write(repo, "new.txt", "new");
        Scratch.Git(repo, "stash", "push", "--include-untracked", "-m", GitBranches.StashMarker + "feature");
        var stash = Scratch.Git(repo, "rev-parse", "refs/stash");
        CodeCommands.RepoResult result;
        await using (new FileStream(Path.Combine(repo, "tracked.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            result = GitBranches.Unstash(repo, stash, "feature", new(repo, false, "Couldn't stash the changes, so not switched"));
        }

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).Contains("The changes couldn't all be put back, so they are still stashed, in stash@{0}");
        await Assert.That(Read(repo, "new.txt")).IsEqualTo("new");
        await Assert.That(Stashes(repo)).IsEqualTo("On feature: Lode kept:feature");
        await Assert.That(Scratch.Git(repo, "rev-parse", "refs/stash")).IsEqualTo(stash);
        await Assert.That(GitBranches.Read(repo, Cancel.None).Recent.Single(_ => _.Name == "feature").Stashed).IsFalse();
        await Assert.That(GitStashes.Read(repo, Cancel.None).Single().Text).IsEqualTo("Changes on feature a switch couldn't stash, not all put back");
    }

    // Changes brought to a branch that has some left on it already: those left stay stashed,
    // rather than being mixed in.
    [Test]
    public async Task ChangesLeftWaitWhileThereAreOthers()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "left");
        GitBranches.Switch(repo, "feature", Local("main"), leave: true, Cancel.None);
        Write(repo, "new.txt", "brought");

        var result = GitBranches.Switch(repo, "main", Local("feature"), leave: false, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).Contains("The changes left on feature are still stashed, in stash@{0}, as there are changes here already.");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("original");
        await Assert.That(Read(repo, "new.txt")).IsEqualTo("brought");
        await Assert.That(Stashes(repo)).IsEqualTo("On feature: Lode:feature");
    }

    // A commit pushed from elsewhere, to the branch a clone has, and to one it has only as
    // origin's: switching fetches origin first, so the one only on origin gets its local branch
    // at the commit origin has now, and the local one is behind origin by what it hasn't, as the
    // status bar counts it, though it isn't moved.
    [Test]
    public async Task FetchesTheRemoteBeforeSwitching()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Scratch.Git(repo, "push", "origin", "feature");
        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "branch", "-D", "feature");
        Scratch.Git(repo, "switch", "-c", "work");
        var elsewhere = code.Clone("Repo", "Elsewhere");
        var onMain = await CommitAndPush(elsewhere, "main");
        Scratch.Git(elsewhere, "switch", "feature");
        var onFeature = await CommitAndPush(elsewhere, "feature");

        var toMain = GitBranches.FetchAndSwitch(repo, "work", Tracking("main"), leave: false, null, Cancel.None);
        var toFeature = GitBranches.FetchAndSwitch(repo, "main", new("origin/feature", true, null, false), leave: false, null, Cancel.None);

        await Assert.That(toMain.Succeeded).IsTrue();
        await Assert.That(toFeature.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(repo, "rev-parse", "origin/main")).IsEqualTo(onMain);
        await Assert.That(Scratch.Git(repo, "rev-list", "--count", "main..origin/main")).IsEqualTo("1");
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(onFeature);
    }

    // A local branch tracking nothing has no remote to fetch, so none is.
    [Test]
    public async Task ABranchTrackingNothingIsSwitchedToWithoutFetching()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");

        var result = GitBranches.FetchAndSwitch(repo, "main", Local("feature"), leave: false, null, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(File.Exists(Path.Combine(repo, ".git", "FETCH_HEAD"))).IsFalse();
    }

    // The fetch the branches started as they opened, of the remote the branch is on, isn't made
    // again: what was pushed since stays unfetched.
    [Test]
    public async Task AFetchOfTheSameRemoteIsNotMadeAgain()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        var before = Scratch.Git(repo, "rev-parse", "origin/main");
        var elsewhere = code.Clone("Repo", "Elsewhere");
        await CommitAndPush(elsewhere, "main");
        var fetched = new GitBranches.RemoteFetch("origin", new(repo, true, ""));

        var result = GitBranches.FetchAndSwitch(repo, "work", Tracking("main"), leave: false, fetched, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(Scratch.Git(repo, "rev-parse", "origin/main")).IsEqualTo(before);
    }

    // Offline, or as the fetch would have to ask for a sign-in, it switches all the same, and
    // says why what origin has is as of its last fetch.
    [Test]
    public async Task AFetchThatFailsStillSwitches()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        Scratch.Git(repo, "remote", "set-url", "origin", code.At("missing.git"));

        var result = GitBranches.FetchAndSwitch(repo, "work", Tracking("main"), leave: false, null, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).StartsWith("Couldn't fetch origin first, so what origin has is as of its last fetch:");
        await Assert.That(Branch(repo)).IsEqualTo("main");
    }

    // The fetch the branches started as they opened, still going, on a connection that stalled
    // say, holds the switch only so long: it switches all the same, with what origin had when
    // last fetched, and says so, fetching nothing beside the one still going. It waited for as
    // long as that fetch hung, which git can for ever.
    [Test]
    public async Task AFetchStillGoingHoldsTheSwitchOnlySoLong()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        var stalled = new TaskCompletionSource<GitBranches.RemoteFetch?>();

        var result = await GitBranches.SwitchOnceFetched(repo, "work", Tracking("main"), leave: false, stalled.Task, Cancel.None, TimeSpan.FromMilliseconds(500))
            .WaitAsync(TimeSpan.FromSeconds(20));

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).StartsWith("Couldn't fetch origin first, so what origin has is as of its last fetch:\norigin was still being fetched");
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(File.Exists(Path.Combine(repo, ".git", "FETCH_HEAD"))).IsFalse();
    }

    // Cancelled while it waits for that fetch, nothing is switched: the wait ends at once, not
    // once it has gone on long enough for the switch to go ahead.
    [Test]
    public async Task CancelledWaitingForTheFetchNothingIsSwitched()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        var stalled = new TaskCompletionSource<GitBranches.RemoteFetch?>();
        using var cancelling = new CancelSource(TimeSpan.FromMilliseconds(300));

        var switching = GitBranches.SwitchOnceFetched(repo, "work", Tracking("main"), leave: false, stalled.Task, cancelling.Token, TimeSpan.FromSeconds(20));

        await Assert.That(() => switching.WaitAsync(TimeSpan.FromSeconds(20), Cancel.None)).Throws<OperationCanceledException>();
        await Assert.That(Branch(repo)).IsEqualTo("work");
    }

    // The fetch a switch makes itself, of a remote that has stopped answering, holds it only so
    // long too: Git switch branch…, across the repositories of a folder, waited on each for as
    // long as it hung. The fetch goes on, until the remote lets go of it, or it is stopped.
    [Test]
    public async Task ItsOwnFetchStillGoingHoldsTheSwitchOnlySoLong()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        using var silent = new Silent();
        Scratch.Git(repo, "remote", "set-url", "origin", silent.Url);
        Scratch.Git(repo, "config", "http.proxy", "");

        var result = await Task.Run(() => GitBranches.FetchAndSwitch(repo, "work", Tracking("main"), leave: false, null, Cancel.None, TimeSpan.FromSeconds(2)))
            .WaitAsync(TimeSpan.FromSeconds(30));
        using (var stillFetching = FetchTurn.Take(repo, Cancel.None, TimeSpan.Zero))
        {
            await Assert.That(stillFetching.Has).IsFalse();
        }

        // Hung up on, the fetch ends, and lets go of the repository's turn.
        silent.Dispose();
        using var ended = FetchTurn.Take(repo, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).StartsWith("Couldn't fetch origin first, so what origin has is as of its last fetch:\norigin was still being fetched");
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(ended.Has).IsTrue();
    }

    // Cancelled while its own fetch is going, the fetch is stopped, letting go of the
    // repository's turn, and nothing is switched, which the switch says.
    [Test]
    public async Task CancelledWhileItsOwnFetchIsGoingNothingIsSwitched()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        using var silent = new Silent();
        Scratch.Git(repo, "remote", "set-url", "origin", silent.Url);
        Scratch.Git(repo, "config", "http.proxy", "");
        using var cancelling = new CancelSource(TimeSpan.FromSeconds(1));

        var result = await Task.Run(() => GitBranches.FetchAndSwitch(repo, "work", Tracking("main"), leave: false, null, cancelling.Token, TimeSpan.FromSeconds(20)), Cancel.None)
            .WaitAsync(TimeSpan.FromSeconds(30), Cancel.None);
        using var turn = FetchTurn.Take(repo, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).IsEqualTo("Cancelled");
        await Assert.That(Branch(repo)).IsEqualTo("work");
        await Assert.That(turn.Has).IsTrue();
    }

    // The fetch the branches make as they open is stopped once it has gone on too long, on a
    // remote that has stopped answering here, and says so, letting go of the repository's turn
    // to fetch. Git waits on such a connection for ever, and it held the turn for as long: the
    // background fetch of the repository waited for it, and never fetched again.
    [Test]
    public async Task TheFetchAsTheBranchesOpenIsStoppedOnceItHasGoneOnTooLong()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var silent = new Silent();
        Scratch.Git(repo, "remote", "set-url", "origin", silent.Url);
        Scratch.Git(repo, "config", "http.proxy", "");
        var listing = GitBranches.Read(repo, Cancel.None);

        var fetched = await GitBranches.FetchAsOpened(repo, Task.FromResult(listing), TimeSpan.FromSeconds(2))
            .WaitAsync(TimeSpan.FromSeconds(30));
        using var turn = FetchTurn.Take(repo, Cancel.None, TimeSpan.Zero);

        await Assert.That(fetched!.Remote).IsEqualTo("origin");
        await Assert.That(fetched.Result.Succeeded).IsFalse();
        await Assert.That(fetched.Result.Output).EndsWith("Stopped, as it had gone on too long: origin may have stopped answering.");
        await Assert.That(GitBranches.Brought(fetched)).IsFalse();
        await Assert.That(turn.Has).IsTrue();
    }

    /// <summary>
    /// Stands in for a remote that has stopped answering: git connects to it, on the loopback
    /// address, so nothing leaves the machine, and is told nothing, so waits on it until it is
    /// disposed, which hangs up.
    /// </summary>
    sealed class Silent : IDisposable
    {
        TcpListener listener = new(IPAddress.Loopback, 0);

        public Silent()
        {
            listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint) listener.LocalEndpoint).Port}/octo/repo.git";
        }

        public string Url { get; }

        public void Dispose() =>
            listener.Stop();
    }

    // As the branches open: origin, which the branch checked out tracks, is fetched, and the
    // branches read again have the one pushed from elsewhere since. A fetch that brought nothing
    // has the branches stay as they are.
    [Test]
    public async Task FetchesAsTheBranchesOpenThenReadsThemAgain()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var elsewhere = code.Clone("Repo", "Elsewhere");
        Scratch.Git(elsewhere, "switch", "-c", "pushed");
        await CommitAndPush(elsewhere, "pushed");

        var fetching = GitBranches.FetchAsOpened(repo, Task.FromResult(GitBranches.Read(repo, Cancel.None)));
        var again = await GitBranches.ReadOnceFetched(repo, fetching);
        var nothingNew = GitBranches.FetchAsOpened(repo, Task.FromResult(GitBranches.Read(repo, Cancel.None)));
        var notAgain = await GitBranches.ReadOnceFetched(repo, nothingNew);

        var fetched = (await fetching)!;
        await Assert.That(fetched.Remote).IsEqualTo("origin");
        await Assert.That(fetched.Result.Succeeded).IsTrue();
        await Assert.That(again!.Other.Select(Describe)).Contains("origin/pushed (remote)");
        await Assert.That((await nothingNew)!.Result.Succeeded).IsTrue();
        await Assert.That(notAgain).IsNull();
    }

    // With no remote, nothing is fetched as the branches open.
    [Test]
    public async Task NothingIsFetchedAsTheBranchesOpenWithNoRemote()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "remote", "remove", "origin");

        var fetched = await GitBranches.FetchAsOpened(repo, Task.FromResult(GitBranches.Read(repo, Cancel.None)));

        await Assert.That(fetched).IsNull();
    }

    // The remote a branch is on: the one only on it, the one a local branch tracks, or none.
    [Test]
    [Arguments("origin/feature", true, null, "origin")]
    [Arguments("main", false, "upstream/main", "upstream")]
    [Arguments("feature", false, null, null)]
    public async Task TheRemoteABranchIsOn(string name, bool remote, string? upstream, string? expected)
    {
        var branch = new GitBranches.Branch(name, remote, null, false, upstream);

        await Assert.That(GitBranches.RemoteOf(branch)).IsEqualTo(expected);
    }

    static GitBranches.Branch Tracking(string name) =>
        new(name, false, null, false, $"origin/{name}");

    // A commit made on the branch checked out, and pushed to origin's branch of that name.
    static async Task<string> CommitAndPush(string repo, string branch)
    {
        await File.WriteAllTextAsync(Path.Combine(repo, $"{branch}.txt"), branch);
        Scratch.Git(repo, "add", ".");
        Scratch.Git(repo, "commit", "-m", branch);
        Scratch.Git(repo, "push", "origin", branch);
        return Scratch.Git(repo, "rev-parse", "HEAD");
    }

    [Test]
    public async Task CreateMakesABranchAndSwitchesToIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Write(repo, "tracked.txt", "changed");

        var result = GitBranches.Create(repo, "feature", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("feature");
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
    }

    // History's Create branch from commit: the branch is made at the commit picked, not the one
    // checked out, and switched to, what is uncommitted coming along where git can bring it.
    // Where it can't, a file the commit has otherwise changed, nothing is made.
    [Test]
    public async Task CreateMakesABranchAtTheCommitPicked()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var picked = Scratch.Git(repo, "rev-parse", "HEAD");
        Write(repo, "later.txt", "later");
        Scratch.Git(repo, "add", "later.txt");
        Scratch.Git(repo, "commit", "-m", "Later");
        Write(repo, "tracked.txt", "changed");

        var result = GitBranches.Create(repo, "from-commit", Cancel.None, at: picked);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("from-commit");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(picked);
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
        await Assert.That(File.Exists(Path.Combine(repo, "later.txt"))).IsFalse();

        Scratch.Git(repo, "switch", "-q", "main");
        Scratch.Git(repo, "checkout", "--", "tracked.txt");
        Write(repo, "later.txt", "uncommitted");
        var refused = GitBranches.Create(repo, "overwriting", Cancel.None, at: picked);

        await Assert.That(refused.Succeeded).IsFalse();
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(Branches(repo)).DoesNotContain("overwriting");
        await Assert.That(Read(repo, "later.txt")).IsEqualTo("uncommitted");
    }

    // History's Checkout commit: the commit picked checked out on no branch, the branch left
    // where it was, what is uncommitted coming along, as git brings it.
    [Test]
    public async Task CheckoutCommitDetachesAtTheCommitPicked()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var picked = Scratch.Git(repo, "rev-parse", "HEAD");
        Write(repo, "later.txt", "later");
        Scratch.Git(repo, "add", "later.txt");
        Scratch.Git(repo, "commit", "-m", "Later");
        var later = Scratch.Git(repo, "rev-parse", "HEAD");
        Write(repo, "tracked.txt", "changed");

        var result = GitBranches.CheckoutCommit(repo, picked, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(picked);
        await Assert.That(Scratch.Git(repo, "branch", "--show-current")).IsEqualTo("");
        await Assert.That(Scratch.Git(repo, "rev-parse", "main")).IsEqualTo(later);
        await Assert.That(Read(repo, "tracked.txt")).IsEqualTo("changed");
    }

    [Test]
    public async Task CreateRefusesANameGitWont()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");

        var result = GitBranches.Create(repo, "two..dots", Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(Branch(repo)).IsEqualTo("main");
    }

    static string Branches(string repo) =>
        Scratch.Git(repo, "for-each-ref", "--format=%(refname:short)", "refs/heads");

    static string OriginBranches(Scratch code, string name) =>
        Scratch.Git(code.Origin(name), "for-each-ref", "--format=%(refname:short)", "refs/heads");

    // What the right-click entries need to know of a local branch: the branch it tracks.
    [Test]
    public async Task ReadsWhatEachBranchTracks()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "local-only");

        var listing = GitBranches.Read(repo, Cancel.None);

        await Assert.That(listing.Default?.Upstream).IsEqualTo("origin/main");
        await Assert.That(listing.Other.Single(_ => _.Name == "local-only").Upstream).IsNull();
    }

    [Test]
    public async Task RenamesABranch()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");

        var result = GitBranches.Rename(repo, "feature", "renamed", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branches(repo)).IsEqualTo("main\nrenamed");
    }

    // Windows' file system ignores case, so git takes Feature for the feature there already
    // unless forced.
    [Test]
    public async Task RenamesOnlyTheCase()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");

        var result = GitBranches.Rename(repo, "feature", "Feature", Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branches(repo)).IsEqualTo("Feature\nmain");
    }

    // Merged or not, as GitHub Desktop deletes, saying the commit it was at, to get it back.
    [Test]
    public async Task DeletesAnUnmergedBranch()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "feature's");
        Scratch.Git(repo, "commit", "-am", "Feature");
        Scratch.Git(repo, "switch", "main");

        var result = GitBranches.Delete(repo, Local("feature"), alsoOnRemote: false, switchTo: null, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(result.Output).StartsWith("Deleted branch feature (was ");
        await Assert.That(Branches(repo)).IsEqualTo("main");
    }

    // Asked to, the branch it tracks goes from origin too; otherwise origin keeps it.
    [Test]
    public async Task DeletesOnTheRemoteWhenAsked()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        foreach (var name in new[] {"kept", "gone"})
        {
            Scratch.Git(repo, "switch", "-c", name);
            Scratch.Git(repo, "push", "-u", "origin", name);
        }

        Scratch.Git(repo, "switch", "main");
        var listing = GitBranches.Read(repo, Cancel.None);
        var kept = listing.Recent.Single(_ => _.Name == "kept");
        var gone = listing.Recent.Single(_ => _.Name == "gone");

        var keptResult = GitBranches.Delete(repo, kept, alsoOnRemote: false, switchTo: null, Cancel.None);
        var goneResult = GitBranches.Delete(repo, gone, alsoOnRemote: true, switchTo: null, Cancel.None);

        await Assert.That(keptResult.Succeeded).IsTrue();
        await Assert.That(goneResult.Succeeded).IsTrue();
        await Assert.That(Branches(repo)).IsEqualTo("main");
        await Assert.That(OriginBranches(code, "Repo")).IsEqualTo("kept\nmain");
    }

    // The branch checked out is switched off first, as git won't delete it.
    [Test]
    public async Task DeletingTheBranchCheckedOutSwitchesFirst()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");

        var result = GitBranches.Delete(repo, Local("feature"), alsoOnRemote: false, switchTo: Local("main"), Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(repo)).IsEqualTo("main");
        await Assert.That(Branches(repo)).IsEqualTo("main");
    }

    // Couldn't switch off it, it isn't deleted.
    [Test]
    public async Task NotDeletedWhenTheSwitchFails()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");

        var result = GitBranches.Delete(repo, Local("feature"), alsoOnRemote: false, switchTo: Local("missing"), Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).StartsWith("Couldn't switch off feature, so it wasn't deleted:");
        await Assert.That(Branches(repo)).IsEqualTo("feature\nmain");
    }

    // One only on origin goes from origin.
    [Test]
    public async Task DeletesARemoteBranchFromTheRemote()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Scratch.Git(repo, "push", "origin", "feature");
        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "branch", "-D", "feature");

        var result = GitBranches.Delete(repo, new("origin/feature", true, null, false), alsoOnRemote: false, switchTo: null, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(OriginBranches(code, "Repo")).IsEqualTo("main");
        await Assert.That(GitBranches.Read(repo, Cancel.None).Other).IsEmpty();
    }

    // One pushed to on origin since it was last fetched, by someone else say, stays there: it
    // goes only while it is where it was when fetched, as the commits pushed, never seen here,
    // would go with it.
    [Test]
    public async Task ARemoteBranchChangedSinceFetchedIsLeftOnTheRemote()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        Write(repo, "tracked.txt", "feature's");
        Scratch.Git(repo, "commit", "-am", "Feature");
        Scratch.Git(repo, "push", "origin", "feature");
        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "branch", "-D", "feature");
        Scratch.Git(code.Origin("Repo"), "update-ref", "refs/heads/feature", "main");

        var result = GitBranches.Delete(repo, new("origin/feature", true, null, false), alsoOnRemote: false, switchTo: null, Cancel.None);

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).EndsWith("origin/feature has changed on origin since it was last fetched, so it wasn't deleted: fetch, and look at it again.");
        await Assert.That(OriginBranches(code, "Repo")).IsEqualTo("feature\nmain");
    }

    [Test]
    public async Task ChecksABranchOutInANewWorktree()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        var folder = GitBranches.WorktreeFolder(repo, Local("feature"));

        var result = GitBranches.AddWorktree(repo, Local("feature"), folder, Cancel.None);

        await Assert.That(code.Relative(folder)).IsEqualTo("Repo-feature");
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(folder)).IsEqualTo("feature");
        await Assert.That(Branch(repo)).IsEqualTo("main");
    }

    // One only on origin gets a local branch of its name, tracking it, as switching to it does.
    // A slash in its name is no folder in the worktree's.
    [Test]
    public async Task ChecksARemoteBranchOutInANewWorktree()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature/one");
        Scratch.Git(repo, "push", "origin", "feature/one");
        Scratch.Git(repo, "switch", "main");
        Scratch.Git(repo, "branch", "-D", "feature/one");
        var remote = new GitBranches.Branch("origin/feature/one", true, null, false);
        var folder = GitBranches.WorktreeFolder(repo, remote);

        var result = GitBranches.AddWorktree(repo, remote, folder, Cancel.None);

        await Assert.That(code.Relative(folder)).IsEqualTo("Repo-feature-one");
        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Branch(folder)).IsEqualTo("feature/one");
        await Assert.That(Scratch.Git(folder, "rev-parse", "--abbrev-ref", "feature/one@{upstream}")).IsEqualTo("origin/feature/one");
    }
}
