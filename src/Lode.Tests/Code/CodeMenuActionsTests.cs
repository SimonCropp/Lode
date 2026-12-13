using TUnit.Core.Enums;
using static CodeCommandsTests;

/// <summary>
/// The code folder's, the status bar's and History's git actions, gone through as the user goes
/// through them: asked, answered, then run in the Actions panel, against throwaway repositories
/// in the temp folder. What each runs is tested on its own; these are of what asks for it, and
/// what it does with the answer.
/// </summary>
// Last of the window tests, once the tests that run beside them are done: these run git, which
// took three times as long with those running git too, every other window test waiting meanwhile.
[ExecutionPriority(Priority.Low)]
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

        var question = $"Git revert: Revert {commit.ShortSha} \"Second\" in Repo?\n\nA new commit undoes its changes. It isn't pushed.";
        await Assert.That(answers.Asked).IsEquivalentTo([question, question]);
        await Assert.That(Said(entry)).IsEqualTo("Git revert: Succeeded");
        await Assert.That(Subject(repo)).IsEqualTo("Revert \"Second\"");
        await Assert.That(File.Exists(Path.Combine(repo, "second.txt"))).IsFalse();
        await Assert.That(Unpushed(repo)).IsEqualTo(2);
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

        await Assert.That(answers.Asked.Select(_ => _.Split('\n')[0]))
            .IsEquivalentTo(Enumerable.Repeat($"Git checkout commit: Check out {initial.ShortSha} \"Initial\" in Repo, on no branch?", 2));
        await Assert.That(Said(entry)).IsEqualTo($"Git checkout {initial.ShortSha}: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(initial.Sha);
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

        await Assert.That(answers.Asked.Select(_ => _.Split('\n')[0]))
            .IsEquivalentTo(Enumerable.Repeat($"Git cherry-pick: Cherry-pick {commit.ShortSha} \"Feature\" onto main in Repo?", 2));
        await Assert.That(Said(entry)).IsEqualTo("Git cherry-pick: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("main");
        await Assert.That(Subject(repo)).IsEqualTo("Feature");
        await Assert.That(File.Exists(Path.Combine(repo, "feature.txt"))).IsTrue();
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

        await Assert.That(undone).IsTrue();
        await Assert.That(answers.Asked.Select(_ => _.Split('\n')[0]))
            .IsEquivalentTo(Enumerable.Repeat($"Git undo commit: Undo {commit.ShortSha} \"Second\" in Repo?", 2));
        await Assert.That(Said(ActionLog.Entries.Single())).IsEqualTo("Git undo commit: Succeeded");
        await Assert.That(Subject(repo)).IsEqualTo("Initial");
        await Assert.That(Scratch.Git(repo, "status", "--porcelain")).IsEqualTo("?? second.txt");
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

        await Assert.That(answers.Asked).IsEquivalentTo(Enumerable.Repeat("Delete branch: Delete branch feature?", 2));
        await Assert.That(Said(entry)).IsEqualTo("Git delete branch feature: Succeeded");
        await Assert.That(Current(clone)).IsEqualTo("main");
        await Assert.That(Scratch.Git(clone, "branch", "--list", "feature")).IsEmpty();
        await Assert.That(Scratch.Git(clone, "ls-remote", "--heads", "origin", "feature")).IsEmpty();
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

        await Assert.That(whileFetching).IsEqualTo("work");
        await Assert.That(Said(entry)).IsEqualTo("Git switch to main: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("main");
        await Assert.That(File.Exists(Path.Combine(repo, ".git", "FETCH_HEAD"))).IsFalse();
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

        await Assert.That(offered!).IsEquivalentTo(["feature"]);
        await Assert.That(answers.Asked).IsEquivalentTo(["Switch branch", "Switch branch: 1 repository has uncommitted changes"], CollectionOrdering.Matching);
        await Assert.That(Said(entry)).IsEqualTo("Git switch to feature: Succeeded");
        await Assert.That(Current(one)).IsEqualTo("feature");
        await Assert.That(Current(two)).IsEqualTo("feature");
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(two, "tracked.txt"))).IsEqualTo("changed");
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Merge main into another branch"]);
        await Assert.That(Said(entry)).IsEqualTo("Git merge main into feature: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("main");
        await Assert.That(Scratch.Git(repo, "rev-list", "--count", "feature..main")).IsEqualTo("0");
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Merge current branch into, in 2 repositories"]);
        await Assert.That(Said(entry)).IsEqualTo("Git merge into feature: Succeeded");
        foreach (var repo in new[]
                 {
                     one,
                     two
                 })
        {
            await Assert.That(Current(repo)).IsEqualTo("main");
            await Assert.That(Scratch.Git(repo, "rev-list", "--count", "feature..main")).IsEqualTo("0");
        }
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

        await Assert.That(answers.Asked).IsEquivalentTo(
            [
                "Switch branch in Repo: There is no other branch to switch to.",
                "Merge current branch into: No other branch is in every one of the 2 repositories.",
                "Merge into the branch: No branch is checked out. Check one out first."
            ],
            CollectionOrdering.Matching);
        await Assert.That(ActionLog.Entries).IsEmpty();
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
        var atHead = await Ended();
        await Assert.That(Said(atHead)).IsEqualTo("Git new branch my-feature: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("my-feature");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);

        answers.Form = Type("from initial");
        CodeMenu.NewBranch(owner, repo, "", initial);
        var atCommit = await Ended();
        await Assert.That(Said(atCommit)).IsEqualTo("Git new branch from-initial: Succeeded");
        await Assert.That(Current(repo)).IsEqualTo("from-initial");
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(initial.Sha);
        await Assert.That(answers.Asked).IsEquivalentTo(["New branch", "New branch"]);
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Rename branch", "Rename branch"]);
        await Assert.That(Said(entry)).IsEqualTo("Git rename feature to renamed: Succeeded");
        await Assert.That(Scratch.Git(repo, "branch", "--list", "feature")).IsEmpty();
        await Assert.That(Scratch.Git(repo, "branch", "--list", "renamed")).IsNotEmpty();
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

        var folder = code.At("Repo-feature");
        await Assert.That(answers.Asked).IsEquivalentTo(["Checkout in new worktree"]);
        await Assert.That(offered).IsEqualTo(folder);
        await Assert.That(Said(entry)).IsEqualTo("Git worktree for feature: Succeeded");
        await Assert.That(opened).IsEquivalentTo([folder]);
        await Assert.That(Current(folder)).IsEqualTo("feature");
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

        var folder = code.At("Repo-fix-the-login");
        await Assert.That(answers.Asked).IsEquivalentTo(["New worktree"]);
        await Assert.That(offered).IsEqualTo(folder);
        await Assert.That(said).IsEqualTo("Will make fix-the-login at the commit checked out, as a branch's name can't be fix the login.");
        await Assert.That(Said(entry)).IsEqualTo("Git worktree for fix-the-login: Succeeded");
        await Assert.That(went).IsEquivalentTo([folder]);
        await Assert.That(Current(folder)).IsEqualTo("fix-the-login");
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

        await Assert.That(Said(entry)).IsEqualTo("Git worktree for feature: Succeeded");
        await Assert.That(went).IsEquivalentTo([folder]);
        await Assert.That(Current(folder)).IsEqualTo("feature");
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Delete worktree: Delete the worktree Tree?"]);
        await Assert.That(text).IsEqualTo($"Its folder, {tree}, is deleted. It has 1 change not committed, which are lost. This can't be undone. Its branch, feature, is kept, with what is committed on it.");
        await Assert.That(went).IsEquivalentTo([repo]);
        await Assert.That(Said(entry)).IsEqualTo("Git delete worktree Tree: Succeeded");
        await Assert.That(Directory.Exists(tree)).IsFalse();
        await Assert.That(Scratch.Git(repo, "branch", "--list", "feature")).IsNotEmpty();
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

        var renamed = code.At("Renamed");
        await Assert.That(Said(entry)).IsEqualTo("Git rename worktree Tree to Renamed: Succeeded");
        await Assert.That(went).IsEquivalentTo([repo, renamed], CollectionOrdering.Matching);
        await Assert.That(Current(renamed)).IsEqualTo("feature");
        await Assert.That(Directory.Exists(tree)).IsFalse();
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

        await Assert.That(went.Select(code.Relative)).IsEquivalentTo(["Tree"]);
        await Assert.That(answers.Asked).IsEmpty();
        await Assert.That(ActionLog.Entries).IsEmpty();
        await Assert.That(Current(repo)).IsEqualTo("main");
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Remove missing worktree: Remove the missing worktree Tree?"]);
        await Assert.That(ActionLog.Entries.Select(Said)).IsEquivalentTo(["Git remove worktree Tree: Succeeded", "Git switch to feature: Succeeded"], CollectionOrdering.Matching);
        await Assert.That(went).IsEmpty();
        await Assert.That(Current(repo)).IsEqualTo("feature");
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Git tag"]);
        await Assert.That(Said(entry)).IsEqualTo("Git tag: Succeeded");
        await Assert.That(Scratch.Git(repo, "tag", "--points-at", "HEAD")).IsEqualTo("1.0.0");
        await Assert.That(Scratch.Git(repo, "ls-remote", "--tags", "origin")).Contains("refs/tags/1.0.0");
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
        var tagged = await Ended();
        await Assert.That(Said(tagged)).IsEqualTo("Git tag: Succeeded");
        await Assert.That(Scratch.Git(repo, "rev-list", "-n", "1", "v0.1")).IsEqualTo(initial.Sha);
        await Assert.That(Scratch.Git(repo, "ls-remote", "--tags", "origin")).Contains("refs/tags/v0.1");

        ActionLog.Reset();
        string? offered = null;
        answers.Form = form =>
        {
            offered = form.Controls.Find("value", true).Single().Text;
            return Task.FromResult(DialogResult.OK);
        };
        CodeMenu.DeleteCommitTag(owner, repo, Last(repo, "HEAD~1"));
        var deleted = await Ended();

        await Assert.That(answers.Asked).IsEquivalentTo(["Git tag", "Git delete tag"], CollectionOrdering.Matching);
        await Assert.That(offered).IsEqualTo("v0.1");
        await Assert.That(Said(deleted)).IsEqualTo("Git delete tag: Succeeded");
        await Assert.That(Scratch.Git(repo, "tag")).IsEmpty();
        await Assert.That(Scratch.Git(repo, "ls-remote", "--tags", "origin")).IsEmpty();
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

        await Assert.That(answers.Asked).IsEquivalentTo(["Git discard: Discard every uncommitted change, and delete untracked files, in Repo?\n\nThe files as they are now go to the Recycle Bin."]);
        await Assert.That(ActionLog.Entries).IsEmpty();
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(repo, "tracked.txt"))).IsEqualTo("changed");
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

        await Assert.That(answers.Asked.Count).IsEqualTo(2);
        await Assert.That(answers.Asked.All(_ => _.StartsWith("Git purge: "))).IsTrue();
        await Assert.That(Said(entry)).IsEqualTo("Git purge: Succeeded");
        await Assert.That(File.Exists(scratch)).IsFalse();
        await Assert.That(Directory.Exists(Path.Combine(repo, "bin"))).IsFalse();
        await Assert.That(File.Exists(Path.Combine(repo, "tracked.txt"))).IsTrue();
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

    static int Unpushed(string repo) =>
        int.Parse(Scratch.Git(repo, "rev-list", "--count", "origin/main..HEAD"));

    static async Task CommitNew(string repo, string file, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo, file), message);
        Scratch.Git(repo, "add", file);
        Scratch.Git(repo, "commit", "-m", message);
    }
}
