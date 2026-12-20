using static CodeCommandsTests;

/// <summary>
/// A push refused as the branch it goes to has commits the branch here hasn't: what is learnt and
/// said of it, and pulling, then pushing, offered of it, against throwaway repositories in the
/// temp folder.
/// </summary>
public class GitPushTests
{
    // A clone with a commit of its own, its origin with one it hasn't got, nor has fetched.
    static async Task<string> Diverged(Scratch code, string name = "Repo")
    {
        var repo = code.CreateRepo(name);
        Scratch.Git(repo, "config", "pull.rebase", "false");
        var other = code.Clone(name, $"{name}Other");
        await CommitNew(other, "theirs.txt", "Theirs");
        Scratch.Git(other, "push");
        await CommitNew(repo, "ours.txt", "Ours");
        return repo;
    }

    static async Task CommitNew(string repo, string file, string message)
    {
        await File.WriteAllTextAsync(Path.Combine(repo, file), message);
        Scratch.Git(repo, "add", file);
        Scratch.Git(repo, "commit", "-m", message);
    }

    static (int Ahead, int Behind) Apart(string repo)
    {
        var state = GitState.FromGit(repo, Cancel.None)!;
        return (state.Ahead, state.Behind);
    }

    // What origin has is fetched, so the status bar and Changes know of it, and said in place of
    // git's hints. Nothing is pulled, and it is the branch refused. Pushed by the status bar, or
    // by Push, which names origin, with commits origin has that were not known here, or were.
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    [Arguments(false, true)]
    public async Task ARefusedPushLearnsWhyAndSaysIt(bool fromStatusBar, bool fetched)
    {
        using var code = new Scratch();
        var repo = await Diverged(code);
        var head = Scratch.Git(repo, "rev-parse", "HEAD");
        var why = "fetch first";
        if (fetched)
        {
            Scratch.Git(repo, "fetch");
            why = "non-fast-forward";
        }

        List<CodeCommands.RepoResult> results;
        if (fromStatusBar)
        {
            results = await CodeCommands.PushCommits([repo]);
        }
        else
        {
            results = await CodeCommands.Push([repo], null);
        }

        var result = results.Single();
        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Refused).IsEqualTo("main");
        var lines = result.Output.Split('\n');
        await Assert.That(lines.Length).IsEqualTo(4);
        await Assert.That(lines[0]).IsEqualTo("origin/main has 1 commit main hasn't, so it refused the push.");
        await Assert.That(lines[1]).IsEqualTo("Pull, then push again.");
        await Assert.That(lines[2]).StartsWith("To ");
        await Assert.That(lines[3]).StartsWith("! [rejected]");
        await Assert.That(lines[3]).EndsWith($"main -> main ({why})");
        await Assert.That(Apart(repo)).IsEqualTo((1, 1));
        await Assert.That(Scratch.Git(repo, "rev-parse", "HEAD")).IsEqualTo(head);
    }

    // What was committed on the way is said too, and is still there to be pushed.
    [Test]
    public async Task ARefusedPushKeepsWhatItCommitted()
    {
        using var code = new Scratch();
        var repo = await Diverged(code);
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "changed");

        var result = (await CodeCommands.Push([repo], "Tidy up")).Single();

        await Assert.That(result.Refused).IsEqualTo("main");
        await Assert.That(result.Output).Contains("Tidy up");
        await Assert.That(result.Output).Contains("origin/main has 1 commit main hasn't");
        await Assert.That(Apart(repo)).IsEqualTo((2, 1));
    }

    // Under another name on origin, it is that which is said to have them.
    [Test]
    public async Task ARefusedPushToABranchOfAnotherName()
    {
        using var code = new Scratch();
        var repo = await Diverged(code);
        Scratch.Git(repo, "branch", "--move", "main", "mine");
        Scratch.Git(repo, "config", "push.default", "upstream");

        var result = (await CodeCommands.PushCommits([repo])).Single();

        await Assert.That(result.Refused).IsEqualTo("mine");
        await Assert.That(result.Output).StartsWith("origin/main has 1 commit mine hasn't, so it refused the push.");
    }

    // One failing for anything else is left as git says it, as pulling wouldn't settle it: origin
    // not there, or its hook refusing it.
    [Test]
    [Arguments("gone")]
    [Arguments("hook")]
    public async Task APushFailingOtherwiseIsNotRefused(string how)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "ours.txt", "Ours");
        if (how == "gone")
        {
            Scratch.Git(repo, "remote", "set-url", "origin", code.At("missing.git"));
        }
        else
        {
            var hooks = Directory.CreateDirectory(Path.Combine(code.Origin("Repo"), "hooks")).FullName;
            await File.WriteAllTextAsync(Path.Combine(hooks, "pre-receive"), "#!/bin/sh\nexit 1\n");
        }

        var result = (await CodeCommands.PushCommits([repo])).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Refused).IsNull();
    }

    // Nor one a pull brings nothing in for: a branch tracking none, its name taken on origin, one
    // pulled from elsewhere than it is pushed to, or another branch than the one checked out.
    [Test]
    [Arguments("tracking none")]
    [Arguments("pushed elsewhere")]
    [Arguments("another branch")]
    public async Task ARefusalAPullWouldNotSettleIsLeftAsGitSaysIt(string how)
    {
        using var code = new Scratch();
        var repo = await Diverged(code);
        switch (how)
        {
            case "tracking none":
                Scratch.Git(repo, "branch", "--unset-upstream");
                break;
            case "pushed elsewhere":
                Scratch.Git(repo, "remote", "add", "mine", code.Origin("Repo"));
                Scratch.Git(repo, "config", "branch.main.pushRemote", "mine");
                break;
            default:
                Scratch.Git(repo, "config", "push.default", "matching");
                Scratch.Git(repo, "switch", "-c", "feature", "HEAD~1");
                Scratch.Git(repo, "push", "-u", "origin", "feature");
                await CommitNew(repo, "feature.txt", "Feature");
                break;
        }

        // Push publishes a branch tracking none; the rest push as git's config says.
        List<CodeCommands.RepoResult> results;
        if (how == "tracking none")
        {
            results = await CodeCommands.Push([repo], null);
        }
        else
        {
            results = await CodeCommands.PushCommits([repo]);
        }

        var result = results.Single();
        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Refused).IsNull();
        await Assert.That(result.Output).Contains("! [rejected]");
        await Assert.That(result.Output).Contains("hint:");
    }

    // Only a line of the branch, refused at what it tracks, for the commits that has.
    [Test]
    [Arguments("! [rejected]          main -> main (fetch first)", true)]
    [Arguments("! [rejected] main -> main (non-fast-forward)", true)]
    [Arguments("! [rejected] other -> other (fetch first)", false)]
    [Arguments("! [rejected] main -> other (fetch first)", false)]
    [Arguments("! [rejected] main -> main (stale info)", false)]
    [Arguments("! [rejected] main -> main (atomic push failed)", false)]
    [Arguments("! [remote rejected] main -> main (pre-receive hook declined)", false)]
    [Arguments("error: failed to push some refs to 'origin'", false)]
    public async Task Refusals(string line, bool refusal) =>
        await Assert.That(GitPush.IsRefusal(line, "main", "refs/heads/main")).IsEqualTo(refusal);

    static CodeCommands.RepoResult Result(string name, string? refused = null, bool succeeded = false) =>
        new($@"C:\Code\{name}", succeeded, "")
        {
            Refused = refused
        };

    // Why, rather than only that it failed, with how many of several it goes for, and what to do
    // about it. One that failed otherwise offers nothing.
    [Test]
    public Task OutcomeSaysToPullFirst()
    {
        var refused = Result("One", "main");
        var failed = Result("Two");
        var done = Result("Three", succeeded: true);
        (string Results, CodeCommands.RepoResult[] Of)[] outcomes =
        [
            ("one refused", [refused]),
            ("one refused, one done", [refused, done]),
            ("one refused, one failed, one done", [refused, failed, done]),
            ("one failed", [failed]),
            ("one done", [done])
        ];

        return Verify(outcomes.ToDictionary(_ => _.Results, _ => Outcome(_.Of)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  one refused: {
                    Summary: Refused: pull first,
                    Next: Pull, then push
                  },
                  one refused, one done: {
                    Summary: 1 of 2 refused: pull first,
                    Next: Pull, then push
                  },
                  one refused, one failed, one done: {
                    Summary: 2 of 3 failed, 1 to pull first,
                    Next: Pull, then push
                  },
                  one failed: {
                    Summary: 1 of 1 failed
                  },
                  one done: {
                    Summary: Done
                  }
                }
                """);

        static object Outcome(CodeCommands.RepoResult[] results)
        {
            var outcome = CodeCommands.GitOutcome(results);
            return new
            {
                outcome.Summary,
                Next = outcome.Nexts.SingleOrDefault()?.Text
            };
        }
    }

    // A while after it was refused, another branch can be checked out, which is not what was to
    // be pushed: it is left.
    [Test]
    public async Task PullThenPushLeavesAnotherBranch()
    {
        using var code = new Scratch();
        var repo = await Diverged(code);
        var refused = await CodeCommands.PushCommits([repo]);
        Scratch.Git(repo, "switch", "-c", "feature");
        var origin = Scratch.Git(code.Origin("Repo"), "for-each-ref");

        var result = (await CodeCommands.PullThenPush(refused)).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).IsEqualTo("main, whose push was refused, isn't checked out any more, so nothing was pulled or pushed.");
        await Assert.That(Scratch.Git(code.Origin("Repo"), "for-each-ref")).IsEqualTo(origin);
    }

    // Part way through a rebase no branch is checked out, so it is the rebase that is said.
    [Test]
    public async Task PullThenPushLeavesARebaseNotFinished()
    {
        using var code = new Scratch();
        var repo = await Diverged(code);
        var refused = await CodeCommands.PushCommits([repo]);
        await File.WriteAllTextAsync(Path.Combine(repo, "theirs.txt"), "conflicting");
        Scratch.Git(repo, "add", "theirs.txt");
        Scratch.Git(repo, "commit", "-m", "Conflicting");
        CodeCommands.Git(repo, "rebase", "origin/main");

        var result = (await CodeCommands.PullThenPush(refused)).Single();

        await Assert.That(result.Succeeded).IsFalse();
        await Assert.That(result.Output).StartsWith("It is part way through a rebase, so nothing was pulled or pushed.");
        await Assert.That(CodeCommands.Unfinished(repo)).IsEqualTo("rebase");
    }

    // Offered of those refused, not of the one that went, nor the one that failed otherwise. Once
    // started, its entry takes the place of the one refused, and it starts only the once.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [LastInTheWindowsLane]
    public async Task PullThenPushTakesTheRefusedPushsPlace()
    {
        using var code = new Scratch();
        var refused = await Diverged(code, "Refused");
        var gone = code.CreateRepo("Gone");
        Scratch.Git(gone, "remote", "set-url", "origin", code.At("missing.git"));
        var fine = code.CreateRepo("Fine");
        await CommitNew(fine, "ours.txt", "Ours");
        try
        {
            var push = await ActionLog.Run(
                "Git push",
                [code.Root],
                async (progress, cancel) => CodeCommands.GitOutcome(await CodeCommands.Push([refused, gone, fine], null, progress, cancel)));
            await Assert.That(push.Summary).IsEqualTo("2 of 3 failed, 1 to pull first");

            var next = push.Nexts.Single();
            push.StartNext(next);
            push.StartNext(next);
            var pull = ActionLog.Entries.Single();
            await Pump.Until(() => pull.State != ActionLog.State.Running);

            await Assert.That(pull.Title).IsEqualTo("Git pull and push");
            await Assert.That(pull.Folders).IsEquivalentTo([refused]);
            await Assert.That(pull.State).IsEqualTo(ActionLog.State.Succeeded);
            await Assert.That(pull.Nexts).IsEmpty();
            await Assert.That(Apart(refused)).IsEqualTo((0, 0));
            await Assert.That(Scratch.Git(code.Origin("Refused"), "log", "--format=%s", "--no-merges", "main").Split('\n'))
                .IsEquivalentTo(["Ours", "Theirs", "Initial"]);
        }
        finally
        {
            ActionLog.Reset();
        }
    }

    // Known already to have diverged, origin would refuse the push: Push asks what the status
    // bar's commits ahead ask, rather than whether to push. Only ahead, it asks whether to push.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [LastInTheWindowsLane]
    [Arguments(1)]
    [Arguments(0)]
    public async Task PushKnownToBeRefusedAsksToPullFirst(int behind)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        using var owner = new Control();
        var ask = GitStatusActions.Ask;
        var showing = MessageBoxes.Showing;
        var asked = new List<string>();
        GitStatusActions.Ask = (_, question) =>
        {
            asked.Add($"{question.Heading}: {question.Options[0].Text}");
            return null;
        };
        MessageBoxes.Showing = (_, text, _, _, _, _) =>
        {
            asked.Add(text.Split('\n')[0]);
            return DialogResult.Cancel;
        };
        GitCache.Watch(code.Root);
        try
        {
            await KnownAs(
                repo,
                () => new("main", "abc1234", 2, behind, [])
                {
                    UpstreamName = "origin/main"
                });

            await CodeMenu.Push(owner, [repo], new()
            {
                CodeDirectory = code.Root
            });
            await Pump.Until(() => asked.Count > 0);

            var expected = "Push Repo to origin?";
            if (behind > 0)
            {
                expected = "main has diverged from origin/main: Pull, then push";
            }

            await Assert.That(asked).IsEquivalentTo([expected]);
        }
        finally
        {
            GitCache.LetGo(code.Root);
            GitStatusActions.Ask = ask;
            MessageBoxes.Showing = showing;
        }
    }

    // The Git menu's Push, with nothing to commit, asks whether to push, but not once Push without
    // asking is on: it pushes.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [LastInTheWindowsLane]
    public async Task GitMenuPushWithoutAsking()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "ours.txt", "Ours");
        using var owner = new Control();
        var showing = MessageBoxes.Showing;
        var asked = new List<string>();
        MessageBoxes.Showing = (_, text, _, _, _, _) =>
        {
            asked.Add(text.Split('\n')[0]);
            return DialogResult.Cancel;
        };
        try
        {
            await CodeMenu.Push(
                owner,
                [repo],
                new()
                {
                    CodeDirectory = code.Root,
                    PushWithoutAsking = true
                });

            await Assert.That(asked).IsEmpty();
            await Assert.That(ActionLog.Entries.Select(_ => $"{_.Title}: {_.State}")).IsEquivalentTo(["Git push: Succeeded"]);
            await Assert.That(Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s", "main")).IsEqualTo("Ours");
        }
        finally
        {
            MessageBoxes.Showing = showing;
            ActionLog.Reset();
        }
    }

    // The status bar's commits ahead, with nothing to pull first, ask whether to push, with Push
    // without asking from now on under it. Ticked as Push is picked, it pushes, and is noted, so
    // the next push goes without asking. Diverged, it still asks, as it has to pull first.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [LastInTheWindowsLane]
    public async Task PushWithoutAskingFromNowOn()
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "first.txt", "First");
        using var owner = new Control();
        var settings = new Settings
        {
            CodeDirectory = code.Root
        };
        var asked = new List<string>();
        GitStatusActions.Answer? answer = null;
        var ask = GitStatusActions.Ask;
        GitStatusActions.Ask = (_, question) =>
        {
            asked.Add($"{question.Heading}: {string.Join(", ", question.Options.Select(_ => _.Text))} [{question.CheckBox}]");
            return answer;
        };
        try
        {
            // Cancelled, nothing is noted, nor pushed.
            GitStatusActions.Act(owner, GitState.PartKind.Ahead, repo, GitState.FromGit(repo, Cancel.None)!, settings);
            await Pump.Until(() => asked.Count == 1);
            var cancelled = settings.PushWithoutAsking;

            answer = new(GitStatusActions.Choice.Push, Checked: true);
            await Push();
            var ticked = settings.PushWithoutAsking;
            await CommitNew(repo, "second.txt", "Second");
            await Push();

            answer = null;
            var other = await Diverged(code, "Other");
            Scratch.Git(other, "fetch");
            GitStatusActions.Act(owner, GitState.PartKind.Ahead, other, GitState.FromGit(other, Cancel.None)!, settings);
            await Pump.Until(() => asked.Count == 3);

            await Assert.That(cancelled).IsFalse();
            await Assert.That(ticked).IsTrue();
            await Assert.That(asked).IsEquivalentTo(
                [
                    "main is 1 commit ahead of origin/main: Push [Push without asking from now on]",
                    "main is 1 commit ahead of origin/main: Push [Push without asking from now on]",
                    "main has diverged from origin/main: Pull, then push, Fetch []"
                ],
                CollectionOrdering.Matching);
            await Assert.That(ActionLog.Entries.Select(_ => $"{_.Title}: {_.State}")).IsEquivalentTo(["Git push: Succeeded", "Git push: Succeeded"]);
            await Assert.That(Scratch.Git(code.Origin("Repo"), "log", "--format=%s", "main").Split('\n'))
                .IsEquivalentTo(["Second", "First", "Initial"], CollectionOrdering.Matching);
        }
        finally
        {
            GitStatusActions.Ask = ask;
            ActionLog.Reset();
        }

        // Pushed from the commits ahead, as the status bar has them, once the push has ended.
        Task Push()
        {
            var count = ActionLog.Entries.Count;
            GitStatusActions.Act(owner, GitState.PartKind.Ahead, repo, GitState.FromGit(repo, Cancel.None)!, settings);
            return Pump.Until(() => ActionLog.Entries.Count > count &&
                                    ActionLog.Entries[^1].State != ActionLog.State.Running);
        }
    }

    // The commits ahead clicked again before the first click's push has ended, Changes' Push…
    // clicked twice quickly say, does nothing: asked once, if asked at all, and pushed once,
    // rather than a second push as the first runs, which fails. Once it has ended, a click acts
    // again.
    [Test]
    [WindowThread]
    [NotInParallel("windows")]
    [LastInTheWindowsLane]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ClickedTwiceQuicklyPushesOnce(bool withoutAsking)
    {
        using var code = new Scratch();
        var repo = code.CreateRepo("Repo");
        await CommitNew(repo, "ours.txt", "Ours");
        using var owner = new Control();
        var settings = new Settings
        {
            CodeDirectory = code.Root,
            PushWithoutAsking = withoutAsking
        };
        var asked = 0;
        var ask = GitStatusActions.Ask;
        GitStatusActions.Ask = (_, _) =>
        {
            asked++;
            return new(GitStatusActions.Choice.Push);
        };
        try
        {
            var state = GitState.FromGit(repo, Cancel.None)!;
            GitStatusActions.Act(owner, GitState.PartKind.Ahead, repo, state, settings);
            GitStatusActions.Act(owner, GitState.PartKind.Ahead, repo, state, settings);
            await Pump.Until(() => ActionLog.Entries.Count > 0 &&
                                   ActionLog.Entries.All(_ => _.State != ActionLog.State.Running));
            var once = ActionLog.Entries.Select(_ => $"{_.Title}: {_.State}").ToList();
            var askedOnce = asked;

            GitStatusActions.Act(owner, GitState.PartKind.Ahead, repo, state, settings);
            await Pump.Until(() => ActionLog.Entries.Count > 1 &&
                                   ActionLog.Entries[^1].State != ActionLog.State.Running);

            await Assert.That(once).IsEquivalentTo(["Git push: Succeeded"]);
            await Assert.That(askedOnce).IsEqualTo(withoutAsking ? 0 : 1);
            await Assert.That(Scratch.Git(code.Origin("Repo"), "log", "-1", "--format=%s", "main")).IsEqualTo("Ours");
        }
        finally
        {
            GitStatusActions.Ask = ask;
            ActionLog.Reset();
        }
    }
}
