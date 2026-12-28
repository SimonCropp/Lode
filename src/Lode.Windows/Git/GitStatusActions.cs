/// <summary>
/// What clicking a part of the status bar's git state offers: the commits behind, to pull or
/// fetch; those ahead, to push, or, diverged, to pull then push; the changes, to commit and push
/// or discard; in a fork, those behind upstream, to sync the fork or fetch. Each asks first,
/// saying what it would do, then runs in the Actions panel, but for a push with nothing to pull
/// first once Push without asking is on.
/// </summary>
static class GitStatusActions
{
    public enum Choice
    {
        Pull,
        PullThenPush,
        Fetch,
        Push,
        Publish,
        CommitAndPush,
        Discard,
        SyncFork,
        AbortMerge
    }

    /// <summary>
    /// One way to act, as the question offers it: what it is, and a line saying what it does.
    /// </summary>
    public sealed record Option(Choice Choice, string Text, string Note);

    /// <summary>
    /// The question asked: a heading, a line under it, the ways to act, the first being the
    /// default, to show on asking, the files it is about, and a check box under it, unticked.
    /// </summary>
    public sealed record Question(string Caption, string Heading, string Text, IReadOnlyList<Option> Options, string? Details = null, string? CheckBox = null);

    /// <summary>
    /// The way picked, and whether the question's check box was ticked as it was.
    /// </summary>
    public sealed record Answer(Choice Choice, bool Checked = false);

    /// <summary>
    /// The check box under a push with nothing to pull first, which, ticked as Push is picked,
    /// turns on <see cref="Settings.PushWithoutAsking"/>.
    /// </summary>
    internal const string PushWithoutAsking = "Push without asking from now on";

    /// <summary>
    /// Asks <paramref name="question"/>, giving the way picked, or null when cancelled. Tests
    /// answer for the user.
    /// </summary>
    internal static Func<Control, Question, Answer?> Ask = AskInDialog;

    /// <summary>
    /// Acts on the part of <paramref name="state"/> clicked, in <paramref name="repo"/>: asks
    /// what to do, then does it. A part with nothing to do, no commits yet say, does nothing. A
    /// push with nothing to pull first isn't asked about once Push without asking is on. Nothing
    /// while a part clicked for <paramref name="repo"/> is still <see cref="Underway"/>, being
    /// asked about, or what was picked still running: Changes' Push… clicked twice quickly say.
    /// </summary>
    public static void Act(Control owner, GitState.PartKind part, string repo, GitState state, Settings settings) =>
        Underway.Start(nameof(GitStatusActions), [repo], () => Acting(owner, part, repo, state, settings));

    static async Task Acting(Control owner, GitState.PartKind part, string repo, GitState state, Settings settings)
    {
        // Named in the question, origin/main and upstream/main say: more git, so off the UI
        // thread.
        var (upstream, fork, merging) = await Task.Run(() => (UpstreamOf(repo), ForkParentOf(repo), GitChanges.IsMerging(repo)));
        if (owner.IsDisposed ||
            QuestionFor(part, state, upstream, fork, merging) is not { } question)
        {
            return;
        }

        if (settings.PushWithoutAsking &&
            question.CheckBox == PushWithoutAsking)
        {
            await Run(owner, Choice.Push, repo, settings);
            return;
        }

        if (Ask(owner, question) is not { } answer)
        {
            return;
        }

        // Saved at once, as Diff's options are, rather than waiting on a window to close.
        if (answer is {Choice: Choice.Push, Checked: true} &&
            question.CheckBox == PushWithoutAsking)
        {
            settings.PushWithoutAsking = true;
            settings.Save();
        }

        await Run(owner, answer.Choice, repo, settings);
    }

    /// <summary>
    /// Pulls <paramref name="repo"/> again, after the pull <paramref name="undone"/> is the line
    /// of was undone, as it would conflict, this time leaving the conflicts to be settled in
    /// Changes. Asked for there, so not asked about: Abort there puts the branch back. That line
    /// goes, as it does once resolving it is started, unless it has something to say of others
    /// too. Nothing while <see cref="Act"/> is underway for the repository.
    /// </summary>
    public static void Settle(string repo, ActionLog.Entry undone) =>
        Underway.Start(
            nameof(GitStatusActions),
            [repo],
            () =>
            {
                if (undone is
                    {
                        Conflicts.Count: 1,
                        Nexts.Count: <= 1
                    })
                {
                    ActionLog.Remove(undone);
                }

                return Start("Git pull", repo, CodeCommands.PullToSettle);
            });

    // The branch of the repository a fork was made from that Sync fork brings in, upstream/main
    // say, or just upstream where it has no HEAD recorded. Null for a repository that isn't a
    // fork.
    static string? ForkParentOf(string repo)
    {
        if (!CodeCommands.IsFork(repo))
        {
            return null;
        }

        if (CodeCommands.RecordedDefaultBranch(repo, Cancel.None, "upstream") is { } branch)
        {
            return $"upstream/{branch}";
        }

        return "upstream";
    }

    static string UpstreamOf(string repo)
    {
        var result = CodeCommands.Git(repo, "rev-parse", "--abbrev-ref", "--symbolic-full-name", "@{upstream}");
        if (result is {Succeeded: true, Output.Length: > 0})
        {
            return result.Output;
        }

        return "the branch it tracks";
    }

    /// <summary>
    /// What clicking <paramref name="part"/> asks, for a branch tracking
    /// <paramref name="upstream"/>, in a fork made from <paramref name="fork"/>, upstream/main
    /// say, where it is one, <paramref name="merging"/> where it is part way through a merge, as
    /// Changes settles one. Null for a part with nothing to do.
    /// </summary>
    internal static Question? QuestionFor(GitState.PartKind part, GitState state, string upstream, string? fork = null, bool merging = false)
    {
        var branch = state.Branch ?? "this commit";
        return part switch
        {
            GitState.PartKind.Behind when state.Behind > 0 => BehindQuestion(state, branch, upstream, fork),
            GitState.PartKind.Ahead when state.Ahead > 0 => AheadQuestion(state, branch, upstream, fork),
            GitState.PartKind.Changes when state.Changes > 0 => ChangesQuestion(state, branch, merging),
            GitState.PartKind.Unpublished when state is {Unpublished: true, Branch: not null} => PublishQuestion(state, branch),
            GitState.PartKind.ForkBehind when state.ForkBehind > 0 => ForkQuestion(state, branch, fork ?? "upstream"),
            _ => null
        };
    }

    // Sync fork does what GitHub Desktop's Fetch origin, Update from upstream and Push origin do.
    // Detached, there is no branch to bring upstream's commits into, nor to push.
    static Question ForkQuestion(GitState state, string branch, string fork)
    {
        var heading = $"{branch} is {GitState.CountOf(state.ForkBehind, "commit")} behind {fork}";
        var fetch = FetchOption(branch, "origin", fork);
        if (state.Branch == null)
        {
            return new("Git sync fork", heading, "As of the last fetch. Check out a branch to bring them into it.", [fetch]);
        }

        var note = $"Fetch origin and upstream, bring {fork} into {branch}, merging where {branch} has commits of its own, and push {branch} to origin.";
        if (state.Changes > 0)
        {
            note += " Uncommitted changes stay, unless git would have to overwrite any, when nothing is merged.";
        }

        return new(
            "Git sync fork",
            heading,
            "As of the last fetch.",
            [
                new(Choice.SyncFork, "Sync fork", note),
                fetch
            ]);
    }

    static Question BehindQuestion(GitState state, string branch, string upstream, string? fork)
    {
        // Pull fetches first, so takes whatever origin has as it runs, not only what the last
        // fetch counted.
        var commits = GitState.CountOf(state.Behind, "commit");
        var pullNote = $"Fetch, then bring {upstream} into {branch}: the {commits} known now, and any since.";
        if (state.Ahead > 0)
        {
            pullNote = $"Fetch, then bring {upstream} into {branch}, merging or rebasing as your git config says: the {commits} known now, and any since. Should they conflict, nothing is pulled.";
        }

        if (state.Changes > 0)
        {
            pullNote += " Uncommitted changes stay, unless git would have to overwrite any, when nothing is pulled.";
        }

        List<Option> options = [new(Choice.Pull, "Pull", pullNote)];
        if (state.Ahead > 0)
        {
            options.Add(new(Choice.PullThenPush, "Pull, then push", $"Then send the {GitState.CountOf(state.Ahead, "commit")} here to {upstream}."));
        }

        options.Add(FetchOption(branch, upstream, fork));
        return new(
            "Git pull",
            Heading(state, branch, upstream),
            Diverged(state, upstream),
            options);
    }

    static Question AheadQuestion(GitState state, string branch, string upstream, string? fork)
    {
        var commits = GitState.CountOf(state.Ahead, "commit");
        var uncommitted = "";
        if (state.Changes > 0)
        {
            uncommitted = "Uncommitted changes aren't pushed: commit them first.";
        }

        if (state.Behind > 0)
        {
            return new(
                "Git push",
                Heading(state, branch, upstream),
                $"{Diverged(state, upstream)} {uncommitted}".Trim(),
                [
                    new(
                        Choice.PullThenPush,
                        "Pull, then push",
                        $"{upstream} would refuse the push while it has commits {branch} hasn't: bring those in first, then send the {commits}. Should they conflict, nothing is pulled or pushed."),
                    FetchOption(branch, upstream, fork)
                ]);
        }

        // The one question that can go unasked, as there is nothing to choose between.
        return new(
            "Git push",
            Heading(state, branch, upstream),
            uncommitted,
            [new(Choice.Push, "Push", $"Send the {commits} to {upstream}.")],
            CheckBox: PushWithoutAsking);
    }

    // Always asked, Push without asking or not: it makes a branch on origin, not only sends
    // commits to one there already.
    static Question PublishQuestion(GitState state, string branch)
    {
        var text = "Origin hasn't got it, nor does it track a branch there.";
        if (state.Changes > 0)
        {
            text += " Uncommitted changes aren't pushed: commit them first.";
        }

        return new(
            "Git push",
            $"{branch} isn't published yet",
            text,
            [new(Choice.Publish, "Publish", $"Push {branch} to origin, as origin/{branch}, which it tracks from then on.")]);
    }

    static Question ChangesQuestion(GitState state, string branch, bool merging)
    {
        var untracked = state.Files.Count(_ => _.Change == GitChange.Untracked);
        var conflicted = state.Files.Count(_ => _.Change == GitChange.Conflicted);
        var options = new List<Option>();

        // Push adds every change before it commits, new files included, as the Changes pane
        // commits them, though not what git ignores, which isn't a change at all. Detached,
        // nowhere to push; with files in conflict, Push refuses.
        if (state.Branch != null &&
            conflicted == 0)
        {
            var note = "Commit every change, with a message you give, and push.";
            if (untracked > 0)
            {
                note = "Commit every change, new files included, with a message you give, and push.";
            }

            options.Add(new(Choice.CommitAndPush, "Commit and push…", note));
        }

        // Aborted as Changes' bar aborts it.
        var text = "";
        if (merging)
        {
            options.Add(new(Choice.AbortMerge, "Abort merge…", "Put the branch and its files back as they were before the merge began. Asks again first."));
            text = "Part way through a merge: commit it in Changes, or abort it.";
            if (conflicted > 0)
            {
                text = $"Part way through a merge, with {GitState.CountOf(conflicted, "file")} in conflict: settle them in Changes and commit it, or abort it.";
            }
        }

        options.Add(new(Choice.Discard, "Discard…", "Undo every uncommitted change, and delete the files git doesn't track, the files as they are going to the Recycle Bin first. Asks again first."));
        var where = $"on {branch}";
        if (state.Branch == null)
        {
            where = "here";
        }

        return new(
            "Uncommitted changes",
            $"{GitState.CountOf(state.Changes, "uncommitted change")} {where}",
            text,
            options,
            FileList(state.Files));
    }

    // A fork's fetch learns what upstream has too.
    static Option FetchOption(string branch, string upstream, string? fork)
    {
        if (fork != null)
        {
            return new(Choice.Fetch, "Fetch", $"See what origin and upstream have now, without changing {branch}.");
        }

        var remote = upstream;
        var slash = upstream.IndexOf('/');
        if (slash > 0)
        {
            remote = upstream[..slash];
        }

        return new(Choice.Fetch, "Fetch", $"See what {remote} has now, without changing {branch}.");
    }

    static string Heading(GitState state, string branch, string upstream)
    {
        if (state is {Ahead: > 0, Behind: > 0})
        {
            return $"{branch} has diverged from {upstream}";
        }

        if (state.Behind > 0)
        {
            return $"{branch} is {GitState.CountOf(state.Behind, "commit")} behind {upstream}";
        }

        return $"{branch} is {GitState.CountOf(state.Ahead, "commit")} ahead of {upstream}";
    }

    // Counts are as of the last fetch: origin may have more since.
    static string Diverged(GitState state, string upstream)
    {
        if (state is {Ahead: > 0, Behind: > 0})
        {
            return $"{GitState.CountOf(state.Ahead, "commit")} here aren't on {upstream}, and {GitState.CountOf(state.Behind, "commit")} there aren't here, as of the last fetch.";
        }

        return "As of the last fetch.";
    }

    // A line for each file, what has become of it then where it is, up to a screenful.
    const int listed = 30;

    internal static string FileList(IReadOnlyList<GitFile> files)
    {
        var lines = files
            .Take(listed)
            .Select(_ => $"{_.Change}: {_.Path}")
            .ToList();
        if (files.Count > listed)
        {
            lines.Add($"and {files.Count - listed} more");
        }

        return string.Join('\n', lines);
    }

    static Answer? AskInDialog(Control owner, Question question)
    {
        var buttons = question.Options
            .Select(_ => (_.Choice, Button: new TaskDialogCommandLinkButton(_.Text, _.Note)))
            .ToList();
        var page = new TaskDialogPage
        {
            Caption = question.Caption,
            Heading = question.Heading,
            Text = question.Text,
            AllowCancel = true,
            DefaultButton = buttons[0].Button
        };
        foreach (var (_, button) in buttons)
        {
            page.Buttons.Add(button);
        }

        page.Buttons.Add(TaskDialogButton.Cancel);
        if (question.Details != null)
        {
            page.Expander = new(question.Details)
            {
                CollapsedButtonText = "Show the changes",
                ExpandedButtonText = "Hide the changes"
            };
        }

        if (question.CheckBox != null)
        {
            page.Verification = new(question.CheckBox);
        }

        var answer = MessageBoxes.ShowDialog(owner, page);
        foreach (var (choice, button) in buttons)
        {
            if (answer == button)
            {
                return new(choice, page.Verification?.Checked == true);
            }
        }

        return null;
    }

    // Each in the Actions panel, done once its entry has ended. Committing and discarding ask as
    // they do from the right-click menu: for the message, and whether to discard, the whole
    // repository, the files as they are going to the Recycle Bin. Aborting a merge asks as
    // Changes' Abort merge does.
    static Task Run(Control owner, Choice choice, string repo, Settings settings)
    {
        switch (choice)
        {
            case Choice.Pull:
                return Start("Git pull", repo, CodeCommands.Pull);
            case Choice.PullThenPush:
                return Start("Git pull and push", repo, CodeCommands.PullThenPush);
            case Choice.Fetch:
                return Start("Git fetch", repo, CodeCommands.Fetch);
            case Choice.Push:
                return Start("Git push", repo, CodeCommands.PushCommits);
            case Choice.Publish:
                // Push with nothing to commit publishes a branch tracking none.
                return Start("Git push", repo, (repos, progress, cancel) => CodeCommands.Push(repos, null, progress, cancel));
            case Choice.CommitAndPush:
                return CodeMenu.Push(owner, [repo], settings);
            case Choice.Discard:
                return CodeMenu.Discard(owner, [repo], settings.CodeDirectory);
            case Choice.SyncFork:
                return Start("Git sync fork", repo, CodeCommands.SyncFork);
            case Choice.AbortMerge:
                if (ChangesPane.AskAbort(owner, "merge") == DialogResult.OK)
                {
                    return Start(
                        "Git abort merge",
                        repo,
                        (repos, progress, cancel) => CodeCommands.ForEach(repos, progress, cancel, _ => GitChanges.Abort(_, cancel)));
                }

                return Task.CompletedTask;
        }

        return Task.CompletedTask;
    }

    static Task Start(string title, string repo, Func<IReadOnlyList<string>, IProgress<string>?, Cancel, Task<List<CodeCommands.RepoResult>>> command) =>
        ActionLog.Run(
            title,
            [repo],
            async (progress, cancel) =>
            {
                var results = await command([repo], progress, cancel);
                // Before the entry ends, which has the windows read the states again: the watch
                // may not have heard of it yet, and the state would still be fresh.
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome(results);
            });

    /// <summary>
    /// What is asked of a branch tracking none: to push it, then create the pull request, as
    /// GitHub Desktop asks to publish one first.
    /// </summary>
    public static Question PushFirstQuestion(string branch, GitState state, RemoteSite site)
    {
        var name = site.PullRequestName;
        var text = $"A {name} is made from a branch origin has.";
        if (state.Changes > 0)
        {
            text += " Uncommitted changes aren't pushed: commit them first.";
        }

        return new(
            $"Create {name}",
            $"{branch} isn't on origin yet",
            text,
            [
                new(
                    Choice.Push,
                    $"Push, then create the {name}",
                    $"Publish {branch} to origin, as origin/{branch}, which it tracks from then on, then open the page on {site.Name} to create the {name}.")
            ]);
    }
}
