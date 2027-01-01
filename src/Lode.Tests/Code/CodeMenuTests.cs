/// <summary>
/// The code folder's right-click entries, against throwaway repositories in the temp folder.
/// </summary>
public class CodeMenuTests
{
    // On origin's default branch, as the files git keeps say, read as the menu opens rather than
    // asking git: a clone on it, or a worktree on it. Not on another branch, detached, or where
    // no default branch was recorded, as in a repository made by init and given an origin later.
    // Git purge asks where what it found goes each time, Options picking only the default.
    [Test]
    [Arguments(false, "Recycle Bin")]
    [Arguments(true, "Delete permanently")]
    public async Task PurgeOffersTheRecycleBinAndDeletingPermanently(bool permanent, string defaultButton)
    {
        var (page, _, _) = CodeMenu.PurgePage("Delete 6 items?", permanent);

        await Assert.That(page.Buttons.Select(_ => _.Text!)).IsEquivalentTo(["Recycle Bin", "Delete permanently", "Cancel"]);
        await Assert.That(page.DefaultButton!.Text).IsEqualTo(defaultButton);
    }

    [Test]
    public async Task OnTheDefaultBranch()
    {
        using var code = new CodeCommandsTests.Scratch();
        var made = code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        var onMain = CodeCommands.OnDefaultBranch(clone);
        CodeCommandsTests.Scratch.Git(clone, "switch", "-c", "feature");
        var onFeature = CodeCommands.OnDefaultBranch(clone);
        var worktree = code.At("Worktree");
        CodeCommandsTests.Scratch.Git(clone, "worktree", "add", worktree, "main");
        var worktreeOnMain = CodeCommands.OnDefaultBranch(worktree);
        CodeCommandsTests.Scratch.Git(clone, "switch", "--detach");
        var detached = CodeCommands.OnDefaultBranch(clone);

        await Assert.That((onMain, onFeature, worktreeOnMain, detached)).IsEqualTo((true, false, true, false));
        await Assert.That(CodeCommands.OnDefaultBranch(made)).IsFalse();
    }

    // Clone puts a repository in the folder open where that is under the code folder and in no
    // repository, a folder grouping them say; in a repository, or a folder in one, outside the
    // code folder, or with nothing open, the code folder.
    [Test]
    public async Task CloneGoesInTheCodeFolderOpenThatIsNoRepository()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        var inRepo = Directory.CreateDirectory(Path.Combine(repo, "src")).FullName;
        var group = Directory.CreateDirectory(code.At("Group")).FullName;
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        (string Open, string? Folder)[] open =
        [
            ("a folder grouping repositories", group),
            ("the code folder", code.Root),
            ("a repository", repo),
            ("a folder in a repository", inRepo),
            ("a folder outside the code folder", Path.GetTempPath()),
            ("nothing", null)
        ];

        await Verify(open.ToDictionary(_ => _.Open, _ => Commands.CloneParent(settings, _.Folder)))
            .DontSortDictionaries()
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  a folder grouping repositories: {Code}\Group,
                  the code folder: {Code},
                  a repository: {Code},
                  a folder in a repository: {Code},
                  a folder outside the code folder: {Code},
                  nothing: {Code}
                }
                """);
    }

    // Switch to default branch is left off when every repository is on it, and Push when every
    // one is known to have nothing to push, a new file being something, as Push adds it. Neither
    // is left off for a folder holding repositories, which can't be told without reading them all.
    [Test]
    public async Task SwitchAndPushOnlyWhenThereIsSomethingToDo()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        var feature = code.Clone("Repo", "Feature");
        CodeCommandsTests.Scratch.Git(feature, "switch", "-c", "feature");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        var clean = new GitState("main", "abc1234", 0, 0, [])
        {
            UpstreamName = "origin/main"
        };
        var ahead = clean with
        {
            Ahead = 1
        };
        var modified = clean with
        {
            Files = [new("tracked.txt", GitChange.Modified)]
        };
        var untracked = clean with
        {
            Files = [new("new.txt", GitChange.Untracked)]
        };
        var noUpstream = clean with
        {
            UpstreamName = null
        };

        string Offered(IReadOnlyList<string> folders, GitState? state)
        {
            var ids = CodeMenu.Commands(owner, settings, folders, _ => state)
                .Select(_ => _?.Id)
                .Where(_ => _ is "gitSwitchToDefault" or "gitPush")
                .Select(Name)
                .ToList();
            if (ids.Count == 0)
            {
                return "(none)";
            }

            return string.Join(", ", ids);
        }

        static string Name(string? id)
        {
            if (id == "gitPush")
            {
                return "push";
            }

            return "switch";
        }

        (string Picked, string[] Folders, GitState? State)[] picked =
        [
            ("a clean repository on main", [clone], clean),
            ("a folder in it", [Path.Combine(clone, "sub")], clean),
            ("a clean repository on feature", [feature], clean),
            ("both", [clone, feature], clean),
            ("a commit not pushed", [clone], ahead),
            ("a file changed", [clone], modified),
            ("a new file", [clone], untracked),
            ("no upstream", [clone], noUpstream),
            ("its state unread", [clone], null),
            ("the code folder", [code.Root], clean)
        ];

        await Verify(picked.ToDictionary(_ => _.Picked, _ => Offered(_.Folders, _.State)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a clean repository on main: (none),
                  a folder in it: (none),
                  a clean repository on feature: switch,
                  both: switch,
                  a commit not pushed: push,
                  a file changed: push,
                  a new file: push,
                  no upstream: push,
                  its state unread: push,
                  the code folder: switch, push
                }
                """);
    }

    // What the entries are worked out from that git keeps in files, the branch checked out and
    // origin's default, is read once for each state read of the repository, not every time the
    // entries are, which the action bar's buttons are on every change of selection: offered
    // again for the same state, nothing is read again, so a branch switched to since isn't seen.
    // A state read since, as switching has one read, has them read again.
    [Test]
    public async Task WhatGitKeepsInFilesIsReadOnceForEachState()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        var read = new GitState("main", "abc1234", 0, 0, []);
        var readSince = read with
        {
            Branch = "feature"
        };

        bool SwitchOffered(GitState state) =>
            CodeMenu.Commands(owner, settings, [clone], _ => state).Any(_ => _?.Id == "gitSwitchToDefault");

        var onMain = SwitchOffered(read);
        CodeCommandsTests.Scratch.Git(clone, "switch", "-c", "feature");
        var sameState = SwitchOffered(read);
        var stateSince = SwitchOffered(readSince);

        await Assert.That(onMain).IsFalse();
        await Assert.That(sameState).IsFalse();
        await Assert.That(stateSince).IsTrue();
    }

    // Discard is left off when every repository is known to have nothing uncommitted, a new file
    // being something, as Discard deletes it, but commits not yet pushed being nothing, as it
    // keeps them. Not left off for a folder holding repositories, nor one whose state is unread.
    [Test]
    public async Task DiscardOnlyWhenThereIsSomethingToDiscard()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        var other = code.Clone("Repo", "Other");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        var clean = new GitState("main", "abc1234", 0, 0, [])
        {
            UpstreamName = "origin/main"
        };
        var changed = clean with
        {
            Files = [new("tracked.txt", GitChange.Modified)]
        };
        var ahead = clean with
        {
            Ahead = 1
        };
        var noUpstream = clean with
        {
            UpstreamName = null
        };
        var untracked = clean with
        {
            Files = [new("new.txt", GitChange.Untracked)]
        };

        bool Offered(IReadOnlyList<string> folders, Func<string, GitState?>? stateOf) =>
            CodeMenu.Commands(owner, settings, folders, stateOf).Any(_ => _?.Id == "gitDiscard");

        GitState OtherChanged(string repo)
        {
            if (repo == other)
            {
                return changed;
            }

            return clean;
        }

        (string Picked, string[] Folders, Func<string, GitState?>? StateOf)[] picked =
        [
            ("a clean repository", [clone], _ => clean),
            ("a folder in it", [Path.Combine(clone, "sub")], _ => clean),
            ("a commit not pushed", [clone], _ => ahead),
            ("no upstream", [clone], _ => noUpstream),
            ("a file changed", [clone], _ => changed),
            ("a new file", [clone], _ => untracked),
            ("two repositories, the other changed", [clone, other], OtherChanged),
            ("two clean repositories", [clone, other], _ => clean),
            ("its state unread", [clone], _ => null),
            ("no states to read", [clone], null),
            ("the code folder", [code.Root], _ => clean)
        ];

        await Verify(picked.ToDictionary(_ => _.Picked, _ => Offered(_.Folders, _.StateOf)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a clean repository: false,
                  a folder in it: false,
                  a commit not pushed: false,
                  no upstream: false,
                  a file changed: true,
                  a new file: true,
                  two repositories, the other changed: true,
                  two clean repositories: false,
                  its state unread: true,
                  no states to read: true,
                  the code folder: true
                }
                """);
    }

    // Sync fork for a fork, a folder in one, or several picked of which one is, and for a folder
    // holding repositories, which may hold forks; not for a repository that isn't one.
    [Test]
    public async Task SyncForkOnlyWhereThereMayBeAFork()
    {
        using var code = new CodeCommandsTests.Scratch();
        var fork = code.CreateFork("Fork");
        var repo = code.CreateRepo("Repo");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        bool Offered(IReadOnlyList<string> folders) =>
            CodeMenu.Commands(owner, settings, folders).Any(_ => _?.Id == "gitSyncFork");

        (string Picked, string[] Folders)[] picked =
        [
            ("a fork", [fork]),
            ("a folder in it", [Path.Combine(fork, "sub")]),
            ("the fork and a repository", [fork, repo]),
            ("the code folder", [code.Root]),
            ("a repository", [repo])
        ];

        await Verify(picked.ToDictionary(_ => _.Picked, _ => Offered(_.Folders)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a fork: true,
                  a folder in it: true,
                  the fork and a repository: true,
                  the code folder: true,
                  a repository: false
                }
                """);
    }

    static GitBranches.Branch Branch(string name, bool remote = false) =>
        new(name, remote, null, false);

    static readonly GitBranches.Listing listing = new(
        "feature",
        Branch("main"),
        [],
        [Branch("feature"), Branch("fix")],
        [Branch("origin/elsewhere", remote: true)]);

    // As GitHub Desktop's: Rename only for a local branch, as one on a remote is renamed there;
    // no new worktree for the branch checked out here, which git won't check out twice. That one
    // has the Git menu's entries about it but Switch branch…; the repository isn't on disk, so
    // isn't on its default branch.
    [Test]
    public async Task BranchEntries()
    {
        using var owner = new Control();
        List<string> Describe(GitBranches.Branch branch) =>
            CodeMenu.BranchCommands(owner, @"C:\Code\Repo", listing, branch, _ => { })
                .Select(_ =>
                {
                    if (_ == null)
                    {
                        return "----";
                    }

                    if (_.Enabled)
                    {
                        return _.Text;
                    }

                    return $"{_.Text} (disabled)";
                })
                .ToList();

        await Verify(
                new
                {
                    checkedOut = Describe(listing.Recent[0]),
                    local = Describe(listing.Recent[1]),
                    remote = Describe(listing.Other[0])
                })
            .Snapshot(
                """
                {
                  checkedOut: [
                    Rename…,
                    Copy branch name,
                    Checkout in new worktree… (disabled),
                    ----,
                    Switch to default branch,
                    Update from default branch,
                    Merge into current branch…,
                    Merge current branch into…,
                    Squash and merge into current branch…,
                    Rebase current branch…,
                    Tag…,
                    ----,
                    Delete…
                  ],
                  local: [
                    Rename…,
                    Copy branch name,
                    Checkout in new worktree…,
                    ----,
                    Merge into feature…,
                    Merge feature into this…,
                    Squash and merge into feature…,
                    Rebase feature onto this…,
                    Compare feature to this,
                    ----,
                    Delete…
                  ],
                  remote: [
                    Rename… (disabled),
                    Copy branch name,
                    Checkout in new worktree…,
                    ----,
                    Merge into feature…,
                    Merge feature into this…,
                    Squash and merge into feature…,
                    Rebase feature onto this…,
                    Compare feature to this,
                    ----,
                    Delete…
                  ]
                }
                """);

        // Detached, there is no branch to bring another into.
        var detached = listing with
        {
            Current = null
        };
        await Assert.That(
                string.Join(", ", CodeMenu.BranchCommands(owner, @"C:\Code\Repo", detached, listing.Recent[1], _ => { }).Select(_ => _?.Text ?? "----")))
            .IsEqualTo("Rename…, Copy branch name, Checkout in new worktree…, ----, Delete…");
    }

    // A branch kept for good can't be deleted, as Clean up branches never deletes one: the
    // default branch, develop beside it, origin's master. One its remote has deleted can, as
    // master is once renamed main there, as can the rest.
    [Test]
    public async Task BranchKeptForGoodCantBeDeleted()
    {
        using var owner = new Control();
        var develop = Branch("develop");
        var originMaster = Branch("origin/master", remote: true);
        var goneMaster = new GitBranches.Branch("master", false, null, false, "origin/master", Gone: true);
        var withKept = listing with
        {
            LongLived = [develop, originMaster]
        };
        bool Deletable(GitBranches.Branch branch) =>
            CodeMenu.BranchCommands(owner, @"C:\Code\Repo", withKept, branch, _ => { })
                .Single(_ => _?.Text == "Delete…")!
                .Enabled;

        (string Branch, GitBranches.Branch Of)[] branches =
        [
            ("main, the default", listing.Default!),
            ("develop, long-lived", develop),
            ("origin/master, long-lived", originMaster),
            ("master, gone from origin", goneMaster),
            ("feature", listing.Recent[0]),
            ("fix", listing.Recent[1]),
            ("origin/elsewhere", listing.Other[0])
        ];

        await Verify(branches.ToDictionary(_ => _.Branch, _ => Deletable(_.Of)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  main, the default: false,
                  develop, long-lived: false,
                  origin/master, long-lived: false,
                  master, gone from origin: true,
                  feature: true,
                  fix: true,
                  origin/elsewhere: true
                }
                """);
    }

    // FolderViewTests swap the clipboard too.
    [Test]
    [NotInParallel("windows")]
    public async Task CopyBranchNameCopiesItAsListed()
    {
        using var owner = new Control();
        var copied = new List<string>();
        var original = FolderView.SetClipboardText;
        FolderView.SetClipboardText = copied.Add;
        try
        {
            CodeMenu.BranchCommands(owner, @"C:\Code\Repo", listing, listing.Other[0], _ => { })[1]!.Action();
        }
        finally
        {
            FolderView.SetClipboardText = original;
        }

        await Assert.That(copied).IsEquivalentTo(["origin/elsewhere"]);
    }

    // Deleting the branch checked out switches to the default branch first, as GitHub Desktop
    // does, or, deleting that, a long-lived one, develop say, else the one switched to most
    // recently; with no other, it can't be.
    [Test]
    public Task DeletingTheBranchCheckedOutSwitchesToTheDefault()
    {
        var onMain = listing with
        {
            Current = "main"
        };
        var withDevelop = onMain with
        {
            LongLived = [Branch("develop")]
        };
        (string Deleting, GitBranches.Listing Of, GitBranches.Branch Branch)[] deleting =
        [
            ("feature, checked out", listing, listing.Recent[0]),
            ("main, checked out", onMain, listing.Default!),
            ("main, checked out, develop long-lived", withDevelop, listing.Default!),
            ("main, the only branch", new("main", Branch("main"), [], [], []), Branch("main"))
        ];

        return Verify(deleting.ToDictionary(_ => _.Deleting, _ => CodeMenu.SwitchOffTo(_.Of, _.Branch)?.Name ?? "(none)"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  feature, checked out: main,
                  main, checked out: feature,
                  main, checked out, develop long-lived: develop,
                  main, the only branch: (none)
                }
                """);
    }

    // In a worktree, the default branch is as a rule checked out in the main one, and git won't
    // check a branch out in two: switching to it first failed, and the branch wasn't deleted.
    // The first that no other worktree has is switched to, and with none, it can't be deleted.
    [Test]
    public async Task DeletingTheBranchCheckedOutSwitchesToOneNoOtherWorktreeHas()
    {
        var inWorktree = listing with
        {
            Default = listing.Default! with { Worktree = @"C:\Code\Lode" },
            LongLived = [Branch("develop")]
        };
        var allElsewhere = new GitBranches.Listing("feature", listing.Default! with { Worktree = @"C:\Code\Lode" }, [], [], []);

        await Assert.That(CodeMenu.SwitchOffTo(inWorktree, listing.Recent[0])?.Name).IsEqualTo("develop");
        await Assert.That(CodeMenu.SwitchOffTo(allElsewhere, Branch("feature"))).IsNull();
    }

    // Nor is a branch only on the remote switched to where there is a local branch of its name
    // already, which switching to it would have to make: main tracking upstream's, or nothing,
    // and checked out in the main worktree, leaves origin/main first in the list, and git
    // refused it, "a branch named 'main' already exists", though another local branch was free.
    [Test]
    public async Task DeletingTheBranchCheckedOutSwitchesToNoRemoteBranchWhoseNameIsTaken()
    {
        var origin = new GitBranches.Branch("origin/main", true, null, false);
        var main = Branch("main") with { Worktree = @"C:\Code\Lode" };
        var taken = new GitBranches.Listing("feature", origin, [], [Branch("feature")], [main, Branch("other")]);
        var free = new GitBranches.Listing("feature", origin, [], [Branch("feature")], [Branch("other")]);

        await Assert.That(CodeMenu.SwitchOffTo(taken, Branch("feature"))?.Name).IsEqualTo("other");
        await Assert.That(CodeMenu.SwitchOffTo(free, Branch("feature"))?.Name).IsEqualTo("origin/main");
    }

    // Tag for a repository, a folder in one, or several picked, but not for a folder only
    // holding repositories, where it would be the same tag in every one below it.
    [Test]
    public async Task TagOnlyForRepositories()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        var other = code.Clone("Repo", "Other");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        bool Offered(IReadOnlyList<string> folders) =>
            CodeMenu.Commands(owner, settings, folders).Any(_ => _?.Id == "gitTag");

        (string Picked, string[] Folders)[] picked =
        [
            ("a repository", [clone]),
            ("a folder in it", [Path.Combine(clone, "sub")]),
            ("two repositories", [clone, other]),
            ("the code folder", [code.Root]),
            ("a repository and the code folder", [clone, code.Root])
        ];

        await Verify(picked.ToDictionary(_ => _.Picked, _ => Offered(_.Folders)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a repository: true,
                  a folder in it: true,
                  two repositories: true,
                  the code folder: false,
                  a repository and the code folder: false
                }
                """);
    }

    // Merge, Squash and merge and Rebase pick another branch of one repository's, so are for one
    // repository only. Update from default branch is for any off it, as Switch to default is.
    [Test]
    public async Task MergeAndRebaseOnlyForOneRepository()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        var other = code.Clone("Repo", "Other");
        CodeCommandsTests.Scratch.Git(other, "switch", "-c", "feature");
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        using var owner = new Control();
        string Offered(IReadOnlyList<string> folders) =>
            string.Join(
                ", ",
                CodeMenu.Commands(owner, settings, folders)
                    .Select(_ => _?.Id)
                    .Where(_ => _ is "gitUpdateFromDefault" or "gitMerge" or "gitSquashMerge" or "gitRebase"));

        (string Picked, string[] Folders)[] picked =
        [
            ("a repository on main", [clone]),
            ("a repository on feature", [other]),
            ("both", [clone, other]),
            ("the code folder", [code.Root])
        ];

        await Verify(picked.ToDictionary(_ => _.Picked, _ => Offered(_.Folders)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a repository on main: gitMerge, gitSquashMerge, gitRebase,
                  a repository on feature: gitUpdateFromDefault, gitMerge, gitSquashMerge, gitRebase,
                  both: gitUpdateFromDefault,
                  the code folder: gitUpdateFromDefault
                }
                """);
    }

    // The branch dialog lists every branch but the one checked out, says what it would do with
    // the one picked, and can be pressed only where that can go ahead. Force push is asked only
    // where origin has commits a rebase rewrites.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task BranchDialogSaysWhatItWouldDo()
    {
        var previews = new Dictionary<string, GitMerging.Preview>
        {
            ["main"] = new("This will merge 2 commits from main into feature.", true),
            ["fix"] = new("feature is already up to date with fix.", false),
            ["origin/elsewhere"] = new("This will update feature by applying its 1 commit on top of origin/elsewhere.", true, OnOrigin: 1)
        };
        using var form = new BranchActionForm("Merge into feature", "Create a merge commit", listing, (name, _) => previews[name]);
        await Pump.Until(() => form.Previewing.IsCompleted);

        await Assert.That(form.Listed).IsEquivalentTo(["main", "fix", "origin/elsewhere"]);
        await Assert.That((form.Branch, form.PreviewText, form.CanAccept, form.ForcePush)).IsEqualTo(("main", "This will merge 2 commits from main into feature.", true, false));

        form.Filter = "fix";
        await Pump.Until(() => form.Previewing.IsCompleted);
        await Assert.That((form.Branch, form.CanAccept)).IsEqualTo(("fix", false));

        form.Filter = "else";
        await Pump.Until(() => form.Previewing.IsCompleted);
        await Assert.That((form.Branch, form.CanAccept)).IsEqualTo(("origin/elsewhere", true));
        await Assert.That(form.OffersForcePush).IsTrue();

        form.Filter = "nothing like it";
        await Assert.That((form.Branch, form.CanAccept, form.PreviewText)).IsEqualTo(((string?) null, false, ""));
    }

    // A branch right-clicked in the status bar's list is picked as the dialog opens.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task BranchDialogPicksTheBranchGiven()
    {
        using var form = new BranchActionForm("Rebase feature", "Rebase", listing, (name, _) => new($"Onto {name}", true), "fix");
        await Pump.Until(() => form.Previewing.IsCompleted);

        await Assert.That((form.Branch, form.PreviewText)).IsEqualTo(("fix", "Onto fix"));
    }

    // Tag's question offers the tag after the latest, and to commit the changes first only where
    // there are any, which needs a message: the tag, until the message is typed in itself. A
    // name with a space is made one git takes, as History's Tag makes it, saying so. It can't be
    // pressed without a name to be had, or where every repository has diverged from origin.
    // Changes on a branch behind origin's, which a commit would leave diverged from it, aren't
    // offered to be committed, unless another repository's can be.
    [Test]
    public async Task WhatTagsQuestionTakes()
    {
        var clean = new GitState("main", "abc1234", 0, 0, [])
        {
            UpstreamName = "origin/main",
            Tag = "2.0.0"
        };
        var changed = clean with
        {
            Files = [new("tracked.txt", GitChange.Modified)]
        };
        var diverged = clean with
        {
            Ahead = 1,
            Behind = 1
        };
        var alone = new CodeCommands.WithTag(null, false, null, "main");
        var refused = new CodeCommands.WithTag(null, false, new("Lode", false, "Pull first."), "main", 1);

        using var plain = new CodeMenu.TagForm([new("Lode", clean, [], Goes: alone)]);
        var name = (TextBox) plain.Controls.Find("value", true).Single();
        var accept = plain.Controls.Find("accept", true).Single();
        await Assert.That(name.Text).IsEqualTo("2.0.1");
        await Assert.That(accept.Enabled).IsTrue();
        await Assert.That(plain.Controls.Find("commitFirst", true)).IsEmpty();
        await Assert.That(plain.CommitMessage).IsNull();
        var note = plain.Controls.Find("note", true).Single();
        await Assert.That(note.Visible).IsFalse();
        name.Text = "v 1";
        await Assert.That((accept.Enabled, plain.TagName, note.Text)).IsEqualTo((true, "v-1", "Will be created as v-1."));
        name.Text = "...";
        await Assert.That(accept.Enabled).IsFalse();
        name.Text = "";
        await Assert.That(accept.Enabled).IsFalse();

        using var withChanges = new CodeMenu.TagForm([new("Lode", changed, [], Goes: alone)]);
        var commitFirst = (CheckBox) withChanges.Controls.Find("commitFirst", true).Single();
        var message = (TextBox) withChanges.Controls.Find("message", true).Single();
        accept = withChanges.Controls.Find("accept", true).Single();
        await Assert.That((message.Enabled, withChanges.CommitMessage)).IsEqualTo((false, (string?) null));
        commitFirst.Checked = true;
        await Assert.That((message.Enabled, withChanges.CommitMessage)).IsEqualTo((true, (string?) "2.0.1"));
        var changedName = (TextBox) withChanges.Controls.Find("value", true).Single();
        changedName.Text = "v3 beta";
        await Assert.That(withChanges.CommitMessage).IsEqualTo("v3-beta");
        message.Text = " ";
        await Assert.That(accept.Enabled).IsFalse();
        message.Text = "Release";
        await Assert.That((accept.Enabled, withChanges.CommitMessage)).IsEqualTo((true, (string?) "Release"));
        changedName.Text = "3.0.0";
        await Assert.That(withChanges.CommitMessage).IsEqualTo("Release");

        using var blocked = new CodeMenu.TagForm([new("Lode", diverged, [], Goes: refused)]);
        await Assert.That(blocked.Controls.Find("accept", true).Single().Enabled).IsFalse();
        using var partly = new CodeMenu.TagForm([new("Lode", diverged, [], Goes: refused), new("Argon", clean, [], Goes: alone)]);
        await Assert.That(partly.Controls.Find("accept", true).Single().Enabled).IsTrue();

        var behind = new CodeMenu.TagRead("Lode", changed, [], Goes: alone, OnceCommitted: new("Lode", false, "Pull first."));
        using var pullFirst = new CodeMenu.TagForm([behind]);
        await Assert.That(pullFirst.Controls.Find("commitFirst", true)).IsEmpty();
        await Assert.That(pullFirst.Controls.Find("accept", true).Single().Enabled).IsTrue();
        using var oneCan = new CodeMenu.TagForm([behind, new("Argon", changed, [], Goes: alone)]);
        await Assert.That(oneCan.Controls.Find("commitFirst", true)).IsNotEmpty();
    }

    // A branch tracking another remote's, a fork's upstream say, goes nowhere with the tag, which
    // goes to origin alone. So one diverged from that remote's is tagged all the same, and what
    // it has uncommitted can be committed first: only origin refusing the branch would leave
    // the tag there without its commit.
    [Test]
    public async Task TagIsNotHeldByABranchDivergedFromAnotherRemotes()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateFork("Repo");
        CodeCommandsTests.Scratch.Git(repo, "branch", "--set-upstream-to=upstream/main");
        code.CommitUpstream("Repo", "upstream.txt", "upstream");
        CodeCommandsTests.Scratch.Git(repo, "fetch", "upstream");
        await File.WriteAllTextAsync(Path.Combine(repo, "local.txt"), "local");
        CodeCommandsTests.Scratch.Git(repo, "add", ".");
        CodeCommandsTests.Scratch.Git(repo, "commit", "-m", "Local");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        var commit = CodeCommandsTests.Scratch.Git(repo, "rev-parse", "--short=7", "HEAD");

        var read = CodeMenu.ReadForTag(repo);
        var tagged = (await CodeMenu.TagEach([read], "v1.0", "Release")).Single();

        await Assert.That((read.State!.UpstreamName, read.State.Ahead, read.State.Behind)).IsEqualTo(("upstream/main", 1, 1));
        await Assert.That(tagged.Succeeded).IsTrue();
        await Assert.That(CodeCommandsTests.Scratch.Git(repo, "log", "-1", "--format=%s", "v1.0")).IsEqualTo("Release");
        await Assert.That(CodeCommandsTests.Scratch.Git(code.Origin("Repo"), "rev-parse", "v1.0^{commit}")).IsEqualTo(CodeCommandsTests.Scratch.Git(repo, "rev-parse", "HEAD"));
        await Verify(CodeMenu.TagQuestion([read]))
            .ScrubLinesWithReplace(_ => _.Replace(commit, "{Commit}"))
            .Snapshot(
                """
                Tag the commit Repo has checked out, and push the tag to origin:

                {Commit} Local

                Its 1 uncommitted change won't be in the tag unless committed first, when the tag goes on the new commit instead.
                """);
        await Assert.That(Asked(read)).IsEqualTo((true, true));
    }

    // A branch behind origin's can't have its changes committed first: with a commit of its own
    // each would have commits the other hasn't, origin would refuse the branch, and nothing be
    // tagged. The question says so, to pull first, and offers no commit, where it used to offer
    // one, make it, and then refuse the tag. Among several, where another's changes are
    // committed first, it is left as it is, saying why: nothing committed, nothing tagged.
    [Test]
    public async Task TagSaysToPullBeforeCommittingOnABranchBehindOrigins()
    {
        using var code = new CodeCommandsTests.Scratch();
        var behind = code.CreateRepo("Behind");
        await CommitOnOrigin(code, "Behind");
        await File.WriteAllTextAsync(Path.Combine(behind, "tracked.txt"), "changed");
        var changed = code.CreateRepo("Changed");
        await File.WriteAllTextAsync(Path.Combine(changed, "tracked.txt"), "changed");
        var commit = CodeCommandsTests.Scratch.Git(behind, "rev-parse", "--short=7", "HEAD");

        var read = CodeMenu.ReadForTag(behind);
        CodeMenu.TagRead[] reads = [read, CodeMenu.ReadForTag(changed)];
        var results = await CodeMenu.TagEach(reads, "v1.0", "Release");

        await Assert.That((read.State!.Ahead, read.State.Behind)).IsEqualTo((0, 1));
        await Assert.That(CodeCommandsTests.Scratch.Git(behind, "rev-parse", "--short=7", "HEAD")).IsEqualTo(commit);
        await Verify(
                new
                {
                    alone = CodeMenu.TagQuestion([read]),
                    several = CodeMenu.TagQuestion(reads),
                    results,
                    behind = new
                    {
                        status = CodeCommandsTests.Scratch.Git(behind, "status", "--porcelain"),
                        tags = CodeCommandsTests.Scratch.Git(behind, "tag"),
                        onOrigin = CodeCommandsTests.Scratch.Git(code.Origin("Behind"), "tag")
                    },
                    changed = new
                    {
                        status = CodeCommandsTests.Scratch.Git(changed, "status", "--porcelain"),
                        tagged = CodeCommandsTests.Scratch.Git(changed, "log", "-1", "--format=%s", "v1.0"),
                        onOrigin = CodeCommandsTests.Scratch.Git(code.Origin("Changed"), "tag")
                    }
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(commit, "{Commit}"))
            .Snapshot(
                """
                {
                  alone:
                Tag the commit Behind has checked out, and push the tag to origin:

                {Commit} Initial

                Its 1 uncommitted change won't be in the tag, and can't be committed first till pulled: main is behind origin's, so with a commit of its own each would have commits the other hasn't.,
                  several:
                Tag the commit each of 2 repositories has checked out, and push the tag to origin:

                Behind: {Commit} Initial
                Changed: {Commit} Initial

                Changed has uncommitted changes, which won't be in the tag unless committed first.

                Behind is behind origin, so won't be tagged with its changes committed first till pulled.,
                  results: [
                    {
                      Repo: {Code}\Changed,
                      Succeeded: true,
                      Output:
                [main {Sha}] Release
                 1 file changed, 1 insertion(+), 1 deletion(-)
                Tagged v1.0
                To {Code}\origins\Changed.git
                   {Sha}..{Sha}  HEAD -> main
                 * [new tag]         v1.0 -> v1.0
                    },
                    {
                      Repo: {Code}\Behind,
                      Succeeded: false,
                      Output: main is behind origin's, so a commit made first couldn't be pushed with the tag: nothing was committed, tagged or pushed. Pull first.
                    }
                  ],
                  behind: {
                    status: M tracked.txt,
                    tags: ,
                    onOrigin:
                  },
                  changed: {
                    status: ,
                    tagged: Release,
                    onOrigin: v1.0
                  }
                }
                """);
        await Assert.That(Asked(read)).IsEqualTo((true, false));
        await Assert.That(Asked(reads)).IsEqualTo((true, true));
    }

    // One diverged from origin's is refused, as what tags refuses it: origin wouldn't take the
    // branch, so the tag would be there without its commit.
    [Test]
    public async Task TagIsRefusedABranchDivergedFromOrigins()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitOnOrigin(code, "Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "local.txt"), "local");
        CodeCommandsTests.Scratch.Git(repo, "add", ".");
        CodeCommandsTests.Scratch.Git(repo, "commit", "-m", "Local");
        var commit = CodeCommandsTests.Scratch.Git(repo, "rev-parse", "--short=7", "HEAD");

        var read = CodeMenu.ReadForTag(repo);

        await Verify(CodeMenu.TagQuestion([read]))
            .ScrubLinesWithReplace(_ => _.Replace(commit, "{Commit}"))
            .Snapshot(
                """
                Tag the commit Repo has checked out, and push the tag to origin:

                {Commit} Local

                main and origin's have each got commits the other hasn't, so it can't be tagged till pulled.
                """);
        await Assert.That(Asked(read)).IsEqualTo((false, false));
    }

    // Whether Tag's question of the repositories read, a name typed in, can be answered Tag, and
    // whether it offers to commit first. The last thing a test asks: a window made on its thread
    // has what is awaited afterwards come back by the thread's messages, which nothing here
    // dispatches.
    static (bool CanTag, bool OffersCommit) Asked(params CodeMenu.TagRead[] reads)
    {
        using var form = new CodeMenu.TagForm(reads);
        form.Controls.Find("value", true).Single().Text = "v1.0";
        return (form.Controls.Find("accept", true).Single().Enabled, form.Controls.Find("commitFirst", true).Length > 0);
    }

    // Gives origin a commit the repository hasn't, pushed from another clone, and fetches it.
    static async Task CommitOnOrigin(CodeCommandsTests.Scratch code, string name)
    {
        var other = code.Clone(name, $"{name}Other");
        await File.WriteAllTextAsync(Path.Combine(other, "elsewhere.txt"), "from elsewhere");
        CodeCommandsTests.Scratch.Git(other, "add", ".");
        CodeCommandsTests.Scratch.Git(other, "commit", "-m", "Elsewhere");
        CodeCommandsTests.Scratch.Git(other, "push", "origin");
        CodeCommandsTests.Scratch.Git(code.At(name), "fetch");
    }

    // What Tag asks is text to select and copy, the commit's SHA and subject say, not a label,
    // and is as tall as it needs, wrapped, with nothing scrolled out of sight.
    [Test]
    public async Task TagsQuestionCanBeSelected()
    {
        using var form = new QuietTagForm(
        [
            new(
                @"C:\Code\NServiceBus.Community.SqlNative",
                new("main", "eaae4361234", 0, 0, [new("tracked.txt", GitChange.Modified)])
                {
                    UpstreamName = "origin/main",
                    Tag = "17.1.0"
                },
                [],
                "refs or cleanup",
                new(null, false, null, "main"))
        ]);
        form.Show();
        Application.DoEvents();
        var question = (TextBox) form.Controls.Find("question", true).Single();
        question.SelectAll();

        await Assert.That(question.ReadOnly).IsTrue();
        await Assert.That(question.SelectedText).Contains("eaae436 refs or cleanup");
        await Assert.That(question.GetPositionFromCharIndex(question.TextLength - 1).Y).IsLessThan(question.ClientSize.Height);
    }

    // History's Delete tag says which commit, its SHA and subject, selectable as Tag's is.
    [Test]
    public async Task HistorysTagQuestionsCanBeSelected()
    {
        var repo = @"C:\Code\Lode";
        var commit = new GitCommit("eaae4361234", [], "Ada", DateTimeOffset.UnixEpoch, ["v1.0"], "refs or cleanup");

        await Assert.That(CodeMenu.DeleteTagQuestion(repo, commit)).IsEqualTo("Delete a tag of this commit from Lode, and from origin:\neaae436 refs or cleanup\n\nThis cannot be undone.");

        using var form = new CodeMenu.GitTextForm("Git delete tag", CodeMenu.DeleteTagQuestion(repo, commit), "Tag:", "v1.0", "Delete", commit.Tags, isTagName: true);
        _ = form.Handle;
        var question = (TextBox) form.Controls.Find("question", true).Single();
        _ = question.Handle;
        question.SelectAll();

        await Assert.That(question.ReadOnly).IsTrue();
        await Assert.That(question.SelectedText).Contains("eaae436 refs or cleanup");
        await Assert.That(question.GetPositionFromCharIndex(question.TextLength - 1).Y).IsLessThan(question.ClientSize.Height);
    }

    // History's Create branch from commit asks as New branch does, saying which commit, its SHA
    // and subject, and what becomes of what is uncommitted; its Cherry-pick, which commit goes
    // onto which branch, and what happens should it conflict.
    [Test]
    public Task HistorysBranchAndCherryPickQuestions()
    {
        var repo = @"C:\Code\Lode";
        var commit = new GitCommit("eaae4361234", [], "Ada", DateTimeOffset.UnixEpoch, [], "refs or cleanup");

        return Verify(
                new
                {
                    newBranchAtHead = CodeMenu.NewBranchQuestion(repo, null),
                    newBranch = CodeMenu.NewBranchQuestion(repo, commit),
                    cherryPick = CodeMenu.CherryPickQuestion(repo, commit, "main"),
                    checkoutCommit = CodeMenu.CheckoutCommitQuestion(repo, commit)
                })
            .Snapshot(
                """
                {
                  newBranchAtHead: Make a branch in Lode at the commit checked out, and switch to it. Uncommitted changes come along.,
                  newBranch:
                Make a branch in Lode at this commit, and switch to it:
                eaae436 refs or cleanup

                Uncommitted changes come along, unless git would have to overwrite them, when nothing is made.,
                  cherryPick:
                Cherry-pick eaae436 "refs or cleanup" onto main in Lode?

                A new commit on main makes its changes, with its message and author. It isn't pushed. Should it conflict, it is left part way, for the conflicts to be settled in Changes, where it can be continued or aborted.,
                  checkoutCommit:
                Check out eaae436 "refs or cleanup" in Lode, on no branch?

                Uncommitted changes come along, unless git would have to overwrite them, when nothing is checked out. A commit made there is on no branch until one is made at it, with Create branch from commit.
                }
                """);
    }

    // History's Tag asks for a name and no more, as GitHub Desktop's Create a tag does: the
    // commit was picked from the list, where its SHA and subject are, and said again, a
    // subject of a paragraph filled the dialog. It says only what else goes with the tag: the
    // commit, and those before it, where origin's branch hasn't got them, a branch origin
    // hasn't got, or a branch diverged, left till pulled. And what is uncommitted, which
    // doesn't. With nothing to say, the text takes no room in the dialog.
    [Test]
    public async Task HistorysTagQuestionSaysOnlyWhatGoesWithTheTag()
    {
        var repo = @"C:\Code\Lode";
        (string Tagging, CodeCommands.WithTag Goes, int Changes)[] tagging =
        [
            ("a commit pushed", new(null, false, null, "main"), 0),
            ("a commit not pushed", new("eaae4361234:refs/heads/main", false, null, "main", 1), 0),
            ("a commit and 2 before it not pushed", new("eaae4361234:refs/heads/main", false, null, "main", 3), 0),
            ("a commit of a branch origin hasn't got", new("eaae4361234:refs/heads/feature", true, null, "feature"), 0),
            ("a commit of a branch diverged from origin's", new(null, false, new(repo, false, "Pull first."), "main", 1), 0),
            ("a commit pushed, with a change", new(null, false, null, "main"), 1),
            ("a commit not pushed, with changes", new("eaae4361234:refs/heads/main", false, null, "main", 1), 3),
            ("a commit of a branch diverged, with changes", new(null, false, new(repo, false, "Pull first."), "main", 1), 3)
        ];

        await Verify(tagging.ToDictionary(_ => _.Tagging, _ => CodeMenu.TagCommitQuestion(_.Goes, _.Changes)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  a commit pushed: ,
                  a commit not pushed: This commit isn't pushed yet, so it goes with the tag, and origin's main has the commit tagged.,
                  a commit and 2 before it not pushed: This commit and the 2 commits before it not yet pushed go with the tag, so origin's main has the commit tagged.,
                  a commit of a branch origin hasn't got: feature goes to origin with the tag, up to this commit, as origin hasn't got it yet.,
                  a commit of a branch diverged from origin's: main and origin's have each got commits the other hasn't, so this commit can't be tagged till pulled.,
                  a commit pushed, with a change: 1 uncommitted change won't be in the tag. To include it, commit first, then tag the new commit.,
                  a commit not pushed, with changes:
                This commit isn't pushed yet, so it goes with the tag, and origin's main has the commit tagged.

                3 uncommitted changes won't be in the tag. To include them, commit first, then tag the new commit.,
                  a commit of a branch diverged, with changes: main and origin's have each got commits the other hasn't, so this commit can't be tagged till pulled.
                }
                """);

        using var form = new CodeMenu.GitTextForm("Git tag", "", "Tag:", "", "Tag", [], namedAs: "Will be created as");
        using var said = new CodeMenu.GitTextForm("Git tag", "This commit isn't pushed yet.", "Tag:", "", "Tag", [], namedAs: "Will be created as");
        _ = form.Handle;
        _ = said.Handle;
        await Assert.That(form.Controls.Find("question", true).Single().Visible).IsFalse();
        await Assert.That(form.Height).IsLessThan(said.Height);
        await Assert.That(form.Width).IsEqualTo(said.Width);
    }

#if DEBUG
    [Test]
    public async Task TagsQuestion()
    {
        using var form = new QuietTagForm(
        [
            new(
                @"C:\Code\NServiceBus.Community.SqlNative",
                new("main", "eaae4361234", 1, 0, [new("tracked.txt", GitChange.Modified)])
                {
                    UpstreamName = "origin/main",
                    Tag = "17.1.0"
                },
                [],
                "refs or cleanup",
                new("HEAD:refs/heads/main", false, null, "main", 1))
        ]);
        form.Show();
        Application.DoEvents();
        form.Refresh();
        await Verify(form);
    }

    // As docs/git.md shows them: main checked out, its branches to pick from, and what the one
    // picked would do.
    static readonly GitBranches.Listing readmeListing = new(
        "main",
        Branch("main"),
        [],
        [Branch("feature/pin-network-folders"), Branch("fix/drive-letters")],
        [Branch("docs/clone-dialog"), Branch("origin/release-1.0", remote: true)]);

    // Merge into current branch, a branch picked, saying how many commits it brings in.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public Task MergeDialog() =>
        CaptureBranchDialog(
            CodeMenu.MergeTitle(GitMerging.Kind.Merge, "main"),
            "Create a merge commit",
            new("This will merge 3 commits from feature/pin-network-folders into main.", true));

    // Rebase current branch, onto a branch origin's copy of the one checked out is behind:
    // force push offered.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public Task RebaseDialog() =>
        CaptureBranchDialog(
            CodeMenu.MergeTitle(GitMerging.Kind.Rebase, "main"),
            "Rebase",
            new("This will update main by applying its 2 commits on top of feature/pin-network-folders. Should one conflict, the rebase is undone.\n\nOrigin has 2 commits of main that this rewrites, so pushing it afterwards needs force, and anyone else's copy of main is left behind.", true, OnOrigin: 2));

    static async Task CaptureBranchDialog(string title, string accept, GitMerging.Preview preview)
    {
        using var form = new QuietBranchForm(title, accept, readmeListing, (_, _) => preview);
        form.Show();
        await Pump.Until(() => form.Previewing.IsCompleted);
        form.ActiveControl = null;
        form.Refresh();
        await Verify(form);
    }

    sealed class QuietBranchForm(string title, string accept, GitBranches.Listing listing, Func<string, Cancel, GitMerging.Preview> previewOf) :
        BranchActionForm(title, accept, listing, previewOf)
    {
        protected override bool ShowWithoutActivation => true;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartPosition = FormStartPosition.Manual;
            Location = new(-20000, -20000);
        }
    }
#endif

    sealed class QuietTagForm(IReadOnlyList<CodeMenu.TagRead> reads) :
        CodeMenu.TagForm(reads)
    {
        protected override bool ShowWithoutActivation => true;

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            StartPosition = FormStartPosition.Manual;
            Location = new(-20000, -20000);
        }
    }
}
