// The Changes pane: what is uncommitted, each file on its own and ticked to go in the commit,
// with the stashes under the files, a bar over them while a merge, rebase or cherry-pick is part
// way, and the commit at the foot: its summary and, under that, the rest of its message, each
// typed in a box of the renderer's. What each does to the repository is the core's, as it is
// the Windows head's.

sealed partial class Browser
{
    const float commitFootHeight = 146;
    const int paneAbort = 1;
    const int paneContinue = 2;
    const int paneCoAuthor = 5;

    const int changeDiscard = 1;
    const int changeStash = 2;
    const int changeOpen = 3;
    const int changeReveal = 4;
    const int changeCopyPath = 5;
    const int changeIgnore = 6;
    const int changeIgnoreType = 7;
    const int changeUseOurs = 8;
    const int changeUseTheirs = 9;
    const int changeResolved = 10;
    const int changeStage = 11;
    const int changeUnstage = 12;
    const int changeIgnoreFolder = 100;

    const int stashRestore = 1;
    const int stashDiscard = 2;

    // The line over the stashes, which a click shows or hides.
    sealed record StashHeading(int Count);

    void ReadChanges(string repo, Action? then = null)
    {
        var state = PanesOf(repo);
        var asked = ++state.Asked;
        Read(
            () => (Changes: GitChanges.ReadOrWhyNot(repo, Cancel.None), Stashes: GitStashes.Read(repo, Cancel.None)),
            read =>
            {
                if (state.Asked != asked)
                {
                    return;
                }

                // Where git couldn't read them, the files read last, and their ticks, are kept
                // for when it can again.
                if (read.Changes.Failure == null)
                {
                    state.Changes = read.Changes;
                    var draft = CommitDrafts.Of(repo);
                    CommitDrafts.Keep(repo, read.Changes.Files, settings.ChangesStartUnticked);

                    // The commit being amended isn't the last any more, committed on or undone
                    // since, so there is nothing to amend.
                    if (draft.Amending is { } amending &&
                        read.Changes.Head != null &&
                        read.Changes.Head != amending)
                    {
                        draft.Amending = null;
                    }
                }
                else
                {
                    state.Changes = state.Changes with
                    {
                        Failure = read.Changes.Failure
                    };
                }

                state.Stashes = read.Stashes;
                state.ChangesRead = true;

                // One committed or put back since is picked no more.
                var paths = ChangePaths(state).ToHashSet(StringComparer.Ordinal);
                state.PickedPaths.IntersectWith(paths);
                if (state.FocusPath is { } focus &&
                    !paths.Contains(focus))
                {
                    state.FocusPath = null;
                }

                if (state.AnchorPath is { } anchor &&
                    !paths.Contains(anchor))
                {
                    state.AnchorPath = null;
                }

                ChangesRead(repo, state);
                Dirty = true;
                then?.Invoke();
            });
    }

    // The lines under the count of files: each file, then the stashes under their heading,
    // while they are shown.
    static List<object> ChangeLines(RepoPanes state)
    {
        var lines = new List<object>(state.Changes.Files);
        if (state.Stashes.Count == 0)
        {
            return lines;
        }

        lines.Add(new StashHeading(state.Stashes.Count));
        if (state.StashesShown)
        {
            lines.AddRange(state.Stashes);
        }

        return lines;
    }

    // What is under way that git commits whole, in words, or null with none.
    static string? PartWay(GitChanges changes)
    {
        if (!changes.Merging)
        {
            return null;
        }

        var left = "no conflicts left";
        if (changes.ConflictsLeft > 0)
        {
            left = $"{GitState.CountOf(changes.ConflictsLeft, "file")} left in conflict";
        }

        if (changes.Rebasing is { } rebase)
        {
            return $"Rebasing {rebase.Branch ?? "a commit"} onto {rebase.Onto ?? "another"}: {left}";
        }

        if (changes.CherryPicking is { } pick)
        {
            return $"Cherry-picking {pick.Commit} onto {changes.Branch ?? "the commit checked out"}: {left}";
        }

        if (changes.MergingFrom is { } from)
        {
            return $"Merging {from} into {changes.Branch ?? "the commit checked out"}: {left}";
        }

        return $"A merge or a revert is part way: {left}";
    }

    static string What(GitChanges changes)
    {
        if (changes.Rebasing != null)
        {
            return "Rebase";
        }

        if (changes.CherryPicking != null)
        {
            return "Cherry-pick";
        }

        return "Merge";
    }

    static string CommitText(GitChanges changes)
    {
        if (changes.Rebasing != null)
        {
            return "Continue Rebase";
        }

        if (changes.CherryPicking != null)
        {
            return "Continue Cherry-pick";
        }

        if (changes.Merging)
        {
            return "Commit Merge";
        }

        if (changes.Branch is { } branch)
        {
            return $"Commit to {branch}";
        }

        return "Commit";
    }

    // The files that go in the commit: all of them part way through a merge, when git commits
    // everything, and otherwise those ticked.
    static List<Change> Ticked(string repo, GitChanges changes)
    {
        if (changes.Merging)
        {
            return changes.Files.ToList();
        }

        var draft = CommitDrafts.Of(repo);
        return changes.Files
            .Where(_ => draft.TickOf(_.Path) != false)
            .ToList();
    }

    static bool CanCommit(string repo, GitChanges changes)
    {
        if (changes.Failure != null ||
            changes.Conflicted)
        {
            return false;
        }

        // Amending, the summary alone can be changed, with no file ticked.
        return changes.Merging || Amending(repo, changes) || Ticked(repo, changes).Count > 0;
    }

    void DrawChanges(Canvas canvas, string repo, RepoPanes state, RectangleF content)
    {
        var palette = Palette;
        var changes = state.Changes;
        var draft = CommitDrafts.Of(repo);
        var y = content.Y;

        // The bar over the files, while something is part way.
        if (PartWay(changes) is { } partWay)
        {
            var bar = new RectangleF(content.X, y, content.Width, 58);
            canvas.Fill(bar, palette.Chrome);
            canvas.Fill(new(bar.X, bar.Bottom - 1, bar.Width, 1), palette.Edge);
            canvas.Symbol(new(bar.X + 12, bar.Y + 7, 14, 14), "exclamationmark.triangle", palette.Conflicted);
            canvas.Text(new(bar.X + 32, bar.Y + 2, bar.Width - 40, 24), partWay, palette.Text, FontRole.Small);
            var what = What(changes);
            var x = bar.X + 12;
            if (changes.Rebasing != null ||
                changes.CherryPicking != null)
            {
                var text = CommitText(changes);
                var width = head.Width(text, FontRole.Body) + 20;
                PaneButton(canvas, new(x, bar.Y + 27, width, 24), text, true, !changes.Conflicted, new(default, HitKind.PaneButton, paneContinue));
                x += width + 8;
            }

            var abort = $"Abort {what}";
            PaneButton(canvas, new(x, bar.Y + 27, head.Width(abort, FontRole.Body) + 20, 24), abort, false, true, new(default, HitKind.PaneButton, paneAbort));
            y = bar.Bottom;
        }

        // How many have changed, with the tick that is all of theirs.
        var heading = new RectangleF(content.X, y, content.Width, paneRowHeight);
        var counted = "No uncommitted changes";
        if (changes.Files.Count > 0)
        {
            counted = GitState.CountOf(changes.Files.Count, "changed file");
        }
        else if (!state.ChangesRead)
        {
            counted = "Reading what has changed…";
        }

        var left = heading.X + 12;
        if (changes.Files.Count > 0 &&
            !changes.Merging)
        {
            var ticked = changes.Files.Count(_ => draft.TickOf(_.Path) != false);
            DrawTick(canvas, new(left, heading.Y + 5, 14, 14), ticked == changes.Files.Count, ticked > 0 && ticked < changes.Files.Count, false);
            hits.Add(new(new(heading.X, heading.Y, 36, heading.Height), HitKind.PaneTickAll));
            left += 24;
        }

        canvas.Text(new(left, heading.Y, heading.Right - left - 8, heading.Height), counted, palette.Dim, FontRole.Small);
        hits.Add(new(heading, HitKind.PaneTickAll));
        canvas.Fill(new(heading.X, heading.Bottom - 1, heading.Width, 1), palette.Edge);
        y = heading.Bottom;

        var foot = FootOf(repo, state, content);
        var suggestions = SuggestionRows(repo, state, foot);
        foreach (var (bounds, author) in suggestions)
        {
            hits.Add(new(bounds, HitKind.PaneButton, paneCoAuthor, Item: author));
        }

        var area = new RectangleF(content.X, y, content.Width, Math.Max(0, foot.Bounds.Y - y));
        if (changes.Failure is { } failure)
        {
            DrawParagraph(canvas, new(area.X + 14, area.Y + 10, area.Width - 28, area.Height - 10), failure);
        }
        else
        {
            DrawChangeLines(canvas, repo, state, area);
        }

        float? suggestionsTop = null;
        if (suggestions.Count > 0)
        {
            suggestionsTop = SuggestionsPanel(suggestions).Y;
        }

        DrawCommitFoot(canvas, repo, state, foot, suggestionsTop);
        DrawSuggestions(canvas, state, suggestions);
    }

    // What git said, a line to each line of it, as far down as there is room.
    void DrawParagraph(Canvas canvas, RectangleF bounds, string text)
    {
        var y = bounds.Y;
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (y + 18 > bounds.Bottom)
            {
                return;
            }

            canvas.Text(new(bounds.X, y, bounds.Width, 18), line, Palette.Dim, FontRole.Small);
            y += 18;
        }
    }

    void DrawChangeLines(Canvas canvas, string repo, RepoPanes state, RectangleF area)
    {
        var palette = Palette;
        var lines = ChangeLines(state);
        var shown = Math.Max(0, (int) (area.Height / paneRowHeight));
        state.ChangesFit = shown;
        state.ChangesFirst = Math.Clamp(state.ChangesFirst, 0, Math.Max(0, lines.Count - shown));
        var scroller = lines.Count > shown ? head.ScrollerWidth : 0;
        var draft = CommitDrafts.Of(repo);
        var time = Now;
        for (var index = state.ChangesFirst; index < Math.Min(lines.Count, state.ChangesFirst + shown); index++)
        {
            var row = new RectangleF(area.X + 1, area.Y + (index - state.ChangesFirst) * paneRowHeight, area.Width - 1 - scroller, paneRowHeight);
            switch (lines[index])
            {
                case Change change:
                    DrawChange(canvas, state, draft, change, row);
                    break;
                case StashHeading heading:
                    if (Hovered(row))
                    {
                        canvas.Fill(RectangleF.Inflate(row, -4, -1), palette.Hover, 5);
                    }

                    canvas.Fill(new(row.X, row.Y, row.Width, 1), palette.Edge);
                    canvas.Symbol(new(row.X + 12, row.Y + 7, 10, 10), state.StashesShown ? "chevron.down" : "chevron.right", palette.Dim);
                    canvas.Text(new(row.X + 30, row.Y, row.Width - 38, row.Height), $"Stashed changes ({heading.Count:N0})", palette.Dim, FontRole.Small);
                    hits.Add(new(row, HitKind.PaneLine, Item: heading));
                    break;
                case GitStashes.Stash stash:
                    DrawStash(canvas, stash, row, time);
                    break;
            }
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                changesScroller,
                new(area.Right - scroller, area.Y, scroller, shown * paneRowHeight),
                (int) (state.ChangesFirst * paneRowHeight),
                (int) (shown * paneRowHeight),
                (int) (lines.Count * paneRowHeight)));
        }
    }

    void DrawChange(Canvas canvas, RepoPanes state, CommitDrafts.Draft draft, Change change, RectangleF row)
    {
        var palette = Palette;
        var selected = state.PickedPaths.Contains(change.Path);
        var lit = RectangleF.Inflate(row, -4, -1);
        if (selected)
        {
            canvas.Fill(lit, palette.Selection, 5);
        }
        else if (Hovered(row))
        {
            canvas.Fill(lit, palette.Hover, 5);
        }

        var x = row.X + 11;
        if (!state.Changes.Merging)
        {
            var tick = draft.TickOf(change.Path);
            var box = new RectangleF(x, row.Y + 5, 14, 14);
            DrawTick(canvas, box, tick == true, tick == null, selected);
            hits.Add(new(new(row.X, row.Y, 34, row.Height), HitKind.PaneTick, Item: change));
            x += 24;
        }

        DrawChangeMark(canvas, row, x, change, selected);
        x += 22;

        // What is said of one in conflict has the room it needs, then the path the rest, cut
        // short in its middle, as it is the end that tells apart files of one name.
        var right = row.Right - 10;
        if (change.Conflict is { } conflict)
        {
            var note = head.Width(conflict.Note, FontRole.Small) + 2;
            canvas.Text(new(right - note, row.Y, note, row.Height), conflict.Note, selected ? palette.SelectedText : palette.Conflicted, FontRole.Small, ItemFlags.Right);
            right -= note + 8;
        }

        canvas.Text(new(x, row.Y, Math.Max(0, right - x), row.Height), PathText(change), selected ? palette.SelectedText : palette.Text, flags: ItemFlags.TruncateMiddle);
        hits.Add(new(row, HitKind.PaneLine, Item: change));
    }

    // A box ticked, unticked, or, for one only some of which goes in, with a dash.
    void DrawTick(Canvas canvas, RectangleF box, bool ticked, bool some, bool selected)
    {
        var palette = Palette;
        if (ticked || some)
        {
            canvas.Fill(box, selected ? palette.SelectedText : palette.Accent, 3);
            var mark = selected ? palette.Selection : palette.SelectedText;
            if (ticked)
            {
                canvas.Symbol(RectangleF.Inflate(box, -3, -3), "checkmark", mark);
            }
            else
            {
                canvas.Fill(new(box.X + 3, box.Y + 6, box.Width - 6, 2), mark);
            }

            return;
        }

        canvas.Stroke(box, selected ? palette.SelectedText : palette.Dim, 3);
    }

    void DrawStash(Canvas canvas, GitStashes.Stash stash, RectangleF row, DateTimeOffset time)
    {
        var palette = Palette;
        if (Hovered(row))
        {
            canvas.Fill(RectangleF.Inflate(row, -4, -1), palette.Hover, 5);
        }

        var when = "";
        if (stash.Made is { } made)
        {
            when = GitBranches.Ago(made, time);
        }

        var right = row.Right - 10;
        var width = head.Width(when, FontRole.Small) + 2;
        canvas.Text(new(right - width, row.Y, width, row.Height), when, palette.Dim, FontRole.Small, ItemFlags.Right);
        canvas.Symbol(new(row.X + 12, row.Y + 5, 14, 14), "tray.and.arrow.down", palette.Dim);
        canvas.Text(new(row.X + 34, row.Y, Math.Max(0, right - width - 8 - row.X - 34), row.Height), stash.Text, palette.Text);
        hits.Add(new(row, HitKind.PaneLine, Item: stash));
    }

    bool ClickChanges(string repo, RepoPanes state, Hit hit, InputEvent input)
    {
        var draft = CommitDrafts.Of(repo);
        switch (hit.Kind)
        {
            case HitKind.PaneTick when hit.Item is Change change:
                ClickTick(repo, state, change.Path);
                return true;
            case HitKind.PaneTickAll:
                if (state.Changes.Files.Count > 0 &&
                    !state.Changes.Merging)
                {
                    // All of them ticked unticks them all, and anything less ticks the rest.
                    var all = state.Changes.Files.All(_ => draft.TickOf(_.Path) == true);
                    CommitDrafts.SetTicks(repo, state.Changes.Files.Select(_ => _.Path), !all);
                }

                return true;
            case HitKind.PaneLine when hit.Item is Change change:
                // Picked, a file's diff is shown in place of the rows.
                ClickChange(repo, state, change, input);
                return true;
            case HitKind.PaneLine when hit.Item is StashHeading:
                state.StashesShown = !state.StashesShown;
                return true;
            case HitKind.PaneLine when hit.Item is GitStashes.Stash:
                return true;
            case HitKind.PaneCommit:
                CommitChanges(repo, state);
                return true;
            case HitKind.PaneButton when hit.Index == paneAbort:
                AbortPartWay(repo, state);
                return true;
            case HitKind.PaneButton when hit.Index == paneContinue:
                CommitChanges(repo, state);
                return true;
            case HitKind.PaneButton when hit.Index == paneCoAuthors:
                ToggleCoAuthors(repo, state);
                return true;
            case HitKind.PaneButton when hit is {Index: paneCoAuthor, Item: CoAuthors.Author author}:
                PickCoAuthor(repo, state, author);
                return true;
            case HitKind.PaneButton when hit.Index == paneStopAmending:
                // The commit is a new one again, with what is typed kept.
                draft.Amending = null;
                return true;
        }

        return false;
    }

    /// <summary>
    /// Commit, from the Git menu: with what is uncommitted read afresh, and the Changes pane
    /// shown, so what goes in is there to be seen.
    /// </summary>
    void Commit()
    {
        if (One("Commit") is not { } repo)
        {
            return;
        }

        if (Pane != GitPane.Changes)
        {
            AskForPane(GitPane.Changes);
            ShowingOptions = false;
        }

        ReadChanges(repo, () => CommitChanges(repo, PanesOf(repo)));
    }

    /// <summary>
    /// Commits the files ticked, and of one only some of whose lines are picked those lines,
    /// with the summary and description typed. With no summary the keyboard goes to its box,
    /// and nothing is committed. Part way through a merge everything goes in, with git's
    /// message for it unless another was typed, and through a rebase or a cherry-pick it goes
    /// on with that.
    /// </summary>
    void CommitChanges(string repo, RepoPanes state)
    {
        var changes = state.Changes;
        if (changes.Failure != null)
        {
            return;
        }

        if (changes.Conflicted)
        {
            Tell($"{GitState.CountOf(changes.ConflictsLeft, "file")} left in conflict", "Settle each in an editor, or right-click it to use one side’s file, then commit.");
            return;
        }

        if (changes.Rebasing != null)
        {
            GitIn("Continue rebase", repo, cancel => GitChanges.ContinueRebase(repo, cancel));
            return;
        }

        if (changes.CherryPicking != null)
        {
            GitIn("Continue cherry-pick", repo, cancel => GitChanges.ContinueCherryPick(repo, cancel));
            return;
        }

        var draft = CommitDrafts.Of(repo);
        string? amending = null;
        if (Amending(repo, changes))
        {
            amending = draft.Amending;
        }

        var ticked = Ticked(repo, changes);
        if (ticked.Count == 0 &&
            !changes.Merging &&
            amending == null)
        {
            if (changes.Files.Count == 0)
            {
                Tell("Nothing to commit", $"“{BrowserTab.NameOf(repo)}” has no uncommitted changes.");
            }
            else
            {
                Tell("Nothing is ticked to commit", "Tick the files that are to go in.");
            }

            return;
        }

        if (Busy("Commit", [repo]))
        {
            return;
        }

        var typedSummary = draft.Summary;
        var typedDescription = draft.Description;
        var typedCoAuthors = draft.CoAuthors;
        var summary = typedSummary.Trim();
        var description = typedDescription;
        if (summary.Length == 0)
        {
            if (changes is {Merging: true, MergeSummary: { } merge})
            {
                summary = merge;
                description = changes.MergeDescription ?? "";
            }
            else
            {
                TypingIn = Typing.Summary;
                return;
            }
        }

        // Files only some of whose lines are picked go in as the patch of those lines. Part way
        // through a merge git commits everything.
        var merging = changes.Merging;
        var picked = new List<(Change File, LinePicks Picks)>();
        if (!merging)
        {
            foreach (var change in ticked)
            {
                if (draft.Picks.TryGetValue(change.Path, out var picks))
                {
                    picked.Add((change, picks));
                }
            }
        }

        var whole = ticked
            .Where(_ => picked.All(partial => partial.File != _))
            .ToList();

        // A co-author typed who isn't Name <email> yet holds the commit back, rather than go
        // in as no trailer git reads, or be left out.
        if (CoAuthors.Parse(typedCoAuthors) is not { } coAuthors)
        {
            state.CoAuthoring = true;
            TypingIn = Typing.CoAuthors;
            Tell("A co-author isn’t whole yet", "Each is Name <email>, apart by commas. Finish the one being typed, or clear it, then commit.");
            return;
        }

        var message = CoAuthors.WithTrailers(GitChanges.Message(summary, description), coAuthors);
        var hasCommits = changes.HasCommits;
        var title = "Commit";
        if (amending != null)
        {
            title = "Amend commit";
        }

        Change? stale = null;
        CommitDrafts.Committing(repo, ticked.Select(_ => _.Path));
        GitIn(
            title,
            repo,
            cancel =>
            {
                var (result, changed) = GitChanges.CommitPicked(repo, whole, picked, hasCommits, merging, message, amending, cancel);
                stale = changed;
                return result;
            },
            () =>
            {
                // What was typed stays open to typing while the commit is under way, a slow
                // hook say, so only what is still as it went in is cleared.
                var now = CommitDrafts.Of(repo);
                var summaryLeft = now.Summary;
                if (summaryLeft == typedSummary)
                {
                    summaryLeft = "";
                }

                var descriptionLeft = now.Description;
                if (descriptionLeft == typedDescription)
                {
                    descriptionLeft = "";
                }

                var coAuthorsLeft = now.CoAuthors;
                if (coAuthorsLeft == typedCoAuthors)
                {
                    coAuthorsLeft = "";
                    state.CoAuthoring = false;
                }

                now.Amending = null;
                CommitDrafts.SetMessage(repo, summaryLeft, descriptionLeft, coAuthorsLeft);
            },
            () =>
            {
                // One whose diff is not what its lines were picked from any more is ticked
                // whole again, as which lines were picked can't be told.
                if (stale != null)
                {
                    CommitDrafts.ForgetPicks(repo, stale.Path);
                }
            });
    }

    void AbortPartWay(string repo, RepoPanes state)
    {
        var what = What(state.Changes);
        if (head.Ask(
                $"Abort the {what.ToLowerInvariant()}?",
                "The branch and its files go back to as they were before it.",
                ["Cancel", $"Abort {what}"],
                true) != 1)
        {
            return;
        }

        GitIn($"Abort {what.ToLowerInvariant()}", repo, cancel => GitChanges.Abort(repo, cancel));
    }

    // The sides of a file in conflict, as GitHub Desktop names them: git's ours, then its
    // theirs, which part way through a rebase are what it goes onto and the branch's own.
    static (string Ours, string Theirs) Sides(GitChanges changes)
    {
        var branch = changes.Branch ?? "the commit checked out";
        if (changes.Rebasing is { } rebase)
        {
            return (rebase.Onto ?? "what it goes onto", rebase.Branch ?? "the commit rebased");
        }

        if (changes.CherryPicking is { } pick)
        {
            return (branch, pick.Commit);
        }

        return (branch, changes.MergingFrom ?? "the branch merged in");
    }

    static string SideText(bool deleted, string side)
    {
        if (deleted)
        {
            return $"Use the Deletion from {side}";
        }

        return $"Use the File from {side}";
    }

    void ChangeMenu(string repo, RepoPanes state, Change change, InputEvent input)
    {
        var changes = state.Changes;
        var items = new List<MenuEntry>();
        if (change.Kind == GitChange.Conflicted)
        {
            var (ours, theirs) = Sides(changes);
            items.Add(new(changeUseOurs, SideText(change.Conflict?.OursDeleted == true, ours)));
            items.Add(new(changeUseTheirs, SideText(change.Conflict?.TheirsDeleted == true, theirs)));
            items.Add(new(changeResolved, "Mark as Resolved", Disabled: change.Conflict is not {Manual: false, Markers: 0}));
            items.Add(MenuEntry.Line());
        }
        else
        {
            // Git's own, for who goes between Lode and a terminal: the ticks are all Commit needs.
            items.Add(new(changeStage, "Stage", Disabled: !change.Unstaged));
            items.Add(new(changeUnstage, "Unstage", Disabled: !change.Staged));
            items.Add(MenuEntry.Line());
            items.Add(new(changeDiscard, "Discard Changes…", Disabled: changes.Merging));
            items.Add(new(changeStash, "Stash All Changes…", Disabled: !CanStash(changes)));
            items.Add(MenuEntry.Line());
        }

        var gone = change.Kind == GitChange.Deleted;
        items.Add(new(changeOpen, "Open", Disabled: gone));
        items.Add(new(changeReveal, "Reveal in Finder", Disabled: gone));
        items.Add(new(changeCopyPath, "Copy Path"));
        items.Add(MenuEntry.Line());
        items.Add(new(changeIgnore, "Ignore File"));
        var extension = GitChanges.ExtensionOf(change.Path);
        if (extension != null)
        {
            items.Add(new(changeIgnoreType, $"Ignore All {extension} Files"));
        }

        var folders = GitChanges.FoldersOf(change.Path);
        for (var index = 0; index < folders.Count; index++)
        {
            items.Add(new(changeIgnoreFolder + index, $"Ignore Folder “{folders[index]}”"));
        }

        DrawNow?.Invoke();
        var chosen = head.Menu(items, input.X, input.Y);
        var full = Path.Combine(repo, change.Path);
        switch (chosen)
        {
            case changeDiscard:
                DiscardChanges(repo, state, [change]);
                break;
            case changeStage:
                StageChanges(repo, state, [change], true);
                break;
            case changeUnstage:
                StageChanges(repo, state, [change], false);
                break;
            case changeStash:
                StashAll(repo, state);
                break;
            case changeOpen:
                head.Open(full);
                break;
            case changeReveal:
                head.Reveal(full);
                break;
            case changeCopyPath:
                head.CopyText(full);
                break;
            case changeIgnore:
                Ignore(repo, GitChanges.IgnoreLine(change.Path));
                break;
            case changeIgnoreType when extension != null:
                Ignore(repo, GitChanges.IgnoreExtensionLine(extension));
                break;
            case changeUseOurs:
                GitIn("Use one side’s file", repo, cancel => GitChanges.UseSide(repo, change, true, cancel));
                break;
            case changeUseTheirs:
                GitIn("Use one side’s file", repo, cancel => GitChanges.UseSide(repo, change, false, cancel));
                break;
            case changeResolved:
                GitIn("Mark as resolved", repo, cancel => GitChanges.MarkResolved(repo, [change], cancel));
                break;
            case >= changeIgnoreFolder when chosen - changeIgnoreFolder < folders.Count:
                Ignore(repo, GitChanges.IgnoreFolderLine(folders[chosen - changeIgnoreFolder]));
                break;
        }
    }

    // A line at the end of the repository's .gitignore, then the folder read again, which
    // lists the file no more.
    void Ignore(string repo, string line)
    {
        try
        {
            GitChanges.AddIgnoreLine(repo, line);
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
            Tell("The .gitignore couldn’t be written", exception.Message);
            return;
        }

        Refresh();
    }

    void AllChangesMenu(string repo, RepoPanes state, InputEvent input)
    {
        var changes = state.Changes;
        List<MenuEntry> items =
        [
            new(changeDiscard, "Discard All Changes…", Disabled: changes.Files.Count == 0 || changes.Merging),
            new(changeStash, "Stash All Changes…", Disabled: !CanStash(changes))
        ];
        DrawNow?.Invoke();
        switch (head.Menu(items, input.X, input.Y))
        {
            case changeDiscard:
                DiscardChanges(repo, state, changes.Files);
                break;
            case changeStash:
                StashAll(repo, state);
                break;
        }
    }

    // Whether git can stash, or restore a stash, now: not part way through a merge or rebase,
    // nor with files in conflict, which git refuses to stash or restore over.
    static bool CanStash(GitChanges changes) =>
        changes.Failure == null &&
        !changes.Merging &&
        changes.Files.All(_ => _.Kind != GitChange.Conflicted);

    /// <summary>
    /// Puts files back as the last commit has them, having asked, the files as they are going
    /// to the Trash first.
    /// </summary>
    void DiscardChanges(string repo, RepoPanes state, IReadOnlyList<Change> discarding)
    {
        if (discarding.Count == 0)
        {
            return;
        }

        var what = $"the changes to “{discarding[0].Path}”";
        if (discarding.Count > 1)
        {
            what = $"the changes to {discarding.Count:N0} files";
        }

        if (head.Ask(
                $"Discard {what}?",
                "The files as they are now go to the Trash first.",
                ["Cancel", "Discard"],
                true) != 1)
        {
            return;
        }

        var hasCommits = state.Changes.HasCommits;
        Git(
            "Discard",
            new([repo], repo),
            async (_, cancel) =>
            {
                var onDisk = await Task.Run(() => GitChanges.OnDisk(repo, discarding), cancel);
                List<CodeCommands.RepoResult> results = [];
                if (!await ToTrash(onDisk))
                {
                    results.Add(new(repo, false, "Nothing was discarded: a file wouldn’t go to the Trash."));
                    return results;
                }

                results.Add(await Task.Run(() => GitChanges.Restore(repo, discarding, hasCommits, cancel), cancel));
                return results;
            });
    }

    /// <summary>
    /// Stash all changes, new files included, with a message, as GitHub Desktop's.
    /// </summary>
    void StashAll()
    {
        if (One("Stash") is not { } repo)
        {
            return;
        }

        ReadChanges(repo, () => StashAll(repo, PanesOf(repo)));
    }

    void StashAll(string repo, RepoPanes state)
    {
        var changes = state.Changes;
        if (changes.Files.Count == 0)
        {
            Tell("Nothing to stash", $"“{BrowserTab.NameOf(repo)}” has no uncommitted changes.");
            return;
        }

        if (!CanStash(changes))
        {
            Tell("Git can’t stash now", "Not part way through a merge or a rebase, nor with files in conflict.");
            return;
        }

        var answer = head.Prompt("Stash All Changes", $"A message for the stash of {GitState.CountOf(changes.Files.Count, "file")}, new files included.", "", "Stash");
        if (answer == null)
        {
            return;
        }

        var message = answer.Trim();
        GitIn("Stash", repo, cancel => GitStashes.StashAll(repo, message, cancel), () => state.StashesShown = true);
    }

    void StashMenu(string repo, RepoPanes state, GitStashes.Stash stash, InputEvent input)
    {
        var can = CanStash(state.Changes);
        List<MenuEntry> items =
        [
            new(stashRestore, "Restore", Disabled: !can),
            new(stashDiscard, "Discard…")
        ];
        DrawNow?.Invoke();
        switch (head.Menu(items, input.X, input.Y))
        {
            case stashRestore:
                GitIn("Restore stash", repo, cancel => GitStashes.Restore(repo, stash, cancel));
                break;
            case stashDiscard:
                if (head.Ask(
                        $"Discard the stash “{stash.Text}”?",
                        "Its changes are gone for good: a stash discarded can’t be got back.",
                        ["Cancel", "Discard"],
                        true) == 1)
                {
                    GitIn("Discard stash", repo, cancel => GitStashes.Discard(repo, stash, cancel));
                }

                break;
        }
    }
}
