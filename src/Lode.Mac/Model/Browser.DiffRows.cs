// The rows of a diff of text: a hunk's heading, with the arrows that show more of the file around
// it, and its lines, one above the other or the old beside the new, each with its number, the
// box that picks it, and its code in the colours of its language.

sealed partial class Browser
{
    // Where the parts of a line are. One above the other there is one of these, as wide as the
    // diff, with a number for each side; side by side there is one for each side, with its own.
    readonly record struct DiffColumns(float Left, float Numbers, float Sign, float Content, float Right);

    // As many as leave nothing to see of a measure's rounding up to a whole point.
    static readonly string measuredCode = new('0', 1000);

    /// <summary>
    /// How wide one character of code is, which every one of them is: of a thousand, measured
    /// and shared out. A measure is rounded up to a whole point, so the one character measured
    /// alone was 8 points for the 7.2 it is drawn as, and each part of a coloured line was put
    /// further past the end of the part before it.
    /// </summary>
    internal static float CodeCharacter(ITextMeasure head) =>
        head.Width(measuredCode, FontRole.Mono) / measuredCode.Length;

    // What every row of one drawing of a diff shares.
    sealed class DiffPaint
    {
        public required BrowserTab Tab { get; init; }

        public required DiffLayout Layout { get; init; }

        /// <summary>
        /// The lines ticked to commit. Null where none can be picked.
        /// </summary>
        public LinePicks? Picks { get; init; }

        /// <summary>
        /// How wide the boxes that pick lines are, which is nothing where there are none.
        /// </summary>
        public float Gutter { get; init; }

        /// <summary>
        /// How wide a character is: every one of the font is as wide as every other, so where
        /// a part of a line is comes from how many columns are before it.
        /// </summary>
        public float Character { get; init; }

        public float Number { get; init; }

        /// <summary>
        /// The first column shown, and how many fit.
        /// </summary>
        public int Left { get; init; }

        public int Fit { get; init; }

        /// <summary>
        /// Whether any hunk has an arrow that shows more of the file: room is left for them in
        /// every heading then, so the headings' words start in the same place.
        /// </summary>
        public bool Arrows { get; init; }

        /// <summary>
        /// What the rows have of what the find bar looks for. Null with nothing looked for.
        /// </summary>
        public DiffFound? Found { get; init; }

        /// <summary>
        /// The rows picked. Null with none.
        /// </summary>
        public DiffRun? Run { get; init; }
    }

    // What a run of a line's code is built in, a character at a time.
    StringBuilder diffRun = new();

    // A diff laid out again, for other hunks or the other way round: more of the file shown
    // around its hunks, or less, or the old beside the new.
    static DiffLayout Relaid(DiffLayout layout, IReadOnlyList<DiffHunk> hunks, bool split) =>
        layout with
        {
            Hunks = hunks,
            Split = split,
            Rows = DiffRows.Build(hunks, split),
            Widest = DiffRows.Widest(hunks)
        };

    static DiffColumns ColumnsOf(float left, float right, float gutter, float number, int numbers, float character)
    {
        var first = left + gutter;
        var sign = first + number * numbers + 6;
        return new(left, first, sign, sign + character * 2, right);
    }

    void DrawDiffRows(Canvas canvas, BrowserTab tab, string repo, RepoPanes state, DiffShown shown, TextDiff diff, DiffLayout layout, RectangleF area)
    {
        // Shown the other way since it was laid out, from this window or another.
        if (layout.Split != settings.DiffSplit)
        {
            layout = Relaid(layout, layout.Hunks, settings.DiffSplit);
            shown.Layout = layout;
        }

        var palette = Palette;
        var rows = layout.Rows;
        var visible = Math.Max(0, (int) (area.Height / diffRowHeight));
        shown.First = Math.Clamp(shown.First, 0, Math.Max(0, rows.Count - visible));
        var scroller = rows.Count > visible ? head.ScrollerWidth : 0;
        var right = area.Right - scroller;
        var character = CodeCharacter(head);
        var digits = Math.Max(2, TextDiff.MaxLineNumberOf(layout.Hunks).ToString(CultureInfo.InvariantCulture).Length);
        var number = digits * character + 10;
        LinePicks? picks = null;
        float gutter = 0;
        if (CanPick(state, shown))
        {
            picks = CommitDrafts.PicksToShow(repo, shown.File.Path, diff);
            gutter = 24;
        }

        var whole = ColumnsOf(area.X, right, gutter, number, 2, character);
        var middle = area.X + (right - area.X) / 2;
        var old = ColumnsOf(area.X, middle, gutter, number, 1, character);
        var now = ColumnsOf(middle, right, gutter, number, 1, character);
        var code = whole;
        if (layout.Split)
        {
            code = old;
        }

        // As far across as leaves the end of the longest line in view, and no further.
        var fit = Math.Max(1, (int) ((code.Right - code.Content - 4) / character));
        shown.Left = Math.Clamp(shown.Left, 0, Math.Max(0, layout.Widest + 1 - fit));
        shown.RowsFit = visible;
        shown.RowsTop = area.Y;
        shown.ColumnsFit = fit;
        var found = FoundIn(shown, layout);
        var paint = new DiffPaint
        {
            Tab = tab,
            Layout = layout,
            Picks = picks,
            Gutter = gutter,
            Character = character,
            Number = number,
            Left = shown.Left,
            Fit = fit,
            Arrows = layout.Lines != null && layout.Hunks.Any(_ => _.Expansion != HunkExpansion.None),
            Found = found,
            Run = shown.Run
        };
        for (var index = shown.First; index < Math.Min(rows.Count, shown.First + visible); index++)
        {
            var row = rows[index];
            var hunk = layout.Hunks[row.HunkIndex];
            var y = area.Y + (index - shown.First) * diffRowHeight;
            if (row.Kind == DiffRowKind.Hunk)
            {
                DrawHunkRow(canvas, paint, new(area.X, y, right - area.X, diffRowHeight), index, hunk);
                continue;
            }

            if (layout.Split)
            {
                DrawDiffSide(canvas, paint, old, y, index, hunk, row.Before, true, row.BeforeChanged);
                DrawDiffSide(canvas, paint, now, y, index, hunk, row.After, false, row.AfterChanged);
                canvas.Fill(new(middle, y, 1, diffRowHeight), palette.Edge);
                continue;
            }

            // One above the other, a row is the one line: a deleted one as the old file had
            // it, and any other as the file has it now.
            if (row.Kind == DiffRowKind.Deleted)
            {
                DrawDiffSide(canvas, paint, whole, y, index, hunk, row.Before, true, row.BeforeChanged);
                continue;
            }

            DrawDiffSide(canvas, paint, whole, y, index, hunk, row.After ?? row.Before, false, row.AfterChanged);
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                diffScroller,
                new(area.Right - scroller, area.Y, scroller, visible * diffRowHeight),
                (int) (shown.First * diffRowHeight),
                (int) (visible * diffRowHeight),
                (int) (rows.Count * diffRowHeight)));
        }
    }

    // A hunk's heading, across both sides: the box that picks every line of it, the arrows that
    // show more of the file around it, where the file's lines were read to show, and what git
    // says of where it is.
    void DrawHunkRow(Canvas canvas, DiffPaint paint, RectangleF line, int index, DiffHunk hunk)
    {
        var palette = Palette;
        canvas.Fill(line, palette.Chrome);
        if (paint.Run is { } run &&
            run.Has(index))
        {
            canvas.Fill(line, PickedLine);
        }

        if (paint.Picks is { } picks)
        {
            var lines = PickableOf(hunk);
            var picked = lines.Count(picks.IsPicked);
            if (lines.Count > 0)
            {
                DrawTick(canvas, new(line.X + 6, line.Y + 3, 12, 12), picked == lines.Count, picked > 0 && picked < lines.Count, false);
                hits.Add(new(new(line.X, line.Y, paint.Gutter, line.Height), HitKind.DiffTick, index, Tab: paint.Tab));
            }
        }

        var x = line.X + paint.Gutter + 4;
        if (paint.Arrows)
        {
            var first = new RectangleF(x, line.Y + 1, 18, 16);
            var second = new RectangleF(x + 20, line.Y + 1, 18, 16);
            switch (hunk.Expansion)
            {
                case HunkExpansion.Up:
                    DiffArrow(canvas, paint, first, "chevron.up", HitKind.DiffExpandUp, index, "Show more of the file above");
                    break;
                case HunkExpansion.Down:
                    DiffArrow(canvas, paint, first, "chevron.down", HitKind.DiffExpandDown, index, "Show more of the file below");
                    break;
                case HunkExpansion.Short:
                    DiffArrow(canvas, paint, first, "arrow.up.and.down", HitKind.DiffExpandUp, index, "Show the lines between");
                    break;
                case HunkExpansion.Both:
                    DiffArrow(canvas, paint, first, "chevron.down", HitKind.DiffExpandDown, index, "Show more of the file below");
                    DiffArrow(canvas, paint, second, "chevron.up", HitKind.DiffExpandUp, index, "Show more of the file above");
                    break;
            }

            x += 40;
        }

        canvas.Text(new(x + 4, line.Y, Math.Max(0, line.Right - x - 8), line.Height), hunk.Heading, palette.Dim, FontRole.Mono);
        hits.Add(new(line, HitKind.DiffRow, index, Tab: paint.Tab));
    }

    void DiffArrow(Canvas canvas, DiffPaint paint, RectangleF bounds, string symbol, HitKind kind, int index, string tip)
    {
        var palette = Palette;
        if (Hovered(bounds))
        {
            canvas.Fill(bounds, palette.Hover, 4);
        }

        canvas.Symbol(RectangleF.Inflate(bounds, -4, -3), symbol, palette.Dim);
        canvas.Tip(bounds, tip);
        hits.Add(new(bounds, kind, index, Tab: paint.Tab));
    }

    // One side of a row: all of it, one above the other, and side by side the old half of it
    // or the new. A half with no line is beside a line added or deleted.
    void DrawDiffSide(Canvas canvas, DiffPaint paint, DiffColumns columns, float y, int index, DiffHunk hunk, DiffLine? line, bool old, ChangedRange? changed)
    {
        var palette = Palette;
        var dark = Dark;
        var bounds = new RectangleF(columns.Left, y, columns.Right - columns.Left, diffRowHeight);
        if (line == null)
        {
            canvas.Fill(bounds, DiffColors.Empty(dark));
            return;
        }

        var added = line.Kind == DiffLineKind.Add;
        var deleted = line.Kind == DiffLineKind.Delete;
        var text = line.Content;
        var code = new RectangleF(columns.Content, y, Math.Max(0, columns.Right - columns.Content - 4), diffRowHeight);
        if (added || deleted)
        {
            canvas.Fill(bounds, DiffColors.Line(added, dark));
            if (changed is { } range &&
                range.Start + range.Length <= text.Length)
            {
                LightCode(canvas, paint, code, text, range.Start, range.Length, DiffColors.Changed(added, dark));
            }
        }

        // Picked, of one row the side it was picked on, and of several both.
        if (paint.Run is { } run &&
            run.Has(index) &&
            (run.Several || !paint.Layout.Split || run.Old == old))
        {
            canvas.Fill(bounds, PickedLine);
        }

        // What the find bar found of the line, over what changed of it: the old side's of a
        // line both sides have is the new side's too.
        if (paint.Found is { } found &&
            found.ByRow.TryGetValue(index, out var matches))
        {
            var both = ReferenceEquals(paint.Layout.Rows[index].Before, paint.Layout.Rows[index].After);
            foreach (var match in matches)
            {
                if (paint.Layout.Split &&
                    !both &&
                    match.Right == old)
                {
                    continue;
                }

                if (match.End <= text.Length)
                {
                    var current = found.Current >= 0 && found.Matches[found.Current] == match;
                    LightCode(canvas, paint, code, text, match.Start, match.End - match.Start, DiffColors.Match(current, dark));
                }
            }
        }

        if (added || deleted)
        {
            canvas.Text(new(columns.Sign, y, paint.Character * 2, diffRowHeight), added ? "+" : "-", added ? palette.Added : palette.Deleted, FontRole.Mono);
            if (paint.Picks is { } picks &&
                line.Index is { } pickable)
            {
                DrawTick(canvas, new(columns.Left + 6, y + 3, 12, 12), picks.IsPicked(pickable), false, false);
                hits.Add(new(new(columns.Left, y, paint.Gutter, diffRowHeight), HitKind.DiffTick, index, Tab: paint.Tab, Item: old));
            }
        }

        if (paint.Layout.Split)
        {
            // A side has the one number: the line's on that side.
            var own = line.NewNumber;
            if (old)
            {
                own = line.OldNumber;
            }

            DrawLineNumber(canvas, paint, columns.Numbers, y, own);
        }
        else
        {
            if (!added)
            {
                DrawLineNumber(canvas, paint, columns.Numbers, y, line.OldNumber);
            }

            if (!deleted)
            {
                DrawLineNumber(canvas, paint, columns.Numbers + paint.Number, y, line.NewNumber);
            }
        }

        // The numbers set off from the line, which a hunk's heading runs across.
        canvas.Fill(new(columns.Sign - 4, y, 1, diffRowHeight), palette.Edge);
        DrawCode(canvas, paint, hunk, line, old, code);
        hits.Add(new(bounds, HitKind.DiffRow, index, Tab: paint.Tab, Item: old));
    }

    // Over a line picked: the accent, thin enough for the line's own colour to be told through it.
    uint PickedLine => Palette.Accent & 0x00FFFFFF | 0x38000000;

    void DrawLineNumber(Canvas canvas, DiffPaint paint, float x, float y, int? number)
    {
        if (number is { } shown)
        {
            canvas.Text(new(x, y, paint.Number - 4, diffRowHeight), shown.ToString(CultureInfo.InvariantCulture), Palette.Dim, FontRole.Mono, ItemFlags.Right);
        }
    }

    // What is behind a part of a line's code, the part of it that changed say, as far as it is
    // in the columns shown.
    static void LightCode(Canvas canvas, DiffPaint paint, RectangleF code, string text, int start, int length, uint color)
    {
        var from = DiffRows.Columns(text.AsSpan(0, start));
        var to = DiffRows.Columns(text.AsSpan(start, length), from);
        var lit = new RectangleF(code.X + (from - paint.Left) * paint.Character, code.Y, (to - from) * paint.Character, code.Height);
        lit = RectangleF.Intersect(lit, code);
        if (lit.Width > 0)
        {
            canvas.Fill(lit, color);
        }
    }

    // A line's code, from the first column shown for as many as fit, each run of it in the
    // colour of what it is in its language. Cut to whole columns here, since the renderer ends
    // a text too long for its place with an ellipsis, which a line of code is not to have.
    void DrawCode(Canvas canvas, DiffPaint paint, DiffHunk hunk, DiffLine line, bool old, RectangleF code)
    {
        var text = line.Content;
        if (text.Length == 0 ||
            code.Width < paint.Character)
        {
            return;
        }

        var plain = Palette.Text;
        if (!DiffText.IsNarrow(text))
        {
            // A line with characters wider than a column, or of no width, is one colour: where
            // a run of it starts can't be told from how many characters are before it.
            var rest = DiffText.From(text, paint.Left);
            if (rest.Length > 0)
            {
                canvas.Text(code, rest, plain, FontRole.Mono);
            }

            return;
        }

        var at = 0;
        var column = 0;
        var dark = Dark;
        if (paint.Layout.Syntax is { } syntax)
        {
            foreach (var run in syntax.RunsOf(hunk, line, old))
            {
                if (run.Start < at ||
                    run.End > text.Length)
                {
                    continue;
                }

                column = DrawRun(canvas, paint, code, text, at, run.Start, column, plain);
                column = DrawRun(canvas, paint, code, text, run.Start, run.End, column, DiffColors.Syntax(run.Kind, dark, plain));
                at = run.End;
            }
        }

        DrawRun(canvas, paint, code, text, at, text.Length, column, plain);
    }

    // The characters of a line from one place to another, in a colour: those of them in the
    // columns shown, a tab as the spaces up to the next column that is a multiple of four.
    // Gives the column the next character is in.
    int DrawRun(Canvas canvas, DiffPaint paint, RectangleF code, string text, int from, int to, int column, uint color)
    {
        if (from >= to)
        {
            return column;
        }

        var end = paint.Left + paint.Fit;
        var first = -1;
        var inked = false;
        diffRun.Clear();
        for (var index = from; index < to; index++)
        {
            var character = text[index];
            var wide = 1;
            if (character == '\t')
            {
                wide = 4 - column % 4;
                character = ' ';
            }

            for (var part = 0; part < wide; part++)
            {
                if (column >= paint.Left &&
                    column < end)
                {
                    if (first < 0)
                    {
                        first = column;
                    }

                    diffRun.Append(character);
                    inked |= character != ' ';
                }

                column++;
            }
        }

        // Nothing is drawn of a run that is all spaces. Two columns more than it takes are
        // left for it, so no rounding of its width ends it with an ellipsis.
        if (inked)
        {
            canvas.Text(
                new(code.X + (first - paint.Left) * paint.Character, code.Y, (diffRun.Length + 2) * paint.Character, code.Height),
                diffRun.ToString(),
                color,
                FontRole.Mono);
        }

        return column;
    }
}

/// <summary>
/// What of a line of code can be laid out by counting: its characters, where each is a column
/// wide, which those of a monospaced font are, but for the few that aren't.
/// </summary>
static class DiffText
{
    /// <summary>
    /// Whether every character of a line is one column wide: none of the wide ones, of Chinese,
    /// Japanese and Korean, none that is half of a pair, as an emoji's are, and none of no width
    /// of its own, an accent set on the letter before it or a joiner.
    /// </summary>
    public static bool IsNarrow(string text)
    {
        foreach (var character in text)
        {
            if (character < 0x300)
            {
                continue;
            }

            if (IsWide(character) ||
                char.GetUnicodeCategory(character) is UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark or UnicodeCategory.Format or UnicodeCategory.Surrogate)
            {
                return false;
            }
        }

        return true;
    }

    static bool IsWide(char character) =>
        character is
            >= '\u1100' and <= '\u115F' or
            >= '\u2E80' and <= '\uA4CF' or
            >= '\uAC00' and <= '\uD7A3' or
            >= '\uF900' and <= '\uFAFF' or
            >= '\uFE30' and <= '\uFE4F' or
            >= '\uFF00' and <= '\uFF60' or
            >= '\uFFE0' and <= '\uFFE6';

    /// <summary>
    /// A line from what it draws as its <paramref name="left"/>th character on, with each tab
    /// as the spaces up to the next column that is a multiple of four: for a line that isn't
    /// <see cref="IsNarrow"/>, where a character and a column are not the same.
    /// </summary>
    public static string From(string text, int left)
    {
        var builder = new StringBuilder(text.Length + 8);
        var column = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            var element = elements.GetTextElement();
            var wide = 1;
            if (element == "\t")
            {
                wide = 4 - column % 4;
                element = new(' ', wide);
            }

            if (column >= left)
            {
                builder.Append(element);
            }

            column += wide;
        }

        return builder.ToString();
    }
}
