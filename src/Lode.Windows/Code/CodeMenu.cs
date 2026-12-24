/// <summary>
/// The right-click entries for folders under the code folder: git fetch, pull, sync fork, switch
/// branch, switch to the default branch, update from it, merge, merge current branch into another, squash and merge, rebase, clean up branches, push, tag, discard and purge across their repositories, Update NuGets and Update npm packages (optionally
/// then building), Preview NuGet updates, and, for a repository, Exclude from package updates. With several folders selected, each command takes in all of them at once,
/// as one entry in the actions panel. Each runs in the background and shows in the actions panel under the tree, without
/// holding up the rest of Lode. Push, discard and purge ask first, and Clean up branches and Preview NuGet updates ask which.
/// </summary>
static class CodeMenu
{
    const string defaultCommitMessage = "refs or cleanup";

    /// <summary>
    /// Shows one of the menu's dialogs over <paramref name="owner"/>, a branch, tag or name to
    /// pick, and says how it was closed. Tests answer for the user, filling it in as they would.
    /// </summary>
    internal static Func<Form, Control, Task<DialogResult>> ShowingForm = (form, owner) => form.ShowDialogAsync(owner);

    /// <summary>
    /// The entries for the folders, after a separator, or none unless every one is under the
    /// code folder. Switch to default branch is left off when every repository is on it, Push
    /// when every one has nothing to push, and Discard when every one has nothing uncommitted,
    /// as <paramref name="stateOf"/> has it, which gives a repository's state where it has been
    /// read. Sync fork only where there may be a fork: a repository with an upstream remote, or a
    /// folder holding repositories. Tag only for repositories, not a folder holding them. Update
    /// from default branch goes with Switch to default branch, and Merge, Squash and merge and
    /// Rebase are for one repository only, as they pick another of its branches. Merge current
    /// branch into picks one every repository has. Exclude from package updates only for
    /// repositories themselves, not a folder in one.
    /// Deleting a tag is History's, on the commit picked.
    /// </summary>
    public static List<QuickMenu.Command?> Commands(Control owner, Settings settings, IReadOnlyList<string> folders, Func<string, GitState?>? stateOf = null)
    {
        if (folders.Count == 0 ||
            !folders.All(settings.IsCode))
        {
            return [];
        }

        // Each folder's repository. A folder in none acts on every repository below it, which
        // there is no telling about without reading them, so everything is offered.
        var repos = folders
            .Select(_ => CodeCommands.RepoContaining(_, settings.CodeDirectory ?? _))
            .ToList();
        var allInRepos = repos.All(_ => _ != null);
        List<RepoFacts> facts = [];
        if (allInRepos)
        {
            facts = [.. repos.Select(_ => FactsOf(_!, stateOf))];
        }

        var onDefault = allInRepos &&
                        facts.All(_ => _.OnDefault);
        var nothingToPush = allInRepos &&
                            stateOf != null &&
                            repos.All(_ => stateOf(_!) is {NothingToPush: true});
        // Discard resets what is tracked and deletes what is new but not ignored: the files the
        // state lists.
        var nothingToDiscard = allInRepos &&
                               stateOf != null &&
                               repos.All(_ => stateOf(_!) is {Changes: 0});

        List<QuickMenu.Command?> commands =
        [
            null,
            Once("gitFetch", folders, () => Fetch(folders, settings.CodeDirectory)),
            Once("gitPull", folders, () => Pull(folders, settings.CodeDirectory))
        ];

        // A folder only holding repositories may hold forks.
        if (!allInRepos ||
            facts.Any(_ => _.Fork))
        {
            commands.Add(Once("gitSyncFork", folders, () => SyncFork(folders, settings.CodeDirectory)));
        }

        commands.Add(Once("gitSwitchBranch", folders, () => SwitchBranches(owner, folders, settings.CodeDirectory), "Git switch branch…"));

        if (!onDefault)
        {
            var defaultName = "";
            if (allInRepos)
            {
                defaultName = DefaultNames(facts.Select(_ => _.DefaultName));
            }

            commands.Add(WithSuffix(Once("gitSwitchToDefault", folders, () => SwitchToDefaultBranch(folders, settings.CodeDirectory)), defaultName));
            commands.Add(WithSuffix(Once("gitUpdateFromDefault", folders, () => UpdateFromDefault(folders, settings.CodeDirectory)), defaultName));
        }

        // Another branch is picked of one repository's, so these are for one repository only,
        // but for Merge current branch into, which picks one every repository has.
        var single = allInRepos &&
                     repos.Count == 1;
        if (single)
        {
            commands.Add(Once("gitMerge", folders, () => MergeBranch(owner, repos[0]!, GitMerging.Kind.Merge), "Git merge into current branch…"));
        }

        commands.Add(Once("gitMergeInto", folders, () => MergeIntoAll(owner, folders, settings.CodeDirectory), "Git merge current branch into…"));
        if (single)
        {
            var repo = repos[0]!;
            commands.AddRange(
            [
                Once("gitSquashMerge", folders, () => MergeBranch(owner, repo, GitMerging.Kind.Squash), "Git squash and merge into current branch…"),
                Once("gitRebase", folders, () => MergeBranch(owner, repo, GitMerging.Kind.Rebase), "Git rebase current branch…")
            ]);
        }

        commands.Add(Once("gitCleanUpBranches", folders, () => CleanUpBranches(owner, settings, folders), "Git clean up branches…"));

        if (!nothingToPush)
        {
            commands.Add(Once("gitPush", folders, () => Push(owner, folders, settings), "Git push…"));
        }

        // A tag names a commit of a repository: for a folder only holding repositories, it would
        // be the same tag in every one below it, which is never what is meant.
        if (allInRepos)
        {
            commands.Add(Once("gitTag", folders, () => Tag(owner, folders, settings.CodeDirectory), "Git tag…"));
        }

        if (!nothingToDiscard)
        {
            commands.Add(Once("gitDiscard", folders, () => Discard(owner, folders, settings.CodeDirectory), "Git discard…"));
        }

        commands.AddRange(
        [
            Once("gitPurge", folders, () => Purge(owner, settings, folders), "Git purge…"),
            LodeActions.Command("updateNugets", () => UpdateNugets(owner, settings, folders)),
            LodeActions.Command("updateNugetsAndBuild", () => UpdateNugets(owner, settings, folders, build: true)),
            Once("previewNugets", folders, () => PreviewNugets(owner, settings, folders), "Preview NuGet updates…"),
            LodeActions.Command("updateNpm", () => UpdateNpm(owner, settings, folders)),
            LodeActions.Command("updateNpmAndBuild", () => UpdateNpm(owner, settings, folders, build: true))
        ]);

        // For repositories themselves, not a folder in one, which is never excluded on its own.
        if (folders.Zip(repos).All(_ => Locations.Same(_.First, _.Second)))
        {
            commands.Add(ExcludeFromPackageUpdates(settings, folders));
        }

        return commands;
    }

    // Ticked where every one is excluded, and clicked then, none is: clicked otherwise, every one
    // is. Greyed out, ticked, where all are only by a folder holding them being excluded, typed in
    // Options, which leaving them out of wouldn't change.
    static QuickMenu.Command ExcludeFromPackageUpdates(Settings settings, IReadOnlyList<string> repos)
    {
        var excluded = settings.ExcludedFromPackageUpdates();
        var all = repos.All(repo => excluded.Any(_ => Locations.IsWithin(repo, _)));
        var command = LodeActions.Command(
            "excludeFromPackageUpdates",
            () =>
            {
                foreach (var repo in repos)
                {
                    settings.ExcludeFromPackageUpdates(repo, !all);
                }

                settings.Save();
                MainForm.ApplySettingsToAllWindows(SettingsChange.PackageUpdateExclusions);
            },
            enabled: !all || repos.Any(repo => excluded.Any(_ => Locations.Same(repo, _))));
        if (!all)
        {
            return command;
        }

        // A tick in place of its icon, which would only be shaded.
        return command with
        {
            Checked = true,
            Glyph = null
        };
    }

    /// <summary>
    /// The Git menu's entries about the branch of <paramref name="repo"/>, for the status bar's
    /// branch to have on its right-click menu, called as the Git drop-down calls them: Switch
    /// branch…, Switch to and Update from default branch where it isn't on it, then, with a branch
    /// checked out, Merge into, Merge current branch into, Squash and merge, Rebase, and Tag….
    /// Detached, there is no branch to merge into, or from, so only switching and Tag.
    /// </summary>
    public static List<QuickMenu.Command?> BranchActions(Control owner, string repo, bool detached)
    {
        // The repository its own code folder, so each finds it and only it.
        IReadOnlyList<string> folders = [repo];
        List<QuickMenu.Command?> commands =
        [
            Once("gitSwitchBranch", folders, () => SwitchBranches(owner, folders, repo))
        ];
        if (!CodeCommands.OnDefaultBranch(repo))
        {
            var defaultName = DefaultNames([CodeCommands.RecordedDefaultName(repo)]);
            commands.Add(WithSuffix(Once("gitSwitchToDefault", folders, () => SwitchToDefaultBranch(folders, repo)), defaultName));
            if (!detached)
            {
                commands.Add(WithSuffix(Once("gitUpdateFromDefault", folders, () => UpdateFromDefault(folders, repo)), defaultName));
            }
        }

        if (!detached)
        {
            commands.AddRange(
            [
                Once("gitMerge", folders, () => MergeBranch(owner, repo, GitMerging.Kind.Merge)),
                Once("gitMergeInto", folders, () => MergeInto(owner, repo)),
                Once("gitSquashMerge", folders, () => MergeBranch(owner, repo, GitMerging.Kind.Squash)),
                Once("gitRebase", folders, () => MergeBranch(owner, repo, GitMerging.Kind.Rebase))
            ]);
        }

        commands.Add(Once("gitTag", folders, () => Tag(owner, folders, repo)));
        return [.. commands.Select(_ => LodeActions.Nested(_!))];
    }

    // What the entries are worked out from that git keeps in files rather than in the state
    // read: whether the repository is on origin's default branch, which that is, and whether it
    // has an upstream remote. Each is read as it is wanted, then kept with the state read of the
    // repository beside it, for the next time the entries are worked out: on every change of
    // selection and every state read, the action bar's buttons are, and reading them for each
    // repository selected every time took seconds with hundreds selected on a share. A state
    // read again, the repository having changed, has them read again; with none read, they are
    // read every time.
    sealed class RepoFacts(string repo)
    {
        Lazy<bool> onDefault = new(() => CodeCommands.OnDefaultBranch(repo));
        Lazy<string?> defaultName = new(() => CodeCommands.RecordedDefaultName(repo));
        Lazy<bool> fork = new(() => CodeCommands.IsFork(repo));

        public string Repo => repo;
        public bool OnDefault => onDefault.Value;
        public string? DefaultName => defaultName.Value;
        public bool Fork => fork.Value;
    }

    // By the state read beside them, which is the repository's alone: one stood in for several,
    // by a test say, has them read again for each.
    static ConditionalWeakTable<GitState, RepoFacts> knownFacts = new();

    static RepoFacts FactsOf(string repo, Func<string, GitState?>? stateOf)
    {
        if (stateOf?.Invoke(repo) is not { } state)
        {
            return new(repo);
        }

        if (knownFacts.TryGetValue(state, out var known) &&
            known.Repo == repo)
        {
            return known;
        }

        var facts = new RepoFacts(repo);
        knownFacts.AddOrUpdate(state, facts);
        return facts;
    }

    // The action's entry, which, clicked again before what the last click started has ended,
    // the button clicked twice quickly say, does nothing, as Underway has it.
    static QuickMenu.Command Once(string id, IReadOnlyList<string> folders, Func<Task> start, string? text = null) =>
        LodeActions.Command(id, () => Underway.Start(id, folders, start), text: text);

    /// <summary>
    /// Merge, Squash and merge, or Rebase, for <paramref name="repo"/>, from a branch's own menu
    /// or History, once at a time, as the Git menu's are.
    /// </summary>
    internal static void StartMergeBranch(Control owner, string repo, GitMerging.Kind kind, string? branch = null) =>
        Underway.Start(MergeId(kind), [repo], () => MergeBranch(owner, repo, kind, branch));

    /// <summary>
    /// Clean up branches for <paramref name="repo"/>, from the status bar's branches, once at a
    /// time, as the Git menu's is.
    /// </summary>
    internal static void StartCleanUpBranches(Control owner, Settings settings, string repo) =>
        Underway.Start("gitCleanUpBranches", [repo], () => CleanUpBranches(owner, settings, [repo]));

    static string MergeId(GitMerging.Kind kind) =>
        kind switch
        {
            GitMerging.Kind.Squash => "gitSquashMerge",
            GitMerging.Kind.Rebase => "gitRebase",
            _ => "gitMerge"
        };

    /// <summary>
    /// What follows Switch to and Update from default branch: the default branches' names,
    /// " (main)" say, or " (develop, master)" where the repositories' differ, the most of them
    /// first, as many as three. Those with none recorded say nothing; nothing where none has.
    /// </summary>
    internal static string DefaultNames(IEnumerable<string?> names)
    {
        var known = names
            .OfType<string>()
            .GroupBy(_ => _, StringComparer.Ordinal)
            .OrderByDescending(_ => _.Count())
            .ThenBy(_ => _.Key, StringComparer.OrdinalIgnoreCase)
            .Select(_ => _.Key)
            .ToList();
        if (known.Count == 0)
        {
            return "";
        }

        var shown = string.Join(", ", known.Take(3));
        if (known.Count > 3)
        {
            shown += ", …";
        }

        return $" ({shown})";
    }

    // The command, its name and its name nested under Git both ending with the suffix.
    static QuickMenu.Command WithSuffix(QuickMenu.Command command, string suffix)
    {
        if (suffix.Length == 0)
        {
            return command;
        }

        return command with
        {
            Text = command.Text + suffix,
            NestedText = command.NestedText + suffix
        };
    }

    // What origin has now, for every repository, without changing any branch: the Git column's
    // ahead and behind are as of the last fetch. They are read again as it ends, rather than
    // once the watch has heard of each.
    static Task Fetch(IReadOnlyList<string> folders, string? codeFolder) =>
        ActionLog.Run(
            "Git fetch",
            folders,
            async (progress, cancel) =>
            {
                var repos = await Task.Run(() => CodeCommands.FindRepos(folders, codeFolder), cancel);
                var results = await CodeCommands.Fetch(repos, progress, cancel);
                GitCache.MarkStale(repos);
                return CodeCommands.GitOutcome(results);
            });

    // Each runs in the background and shows in the actions panel; Lode stays usable. A folder
    // inside a repository, src say, acts on that repository.
    static Task Pull(IReadOnlyList<string> folders, string? codeFolder) =>
        ActionLog.Run(
            "Git pull",
            folders,
            async (progress, cancel) =>
            {
                // Looking for repositories reads folders, so that is off the UI thread too.
                var repos = await Task.Run(() => CodeCommands.FindRepos(folders, codeFolder), cancel);
                return CodeCommands.GitOutcome(await CodeCommands.Pull(repos, progress, cancel));
            });

    // Only the forks among the repositories, a fork being one with an upstream remote. Nothing to
    // ask about, as Pull asks nothing: it merges and pushes only to the user's own fork, and a
    // merge that would conflict is undone. Read again as it ends, as Fetch's are, for how far
    // behind upstream each is.
    static Task SyncFork(IReadOnlyList<string> folders, string? codeFolder) =>
        ActionLog.Run(
            "Git sync fork",
            folders,
            async (progress, cancel) =>
            {
                var forks = await Task.Run(
                    () => CodeCommands
                        .FindRepos(folders, codeFolder)
                        .Where(CodeCommands.IsFork)
                        .ToList(),
                    cancel);
                var results = await CodeCommands.SyncFork(forks, progress, cancel);
                GitCache.MarkStale(forks);
                return CodeCommands.GitOutcome(results, "No forks: no repository has an upstream remote");
            });

    // Nothing to ask about: a repository with uncommitted changes fails rather than switching,
    // so nothing is lost.
    static Task SwitchToDefaultBranch(IReadOnlyList<string> folders, string? codeFolder) =>
        ActionLog.Run(
            "Git switch to default branch",
            folders,
            async (progress, cancel) =>
            {
                var repos = await Task.Run(() => CodeCommands.FindRepos(folders, codeFolder), cancel);
                return CodeCommands.GitOutcome(await CodeCommands.SwitchToDefaultBranch(repos, progress, cancel));
            });

    // Nothing to ask about, as Pull asks nothing: it merges without pushing, and a merge that
    // would conflict is undone. Read again as it ends, for how far ahead each branch is now.
    static Task UpdateFromDefault(IReadOnlyList<string> folders, string? codeFolder) =>
        ActionLog.Run(
            "Git update from default branch",
            folders,
            async (progress, cancel) =>
            {
                var repos = await Task.Run(() => CodeCommands.FindRepos(folders, codeFolder), cancel);
                var results = await GitMerging.UpdateFromDefault(repos, progress, cancel);
                GitCache.MarkStale(repos);
                return CodeCommands.GitOutcome(results);
            });

    /// <summary>
    /// Merge, Squash and merge, or Rebase: asks which branch, <paramref name="branch"/> picked
    /// first where given, one right-clicked in the status bar's branches say, saying what it
    /// would do with it, then does it in the Actions panel. Detached, there is no branch to
    /// bring another into.
    /// </summary>
    internal static async Task MergeBranch(Control owner, string repo, GitMerging.Kind kind, string? branch = null)
    {
        var listing = await Task.Run(() => GitBranches.Read(repo, Cancel.None));
        if (owner.IsDisposed ||
            OnBranch(owner, listing, MergeTitle(kind, "the branch")) is not { } current)
        {
            return;
        }

        var accept = kind switch
        {
            GitMerging.Kind.Squash => "Squash and merge",
            GitMerging.Kind.Rebase => "Rebase",
            _ => "Create a merge commit"
        };
        using var form = new BranchActionForm(
            MergeTitle(kind, current),
            accept,
            listing,
            (name, cancel) => GitMerging.Of(repo, current, name, kind, cancel),
            branch);
        if (await ShowingForm(form, owner) != DialogResult.OK ||
            form.Branch is not { } picked)
        {
            return;
        }

        var forcePush = form.ForcePush;
        if (kind == GitMerging.Kind.Rebase)
        {
            await RunOnBranch($"Git rebase {current} onto {picked}", repo, cancel => GitMerging.Rebase(repo, picked, forcePush, cancel));
            return;
        }

        var squash = kind == GitMerging.Kind.Squash;
        var title = $"Git merge {picked} into {current}";
        if (squash)
        {
            title = $"Git squash and merge {picked} into {current}";
        }

        await RunOnBranch(title, repo, cancel => GitMerging.Merge(repo, picked, squash, cancel));

        // Left part way by conflicts, Changes shows, where they are settled.
        if (!owner.IsDisposed &&
            owner.FindForm() is MainForm window &&
            GitChanges.IsMerging(repo) &&
            ChangesPane.SameRepo(window.GitPanes.Repo, repo))
        {
            window.GitPanes.Show(GitPane.Changes, focus: true);
        }
    }

    /// <summary>
    /// Merge current branch into: asks which branch, <paramref name="branch"/> picked first
    /// where given, one right-clicked in the status bar's branches say, saying what it would do
    /// with it, and whether to push it afterwards, then merges the branch checked out into it in
    /// the Actions panel, without checking it out: the branch checked out stays so. Detached,
    /// there is no branch to merge.
    /// </summary>
    internal static async Task MergeInto(Control owner, string repo, string? branch = null)
    {
        var listing = await Task.Run(() => GitBranches.Read(repo, Cancel.None));
        if (owner.IsDisposed ||
            OnBranch(owner, listing, "Merge current branch into") is not { } current)
        {
            return;
        }

        var branches = BranchActionForm.BranchesOf(listing);
        using var form = new BranchActionForm(
            $"Merge {current} into another branch",
            "Merge",
            listing,
            (name, cancel) => GitMerging.IntoOf(repo, current, name, cancel),
            branch,
            name => PushOffer(branches, name));
        if (await ShowingForm(form, owner) != DialogResult.OK ||
            form.Branch is not { } picked)
        {
            return;
        }

        var push = form.Push;
        await RunOnBranch($"Git merge {current} into {picked}", repo, cancel => GitMerging.Into(repo, current, picked, push, cancel));
    }

    // Merge current branch into, for the repositories the folders are or hold: for one, its own
    // branches; for several, those every one has, the default and long-lived ones first, then
    // the one with the most recent commit, as Switch branch lists them, saying what each
    // repository would come to. Each merges the branch it has checked out into the one picked,
    // staying on it. One on the branch picked, or on none, is left out.
    static async Task MergeIntoAll(Control owner, IReadOnlyList<string> folders, string? codeFolder)
    {
        var reads = await Task.Run(() => CodeCommands.InParallel(
            CodeCommands.FindRepos(folders, codeFolder),
            ReadForSwitch));
        if (reads.Count == 0)
        {
            NoRepos("Git merge current branch into", folders);
            return;
        }

        if (owner.IsDisposed)
        {
            return;
        }

        if (reads.Count == 1)
        {
            await MergeInto(owner, reads[0].Repo);
            return;
        }

        var choices = SwitchChoices(reads, checkedOutElsewhere: true);
        if (choices.Count == 0)
        {
            MessageBoxes.Show(owner, $"No other branch is in every one of the {Repositories(reads.Count)}.", "Merge current branch into", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new BranchActionForm(
            $"Merge current branch into, in {Repositories(reads.Count)}",
            "Merge",
            new(null, null, [], [], choices),
            (name, cancel) => MergeIntoPreview(reads, name, cancel),
            pushOffer: name => $"Push {name} afterwards, in each");
        if (await ShowingForm(form, owner) != DialogResult.OK ||
            form.Branch is not { } picked)
        {
            return;
        }

        var push = form.Push;
        var targets = MergeIntoTargets(reads, picked);
        var byRepo = targets.ToDictionary(_ => _.Read.Repo);
        var repos = targets
            .Select(_ => _.Read.Repo)
            .ToList();
        await ActionLog.Run(
            $"Git merge into {picked}",
            folders,
            async (progress, cancel) =>
            {
                var results = await CodeCommands.ForEach(
                    repos,
                    progress,
                    cancel,
                    repo =>
                    {
                        var target = byRepo[repo];
                        return GitMerging.Into(repo, target.Read.Listing.Current!, target.Branch.Name, push, cancel);
                    });
                GitCache.MarkStale(repos);
                return CodeCommands.GitOutcome(results);
            });
    }

    /// <summary>
    /// The repositories Merge current branch into merges in, each with its branch of the name
    /// picked: those with a branch checked out other than it.
    /// </summary>
    internal static List<SwitchTarget> MergeIntoTargets(IReadOnlyList<SwitchRead> reads, string picked) =>
        SwitchTargets(reads, picked, checkedOutElsewhere: true)
            .Where(_ => _.Read.Listing.Current != null)
            .ToList();

    // What Merge current branch into would come to in a repository.
    sealed record IntoRead(string Repo, GitMerging.IntoCheck Check);

    /// <summary>
    /// What Merge current branch into would do in each of several repositories with
    /// <paramref name="picked"/>, read as it would merge them, grouped by what each comes to:
    /// fast-forwarded, merged with a merge commit, up to date already, conflicting, so left as
    /// it is, or not to be changed from here, each with why, then those on it, or on no branch,
    /// left out. It can go where any would be merged.
    /// </summary>
    internal static GitMerging.Preview MergeIntoPreview(IReadOnlyList<SwitchRead> reads, string picked, Cancel cancel)
    {
        var targets = MergeIntoTargets(reads, picked);
        var byRepo = targets.ToDictionary(_ => _.Read.Repo);
        var checks = CodeCommands.InParallel(
            targets
                .Select(_ => _.Read.Repo)
                .ToList(),
            repo =>
            {
                var target = byRepo[repo];
                return new IntoRead(repo, GitMerging.CheckInto(repo, target.Read.Listing.Current!, target.Branch.Name, cancel));
            },
            cancel: cancel);
        cancel.ThrowIfCancellationRequested();

        List<string> Named(GitMerging.IntoKind kind) =>
            checks
                .Where(_ => _.Check.Kind == kind)
                .Select(_ => Path.GetFileName(_.Repo))
                .ToList();

        var fastForward = Named(GitMerging.IntoKind.FastForward);
        var merge = Named(GitMerging.IntoKind.Merge);
        var going = fastForward.Count + merge.Count;

        // The branch they merge from, where every one has the same checked out: develop, say.
        var from = "each one's branch checked out";
        if (targets
                .Select(_ => _.Read.Listing.Current)
                .Distinct()
                .ToList() is [{ } only])
        {
            from = only;
        }

        var lines = new List<string>();
        if (going == 0)
        {
            lines.Add($"Nothing would be merged into {picked}.");
        }
        else
        {
            lines.Add($"This will merge {from} into {picked} in {Repositories(going)}, leaving each on the branch it has checked out.");
        }

        if (fastForward.Count > 0)
        {
            lines.Add($"Fast-forwarded: {NameList(fastForward)}.");
        }

        if (merge.Count > 0)
        {
            lines.Add($"With a merge commit: {NameList(merge)}.");
        }

        var upToDate = Named(GitMerging.IntoKind.UpToDate);
        if (upToDate.Count > 0)
        {
            lines.Add($"Up to date already: {NameList(upToDate)}.");
        }

        var conflict = Named(GitMerging.IntoKind.Conflict);
        if (conflict.Count > 0)
        {
            lines.Add($"Would conflict, so left as they are: {NameList(conflict)}.");
        }

        foreach (var read in checks.Where(_ => _.Check.Kind == GitMerging.IntoKind.Cannot))
        {
            lines.Add($"{Path.GetFileName(read.Repo)}: {read.Check.Preview.Text}");
        }

        var onIt = reads
            .Where(_ => _.Listing.Current == picked)
            .Select(_ => Path.GetFileName(_.Repo))
            .ToList();
        if (onIt.Count > 0)
        {
            lines.Add($"On {picked}, so left out: {NameList(onIt)}.");
        }

        var detached = reads
            .Where(_ => _.Listing.Current == null)
            .Select(_ => Path.GetFileName(_.Repo))
            .ToList();
        if (detached.Count > 0)
        {
            lines.Add($"On no branch, so left out: {NameList(detached)}.");
        }

        // A line for each group under what it does, so a conflict shows without scrolling.
        return new($"{lines[0]}\n\n{string.Join('\n', lines.Skip(1))}".Trim(), going > 0);
    }

    /// <summary>
    /// What Merge current branch into's box for pushing says of a branch: where it would go, the
    /// remote it tracks, or for one only on a remote, that one, otherwise origin.
    /// </summary>
    internal static string PushOffer(IReadOnlyList<GitBranches.Branch> branches, string name)
    {
        var branch = branches.FirstOrDefault(_ => _.Name == name);
        var remote = "origin";
        if (branch is {Remote: true})
        {
            remote = branch.Name[..branch.Name.IndexOf('/')];
        }
        else if (branch?.Upstream is { } upstream &&
                 upstream.IndexOf('/') is > 0 and var slash)
        {
            remote = upstream[..slash];
        }

        var local = name;
        if (branch != null)
        {
            local = GitBranches.LocalName(branch);
        }

        return $"Push {local} to {remote} afterwards";
    }

    /// <summary>
    /// What Merge, Squash and merge, and Rebase dialogs are called, as GitHub Desktop's are.
    /// </summary>
    internal static string MergeTitle(GitMerging.Kind kind, string current) =>
        kind switch
        {
            GitMerging.Kind.Squash => $"Squash and merge into {current}",
            GitMerging.Kind.Rebase => $"Rebase {current}",
            _ => $"Merge into {current}"
        };

    // The branch checked out, or null, having said why there is none: detached, or the branches
    // couldn't be read.
    static string? OnBranch(Control owner, GitBranches.Listing listing, string caption)
    {
        if (listing.Error != null)
        {
            MessageBoxes.Show(owner, $"Couldn't read the branches:\n{listing.Error}", caption, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return null;
        }

        if (listing.Current == null)
        {
            MessageBoxes.Show(owner, "No branch is checked out. Check one out first.", caption, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        return listing.Current;
    }

    /// <summary>
    /// Compare to branch: asks which branch, unless <paramref name="branch"/> is given, then has
    /// History list how the branch checked out and it differ. Only for the repository the
    /// window's panes show, as History shows only that.
    /// </summary>
    internal static async void CompareToBranch(Control owner, string repo, string? branch = null)
    {
        if (owner.FindForm() is not MainForm window)
        {
            return;
        }

        if (branch == null)
        {
            var listing = await Task.Run(() => GitBranches.Read(repo, Cancel.None));
            if (owner.IsDisposed ||
                OnBranch(owner, listing, "Compare to branch") is not { } current)
            {
                return;
            }

            using var form = new BranchActionForm(
                "Compare to branch",
                "Compare",
                listing,
                (name, cancel) => ComparePreview(repo, current, name, cancel));
            if (await ShowingForm(form, owner) != DialogResult.OK ||
                form.Branch is not { } picked)
            {
                return;
            }

            branch = picked;
        }

        if (!window.GitPanes.Compare(repo, branch))
        {
            MessageBoxes.Show(owner, $"History shows the repository open here. Open {Path.GetFileName(repo)} to compare its branches.", "Compare to branch", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    // What comparing would show: how many commits each has that the other hasn't.
    static GitMerging.Preview ComparePreview(string repo, string current, string branch, Cancel cancel)
    {
        if (GitHistory.Apart(repo, branch, cancel) is not { } apart)
        {
            return new($"Couldn't compare {current} with {branch}.", false);
        }

        return new($"{current} is {GitState.CountOf(apart.Behind, "commit")} behind {branch}, and {GitState.CountOf(apart.Ahead, "commit")} ahead of it.", true);
    }

    /// <summary>
    /// Switches the repository to <paramref name="target"/>, picked from the status bar's
    /// branches. With anything uncommitted, as <paramref name="state"/> has it, asks first, as
    /// GitHub Desktop does, whether to leave the changes on the branch, stashed till it is come
    /// back to, or bring them along. Detached, there is no branch to leave them on, so they come.
    /// The remote the branch is on is fetched first, as <see cref="GitBranches.FetchAndSwitch"/>
    /// does, once <paramref name="fetching"/>, the fetch the branches started as they opened, has
    /// ended.
    /// </summary>
    public static void SwitchBranch(Control owner, string repo, GitState? state, GitBranches.Branch target, Task<GitBranches.RemoteFetch?>? fetching = null)
    {
        var current = state?.Branch;
        var leave = false;
        if (current != null &&
            state is {Changes: > 0})
        {
            if (AskLeaveChanges(owner, current, target.Name) is not { } answer)
            {
                return;
            }

            leave = answer;
        }

        fetching ??= Task.FromResult<GitBranches.RemoteFetch?>(null);
        _ = RunOnBranch($"Git switch to {target.Name}", repo, cancel => GitBranches.SwitchOnceFetched(repo, current, target, leave, fetching, cancel));
    }

    /// <summary>
    /// What Switch branch knows of a repository as it asks: its branches, and its state, for
    /// the branch checked out and what is uncommitted. A state that couldn't be read is null.
    /// </summary>
    internal sealed record SwitchRead(string Repo, GitBranches.Listing Listing, GitState? State);

    /// <summary>
    /// A repository Switch branch switches, and the branch of its own it switches to: a local
    /// one, or one only on a remote, which gets a local branch tracking it.
    /// </summary>
    internal sealed record SwitchTarget(SwitchRead Read, GitBranches.Branch Branch);

    // Reads each repository afresh, off the UI thread, then asks which branch, from those of
    // every one, saying which would switch, then whether to leave what is uncommitted or bring
    // it, where anything is. A repository on it already stays as it is. Each fetches the remote
    // its branch is on first, as GitBranches.FetchAndSwitch does.
    static async Task SwitchBranches(Control owner, IReadOnlyList<string> folders, string? codeFolder)
    {
        var reads = await Task.Run(() => CodeCommands.InParallel(
            CodeCommands.FindRepos(folders, codeFolder),
            ReadForSwitch));
        if (reads.Count == 0)
        {
            NoRepos("Git switch branch", folders);
            return;
        }

        if (owner.IsDisposed)
        {
            return;
        }

        if (reads is [{Listing.Error: { } error}])
        {
            MessageBoxes.Show(owner, $"Couldn't read the branches:\n{error}", "Switch branch", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var title = "Switch branch";
        if (reads.Count == 1)
        {
            title = $"Switch branch in {Path.GetFileName(reads[0].Repo)}";
        }

        var choices = SwitchChoices(reads);
        if (choices.Count == 0)
        {
            var none = "There is no other branch to switch to.";
            if (reads.Count > 1)
            {
                none = $"No other branch is in every one of the {Repositories(reads.Count)}.";
            }

            MessageBoxes.Show(owner, none, title, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new SwitchBranchForm(
            title,
            SwitchHeading(reads),
            choices,
            name => SwitchPreview(reads, name).Text);
        if (await ShowingForm(form, owner) != DialogResult.OK ||
            form.Branch is not { } picked)
        {
            return;
        }

        var targets = SwitchTargets(reads, picked);
        if (targets.Count == 0)
        {
            return;
        }

        var local = GitBranches.LocalName(targets[0].Branch);
        var withChanges = targets
            .Where(_ => _.Read.State is {Branch: not null, Changes: > 0})
            .ToList();
        var leave = false;
        if (withChanges.Count > 0)
        {
            bool? answer;
            if (reads.Count == 1)
            {
                answer = AskLeaveChanges(owner, withChanges[0].Read.State!.Branch!, local);
            }
            else
            {
                answer = AskLeaveChangesIn(owner, withChanges.Count, local);
            }

            if (answer is not { } leaveChanges)
            {
                return;
            }

            leave = leaveChanges;
        }

        var byRepo = targets.ToDictionary(_ => _.Read.Repo);
        var repos = targets
            .Select(_ => _.Read.Repo)
            .ToList();
        await ActionLog.Run(
            $"Git switch to {local}",
            folders,
            async (progress, cancel) =>
            {
                var results = await CodeCommands.ForEach(
                    repos,
                    progress,
                    cancel,
                    repo =>
                    {
                        var target = byRepo[repo];
                        return GitBranches.FetchAndSwitch(repo, target.Read.State?.Branch, target.Branch, leave, null, cancel);
                    });
                GitCache.MarkStale(repos);
                return CodeCommands.GitOutcome(results);
            });
    }

    // Above the branches: what is switched, "ElectorateReportingApi from develop to:" say.
    internal static string SwitchHeading(IReadOnlyList<SwitchRead> reads)
    {
        if (reads is [{Listing.Current: { } current} read])
        {
            return $"Switch {Path.GetFileName(read.Repo)} from {current} to:";
        }

        if (reads.Count == 1)
        {
            return $"Switch {Path.GetFileName(reads[0].Repo)} to:";
        }

        return $"Switch {Repositories(reads.Count)} to:";
    }

    internal static SwitchRead ReadForSwitch(string repo) =>
        new(repo, GitBranches.Read(repo, Cancel.None), GitState.FromGit(repo, Cancel.None));

    /// <summary>
    /// The branches to pick from: those every repository has, by the name each is checked out
    /// as, feature for origin/feature, ordered as the status bar's list starts: the default
    /// branch of every one first, then those long-lived by name, in the order of
    /// <see cref="GitBranches.LongLivedNames"/>, then the one with the most recent commit. Not
    /// one every repository is on already, or has checked out in another worktree, as nothing
    /// would switch.
    /// </summary>
    /// <param name="checkedOutElsewhere">As <see cref="SwitchTargets"/> has it.</param>
    internal static List<GitBranches.Branch> SwitchChoices(IReadOnlyList<SwitchRead> reads, bool checkedOutElsewhere = false) =>
        reads
            .SelectMany(_ => _.Listing.All
                .DistinctBy(GitBranches.LocalName)
                .Select(branch => (repo: _.Repo, branch)))
            .GroupBy(_ => GitBranches.LocalName(_.branch), StringComparer.Ordinal)
            .Where(_ => _.Count() == reads.Count)
            .Select(_ => new GitBranches.Branch(_.Key, false, _.Max(entry => entry.branch.Committed), false))
            .Where(_ => SwitchTargets(reads, _.Name, checkedOutElsewhere).Count > 0)
            .OrderBy(_ => ChoiceGroup(reads, _.Name))
            .ThenByDescending(_ => _.Committed)
            .ThenBy(_ => _.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

    // Where a branch every repository has is listed: the default branch of every one first,
    // then each long-lived name in turn, then the rest.
    static int ChoiceGroup(IReadOnlyList<SwitchRead> reads, string name)
    {
        if (reads.All(_ => _.Listing.Default is { } defaultBranch &&
                           GitBranches.LocalName(defaultBranch) == name))
        {
            return -1;
        }

        var longLived = Array.IndexOf(GitBranches.LongLivedNames, name);
        if (longLived >= 0)
        {
            return longLived;
        }

        return GitBranches.LongLivedNames.Length;
    }

    /// <summary>
    /// The repositories that would switch to <paramref name="picked"/>, each with its branch of
    /// that name: one of the name itself, local before remote, otherwise one only on a remote
    /// checked out as that name, origin's before another's. Not those on it already, or without
    /// it, nor those with it checked out in another worktree, which git won't check out twice:
    /// switched to all the same, git refused, saying the worktree already used it.
    /// </summary>
    /// <param name="checkedOutElsewhere">Whether those with it checked out in another worktree
    /// are among them all the same, as Merge current branch into has them, which switches
    /// nothing, and says of each why it is left.</param>
    internal static List<SwitchTarget> SwitchTargets(IReadOnlyList<SwitchRead> reads, string picked, bool checkedOutElsewhere = false) =>
        reads
            .Select(_ => (read: _, branch: BranchFor(_, picked)))
            .Where(_ => _.branch != null &&
                        (checkedOutElsewhere || _.branch.Worktree == null) &&
                        _.read.Listing.Current != GitBranches.LocalName(_.branch))
            .Select(_ => new SwitchTarget(_.read, _.branch!))
            .ToList();

    static GitBranches.Branch? BranchFor(SwitchRead read, string picked)
    {
        var all = read.Listing.All.ToList();
        var named = all
            .Where(_ => _.Name == picked)
            .OrderBy(_ => _.Remote)
            .FirstOrDefault();
        if (named != null)
        {
            return named;
        }

        return all
            .Where(_ => _.Remote &&
                        GitBranches.LocalName(_) == picked)
            .OrderBy(_ => !_.Name.StartsWith("origin/", StringComparison.Ordinal))
            .FirstOrDefault();
    }

    /// <summary>
    /// What Switch branch would do with <paramref name="picked"/>: which repositories switch to
    /// it, which are on it already, which are left as another worktree of theirs has it checked
    /// out, and which have changes, that it asks about. It can go where any would switch.
    /// </summary>
    internal static GitMerging.Preview SwitchPreview(IReadOnlyList<SwitchRead> reads, string picked)
    {
        var targets = SwitchTargets(reads, picked);
        var local = picked;
        if (targets.Count > 0)
        {
            local = GitBranches.LocalName(targets[0].Branch);
        }

        if (reads.Count == 1)
        {
            if (targets is not [var target])
            {
                var name = Path.GetFileName(reads[0].Repo);
                if (BranchFor(reads[0], picked)?.Worktree is { } worktree)
                {
                    return new($"Another worktree of {name}, {Path.GetFileName(worktree)}, has {local} checked out, which git won't check out twice.", false);
                }

                return new($"{name} is on {local} already.", false);
            }

            var lines = new List<string>();
            if (target.Read.State?.Branch is { } current)
            {
                lines.Add($"Switch {Path.GetFileName(target.Read.Repo)} from {current} to {local}.");
            }
            else
            {
                lines.Add($"Switch {Path.GetFileName(target.Read.Repo)} to {local}.");
            }

            if (target.Branch.Remote)
            {
                lines.Add($"A local {local} is made, tracking {target.Branch.Name}.");
            }

            if (target.Read.State is {Changes: > 0} state)
            {
                lines.Add($"Its {GitState.CountOf(state.Changes, "uncommitted change")}: you'll be asked whether to leave them or bring them.");
            }

            return new(string.Join("\n\n", lines), true);
        }

        var switching = targets
            .Select(_ => Path.GetFileName(_.Read.Repo))
            .ToList();
        var onIt = reads
            .Where(_ => _.Listing.Current == local)
            .Select(_ => Path.GetFileName(_.Repo))
            .ToList();
        var elsewhere = reads
            .Where(_ => BranchFor(_, picked)?.Worktree != null)
            .Select(_ => Path.GetFileName(_.Repo))
            .ToList();
        var notes = new List<string>();
        if (switching.Count > 0)
        {
            notes.Add($"Switch {switching.Count} of {Repositories(reads.Count)} to {local}: {NameList(switching)}.");
        }
        else if (elsewhere.Count == 0)
        {
            notes.Add($"Every repository is on {local} already.");
        }
        else
        {
            notes.Add($"No repository can switch to {local}.");
        }

        if (onIt.Count > 0)
        {
            notes.Add($"On it already: {NameList(onIt)}.");
        }

        if (elsewhere.Count > 0)
        {
            notes.Add($"Left, as another worktree has it checked out: {NameList(elsewhere)}.");
        }

        var changed = targets
            .Where(_ => _.Read.State is {Changes: > 0})
            .Select(_ => Path.GetFileName(_.Read.Repo))
            .ToList();
        if (changed.Count > 0)
        {
            notes.Add($"With uncommitted changes, which you'll be asked whether to leave or bring: {NameList(changed)}.");
        }

        return new(string.Join("\n\n", notes), switching.Count > 0);
    }

    static string Repositories(int count)
    {
        if (count == 1)
        {
            return "1 repository";
        }

        return $"{count:N0} repositories";
    }

    // "A, B and C", or the first eight and how many more.
    static string NameList(IReadOnlyList<string> names)
    {
        if (names.Count > 8)
        {
            return $"{string.Join(", ", names.Take(8))} and {names.Count - 8} more";
        }

        if (names.Count == 1)
        {
            return names[0];
        }

        return $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
    }

    // In the Actions panel, off the UI thread. The repository is marked stale before the entry
    // ends, which has the windows read the states again: the watch may not have heard of the
    // change yet, and the state would still be fresh.
    internal static Task<ActionLog.Entry> RunOnBranch(string title, string repo, Func<Cancel, CodeCommands.RepoResult> work, bool stays = false) =>
        RunOnBranch(title, repo, cancel => Task.Run(() => work(cancel), cancel), stays);

    // Work that waits on something first, as a switch waits on the fetch the status bar's
    // branches started, then goes off the UI thread itself.
    internal static Task<ActionLog.Entry> RunOnBranch(string title, string repo, Func<Cancel, Task<CodeCommands.RepoResult>> work, bool stays = false) =>
        ActionLog.Run(
            title,
            [repo],
            async (_, cancel) =>
            {
                var result = await work(cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome([result]) with
                {
                    Stays = stays
                };
            });

    /// <summary>
    /// Asks whether to leave the changes on the branch checked out or bring them to the one
    /// switched to: true to leave them, null when cancelled. Tests answer for the user.
    /// </summary>
    internal static Func<Control, string, string, bool?> AskLeaveChanges = (owner, current, target) =>
        AskLeaveOrBring(
            owner,
            $"There are uncommitted changes on {current}",
            new(
                $"Leave my changes on {current}",
                $"They are stashed, and put back when you switch to {current} again from the status bar."),
            new(
                $"Bring my changes to {target}",
                "They come along. If git would have to overwrite any of them, nothing is switched."));

    /// <summary>
    /// Asks, for <paramref name="count"/> repositories with uncommitted changes, whether to leave
    /// each one's on the branch it has checked out or bring them to <paramref name="target"/>:
    /// true to leave them, null when cancelled. Tests answer for the user.
    /// </summary>
    internal static Func<Control, int, string, bool?> AskLeaveChangesIn = (owner, count, target) =>
        AskLeaveOrBring(
            owner,
            $"{Repositories(count)} {Has(count)} uncommitted changes",
            new(
                "Leave my changes on their branches",
                "They are stashed in each, and put back when you switch to its branch again from the status bar."),
            new(
                $"Bring my changes to {target}",
                "They come along. Where git would have to overwrite any of them, that repository isn't switched."));

    static string Has(int count)
    {
        if (count == 1)
        {
            return "has";
        }

        return "have";
    }

    static bool? AskLeaveOrBring(Control owner, string heading, TaskDialogCommandLinkButton leave, TaskDialogCommandLinkButton bring)
    {
        var page = new TaskDialogPage
        {
            Caption = "Switch branch",
            Heading = heading,
            Text = "Where should they go?",
            Buttons =
            {
                leave,
                bring,
                TaskDialogButton.Cancel
            },
            DefaultButton = leave,
            AllowCancel = true
        };
        var answer = MessageBoxes.ShowDialog(owner, page);
        if (answer == leave)
        {
            return true;
        }

        if (answer == bring)
        {
            return false;
        }

        return null;
    }

    /// <summary>
    /// Asks for the name of a new branch, starting from <paramref name="name"/>, then makes it at
    /// the commit checked out, or, for History's Create branch from commit, at
    /// <paramref name="at"/>, and switches to it. What is uncommitted comes along.
    /// </summary>
    public static async void NewBranch(Control owner, string repo, string name, GitCommit? at = null)
    {
        using var form = new GitTextForm(
            "New branch",
            NewBranchQuestion(repo, at),
            "Name:",
            name,
            "Create branch",
            [],
            namedAs: "Will be created as");
        if (await ShowingForm(form, owner) != DialogResult.OK)
        {
            return;
        }

        var branch = form.Value;
        _ = RunOnBranch($"Git new branch {branch}", repo, cancel => GitBranches.Create(repo, branch, cancel, at?.Sha));
    }

    /// <summary>
    /// What New branch asks: where the branch is made, the commit checked out or the one History
    /// picked, its short SHA and subject, and what becomes of what is uncommitted.
    /// </summary>
    internal static string NewBranchQuestion(string repo, GitCommit? at)
    {
        var name = Path.GetFileName(repo);
        if (at == null)
        {
            return $"Make a branch in {name} at the commit checked out, and switch to it. Uncommitted changes come along.";
        }

        return $"Make a branch in {name} at this commit, and switch to it:\n{at.ShortSha} {at.Subject}\n\nUncommitted changes come along, unless git would have to overwrite them, when nothing is made.";
    }

    /// <summary>
    /// The right-click entries for a branch in the status bar's branches, as GitHub Desktop's:
    /// Rename… for a local one, Copy branch name, Checkout in new worktree… for any but one
    /// checked out, here or in another worktree, which git won't check out twice, then Delete…,
    /// but for one checked out in another worktree, which git won't delete, and one kept for good,
    /// the default branch or develop say, which Clean up branches never deletes either (see
    /// <see cref="GitBranches.Listing.IsKeptForGood"/>). Another branch has Merge,
    /// Squash and merge, Rebase and Compare with the one checked out; the one checked out has the
    /// Git menu's entries about it (see <see cref="BranchActions"/>). Once made, the worktree is
    /// opened with <paramref name="openFolder"/>.
    /// </summary>
    public static List<QuickMenu.Command?> BranchCommands(Control owner, string repo, GitBranches.Listing listing, GitBranches.Branch branch, Action<string> openFolder)
    {
        var current = !branch.Remote &&
                      branch.Name == listing.Current;
        List<QuickMenu.Command?> commands =
        [
            new("Rename…", () => RenameBranch(owner, repo, branch), Enabled: !branch.Remote),
            new("Copy branch name", () => FolderView.SetClipboardText(branch.Name)),
            new("Checkout in new worktree…", () => AddWorktree(owner, repo, branch, openFolder), Enabled: !current && branch.Worktree == null)
        ];

        // Another branch, with one checked out to bring it into, or compare it with.
        if (!current &&
            listing.Current is { } checkedOut)
        {
            commands.AddRange(
            [
                null,
                new($"Merge into {checkedOut}…", () => StartMergeBranch(owner, repo, GitMerging.Kind.Merge, branch.Name))
                {
                    Glyph = Icons.Branch
                },
                new($"Merge {checkedOut} into this…", () => Underway.Start("gitMergeInto", [repo], () => MergeInto(owner, repo, branch.Name)))
                {
                    Glyph = Icons.MergeInto
                },
                new($"Squash and merge into {checkedOut}…", () => StartMergeBranch(owner, repo, GitMerging.Kind.Squash, branch.Name))
                {
                    Glyph = Icons.Squash
                },
                new($"Rebase {checkedOut} onto this…", () => StartMergeBranch(owner, repo, GitMerging.Kind.Rebase, branch.Name))
                {
                    Glyph = Icons.Rebase
                },
                new($"Compare {checkedOut} to this", () => CompareToBranch(owner, repo, branch.Name))
                {
                    Glyph = Icons.History
                }
            ]);
        }

        // The branch checked out has the Git menu's entries about it, as the status bar's branch
        // does, but for Switch branch…, as the branches are the switcher.
        if (current)
        {
            commands.Add(null);
            commands.AddRange(
                BranchActions(owner, repo, detached: false)
                    .Where(_ => _?.Id != "gitSwitchBranch"));
        }

        commands.Add(null);
        commands.Add(new("Delete…", () => DeleteBranch(owner, repo, listing, branch), Enabled: branch.Worktree == null && !listing.IsKeptForGood(branch)));
        return commands;
    }

    static async void RenameBranch(Control owner, string repo, GitBranches.Branch branch)
    {
        var description = $"Rename {branch.Name} in {Path.GetFileName(repo)}.";
        if (branch.Upstream != null)
        {
            description += $" The branch it tracks, {branch.Upstream}, keeps its name.";
        }

        using var form = new GitTextForm("Rename branch", description, "Name:", branch.Name, "Rename", [], namedAs: "Will be renamed to");
        if (await ShowingForm(form, owner) != DialogResult.OK ||
            form.Value == branch.Name)
        {
            return;
        }

        var name = form.Value;
        _ = RunOnBranch($"Git rename {branch.Name} to {name}", repo, cancel => GitBranches.Rename(repo, branch.Name, name, cancel));
    }

    // Asks where, beside the repository unless told otherwise, then opens the worktree once it
    // is made: in a tab, as a repository in the code folder, so its branch is in the status bar.
    static async void AddWorktree(Control owner, string repo, GitBranches.Branch branch, Action<string> openFolder)
    {
        using var form = new GitTextForm(
            "Checkout in new worktree",
            $"Check {branch.Name} out in a folder of its own, sharing {Path.GetFileName(repo)}'s commits and branches, and open it.",
            "Folder:",
            GitBranches.WorktreeFolder(repo, branch),
            "Create worktree",
            []);
        if (await ShowingForm(form, owner) != DialogResult.OK)
        {
            return;
        }

        var folder = Path.GetFullPath(form.Value, Path.GetDirectoryName(repo) ?? repo);
        var entry = await RunOnBranch($"Git worktree for {branch.Name}", repo, cancel => GitBranches.AddWorktree(repo, branch, folder, cancel));
        if (entry.State == ActionLog.State.Succeeded &&
            !owner.IsDisposed)
        {
            openFolder(folder);
        }
    }

    // Asks first, as it can't be undone. The branch checked out is switched off first, to the
    // default branch, or else the one switched to most recently, as GitHub Desktop does.
    static void DeleteBranch(Control owner, string repo, GitBranches.Listing listing, GitBranches.Branch branch)
    {
        GitBranches.Branch? switchTo = null;
        if (!branch.Remote &&
            branch.Name == listing.Current)
        {
            switchTo = SwitchOffTo(listing, branch);
            if (switchTo == null)
            {
                var why = $"{branch.Name} is the only branch, so can't be deleted.";
                if (listing.All.Any(_ => _.Name != branch.Name))
                {
                    why = $"{branch.Name} is checked out, and every other branch is checked out in another worktree, so there is none to switch to first. It can't be deleted from here.";
                }

                MessageBoxes.Show(owner, why, "Delete branch", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
        }

        if (AskDelete(owner, branch, switchTo, BranchCleanup.RemoteToDelete(listing, branch)) is not { } alsoOnRemote)
        {
            return;
        }

        // A local branch's entry stays until cleared, rather than leaving after a minute as one
        // that went well does: the commit the branch was at, which is what gets it back, is
        // nowhere else, and the prompt says it is there.
        _ = RunOnBranch(
            $"Git delete branch {branch.Name}",
            repo,
            cancel => GitBranches.Delete(repo, branch, alsoOnRemote, switchTo, cancel),
            stays: !branch.Remote);
    }

    /// <summary>
    /// The branch to switch to before deleting <paramref name="branch"/>, the one checked out:
    /// the first other branch the list has: the default branch, else a long-lived one, develop
    /// say, else the one switched to most recently, else any other. Not one another worktree has
    /// checked out, as the default branch is, in the main one, for a branch deleted in a
    /// worktree: git won't check it out in two. Nor one only on the remote whose name a local
    /// branch has already, main tracking upstream's say, with origin/main listed: switching to
    /// it makes the local branch, which git refuses where there is one. Null when there is no
    /// other.
    /// </summary>
    internal static GitBranches.Branch? SwitchOffTo(GitBranches.Listing listing, GitBranches.Branch branch)
    {
        var local = listing.All
            .Where(_ => !_.Remote)
            .Select(_ => _.Name)
            .Append(branch.Name)
            .ToHashSet(StringComparer.Ordinal);
        return listing.All.FirstOrDefault(_ => _.Name != branch.Name &&
                                               _.Worktree == null &&
                                               (!_.Remote || !local.Contains(GitBranches.LocalName(_))));
    }

    /// <summary>
    /// Asks whether to delete <paramref name="branch"/>, switching first to
    /// <paramref name="switchTo"/> where that isn't null: null when not, otherwise whether to
    /// delete <paramref name="remote"/>, the branch it tracks on the remote, too, offered only
    /// where Clean up branches would delete it from there (see
    /// <see cref="BranchCleanup.RemoteToDelete(GitBranches.Listing, GitBranches.Branch)"/>).
    /// Tests answer for the user.
    /// </summary>
    internal static Func<Control, GitBranches.Branch, GitBranches.Branch?, string?, bool?> AskDelete = (owner, branch, switchTo, remote) =>
    {
        var heading = $"Delete branch {branch.Name}?";
        var text = "This can't be undone. The commit it was at is in the Actions panel's details.";
        if (branch.Remote)
        {
            heading = $"Delete {branch.Name} from {branch.Name[..branch.Name.IndexOf('/')]}?";
            text = "This can't be undone.";
        }

        if (switchTo != null)
        {
            text = $"It's checked out, so {switchTo.Name} will be, first. {text}";
        }

        var delete = new TaskDialogButton("Delete");
        var cancel = TaskDialogButton.Cancel;
        var page = new TaskDialogPage
        {
            Caption = "Delete branch",
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Warning,
            Buttons =
            {
                delete,
                cancel
            },
            DefaultButton = cancel,
            AllowCancel = true
        };
        if (remote != null)
        {
            page.Verification = new($"Also delete {remote}");
        }

        if (MessageBoxes.ShowDialog(owner, page) != delete)
        {
            return null;
        }

        return page.Verification?.Checked == true;
    };

    // Looking for the repositories reads two levels of folders, so that is off the UI thread, as
    // Pull's is, and Discard's, and so is looking in them, each at once. Then it asks for the
    // commit message, where there is anything to commit, or only whether to push, where there
    // isn't, which Push without asking doesn't ask. One known to have diverged from origin is
    // asked about before git looks in it, as git status writes the index as it does, and the
    // state known is then no longer fresh.
    internal static async Task Push(Control owner, IReadOnlyList<string> folders, Settings settings)
    {
        var (repos, diverged, (changed, untracked)) = await Task.Run(() =>
        {
            var found = CodeCommands.FindRepos(folders, settings.CodeDirectory);
            var known = KnownToBeRefused(found);
            return (found, known, CodeCommands.FindToCommit(found));
        });
        if (repos.Count == 0)
        {
            NoRepos("Git push", folders);
            return;
        }

        if (owner.IsDisposed)
        {
            return;
        }

        // Refused, so asked as the status bar's commits ahead ask: to pull, then push.
        if (!changed &&
            diverged != null)
        {
            GitStatusActions.Act(owner, GitState.PartKind.Ahead, repos[0], diverged, settings);
            return;
        }

        string? message = null;
        if (changed)
        {
            message = AskCommitMessage(owner, repos, untracked);
            if (message == null)
            {
                return;
            }
        }
        else if (!settings.PushWithoutAsking &&
                 MessageBoxes.Show(owner, PushOnlyQuestion(repos), "Git push", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
        {
            return;
        }

        await ActionLog.Run(
            "Git push",
            folders,
            async (progress, cancel) =>
            {
                var results = await CodeCommands.Push(repos, message, progress, cancel);
                // Before the entry ends, as the status bar's own Push does.
                GitCache.MarkStale(repos);
                return CodeCommands.GitOutcome(results);
            });
    }

    // The state of the one repository, where GitCache knows it, fresh, to have diverged from the
    // branch on origin it tracks, as of the last fetch, so that origin would refuse a push. Null
    // where it isn't known to have, or of several, which Push says afterwards.
    static GitState? KnownToBeRefused(IReadOnlyList<string> repos)
    {
        if (repos is [var repo] &&
            GitCache.TryGet(repo, out var state, out _, out var fresh) &&
            fresh &&
            state is {Ahead: > 0, Behind: > 0} &&
            state.UpstreamName?.StartsWith("origin/", StringComparison.Ordinal) == true)
        {
            return state;
        }

        return null;
    }

    /// <summary>
    /// What Tag knows of a repository as it asks: its state, the tags its commit checked out has
    /// already, and the commit's subject. A state that couldn't be read is null, and says nothing.
    /// <paramref name="Goes"/> is what goes to origin with the tag, or that the branch is
    /// refused it, and <paramref name="OnceCommitted"/> why it would be refused it once what is
    /// uncommitted were committed first, where it would: each as what tags decides it,
    /// <see cref="CodeCommands.BranchToPushWithTag"/> and
    /// <see cref="CodeCommands.RefusedOnceCommitted"/>, rather than worked out again from the
    /// state. Worked out here, a branch tracking a fork's, and diverged from that, was said to
    /// need pulling, and Tag couldn't be pressed, though its tag goes to origin alone.
    /// </summary>
    internal sealed record TagRead(string Repo, GitState? State, IReadOnlyList<string> AtHead, string? Subject = null, CodeCommands.WithTag Goes = default, CodeCommands.RepoResult? OnceCommitted = null)
    {
        /// <summary>
        /// Whether it is left untagged, its branch diverged from origin's, to be pulled first.
        /// </summary>
        public bool Refused => Goes.Failed != null;

        /// <summary>
        /// Whether its commits origin's branch hasn't got go with the tag.
        /// </summary>
        public bool TakesCommits =>
            Goes is
            {
                BranchRef: not null,
                NewBranch: false,
                Ahead: > 0
            };

        /// <summary>
        /// Whether its branch goes with the tag, as origin hasn't got it: one tracking none, or
        /// one whose branch on origin has gone, which the push makes again.
        /// </summary>
        public bool TakesBranch =>
            State?.Commit != null &&
            Goes.BranchRef != null &&
            !TakesCommits;

        /// <summary>
        /// Whether no branch is checked out, so the tag goes alone.
        /// </summary>
        public bool Detached =>
            State?.Commit != null &&
            Goes is
            {
                Branch: null,
                BranchRef: null,
                Failed: null
            };

        /// <summary>
        /// Why what it has uncommitted can't be committed first, where it can't: its branch has
        /// diverged from origin's, or would have with a commit more, being behind it. Null where
        /// it can be, or nothing is uncommitted.
        /// </summary>
        public CodeCommands.RepoResult? CommitFirstRefused
        {
            get
            {
                if (State is not {Changes: > 0})
                {
                    return null;
                }

                return Goes.Failed ?? OnceCommitted;
            }
        }

        /// <summary>
        /// The commit checked out, as History shows it: its short SHA, then its subject. Null
        /// before the first commit, or where the state couldn't be read.
        /// </summary>
        public string? Commit
        {
            get
            {
                if (State?.Commit is not { } sha)
                {
                    return null;
                }

                var shortSha = sha[..Math.Min(7, sha.Length)];
                if (string.IsNullOrEmpty(Subject))
                {
                    return shortSha;
                }

                return $"{shortSha} {Subject}";
            }
        }
    }

    // Reads each repository afresh, off the UI thread, as what the menu knew may be a while old,
    // then asks for the tag's name, saying what goes with it.
    static async Task Tag(Control owner, IReadOnlyList<string> folders, string? codeFolder)
    {
        var reads = await Task.Run(() => CodeCommands.InParallel(
            CodeCommands.FindRepos(folders, codeFolder),
            ReadForTag));
        if (reads.Count == 0)
        {
            NoRepos("Git tag", folders);
            return;
        }

        if (owner.IsDisposed)
        {
            return;
        }

        using var form = new TagForm(reads);
        if (await ShowingForm(form, owner) != DialogResult.OK)
        {
            return;
        }

        var name = form.TagName;
        var message = form.CommitMessage;
        var repos = reads
            .Select(_ => _.Repo)
            .ToList();
        await ActionLog.Run(
            "Git tag",
            folders,
            async (progress, cancel) =>
            {
                var results = await TagEach(reads, name, message, progress, cancel);
                GitCache.MarkStale(repos);
                return CodeCommands.GitOutcome(results);
            });
    }

    /// <summary>
    /// Tags the commit each repository read has checked out with <paramref name="name"/>, and
    /// pushes the tag, as <see cref="CodeCommands"/>' Tag does, committing what is uncommitted
    /// first where there is a <paramref name="message"/>. A repository whose commit would then
    /// be refused the tag, its branch diverged from origin's or behind it, is left as it is
    /// instead, saying why, as the question said it would be: committed in all the same, it
    /// kept a commit pushed nowhere, and no tag.
    /// </summary>
    internal static async Task<List<CodeCommands.RepoResult>> TagEach(IReadOnlyList<TagRead> reads, string name, string? message, IProgress<string>? progress = null, Cancel cancel = default)
    {
        bool LeftAsItIs(TagRead read) =>
            message != null &&
            read.CommitFirstRefused != null;

        var repos = reads
            .Where(_ => !LeftAsItIs(_))
            .Select(_ => _.Repo)
            .ToList();
        var results = await CodeCommands.Tag(repos, name, progress, cancel, message);
        results.AddRange(
            reads
                .Where(LeftAsItIs)
                .Select(_ => _.CommitFirstRefused!));
        return results;
    }

    // What goes with the tag, and whether a commit made first would be refused it, are asked of
    // what tags: see TagRead. The second only where there is something to commit.
    internal static TagRead ReadForTag(string repo)
    {
        var state = GitState.FromGit(repo, Cancel.None);
        var atHead = CodeCommands.Git(repo, "tag", "--points-at", "HEAD");
        List<string> tags = [];
        if (atHead.Succeeded)
        {
            tags = [.. atHead.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
        }

        string? subject = null;
        var log = CodeCommands.Git(repo, "log", "-1", "--format=%s", "HEAD");
        if (log.Succeeded)
        {
            subject = log.Output.Trim();
        }

        CodeCommands.RepoResult? onceCommitted = null;
        if (state is {Changes: > 0})
        {
            onceCommitted = CodeCommands.RefusedOnceCommitted(repo);
        }

        return new(repo, state, tags, subject, CodeCommands.BranchToPushWithTag(repo), onceCommitted);
    }

    /// <summary>
    /// What Tag asks: what it tags, each commit with its short SHA and subject, then what else goes, or doesn't: commits not yet pushed,
    /// which go with the tag, a branch origin hasn't got, which goes too, no branch, so the tag
    /// goes alone, a branch diverged from origin's, left till pulled, the tags the commit has
    /// already, and changes not committed, which aren't in the tag unless committed first, or
    /// can't be committed first till pulled, on a branch behind origin's.
    /// </summary>
    internal static string TagQuestion(IReadOnlyList<TagRead> reads)
    {
        var lines = new List<string>();
        if (reads.Count == 1)
        {
            var read = reads[0];
            var name = Path.GetFileName(read.Repo);
            if (read.Commit is { } commit)
            {
                lines.Add($"Tag the commit {name} has checked out, and push the tag to origin:");
                lines.Add(commit);
            }
            else
            {
                lines.Add($"Tag the commit {name} has checked out, and push the tag to origin.");
            }

            var branch = read.Goes.Branch;
            if (read.Refused)
            {
                lines.Add($"{branch} and origin's have each got commits the other hasn't, so it can't be tagged till pulled.");
            }
            else if (read.TakesCommits)
            {
                var ahead = read.Goes.Ahead;
                var go = ahead == 1 ? "goes" : "go";
                lines.Add($"Its {GitState.CountOf(ahead, "commit")} not yet pushed {go} with the tag, so origin's {branch} has the commit tagged.");
            }
            else if (read.TakesBranch)
            {
                lines.Add($"{branch} goes to origin with the tag, as origin hasn't got it yet.");
            }
            else if (read.Detached)
            {
                lines.Add("No branch is checked out, so the tag goes alone.");
            }

            // Nothing of the changes where it can't be tagged at all.
            if (read is {Refused: false, State: {Changes: > 0} state})
            {
                var changes = GitState.CountOf(state.Changes, "uncommitted change");
                if (read.CommitFirstRefused == null)
                {
                    lines.Add($"Its {changes} won't be in the tag unless committed first, when the tag goes on the new commit instead.");
                }
                else
                {
                    lines.Add($"Its {changes} won't be in the tag, and can't be committed first till pulled: {branch} is behind origin's, so with a commit of its own each would have commits the other hasn't.");
                }
            }

            if (read.AtHead.Count > 0)
            {
                lines.Add($"The commit is tagged {string.Join(", ", read.AtHead)} already.");
            }

            return string.Join("\n\n", lines);
        }

        // Each repository with its commit, as many as fit, rather than Describe's names alone.
        lines.Add($"Tag the commit each of {reads.Count} repositories has checked out, and push the tag to origin:");
        var listed = reads
            .Take(8)
            .Select(_ =>
            {
                var name = Path.GetFileName(_.Repo);
                if (_.Commit is { } commit)
                {
                    return $"{name}: {commit}";
                }

                return name;
            })
            .ToList();
        if (reads.Count > 8)
        {
            listed.Add($"and {reads.Count - 8} more");
        }

        lines.Add(string.Join('\n', listed));

        void Note(Func<TagRead, bool> applies, string one, string several)
        {
            var names = reads
                .Where(applies)
                .Select(_ => Path.GetFileName(_.Repo))
                .ToList();
            if (names.Count == 0)
            {
                return;
            }

            var list = names[0];
            if (names.Count > 1)
            {
                list = $"{string.Join(", ", names[..^1])} and {names[^1]}";
            }

            if (names.Count == 1)
            {
                lines.Add($"{list} {one}");
            }
            else
            {
                lines.Add($"{list} {several}");
            }
        }

        Note(_ => _.Refused, "has diverged from origin, so won't be tagged till pulled.", "have diverged from origin, so won't be tagged till pulled.");
        Note(_ => _.TakesCommits, "has commits not yet pushed, which go with the tag.", "have commits not yet pushed, which go with the tag.");
        Note(_ => _.TakesBranch, "is on a branch origin hasn't got yet, which goes with the tag.", "are on branches origin hasn't got yet, which go with the tag.");
        Note(_ => _.Detached, "has no branch checked out, so the tag goes alone.", "have no branch checked out, so the tag goes alone.");
        Note(_ => _.AtHead.Count > 0, "is tagged already.", "are tagged already.");
        Note(_ => _.State is {Changes: > 0} && _.CommitFirstRefused == null, "has uncommitted changes, which won't be in the tag unless committed first.", "have uncommitted changes, which won't be in the tag unless committed first.");
        Note(_ => _ is {Refused: false, CommitFirstRefused: not null}, "is behind origin, so won't be tagged with its changes committed first till pulled.", "are behind origin, so won't be tagged with their changes committed first till pulled.");
        return string.Join("\n\n", lines);
    }

    /// <summary>
    /// The tag to offer: the one after each repository's most recent, 2.0.1 after 2.0.0, v1.3
    /// after v1.2, 2024.01.06 after 2024.01.05, where it is the same for every one. Nothing
    /// where they differ, or a tag isn't numbers and dots, a pre-release say, whose next there
    /// is no telling.
    /// </summary>
    internal static string SuggestTag(IReadOnlyList<TagRead> reads)
    {
        var next = reads
            .Select(_ => NextTag(_.State?.Tag))
            .Distinct()
            .ToList();
        if (next is [{ } only])
        {
            return only;
        }

        return "";
    }

    internal static string? NextTag(string? tag)
    {
        if (tag == null)
        {
            return null;
        }

        var prefix = "";
        var numbers = tag;
        if (tag.StartsWith('v') ||
            tag.StartsWith('V'))
        {
            prefix = tag[..1];
            numbers = tag[1..];
        }

        var parts = numbers.Split('.');
        if (parts.Length == 0 ||
            !parts.All(_ => _.Length > 0 && _.All(char.IsAsciiDigit)) ||
            !long.TryParse(parts[^1], out var last))
        {
            return null;
        }

        // Kept as wide as it was, where zeros made it so: without them, 2024.01.6 was offered
        // after 2024.01.05. One with no zero left to use grows, 100 after 099, as 10 after 9.
        parts[^1] = (last + 1)
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(parts[^1].Length, '0');
        return prefix + string.Join('.', parts);
    }

    /// <summary>
    /// History's Tag: asks for the tag's name, then tags the commit picked, rather than the one
    /// checked out, and pushes the tag, with the commit, and those before it, where origin's
    /// branch hasn't got it yet. What goes is read off the UI thread first, for the question to
    /// say. The repository is read again once it is done, for History to show the tag, and the
    /// commits pushed as pushed.
    /// </summary>
    internal static async void TagCommit(Control owner, string repo, GitCommit commit)
    {
        var goes = await Task.Run(() => CodeCommands.BranchToPushWithTag(repo, commit.Sha));
        if (owner.IsDisposed)
        {
            return;
        }

        using var form = new GitTextForm(
            "Git tag",
            TagCommitQuestion(goes),
            "Tag:",
            "",
            "Tag",
            [],
            namedAs: "Will be created as");
        if (await ShowingForm(form, owner) != DialogResult.OK)
        {
            return;
        }

        var name = form.Value;
        _ = ActionLog.Run(
            "Git tag",
            [repo],
            async (progress, cancel) =>
            {
                var results = await CodeCommands.Tag([repo], name, commit.Sha, progress, cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome(results);
            });
    }

    /// <summary>
    /// What History's Tag says above the name asked for, as GitHub Desktop's Create a tag asks
    /// for a name and no more: nothing of the commit, picked from the list where its SHA and
    /// subject are, a subject that can run to a paragraph. Only what else goes with the tag,
    /// which the list doesn't say: the commit, and those before it, not yet on origin's branch;
    /// a branch origin hasn't got; or that a branch diverged from origin's is left till pulled.
    /// Empty where the tag goes alone.
    /// </summary>
    internal static string TagCommitQuestion(CodeCommands.WithTag goes = default)
    {
        var branch = goes.Branch;
        if (goes.Failed != null)
        {
            return $"{branch} and origin's have each got commits the other hasn't, so this commit can't be tagged till pulled.";
        }

        if (goes.BranchRef == null)
        {
            return "";
        }

        if (goes.NewBranch)
        {
            return $"{branch} goes to origin with the tag, up to this commit, as origin hasn't got it yet.";
        }

        if (goes.Ahead > 1)
        {
            var before = goes.Ahead - 1;
            return $"This commit and the {GitState.CountOf(before, "commit")} before it not yet pushed go with the tag, so origin's {branch} has the commit tagged.";
        }

        return $"This commit isn't pushed yet, so it goes with the tag, and origin's {branch} has the commit tagged.";
    }

    /// <summary>
    /// What History's Delete tag asks: the commit picked, its short SHA and subject.
    /// </summary>
    internal static string DeleteTagQuestion(string repo, GitCommit commit) =>
        $"Delete a tag of this commit from {Path.GetFileName(repo)}, and from origin:\n{commit.ShortSha} {commit.Subject}\n\nThis cannot be undone.";

    /// <summary>
    /// History's Revert commit: asks, then commits what undoes the commit picked, on the branch
    /// checked out, without pushing it, and reads the repository again, for History to show it.
    /// </summary>
    internal static void RevertCommit(Control owner, string repo, GitCommit commit)
    {
        var answer = MessageBoxes.Show(
            owner,
            $"Revert {commit.ShortSha} \"{commit.Subject}\" in {Path.GetFileName(repo)}?\n\nA new commit undoes its changes. It isn't pushed.",
            "Git revert",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);
        if (answer != DialogResult.OK)
        {
            return;
        }

        _ = ActionLog.Run(
            "Git revert",
            [repo],
            async (_, cancel) =>
            {
                var results = await CodeCommands.Revert(repo, commit, cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome(results);
            });
    }

    /// <summary>
    /// History's Checkout commit: asks, then checks the commit picked out on no branch, as GitHub
    /// Desktop's does, and reads the repository again.
    /// </summary>
    internal static void CheckoutCommit(Control owner, string repo, GitCommit commit)
    {
        var answer = MessageBoxes.Show(
            owner,
            CheckoutCommitQuestion(repo, commit),
            "Git checkout commit",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);
        if (answer != DialogResult.OK)
        {
            return;
        }

        _ = RunOnBranch($"Git checkout {commit.ShortSha}", repo, cancel => GitBranches.CheckoutCommit(repo, commit.Sha, cancel));
    }

    /// <summary>
    /// What History's Checkout commit asks: which commit, by its short SHA and subject, what
    /// becomes of what is uncommitted, and of a commit made there.
    /// </summary>
    internal static string CheckoutCommitQuestion(string repo, GitCommit commit) =>
        $"Check out {commit.ShortSha} \"{commit.Subject}\" in {Path.GetFileName(repo)}, on no branch?\n\nUncommitted changes come along, unless git would have to overwrite them, when nothing is checked out. A commit made there is on no branch until one is made at it, with Create branch from commit.";

    /// <summary>
    /// History's Cherry-pick: asks, then makes the commit picked, of another branch, again on
    /// <paramref name="branch"/>, the branch checked out, without pushing it, and reads the
    /// repository again, for History to show it. Stopped by conflicts, it is left part way, and
    /// Changes shows it, to settle them and continue it, or abort it.
    /// </summary>
    internal static void CherryPick(Control owner, string repo, GitCommit commit, string branch)
    {
        var answer = MessageBoxes.Show(
            owner,
            CherryPickQuestion(repo, commit, branch),
            "Git cherry-pick",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);
        if (answer != DialogResult.OK)
        {
            return;
        }

        _ = ActionLog.Run(
            "Git cherry-pick",
            [repo],
            async (_, cancel) =>
            {
                var result = await Task.Run(() => GitMerging.CherryPick(repo, commit, cancel), cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome([result]);
            });
    }

    /// <summary>
    /// What History's Cherry-pick asks: which commit, by its short SHA and subject, goes onto
    /// which branch, and what happens should it conflict.
    /// </summary>
    internal static string CherryPickQuestion(string repo, GitCommit commit, string branch) =>
        $"Cherry-pick {commit.ShortSha} \"{commit.Subject}\" onto {branch} in {Path.GetFileName(repo)}?\n\nA new commit on {branch} makes its changes, with its message and author. It isn't pushed. Should it conflict, it is left part way, for the conflicts to be settled in Changes, where it can be continued or aborted.";

    /// <summary>
    /// History's Undo commit: asks, then takes the last commit off the branch, its changes left
    /// uncommitted, and reads the repository again. True once it is undone, for its message to go
    /// in Changes, to commit again.
    /// </summary>
    internal static async Task<bool> UndoCommit(Control owner, string repo, GitCommit commit, bool uncommitted)
    {
        var draft = CommitDrafts.Of(repo);
        var typed = draft.Summary.Trim().Length > 0 ||
                    draft.Description.Trim().Length > 0;
        var answer = MessageBoxes.Show(
            owner,
            UndoCommitQuestion(repo, commit, uncommitted, typed),
            "Git undo commit",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Question);
        if (answer != DialogResult.OK)
        {
            return false;
        }

        var entry = await ActionLog.Run(
            "Git undo commit",
            [repo],
            async (_, cancel) =>
            {
                var results = await CodeCommands.UndoCommit(repo, commit, cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome(results);
            });
        return entry.State == ActionLog.State.Succeeded;
    }

    /// <summary>
    /// What History's Undo commit asks: the commit, what becomes of its changes and its message,
    /// of what is typed in Changes already, and of what is uncommitted already; for a merge, of
    /// the commits it merged; and for the first commit, of the branch.
    /// </summary>
    internal static string UndoCommitQuestion(string repo, GitCommit commit, bool uncommitted, bool typed)
    {
        var question = $"Undo {commit.ShortSha} \"{commit.Subject}\" in {Path.GetFileName(repo)}?\n\nIt comes off the branch, its changes left uncommitted, and its summary and description go in Changes, to commit again.";
        if (typed)
        {
            question += " They replace what is typed there.";
        }

        if (uncommitted)
        {
            question += "\n\nWhat is uncommitted already stays as it is, among its changes.";
        }

        if (commit.Parents.Count > 1)
        {
            question += "\n\nIt is a merge: what it brought in is left uncommitted, and the commits it merged are no longer on the branch.";
        }
        else if (commit.Parents.Count == 0)
        {
            question += "\n\nIt is the first commit: the branch is left with none, its files staged.";
        }

        return question;
    }

    /// <summary>
    /// History's Delete tag: asks which of the commit's tags, then deletes it from the repository
    /// and from origin, and reads the repository again.
    /// </summary>
    internal static async void DeleteCommitTag(Control owner, string repo, GitCommit commit)
    {
        var first = "";
        if (commit.Tags.Count > 0)
        {
            first = commit.Tags[0];
        }

        using var form = new GitTextForm(
            "Git delete tag",
            DeleteTagQuestion(repo, commit),
            "Tag:",
            first,
            "Delete",
            commit.Tags,
            isTagName: true);
        if (await ShowingForm(form, owner) != DialogResult.OK)
        {
            return;
        }

        var name = form.Value;
        _ = ActionLog.Run(
            "Git delete tag",
            [repo],
            async (progress, cancel) =>
            {
                var results = await CodeCommands.DeleteTag([repo], name, progress, cancel);
                GitCache.MarkStale([repo]);
                return CodeCommands.GitOutcome(results);
            });
    }

    // Discards what is uncommitted in the folders, having asked: a folder inside a repository
    // alone, as Purge purges it alone, otherwise every repository it holds, the files as they are
    // going to the Recycle Bin first, as the Changes pane's Discard sends them.
    internal static async Task Discard(Control owner, IReadOnlyList<string> folders, string? codeFolder)
    {
        var targets = await Task.Run(() => CodeCommands.DiscardTargets(folders, codeFolder));
        if (targets.Count == 0)
        {
            NoRepos("Git discard", folders);
            return;
        }

        if (owner.IsDisposed)
        {
            return;
        }

        var answer = MessageBoxes.Show(
            owner,
            DiscardQuestion(targets),
            "Git discard",
            MessageBoxButtons.OKCancel,
            MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.OK)
        {
            return;
        }

        var window = owner.FindForm()?.Handle ?? owner.Handle;
        await ActionLog.Run(
            "Git discard",
            folders,
            async (progress, cancel) =>
            {
                var results = await CodeCommands.Discard(
                    targets,
                    paths => FileOperations.Delete(window, paths, permanent: false),
                    progress,
                    cancel);
                return CodeCommands.GitOutcome(results);
            });
    }

    /// <summary>
    /// What Discard asks: where it discards, a folder inside a repository named for where it is
    /// in it, and that the files as they are go to the Recycle Bin.
    /// </summary>
    internal static string DiscardQuestion(IReadOnlyList<CodeCommands.Discarding> targets)
    {
        var where = Describe(targets.Select(_ => _.Repo).ToList());
        if (targets.Any(_ => _.Folders.Count > 0))
        {
            // Each, not how many: folders counted would read as repositories.
            var places = targets
                .SelectMany(Places)
                .ToList();
            where = string.Join(", ", places.Take(8));
            if (places.Count > 8)
            {
                where += $", and {places.Count - 8} more";
            }
        }

        return $"Discard every uncommitted change, and delete untracked files, in {where}?\n\nThe files as they are now go to the Recycle Bin.";

        static IEnumerable<string> Places(CodeCommands.Discarding target)
        {
            var name = Path.GetFileName(target.Repo);
            if (target.Folders.Count == 0)
            {
                return [name];
            }

            return target.Folders.Select(_ => $"{Path.GetRelativePath(target.Repo, _)} in {name}");
        }
    }

    // Deletes what git doesn't track, ignored files too. Finding the repositories can mean
    // reading a whole tree of folders, so that is off the UI thread. It asks once the dry run, in
    // the Actions panel, has found what will go, saying how much, and where it goes.
    static async Task Purge(Control owner, Settings settings, IReadOnlyList<string> selected)
    {
        var folders = await Task.Run(() => GitPurge.Folders(selected, settings.CodeDirectory ?? selected[0]));
        if (folders.Count == 0)
        {
            NoRepos("Git purge", selected);
            return;
        }

        if (owner.IsDisposed)
        {
            return;
        }

        var permanent = settings.PurgePermanently;
        var keep = settings.PurgeKeeps;
        var window = owner.FindForm()?.Handle ?? owner.Handle;
        await ActionLog.Run(
            "Git purge",
            selected,
            progress => GitPurge.Run(folders, permanent, window, progress, question => AskPurge(owner, question, permanent), keep));
    }

    // Where what was found goes is picked here, as each purge is asked, the button Options
    // prefers being the default. The window may have closed while the dry run ran.
    static GitPurge.Answer AskPurge(Control owner, string question, bool permanent)
    {
        var (page, recycle, outright) = PurgePage(question, permanent);
        TaskDialogButton answer;
        if (owner.IsDisposed)
        {
            answer = MessageBoxes.ShowDialog(page);
        }
        else
        {
            answer = MessageBoxes.ShowDialog(owner, page);
        }

        if (answer == recycle)
        {
            return GitPurge.Answer.RecycleBin;
        }

        if (answer == outright)
        {
            return GitPurge.Answer.Permanently;
        }

        return GitPurge.Answer.Cancel;
    }

    internal static (TaskDialogPage Page, TaskDialogButton Recycle, TaskDialogButton Outright) PurgePage(string question, bool permanent)
    {
        var recycle = new TaskDialogButton("Recycle Bin");
        var outright = new TaskDialogButton("Delete permanently");
        var page = new TaskDialogPage
        {
            Caption = "Git purge",
            Text = question,
            Icon = TaskDialogIcon.Warning,
            Buttons =
            {
                recycle,
                outright,
                TaskDialogButton.Cancel
            },
            DefaultButton = recycle,
            AllowCancel = true
        };
        if (permanent)
        {
            page.DefaultButton = outright;
        }

        return (page, recycle, outright);
    }

    static void UpdateNugets(Control owner, Settings settings, IReadOnlyList<string> folders, bool build = false)
    {
        var title = "Update NuGets";
        if (build)
        {
            title += " and build";
        }

        void Preview() =>
            Underway.Start("previewNugets", folders, () => PreviewNugets(owner, settings, folders, build));

        if (AskExcluded(owner, settings, title, folders, Preview) is not { } updating)
        {
            return;
        }

        var excluded = settings.ExcludedFromPackageUpdates();
        _ = ActionLog.Run(title, updating, progress => CodeCommands.UpdateNugets(updating, progress, build, excluded));
    }

    /// <summary>
    /// The folders to run an update on, of those picked. Any picked that is excluded from package
    /// updates, or is in a repository that is, is warned of first: whether to update it all the
    /// same, preview what would be updated instead, where <paramref name="startPreview"/> does, or,
    /// with others picked too, leave it out. Null where nothing is to be updated, cancelled say.
    /// Those only found in a folder picked are left out without asking.
    /// </summary>
    static IReadOnlyList<string>? AskExcluded(Control owner, Settings settings, string title, IReadOnlyList<string> folders, Action? startPreview = null)
    {
        var exclusions = settings.ExcludedFromPackageUpdates();
        var others = new List<string>();
        var excluded = new List<string>();
        foreach (var folder in folders)
        {
            if (exclusions.Find(_ => Locations.IsWithin(folder, _)) is { } exclusion)
            {
                excluded.Add(exclusion);
            }
            else
            {
                others.Add(folder);
            }
        }

        if (excluded.Count == 0)
        {
            return folders;
        }

        var (page, leaveOut, preview, proceed) = ExcludedPage(
            title,
            [.. excluded.Distinct(StringComparer.OrdinalIgnoreCase)],
            anyOthers: others.Count > 0,
            canPreview: startPreview != null);
        var answer = MessageBoxes.ShowDialog(owner, page);
        if (answer == proceed)
        {
            return folders;
        }

        if (answer == leaveOut)
        {
            return others;
        }

        if (answer == preview)
        {
            startPreview!();
        }

        return null;
    }

    // Cancel is the default, as leaving them alone is what was asked for when they were excluded.
    static (TaskDialogPage Page, TaskDialogButton LeaveOut, TaskDialogButton Preview, TaskDialogButton Proceed) ExcludedPage(string title, IReadOnlyList<string> excluded, bool anyOthers, bool canPreview)
    {
        var heading = $"{Path.GetFileName(excluded[0])} is excluded from package updates";
        var text = "Update it anyway?";
        var it = "it";
        var stays = "It stays excluded";
        if (excluded.Count > 1)
        {
            heading = $"{Repositories(excluded.Count)} are excluded from package updates";
            text = $"{NameList([.. excluded.Select(_ => Path.GetFileName(_))])}\n\nUpdate them anyway?";
            it = "them";
            stays = "They stay excluded";
        }

        var preview = new TaskDialogCommandLinkButton("Preview", "Find the updates first, making none, then pick which to make.");
        var proceed = new TaskDialogCommandLinkButton("Proceed", $"Update {it} this once. {stays}.");
        var leaveOut = new TaskDialogCommandLinkButton($"Leave {it} out", "Update only the others selected.");
        var cancel = TaskDialogButton.Cancel;
        var page = new TaskDialogPage
        {
            Caption = title,
            Heading = heading,
            Text = text,
            Icon = TaskDialogIcon.Warning,
            AllowCancel = true
        };
        if (anyOthers)
        {
            page.Buttons.Add(leaveOut);
        }

        if (canPreview)
        {
            page.Buttons.Add(preview);
        }

        page.Buttons.Add(proceed);
        page.Buttons.Add(cancel);
        page.DefaultButton = cancel;
        return (page, leaveOut, preview, proceed);
    }

    /// <summary>
    /// Finds, in the Actions panel, every update Update NuGets would make, making none, then asks
    /// which to make, and makes those ticked, at the versions found, building afterwards where asked
    /// to. Those to a version that hasn't reached the minimum publish age start unticked: nuget.config's
    /// where it sets one, the settings' elsewhere. The
    /// minimum publish age picked is kept for next time, cancelled or not. Nothing found, nothing is
    /// asked. Repositories excluded from package updates are left out, but for any picked, as
    /// nothing is updated unasked. <paramref name="build"/> has building afterwards ticked at first.
    /// </summary>
    internal static Task<ActionLog.Entry> PreviewNugets(Control owner, Settings settings, IReadOnlyList<string> folders, bool build = false)
    {
        var excluded = settings.ExcludedFromPackageUpdates();
        return ActionLog.Run(
            "Update NuGets",
            folders,
            async progress =>
            {
                var preview = await CodeCommands.PreviewNugets(folders, progress, excluded);
                if (preview.Changes.Count == 0)
                {
                    return CodeCommands.NugetOutcome(preview.Folder, [], preview.Problems);
                }

                if (StillOpen(owner) is not { } over)
                {
                    return new(false, "Cancelled", "");
                }

                progress.Report("Asking which to make");
                using var form = new NugetPreviewForm(preview.Folder, preview.Changes, settings.NuGetMinPublishAgeHours, ActionLog.Time.GetUtcNow(), build);
                var answer = await ShowingForm(form, over);
                if (form.MinPublishAgeHours != settings.NuGetMinPublishAgeHours)
                {
                    settings.NuGetMinPublishAgeHours = form.MinPublishAgeHours;
                    settings.Save();
                }

                if (answer != DialogResult.OK)
                {
                    return new(false, "Cancelled", "");
                }

                return await CodeCommands.ApplyNugets(folders, form.Picked, progress, form.Build, excluded);
            });
    }

    /// <summary>
    /// Clean up branches: reads, in the Actions panel, the local branches of every repository the
    /// folders are or hold, weighing each as <see cref="BranchCleanup"/> does, several repositories
    /// at once, then asks which to delete, saying which look done with, and deletes those ticked,
    /// here only: what they track on the remote is left there. The entry stays, with the
    /// commit each branch was at, which is what gets one back. How long without a commit makes a
    /// branch stale is kept for next time, cancelled or not. With nothing to weigh, nothing is
    /// asked. Repositories whose branches couldn't be read are among those that failed.
    /// </summary>
    internal static Task<ActionLog.Entry> CleanUpBranches(Control owner, Settings settings, IReadOnlyList<string> folders) =>
        ActionLog.Run(
            "Git clean up branches",
            folders,
            async (progress, cancel) =>
            {
                var listings = await Task.Run(
                    () =>
                    {
                        // A repository and its worktrees share their branches, so only the
                        // first of them is read, or each branch would be listed once for each.
                        var found = CodeCommands.FindRepos(folders, settings.CodeDirectory);
                        var repos = CodeCommands.SharingRepository(found)
                            .Select(_ => found[_[0]])
                            .ToList();
                        return CodeCommands.InParallel(
                            repos,
                            _ => BranchCleanup.Read(_, cancel),
                            _ =>
                            {
                                if (repos.Count > 1)
                                {
                                    progress.Report($"{_} of {repos.Count} read");
                                }
                            },
                            cancel);
                    },
                    cancel);
                cancel.ThrowIfCancellationRequested();
                var unread = listings
                    .Where(_ => _.Error != null)
                    .Select(BranchCleanup.Unread)
                    .ToList();
                var branches = listings
                    .SelectMany(_ => _.Branches)
                    .ToList();
                if (branches.Count == 0)
                {
                    if (unread.Count > 0)
                    {
                        return CodeCommands.GitOutcome(unread);
                    }

                    if (listings.Count == 0)
                    {
                        return CodeCommands.GitOutcome([]);
                    }

                    return new(true, "No branches to clean up", "");
                }

                if (StillOpen(owner) is not { } over)
                {
                    return new(false, "Cancelled", "");
                }

                progress.Report("Asking which to delete");
                using var form = new CleanUpBranchesForm(
                    branches,
                    settings.BranchStaleDays,
                    ActionLog.Time.GetUtcNow(),
                    listings
                        .SelectMany(_ => _.Omitted ?? [])
                        .ToList());
                var answer = await ShowingForm(form, over);
                if (form.StaleDays != settings.BranchStaleDays)
                {
                    settings.BranchStaleDays = form.StaleDays;
                    settings.Save();
                }

                if (answer != DialogResult.OK)
                {
                    return new(false, "Cancelled", "");
                }

                var picked = form.Picked;
                var fromRemote = form.IncludeRemote;

                // Asked again, every one listed, before any is deleted
                progress.Report("Asking to confirm");
                using var confirm = new ConfirmDeleteBranchesForm(picked, fromRemote);
                if (StillOpen(owner) is not { } again ||
                    await ShowingForm(confirm, again) != DialogResult.OK)
                {
                    return new(false, "Cancelled", "");
                }

                var results = await BranchCleanup.Delete(picked, fromRemote, progress, cancel);
                GitCache.MarkStale([.. results.Select(_ => _.Repo)]);
                var remoteDeleted = 0;
                if (fromRemote)
                {
                    remoteDeleted = picked.Count(_ => BranchCleanup.RemoteToDelete(_) != null);
                }

                return BranchCleanup.Outcome([.. unread, .. results], picked.Count, remoteDeleted);
            });

    // The window to ask over: the one clicked in, or, closed while what to ask was found, another
    // still open. None once every one has closed.
    static Control? StillOpen(Control owner)
    {
        if (!owner.IsDisposed)
        {
            return owner;
        }

        return Application.OpenForms
            .Cast<Form>()
            .FirstOrDefault(_ => !_.IsDisposed && _.Visible);
    }

    static void UpdateNpm(Control owner, Settings settings, IReadOnlyList<string> folders, bool build = false)
    {
        var title = "Update npm packages";
        if (build)
        {
            title += " and build";
        }

        if (AskExcluded(owner, settings, title, folders) is not { } updating)
        {
            return;
        }

        var excluded = settings.ExcludedFromPackageUpdates();
        _ = ActionLog.Run(title, updating, progress => NpmUpdate.Update(updating, progress, build, excluded));
    }

    // Nothing to ask about, but still worth a line in the panel saying so.
    static void NoRepos(string title, IReadOnlyList<string> folders) =>
        _ = ActionLog.Run(title, folders, _ => Task.FromResult(CodeCommands.GitOutcome([])));

    // "Lode", or "12 repositories" with the first few named.
    internal static string Describe(IReadOnlyList<string> repos)
    {
        if (repos.Count == 1)
        {
            return Path.GetFileName(repos[0]);
        }

        var names = repos.Take(8).Select(Path.GetFileName);
        var more = "";
        if (repos.Count > 8)
        {
            more = $", and {repos.Count - 8} more";
        }

        return $"{repos.Count} repositories ({string.Join(", ", names)}{more})";
    }

    // Asks for the commit message, which doubles as the confirmation. Null when cancelled.
    static string? AskCommitMessage(Control owner, IReadOnlyList<string> repos, CodeCommands.Untracked untracked)
    {
        using var form = new GitTextForm(
            "Git push",
            PushQuestion(repos, untracked.NewFiles, untracked.Repos),
            "Commit message:",
            defaultCommitMessage,
            "Push",
            []);
        if (form.ShowDialog(owner) != DialogResult.OK)
        {
            return null;
        }

        return form.Value;
    }

    /// <summary>
    /// What Push asks: what it commits, and how many new files go in with it, as git doesn't
    /// track them yet and a stray one, not ignored, would go in too; then the repositories of
    /// their own inside, <paramref name="leftOut"/>, a clone or a worktree say, which it leaves
    /// out, as git would commit each only as a link to its commit.
    /// </summary>
    internal static string PushQuestion(IReadOnlyList<string> repos, int newFiles, IReadOnlyList<string>? leftOut = null)
    {
        var question = $"Commit all changes in {Describe(repos)} and push to origin.";
        if (newFiles > 0)
        {
            question = $"Commit all changes in {Describe(repos)}, including {GitState.CountOf(newFiles, "new file")}, and push to origin.";
        }

        if (leftOut is not {Count: > 0})
        {
            return question;
        }

        // Each where it is in its repository, or, of several repositories, from the folder
        // holding them, so it says which repository it is in.
        var from = repos[0];
        if (repos.Count > 1)
        {
            from = CodeCommands.CommonFolder(repos);
        }

        var names = leftOut
            .Take(8)
            .Select(_ => Path.GetRelativePath(from, _))
            .ToList();
        if (leftOut.Count > 8)
        {
            names.Add($"and {leftOut.Count - 8} more");
        }

        if (leftOut.Count == 1)
        {
            return $"{question}\n\nLeaves out {names[0]}, a repository of its own inside, which git would commit only as a link to its commit.";
        }

        return $"{question}\n\nLeaves out {leftOut.Count} repositories of their own inside, which git would commit only as links to their commits: {string.Join(", ", names)}.";
    }

    /// <summary>
    /// What Push asks where nothing is uncommitted: only whether to push, there being nothing
    /// for a message to commit.
    /// </summary>
    internal static string PushOnlyQuestion(IReadOnlyList<string> repos) =>
        $"Push {Describe(repos)} to origin?\n\nNothing is uncommitted, so only what is committed goes.";

    /// <summary>
    /// Asks for the text a git action needs: Push's commit message, or a tag. With
    /// <paramref name="choices"/>, a drop-down of them, which can still be typed in. With
    /// <paramref name="namedAs"/>, "Will be created as" say, a new branch's or tag's name: what is
    /// typed is made a name git takes, as GitHub Desktop makes it, a line under the box saying
    /// what it will be where that isn't what was typed.
    /// </summary>
    internal sealed class GitTextForm : Form
    {
        Control input;

        // Whether what is typed is made a name git takes: a new branch's or tag's.
        bool makesName;

        public string Value
        {
            get
            {
                var typed = input.Text.Trim();
                if (!makesName)
                {
                    return typed;
                }

                return RefName.Sanitized(typed);
            }
        }

        public GitTextForm(string title, string description, string prompt, string text, string accept, IReadOnlyList<string> choices, bool isTagName = false, string? namedAs = null)
        {
            makesName = namedAs != null;
            if (choices.Count > 0)
            {
                var combo = new ComboBox
                {
                    Name = "value",
                    Width = 380,
                    DropDownStyle = ComboBoxStyle.DropDown
                };
                combo.Items.AddRange([.. choices]);
                input = combo;
            }
            else
            {
                input = new TextBox
                {
                    Name = "value",
                    Width = 380
                };
            }

            AutoScaleDimensions = new(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new(9);

            input.Text = text;
            // Selectable, for a SHA, subject or tag in it to be copied. With nothing to say,
            // it takes no room: the name is asked for and no more.
            var question = new SelectableText(description, 380)
            {
                Name = "question",
                Margin = new(3, 3, 3, 6),
                Visible = description.Length > 0
            };
            var label = new Label
            {
                AutoSize = true,
                Margin = new(3, 6, 3, 6),
                Text = prompt
            };
            var push = new Button
            {
                Name = "accept",
                Text = accept,
                DialogResult = DialogResult.OK,
                AutoSize = true
            };
            var cancel = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                AutoSize = true
            };
            AcceptButton = push;
            CancelButton = cancel;
            var note = new Label
            {
                Name = "note",
                AutoSize = true,
                MaximumSize = new(380, 0),
                Margin = new(3, 6, 3, 0),
                Visible = false
            };

            // Git refuses an empty commit message, and a tag with a space in it.
            input.TextChanged += (_, _) => Changed();
            Changed();

            void Changed()
            {
                push.Enabled = IsValid(Value, isTagName);
                if (namedAs == null)
                {
                    return;
                }

                // Set only when it says something else: the form is laid out again for it.
                var text = NameNote(input.Text.Trim(), namedAs);
                if (note.Text != text)
                {
                    note.Text = text;
                }

                note.Visible = text.Length > 0;
            }

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Anchor = AnchorStyles.Right,
                Margin = new(0, 9, 0, 0)
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(push);

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Location = new(Padding.Left, Padding.Top)
            };
            layout.Controls.Add(question);
            layout.Controls.Add(label);
            layout.Controls.Add(input);
            layout.Controls.Add(note);
            layout.Controls.Add(buttons);
            Controls.Add(layout);
        }

        /// <summary>
        /// What the line under the box says of <paramref name="typed"/>, as GitHub Desktop says
        /// it: the name it will be, after <paramref name="namedAs"/>, where that isn't what was
        /// typed, or that no name can be made of it. Nothing where it is a name git takes as it
        /// is, or nothing is typed.
        /// </summary>
        internal static string NameNote(string typed, string namedAs)
        {
            var name = RefName.Sanitized(typed);
            if (name == typed)
            {
                return "";
            }

            if (name.Length == 0)
            {
                return $"{typed} is not a valid name.";
            }

            return $"{namedAs} {name}.";
        }

        internal static bool IsValid(string value, bool isTagName)
        {
            if (value.Length == 0)
            {
                return false;
            }

            if (!isTagName)
            {
                return true;
            }

            return !value.Any(char.IsWhiteSpace);
        }
    }

    /// <summary>
    /// Text that reads as a label's does, wrapped to its width and as tall as it needs, but can be
    /// selected and copied: read-only, borderless, on the dialog's own colour, and passed over by
    /// Tab.
    /// </summary>
    internal sealed class SelectableText : TextBox
    {
        public SelectableText(string text, int width)
        {
            ReadOnly = true;
            Multiline = true;
            WordWrap = true;
            BorderStyle = BorderStyle.None;
            TabStop = false;
            BackColor = SystemColors.Control;
            Width = width;
            Text = text.ReplaceLineEndings("\r\n");
            FitHeight();
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            FitHeight();
        }

        protected override void OnClientSizeChanged(EventArgs e)
        {
            base.OnClientSizeChanged(e);
            FitHeight();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            base.OnTextChanged(e);
            FitHeight();
        }

        // As tall as the text wrapped to the width, less the box's own margins either side, so
        // the last line never scrolls out of sight. Set only when it changes, as setting it lays
        // the form out again.
        void FitHeight()
        {
            var measured = TextRenderer.MeasureText(
                Text,
                Font,
                new(Math.Max(1, ClientSize.Width - 6), int.MaxValue),
                TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
            var height = measured.Height + 2;
            if (Height != height)
            {
                Height = height;
            }
        }
    }

    /// <summary>
    /// Tag's question: what goes with the tag, the tag's name, offered as the one after the
    /// latest, and, where anything is uncommitted that can be committed first, whether to, and
    /// with what message. Tag can't be pressed where every repository has diverged from origin,
    /// as none would be tagged.
    /// </summary>
    internal class TagForm : Form
    {
        TextBox name;
        CheckBox? commitFirst;
        TextBox? message;

        // Whether the message was typed in, so it no longer follows the tag, and whether it is
        // being set to the tag, which isn't typing.
        bool messageTyped;
        bool settingMessage;

        /// <summary>
        /// What was typed made a name git takes, as History's Tag makes it.
        /// </summary>
        public string TagName => RefName.Sanitized(name.Text.Trim());

        /// <summary>
        /// The message to commit the changes with first, or null to tag what is committed.
        /// </summary>
        public string? CommitMessage
        {
            get
            {
                if (commitFirst is not {Checked: true})
                {
                    return null;
                }

                return message!.Text.Trim();
            }
        }

        public TagForm(IReadOnlyList<TagRead> reads)
        {
            AutoScaleDimensions = new(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            Text = "Git tag";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Padding = new(9);

            var layout = new TableLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Location = new(Padding.Left, Padding.Top)
            };
            // Selectable, for the SHAs, subjects and tags in it to be copied.
            layout.Controls.Add(
                new SelectableText(TagQuestion(reads), 380)
                {
                    Name = "question",
                    Margin = new(3, 3, 3, 6)
                });
            layout.Controls.Add(
                new Label
                {
                    AutoSize = true,
                    Margin = new(3, 6, 3, 6),
                    Text = "Tag:"
                });
            name = new()
            {
                Name = "value",
                Width = 380,
                Text = SuggestTag(reads)
            };
            layout.Controls.Add(name);

            // What the tag will be, where that isn't what was typed, as History's Tag says it.
            var note = new Label
            {
                Name = "note",
                AutoSize = true,
                MaximumSize = new(380, 0),
                Margin = new(3, 6, 3, 0),
                Visible = false
            };
            layout.Controls.Add(note);

            var accept = new Button
            {
                Name = "accept",
                Text = "Tag",
                DialogResult = DialogResult.OK,
                AutoSize = true
            };
            var cancel = new Button
            {
                Text = "Cancel",
                DialogResult = DialogResult.Cancel,
                AutoSize = true
            };
            AcceptButton = accept;
            CancelButton = cancel;

            var blocked = reads.All(_ => _.Refused);

            void UpdateAccept() =>
                accept.Enabled = !blocked &&
                                 GitTextForm.IsValid(TagName, isTagName: true) &&
                                 CommitMessage is not "";

            void NameChanged()
            {
                // Set only when it says something else: the form is laid out again for it.
                var text = GitTextForm.NameNote(name.Text.Trim(), "Will be created as");
                if (note.Text != text)
                {
                    note.Text = text;
                }

                note.Visible = text.Length > 0;

                // The message is the tag, as the commit is the release, until typed in itself.
                if (message != null &&
                    !messageTyped)
                {
                    settingMessage = true;
                    message.Text = TagName;
                    settingMessage = false;
                }

                UpdateAccept();
            }

            // Only where some repository's changes can be: offered to one behind origin's branch,
            // the commit was made, and then refused the tag.
            if (reads.Any(_ => _.State is {Changes: > 0} && _.CommitFirstRefused == null))
            {
                commitFirst = new()
                {
                    Name = "commitFirst",
                    AutoSize = true,
                    Margin = new(3, 9, 3, 3),
                    Text = "Commit the changes first, with the message:"
                };
                message = new()
                {
                    Name = "message",
                    Width = 380,
                    Enabled = false
                };
                commitFirst.CheckedChanged += (_, _) =>
                {
                    message.Enabled = commitFirst.Checked;
                    UpdateAccept();
                };
                message.TextChanged += (_, _) =>
                {
                    if (!settingMessage)
                    {
                        messageTyped = true;
                    }

                    UpdateAccept();
                };
                layout.Controls.Add(commitFirst);
                layout.Controls.Add(message);
            }

            name.TextChanged += (_, _) => NameChanged();
            NameChanged();

            var buttons = new FlowLayoutPanel
            {
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                FlowDirection = FlowDirection.RightToLeft,
                Anchor = AnchorStyles.Right,
                Margin = new(0, 9, 0, 0)
            };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(accept);
            layout.Controls.Add(buttons);
            Controls.Add(layout);
        }
    }
}
