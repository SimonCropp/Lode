// A repository's branches, each listed in a picker: switching to one, making, renaming and
// deleting them, merging one into the branch checked out, squashed or not, rebasing onto one,
// and cleaning up those done with. What each does to the repository is the core's, as it is the
// Windows head's.

sealed partial class Browser
{
    const int branchSwitch = 1;
    const int branchMerge = 2;
    const int branchSquash = 3;
    const int branchRebase = 4;
    const int branchRename = 5;
    const int branchDelete = 6;
    const int branchCopy = 7;
    const int branchWorktree = 8;

    DateTimeOffset Now => new(DateTime.SpecifyKind(now(), DateTimeKind.Utc));

    void SwitchBranch()
    {
        if (One("Switch branch") is not { } repo)
        {
            return;
        }

        GitBranches.Listing? read = null;
        var opened = new Picker
        {
            Title = $"Switch Branch in “{BrowserTab.NameOf(repo)}”",
            Placeholder = "Filter branches",
            Message = "Reading the branches…",
            Accept = "Switch",
            Picked = row =>
            {
                if (row.Value is GitBranches.Branch branch)
                {
                    SwitchTo(repo, read?.Current, branch);
                }
            },
            Buttons =
            [
                new("New Branch…", NewBranch)
            ],
            Menu = row => BranchMenu(read, row),
            MenuPicked = (row, id) => BranchMenuPicked(repo, read, row, id)
        };
        Pick(opened);
        Read(
            () => GitBranches.Read(repo, Cancel.None),
            listing =>
            {
                read = listing;
                Fill(opened, BranchRows(listing, true), NoBranches(listing));
            });
    }

    // Why there are none to list, where there are none.
    static string? NoBranches(GitBranches.Listing listing)
    {
        if (listing.Error != null)
        {
            return listing.Error;
        }

        if (listing.IsEmpty)
        {
            return "No branches: nothing has been committed yet.";
        }

        return null;
    }

    /// <summary>
    /// The branches as the core groups them, which is as GitHub Desktop does: the default
    /// branch, those long-lived by name, those switched to lately, then the rest. Without the
    /// one checked out where it is not to be picked: nothing is merged into itself.
    /// </summary>
    List<PickRow> BranchRows(GitBranches.Listing listing, bool withCurrent)
    {
        var rows = new List<PickRow>();
        var time = Now;
        if (listing.Default is { } main)
        {
            Add("Default branch", [main]);
        }

        Add("Long-lived branches", listing.LongLived);
        Add("Recent branches", listing.Recent);
        Add("Other branches", listing.Other);
        return rows;

        void Add(string heading, IReadOnlyList<GitBranches.Branch> branches)
        {
            var listed = branches
                .Where(_ => withCurrent || !IsCurrent(listing, _))
                .ToList();
            if (listed.Count == 0)
            {
                return;
            }

            rows.Add(
                new(heading)
                {
                    Heading = true
                });
            rows.AddRange(listed.Select(_ => BranchRow(listing, _, time)));
        }
    }

    static bool IsCurrent(GitBranches.Listing listing, GitBranches.Branch branch) =>
        !branch.Remote &&
        branch.Name == listing.Current;

    static PickRow BranchRow(GitBranches.Listing listing, GitBranches.Branch branch, DateTimeOffset time)
    {
        var symbol = "arrow.triangle.branch";
        var note = "";
        if (IsCurrent(listing, branch))
        {
            symbol = "checkmark";
            note = "checked out";
        }
        else if (branch.Worktree is { } worktree)
        {
            note = $"in the worktree “{BrowserTab.NameOf(worktree)}”";
        }
        else if (branch.Stashed)
        {
            note = "changes left on it";
        }
        else if (branch.Gone)
        {
            note = "gone from its remote";
        }
        else if (branch.Remote)
        {
            symbol = "cloud";
        }

        var ago = "";
        if (branch.Committed is { } committed)
        {
            ago = GitBranches.Ago(committed, time);
        }

        return new(branch.Name)
        {
            Symbol = symbol,
            Note = note,
            Detail = ago,
            Value = branch
        };
    }

    /// <summary>
    /// Switches to a branch, having asked what is to become of what is uncommitted: left on
    /// the branch it was made on, stashed, or brought along. One another worktree has checked
    /// out is gone to there, as git won't check a branch out twice.
    /// </summary>
    void SwitchTo(string repo, string? current, GitBranches.Branch branch)
    {
        if (!branch.Remote &&
            branch.Name == current)
        {
            return;
        }

        if (branch.Worktree is { } worktree)
        {
            if (Directory.Exists(worktree))
            {
                Navigate(worktree);
                return;
            }

            Tell(
                $"“{branch.Name}” is checked out in a worktree whose folder has gone",
                $"{worktree}\n\nRemove that worktree, from Worktrees, to free the branch.");
            return;
        }

        var leave = false;
        if (current != null &&
            Tab.Git.State is {Changes: > 0})
        {
            var answer = head.Ask(
                $"Switch to “{branch.Name}” with changes not committed?",
                $"They can be left on “{current}”, stashed, to be put back on coming back to it, or brought along.",
                [$"Leave on {current}", "Bring Along", "Cancel"],
                false);
            if (answer == 2)
            {
                return;
            }

            leave = answer == 0;
        }

        GitIn("Switch branch", repo, cancel => GitBranches.FetchAndSwitch(repo, current, branch, leave, null, cancel));
    }

    void NewBranch()
    {
        ClosePicker();
        if (One("New branch") is not { } repo)
        {
            return;
        }

        var answer = head.Prompt(
            "New Branch",
            $"Made at the commit checked out in “{BrowserTab.NameOf(repo)}”, and switched to. What is uncommitted comes along.",
            "",
            "Create");
        if (answer?.Trim() is not {Length: > 0} name)
        {
            return;
        }

        GitIn("New branch", repo, cancel => GitBranches.Create(repo, name, cancel));
    }

    static List<MenuEntry> BranchMenu(GitBranches.Listing? listing, PickRow row)
    {
        if (listing == null ||
            row.Value is not GitBranches.Branch branch)
        {
            return [];
        }

        var current = IsCurrent(listing, branch);
        var onto = listing.Current ?? "the commit checked out";
        var detached = listing.Current == null;
        return
        [
            new(branchSwitch, "Switch", Disabled: current),
            MenuEntry.Line(),
            new(branchMerge, $"Merge into “{onto}”…", Disabled: current || detached),
            new(branchSquash, $"Squash and Merge into “{onto}”…", Disabled: current || detached),
            new(branchRebase, $"Rebase “{onto}” onto It…", Disabled: current || detached),
            MenuEntry.Line(),
            new(branchRename, "Rename…", Disabled: branch.Remote),
            new(branchDelete, "Delete…", Disabled: current),
            MenuEntry.Line(),
            new(branchCopy, "Copy Name"),
            new(branchWorktree, "Check Out in New Worktree…", Disabled: current || branch.Worktree != null)
        ];
    }

    void BranchMenuPicked(string repo, GitBranches.Listing? listing, PickRow row, int id)
    {
        if (listing == null ||
            row.Value is not GitBranches.Branch branch)
        {
            return;
        }

        if (id == branchCopy)
        {
            head.CopyText(branch.Name);
            return;
        }

        ClosePicker();
        switch (id)
        {
            case branchSwitch:
                SwitchTo(repo, listing.Current, branch);
                return;
            case branchMerge when listing.Current is { } current:
                ConfirmMerge(repo, current, branch.Name, GitMerging.Kind.Merge);
                return;
            case branchSquash when listing.Current is { } current:
                ConfirmMerge(repo, current, branch.Name, GitMerging.Kind.Squash);
                return;
            case branchRebase when listing.Current is { } current:
                ConfirmMerge(repo, current, branch.Name, GitMerging.Kind.Rebase);
                return;
            case branchRename:
                RenameBranch(repo, branch);
                return;
            case branchDelete:
                DeleteBranch(repo, branch);
                return;
            case branchWorktree:
                AddWorktree(repo, branch);
                return;
        }
    }

    void RenameBranch(string repo, GitBranches.Branch branch)
    {
        var answer = head.Prompt("Rename Branch", $"A new name for “{branch.Name}”. The branch it tracks on its remote keeps its name.", branch.Name, "Rename");
        if (answer?.Trim() is not {Length: > 0} name ||
            name == branch.Name)
        {
            return;
        }

        GitIn("Rename branch", repo, cancel => GitBranches.Rename(repo, branch.Name, name, cancel));
    }

    // Deleted whether merged or not, as GitHub Desktop deletes one: the action says the commit
    // it was at, which is how it is got back.
    void DeleteBranch(string repo, GitBranches.Branch branch)
    {
        var onRemote = false;
        if (branch.Remote)
        {
            if (head.Ask(
                    $"Delete “{branch.Name}” from its remote?",
                    "It is only on the remote, so nothing here has its commits once it is deleted there.",
                    ["Cancel", "Delete"],
                    true) != 1)
            {
                return;
            }
        }
        else if (branch.Upstream != null &&
                 !branch.Gone)
        {
            var answer = head.Ask(
                $"Delete “{branch.Name}”?",
                $"Deleted here whether merged or not. Its line in the Actions panel says the commit it was at, to get it back. It tracks “{branch.Upstream}”, which can be deleted too.",
                ["Cancel", "Delete", "Delete Here and on the Remote"],
                true);
            if (answer == 0)
            {
                return;
            }

            onRemote = answer == 2;
        }
        else if (head.Ask(
                     $"Delete “{branch.Name}”?",
                     "Deleted whether merged or not. Its line in the Actions panel says the commit it was at, to get it back.",
                     ["Cancel", "Delete"],
                     true) != 1)
        {
            return;
        }

        GitIn("Delete branch", repo, cancel => GitBranches.Delete(repo, branch, onRemote, null, cancel));
    }

    static string MergeTitle(GitMerging.Kind kind, string current) =>
        kind switch
        {
            GitMerging.Kind.Squash => $"Squash and Merge into “{current}”",
            GitMerging.Kind.Rebase => $"Rebase “{current}”",
            _ => $"Merge into “{current}”"
        };

    static string MergeVerb(GitMerging.Kind kind) =>
        kind switch
        {
            GitMerging.Kind.Squash => "Squash and Merge",
            GitMerging.Kind.Rebase => "Rebase",
            _ => "Merge"
        };

    static string MergeAction(GitMerging.Kind kind) =>
        kind switch
        {
            GitMerging.Kind.Squash => "Squash and merge",
            GitMerging.Kind.Rebase => "Rebase",
            _ => "Merge"
        };

    /// <summary>
    /// Merge into current branch, Squash and merge, and Rebase current branch: a branch is
    /// picked, and under the rows it says what that would do, as GitHub Desktop says it, found
    /// without touching the folder. The button is there only for one that can go ahead.
    /// </summary>
    void MergeInto(GitMerging.Kind kind)
    {
        var verb = MergeVerb(kind);
        if (One(verb) is not { } repo)
        {
            return;
        }

        Read(
            () => GitBranches.Read(repo, Cancel.None),
            listing =>
            {
                if (listing.Error != null)
                {
                    Tell($"{verb} couldn’t read the branches", listing.Error);
                    return;
                }

                if (listing.Current is not { } current)
                {
                    Tell($"{verb} needs a branch checked out", "A commit is checked out on no branch. Switch to a branch first.");
                    return;
                }

                PickToMerge(repo, current, kind, listing);
            });
    }

    void PickToMerge(string repo, string current, GitMerging.Kind kind, GitBranches.Listing listing)
    {
        var previews = new Dictionary<PickRow, GitMerging.Preview>();
        Picker? opened = null;
        opened = new()
        {
            Title = MergeTitle(kind, current),
            Placeholder = "Filter branches",
            Accept = MergeVerb(kind),
            Rows = BranchRows(listing, false),
            CanAccept = row => previews.TryGetValue(row, out var preview) && preview.CanGo,
            Picked = row =>
            {
                if (previews.TryGetValue(row, out var preview))
                {
                    RunMerge(repo, current, row.Title, kind, preview);
                }
            },
            Focused = Say
        };
        Pick(opened);
        if (opened.Shown.Count == 0)
        {
            opened.Message = $"“{current}” is the only branch.";
        }

        // What picking the row the keyboard is on would do, found once for each row.
        void Say(PickRow? row)
        {
            if (opened == null ||
                row == null)
            {
                return;
            }

            if (previews.TryGetValue(row, out var known))
            {
                opened.Message = known.Text;
                return;
            }

            opened.Message = "Working out what that would do…";
            Read(
                () => GitMerging.Of(repo, current, row.Title, kind, Cancel.None),
                preview =>
                {
                    previews[row] = preview;
                    if (opened.Focus == row)
                    {
                        opened.Message = preview.Text;
                        Dirty = true;
                    }
                });
        }
    }

    // From a branch's right-click menu, where the branch is picked already: what it would do
    // is the question, and it goes ahead once answered.
    void ConfirmMerge(string repo, string current, string branch, GitMerging.Kind kind) =>
        Read(
            () => GitMerging.Of(repo, current, branch, kind, Cancel.None),
            preview =>
            {
                var title = $"{MergeTitle(kind, current)}: “{branch}”";
                if (!preview.CanGo)
                {
                    Tell(title, preview.Text);
                    return;
                }

                if (head.Ask(title, preview.Text, [MergeVerb(kind), "Cancel"], false) == 0)
                {
                    RunMerge(repo, current, branch, kind, preview);
                }
            });

    void RunMerge(string repo, string current, string branch, GitMerging.Kind kind, GitMerging.Preview preview)
    {
        if (kind != GitMerging.Kind.Rebase)
        {
            GitIn(MergeAction(kind), repo, cancel => GitMerging.Merge(repo, branch, kind == GitMerging.Kind.Squash, cancel));
            return;
        }

        // A rebase that rewrites commits origin has leaves the branch where only a push that
        // overwrites origin's brings the two into step.
        var force = false;
        if (preview.OnOrigin > 0)
        {
            var answer = head.Ask(
                $"Force push “{current}” after the rebase?",
                $"It rewrites {GitState.CountOf(preview.OnOrigin, "commit")} origin has. Origin’s branch is overwritten only where “{current}” has every commit on it, so nothing anyone else pushed is lost.",
                ["Rebase and Force Push", "Rebase Only", "Cancel"],
                true);
            if (answer == 2)
            {
                return;
            }

            force = answer == 0;
        }

        GitIn(MergeAction(kind), repo, cancel => GitMerging.Rebase(repo, branch, force, cancel));
    }

    /// <summary>
    /// Clean up branches: the local branches of the repository, or of every repository in the
    /// folder, each with how long ago it was committed to and why it looks done with or not.
    /// None starts ticked. Those ticked are deleted here only.
    /// </summary>
    void CleanUpBranches() =>
        For(
            "Clean up branches",
            target =>
            {
                var opened = new Picker
                {
                    Title = $"Clean Up Branches in {target.Described}",
                    Placeholder = "Filter branches",
                    Message = "Reading the branches…",
                    Ticks = true,
                    Accept = "Delete",
                    Buttons =
                    [
                        new("Tick Suggested", TickSuggested)
                    ],
                    Accepted = rows => DeleteBranches(target, rows.Select(_ => _.Value).OfType<BranchCleanup.Branch>().ToList())
                };
                Pick(opened);
                Read(
                    () => target.Repos.Select(_ => BranchCleanup.Read(_, Cancel.None, weighRemote: false)).ToList(),
                    listings => Fill(opened, CleanUpRows(listings, target.Several), NothingToCleanUp(listings)));
            });

    static string? NothingToCleanUp(List<BranchCleanup.Listing> listings)
    {
        if (listings.Any(_ => _.Branches.Count > 0))
        {
            return null;
        }

        var errors = listings
            .Select(_ => _.Error)
            .OfType<string>()
            .ToList();
        if (errors.Count > 0)
        {
            return string.Join('\n', errors);
        }

        return "No branches to clean up: the default branch, the one checked out and those kept for good aren’t listed.";
    }

    List<PickRow> CleanUpRows(List<BranchCleanup.Listing> listings, bool several)
    {
        var rows = new List<PickRow>();
        var time = Now;
        foreach (var listing in listings.Where(_ => _.Branches.Count > 0))
        {
            if (several)
            {
                rows.Add(
                    new(BrowserTab.NameOf(listing.Repo))
                    {
                        Heading = true
                    });
            }

            foreach (var branch in listing.Branches)
            {
                rows.Add(
                    new(branch.Name)
                    {
                        Note = BranchCleanup.Suggest(branch, settings.BranchStaleDays, time).Why,
                        Detail = BranchCleanup.LastCommit(branch, time),
                        Value = branch
                    });
            }
        }

        return rows;
    }

    // Ticks those that look done with, leaving the rest as they are.
    void TickSuggested()
    {
        if (picker is not { } shown)
        {
            return;
        }

        var time = Now;
        foreach (var row in shown.Rows)
        {
            if (row.Value is BranchCleanup.Branch branch &&
                BranchCleanup.Suggest(branch, settings.BranchStaleDays, time).Delete)
            {
                row.Ticked = true;
            }
        }
    }

    void DeleteBranches(Target target, List<BranchCleanup.Branch> picked)
    {
        if (picked.Count == 0)
        {
            return;
        }

        // The button said how many. Only those with commits nothing else has are asked about.
        var losing = picked
            .Where(BranchCleanup.LosesCommits)
            .Select(_ => _.Name)
            .ToList();
        if (losing.Count > 0 &&
            head.Ask(
                $"Delete {BranchCleanup.Branches(picked.Count)}?",
                $"{string.Join(", ", losing)}: with commits neither the default branch nor the remote has. Its line in the Actions panel says the commit each was at, to get one back.",
                ["Cancel", "Delete"],
                true) != 1)
        {
            return;
        }

        Git(
            "Clean up branches",
            target,
            (progress, cancel) => BranchCleanup.Delete(picked, false, progress, cancel),
            outcome: _ => BranchCleanup.Outcome(_, picked.Count));
    }
}
