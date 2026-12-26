/// <summary>
/// The lines of a text file's diff, drawn as GitHub Desktop draws them: one above the other, the
/// old and new line numbers side by side in the gutter, or the old file beside the new, each
/// with its numbers; added lines green, deleted red, the part of a line that changed darker; each
/// hunk's @@ heading on blue, its gutter holding the arrows that show more of the file. Lines of
/// an uncommitted change can be picked to commit by clicking or dragging down their numbers, the
/// numbers of those picked blue; the strip beside the numbers picks a run of changes at once.
/// Its menu discards the line right-clicked, or the lines selected, or the hunk. Long lines
/// scroll sideways, or, wrapped, go on down onto as many lines as they take, each after the first
/// marked ↳ where the first has its + or -, a row as tall as the longer of its sides; only the
/// rows showing are drawn, however long the diff, and of a long line only what shows of it. The
/// text is selected as an editor's is, from a character to another, by dragging, a word by a
/// double-click, a line by a third click, and copied with Ctrl+C. What the find bar over it finds
/// is marked, and gone to match by match.
/// </summary>
sealed class DiffCanvas : Control
{
    // Pixels at 100% scale.
    const int numberPadding = 6;
    const int handleWidth = 10;
    const int textInset = 8;
    const int rowPadding = 4;

    // How much of the selection's blue shows over a line, the colours under it showing through.
    const int selectionAlpha = 0x55;

    // A line longer than this, in characters, has only the part of it around what shows measured
    // and drawn, rather than all of it, which for a minified line of a megabyte took seconds on
    // every paint and every step sideways; the rest is placed a character's width a column. A
    // shorter one is measured from its start, a wide character in it moving what follows.
    const int longLine = 1024;

    // How many columns of a long line are measured either side of what shows, give or take.
    const int measuredBlock = 256;

    // How many characters a step sideways is, by an arrow key or a notch of the wheel.
    const int sidewaysStep = 4;

    // How far a notch of the wheel turns it, as Windows counts: WHEEL_DELTA.
    const int wheelNotch = 120;

    const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.PreserveGraphicsClipping;

    OwnScrollBar vertical = new(Orientation.Vertical, () => DiffStyle.Background);
    OwnScrollBar horizontal = new(Orientation.Horizontal, () => DiffStyle.Background);
    ToolTip tip = new();
    Font codeFont;
    int rowHeight;
    int charWidth;

    // Whether the code font draws every printable ASCII character a character's width, as a
    // monospaced font does, so a run of them is as wide as it is long, unmeasured.
    bool asciiMonospaced;

    TextDiff? diff;
    DiffSyntax? syntax;
    IReadOnlyList<DiffHunk> hunks = [];
    IReadOnlyList<DiffHunk> unexpanded = [];
    List<DiffRow> rows = [];
    IReadOnlyList<string>? newLines;
    bool split;
    LinePicks? picks;
    string? pickHint;
    int widest;

    // How wide the widest line is drawn, in pixels, worked out once it is first wanted as the
    // rows change: -1 till then.
    int widestDrawn = -1;

    // How many digits the gutter has room for, at least three.
    int numberDigits = 3;

    // Whether long lines wrap, onto as many lines down as they take, rather than scrolling
    // sideways.
    bool wrap;

    // Wrapped: the line down each row starts on, and, after the last row's, how many lines down
    // there are; null when not wrapped, each row a line. And the pieces each row's line is wrapped
    // into, on the left, or one above the other, and side by side on the right: null for a line
    // that fits.
    int[]? firstLines;
    Piece[]?[] leftPieces = [];
    Piece[]?[] rightPieces = [];

    // What the rows were last wrapped for, and whether, wrapped, they run past the bottom, the
    // scrollbar down the right taking room from them.
    WrapKey? wrappedFor;
    bool wrapsPastBottom;

    // How wide what draws as one character is, other than printable ASCII in a monospaced font,
    // measured once, for where a line wraps.
    Dictionary<string, int> elementWidths = new(StringComparer.Ordinal);

    // Printable ASCII and the tab: a line of only these, in a monospaced font, is a character's
    // width a column.
    static readonly SearchValues<char> plainCharacters = SearchValues.Create("\t" + string.Concat(Enumerable.Range(' ', '~' - ' ' + 1).Select(_ => (char) _)));

    // What the pointer is over.
    int hoverRow = -1;
    Part hoverPart;
    bool hoverRight;

    // The run of changes the pointer is over, on the strip beside the numbers, which is drawn
    // lighter: worked out once, for the rows it is of, and used again while the pointer is over a
    // row of it, as a run is the same whichever of its rows it is found from. Every row drawn
    // went through all of the run, and made a list of it, which beside a new file of 100,000
    // lines, one run, was millions of steps every time the pointer moved.
    (List<DiffRow>? Rows, int First, int Last) hoveredRun;

    // The text selected, for Ctrl+C: from where the drag started to where it is now, each a row
    // and a character of its line, nothing while they are the same place; and, side by side,
    // the side, which a drag stays on.
    TextPlace? anchor;
    TextPlace active;
    bool selectRight;
    bool selecting;

    // Scrolls while a drag selecting is past the text, to where the pointer is.
    Timer scrollTimer = new()
    {
        Interval = 50
    };

    Point selectPoint;

    // The last double-click, as Environment.TickCount64, and where: a third click there selects
    // the line.
    long doubleClickedAt = long.MinValue / 2;
    Point doubleClickPoint;

    // What the wheel has turned short of a whole row down or up, and of a whole character
    // sideways, in rows and characters times a notch.
    int wheelRows;
    int wheelCharacters;

    // What the find bar finds, and how, every match of it in the rows shown, in order, and the
    // one it went to, -1 for none yet.
    string finding = "";
    bool findMatchCase;
    List<DiffMatch> matches = [];
    int currentMatch = -1;

    // Numbers dragged down to pick lines: from where, which side, picking or not, and what was
    // picked before.
    bool dragging;
    int dragStart;
    bool dragRight;
    bool dragPick;
    LinePicks? dragBase;

    // The rows it was in, which Shift can take it further in while they are those shown.
    List<DiffRow>? dragRows;

    enum Part
    {
        None,
        Text,
        Gutter,
        Handle,
        ExpandUp,
        ExpandDown,
        ExpandShort
    }

    /// <summary>
    /// A place in the text: a row, and the character of its line it is before.
    /// </summary>
    internal readonly record struct TextPlace(int Row, int Column) : IComparable<TextPlace>
    {
        public int CompareTo(TextPlace other)
        {
            if (Row != other.Row)
            {
                return Row.CompareTo(other.Row);
            }

            return Column.CompareTo(other.Column);
        }
    }

    // The characters of a row's line selected, and whether the newline after them is.
    readonly record struct Selected(int Start, int End, bool Newline);

    /// <summary>
    /// A piece of a wrapped line, on a line down of its own: its characters from
    /// <paramref name="Start"/> to before <paramref name="End"/>, the first starting in
    /// <paramref name="Column"/> of the line, which its tabs are reckoned from.
    /// </summary>
    internal readonly record struct Piece(int Start, int End, int Column);

    // What the rows are wrapped for: the rows, which side by side, the control's size, how wide
    // each side's text is in it, and the code font's character and row.
    readonly record struct WrapKey(List<DiffRow> Rows, bool Split, Size Size, int Left, int Right, int CharWidth, int RowHeight);

    // The part of a line measured, and where across its first column is drawn: Piece for a piece
    // of a wrapped line, whose characters alone are on its line down.
    readonly record struct Placement(LinePart Part, int Left, bool Piece);

    /// <summary>
    /// A match of what the find bar finds: the row it is on, the side, side by side, and where in
    /// its line it starts and ends. A line both sides have is matched once, on the left, and
    /// shows on both.
    /// </summary>
    internal readonly record struct DiffMatch(int Row, bool Right, int Start, int End);

    /// <summary>
    /// The matches found changed, or the one gone to did, for the find bar to say.
    /// </summary>
    public event Action? MatchesChanged;

    /// <summary>
    /// The lines picked to commit changed, by a click or drag here.
    /// </summary>
    public event Action<LinePicks>? PicksChanged;

    /// <summary>
    /// Discard line or Discard hunk chosen from the menu: the lines, by their
    /// <see cref="DiffLine.Index"/> in the diff git wrote, and what they are, for the question
    /// asked first, 3 changed lines say.
    /// </summary>
    public event Action<IReadOnlyList<int>, string>? DiscardRequested;

    /// <summary>
    /// Whether the menu offers to discard lines: for an uncommitted change whose lines can be
    /// taken out of the file on disk.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal bool Discardable { get; set; }

    public DiffCanvas()
    {
        SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        TabStop = true;
        AccessibleName = "Diff";
        AccessibleRole = AccessibleRole.Table;
        BackColor = DiffStyle.Background;
        codeFont = ExplorerStyle.CodeFont(Font);
        Measure();
        vertical.Visible = false;
        horizontal.Visible = false;
        vertical.Moved += Invalidate;
        horizontal.Moved += Invalidate;
        scrollTimer.Tick += (_, _) => ScrollWhileSelecting();
        Controls.Add(vertical);
        Controls.Add(horizontal);
    }

    void Measure()
    {
        rowHeight = codeFont.Height + LogicalToDeviceUnits(rowPadding);
        charWidth = Math.Max(1, TextRenderer.MeasureText(new('0', 20), codeFont, Size.Empty, TextFormatFlags.NoPadding).Width / 20);
        var printable = string.Concat(Enumerable.Range(0x20, 0x7F - 0x20).Select(_ => (char) _));
        asciiMonospaced = TextRenderer.MeasureText(printable, codeFont, Size.Empty, flags).Width == printable.Length * charWidth;
    }

    protected override void OnFontChanged(EventArgs args)
    {
        base.OnFontChanged(args);
        codeFont.Dispose();
        codeFont = ExplorerStyle.CodeFont(Font);
        Measure();
        elementWidths.Clear();
        widestDrawn = -1;
        wrappedFor = null;
        Arrange();
    }

    /// <summary>
    /// The rows drawn. For tests.
    /// </summary>
    internal IReadOnlyList<DiffRow> Rows => rows;

    /// <summary>
    /// The hunks drawn, as expanded. For tests.
    /// </summary>
    internal IReadOnlyList<DiffHunk> Hunks => hunks;

    internal LinePicks? Picks => picks;

    /// <summary>
    /// The colours of the code shown. For tests.
    /// </summary>
    internal DiffSyntax? Syntax => syntax;

    /// <summary>
    /// Whether lines are being picked by dragging down their numbers, the drag not yet let go.
    /// </summary>
    internal bool Dragging => dragging;

    /// <summary>
    /// How many characters of lines have been measured or drawn, for tests to see that a long
    /// line isn't, all of it.
    /// </summary>
    internal long CharactersMeasured { get; private set; }

    /// <summary>
    /// How wide a character of the code font is, for tests to wrap lines in so many.
    /// </summary>
    internal int CharWidth => charWidth;

    /// <summary>
    /// How wide a line's number can be drawn in the gutter, the room either side of it taken
    /// off, for tests to see that the largest shown fits.
    /// </summary>
    internal int NumberRoom => Current.NumberWidth - LogicalToDeviceUnits(numberPadding) * 2;

    /// <summary>
    /// How far the text is scrolled sideways, in pixels.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int ScrolledAcross
    {
        get => horizontal.Value;
        set => ScrollSideways(value - horizontal.Value);
    }

    /// <summary>
    /// The first row showing: wrapped, the row of the line down at the top, which may be part way
    /// through it. Set, that row's first line down goes to the top.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    internal int TopRow
    {
        get => RowOfLine(vertical.Value);
        set => vertical.Go(FirstLineOf(value));
    }

    // How far down it is scrolled, in lines down: wrapped, every line a row's line wraps onto
    // counts; otherwise each row is one.
    int ScrolledDown
    {
        get => vertical.Value;
        set => vertical.Go(value);
    }

    int MaxTop => Math.Max(0, TotalLines - VisibleLines);

    int VisibleLines => Math.Max(1, TextHeight / Math.Max(1, rowHeight));

    // Whether the rows are wrapped, to the room the lines have now: wrapped as soon as there is
    // room, once Wrap is on.
    bool Wrapped => firstLines != null;

    // How many lines down the rows take.
    int TotalLines => firstLines?[^1] ?? rows.Count;

    // The line down a row starts on: past the last row, how many lines down there are.
    int FirstLineOf(int row)
    {
        if (firstLines == null)
        {
            return row;
        }

        return firstLines[Math.Clamp(row, 0, rows.Count)];
    }

    // How many lines down a row takes: the most of its sides', wrapped.
    int LinesOf(int row)
    {
        if (firstLines == null ||
            row < 0 ||
            row >= rows.Count)
        {
            return 1;
        }

        return firstLines[row + 1] - firstLines[row];
    }

    // The row a line down is of, by halves, as there can be many: the last row starting at or
    // before it.
    int RowOfLine(int line)
    {
        if (firstLines == null)
        {
            return line;
        }

        var low = 0;
        var high = Math.Max(0, rows.Count - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (firstLines[middle] <= line)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    // The pieces a row's line on a side is wrapped into: null for one that fits, a hunk's heading,
    // or not wrapped.
    Piece[]? PiecesOn(int index, bool right)
    {
        if (firstLines == null)
        {
            return null;
        }

        if (split && right)
        {
            return rightPieces[index];
        }

        return leftPieces[index];
    }

    // Which of the pieces a row's line on a side is wrapped into a character of it is on, by
    // halves: the last starting at or before it. 0 for a line not wrapped.
    int PieceAt(int index, bool right, int character)
    {
        if (PiecesOn(index, right) is not { } pieces)
        {
            return 0;
        }

        var low = 0;
        var high = pieces.Length - 1;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (pieces[middle].Start <= character)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    /// <summary>
    /// The pieces a row's line on a side is wrapped into, one for a line that fits. For tests.
    /// </summary>
    internal IReadOnlyList<Piece> PiecesOf(int index, bool right)
    {
        if (PiecesOn(index, right) is { } pieces)
        {
            return pieces;
        }

        var length = LineAt(index, right)?.Content.Length ?? 0;
        return [new(0, length, 0)];
    }

    int TextHeight
    {
        get
        {
            var height = ClientSize.Height;
            if (horizontal.Visible)
            {
                height -= horizontal.Height;
            }

            return height;
        }
    }

    int TextWidth
    {
        get
        {
            var width = ClientSize.Width;
            if (vertical.Visible)
            {
                width -= vertical.Width;
            }

            return Math.Max(1, width);
        }
    }

    /// <summary>
    /// Lets go of the diff shown, and of all laid out of it, rows, colours and what was found
    /// in it, for nothing to show, as when it was made.
    /// </summary>
    public void Clear()
    {
        diff = null;
        syntax = null;
        newLines = null;
        hunks = [];
        unexpanded = [];
        rows = [];
        widest = 0;
        widestDrawn = -1;
        numberDigits = 3;
        picks = null;
        pickHint = null;
        dragBase = null;
        dragging = false;
        firstLines = null;
        leftPieces = [];
        rightPieces = [];
        wrappedFor = null;
        matches = [];
        currentMatch = -1;
        hoverRow = -1;
        anchor = null;
        active = default;
        selecting = false;
        Arrange();
        Invalidate();
        MatchesChanged?.Invoke();
    }

    /// <summary>
    /// Shows the diff <paramref name="layout"/> laid out, the arrows that show more of the file
    /// only given the file's lines, and lines to pick only given <paramref name="linePicks"/>.
    /// <paramref name="hint"/>, when there is one, is said when the numbers are clicked instead:
    /// why lines can't be picked. With <paramref name="keepPlace"/>, for the same file read
    /// again, the diff stays as it was, expanded, scrolled and selected, when it is the same
    /// diff; when the file changed, what was expanded still is where it can be, and the same line
    /// is at the top.
    /// </summary>
    public void Show(DiffLayout layout, bool sideBySide, LinePicks? linePicks, string? hint, bool keepPlace)
    {
        var shown = layout.Diff;
        var lines = layout.Lines;

        // The same diff, of the same file as it was, read again, as it is whenever anything in the
        // repository changes, mostly another file: nothing changes but what is picked, and how
        // it shows. The file's lines too, which an expansion shows.
        if (keepPlace &&
            diff != null &&
            diff.Patch == shown.Patch &&
            SameLines(newLines, lines))
        {
            pickHint = hint;
            if (!dragging)
            {
                picks = linePicks;
            }

            Split = sideBySide;

            // Lines to pick, or none, take the strip beside the numbers, or give it back.
            Arrange();
            Invalidate();
            return;
        }

        var top = TopRow;
        var left = horizontal.Value;
        TopLine? topLine = null;
        if (keepPlace)
        {
            topLine = LineAtTop();
        }

        var shownBefore = hunks;
        var expandedBefore = IsExpanded;
        diff = shown;
        syntax = layout.Syntax;
        newLines = lines;
        split = sideBySide;
        picks = linePicks;
        pickHint = hint;
        unexpanded = layout.Hunks;
        hunks = layout.Hunks;

        // Sized for the largest number that can show, rather than the largest the diff's hunks
        // show: given the file's lines, the hunks as laid out have one below the last to show
        // the rest of the file, which ends at its last line. Sized from the diff's hunks, a
        // change at line 10 of a file of 12,000 left room for 3 digits, and expanded, the
        // numbers of 5 were cut off at the left.
        numberDigits = Math.Max(3, TextDiff.MaxLineNumberOf(layout.Hunks).ToString(CultureInfo.InvariantCulture).Length);
        if (keepPlace &&
            expandedBefore &&
            lines != null)
        {
            hunks = DiffExpansion.ExpandAsShown(layout.Hunks, shownBefore, lines);
        }

        dragging = false;

        // The rows as laid out, unless expanded as it was, or since shown the other way, when
        // they are made again here, of a file small enough to expand.
        if (ReferenceEquals(hunks, layout.Hunks) &&
            layout.Split == split)
        {
            UseRows(layout.Rows, layout.Widest);
        }
        else
        {
            BuildRows();
        }

        if (keepPlace)
        {
            TopRow = TopFor(topLine) ?? top;
            horizontal.Go(left);
            return;
        }

        vertical.Go(0);
        horizontal.Go(0);
    }

    static bool SameLines(IReadOnlyList<string>? first, IReadOnlyList<string>? second)
    {
        if (first == null ||
            second == null)
        {
            return first == second;
        }

        return first.SequenceEqual(second, StringComparer.Ordinal);
    }

    /// <summary>
    /// A line at or near the top, by its number, for it to be at the top again once the file,
    /// changed, is read again, though the rows above it changed: its number in the last commit,
    /// which saving the file doesn't move, or, in a file all added, in the file; and how many rows
    /// down from the top it is.
    /// </summary>
    readonly record struct TopLine(int Number, bool Old, int Below);

    static int? NumberOf(DiffRow row, bool old)
    {
        if (old)
        {
            return row.Before?.OldNumber;
        }

        return row.After?.NewNumber;
    }

    // The first row with a number from the top down, or, with none below, up.
    TopLine? LineAtTop()
    {
        var top = TopRow;
        foreach (var old in (bool[]) [true, false])
        {
            for (var index = top; index < rows.Count; index++)
            {
                if (NumberOf(rows[index], old) is { } number)
                {
                    return new(number, old, index - top);
                }
            }

            for (var index = Math.Min(top, rows.Count) - 1; index >= 0; index--)
            {
                if (NumberOf(rows[index], old) is { } number)
                {
                    return new(number, old, index - top);
                }
            }
        }

        return null;
    }

    // The line the top row shows, for it to be at the top again once the same diff's rows are
    // laid out another way, side by side or expanded: the row's own, on the old side where it
    // has both, or, at a hunk's heading, the first below it, or, with none below, above. Not the
    // first with a number in the last commit, as LineAtTop has it for a file that changed: from
    // an added line that is rows down, and as many rows down no longer once the rows between
    // are side by side, or the lines between two hunks show.
    TopLine? LineOfTopRow()
    {
        var top = TopRow;
        for (var index = top; index < rows.Count; index++)
        {
            if (TopLineOf(rows[index], index - top) is { } line)
            {
                return line;
            }
        }

        for (var index = Math.Min(top, rows.Count) - 1; index >= 0; index--)
        {
            if (TopLineOf(rows[index], index - top) is { } line)
            {
                return line;
            }
        }

        return null;
    }

    // A row's line, that many rows down from the top: none for a hunk's heading.
    static TopLine? TopLineOf(DiffRow row, int below)
    {
        if (row.Before?.OldNumber is { } old)
        {
            return new(old, true, below);
        }

        if (row.After?.NewNumber is { } added)
        {
            return new(added, false, below);
        }

        return null;
    }

    // The top row that puts the line where it was: the first row of it, or, no longer shown, of
    // the line after it; past the last, the end.
    int? TopFor(TopLine? topLine)
    {
        if (topLine is not { } line)
        {
            return null;
        }

        for (var index = 0; index < rows.Count; index++)
        {
            if (NumberOf(rows[index], line.Old) >= line.Number)
            {
                return index - line.Below;
            }
        }

        return rows.Count;
    }

    /// <summary>
    /// The old file beside the new, or one above the other, keeping the place: the line at the
    /// top, which is on another row where lines were deleted and added above it, each on a row
    /// of its own one above the other, and side by side a deleted one beside an added.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Split
    {
        get => split;
        set
        {
            if (split == value)
            {
                return;
            }

            var top = TopRow;
            var topLine = LineOfTopRow();
            split = value;
            UseRows(DiffRows.Build(hunks, split), widest);
            TopRow = TopFor(topLine) ?? top;
        }
    }

    /// <summary>
    /// Whether long lines wrap, onto as many lines down as they take, rather than scrolling
    /// sideways, keeping the row at the top.
    /// </summary>
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Wrap
    {
        get => wrap;
        set
        {
            if (wrap == value)
            {
                return;
            }

            var top = TopRow;
            wrap = value;
            Unwrap();
            Arrange();
            TopRow = top;
            Invalidate();
        }
    }

    // Each row a line down, until wrapped again, as the rows, or the room they have, changed.
    void Unwrap()
    {
        firstLines = null;
        leftPieces = [];
        rightPieces = [];
        wrappedFor = null;
    }

    /// <summary>
    /// Shows the lines picked as picked elsewhere: the file's tick in the Changes pane clicked.
    /// </summary>
    public void SetPicks(LinePicks? linePicks)
    {
        if (dragging)
        {
            return;
        }

        picks = linePicks;
        Invalidate();
    }

    // The rows made again, of the hunks as expanded.
    void BuildRows() =>
        UseRows(DiffRows.Build(hunks, split), DiffRows.Widest(hunks));

    // The rows shown, which the selection was a place in, and the matches found. The match gone
    // to is still, where it still shows, the same line's.
    void UseRows(List<DiffRow> shownRows, int widestLine)
    {
        anchor = null;
        StopSelecting();
        DiffLine? currentLine = null;
        var currentStart = 0;
        if (currentMatch >= 0)
        {
            var current = matches[currentMatch];
            currentLine = LineOf(current);
            currentStart = current.Start;
        }

        rows = shownRows;
        widest = widestLine;
        widestDrawn = -1;
        Unwrap();
        if (finding.Length > 0)
        {
            FindMatches();
            currentMatch = matches.FindIndex(_ => _.Start == currentStart && ReferenceEquals(LineOf(_), currentLine));
            MatchesChanged?.Invoke();
        }

        Arrange();
        Invalidate();
    }

    /// <summary>
    /// The matches of what the find bar finds in the rows shown, in order. For tests and the bar.
    /// </summary>
    internal IReadOnlyList<DiffMatch> Matches => matches;

    /// <summary>
    /// Which of <see cref="Matches"/> the find bar went to, -1 for none.
    /// </summary>
    internal int CurrentMatch => currentMatch;

    /// <summary>
    /// Finds <paramref name="text"/> in the rows shown, as they are expanded, not in the lines
    /// of the file between hunks, matching case or not, marking every match, and goes to the
    /// first at or after the one gone to before, or else the top row, as a browser's find does
    /// while what to find is typed. Nothing, for no text.
    /// </summary>
    internal void Find(string text, bool matchCase)
    {
        var from = new DiffMatch(TopRow, false, 0, 0);
        if (currentMatch >= 0)
        {
            from = matches[currentMatch];
        }

        finding = text;
        findMatchCase = matchCase;
        FindMatches();
        currentMatch = -1;
        if (matches.Count > 0)
        {
            currentMatch = FirstMatchFrom(from);
            ScrollToMatch(matches[currentMatch]);
        }

        Invalidate();
        MatchesChanged?.Invoke();
    }

    /// <summary>
    /// The find bar closed: nothing is marked.
    /// </summary>
    internal void StopFinding()
    {
        finding = "";
        matches = [];
        currentMatch = -1;
        Invalidate();
        MatchesChanged?.Invoke();
    }

    /// <summary>
    /// Goes to the next match, or, not <paramref name="forward"/>, the one before, round from the
    /// last to the first, and scrolls it into view, down and sideways. With none gone to yet,
    /// the first at or after the top row, or the last before it.
    /// </summary>
    internal void FindNext(bool forward)
    {
        if (matches.Count == 0)
        {
            return;
        }

        if (currentMatch >= 0)
        {
            currentMatch = (currentMatch + (forward ? 1 : -1) + matches.Count) % matches.Count;
        }
        else
        {
            currentMatch = FirstMatchFrom(new(TopRow, false, 0, 0));
            if (!forward)
            {
                currentMatch = (currentMatch - 1 + matches.Count) % matches.Count;
            }
        }

        ScrollToMatch(matches[currentMatch]);
        Invalidate();
        MatchesChanged?.Invoke();
    }

    // Every match in the rows shown, in order, those of a row's left side before its right's;
    // none overlapping. Of a line both sides have, side by side, the left's alone.
    void FindMatches()
    {
        matches = [];
        if (finding.Length == 0)
        {
            return;
        }

        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            if (row.Kind == DiffRowKind.Hunk)
            {
                continue;
            }

            if (!split)
            {
                AddMatches(index, false, row.After ?? row.Before!);
                continue;
            }

            if (row.Before != null)
            {
                AddMatches(index, false, row.Before);
            }

            if (row.After != null &&
                !ReferenceEquals(row.After, row.Before))
            {
                AddMatches(index, true, row.After);
            }
        }
    }

    void AddMatches(int index, bool right, DiffLine line)
    {
        var comparison = StringComparison.OrdinalIgnoreCase;
        if (findMatchCase)
        {
            comparison = StringComparison.Ordinal;
        }

        var content = line.ContentSpan;
        var at = 0;
        while (at < content.Length)
        {
            var found = content[at..].IndexOf(finding, comparison);
            if (found < 0)
            {
                return;
            }

            var start = at + found;
            matches.Add(new(index, right, start, start + finding.Length));
            at = start + finding.Length;
        }
    }

    // The line a match is in, however the rows are shown, as they were made: one above the other
    // a row has one line, or the same on both sides; side by side, the left's unless the match
    // is on the right.
    DiffLine? LineOf(DiffMatch match)
    {
        var row = rows[match.Row];
        if (match.Right)
        {
            return row.After;
        }

        return row.Before ?? row.After;
    }

    // The first match at or after a place, round to the first of all past the last.
    int FirstMatchFrom(DiffMatch from)
    {
        var index = matches.FindIndex(_ => Order(_, from) >= 0);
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

    // The matches on a side of a row, by halves to the row's first, as there can be many: those
    // of its line, a line both sides have showing the left's on the right too.
    IEnumerable<DiffMatch> MatchesOn(int index, bool right, DiffLine line)
    {
        var low = 0;
        var high = matches.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (matches[middle].Row < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        for (var at = low; at < matches.Count && matches[at].Row == index; at++)
        {
            var match = matches[at];
            if (match.Right == right ||
                ReferenceEquals(LineAt(index, match.Right), line))
            {
                yield return match;
            }
        }
    }

    // A match scrolled into view: its row, or, wrapped, the line down its start is on, a third of
    // the way down unless it shows already, and its characters, sideways, a third of the way
    // across the side unless they show already, or back to the start where they show from there.
    // A long line has only the part of it around what shows measured, which moves as it scrolls,
    // so where the match is is found again once scrolled, and scrolled again should it not show
    // yet.
    void ScrollToMatch(DiffMatch match)
    {
        var down = FirstLineOf(match.Row) + PieceAt(match.Row, match.Right, match.Start);
        if (down < ScrolledDown ||
            down >= ScrolledDown + VisibleLines)
        {
            ScrolledDown = down - VisibleLines / 3;
        }

        if (!horizontal.Visible ||
            LineOf(match) is not { } line)
        {
            return;
        }

        var content = line.Content;
        var (sideLeft, sideRight) = SideText(match.Right);
        sideRight = Math.Min(sideRight, TextWidth);
        var margin = charWidth * 2;
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var part = PartOn(content, match.Right);
            var origin = CharactersLeft(match.Right);
            var left = origin + Across(content, part, match.Start, null);
            var right = origin + Across(content, part, match.End, null);
            if (left >= sideLeft + margin &&
                right <= sideRight - margin)
            {
                return;
            }

            if (right + horizontal.Value <= sideRight - margin)
            {
                ScrollSideways(-horizontal.Value);
                continue;
            }

            ScrollSideways(left - (sideLeft + (sideRight - sideLeft) / 3));
        }
    }

    /// <summary>
    /// The part of a line measured and drawn: all of it, but for a long line, only its characters
    /// from <paramref name="First"/> to before <paramref name="Last"/>, around what shows as it
    /// is scrolled. <paramref name="Text"/> is them with their tabs as the spaces they take,
    /// starting in <paramref name="Column"/> of the line, and <paramref name="Offsets"/> where
    /// in it each starts, and the last ends.
    /// </summary>
    readonly record struct LinePart(int First, int Last, int Column, string Text, int[] Offsets)
    {
        // The column after the part.
        public int EndColumn => Column + Text.Length;
    }

    // The part of a line to measure and draw, its text shown in a width. A long line's starts at
    // a multiple of measuredBlock columns at or before the first showing, so it stays put while
    // the line scrolls a little, and goes on measuredBlock columns past the last.
    LinePart PartOf(string content, int width)
    {
        if (content.Length <= longLine)
        {
            return PartBetween(content, 0, content.Length, 0);
        }

        var from = Math.Max(0, (horizontal.Value - LogicalToDeviceUnits(textInset)) / charWidth - 2);
        var to = from + width / charWidth + 2 + measuredBlock;
        var (first, column) = CharacterAtColumn(content, from - from % measuredBlock, 0, 0);
        var (last, _) = CharacterAtColumn(content, to, first, column);
        return PartBetween(content, first, last, column);
    }

    // A line's characters from first to before last, the first starting in column, its tabs
    // as the spaces they take from there.
    static LinePart PartBetween(string content, int first, int last, int column)
    {
        var offsets = new int[last - first + 1];
        var characters = content.AsSpan(first, last - first);
        if (!characters.Contains('\t'))
        {
            for (var index = 0; index < offsets.Length; index++)
            {
                offsets[index] = index;
            }

            return new(first, last, column, content.Substring(first, last - first), offsets);
        }

        var builder = new StringBuilder(characters.Length + 8);
        for (var index = 0; index < characters.Length; index++)
        {
            offsets[index] = builder.Length;
            var character = characters[index];
            if (character == '\t')
            {
                builder.Append(' ', 4 - (column + builder.Length) % 4);
                continue;
            }

            builder.Append(character);
        }

        offsets[characters.Length] = builder.Length;
        return new(first, last, column, builder.ToString(), offsets);
    }

    // The last character of a line starting at or before a column, and the column it starts in,
    // counted from a character known to start in another: the line's length past its end.
    static (int Index, int Column) CharacterAtColumn(string content, int column, int fromIndex, int fromColumn)
    {
        // Without tabs, a column a character.
        if (!content.AsSpan(fromIndex).Contains('\t'))
        {
            var reach = Math.Clamp(column - fromColumn, 0, content.Length - fromIndex);
            return (fromIndex + reach, fromColumn + reach);
        }

        var index = fromIndex;
        var at = fromColumn;
        while (index < content.Length)
        {
            var next = at + 1;
            if (content[index] == '\t')
            {
                next = at + 4 - at % 4;
            }

            if (next > column)
            {
                break;
            }

            at = next;
            index++;
        }

        return (index, at);
    }

    // How far across a character of a line starts, from where the line's characters do: in the
    // part measured, as measured; before it or after it, a character's width a column, as the
    // scrollbar's reach is.
    int Across(string content, LinePart part, int character, Graphics? graphics)
    {
        if (character < part.First)
        {
            return DiffRows.Columns(content.AsSpan(0, character)) * charWidth;
        }

        var start = part.Column * charWidth;
        if (character <= part.Last)
        {
            return start + Measured(graphics, part.Text.AsSpan(0, part.Offsets[character - part.First]));
        }

        var end = start + Measured(graphics, part.Text);
        var column = DiffRows.Columns(content.AsSpan(part.Last, character - part.Last), part.EndColumn);
        return end + (column - part.EndColumn) * charWidth;
    }

    protected override void OnLayout(LayoutEventArgs args)
    {
        base.OnLayout(args);
        Arrange();
    }

    // The scrollbars: down the right while the rows run past the bottom, along the bottom while
    // the widest line runs past the side.
    void Arrange()
    {
        if (ClientSize.Width <= 0 ||
            ClientSize.Height <= 0)
        {
            return;
        }

        if (wrap)
        {
            ArrangeWrapped();
            return;
        }

        var barWidth = vertical.Width;
        var barHeight = horizontal.Height;
        var needsVertical = rows.Count * rowHeight > ClientSize.Height;
        var room = TextRoom(ClientSize.Width - (needsVertical ? barWidth : 0));
        var content = ContentWidth();
        var needsHorizontal = content > room;
        if (needsHorizontal &&
            !needsVertical &&
            rows.Count * rowHeight > ClientSize.Height - barHeight)
        {
            needsVertical = true;
            room = TextRoom(ClientSize.Width - barWidth);
            needsHorizontal = content > room;
        }

        vertical.Visible = needsVertical;
        horizontal.Visible = needsHorizontal;
        var width = ClientSize.Width - (needsVertical ? barWidth : 0);
        var height = ClientSize.Height - (needsHorizontal ? barHeight : 0);
        vertical.SetBounds(ClientSize.Width - barWidth, 0, barWidth, height);
        horizontal.SetBounds(0, ClientSize.Height - barHeight, width, barHeight);

        var visibleRows = Math.Max(1, height / Math.Max(1, rowHeight));
        vertical.Fit(rows.Count, visibleRows);
        horizontal.SmallChange = Math.Max(1, charWidth * sidewaysStep);
        horizontal.Fit(content + 1, Math.Max(1, room));
        if (!needsHorizontal)
        {
            horizontal.Go(0);
        }
    }

    // Wrapped, the rows are wrapped to the room the lines have, beside the scrollbar down the
    // right should they run past the bottom without it, and nothing runs past the side, so none
    // goes along the bottom. Wrapped again, the row at the top stays there, as far down into it as
    // it still goes; nothing changed, they aren't.
    void ArrangeWrapped()
    {
        var barWidth = vertical.Width;
        var whole = ColumnsFor(ClientSize.Width);
        var key = new WrapKey(rows, split, ClientSize, whole.TextRight - whole.TextLeft, whole.RightTextRight - whole.RightTextLeft, charWidth, rowHeight);
        int? top = null;
        var into = 0;
        if (key != wrappedFor)
        {
            if (Wrapped)
            {
                top = TopRow;
                into = vertical.Value - FirstLineOf(top.Value);
            }

            WrapRows(ClientSize.Width);
            wrapsPastBottom = TotalLines * rowHeight > ClientSize.Height;
            if (wrapsPastBottom)
            {
                WrapRows(ClientSize.Width - barWidth);
            }

            wrappedFor = key;
        }

        vertical.Visible = wrapsPastBottom;
        horizontal.Visible = false;
        vertical.SetBounds(ClientSize.Width - barWidth, 0, barWidth, ClientSize.Height);
        horizontal.SetBounds(0, ClientSize.Height - horizontal.Height, ClientSize.Width, horizontal.Height);
        vertical.Fit(TotalLines, Math.Max(1, ClientSize.Height / Math.Max(1, rowHeight)));
        horizontal.Go(0);
        if (top is { } row)
        {
            vertical.Go(FirstLineOf(row) + Math.Clamp(into, 0, LinesOf(row) - 1));
        }
    }

    // Each row's line wrapped to the room for its side's text in a width of the control, and the
    // line down each row starts on: a row takes as many as the longer of its sides does, and a
    // hunk's heading one.
    void WrapRows(int width)
    {
        var columns = ColumnsFor(width);
        var leftRoom = WrapRoom(columns.TextRight - columns.TextLeft);
        var rightRoom = WrapRoom(columns.RightTextRight - columns.RightTextLeft);
        var left = new Piece[]?[rows.Count];
        Piece[]?[] right = [];
        if (split)
        {
            right = new Piece[]?[rows.Count];
        }

        var starts = new int[rows.Count + 1];
        var line = 0;
        for (var index = 0; index < rows.Count; index++)
        {
            starts[index] = line;
            var row = rows[index];
            if (row.Kind == DiffRowKind.Hunk)
            {
                line++;
                continue;
            }

            if (!split)
            {
                left[index] = Wrapping((row.After ?? row.Before)!.Content, leftRoom);
                line += left[index]?.Length ?? 1;
                continue;
            }

            if (row.Before is { } before)
            {
                left[index] = Wrapping(before.Content, leftRoom);
            }

            // A line both sides have, wrapped once where they are as wide.
            if (row.After is { } after)
            {
                if (ReferenceEquals(after, row.Before) &&
                    leftRoom == rightRoom)
                {
                    right[index] = left[index];
                }
                else
                {
                    right[index] = Wrapping(after.Content, rightRoom);
                }
            }

            line += Math.Max(left[index]?.Length ?? 1, right[index]?.Length ?? 1);
        }

        starts[rows.Count] = line;
        firstLines = starts;
        leftPieces = left;
        rightPieces = right;
    }

    // How wide a side's characters go, wrapped: its text but the room either side, and the +, -
    // or space with the gap after it.
    int WrapRoom(int sideWidth) =>
        Math.Max(charWidth, sideWidth - LogicalToDeviceUnits(textInset) * 2 - charWidth * 2);

    /// <summary>
    /// The pieces a line wraps into, in a room so many pixels wide: on each line down as many of
    /// its characters as fit, broken after the last space or tab there is to break after, or
    /// else where the room ends, never through what draws as one character. Spaces and tabs past
    /// the end stay at its end, unseen, rather than taking the word before them down. Null for
    /// a line that fits. A tab goes to the next multiple of four columns, of the line, not the
    /// piece, as it is drawn.
    /// </summary>
    internal Piece[]? Wrapping(string content, int room)
    {
        // Printable ASCII and tabs in a monospaced font, as code mostly is, are a character's
        // width a column: such a line that fits isn't gone through.
        var plain = asciiMonospaced &&
                    !content.AsSpan().ContainsAnyExcept(plainCharacters);
        if (plain &&
            DiffRows.Columns(content) * charWidth <= room)
        {
            return null;
        }

        List<Piece>? pieces = null;
        var start = 0;
        var startColumn = 0;
        var width = 0;
        var column = 0;

        // Just after the last space or tab of the piece, and how wide the piece is up to there.
        var breakAt = -1;
        var breakColumn = 0;
        var breakWidth = 0;
        var index = 0;
        while (index < content.Length)
        {
            var character = content[index];
            var length = 1;
            var columns = 1;
            int advance;
            if (character == '\t')
            {
                columns = 4 - column % 4;
                advance = columns * SpaceWidth();
            }
            else if (asciiMonospaced &&
                     character is >= ' ' and <= '~')
            {
                advance = charWidth;
            }
            else
            {
                length = StringInfo.GetNextTextElementLength(content.AsSpan(index));
                columns = length;
                advance = ElementWidth(content.AsSpan(index, length));
            }

            var space = character is ' ' or '\t';
            if (!space &&
                index > start &&
                width + advance > room)
            {
                pieces ??= [];
                if (breakAt > start)
                {
                    pieces.Add(new(start, breakAt, startColumn));
                    start = breakAt;
                    startColumn = breakColumn;
                    width -= breakWidth;
                }
                else
                {
                    pieces.Add(new(start, index, startColumn));
                    start = index;
                    startColumn = column;
                    width = 0;
                }

                // What is left of the word is tried again on the next line down.
                breakAt = -1;
                continue;
            }

            width += advance;
            column += columns;
            index += length;
            if (space)
            {
                breakAt = index;
                breakColumn = column;
                breakWidth = width;
            }
        }

        if (pieces == null)
        {
            return null;
        }

        pieces.Add(new(start, content.Length, startColumn));
        return [.. pieces];
    }

    int SpaceWidth()
    {
        if (asciiMonospaced)
        {
            return charWidth;
        }

        return ElementWidth(" ");
    }

    // How wide what draws as one character is, measured once.
    int ElementWidth(CharSpan element)
    {
        var lookup = elementWidths.GetAlternateLookup<CharSpan>();
        if (lookup.TryGetValue(element, out var known))
        {
            return known;
        }

        var width = Measured(null, element);
        lookup[element] = width;
        return width;
    }

    // How wide the widest line is drawn, its +, - or space and the room either side included.
    int ContentWidth() =>
        LogicalToDeviceUnits(textInset) * 2 + WidestDrawn() + 2 * charWidth;

    // How wide the widest line is drawn: a character's width a column, as printable ASCII is in
    // a monospaced font, but for a line with other characters, CJK twice as wide or so, or in a
    // font that isn't monospaced, as wide as it is measured, as it is drawn. Counted a column a
    // character, a line of CJK ran on past where it could be scrolled to. A line longer than
    // longLine is placed a column a character, but for the part of it showing, so is as wide as
    // its columns.
    int WidestDrawn()
    {
        if (widestDrawn >= 0)
        {
            return widestDrawn;
        }

        var drawn = widest * charWidth;
        foreach (var hunk in hunks)
        {
            foreach (var line in hunk.Lines)
            {
                var content = line.ContentSpan;
                if (content.Length > longLine)
                {
                    continue;
                }

                if (asciiMonospaced &&
                    !content.ContainsAnyExcept(plainCharacters))
                {
                    continue;
                }

                drawn = Math.Max(drawn, DrawnWidth(content));
            }
        }

        widestDrawn = drawn;
        return drawn;
    }

    // How wide a line is drawn, as Wrapping goes through it: printable ASCII in a monospaced
    // font a character's width each, a tab to the next multiple of four columns, and anything
    // else as wide as what draws as one character is measured.
    int DrawnWidth(CharSpan content)
    {
        var width = 0;
        var column = 0;
        var index = 0;
        while (index < content.Length)
        {
            var character = content[index];
            if (character == '\t')
            {
                var columns = 4 - column % 4;
                width += columns * SpaceWidth();
                column += columns;
                index++;
                continue;
            }

            if (asciiMonospaced &&
                character is >= ' ' and <= '~')
            {
                width += charWidth;
                column++;
                index++;
                continue;
            }

            var length = StringInfo.GetNextTextElementLength(content[index..]);
            width += ElementWidth(content.Slice(index, length));
            column += length;
            index += length;
        }

        return width;
    }

    // How wide the text is shown in a width of the control: one side's, side by side.
    int TextRoom(int width)
    {
        var columns = ColumnsFor(width);
        return Math.Max(1, columns.TextRight - columns.TextLeft);
    }

    /// <summary>
    /// Where each part of a row is across: one above the other, the old number, the new, the
    /// strip that picks a run, then the text; side by side, the old number and text, the strip,
    /// then the new number and text.
    /// </summary>
    readonly record struct Columns(
        int NumberWidth,
        int HandleLeft,
        int TextLeft,
        int TextRight,
        int RightNumberLeft,
        int RightTextLeft,
        int RightTextRight);

    Columns ColumnsFor(int width)
    {
        var numberWidth = numberDigits * charWidth + LogicalToDeviceUnits(numberPadding) * 2;
        var handle = 0;
        if (picks != null)
        {
            handle = LogicalToDeviceUnits(handleWidth);
        }

        if (!split)
        {
            var handleLeft = numberWidth * 2;
            return new(numberWidth, handleLeft, handleLeft + handle, width, 0, 0, 0);
        }

        var half = Math.Max(numberWidth + 1, (width - handle) / 2);
        var rightNumber = half + handle;
        return new(numberWidth, half, numberWidth, half, rightNumber, rightNumber + numberWidth, width);
    }

    Columns Current => ColumnsFor(TextWidth);

    protected override void OnPaint(PaintEventArgs args) =>
        Draw(args.Graphics, args.ClipRectangle);

    /// <summary>
    /// Draws what of the diff is in <paramref name="clip"/>, the part of the control to be drawn
    /// again, which is as far as <paramref name="graphics"/> draws: the rows any of it is in,
    /// rather than every row showing. For the painting, and for tests.
    /// </summary>
    internal void Draw(Graphics graphics, Rectangle clip)
    {
        using (var background = PaintWith.Brush(DiffStyle.Background))
        {
            graphics.FillRectangle(background, ClientRectangle);
        }

        if (rows.Count == 0)
        {
            return;
        }

        // From the row the line down at the top of what is drawn is of, which, wrapped, can start
        // above it, each as tall as the lines down it takes, to the last any of it is in.
        var columns = Current;
        var width = TextWidth;
        var textHeight = TextHeight;
        var top = vertical.Value;
        var index = RowOfLine(top + Math.Max(0, clip.Top) / rowHeight);
        var y = (FirstLineOf(index) - top) * rowHeight;
        for (; index < rows.Count && y <= textHeight && y < clip.Bottom; index++)
        {
            var height = LinesOf(index) * rowHeight;
            DrawRow(graphics, index, rows[index], new(0, y, width, height), columns);
            y += height;
        }

        if (split)
        {
            using var pen = PaintWith.Pen(DiffStyle.Border);
            var height = Math.Min(textHeight, (TotalLines - top) * rowHeight);
            graphics.DrawLine(pen, columns.HandleLeft - 1, 0, columns.HandleLeft - 1, height);
        }

        // The corner between the two scrollbars.
        if (vertical.Visible &&
            horizontal.Visible)
        {
            using var corner = PaintWith.Brush(ExplorerStyle.ScrollBar(DiffStyle.Background).Track);
            graphics.FillRectangle(corner, vertical.Left, horizontal.Top, vertical.Width, horizontal.Height);
        }
    }

    void DrawRow(Graphics graphics, int index, DiffRow row, Rectangle bounds, Columns columns)
    {
        if (row.Kind == DiffRowKind.Hunk)
        {
            DrawHunk(graphics, index, row, bounds, columns);
            return;
        }

        if (!split)
        {
            var line = row.After ?? row.Before!;
            var changed = row.AfterChanged ?? row.BeforeChanged;
            var gutter = Rectangle.FromLTRB(bounds.Left, bounds.Top, columns.HandleLeft, bounds.Bottom);
            var (background, gutterColour, inner) = Colours(line.Kind);
            DrawGutter(graphics, index, line, gutter, gutterColour, false, row.Before?.OldNumber, row.After?.NewNumber, columns.NumberWidth);
            DrawHandle(graphics, index, line, Rectangle.FromLTRB(columns.HandleLeft, bounds.Top, columns.TextLeft, bounds.Bottom), background);
            DrawText(graphics, index, line, false, changed, Rectangle.FromLTRB(columns.TextLeft, bounds.Top, columns.TextRight, bounds.Bottom), background, inner, SelectedOn(index, false));
            return;
        }

        DrawSide(graphics, index, row.Before, row.BeforeChanged, false, Rectangle.FromLTRB(bounds.Left, bounds.Top, columns.TextRight, bounds.Bottom), columns.NumberWidth);
        var handleLine = row.Before;
        if (handleLine is not {IsChange: true})
        {
            handleLine = row.After;
        }

        var (handleBackground, _, _) = Colours(handleLine?.Kind ?? DiffLineKind.Context);
        if (handleLine != null)
        {
            DrawHandle(graphics, index, handleLine, Rectangle.FromLTRB(columns.HandleLeft, bounds.Top, columns.RightNumberLeft, bounds.Bottom), handleBackground);
        }

        DrawSide(graphics, index, row.After, row.AfterChanged, true, Rectangle.FromLTRB(columns.RightNumberLeft, bounds.Top, columns.RightTextRight, bounds.Bottom), columns.NumberWidth);
    }

    // One side of a row side by side: the line's number and text, or, with no line, the grey of
    // a side with nothing on it.
    void DrawSide(Graphics graphics, int index, DiffLine? line, ChangedRange? changed, bool right, Rectangle bounds, int numberWidth)
    {
        if (line == null)
        {
            using var empty = PaintWith.Brush(DiffStyle.Empty);
            graphics.FillRectangle(empty, bounds);
            return;
        }

        var (background, gutterColour, inner) = Colours(line.Kind);
        var gutter = new Rectangle(bounds.Left, bounds.Top, numberWidth, bounds.Height);
        var number = line.OldNumber;
        if (right)
        {
            number = line.NewNumber;
        }

        DrawGutter(graphics, index, line, gutter, gutterColour, right, number, null, numberWidth);
        DrawText(graphics, index, line, right, changed, Rectangle.FromLTRB(gutter.Right, bounds.Top, bounds.Right, bounds.Bottom), background, inner, SelectedOn(index, right));
    }

    static (Color Background, Color Gutter, Color Inner) Colours(DiffLineKind kind) =>
        kind switch
        {
            DiffLineKind.Add => (DiffStyle.AddBackground, DiffStyle.AddGutter, DiffStyle.AddInner),
            DiffLineKind.Delete => (DiffStyle.DeleteBackground, DiffStyle.DeleteGutter, DiffStyle.DeleteInner),
            _ => (DiffStyle.Background, DiffStyle.Background, DiffStyle.Background)
        };

    // The numbers: blue for a line picked to commit, a shade lighter under the pointer.
    void DrawGutter(Graphics graphics, int index, DiffLine line, Rectangle gutter, Color colour, bool right, int? first, int? second, int numberWidth)
    {
        var text = DiffStyle.LineNumber;
        var pickable = picks != null && line is {IsChange: true, Index: not null};
        var hovered = index == hoverRow &&
                      hoverPart == Part.Gutter &&
                      (!split || hoverRight == right);
        if (pickable &&
            picks!.IsPicked(line.Index!.Value))
        {
            colour = DiffStyle.Picked;
            text = DiffStyle.PickedText;
            if (hovered)
            {
                colour = DiffStyle.PickedHover;
            }
        }
        else if (hovered &&
                 (pickable || (pickHint != null && line.IsChange)))
        {
            colour = line.Kind == DiffLineKind.Add ? DiffStyle.AddHover : DiffStyle.DeleteHover;
        }

        using (var brush = PaintWith.Brush(colour))
        {
            graphics.FillRectangle(brush, gutter);
        }

        // Beside the line's first line down, wrapped.
        var padding = LogicalToDeviceUnits(numberPadding);
        if (split)
        {
            DrawNumber(graphics, first, new(gutter.Left + padding, gutter.Top, numberWidth - padding * 2, rowHeight), text);
            return;
        }

        DrawNumber(graphics, first, new(gutter.Left + padding, gutter.Top, numberWidth - padding * 2, rowHeight), text);
        DrawNumber(graphics, second, new(gutter.Left + numberWidth + padding, gutter.Top, numberWidth - padding * 2, rowHeight), text);
        using var pen = PaintWith.Pen(DiffStyle.Border);
        graphics.DrawLine(pen, gutter.Left + numberWidth - 1, gutter.Top, gutter.Left + numberWidth - 1, gutter.Bottom);
    }

    void DrawNumber(Graphics graphics, int? number, Rectangle bounds, Color colour)
    {
        if (number is not { } value)
        {
            return;
        }

        TextRenderer.DrawText(graphics, value.ToString(CultureInfo.InvariantCulture), codeFont, bounds, colour, flags | TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
    }

    // The strip that picks a run of changes: blue beside a line picked, the run lighter under the
    // pointer. Nothing beside a line both sides have.
    void DrawHandle(Graphics graphics, int index, DiffLine line, Rectangle bounds, Color background)
    {
        if (bounds.Width <= 0)
        {
            return;
        }

        var colour = background;
        if (picks != null &&
            line is {IsChange: true, Index: { } lineIndex})
        {
            colour = DiffStyle.Empty;
            if (picks.IsPicked(lineIndex))
            {
                colour = DiffStyle.Picked;
            }

            if (hoverPart == Part.Handle &&
                hoverRow >= 0)
            {
                var (first, last) = HoveredRun();
                if (index >= first &&
                    index <= last)
                {
                    colour = DiffStyle.PickedHover;
                }
            }
        }

        using var brush = PaintWith.Brush(colour);
        graphics.FillRectangle(brush, bounds);
    }

    // A line's text, the part that changed darker, and what of it is selected in the selection's
    // blue over that, its newline as a space after it; the text over them in its code's colours.
    // Wrapped, each of its pieces on its line down, those showing, those after the first marked.
    void DrawText(Graphics graphics, int index, DiffLine line, bool rightSide, ChangedRange? changed, Rectangle bounds, Color background, Color inner, Selected? selected)
    {
        if (bounds.Width <= 0)
        {
            return;
        }

        using (var brush = PaintWith.Brush(background))
        {
            graphics.FillRectangle(brush, bounds);
        }

        var state = graphics.Save();
        graphics.SetClip(bounds);
        var x = bounds.Left + LogicalToDeviceUnits(textInset) - horizontal.Value;
        var y = bounds.Top + (rowHeight - codeFont.Height) / 2;
        var ink = DiffStyle.Text;
        if (line.Kind == DiffLineKind.Delete)
        {
            ink = DiffStyle.DeleteText;
        }

        var prefix = line.Kind switch
        {
            DiffLineKind.Add => "+",
            DiffLineKind.Delete => "-",
            _ => ""
        };
        if (prefix.Length > 0)
        {
            TextRenderer.DrawText(graphics, prefix, codeFont, new Point(x, y), ink, flags);
        }

        var textLeft = x + charWidth * 2;
        var content = line.Content;
        var runs = RunsOf(index, line, rightSide);
        if (PiecesOn(index, rightSide) is not { } pieces)
        {
            var part = PartOf(content, bounds.Width);
            DrawPart(graphics, index, line, rightSide, changed, part, textLeft, bounds with
            {
                Height = rowHeight
            }, ink, inner, selected, runs);
        }
        else
        {
            var textHeight = TextHeight;
            for (var at = 0; at < pieces.Length; at++)
            {
                var strip = new Rectangle(bounds.Left, bounds.Top + at * rowHeight, bounds.Width, rowHeight);
                if (strip.Bottom <= 0)
                {
                    continue;
                }

                if (strip.Top > textHeight)
                {
                    break;
                }

                // Its first column drawn where the side's characters start; each line down after
                // the first marked as going on from the one above, where the first has its + or -.
                if (at > 0)
                {
                    DrawContinued(graphics, x, strip);
                }

                var piece = pieces[at];
                var part = PartBetween(content, piece.Start, piece.End, piece.Column);
                DrawPart(graphics, index, line, rightSide, changed, part, textLeft - piece.Column * charWidth, strip, ink, inner, selected, runs);
            }
        }

        graphics.Restore(state);
    }

    // What shows on a line down of a line's characters, the part of them measured, textLeft where
    // its column 0 is: the part that changed darker, the matches, and what is selected over
    // them, the newline after the line's last character, and the text over them in its code's
    // colours. Wrapped, a piece's characters alone, the rest on the lines down above and below.
    void DrawPart(Graphics graphics, int index, DiffLine line, bool rightSide, ChangedRange? changed, LinePart part, int textLeft, Rectangle strip, Color ink, Color inner, Selected? selected, SyntaxRun[] runs)
    {
        var content = line.Content;
        var y = strip.Top + (strip.Height - codeFont.Height) / 2;
        var from = 0;
        var to = content.Length;
        if (Wrapped)
        {
            from = part.First;
            to = part.Last;
        }

        // Where the part that changed starts and ends, and across.
        (int Start, int End, int Left, int Right)? changedAt = null;
        if (changed is { } range &&
            range.Start + range.Length <= content.Length)
        {
            var start = Math.Max(range.Start, from);
            var end = Math.Min(range.Start + range.Length, to);
            if (start < end)
            {
                changedAt = (start, end, textLeft + Across(content, part, start, graphics), textLeft + Across(content, part, end, graphics));
                using var highlight = PaintWith.Brush(inner);
                graphics.FillRectangle(highlight, changedAt.Value.Left, strip.Top, Math.Max(1, changedAt.Value.Right - changedAt.Value.Left), strip.Height);
            }
        }

        if (matches.Count > 0)
        {
            DrawMatches(graphics, index, line, rightSide, content, part, textLeft, strip, from, to);
        }

        var last = to == content.Length;
        if (selected is { } chosen)
        {
            var start = Math.Max(chosen.Start, from);
            var end = Math.Min(chosen.End, to);
            var newline = chosen.Newline && last;
            if (start < end ||
                newline)
            {
                var left = textLeft + Across(content, part, start, graphics);
                var right = textLeft + Across(content, part, Math.Max(start, end), graphics);
                if (newline)
                {
                    right += charWidth;
                }

                using var selection = PaintWith.Brush(Color.FromArgb(selectionAlpha, DiffStyle.Selected));
                graphics.FillRectangle(selection, left, strip.Top, Math.Max(1, right - left), strip.Height);
            }
        }

        DrawRuns(graphics, content, part, textLeft + part.Column * charWidth, y, ink, changedAt, runs);
        if (last &&
            line.NoTrailingNewline)
        {
            DrawNoNewline(graphics, textLeft + Across(content, part, content.Length, graphics) + charWidth, strip);
        }
    }

    // The matches of what the find bar finds on a side of a row, under the selection, the one
    // gone to stronger; those of a long line only where they show, and, wrapped, of the part of
    // them on a piece's line down. With high contrast on, each is outlined in the highlight, the
    // one gone to more thickly, so the text keeps its colour.
    void DrawMatches(Graphics graphics, int index, DiffLine line, bool right, string content, LinePart part, int textLeft, Rectangle bounds, int from, int to)
    {
        var current = default(DiffMatch?);
        if (currentMatch >= 0)
        {
            current = matches[currentMatch];
        }

        var outlined = ExplorerStyle.HighContrast();
        foreach (var match in MatchesOn(index, right, line))
        {
            var start = Math.Max(match.Start, from);
            var end = Math.Min(match.End, to);
            if (match.End < part.First ||
                match.Start > part.Last ||
                start >= end)
            {
                continue;
            }

            var left = textLeft + Across(content, part, start, graphics);
            var width = Math.Max(1, textLeft + Across(content, part, end, graphics) - left);
            var isCurrent = match == current;
            if (outlined)
            {
                using var pen = PaintWith.Pen(DiffStyle.FindMatch, isCurrent ? LogicalToDeviceUnits(2) : 1);
                graphics.DrawRectangle(pen, left, bounds.Top, width - 1, bounds.Height - 1);
                continue;
            }

            using var brush = PaintWith.Brush(isCurrent ? DiffStyle.FindCurrent : DiffStyle.FindMatch);
            graphics.FillRectangle(brush, left, bounds.Top, width, bounds.Height);
        }
    }

    // The runs of a line's code, as drawn on a side: a deleted line as the old file has it, and,
    // side by side, a line both have on the left; otherwise as the new file has it. None for a
    // file of a language without colours.
    SyntaxRun[] RunsOf(int index, DiffLine line, bool right)
    {
        if (syntax == null)
        {
            return [];
        }

        var old = line.Kind == DiffLineKind.Delete ||
                  (split && !right && line.Kind == DiffLineKind.Context);
        return syntax.RunsOf(hunks[rows[index].HunkIndex], line, old);
    }

    // What shows of a line, the part of it drawn from partLeft, a run at a time, each in the
    // colour of what it is, under which the highlight and the selection were drawn, as GitHub
    // Desktop draws them; in the part that changed, with high contrast on, the highlight's text.
    // Each run starts where the one before ended, as wide as it was measured, but at the start
    // and end of the part that changed, which are where its highlight is; runs end only where
    // what draws as one character does, so none is drawn in two halves.
    void DrawRuns(Graphics graphics, string content, LinePart part, int partLeft, int top, Color ink, (int Start, int End, int Left, int Right)? changedAt, SyntaxRun[] runs)
    {
        var position = part.First;
        var left = partLeft;
        var runIndex = FirstRunEndingAfter(runs, position);
        var walked = 0;
        while (position < part.Last)
        {
            while (runIndex < runs.Length &&
                   runs[runIndex].End <= position)
            {
                runIndex++;
            }

            var end = part.Last;
            var kind = SyntaxKind.Plain;
            if (runIndex < runs.Length)
            {
                var run = runs[runIndex];
                if (run.Start <= position)
                {
                    kind = run.Kind;
                    end = Math.Min(end, run.End);
                }
                else
                {
                    end = Math.Min(end, run.Start);
                }
            }

            var changing = false;
            if (changedAt is { } at)
            {
                if (position == at.Start)
                {
                    left = at.Left;
                }
                else if (position == at.End)
                {
                    left = at.Right;
                }

                if (position < at.Start)
                {
                    end = Math.Min(end, at.Start);
                }
                else if (position < at.End)
                {
                    changing = true;
                    end = Math.Min(end, at.End);
                }
            }

            end = Math.Min(part.Last, DiffRows.SplitAtOrAfter(content, end, ref walked));
            var from = part.Offsets[position - part.First];
            var text = part.Text.AsSpan(from, part.Offsets[end - part.First] - from);
            var colour = DiffStyle.Syntax(kind, ink);
            if (changing)
            {
                colour = DiffStyle.InnerText(colour);
            }

            if (!text.IsWhiteSpace())
            {
                DrawCharacters(graphics, text, left, top, colour);
            }

            left += WidthOf(graphics, text);
            position = end;
        }
    }

    // The first of a line's runs that ends after a character, by halves, as a long line has many.
    static int FirstRunEndingAfter(SyntaxRun[] runs, int character)
    {
        var low = 0;
        var high = runs.Length;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (runs[middle].End <= character)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    // How wide characters are drawn: as many characters' widths as there are, for printable
    // ASCII in a monospaced font, as code mostly is; otherwise measured.
    int WidthOf(Graphics graphics, CharSpan text)
    {
        if (asciiMonospaced &&
            !text.ContainsAnyExceptInRange(' ', '~'))
        {
            return text.Length * charWidth;
        }

        return Measured(graphics, text);
    }

    void DrawCharacters(Graphics graphics, CharSpan text, int left, int top, Color colour)
    {
        if (text.Length == 0)
        {
            return;
        }

        CharactersMeasured += text.Length;
        TextRenderer.DrawText(graphics, text, codeFont, new Point(left, top), colour, flags);
    }

    // With the graphics painting, or, outside painting, the screen's: where the pointer is in
    // the text.
    int Measured(Graphics? graphics, CharSpan text)
    {
        if (text.Length == 0)
        {
            return 0;
        }

        CharactersMeasured += text.Length;
        if (graphics == null)
        {
            return TextRenderer.MeasureText(text, codeFont, Size.Empty, flags).Width;
        }

        return TextRenderer.MeasureText(graphics, text, codeFont, Size.Empty, flags).Width;
    }

    // The mark GitHub Desktop puts after a line with no newline after it: a circle struck through.
    void DrawNoNewline(Graphics graphics, int left, Rectangle bounds)
    {
        var size = Math.Max(6, codeFont.Height * 2 / 3);
        var box = new Rectangle(left, bounds.Top + (bounds.Height - size) / 2, size, size);
        var smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = PaintWith.Pen(DiffStyle.DeletedCount, Math.Max(1, LogicalToDeviceUnits(1)));
        graphics.DrawEllipse(pen, box);
        graphics.DrawLine(pen, box.Left + size / 6, box.Bottom - size / 6, box.Right - size / 6, box.Top + size / 6);
        graphics.SmoothingMode = smoothing;
    }

    // The mark on a line down a wrapped line goes on onto, in the column its first has its + or -
    // in: an arrow down from the line above and round to the right, as ↳ is.
    void DrawContinued(Graphics graphics, int left, Rectangle strip)
    {
        var size = Math.Max(6, codeFont.Height * 2 / 3);
        var top = strip.Top + (strip.Height - size) / 2;
        var stem = left + size / 6;
        var bend = top + size * 2 / 3;
        var right = left + size;
        var head = size / 3;
        var smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = PaintWith.Pen(DiffStyle.Continued, Math.Max(1, LogicalToDeviceUnits(1)));
        graphics.DrawLine(pen, stem, top, stem, bend);
        graphics.DrawLine(pen, stem, bend, right, bend);
        graphics.DrawLine(pen, right - head, bend - head, right, bend);
        graphics.DrawLine(pen, right - head, bend + head, right, bend);
        graphics.SmoothingMode = smoothing;
    }

    // A hunk's heading on blue, and in its gutter the arrows that show more of the file.
    void DrawHunk(Graphics graphics, int index, DiffRow row, Rectangle bounds, Columns columns)
    {
        var hunk = hunks[row.HunkIndex];
        using (var background = PaintWith.Brush(DiffStyle.HunkBackground))
        {
            graphics.FillRectangle(background, bounds);
        }

        var gutterWidth = columns.NumberWidth;
        if (!split)
        {
            gutterWidth = columns.NumberWidth * 2;
        }

        var gutter = new Rectangle(bounds.Left, bounds.Top, gutterWidth, bounds.Height);
        using (var gutterBrush = PaintWith.Brush(DiffStyle.HunkGutter))
        {
            graphics.FillRectangle(gutterBrush, gutter);
        }

        var expansion = ExpansionShown(hunk);
        var hovered = index == hoverRow;
        switch (expansion)
        {
            case HunkExpansion.Up:
                DrawArrow(graphics, gutter, up: true, hovered && hoverPart == Part.ExpandUp);
                break;
            case HunkExpansion.Down:
                DrawArrow(graphics, gutter, up: false, hovered && hoverPart == Part.ExpandDown);
                break;
            case HunkExpansion.Short:
                DrawShort(graphics, gutter, hovered && hoverPart == Part.ExpandShort);
                break;
            case HunkExpansion.Both:
                var upper = gutter with
                {
                    Height = gutter.Height / 2
                };
                var lower = Rectangle.FromLTRB(gutter.Left, upper.Bottom, gutter.Right, gutter.Bottom);
                DrawArrow(graphics, upper, up: false, hovered && hoverPart == Part.ExpandDown);
                DrawArrow(graphics, lower, up: true, hovered && hoverPart == Part.ExpandUp);
                break;
        }

        var state = graphics.Save();
        var text = Rectangle.FromLTRB(gutter.Right, bounds.Top, bounds.Right, bounds.Bottom);
        graphics.SetClip(text);
        var y = bounds.Top + (bounds.Height - codeFont.Height) / 2;
        TextRenderer.DrawText(graphics, hunk.Heading, codeFont, new Point(text.Left + LogicalToDeviceUnits(textInset) - horizontal.Value, y), DiffStyle.HunkText, flags);
        graphics.Restore(state);
    }

    // The arrows a hunk shows: only where the file's lines were read to show more of it.
    HunkExpansion ExpansionShown(DiffHunk hunk)
    {
        if (newLines == null)
        {
            return HunkExpansion.None;
        }

        return hunk.Expansion;
    }

    void DrawArrow(Graphics graphics, Rectangle bounds, bool up, bool hovered)
    {
        if (hovered)
        {
            using var hover = PaintWith.Brush(DiffStyle.HunkHover);
            graphics.FillRectangle(hover, bounds);
        }

        var size = Math.Min(bounds.Height - 2, LogicalToDeviceUnits(8));
        var centreX = bounds.Left + bounds.Width / 2f;
        var centreY = bounds.Top + bounds.Height / 2f;
        var half = size / 2f;
        var rise = half / 2f;
        if (up)
        {
            rise = -rise;
        }

        var smoothing = graphics.SmoothingMode;
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var pen = PaintWith.Pen(Ink(hovered), Math.Max(1.5f, LogicalToDeviceUnits(2) * 0.75f));
        pen.StartCap = LineCap.Round;
        pen.EndCap = LineCap.Round;
        pen.LineJoin = LineJoin.Round;
        graphics.DrawLines(pen, new PointF(centreX - half, centreY - rise), new PointF(centreX, centreY + rise), new PointF(centreX + half, centreY - rise));
        graphics.SmoothingMode = smoothing;
    }

    // Arrows apart, up above down: show all of the short gap.
    void DrawShort(Graphics graphics, Rectangle bounds, bool hovered)
    {
        if (hovered)
        {
            using var hover = PaintWith.Brush(DiffStyle.HunkHover);
            graphics.FillRectangle(hover, bounds);
        }

        var upper = bounds with
        {
            Height = bounds.Height / 2
        };
        var lower = Rectangle.FromLTRB(bounds.Left, upper.Bottom, bounds.Right, bounds.Bottom);
        DrawArrow(graphics, upper with
        {
            Y = upper.Y + 1
        }, up: true, hovered: false);
        DrawArrow(graphics, lower with
        {
            Y = lower.Y - 1
        }, up: false, hovered: false);
    }

    static Color Ink(bool hovered)
    {
        if (hovered)
        {
            return DiffStyle.Text;
        }

        return DiffStyle.HunkText;
    }

    // The selection, its first place and its last. Null with nothing selected.
    (TextPlace Start, TextPlace End)? Selection
    {
        get
        {
            if (anchor is not { } from ||
                from == active)
            {
                return null;
            }

            if (from.CompareTo(active) < 0)
            {
                return (from, active);
            }

            return (active, from);
        }
    }

    // What of the line on a side of a row is selected: from the selection's start on its first
    // row, to its end on its last, the newline after each line but the last. Null for none, a
    // hunk's heading, or the other side.
    Selected? SelectedOn(int index, bool right)
    {
        if (Selection is not { } selection ||
            index < selection.Start.Row ||
            index > selection.End.Row ||
            (split && right != selectRight) ||
            LineAt(index, right) is not { } line)
        {
            return null;
        }

        var length = line.Content.Length;
        var start = 0;
        if (index == selection.Start.Row)
        {
            start = Math.Min(selection.Start.Column, length);
        }

        var end = length;
        if (index == selection.End.Row)
        {
            end = Math.Min(selection.End.Column, length);
        }

        var newline = index < selection.End.Row;
        if (start >= end &&
            !newline)
        {
            return null;
        }

        return new(start, end, newline);
    }

    // Where a side's characters start across, as scrolled: after the room before the text, and
    // the +, - or space with the gap after it.
    int CharactersLeft(bool right)
    {
        var columns = Current;
        var left = columns.TextLeft;
        if (split && right)
        {
            left = columns.RightTextLeft;
        }

        return left + LogicalToDeviceUnits(textInset) - horizontal.Value + charWidth * 2;
    }

    // The text of a side across, between the numbers and the side's edge.
    (int Left, int Right) SideText(bool right)
    {
        var columns = Current;
        if (split && right)
        {
            return (columns.RightTextLeft, columns.RightTextRight);
        }

        return (columns.TextLeft, columns.TextRight);
    }

    // The part of a line measured and drawn on a side, as scrolled.
    LinePart PartOn(string content, bool right)
    {
        var (left, sideRight) = SideText(right);
        return PartOf(content, sideRight - left);
    }

    // The part of a row's line measured on a side, and where across its column 0 is: wrapped,
    // that of one of the pieces it is wrapped into, whose first column is where the side's
    // characters start, the last for a line down past the side's last; otherwise the part around
    // what shows, as scrolled.
    Placement Placed(int index, string content, bool right, int piece)
    {
        if (PiecesOn(index, right) is { } pieces)
        {
            var on = pieces[Math.Clamp(piece, 0, pieces.Length - 1)];
            return new(PartBetween(content, on.Start, on.End, on.Column), CharactersLeft(right) - on.Column * charWidth, true);
        }

        return new(PartOn(content, right), CharactersLeft(right), false);
    }

    // The character of a line a point across is over, as measured, not counted, so a wide one
    // or a tab is found too, in the part of the line measured; the line's length past its end, 0
    // before its start. Of a piece of a wrapped line, its first character before it, and after
    // its last, where it ends.
    int CharacterAt(string content, Placement placed, int x)
    {
        var part = placed.Part;
        var offset = x - placed.Left;
        var start = part.Column * charWidth;
        if (placed.Piece &&
            offset <= start)
        {
            return part.First;
        }

        if (offset <= 0)
        {
            return 0;
        }

        // Before the part of a long line measured, or after it, as drawn, a character's width a
        // column.
        if (offset < start)
        {
            return CharacterAtColumn(content, offset / charWidth, 0, 0).Index;
        }

        if (part.Last < content.Length)
        {
            var end = start + Measured(null, part.Text);
            if (offset >= end)
            {
                if (placed.Piece)
                {
                    return part.Last;
                }

                return CharacterAtColumn(content, part.EndColumn + (offset - end) / charWidth, part.Last, part.EndColumn).Index;
            }
        }

        // The last character starting at or before the point, the widths growing with each.
        var low = part.First;
        var high = part.Last;
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            if (start + Measured(null, part.Text.AsSpan(0, part.Offsets[middle - part.First])) <= offset)
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    // The place between characters of a line nearest a point across: where a click there puts
    // the selection's end. Of a piece of a wrapped line, one of its own, its end after its last.
    int ColumnAt(string content, Placement placed, int x)
    {
        var character = CharacterAt(content, placed, x);
        if (character >= content.Length ||
            (placed.Piece && character >= placed.Part.Last))
        {
            return character;
        }

        var offset = x - placed.Left;
        var before = Across(content, placed.Part, character, null);
        var after = Across(content, placed.Part, character + 1, null);
        if (offset - before > after - offset)
        {
            return character + 1;
        }

        return character;
    }

    // The row a point down is on, and, wrapped, which of its lines down, kept to those showing,
    // for a drag past the top or the bottom.
    (int Row, int Piece) RowAt(int y)
    {
        var top = vertical.Value;
        var last = Math.Min(TotalLines - 1, top + Math.Max(0, TextHeight - 1) / rowHeight);
        var line = Math.Clamp(top + (int) Math.Floor(y / (double) rowHeight), top, Math.Max(top, last));
        var row = RowOfLine(line);
        return (row, line - FirstLineOf(row));
    }

    // The place in the text on a side nearest a point: past the last row, the end of its line,
    // as, wrapped, below the side's last line down where the other side's goes on further.
    TextPlace PlaceAt(Point point, bool right)
    {
        var (row, piece) = RowAt(point.Y);
        if (LineAt(row, right) is not { } line)
        {
            return new(row, 0);
        }

        var content = line.Content;
        var below = (FirstLineOf(row) + LinesOf(row) - vertical.Value) * rowHeight <= point.Y;
        var pieces = PiecesOn(row, right)?.Length ?? 1;
        if ((below && row == rows.Count - 1) ||
            piece >= pieces)
        {
            return new(row, content.Length);
        }

        return new(row, ColumnAt(content, Placed(row, content, right, piece), point.X));
    }

    /// <summary>
    /// Where in the control a place in the text on a side is: in the middle of its row, or,
    /// wrapped, of the line down it is on, just after the gap before the character. For tests.
    /// </summary>
    internal Point PointOf(TextPlace place, bool right)
    {
        var content = LineAt(place.Row, right)!.Content;
        var column = Math.Min(place.Column, content.Length);
        var piece = PieceAt(place.Row, right, column);
        var placed = Placed(place.Row, content, right, piece);
        var x = placed.Left + Across(content, placed.Part, column, null);
        return new(x + 1, (FirstLineOf(place.Row) + piece - vertical.Value) * rowHeight + rowHeight / 2);
    }

    /// <summary>
    /// Where in the control the strip beside a row's numbers is, which picks the row's run of
    /// changes: in the middle of its first line down. For tests and benchmarks.
    /// </summary>
    internal Point StripPointOf(int row)
    {
        var columns = Current;
        var strip = split ? columns.RightNumberLeft : columns.TextLeft;
        return new((columns.HandleLeft + strip) / 2, (FirstLineOf(row) - vertical.Value) * rowHeight + rowHeight / 2);
    }

    /// <summary>
    /// The word a character of a line is in, as a double-click selects it, from its first
    /// character to after its last: a run of letters, digits and underscores, or of whitespace,
    /// or else the one character.
    /// </summary>
    internal static (int Start, int End) WordAt(string content, int character)
    {
        if (content.Length == 0)
        {
            return (0, 0);
        }

        var at = Math.Clamp(character, 0, content.Length - 1);
        var kind = KindOf(content[at]);
        if (kind == CharacterKind.Other)
        {
            return (at, at + 1);
        }

        var start = at;
        while (start > 0 &&
               KindOf(content[start - 1]) == kind)
        {
            start--;
        }

        var end = at + 1;
        while (end < content.Length &&
               KindOf(content[end]) == kind)
        {
            end++;
        }

        return (start, end);
    }

    enum CharacterKind
    {
        Word,
        Space,
        Other
    }

    static CharacterKind KindOf(char character)
    {
        if (char.IsLetterOrDigit(character) ||
            character == '_')
        {
            return CharacterKind.Word;
        }

        if (char.IsWhiteSpace(character))
        {
            return CharacterKind.Space;
        }

        return CharacterKind.Other;
    }

    // What is at a point: the row, the part of it, and, side by side, whether on the right.
    (int Row, Part Part, bool Right) HitTest(Point point)
    {
        if (point.Y < 0 ||
            point.Y >= TextHeight ||
            point.X >= TextWidth)
        {
            return (-1, Part.None, false);
        }

        var line = vertical.Value + point.Y / rowHeight;
        if (line >= TotalLines)
        {
            return (-1, Part.None, false);
        }

        var index = RowOfLine(line);
        var row = rows[index];
        var columns = Current;
        if (row.Kind == DiffRowKind.Hunk)
        {
            var gutterWidth = columns.NumberWidth;
            if (!split)
            {
                gutterWidth *= 2;
            }

            if (point.X >= gutterWidth)
            {
                return (index, Part.Text, false);
            }

            var top = point.Y - point.Y / rowHeight * rowHeight < rowHeight / 2;
            var part = ExpansionShown(hunks[row.HunkIndex]) switch
            {
                HunkExpansion.Up => Part.ExpandUp,
                HunkExpansion.Down => Part.ExpandDown,
                HunkExpansion.Short => Part.ExpandShort,
                HunkExpansion.Both when top => Part.ExpandDown,
                HunkExpansion.Both => Part.ExpandUp,
                _ => Part.None
            };
            return (index, part, false);
        }

        if (!split)
        {
            if (point.X < columns.HandleLeft)
            {
                return (index, Part.Gutter, false);
            }

            if (point.X < columns.TextLeft)
            {
                return (index, Part.Handle, false);
            }

            return (index, Part.Text, false);
        }

        if (point.X < columns.NumberWidth)
        {
            return (index, Part.Gutter, false);
        }

        if (point.X < columns.HandleLeft)
        {
            return (index, Part.Text, false);
        }

        if (point.X < columns.RightNumberLeft)
        {
            return (index, Part.Handle, false);
        }

        if (point.X < columns.RightTextLeft)
        {
            return (index, Part.Gutter, true);
        }

        return (index, Part.Text, true);
    }

    // The line a click on the numbers of a row picks: on the side clicked, side by side.
    DiffLine? LineAt(int index, bool right)
    {
        var row = rows[index];
        if (!split)
        {
            return row.After ?? row.Before;
        }

        if (right)
        {
            return row.After;
        }

        return row.Before;
    }

    // The first and last rows of the run of changes a row is in: those added and deleted
    // together, up to the lines both sides have either side of them. None, the last before the
    // first, for a row not in one.
    (int First, int Last) RunAround(int index)
    {
        if (index < 0 ||
            index >= rows.Count ||
            !IsChangeRow(rows[index]))
        {
            return (0, -1);
        }

        var first = index;
        while (first > 0 &&
               IsChangeRow(rows[first - 1]))
        {
            first--;
        }

        var last = index;
        while (last < rows.Count - 1 &&
               IsChangeRow(rows[last + 1]))
        {
            last++;
        }

        return (first, last);
    }

    // The first and last rows of the run of changes the pointer is over, on the strip.
    (int First, int Last) HoveredRun()
    {
        if (!ReferenceEquals(hoveredRun.Rows, rows) ||
            hoverRow < hoveredRun.First ||
            hoverRow > hoveredRun.Last)
        {
            var (first, last) = RunAround(hoverRow);
            hoveredRun = (rows, first, last);
        }

        return (hoveredRun.First, hoveredRun.Last);
    }

    static bool IsChangeRow(DiffRow row) =>
        row.Kind is DiffRowKind.Added or DiffRowKind.Deleted or DiffRowKind.Modified;

    static IEnumerable<int> ChangeIndexes(DiffRow row)
    {
        if (row.Before is {IsChange: true, Index: { } before})
        {
            yield return before;
        }

        if (row.After is {IsChange: true, Index: { } after} &&
            !ReferenceEquals(row.After, row.Before))
        {
            yield return after;
        }
    }

    protected override void OnMouseMove(MouseEventArgs args)
    {
        base.OnMouseMove(args);
        var (index, part, right) = HitTest(args.Location);
        if (dragging)
        {
            DragTo(index);
            return;
        }

        if (selecting)
        {
            selectPoint = args.Location;
            SelectTo(args.Location);
            scrollTimer.Enabled = PastText(args.Location);
            Cursor = Cursors.IBeam;
            return;
        }

        HoverOver(index, part, right);
        Cursor = CursorFor(index, part, right);
    }

    // The pointer over another row, or another part of one. Only the rows it is drawn on, where
    // it was and where it now is, are drawn again, and none where it is drawn the same, over one
    // line's text and then another's say: all of them drawn again each time, the pointer moved
    // down a tall diff had every row showing, its code coloured, drawn at each row it came to.
    void HoverOver(int index, Part part, bool right)
    {
        if (index == hoverRow &&
            part == hoverPart &&
            right == hoverRight)
        {
            return;
        }

        var before = HoverDrawn();
        hoverRow = index;
        hoverPart = part;
        hoverRight = right;
        var after = HoverDrawn();
        var redrawn = new List<Rectangle>();

        void Redraw(int first, int last)
        {
            var bounds = BoundsOfRows(first, last);
            if (bounds.IsEmpty ||
                redrawn.Contains(bounds))
            {
                return;
            }

            redrawn.Add(bounds);
            Invalidate(bounds);
        }

        if (before != after)
        {
            Redraw(before.First, before.Last);
            Redraw(after.First, after.Last);
        }

        HoverRedrawn = redrawn;
    }

    // The rows the pointer is drawn on, where it is, and how: the row's own, for its numbers,
    // lighter under it on the side it is over, and for an arrow of a hunk's heading; all of the
    // run of changes, for the strip beside the numbers, the same wherever on the run it is. No
    // rows, the last before the first, over text, which is drawn the same under it.
    (int First, int Last, Part Part, bool Right) HoverDrawn()
    {
        switch (hoverPart)
        {
            case Part.Handle when hoverRow >= 0:
                var (first, last) = HoveredRun();
                return (first, last, Part.Handle, false);
            case Part.Gutter:
                return (hoverRow, hoverRow, Part.Gutter, split && hoverRight);
            case Part.ExpandUp or Part.ExpandDown or Part.ExpandShort:
                return (hoverRow, hoverRow, hoverPart, false);
            default:
                return (0, -1, Part.None, false);
        }
    }

    // Where the rows from one to another are drawn, as much of them as shows: empty for none of
    // them, or none showing.
    Rectangle BoundsOfRows(int first, int last)
    {
        first = Math.Max(first, 0);
        last = Math.Min(last, rows.Count - 1);
        if (first > last)
        {
            return Rectangle.Empty;
        }

        var top = (FirstLineOf(first) - vertical.Value) * rowHeight;
        var bottom = (FirstLineOf(last + 1) - vertical.Value) * rowHeight;
        return Rectangle.Intersect(Rectangle.FromLTRB(0, top, TextWidth, bottom), new(0, 0, TextWidth, TextHeight));
    }

    /// <summary>
    /// What was drawn again as the pointer last went to another row, or another part of one:
    /// the rows it was drawn on and those it now is, rather than all of them. For tests.
    /// </summary>
    internal IReadOnlyList<Rectangle> HoverRedrawn { get; private set; } = [];

    Cursor CursorFor(int index, Part part, bool right)
    {
        var expands = part is Part.ExpandUp or Part.ExpandDown or Part.ExpandShort;
        var picksLine = picks != null &&
                        index >= 0 &&
                        part is Part.Gutter or Part.Handle &&
                        LineAt(index, right) is {IsChange: true};
        if (expands ||
            picksLine)
        {
            return Cursors.Hand;
        }

        if (part == Part.Text &&
            rows[index].Kind != DiffRowKind.Hunk)
        {
            return Cursors.IBeam;
        }

        return Cursors.Default;
    }

    // The selection's end moved to the place nearest a point, on the side it is on.
    void SelectTo(Point point)
    {
        if (anchor == null ||
            rows.Count == 0)
        {
            return;
        }

        var place = PlaceAt(point, selectRight);
        if (place == active)
        {
            return;
        }

        active = place;
        Invalidate();
    }

    // Whether a point is above or below the rows showing, or either side of the side's text, as
    // far as it scrolls that way: a drag selecting there scrolls.
    bool PastText(Point point)
    {
        if (point.Y < 0)
        {
            return ScrolledDown > 0;
        }

        if (point.Y >= TextHeight)
        {
            return ScrolledDown < MaxTop;
        }

        var (left, right) = SideText(selectRight);
        if (point.X < left)
        {
            return horizontal.Value > 0;
        }

        return horizontal.Visible &&
               point.X >= Math.Min(right, TextWidth);
    }

    // A drag selecting past the text: a row at a time up or down, a few characters sideways, the
    // selection following.
    void ScrollWhileSelecting()
    {
        if (!selecting ||
            !PastText(selectPoint))
        {
            scrollTimer.Stop();
            return;
        }

        var (left, right) = SideText(selectRight);
        if (selectPoint.Y < 0)
        {
            ScrolledDown--;
        }
        else if (selectPoint.Y >= TextHeight)
        {
            ScrolledDown++;
        }
        else if (selectPoint.X < left)
        {
            ScrollSideways(-charWidth * 2);
        }
        else if (selectPoint.X >= Math.Min(right, TextWidth))
        {
            ScrollSideways(charWidth * 2);
        }

        SelectTo(selectPoint);
    }

    void StopSelecting()
    {
        selecting = false;
        scrollTimer.Stop();
    }

    // The text pressed: the selection starts there, or, with Shift, ends there; a word for a
    // double-click, the line for a third click. Side by side, it stays on the side pressed.
    void StartSelecting(MouseEventArgs args, bool right)
    {
        var extend = (ModifierKeys & Keys.Shift) != 0 &&
                     anchor != null &&
                     (!split || right == selectRight);
        if (!extend)
        {
            selectRight = right;
        }

        var place = PlaceAt(args.Location, selectRight);
        if (args.Clicks == 2)
        {
            doubleClickedAt = Environment.TickCount64;
            doubleClickPoint = args.Location;
            SelectWord(args.Location);
            return;
        }

        if (IsThirdClick(args.Location))
        {
            doubleClickedAt = long.MinValue / 2;
            SelectLine(place.Row);
            return;
        }

        if (!extend)
        {
            anchor = place;
        }

        active = place;
        selecting = true;
        selectPoint = args.Location;
        Capture = true;
        Invalidate();
    }

    bool IsThirdClick(Point point)
    {
        var size = SystemInformation.DoubleClickSize;
        return Environment.TickCount64 - doubleClickedAt <= SystemInformation.DoubleClickTime &&
               Math.Abs(point.X - doubleClickPoint.X) <= size.Width / 2 &&
               Math.Abs(point.Y - doubleClickPoint.Y) <= size.Height / 2;
    }

    // The word under a point selected, on the side the selection is on: wrapped, on the piece of
    // the row's line on the line down pressed.
    void SelectWord(Point point)
    {
        var (row, piece) = RowAt(point.Y);
        if (LineAt(row, selectRight) is not { } line)
        {
            return;
        }

        var content = line.Content;
        var (start, end) = WordAt(content, CharacterAt(content, Placed(row, content, selectRight, piece), point.X));
        anchor = new(row, start);
        active = new(row, end);
        Invalidate();
    }

    // A row's line selected, with its newline: to the start of the row after, or the end of the
    // line on the last row.
    void SelectLine(int row)
    {
        if (LineAt(row, selectRight) is not { } line)
        {
            return;
        }

        anchor = new(row, 0);
        if (row + 1 < rows.Count)
        {
            active = new(row + 1, 0);
        }
        else
        {
            active = new(row, line.Content.Length);
        }

        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs args)
    {
        base.OnMouseLeave(args);
        HoverOver(-1, Part.None, hoverRight);
    }

    protected override void OnMouseDown(MouseEventArgs args)
    {
        base.OnMouseDown(args);
        Focus();
        if (args.Button != MouseButtons.Left)
        {
            return;
        }

        var (index, part, right) = HitTest(args.Location);
        if (index < 0)
        {
            return;
        }

        switch (part)
        {
            case Part.ExpandUp:
                ExpandAt(index, up: true);
                return;
            case Part.ExpandDown:
                ExpandAt(index, up: false);
                return;
            case Part.ExpandShort:
                ExpandAt(index, up: true);
                return;
            case Part.Gutter:
                if ((ModifierKeys & Keys.Shift) == 0 ||
                    !ExtendDrag(index))
                {
                    StartDrag(index, right, args.Location);
                }

                return;
            case Part.Handle:
                PickRun(index);
                return;
            case Part.Text:
                StartSelecting(args, right);
                return;
        }
    }

    protected override void OnMouseUp(MouseEventArgs args)
    {
        base.OnMouseUp(args);
        if (selecting)
        {
            StopSelecting();
            Capture = false;
        }

        if (args.Button == MouseButtons.Right)
        {
            ShowMenu(args.Location);
            return;
        }

        EndDrag();
    }

    // The mouse taken from the diff with the button still down, by another window coming to
    // the front say: the button's release goes there, so the drag ends here, as on a release,
    // the lines dragged over picked, and so does a selection being dragged out. Neither ended:
    // back in Lode, the pointer moved with no button down went on picking lines, or selecting,
    // and the diff, held as it is through a drag, wasn't read again.
    protected override void OnMouseCaptureChanged(EventArgs args)
    {
        base.OnMouseCaptureChanged(args);
        if (Capture)
        {
            return;
        }

        if (selecting)
        {
            StopSelecting();
        }

        EndDrag();
    }

    void EndDrag()
    {
        if (!dragging)
        {
            return;
        }

        dragging = false;
        dragBase = null;
        if (picks != null)
        {
            PicksChanged?.Invoke(picks);
        }
    }

    internal void StartDrag(int index, bool right, Point location)
    {
        var line = LineAt(index, right);
        if (line is not {IsChange: true, Index: { } lineIndex})
        {
            return;
        }

        if (picks == null)
        {
            if (pickHint != null)
            {
                tip.Show(pickHint, this, location.X + LogicalToDeviceUnits(12), location.Y + LogicalToDeviceUnits(12), 5000);
            }

            return;
        }

        dragging = true;
        dragStart = index;
        dragRight = right;
        dragBase = picks;
        dragPick = !picks.IsPicked(lineIndex);
        dragRows = rows;
        DragTo(index);
    }

    /// <summary>
    /// Shift with a click on the numbers: every line from the one clicked last to this one is
    /// picked, or left out, as that one was. False where none has been, in the rows shown.
    /// </summary>
    internal bool ExtendDrag(int index)
    {
        if (picks == null ||
            !ReferenceEquals(dragRows, rows))
        {
            return false;
        }

        dragging = true;
        dragBase = picks;
        DragTo(index);
        return true;
    }

    /// <summary>
    /// Space, with lines selected: all of them picked, or, with every one picked, none. False
    /// with no line that was added or deleted among them, or none that can be picked.
    /// </summary>
    internal bool PickSelected()
    {
        if (Selection is not { } selection)
        {
            return false;
        }

        return PickLines(LinesToDiscard(selection.Start.Row, selectRight));
    }

    bool PickLines(IReadOnlyList<int> lines)
    {
        if (picks == null ||
            lines.Count == 0)
        {
            return false;
        }

        picks = picks.With(lines, !lines.All(picks.IsPicked));
        Invalidate();
        PicksChanged?.Invoke(picks);
        return true;
    }

    // Every line between where the drag started and the row now under the pointer takes the
    // state the first took, on the side the drag started on.
    void DragTo(int index)
    {
        if (dragBase == null ||
            index < 0)
        {
            return;
        }

        var lines = new List<int>();
        for (var row = Math.Min(dragStart, index); row <= Math.Max(dragStart, index); row++)
        {
            if (LineAt(row, dragRight) is {IsChange: true, Index: { } lineIndex})
            {
                lines.Add(lineIndex);
            }
        }

        picks = dragBase.With(lines, dragPick);
        Invalidate();
    }

    /// <summary>
    /// Picks every change in the run a row is in, or, with every one picked, none.
    /// </summary>
    internal void PickRun(int index)
    {
        if (picks == null)
        {
            return;
        }

        var (first, last) = RunAround(index);
        var lines = new List<int>();
        for (var row = first; row <= last; row++)
        {
            lines.AddRange(ChangeIndexes(rows[row]));
        }

        if (lines.Count == 0)
        {
            return;
        }

        var pick = !lines.All(picks.IsPicked);
        picks = picks.With(lines, pick);
        Invalidate();
        PicksChanged?.Invoke(picks);
    }

    /// <summary>
    /// Picks the line on a row, or leaves it out: its numbers clicked.
    /// </summary>
    internal void PickLine(int index, bool right)
    {
        if (picks == null ||
            LineAt(index, right) is not {IsChange: true, Index: { } lineIndex})
        {
            return;
        }

        picks = picks.With([lineIndex], !picks.IsPicked(lineIndex));
        Invalidate();
        PicksChanged?.Invoke(picks);
    }

    /// <summary>
    /// Shows more of the file at the hunk heading on row <paramref name="index"/>: above it, or
    /// below the hunk before it.
    /// </summary>
    internal void ExpandAt(int index, bool up)
    {
        if (newLines == null ||
            index < 0 ||
            index >= rows.Count ||
            rows[index].Kind != DiffRowKind.Hunk)
        {
            return;
        }

        var hunkIndex = rows[index].HunkIndex;
        var hunk = hunks[hunkIndex];
        IReadOnlyList<DiffHunk>? expanded;
        if (up)
        {
            expanded = DiffExpansion.Expand(hunks, hunkIndex, up: true, newLines);
        }
        else if (hunk.Expansion is HunkExpansion.Down or HunkExpansion.Both)
        {
            expanded = DiffExpansion.Expand(hunks, hunkIndex - 1, up: false, newLines);
        }
        else
        {
            expanded = null;
        }

        Expanded(expanded, keepLine: false);
    }

    // The hunks shown as they now are, expanded or not. An arrow's lines come at the heading
    // clicked, the rows above it as they were, so the row at the top stays. The whole file
    // shown, or only its hunks again, rows come or go above the top too, so the line at the
    // top is kept there instead: kept by row, another line took its place, as many lines up
    // or down the file as rows came or went.
    void Expanded(IReadOnlyList<DiffHunk>? expanded, bool keepLine)
    {
        if (expanded == null)
        {
            return;
        }

        var top = TopRow;
        TopLine? topLine = null;
        if (keepLine)
        {
            topLine = LineOfTopRow();
        }

        hunks = expanded;
        BuildRows();
        TopRow = TopFor(topLine) ?? top;
    }

    internal bool CanExpand =>
        newLines != null &&
        (hunks.Count > 1 || hunks is [{Expansion: HunkExpansion.Up}]);

    internal bool IsExpanded => !ReferenceEquals(hunks, unexpanded);

    internal void ExpandWhole()
    {
        if (newLines != null)
        {
            Expanded(DiffExpansion.ExpandWhole(hunks, newLines), keepLine: true);
        }
    }

    internal void Collapse() =>
        Expanded(unexpanded, keepLine: true);

    void ShowMenu(Point location)
    {
        var (index, _, right) = HitTest(location);
        PaneMenu.Show(this, location, MenuCommands(index, right), _ =>
        {
        });
    }

    /// <summary>
    /// The menu for a right-click on row <paramref name="index"/>, -1 for none, on the right
    /// side when <paramref name="right"/>: Copy, with text selected; the expansions, given the
    /// file's lines; and, where lines can be discarded, Discard line, for the line, or the lines
    /// selected, and Discard hunk, each given only where there is something to discard.
    /// </summary>
    internal List<QuickMenu.Command?> MenuCommands(int index, bool right)
    {
        var commands = new List<QuickMenu.Command?>();
        if (Selection != null)
        {
            commands.Add(
                new("Copy", Copy)
                {
                    Glyph = Icons.Copy,
                    Shortcut = "Ctrl+C"
                });
        }

        if (newLines != null)
        {
            if (commands.Count > 0)
            {
                commands.Add(null);
            }

            commands.Add(new("Expand whole file", ExpandWhole, CanExpand));
            commands.Add(new("Collapse expanded lines", Collapse, IsExpanded));
        }

        // Into the commit or out of it, as clicking the numbers does, for the lines selected.
        if (picks is { } shownPicks &&
            LinesToDiscard(index, right) is {Count: > 0} picking)
        {
            if (commands.Count > 0)
            {
                commands.Add(null);
            }

            var pickingText = "line";
            if (picking.Count > 1)
            {
                pickingText = $"{picking.Count:N0} lines";
            }

            var pickText = $"Include {pickingText} in the commit";
            if (picking.All(shownPicks.IsPicked))
            {
                pickText = $"Leave {pickingText} out of the commit";
            }

            // Of the diff shown as the menu opens, as with Discard.
            var openedOn = diff;
            commands.Add(new(
                pickText,
                () =>
                {
                    if (openedOn != null &&
                        openedOn.Patch == diff?.Patch)
                    {
                        PickLines(picking);
                    }
                }));
        }

        if (Discardable)
        {
            if (commands.Count > 0)
            {
                commands.Add(null);
            }

            var lines = LinesToDiscard(index, right);
            var lineText = "Discard line…";
            if (lines.Count > 1)
            {
                lineText = $"Discard {lines.Count:N0} lines…";
            }

            // The lines are those of the diff shown as the menu opens. The menu stays up as
            // the file is read again, changed by a build say, and then they are lines of a diff
            // no longer shown: clicked, nothing is discarded, where the lines of the diff now
            // shown that had their places were.
            var opened = diff;

            void Discard(IReadOnlyList<int> discarding, string what)
            {
                if (opened != null &&
                    opened.Patch == diff?.Patch)
                {
                    DiscardRequested?.Invoke(discarding, what);
                }
            }

            commands.Add(
                new(lineText, () => Discard(lines, GitState.CountOf(lines.Count, "changed line")), lines.Count > 0)
                {
                    Glyph = Icons.Discard
                });
            var hunk = HunkToDiscard(index);
            commands.Add(new("Discard hunk…", () => Discard(hunk, $"the hunk of {GitState.CountOf(hunk.Count, "changed line")}"), hunk.Count > 0));
        }

        return commands;
    }

    /// <summary>
    /// The lines Discard line takes for a right-click on row <paramref name="index"/>, by their
    /// <see cref="DiffLine.Index"/>: the lines added and deleted among those selected, where the
    /// row is one of them, on the side selected; otherwise the row's line, on the side
    /// right-clicked, when it was added or deleted.
    /// </summary>
    List<int> LinesToDiscard(int index, bool right)
    {
        if (index < 0 ||
            index >= rows.Count)
        {
            return [];
        }

        if (Selection is { } selection &&
            index >= selection.Start.Row &&
            index <= selection.End.Row &&
            (!split || right == selectRight))
        {
            var selected = new List<int>();
            for (var row = selection.Start.Row; row <= selection.End.Row; row++)
            {
                // A line the selection only starts at the end of, its newline alone selected,
                // isn't one of them, as nothing of it shows selected.
                if (SelectedOn(row, selectRight) is { } part &&
                    (part.End > part.Start || part.Start == 0) &&
                    LineAt(row, selectRight) is {IsChange: true, Index: { } lineIndex})
                {
                    selected.Add(lineIndex);
                }
            }

            return selected;
        }

        if (LineAt(index, right) is {IsChange: true, Index: { } line})
        {
            return [line];
        }

        return [];
    }

    /// <summary>
    /// The lines Discard hunk takes for a right-click on row <paramref name="index"/>, its
    /// heading or one of its lines: every line added and deleted in the hunk as it shows.
    /// </summary>
    List<int> HunkToDiscard(int index)
    {
        if (index < 0 ||
            index >= rows.Count)
        {
            return [];
        }

        return hunks[rows[index].HunkIndex].Lines
            .Where(_ => _ is {IsChange: true, Index: not null})
            .Select(_ => _.Index!.Value)
            .ToList();
    }

    /// <summary>
    /// The text selected, as the lines have it, without the +, - or space before each: side by
    /// side, of the side it is on. Hunks' headings, and rows the side has no line on, are left
    /// out.
    /// </summary>
    internal string SelectedText()
    {
        if (Selection is not { } selection)
        {
            return "";
        }

        var builder = new StringBuilder();
        for (var index = selection.Start.Row; index <= selection.End.Row; index++)
        {
            if (SelectedOn(index, selectRight) is not { } selected)
            {
                continue;
            }

            builder.Append(LineAt(index, selectRight)!.Content, selected.Start, selected.End - selected.Start);
            if (selected.Newline)
            {
                builder.Append(Environment.NewLine);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// Selects from one place in the text to another, on a side, as a drag would. For tests.
    /// </summary>
    internal void Select(TextPlace from, TextPlace to, bool right)
    {
        selectRight = right;
        anchor = from;
        active = to;
        Invalidate();
    }

    /// <summary>
    /// Ctrl+A: everything, from the start of the first row to the end of the last line, on the
    /// side the selection was on, rather than to the heading of more of the file after it.
    /// </summary>
    internal void SelectAll()
    {
        var last = rows.Count - 1;
        while (last >= 0 &&
               LineAt(last, selectRight) == null)
        {
            last--;
        }

        if (last < 0)
        {
            return;
        }

        anchor = new(0, 0);
        active = new(last, LineAt(last, selectRight)!.Content.Length);
        Invalidate();
    }

    void Copy()
    {
        var text = SelectedText();
        if (text.Length > 0)
        {
            FolderView.SetClipboardText(text);
        }
    }

    protected override bool IsInputKey(Keys keyData) =>
        (keyData & Keys.KeyCode) is Keys.Up or Keys.Down or Keys.Left or Keys.Right or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End ||
        base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs args)
    {
        base.OnKeyDown(args);
        var handled = true;
        switch (args.KeyData)
        {
            case Keys.Up:
                ScrolledDown--;
                break;
            case Keys.Down:
                ScrolledDown++;
                break;
            case Keys.PageUp:
                ScrolledDown -= VisibleLines;
                break;
            case Keys.PageDown:
                ScrolledDown += VisibleLines;
                break;
            case Keys.Home:
            case Keys.Control | Keys.Home:
                ScrolledDown = 0;
                break;
            case Keys.End:
            case Keys.Control | Keys.End:
                ScrolledDown = MaxTop;
                break;
            case Keys.Left:
                ScrollSideways(-horizontal.SmallChange);
                break;
            case Keys.Right:
                ScrollSideways(horizontal.SmallChange);
                break;
            case Keys.Control | Keys.C:
                Copy();
                break;
            case Keys.Control | Keys.A:
                SelectAll();
                break;
            case Keys.Space:
                handled = PickSelected();
                break;
            default:
                handled = false;
                break;
        }

        if (handled)
        {
            args.Handled = true;
            args.SuppressKeyPress = true;
        }
    }

    void ScrollSideways(int by)
    {
        if (!horizontal.Visible)
        {
            return;
        }

        horizontal.Go(horizontal.Value + by);
    }

    protected override void OnMouseWheel(MouseEventArgs args)
    {
        base.OnMouseWheel(args);
        if ((ModifierKeys & Keys.Shift) != 0)
        {
            WheelSideways(-args.Delta);
            return;
        }

        var lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
        var turned = Turned(ref wheelRows, args.Delta, lines);
        if (turned != 0)
        {
            ScrolledDown -= turned;
        }
    }

    // A step sideways, the characters an arrow key goes, for each notch.
    void WheelSideways(int delta)
    {
        var turned = Turned(ref wheelCharacters, delta, sidewaysStep);
        if (turned != 0)
        {
            ScrollSideways(turned * charWidth);
        }
    }

    // What the wheel turned by delta adds up to with what was left over before, in whole rows
    // or characters, perNotch of them a notch, the rest kept for next time: a precision
    // touchpad sends a little of a notch at a time, which Windows asks be added up rather than
    // each scroll less than a row thrown away. Turned the other way, what was left over is
    // dropped.
    static int Turned(ref int built, int delta, int perNotch)
    {
        var turned = delta * perNotch;
        if (Math.Sign(turned) == -Math.Sign(built))
        {
            built = 0;
        }

        built += turned;
        var whole = built / wheelNotch;
        built -= whole * wheelNotch;
        return whole;
    }

    const int mouseHorizontalWheel = 0x020E;

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == mouseHorizontalWheel)
        {
            WheelSideways((short) ((message.WParam.ToInt64() >> 16) & 0xFFFF));
            message.Result = 1;
            return;
        }

        base.WndProc(ref message);
    }

    protected override void OnGotFocus(EventArgs args)
    {
        base.OnGotFocus(args);
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            scrollTimer.Dispose();
            tip.Dispose();
            codeFont.Dispose();
        }

        base.Dispose(disposing);
    }
}
