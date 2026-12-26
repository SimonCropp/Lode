// Find in the diff shown: a bar over its rows with what to find, every match of it in the rows
// shown lit, and the one gone to lit more. Command and F opens it while a diff is shown; Return
// and Command and G go to the next match, with Shift, or Option, to the one before; Escape
// closes it. What was typed is still there for the next diff, as a browser's find keeps it.

sealed partial class Browser
{
    const float diffFindHeight = 34;

    /// <summary>
    /// A match in a diff: the row it is in, the side of it where the old is beside the new, and
    /// the characters of the line.
    /// </summary>
    internal readonly record struct DiffMatch(int Row, bool Right, int Start, int End);

    // What a diff's rows, as they are laid out, have of what is looked for.
    sealed class DiffFound
    {
        public required DiffLayout Layout { get; init; }

        public required string Text { get; init; }

        public required bool MatchCase { get; init; }

        public List<DiffMatch> Matches { get; } = [];

        public Dictionary<int, List<DiffMatch>> ByRow { get; } = [];

        /// <summary>
        /// Which of <see cref="Matches"/> was gone to, -1 for none.
        /// </summary>
        public int Current { get; set; } = -1;
    }

    bool diffFinding;
    string diffFindText = "";
    bool diffFindCase;

    /// <summary>
    /// The matches in the diff shown, and which was gone to. For tests.
    /// </summary>
    internal (IReadOnlyList<DiffMatch> Matches, int Current) DiffMatches
    {
        get
        {
            if (ShownDiff is {Layout: { } layout} shown &&
                FoundIn(shown, layout) is { } found)
            {
                return (found.Matches, found.Current);
            }

            return ([], -1);
        }
    }

    // There is something to find in where a diff of text is shown.
    bool CanFindInDiff =>
        Tab.Found == null &&
        ShownDiff is {Diff: TextDiff, Layout: not null};

    void OpenDiffFind()
    {
        diffFinding = true;
        TypingIn = Typing.DiffFind;
        FindInDiff();
    }

    void CloseDiffFind()
    {
        diffFinding = false;
        if (TypingIn == Typing.DiffFind)
        {
            TypingIn = Typing.Rows;
        }

        if (ShownDiff is { } shown)
        {
            shown.Found = null;
        }
    }

    // The matches in a diff as it is laid out now: found again once it is laid out another way,
    // or something else is looked for. The match gone to is still, where it still shows, the
    // same line's.
    DiffFound? FoundIn(DiffShown shown, DiffLayout layout)
    {
        if (!diffFinding ||
            diffFindText.Length == 0)
        {
            shown.Found = null;
            return null;
        }

        if (shown.Found is { } known &&
            ReferenceEquals(known.Layout, layout) &&
            known.Text == diffFindText &&
            known.MatchCase == diffFindCase)
        {
            return known;
        }

        var found = new DiffFound
        {
            Layout = layout,
            Text = diffFindText,
            MatchCase = diffFindCase
        };

        // Those of a row's old side before its new one's; of a line both sides have, side by
        // side, the old side's alone.
        for (var index = 0; index < layout.Rows.Count; index++)
        {
            var row = layout.Rows[index];
            if (row.Kind == DiffRowKind.Hunk)
            {
                continue;
            }

            if (!layout.Split)
            {
                AddMatches(found, index, false, row.Before ?? row.After);
                continue;
            }

            AddMatches(found, index, false, row.Before);
            if (!ReferenceEquals(row.After, row.Before))
            {
                AddMatches(found, index, true, row.After);
            }
        }

        if (shown.Found is {Current: >= 0} before &&
            LineOf(before.Layout, before.Matches[before.Current]) is { } line)
        {
            var start = before.Matches[before.Current].Start;
            found.Current = found.Matches.FindIndex(_ => _.Start == start && ReferenceEquals(LineOf(layout, _), line));
        }

        shown.Found = found;
        return found;
    }

    // Every match in a line, none over another.
    static void AddMatches(DiffFound found, int index, bool right, DiffLine? line)
    {
        if (line == null)
        {
            return;
        }

        var comparison = StringComparison.OrdinalIgnoreCase;
        if (found.MatchCase)
        {
            comparison = StringComparison.Ordinal;
        }

        var content = line.ContentSpan;
        var at = 0;
        while (at < content.Length)
        {
            var from = content[at..].IndexOf(found.Text, comparison);
            if (from < 0)
            {
                return;
            }

            var start = at + from;
            var match = new DiffMatch(index, right, start, start + found.Text.Length);
            found.Matches.Add(match);
            if (!found.ByRow.TryGetValue(index, out var inRow))
            {
                inRow = [];
                found.ByRow[index] = inRow;
            }

            inRow.Add(match);
            at = match.End;
        }
    }

    // The line a match is in: the old side's, unless the match is on the new side.
    static DiffLine? LineOf(DiffLayout layout, DiffMatch match)
    {
        if (match.Row >= layout.Rows.Count)
        {
            return null;
        }

        var row = layout.Rows[match.Row];
        if (match.Right)
        {
            return row.After;
        }

        return row.Before ?? row.After;
    }

    // What is looked for changed, or how: found afresh, and on to the first match at or after
    // the one gone to before, or else the top row, as a browser's find does while what to find
    // is typed.
    void FindInDiff()
    {
        if (ShownDiff is not {Layout: { } layout} shown)
        {
            return;
        }

        var from = new DiffMatch(shown.First, false, 0, 0);
        if (shown.Found is {Current: >= 0} before)
        {
            from = before.Matches[before.Current];
        }

        shown.Found = null;
        if (FoundIn(shown, layout) is not {Matches.Count: > 0} found)
        {
            return;
        }

        found.Current = FirstMatchFrom(found, from);
        ScrollToMatch(shown, found.Matches[found.Current]);
    }

    // On to the next match, or the one before, round from the last to the first. With none gone
    // to yet, the first at or after the top row, or the last before it. With nothing looked
    // for, the bar is opened to say what.
    void StepDiffFind(bool forward)
    {
        if (ShownDiff is not {Layout: { } layout} shown)
        {
            return;
        }

        if (!diffFinding ||
            diffFindText.Length == 0)
        {
            OpenDiffFind();
            return;
        }

        if (FoundIn(shown, layout) is not {Matches.Count: > 0} found)
        {
            return;
        }

        var count = found.Matches.Count;
        var step = 1;
        if (!forward)
        {
            step = -1;
        }

        if (found.Current >= 0)
        {
            found.Current = (found.Current + step + count) % count;
        }
        else
        {
            found.Current = FirstMatchFrom(found, new(shown.First, false, 0, 0));
            if (!forward)
            {
                found.Current = (found.Current - 1 + count) % count;
            }
        }

        ScrollToMatch(shown, found.Matches[found.Current]);
    }

    // The next match, or the one before: of the diff shown, or else of what Find in Files found.
    void FindStep(bool forward)
    {
        if (CanFindInDiff)
        {
            StepDiffFind(forward);
            return;
        }

        NextMatch(forward);
    }

    // The first match at or after a place, round to the first of all past the last.
    static int FirstMatchFrom(DiffFound found, DiffMatch from)
    {
        var index = found.Matches.FindIndex(_ => Order(_, from) >= 0);
        return Math.Max(0, index);
    }

    static int Order(DiffMatch match, DiffMatch other)
    {
        if (match.Row != other.Row)
        {
            return match.Row.CompareTo(other.Row);
        }

        if (match.Right != other.Right)
        {
            return match.Right.CompareTo(other.Right);
        }

        return match.Start.CompareTo(other.Start);
    }

    // A match brought into view: its row a third of the way down, unless it shows already, and
    // its characters a third of the way across, unless they show already, or back at the start
    // where they show from there. By what fitted when the diff was last drawn.
    static void ScrollToMatch(DiffShown shown, DiffMatch match)
    {
        var rows = Math.Max(1, shown.RowsFit);
        if (match.Row < shown.First ||
            match.Row >= shown.First + rows)
        {
            shown.First = Math.Max(0, match.Row - rows / 3);
        }

        if (shown.Layout is not { } layout ||
            LineOf(layout, match) is not { } line ||
            match.End > line.Content.Length)
        {
            return;
        }

        var text = line.Content;
        var from = DiffRows.Columns(text.AsSpan(0, match.Start));
        var to = DiffRows.Columns(text.AsSpan(match.Start, match.End - match.Start), from);
        var fit = Math.Max(4, shown.ColumnsFit);
        if (to <= fit - 2)
        {
            shown.Left = 0;
            return;
        }

        if (from >= shown.Left + 2 &&
            to <= shown.Left + fit - 2)
        {
            return;
        }

        shown.Left = Math.Max(0, from - fit / 3);
    }

    // From 1, as 0 is the index of a hit that has none.
    const int diffFindCaseButton = 1;
    const int diffFindPrevious = 2;
    const int diffFindNext = 3;
    const int diffFindClose = 4;

    // The bar, at the top of where the rows go. Gives what is left for them.
    RectangleF DrawDiffFind(Canvas canvas, BrowserTab tab, DiffShown shown, DiffLayout layout, RectangleF area)
    {
        var palette = Palette;
        var bar = new RectangleF(area.X, area.Y, area.Width, diffFindHeight);
        canvas.Fill(bar, palette.Chrome);
        canvas.Fill(new(bar.X, bar.Bottom - 1, bar.Width, 1), palette.Edge);

        var close = new RectangleF(bar.Right - 28, bar.Y + 7, 20, 20);
        DiffFindButton(canvas, tab, close, "xmark", diffFindClose, "Close (Esc)");

        var box = new RectangleF(bar.X + 8, bar.Y + 5, Math.Clamp(bar.Width - 230, 80, 260), 24);
        DrawBox(canvas, box, Typing.DiffFind, "Find in diff", "magnifyingglass");

        // In the case typed, lit while it is on, as Find in Files' is.
        var matchCase = new RectangleF(box.Right + 6, box.Y, 30, 24);
        if (diffFindCase)
        {
            canvas.Fill(matchCase, palette.Accent, 6);
            canvas.Text(matchCase, "Aa", palette.SelectedText, FontRole.Small, ItemFlags.Center);
        }
        else
        {
            if (Hovered(matchCase))
            {
                canvas.Fill(matchCase, palette.Hover, 6);
            }

            canvas.Stroke(matchCase, palette.Edge, 6);
            canvas.Text(matchCase, "Aa", palette.Dim, FontRole.Small, ItemFlags.Center);
        }

        canvas.Tip(matchCase, "In the case typed");
        hits.Add(new(matchCase, HitKind.DiffFindButton, diffFindCaseButton, Tab: tab));

        var previous = new RectangleF(matchCase.Right + 6, bar.Y + 7, 20, 20);
        var next = new RectangleF(previous.Right + 2, bar.Y + 7, 20, 20);
        DiffFindButton(canvas, tab, previous, "chevron.up", diffFindPrevious, "The match before (Shift+Return)");
        DiffFindButton(canvas, tab, next, "chevron.down", diffFindNext, "The next match (Return)");

        // How many there are, and which was gone to.
        if (diffFindText.Length > 0)
        {
            var count = "No matches";
            var color = palette.Deleted;
            if (FoundIn(shown, layout) is {Matches.Count: > 0} found)
            {
                color = palette.Dim;
                count = Plural(found.Matches.Count, "match", "matches");
                if (found.Current >= 0)
                {
                    count = $"{found.Current + 1} of {found.Matches.Count}";
                }
            }

            canvas.Text(new(next.Right + 8, bar.Y, Math.Max(0, close.X - next.Right - 16), bar.Height), count, color, FontRole.Small);
        }

        hits.Add(new(bar, HitKind.DiffArea, Tab: tab));
        return new(area.X, bar.Bottom, area.Width, Math.Max(0, area.Bottom - bar.Bottom));
    }

    void DiffFindButton(Canvas canvas, BrowserTab tab, RectangleF bounds, string symbol, int index, string tip)
    {
        var palette = Palette;
        if (Hovered(bounds))
        {
            canvas.Fill(bounds, palette.Hover, 4);
        }

        canvas.Symbol(RectangleF.Inflate(bounds, -5, -5), symbol, palette.Dim);
        canvas.Tip(bounds, tip);
        hits.Add(new(bounds, HitKind.DiffFindButton, index, Tab: tab));
    }

    void ClickDiffFind(int button)
    {
        switch (button)
        {
            case diffFindCaseButton:
                diffFindCase = !diffFindCase;
                FindInDiff();
                return;
            case diffFindPrevious:
                StepDiffFind(false);
                return;
            case diffFindNext:
                StepDiffFind(true);
                return;
            case diffFindClose:
                CloseDiffFind();
                return;
        }
    }
}
