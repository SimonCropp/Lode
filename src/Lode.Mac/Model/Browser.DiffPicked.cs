// Several lines of a diff at once: a run of them, picked by dragging over them or with Shift, that
// a tick, Space or a menu then puts in the commit or leaves out together, and ticks dragged down,
// which leaves each line passed as the first was left.

sealed partial class Browser
{
    /// <summary>
    /// A run of a diff's rows, from the one it was started at to the one it was taken to, and, side
    /// by side, the side it was started on, which is what a run of one row is of.
    /// </summary>
    readonly record struct DiffRun(int From, int To, bool Old)
    {
        public int First => Math.Min(From, To);

        public int Last => Math.Max(From, To);

        public bool Several => From != To;

        public bool Has(int row) =>
            First <= row && row <= Last;
    }

    // The button held in a diff: where it was pressed, and, pressed on a tick, whether the lines
    // passed are to be ticked, with the picks as they were before, so that coming back up leaves
    // the lines come back over as they were.
    sealed record DiffPress(DiffShown Shown, FileDiff? Diff, int Row, bool Old, LinePicks? Before, bool Tick);

    DiffPress? diffPress;

    // The lines added or deleted in a run: of a run of one row that row's own, on its side, and of
    // more every one of theirs, both sides'.
    static List<int> LinesOf(DiffLayout layout, DiffRun run)
    {
        if (!run.Several)
        {
            return LinesOf(layout, run.From, run.Old);
        }

        var lines = new List<int>();
        for (var index = Math.Max(0, run.First); index <= Math.Min(run.Last, layout.Rows.Count - 1); index++)
        {
            if (layout.Rows[index].Kind == DiffRowKind.Hunk)
            {
                continue;
            }

            lines.AddRange(LinesOf(layout, index, true));
            lines.AddRange(LinesOf(layout, index, false));
        }

        return lines
            .Distinct()
            .ToList();
    }

    // A press on a line picks it, or, with Shift, the run to it from the one picked before.
    void PressDiffRow(DiffShown shown, Hit hit, InputEvent input)
    {
        var old = hit.Item is true;
        if (input.Modifiers.HasFlag(InputModifiers.Shift) &&
            shown.Run is { } run)
        {
            shown.Run = run with
            {
                To = hit.Index
            };
            diffPress = new(shown, shown.Diff, run.From, run.Old, null, false);
            return;
        }

        shown.Run = new(hit.Index, hit.Index, old);
        diffPress = new(shown, shown.Diff, hit.Index, old, null, false);
    }

    // A press on a tick. On one of several lines picked it is for them all, and with Shift for the
    // run to it. Otherwise for its own line, and those it is then dragged over.
    void PressDiffTick(string repo, RepoPanes state, DiffShown shown, Hit hit, InputEvent input)
    {
        if (shown is not {Diff: TextDiff diff, Layout: { } layout} ||
            !CanPick(state, shown))
        {
            return;
        }

        var old = hit.Item is true;
        var own = LinesOf(layout, hit.Index, old);
        if (own.Count == 0)
        {
            return;
        }

        // From the lines picked, or, with none, from the tick clicked last.
        if (input.Modifiers.HasFlag(InputModifiers.Shift) &&
            (shown.Run ?? shown.Ticked) is { } before)
        {
            shown.Run = before with
            {
                To = hit.Index
            };
        }

        var picks = CommitDrafts.PicksToShow(repo, shown.File.Path, diff);
        var tick = !own.All(picks.IsPicked);
        if (layout.Rows[hit.Index].Kind != DiffRowKind.Hunk &&
            shown.Run is {Several: true} run &&
            run.Has(hit.Index))
        {
            CommitDrafts.SetPicks(repo, shown.File.Path, picks.With(LinesOf(layout, run), tick));
            return;
        }

        CommitDrafts.SetPicks(repo, shown.File.Path, picks.With(own, tick));
        if (layout.Rows[hit.Index].Kind != DiffRowKind.Hunk)
        {
            // The line isn't picked by its tick, only noted: dragged from, the run is.
            shown.Run = null;
            shown.Ticked = new(hit.Index, hit.Index, old);
            diffPress = new(shown, diff, hit.Index, old, picks, tick);
        }
    }

    // The pointer taken over a diff with the button held. False where it was pressed elsewhere.
    bool DragDiff(InputEvent input)
    {
        if (diffPress is not { } press)
        {
            return false;
        }

        // Read again, or put away, since: what its rows are isn't known.
        if (ShownDiff != press.Shown ||
            !ReferenceEquals(press.Shown.Diff, press.Diff) ||
            press.Shown is not {Layout: { } layout} shown)
        {
            diffPress = null;
            return true;
        }

        // Past the top or the bottom, the rows are scrolled to it, one at each move.
        var row = shown.First + (int) Math.Floor((input.Y - shown.RowsTop) / diffRowHeight);
        if (input.Y < shown.RowsTop)
        {
            shown.First = Math.Max(0, shown.First - 1);
            row = shown.First;
        }
        else if (row >= shown.First + shown.RowsFit)
        {
            shown.First = Math.Min(shown.First + 1, Math.Max(0, layout.Rows.Count - shown.RowsFit));
            row = shown.First + shown.RowsFit - 1;
        }

        var run = new DiffRun(press.Row, Math.Clamp(row, 0, layout.Rows.Count - 1), press.Old);
        if (shown.Run == run ||
            shown.Run == null && !run.Several)
        {
            return true;
        }

        shown.Run = run;
        if (press.Before is { } before &&
            DiffHome is var (repo, _))
        {
            CommitDrafts.SetPicks(repo, shown.File.Path, before.With(LinesOf(layout, run), press.Tick));
        }

        return true;
    }

    // Space, with lines picked: all of them in the commit, or, with every one in it, out.
    bool ToggleDiffRun(DiffShown shown)
    {
        if (shown is not {Run: { } run, Diff: TextDiff diff, Layout: { } layout} ||
            DiffHome is not var (repo, state) ||
            !CanPick(state, shown))
        {
            return false;
        }

        var lines = LinesOf(layout, run);
        if (lines.Count == 0)
        {
            return false;
        }

        var picks = CommitDrafts.PicksToShow(repo, shown.File.Path, diff);
        CommitDrafts.SetPicks(repo, shown.File.Path, picks.With(lines, !lines.All(picks.IsPicked)));
        return true;
    }

    // Shift with an arrow takes the end of the run up or down a row, scrolled to where it is out
    // of view.
    static bool ExtendDiffRun(DiffShown shown, int by)
    {
        if (shown is not {Run: { } run, Layout: { } layout})
        {
            return false;
        }

        var to = Math.Clamp(run.To + by, 0, layout.Rows.Count - 1);
        shown.Run = run with
        {
            To = to
        };
        shown.First = Math.Clamp(shown.First, Math.Max(0, to - Math.Max(1, shown.RowsFit) + 1), to);
        return true;
    }

    // Edit > Copy over lines picked: their text, one above the other as the unified diff has them.
    bool CopyDiffLines()
    {
        if (TypingIn != Typing.Rows ||
            ShownDiff is not {Run: { } run, Layout: { } layout})
        {
            return false;
        }

        head.CopyText(TextOf(layout, run));
        return true;
    }

    static string TextOf(DiffLayout layout, DiffRun run)
    {
        var lines = new List<string>();
        for (var index = Math.Max(0, run.First); index <= Math.Min(run.Last, layout.Rows.Count - 1); index++)
        {
            var row = layout.Rows[index];
            if (row.Kind == DiffRowKind.Hunk)
            {
                continue;
            }

            if (!run.Several)
            {
                lines.Add(LineOf(row, run.Old)?.Content ?? "");
                continue;
            }

            // The one line, where both sides are of it.
            if (row.Before is { } before &&
                (before.Kind == DiffLineKind.Delete || row.After == null))
            {
                lines.Add(before.Content);
            }

            if (row.After is { } after)
            {
                lines.Add(after.Content);
            }
        }

        return string.Join('\n', lines);
    }

    const int diffCopyLines = 4;
    const int diffTickLines = 5;
    const int diffUntickLines = 6;
    const int diffDiscardLines = 7;

    // The menu over several lines picked, for them all.
    void DiffRunMenu(string repo, RepoPanes state, DiffShown shown, TextDiff diff, DiffLayout layout, DiffRun run, InputEvent input)
    {
        var lines = LinesOf(layout, run);
        List<MenuEntry> items = [new(diffCopyLines, "Copy Lines")];
        LinePicks? picks = null;
        if (shown is {Commit: null, Preview: null})
        {
            var counted = GitState.CountOf(lines.Count, "Line");
            var can = CanPick(state, shown) && lines.Count > 0;
            if (can)
            {
                picks = CommitDrafts.PicksToShow(repo, shown.File.Path, diff);
            }

            items.Add(MenuEntry.Line());
            items.Add(new(diffTickLines, $"Tick {counted}", Disabled: picks == null || lines.All(picks.IsPicked)));
            items.Add(new(diffUntickLines, $"Untick {counted}", Disabled: picks == null || !lines.Any(picks.IsPicked)));
            items.Add(MenuEntry.Line());
            items.Add(new(diffDiscardLines, $"Discard {counted}…", Disabled: !can || !LinePatch.CanDiscard(diff)));
        }

        DrawNow?.Invoke();
        var chosen = head.Menu(items, input.X, input.Y);
        switch (chosen)
        {
            case diffCopyLines:
                head.CopyText(TextOf(layout, run));
                break;
            case diffTickLines or diffUntickLines when picks != null:
                CommitDrafts.SetPicks(repo, shown.File.Path, picks.With(lines, chosen == diffTickLines));
                break;
            case diffDiscardLines:
                DiscardLines(repo, state, shown, diff, lines, GitState.CountOf(lines.Count, "line"));
                break;
        }
    }
}
