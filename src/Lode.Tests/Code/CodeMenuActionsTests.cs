using static CodeCommandsTests;

/// <summary>
/// The code folder's, the status bar's and History's git actions, gone through as the user goes
/// through them: asked, answered, then run in the Actions panel, against throwaway repositories
/// in the temp folder. What each runs is tested on its own; these are of what asks for it, and
/// what it does with the answer.
/// </summary>
[LastInTheWindowsLane]
public class CodeMenuActionsTests
{
    // History's Revert commit asks first. Cancelled, nothing is done; answered, a commit undoing
    // it goes on the branch, not pushed.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task RevertCommitAsksThenReverts()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "second.txt", "Second");
        var commit = Last(repo);
        using var owner = new Control();
        using var answers = new Answers
        {
            Box = DialogResult.Cancel
        };

        CodeMenu.RevertCommit(owner, repo, commit);
        await Assert.That(ActionLog.Entries).IsEmpty();

        answers.Box = DialogResult.OK;
        CodeMenu.RevertCommit(owner, repo, commit);
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    subject = Subject(repo),
                    files = Files(repo),
                    unpushed = Unpushed(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(commit.ShortSha, "{Commit}"))
            .Snapshot(
                """
                {
                  asked: [
                    Git revert: Revert {Commit} "Second" in Repo?

                A new commit undoes its changes. It isn't pushed.,
                    Git revert: Revert {Commit} "Second" in Repo?

                A new commit undoes its changes. It isn't pushed.
                  ],
                  said: Git revert: Succeeded,
                  subject: Revert "Second",
                  files: {
                    tracked.txt: original
                  },
                  unpushed: 2
                }
                """);
    }

    // Checkout commit asks, then checks the commit out on no branch.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task CheckoutCommitAsksThenChecksItOutOnNoBranch()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "second.txt", "Second");
        var initial = Last(repo, "HEAD~1");
        using var owner = new Control();
        using var answers = new Answers
        {
            Box = DialogResult.Cancel
        };

        CodeMenu.CheckoutCommit(owner, repo, initial);
        await Assert.That(ActionLog.Entries).IsEmpty();
        await Assert.That(Current(repo)).IsEqualTo("main");

        answers.Box = DialogResult.OK;
        CodeMenu.CheckoutCommit(owner, repo, initial);
        var entry = await Ended();

        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(initial.Sha);
        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    current = Current(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(initial.ShortSha, "{Commit}"))
            .Snapshot(
                """
                {
                  asked: [
                    Git checkout commit: Check out {Commit} "Initial" in Repo, on no branch?

                Uncommitted changes come along, unless git would have to overwrite them, when nothing is checked out. A commit made there is on no branch until one is made at it, with Create branch from commit.,
                    Git checkout commit: Check out {Commit} "Initial" in Repo, on no branch?

                Uncommitted changes come along, unless git would have to overwrite them, when nothing is checked out. A commit made there is on no branch until one is made at it, with Create branch from commit.
                  ],
                  said: Git checkout {Commit}: Succeeded,
                  current:
                }
                """);
    }

    // Cherry-pick asks, then makes another branch's commit again on the branch checked out.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task CherryPickAsksThenMakesTheCommitAgain()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        await CommitNew(repo, "feature.txt", "Feature");
        Scratch.Git(repo, "switch", "main");
        var commit = Last(repo, "feature");
        using var owner = new Control();
        using var answers = new Answers
        {
            Box = DialogResult.Cancel
        };

        CodeMenu.CherryPick(owner, repo, commit, "main");
        await Assert.That(ActionLog.Entries).IsEmpty();

        answers.Box = DialogResult.OK;
        CodeMenu.CherryPick(owner, repo, commit, "main");
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    current = Current(repo),
                    subject = Subject(repo),
                    files = Files(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(commit.ShortSha, "{Commit}"))
            .Snapshot(
                """
                {
                  asked: [
                    Git cherry-pick: Cherry-pick {Commit} "Feature" onto main in Repo?

                A new commit on main makes its changes, with its message and author. It isn't pushed. Should it conflict, it is left part way, for the conflicts to be settled in Changes, where it can be continued or aborted.,
                    Git cherry-pick: Cherry-pick {Commit} "Feature" onto main in Repo?

                A new commit on main makes its changes, with its message and author. It isn't pushed. Should it conflict, it is left part way, for the conflicts to be settled in Changes, where it can be continued or aborted.
                  ],
                  said: Git cherry-pick: Succeeded,
                  current: main,
                  subject: Feature,
                  files: {
                    feature.txt: Feature,
                    tracked.txt: original
                  }
                }
                """);
    }

    // Undo commit asks, then takes the commit off the branch, its changes left uncommitted, and
    // says whether it did, for its message to go in Changes.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task UndoCommitAsksThenTakesItOff()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "second.txt", "Second");
        var commit = Last(repo);
        using var owner = new Control();
        using var answers = new Answers
        {
            Box = DialogResult.Cancel
        };

        var cancelled = await CodeMenu.UndoCommit(owner, repo, commit, uncommitted: false);
        await Assert.That(cancelled).IsFalse();
        await Assert.That(ActionLog.Entries).IsEmpty();

        answers.Box = DialogResult.OK;
        var undone = await CodeMenu.UndoCommit(owner, repo, commit, uncommitted: false);

        await Verify(
                new
                {
                    undone,
                    asked = answers.Asked,
                    said = Said(ActionLog.Entries.Single()),
                    subject = Subject(repo),
                    status = Scratch.Git(repo, "status", "--porcelain")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(commit.ShortSha, "{Commit}"))
            .Snapshot(
                """
                {
                  undone: true,
                  asked: [
                    Git undo commit: Undo {Commit} "Second" in Repo?

                It comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again.,
                    Git undo commit: Undo {Commit} "Second" in Repo?

                It comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again.
                  ],
                  said: Git undo commit: Succeeded,
                  subject: Initial,
                  status: ?? second.txt
                }
                """);
    }

    // A branch's Delete… asks, the branch checked out switched off first, to the default branch,
    // and, ticked, the branch it tracks on origin deleted too. Cancelled, nothing is.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task DeleteBranchAsksThenDeletes()
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var clone = code.Clone("Repo", "Clone");
        Scratch.Git(clone, "switch", "-c", "feature");
        Scratch.Git(clone, "push", "-u", "origin", "feature");
        var listing = GitBranches.Read(clone, Cancel.None);
        var feature = Branch(listing, "feature");
        using var owner = new Control();
        using var answers = new Answers();
        var delete = CodeMenu.BranchCommands(owner, clone, listing, feature, _ =>
            {
            })
            .Single(_ => _?.Text == "Delete…")!;

        delete.Action();
        await Assert.That(ActionLog.Entries).IsEmpty();
        await Assert.That(Scratch.Git(clone, "branch", "--list", "feature")).IsNotEmpty();

        answers.Button = "Delete";
        answers.Verified = true;
        delete.Action();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    current = Current(clone),
                    branches = Branches(clone),
                    onOrigin = Scratch.Git(clone, "ls-remote", "--heads", "origin", "feature")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Delete branch: Delete branch feature?,
                    Delete branch: Delete branch feature?
                  ],
                  said: Git delete branch feature: Succeeded,
                  current: main,
                  branches: main,
                  onOrigin:
                }
                """);
    }

    // A branch picked in the status bar's branches, with changes, asks whether to leave them on
    // the branch checked out, stashed, or bring them. Cancelled, nothing is switched.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [Arguments(true)]
    [Arguments(false)]
    public async Task SwitchBranchAsksWhereTheChangesGo(bool leave)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        var state = GitState.FromGit(repo, Cancel.None);
        var feature = Branch(GitBranches.Read(repo, Cancel.None), "feature");
        using var owner = new Control();
        using var answers = new Answers();

        CodeMenu.SwitchBranch(owner, repo, state, feature);
        await Assert.That(ActionLog.Entries).IsEmpty();

        answers.Button = leave ? "Leave my changes on main" : "Bring my changes to feature";
        CodeMenu.SwitchBranch(owner, repo, state, feature);
        var entry = await Ended();

        await Assert.That(answers.Asked).IsEquivalentTo(Enumerable.Repeat("Switch branch: There are uncommitted changes on main", 2));
        await Assert.That(Said(entry)).IsEqualTo("Git switch to feature: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("feature");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo(leave ? "original" : "changed");
    }

    // A branch picked in the status bar's branches while the fetch they started as they opened is
    // still going waits for it, then switches, fetching nothing more, that fetch being of the
    // remote the branch is on.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task SwitchBranchWaitsForTheFetchTheBranchesStarted()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "work");
        var main = Branch(GitBranches.Read(repo, Cancel.None), "main");
        using var owner = new Control();
        using var answers = new Answers();
        var fetching = new TaskCompletionSource<GitBranches.RemoteFetch?>(TaskCreationOptions.RunContinuationsAsynchronously);

        CodeMenu.SwitchBranch(owner, repo, GitState.FromGit(repo, Cancel.None), main, fetching.Task);
        await Pump.For(TimeSpan.FromMilliseconds(500));
        var whileFetching = Current(repo);
        fetching.SetResult(new("origin", new(repo, true, "")));
        var entry = await Ended();

        await Verify(
                new
                {
                    whileFetching,
                    said = Said(entry),
                    current = Current(repo),
                    fetched = File.Exists(Path.Combine(repo, ".git", "FETCH_HEAD"))
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  whileFetching: work,
                  said: Git switch to main: Succeeded,
                  current: main,
                  fetched: false
                }
                """);
    }

    // Git switch branch…, for two repositories, offers the branch both have, by the name each
    // checks it out as, a local branch in one and only origin's in the other, and switches each,
    // asking first where the changes of the one with any go.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task SwitchBranchSwitchesEveryRepository()
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var one = code.Clone("Repo", "One");
        Scratch.Git(one, "switch", "-c", "feature");
        Scratch.Git(one, "push", "-u", "origin", "feature");
        Scratch.Git(one, "switch", "main");
        var two = code.Clone("Repo", "Two");
        await File.WriteAllTextAsync(Path.Combine(two, "tracked.txt"), "changed");
        using var owner = new Control();
        using var answers = new Answers
        {
            Button = "Bring my changes to feature"
        };
        List<string>? offered = null;
        answers.Form = form =>
        {
            var buttons = ((SwitchBranchForm) form).Buttons;
            offered = buttons.Select(_ => _.Text).ToList();
            Click(buttons.Single(_ => _.Text == "feature"), EventArgs.Empty);
            return Task.FromResult(form.DialogResult);
        };

        Command(owner, code.Root, [one, two], "gitSwitchBranch")();
        var entry = await Ended();

        await Verify(
                new
                {
                    offered,
                    asked = answers.Asked,
                    said = Said(entry),
                    oneCurrent = Current(one),
                    twoCurrent = Current(two),
                    twoFiles = Files(two)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  offered: [
                    feature
                  ],
                  asked: [
                    Switch branch,
                    Switch branch: 1 repository has uncommitted changes
                  ],
                  said: Git switch to feature: Succeeded,
                  oneCurrent: feature,
                  twoCurrent: feature,
                  twoFiles: {
                    tracked.txt: changed
                  }
                }
                """);
    }

    // Merge, Squash and merge, and Rebase ask which branch, then do it to the branch checked
    // out. The dialog cancelled, nothing is done.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [Arguments("gitMerge", "Merge into main", "Git merge feature into main")]
    [Arguments("gitSquashMerge", "Squash and merge into main", "Git squash and merge feature into main")]
    [Arguments("gitRebase", "Rebase main", "Git rebase main onto feature")]
    public async Task MergeAsksWhichBranchThenMerges(string id, string dialog, string title)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "switch", "-c", "feature");
        await CommitNew(repo, "feature.txt", "Feature");
        Scratch.Git(repo, "switch", "main");
        await CommitNew(repo, "main.txt", "Main");
        var head = Scratch.Git(repo, "rev-parse", "HEAD");
        using var owner = new Control();
        using var answers = new Answers();
        var merge = Command(owner, code.Root, [repo], id);

        merge();
        await Pump.Until(() => answers.Asked.Count == 1);
        await Assert.That(ActionLog.Entries).IsEmpty();
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);

        answers.Form = Pick("feature");
        merge();
        var entry = await Ended();

        await Assert.That(answers.Asked).IsEquivalentTo([dialog, dialog]);
        await Assert.That(Said(entry)).IsEqualTo($"{title}: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("main");
        await Assert.That(File.Exists(Path.Combine(repo, "feature.txt"))).IsTrue();
        await Assert.That(File.Exists(Path.Combine(repo, "main.txt"))).IsTrue();
        // Merged and rebased, main has feature's commit; squashed, it has one of its own.
        var featureOnly = Scratch.Git(repo, "rev-list", "--count", "main..feature");
        var merges = Scratch.Git(repo, "rev-list", "--count", "--merges", "main");
        var expected = id switch
        {
            "gitMerge" => ("0", "1"),
            "gitSquashMerge" => ("1", "0"),
            _ => ("0", "0")
        };
        await Assert.That((featureOnly, merges)).IsEqualTo(expected);
    }

    // Merge current branch into, for one repository, asks which of its branches, then merges the
    // branch checked out into it, staying on it.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task MergeIntoMergesTheBranchCheckedOutIntoAnother()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        await CommitNew(repo, "main.txt", "Main");
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Pick("feature")
        };

        Command(owner, code.Root, [repo], "gitMergeInto")();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    current = Current(repo),
                    mainOnly = Scratch.Git(repo, "rev-list", "--count", "feature..main")
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Merge main into another branch
                  ],
                  said: Git merge main into feature: Succeeded,
                  current: main,
                  mainOnly: 0
                }
                """);
    }

    // And for two repositories, a branch both have, merging each one's branch checked out into
    // its own.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task MergeIntoMergesInEveryRepository()
    {
        using var code = new Scratch();
        code.CreateRepo("Repo");
        var one = code.Clone("Repo", "One");
        var two = code.Clone("Repo", "Two");
        foreach (var repo in new[]
                 {
                     one,
                     two
                 })
        {
            Scratch.Git(repo, "branch", "feature");
            await CommitNew(repo, "main.txt", "Main");
        }

        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Pick("feature")
        };

        Command(owner, code.Root, [one, two], "gitMergeInto")();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    repositories = new[]
                    {
                        one,
                        two
                    }.ToDictionary(
                        code.Relative,
                        _ => new
                        {
                            current = Current(_),
                            mainOnly = Scratch.Git(_, "rev-list", "--count", "feature..main")
                        })
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Merge current branch into, in 2 repositories
                  ],
                  said: Git merge into feature: Succeeded,
                  repositories: {
                    One: {
                      current: main,
                      mainOnly: 0
                    },
                    Two: {
                      current: main,
                      mainOnly: 0
                    }
                  }
                }
                """);
    }

    // Where there is nothing to pick, it says so rather than asking: Switch branch with no other
    // branch, Merge current branch into with none every repository has, and Merge on no branch.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task SaysWhenThereIsNothingToPick()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var other = code.CreateRepo("Other");
        using var owner = new Control();
        using var answers = new Answers();

        Command(owner, code.Root, [repo], "gitSwitchBranch")();
        await Pump.Until(() => answers.Asked.Count == 1);
        Command(owner, code.Root, [repo, other], "gitMergeInto")();
        await Pump.Until(() => answers.Asked.Count == 2);
        Scratch.Git(repo, "switch", "--detach");
        Command(owner, code.Root, [repo], "gitMerge")();
        await Pump.Until(() => answers.Asked.Count == 3);

        await Verify(
                new
                {
                    asked = answers.Asked,
                    entries = ActionLog.Entries.Select(Said)
                })
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  asked: [
                    Switch branch in Repo: There is no other branch to switch to.,
                    Merge current branch into: No other branch is in every one of the 2 repositories.,
                    Merge into the branch: No branch is checked out. Check one out first.
                  ],
                  entries: []
                }
                """);
    }

    // New branch asks for its name, made one git takes, then makes it and switches to it: at the
    // commit checked out, or at History's commit.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task NewBranchAsksForItsNameThenMakesIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "second.txt", "Second");
        var head = Scratch.Git(repo, "rev-parse", "HEAD");
        var initial = Last(repo, "HEAD~1");
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Type("my feature")
        };

        CodeMenu.NewBranch(owner, repo, "");
        var atHead = new
        {
            said = Said(await Ended()),
            current = Current(repo)
        };
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);

        answers.Form = Type("from initial");
        CodeMenu.NewBranch(owner, repo, "", initial);
        var atCommit = new
        {
            said = Said(await Ended()),
            current = Current(repo)
        };
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(initial.Sha);

        await Verify(
                new
                {
                    asked = answers.Asked,
                    atHead,
                    atCommit
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    New branch,
                    New branch
                  ],
                  atHead: {
                    said: Git new branch my-feature: Succeeded,
                    current: my-feature
                  },
                  atCommit: {
                    said: Git new branch from-initial: Succeeded,
                    current: from-initial
                  }
                }
                """);
    }

    // A branch's Rename… asks for the new name; left as it was, nothing is done.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task RenameBranchAsksForTheNewName()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        var listing = GitBranches.Read(repo, Cancel.None);
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Type("feature")
        };
        var rename = CodeMenu.BranchCommands(owner, repo, listing, Branch(listing, "feature"), _ =>
            {
            })
            .Single(_ => _?.Text == "Rename…")!;

        rename.Action();
        await Assert.That(ActionLog.Entries).IsEmpty();

        answers.Form = Type("renamed");
        rename.Action();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    branches = Branches(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Rename branch,
                    Rename branch
                  ],
                  said: Git rename feature to renamed: Succeeded,
                  branches:
                main
                renamed
                }
                """);
    }

    // A branch's Checkout in new worktree… asks where, beside the repository unless told
    // otherwise, then checks it out there and opens it.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task CheckoutInNewWorktreeOpensIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        var listing = GitBranches.Read(repo, Cancel.None);
        using var owner = new Control();
        string? offered = null;
        using var answers = new Answers
        {
            Form = form =>
            {
                offered = form.Controls.Find("value", true).Single().Text;
                return Task.FromResult(DialogResult.OK);
            }
        };
        var opened = new List<string>();

        CodeMenu.BranchCommands(owner, repo, listing, Branch(listing, "feature"), opened.Add)
            .Single(_ => _?.Text == "Checkout in new worktree…")!
            .Action();
        var entry = await Ended();
        await Pump.Until(() => opened.Count > 0);

        await Verify(
                new
                {
                    asked = answers.Asked,
                    offered,
                    said = Said(entry),
                    opened,
                    current = Current(opened.Single())
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Checkout in new worktree
                  ],
                  offered: {Code}\Repo-feature,
                  said: Git worktree for feature: Succeeded,
                  opened: [
                    {Code}\Repo-feature
                  ],
                  current: feature
                }
                """);
    }

    // New worktree… asks for the branch and the folder, which follows the branch, beside the
    // repository. A name no branch has is made one, at the commit checked out, and the worktree
    // is gone to once made.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task NewWorktreeMakesABranchAndGoesThere()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var owner = new Control();
        string? offered = null;
        string? said = null;
        using var answers = new Answers
        {
            Form = form =>
            {
                var dialog = (WorktreeMenu.NewForm) form;
                dialog.BranchBox.Text = "fix the login";
                offered = dialog.FolderBox.Text;
                said = dialog.BranchNote;
                return Task.FromResult(DialogResult.OK);
            }
        };
        var went = new List<string>();

        WorktreeMenu.New(owner, repo, "", went.Add);
        var entry = await Ended();
        await Pump.Until(() => went.Count > 0);

        await Verify(
                new
                {
                    asked = answers.Asked,
                    offered,
                    note = said,
                    said = Said(entry),
                    went,
                    current = Current(went.Single())
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    New worktree
                  ],
                  offered: {Code}\Repo-fix-the-login,
                  note: Will make fix-the-login at the commit checked out, as a branch's name can't be fix the login.,
                  said: Git worktree for fix-the-login: Succeeded,
                  went: [
                    {Code}\Repo-fix-the-login
                  ],
                  current: fix-the-login
                }
                """);
    }

    // One there is is checked out, in the folder typed, which no longer follows the branch.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task NewWorktreeChecksOutABranchThereIs()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        Scratch.Git(repo, "branch", "feature");
        using var owner = new Control();
        var folder = code.At("Elsewhere");
        using var answers = new Answers
        {
            Form = form =>
            {
                var dialog = (WorktreeMenu.NewForm) form;
                dialog.FolderBox.Text = folder;
                dialog.BranchBox.Text = "feature";
                return Task.FromResult(DialogResult.OK);
            }
        };
        var went = new List<string>();

        WorktreeMenu.New(owner, repo, "", went.Add);
        var entry = await Ended();
        await Pump.Until(() => went.Count > 0);

        await Verify(
                new
                {
                    said = Said(entry),
                    went,
                    current = Current(went.Single())
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  said: Git worktree for feature: Succeeded,
                  went: [
                    {Code}\Elsewhere
                  ],
                  current: feature
                }
                """);
    }

    // Delete… says what it has not committed is lost, and, answered, deletes it all the same,
    // going first to the main worktree from the worktree shown. Its branch stays.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task DeleteWorktreeSaysWhatIsLostThenDeletesIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var tree = code.At("Tree");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", tree);
        await File.WriteAllTextAsync(Path.Combine(tree, "new.txt"), "new");
        using var owner = new Control();
        string? text = null;
        using var answers = new Answers
        {
            Button = "Delete"
        };
        var showingDialog = MessageBoxes.ShowingDialog;
        MessageBoxes.ShowingDialog = (window, page, location) =>
        {
            text = page.Text;
            return showingDialog(window, page, location);
        };
        var went = new List<string>();
        var worktree = GitWorktrees.Read(repo, Cancel.None).At(tree)!;

        WorktreeMenu.Commands(owner, tree, repo, worktree, went.Add, _ => { })
            .Single(_ => _?.Text == "Delete…")!
            .Action();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    text,
                    went,
                    said = Said(entry),
                    treeKept = Directory.Exists(tree),
                    branches = Branches(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Delete worktree: Delete the worktree Tree?
                  ],
                  text: Its folder, {Code}\Tree, is deleted. It has 1 change not committed, which are lost. This can't be undone. Its branch, feature, is kept, with what is committed on it.,
                  went: [
                    {Code}\Repo
                  ],
                  said: Git delete worktree Tree: Succeeded,
                  treeKept: false,
                  branches:
                feature
                main
                }
                """);
    }

    // Rename… moves its folder, beside where it was. The tab showing it goes to the main
    // worktree while it does, then follows it.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task RenameWorktreeMovesItAndFollowsIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var tree = code.At("Tree");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", tree);
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Type("Renamed")
        };
        var went = new List<string>();
        var worktree = GitWorktrees.Read(repo, Cancel.None).At(tree)!;

        WorktreeMenu.Commands(owner, tree, repo, worktree, went.Add, _ => { })
            .Single(_ => _?.Text == "Rename…")!
            .Action();
        var entry = await Ended();
        await Pump.Until(() => went.Count > 1);

        await Verify(
                new
                {
                    said = Said(entry),
                    went,
                    current = Current(went[^1]),
                    treeKept = Directory.Exists(tree)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  said: Git rename worktree Tree to Renamed: Succeeded,
                  went: [
                    {Code}\Repo,
                    {Code}\Renamed
                  ],
                  current: feature,
                  treeKept: false
                }
                """);
    }

    // A branch another worktree has checked out is gone to, there, as GitHub Desktop does, git
    // not checking a branch out twice. Nothing is switched.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task SwitchingToABranchInAnotherWorktreeGoesThere()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var tree = code.At("Tree");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", tree);
        var listing = GitBranches.Read(repo, Cancel.None);
        using var owner = new Control();
        using var answers = new Answers();
        var went = new List<string>();

        WorktreeMenu.SwitchBranch(owner, repo, GitState.FromGit(repo, Cancel.None), Branch(listing, "feature"), went.Add);

        await Verify(
                new
                {
                    went,
                    asked = answers.Asked,
                    entries = ActionLog.Entries.Select(Said),
                    current = Current(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  went: [
                    {Code}\Tree
                  ],
                  asked: [],
                  entries: [],
                  current: main
                }
                """);
    }

    // One whose folder has gone still holds the branch, so it asks to remove that worktree,
    // then switches to the branch here.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task ABranchAMissingWorktreeHoldsIsSwitchedToOnceItIsRemoved()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var tree = code.At("Tree");
        Scratch.Git(repo, "worktree", "add", "-b", "feature", tree);
        Directory.Delete(tree, recursive: true);
        var listing = GitBranches.Read(repo, Cancel.None);
        using var owner = new Control();
        using var answers = new Answers
        {
            Button = "Remove"
        };
        var went = new List<string>();

        WorktreeMenu.SwitchBranch(owner, repo, GitState.FromGit(repo, Cancel.None), Branch(listing, "feature"), went.Add);
        await Pump.Until(() => ActionLog.Entries.Count == 2 &&
                               ActionLog.Entries.All(_ => _.State != ActionLog.State.Running));

        await Verify(
                new
                {
                    asked = answers.Asked,
                    entries = ActionLog.Entries.Select(Said),
                    went,
                    current = Current(repo)
                })
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  asked: [
                    Remove missing worktree: Remove the missing worktree Tree?
                  ],
                  entries: [
                    Git remove worktree Tree: Succeeded,
                    Git switch to feature: Succeeded
                  ],
                  went: [],
                  current: feature
                }
                """);
    }

    // Git tag… asks for the tag, then tags the commit checked out and pushes the tag.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task TagAsksForTheTagThenPushesIt()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Type("1.0.0")
        };

        Command(owner, code.Root, [repo], "gitTag")();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    atHead = Scratch.Git(repo, "tag", "--points-at", "HEAD"),
                    onOrigin = TagsOnOrigin(repo)
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Git tag
                  ],
                  said: Git tag: Succeeded,
                  atHead: 1.0.0,
                  onOrigin: [
                    refs/tags/1.0.0
                  ]
                }
                """);
    }

    // Git tag…, told to commit the changes first, commits in the repository it can and tags it,
    // and leaves the one whose branch is behind origin's as it is, saying to pull first: its
    // commit couldn't be pushed with the tag, so used to be made and then left untagged.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task TagCommitsFirstOnlyWhereTheCommitCanGoWithIt()
    {
        using var code = new Scratch();
        var behind = code.CreateRepo("Behind");
        var other = code.Clone("Behind", "BehindOther");
        await CommitNew(other, "elsewhere.txt", "Elsewhere");
        Scratch.Git(other, "push", "origin");
        Scratch.Git(behind, "fetch");
        await File.WriteAllTextAsync(Path.Combine(behind, "tracked.txt"), "changed");
        var changed = code.CreateRepo("Changed");
        await File.WriteAllTextAsync(Path.Combine(changed, "tracked.txt"), "changed");
        var head = Scratch.Git(behind, "rev-parse", "HEAD");
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = _ =>
            {
                _.Controls.Find("value", true).Single().Text = "1.0.0";
                ((CheckBox) _.Controls.Find("commitFirst", true).Single()).Checked = true;
                return Task.FromResult(DialogResult.OK);
            }
        };

        Command(owner, code.Root, [behind, changed], "gitTag")();
        var entry = await Ended();

        var made = Scratch.Git(changed, "rev-parse", "--short=7", "HEAD");
        await Assert.That(Scratch.Git(behind, "rev-parse", "HEAD")).IsEqualTo(head);
        await Verify(
                new
                {
                    said = Said(entry),
                    behind = new
                    {
                        status = Scratch.Git(behind, "status", "--porcelain"),
                        tags = Scratch.Git(behind, "tag")
                    },
                    changed = new
                    {
                        subject = Subject(changed),
                        atHead = Scratch.Git(changed, "tag", "--points-at", "HEAD"),
                        onOrigin = TagsOnOrigin(changed)
                    }
                })
            .ScrubLinesWithReplace(code.Scrub)
            .ScrubLinesWithReplace(_ => _.Replace(made, "{Commit}"))
            .Snapshot(
                """
                {
                  said:
                Git tag: Failed
                1 of 2 failed
                Behind: FAILED
                  main is behind origin's, so a commit made first couldn't be pushed with the tag: nothing was committed, tagged or pushed. Pull first.

                Changed: done
                  [main {Commit}] 1.0.0
                  1 file changed, 1 insertion(+), 1 deletion(-)
                  Tagged 1.0.0
                  To {Code}\origins\Changed.git
                  {Sha}..{Sha}  HEAD -> main
                  * [new tag]         1.0.0 -> 1.0.0,
                  behind: {
                    status: M tracked.txt,
                    tags:
                  },
                  changed: {
                    subject: 1.0.0,
                    atHead: 1.0.0,
                    onOrigin: [
                      refs/tags/1.0.0
                    ]
                  }
                }
                """);
    }

    // History's Tag tags the commit picked, and pushes the tag; its Delete tag offers the
    // commit's tag, and deletes it, from origin too.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task HistorysTagAndDeleteTag()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "second.txt", "Second");
        var initial = Last(repo, "HEAD~1");
        using var owner = new Control();
        using var answers = new Answers
        {
            Form = Type("v0.1")
        };

        CodeMenu.TagCommit(owner, repo, initial);
        var tagged = new
        {
            said = Said(await Ended()),
            onOrigin = TagsOnOrigin(repo)
        };
        await Assert.That(Scratch.Git(repo, "rev-list", "-n", "1", "v0.1")).IsEqualTo(initial.Sha);

        ActionLog.Reset();
        string? offered = null;
        answers.Form = form =>
        {
            offered = form.Controls.Find("value", true).Single().Text;
            return Task.FromResult(DialogResult.OK);
        };
        CodeMenu.DeleteCommitTag(owner, repo, Last(repo, "HEAD~1"));
        var deleted = new
        {
            offered,
            said = Said(await Ended()),
            tags = Scratch.Git(repo, "tag"),
            onOrigin = TagsOnOrigin(repo)
        };

        await Verify(
                new
                {
                    asked = answers.Asked,
                    tagged,
                    deleted
                })
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  asked: [
                    Git tag,
                    Git delete tag
                  ],
                  tagged: {
                    said: Git tag: Succeeded,
                    onOrigin: [
                      refs/tags/v0.1
                    ]
                  },
                  deleted: {
                    offered: v0.1,
                    said: Git delete tag: Succeeded,
                    tags: ,
                    onOrigin: []
                  }
                }
                """);
    }

    // History's Tag of the commit checked out says what is uncommitted won't be in the tag, a file
    // git doesn't track yet too. Of an older one it says nothing of it, nor with nothing
    // uncommitted.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task HistorysTagSaysWhatIsUncommitted()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "second.txt", "Second");
        Scratch.Git(repo, "push");
        var newest = Last(repo);
        var older = Last(repo, "HEAD~1");
        using var owner = new Control();
        var questions = new List<string>();
        using var answers = new Answers
        {
            Form = form =>
            {
                questions.Add(form.Controls.Find("question", true).Single().Text);
                return Task.FromResult(DialogResult.Cancel);
            }
        };

        async Task<string> Asked(GitCommit commit)
        {
            var count = questions.Count;
            CodeMenu.TagCommit(owner, repo, commit);
            await Pump.Until(() => questions.Count > count);
            return questions[^1];
        }

        var clean = await Asked(newest);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        await File.WriteAllTextAsync(Path.Combine(repo, "untracked.txt"), "new");
        var changed = await Asked(newest);
        var changedOlder = await Asked(older);

        await Assert.That(clean).IsEqualTo("");
        await Assert.That(changed).IsEqualTo("2 uncommitted changes won't be in the tag. To include them, commit first, then tag the new commit.");
        await Assert.That(changedOlder).IsEqualTo("");
    }

    // Git discard… asks first, saying where, and cancelled, the changes stay. Answered, the files
    // as they were go to the Recycle Bin, which these leave alone: CodeCommandsTests discard into
    // a bin of their own.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task DiscardAsksFirst()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");
        using var owner = new Control();
        using var answers = new Answers
        {
            Box = DialogResult.Cancel
        };

        Command(owner, code.Root, [repo], "gitDiscard")();
        await Pump.Until(() => answers.Asked.Count > 0);

        await Verify(
                new
                {
                    asked = answers.Asked,
                    entries = ActionLog.Entries.Select(Said),
                    files = Files(repo)
                })
            .DontIgnoreEmptyCollections()
            .Snapshot(
                """
                {
                  asked: [
                    Git discard: Discard every uncommitted change, and delete untracked files, in Repo?

                The files as they are now go to the Recycle Bin.
                  ],
                  entries: [],
                  files: {
                    tracked.txt: changed
                  }
                }
                """);
    }

    // Git purge… finds what git doesn't track, then asks where it goes: cancelled, it stays;
    // Delete permanently deletes it, and what is tracked stays.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    public async Task PurgeAsksWhereWhatItFoundGoes()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        var scratch = Path.Combine(repo, "scratch.txt");
        await File.WriteAllTextAsync(scratch, "untracked");
        Directory.CreateDirectory(Path.Combine(repo, "bin"));
        await File.WriteAllTextAsync(Path.Combine(repo, "bin", "output.dll"), "built");
        using var owner = new Control();
        using var answers = new Answers();
        var purge = Command(owner, code.Root, [repo], "gitPurge");

        purge();
        await Ended();
        await Assert.That(File.Exists(scratch)).IsTrue();
        await Assert.That(Directory.Exists(Path.Combine(repo, "bin"))).IsTrue();

        ActionLog.Reset();
        answers.Button = "Delete permanently";
        purge();
        var entry = await Ended();

        await Verify(
                new
                {
                    asked = answers.Asked,
                    said = Said(entry),
                    files = Files(repo),
                    binKept = Directory.Exists(Path.Combine(repo, "bin"))
                })
            .ScrubLinesWithReplace(code.Scrub)
            .Snapshot(
                """
                {
                  asked: [
                    Git purge: Delete 2 items, 14 bytes, that git doesn't track, ignored ones included, in Repo?

                    scratch.txt
                    bin/

                Kept, as set in Options: .env .env.* .vs/ .idea/ *.user,
                    Git purge: Delete 2 items, 14 bytes, that git doesn't track, ignored ones included, in Repo?

                    scratch.txt
                    bin/

                Kept, as set in Options: .env .env.* .vs/ .idea/ *.user
                  ],
                  said: Git purge: Succeeded,
                  files: {
                    tracked.txt: original
                  },
                  binKept: false
                }
                """);
    }

    // An entry clicked again before what the first click started has ended, the actions bar's
    // button clicked twice quickly say, does nothing: asked once, where it asks, and run once,
    // rather than running git a second time as the first runs, which fails. Each click has the
    // entries made again, as the bar does. Once it has ended, a click runs it again.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [Arguments("gitFetch", "Git fetch", 0)]
    [Arguments("gitPull", "Git pull", 0)]
    [Arguments("gitPush", "Git push", 1)]
    public async Task ClickedTwiceQuicklyRunsOnce(string id, string title, int asks)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "ours.txt", "Ours");
        using var owner = new Control();
        using var answers = new Answers();

        Command(owner, code.Root, [repo], id)();
        Command(owner, code.Root, [repo], id)();
        await Ended();
        var once = ActionLog.Entries.Select(Said).ToList();
        var askedOnce = answers.Asked.Count;

        Command(owner, code.Root, [repo], id)();
        await Pump.Until(() => ActionLog.Entries.Count == 2 &&
                               ActionLog.Entries[^1].State != ActionLog.State.Running);

        await Assert.That(once).IsEquivalentTo([$"{title}: Succeeded"]);
        await Assert.That(askedOnce).IsEqualTo(asks);
    }

    // Update NuGets, picked on a repository excluded from package updates, or a folder in one, asks
    // first. Cancelled, nothing is updated. Proceed updates it, and Preview finds what there is to
    // update, then asks which to make, with building afterwards ticked, as it was asked for.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [Arguments("Cancel", "")]
    [Arguments("Proceed", "Update NuGets and build: Nothing to update")]
    [Arguments("Preview", "Update NuGets: Cancelled")]
    public async Task UpdatingAnExcludedRepositoryAsksFirst(string button, string ran)
    {
        using var code = new Scratch();
        // Building needs a real solution, so only what is previewed has anything to update
        var repo = code.At("Repo");
        if (button == "Preview")
        {
            await NugetPreviewTests.Solution(code);
        }

        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        Directory.CreateDirectory(Path.Combine(repo, "src"));
        var picked = repo;
        if (button == "Proceed")
        {
            picked = Path.Combine(repo, "src");
        }

        bool? builds = null;
        using var owner = new Control();
        using var answers = new Answers
        {
            Button = button,
            Form = form =>
            {
                builds = ((NugetPreviewForm) form).Build;
                return Task.FromResult(DialogResult.Cancel);
            }
        };

        ExcludingCommand(owner, code, [picked], "updateNugetsAndBuild")();
        var said = "";
        if (button != "Cancel")
        {
            var entry = await Ended();
            said = $"{entry.Title}: {entry.Summary}";
        }

        await Assert.That(answers.Asked[0]).IsEqualTo("Update NuGets and build: Repo is excluded from package updates");
        await Assert.That(answers.Buttons).IsEquivalentTo(["Preview", "Proceed", "Cancel"], CollectionOrdering.Matching);
        await Assert.That(said).IsEqualTo(ran);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(button == "Cancel" ? 0 : 1);
        await Assert.That(builds).IsEqualTo(button == "Preview" ? true : null);
    }

    // Picked with others, it can be left out, and only they are updated. npm has no preview to
    // offer. A folder only holding it doesn't ask, nor does previewing it, as that updates nothing.
    // In the npm lane as well as the windows one: the update holds, while it runs, the gate a
    // purge waits at, which a test of the purge checks is free again.
    [Test]
    [WindowThread]
    [NotInParallel(["windows", "npm"])]
    public async Task AnExcludedRepositoryPickedWithOthersCanBeLeftOut()
    {
        using var code = new Scratch();
        foreach (var name in new[]
                 {
                     "Repo",
                     "Other"
                 })
        {
            Directory.CreateDirectory(code.At(name, ".git"));
        }

        using var owner = new Control();
        using var answers = new Answers
        {
            Button = "Leave it out"
        };

        ExcludingCommand(owner, code, [code.At("Repo"), code.At("Other")], "updateNpm")();
        var entry = await Ended();
        var asked = answers.Asked.ToList();
        ExcludingCommand(owner, code, [code.Root], "updateNugets")();
        await Ended();
        ExcludingCommand(owner, code, [code.At("Repo")], "previewNugets")();
        await Ended();

        await Assert.That(asked).IsEquivalentTo(["Update npm packages: Repo is excluded from package updates"]);
        await Assert.That(answers.Buttons).IsEquivalentTo(["Leave it out", "Proceed", "Cancel"], CollectionOrdering.Matching);
        await Assert.That(entry.ToString()).IsEqualTo("Update npm packages – Other: Nothing to update");
        await Assert.That(answers.Asked.Count).IsEqualTo(1);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(3);
    }

    // As Command, with Repo, in the code folder, excluded from package updates.
    static Action ExcludingCommand(Control owner, Scratch code, IReadOnlyList<string> folders, string id)
    {
        var settings = new Settings
        {
            CodeDirectory = code.Root,
            PackageUpdateExclusions = ["Repo"]
        };
        return CodeMenu.Commands(owner, settings, folders)
            .Single(_ => _?.Id == id)!
            .Action;
    }

    // Lode's questions answered for the user, as each test says, and kept in the order asked: a
    // message box's caption and text, a task dialog's caption and heading, or its text where it
    // has no heading, and a dialog's title. What answered them before is put back as it is
    // disposed, and the Actions panel emptied.
    sealed class Answers : IDisposable
    {
        Func<IWin32Window?, string, string, MessageBoxButtons, MessageBoxIcon, MessageBoxDefaultButton, DialogResult> showing = MessageBoxes.Showing;
        Func<IWin32Window?, TaskDialogPage, TaskDialogStartupLocation, TaskDialogButton> showingDialog = MessageBoxes.ShowingDialog;
        Func<Form, Control, Task<DialogResult>> showingForm = CodeMenu.ShowingForm;

        public List<string> Asked { get; } = [];

        // The buttons of the last task dialog, in order.
        public List<string> Buttons { get; private set; } = [];

        // A message box's answer.
        public DialogResult Box { get; set; } = DialogResult.OK;

        // A task dialog's: the text of the button pressed.
        public string Button { get; set; } = "Cancel";

        // And whether its check box is ticked, where it has one.
        public bool Verified { get; set; }

        // A dialog's: filled in, then closed, as it says.
        public Func<Form, Task<DialogResult>> Form { get; set; } = _ => Task.FromResult(DialogResult.Cancel);

        public Answers()
        {
            MessageBoxes.Showing = (_, text, caption, _, _, _) =>
            {
                Asked.Add($"{caption}: {text}");
                return Box;
            };
            MessageBoxes.ShowingDialog = (_, page, _) =>
            {
                var said = page.Heading;
                if (string.IsNullOrEmpty(said))
                {
                    said = page.Text;
                }

                Asked.Add($"{page.Caption}: {said}");
                Buttons = [.. page.Buttons.Select(_ => _.Text ?? "")];
                page.Verification?.Checked = Verified;

                return page.Buttons.Single(_ => _.Text == Button);
            };
            CodeMenu.ShowingForm = (form, _) =>
            {
                Asked.Add(form.Text);
                return Form(form);
            };
        }

        public void Dispose()
        {
            MessageBoxes.Showing = showing;
            MessageBoxes.ShowingDialog = showingDialog;
            CodeMenu.ShowingForm = showingForm;
            ActionLog.Reset();
        }
    }

    // Picks the branch in a branch dialog, once it has said what it would do, and presses its
    // button, which has to be there to press.
    static Func<Form, Task<DialogResult>> Pick(string branch) =>
        async form =>
        {
            var dialog = (BranchActionForm) form;
            await Pump.Until(() => dialog.Previewing.IsCompleted);
            dialog.Filter = branch;
            await Pump.Until(() => dialog.Previewing.IsCompleted);
            if (dialog.Branch != branch ||
                !dialog.CanAccept)
            {
                throw new InvalidOperationException($"{branch} couldn't be picked: {dialog.PreviewText}");
            }

            return DialogResult.OK;
        };

    // Types in a dialog asking for a name, then presses its button.
    static Func<Form, Task<DialogResult>> Type(string text) =>
        form =>
        {
            form.Controls.Find("value", true).Single().Text = text;
            return Task.FromResult(DialogResult.OK);
        };

    // A button pressed, as clicking it presses it, without its dialog shown.
    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OnClick")]
    static extern void Click(Control control, EventArgs e);

    // The code folder's entry, as its right-click menu has it for the folders.
    static Action Command(Control owner, string codeFolder, IReadOnlyList<string> folders, string id)
    {
        var settings = new Settings
        {
            CodeDirectory = codeFolder
        };
        return CodeMenu.Commands(owner, settings, folders)
            .Single(_ => _?.Id == id)!
            .Action;
    }

    // Once every entry in the Actions panel has ended: the last.
    static async Task<ActionLog.Entry> Ended()
    {
        await Pump.Until(() => ActionLog.Entries.Count > 0 &&
                               ActionLog.Entries.All(_ => _.State != ActionLog.State.Running));
        return ActionLog.Entries[^1];
    }

    // An entry's title and how it ended, and why, where it didn't go.
    static string Said(ActionLog.Entry entry)
    {
        var said = $"{entry.Title}: {entry.State}";
        if (entry.State != ActionLog.State.Succeeded)
        {
            said += $"\n{entry.Summary}\n{entry.Details}";
        }

        return said;
    }

    // The newest commit of the range, as History lists it.
    static GitCommit Last(string repo, string range = "HEAD") =>
        GitHistory.Read(repo, range, 0, 1, Cancel.None)!.Single();

    static GitBranches.Branch Branch(GitBranches.Listing listing, string name) =>
        listing.All.First(_ => _.Name == name);

    static string Current(string repo) =>
        Scratch.Git(repo, "branch", "--show-current");

    static string Subject(string repo) =>
        Scratch.Git(repo, "log", "-1", "--format=%s");

    static string Branches(string repo) =>
        Scratch.Git(repo, "branch", "--format=%(refname:short)");

    // The tags origin has, without the commits git names by SHA.
    static IEnumerable<string> TagsOnOrigin(string repo) =>
        Scratch.Git(repo, "ls-remote", "--tags", "--refs", "origin")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(_ => _.Split('\t')[1]);

    static int Unpushed(string repo) =>
        int.Parse(Scratch.Git(repo, "rev-list", "--count", "origin/main..HEAD"));

    static async Task CommitNew(string repo, string file, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo, file), message);
        Scratch.Git(repo, "add", file);
        Scratch.Git(repo, "commit", "-m", message);
    }
}
