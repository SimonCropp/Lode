[WindowThread]
[NotInParallel("windows")]
public class DiffViewTests
{
    // Lines of an uncommitted change picked: the file partly ticked; every line picked again,
    // ticked whole.
    [Test]
    public async Task PickingLinesTicksTheFilePartly()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Added);

        canvas.PickLine(added, right: false);

        await Assert.That(CommitDrafts.Of(repo).TickOf(DiffSample.File.Path)).IsNull();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(8);

        canvas.PickLine(added, right: false);
        await Assert.That(CommitDrafts.Of(repo).TickOf(DiffSample.File.Path)).IsTrue();
    }

    // The strip beside the numbers: the whole run at once, then none of it.
    [Test]
    public async Task PickingARun()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var deleted = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted);

        canvas.PickRun(deleted);

        // The deleted line and the seven added after it.
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(1);
        canvas.PickRun(deleted);
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(9);
    }

    // Shift with a click on the numbers, after one without: every line from the one to the other
    // is left out, as the first was, and a second Shift-click further goes from the same line.
    [Test]
    public async Task ShiftPicksEveryLineFromTheOneBefore()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var deleted = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted);
        await Assert.That(canvas.ExtendDrag(deleted)).IsFalse();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(9);

        canvas.StartDrag(deleted, right: false, Point.Empty);
        End(canvas);
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(8);

        await Assert.That(canvas.ExtendDrag(deleted + 2)).IsTrue();
        End(canvas);
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(6);

        canvas.ExtendDrag(deleted + 3);
        End(canvas);
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(5);
        await Assert.That(CommitDrafts.Of(repo).TickOf(DiffSample.File.Path)).IsNull();
    }

    // Lines selected in the text are left out together with Space, and put back by it, and the
    // menu has the same, saying which it does. With nothing selected there is nothing to pick.
    [Test]
    public async Task SelectedLinesArePickedTogether()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted) + 1;
        await Assert.That(canvas.PickSelected()).IsFalse();

        canvas.Select(new(added, 0), new(added + 2, 1), right: false);
        await Assert.That(canvas.PickSelected()).IsTrue();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(6);
        await Assert.That(CommitDrafts.Of(repo).TickOf(DiffSample.File.Path)).IsNull();

        canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Include 3 lines in the commit")!.Action();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(9);

        canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Leave 3 lines out of the commit")!.Action();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(6);

        // One opened on a diff since read again, changed, picks none of the new one's lines.
        var stale = canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Include 3 lines in the commit")!;
        using (DiffSample.Stub(DiffSample.MoreAdded))
        {
            view.Show(new(repo, DiffSample.File));
            await Read(view);
        }

        var before = canvas.Picks!.PickedCount;
        stale.Action();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(before);
    }

    // The mouse let go of, which a drag ends at.
    static void End(DiffCanvas canvas) =>
        typeof(DiffCanvas)
            .GetMethod("OnMouseCaptureChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(canvas, [EventArgs.Empty]);

    // The same file shown in another window too, minimized say, which hasn't read it since it
    // changed: lines picked of the diff it is now are still picked. What shows the older diff
    // took them for lines picked of a diff changed since, and forgot them, for every window:
    // each pick was undone as it was made, and a commit took the file whole.
    [Test]
    public async Task LinesPickedOfANewerDiffThanShownAreKept()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var newer = DiffSample.MoreAdded;
        var unpicked = LinePicks.Pickable(newer).Take(2);

        CommitDrafts.SetPicks(repo, DiffSample.File.Path, LinePicks.All(newer).With(unpicked, false));

        await Assert.That(CommitDrafts.PicksOf(repo, DiffSample.File.Path, newer).State).IsNull();
        await Assert.That(view.Canvas.Picks!.State).IsTrue();
    }

    // The menu stays up as the file is read again, changed by a build say: Discard line, clicked
    // then, discards nothing, the line it was opened on being a line of the diff before. It
    // discarded whichever line of the diff now shown had that line's place.
    [Test]
    public async Task DiscardFromAMenuOpenedOnTheDiffBeforeDiscardsNothing()
    {
        var repo = Unique();
        var asked = 0;
        using var view = new DiffView(new())
        {
            Size = new(800, 400)
        };
        view.CreateControl();
        var canvas = view.Canvas;
        canvas.DiscardRequested += (_, _) => asked++;
        using (DiffSample.Stub())
        {
            view.Show(new(repo, DiffSample.File));
            await Read(view);
        }

        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Added);
        var discard = canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Discard line…")!;
        var hunk = canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Discard hunk…")!;
        using (DiffSample.Stub(DiffSample.MoreAdded))
        {
            view.Show(new(repo, DiffSample.File));
            await Read(view);
        }

        discard.Action();
        hunk.Action();
        await Assert.That(asked).IsEqualTo(0);

        // One opened on the diff now shown asks, as ever: not answered here, nothing goes.
        var ask = ChangesPane.AskDiscard;
        ChangesPane.AskDiscard = (_, _) => DialogResult.Cancel;
        try
        {
            canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Discard line…")!.Action();
        }
        finally
        {
            ChangesPane.AskDiscard = ask;
        }

        await Assert.That(asked).IsEqualTo(1);
    }

    // A drag down the line numbers, picking lines, ends as the mouse is taken from the diff,
    // by another window coming to the front, say, the button still down: its release goes
    // there, not here. The drag never ended: back in Lode, the pointer moved with no button down
    // went on picking lines, and the diff, held as it is through a drag, wasn't read again.
    [Test]
    public async Task ADragPickingLinesEndsAsTheMouseIsTaken()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Added);
        LinePicks? picked = null;
        canvas.PicksChanged += _ => picked = _;

        canvas.StartDrag(added, right: false, Point.Empty);
        await Assert.That(canvas.Dragging).IsTrue();
        typeof(DiffCanvas)
            .GetMethod("OnMouseCaptureChanged", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(canvas, [EventArgs.Empty]);

        await Assert.That(canvas.Dragging).IsFalse();
        await Assert.That(picked!.PickedCount).IsEqualTo(8);
    }

    // The file's tick clicked in Changes, or every file's at once with it: the lines shown follow.
    [Test]
    public async Task FollowsTheTick()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));

        var draft = CommitDrafts.Of(repo);
        draft.SetTick(DiffSample.File.Path, false);
        CommitDrafts.SetPicks(repo, DiffSample.File.Path, CommitDrafts.PicksOf(repo, DiffSample.File.Path, DiffSample.Diff));

        await Assert.That(view.Canvas.Picks!.PickedCount).IsEqualTo(0);

        CommitDrafts.SetTicks(repo, ["other.aleph", DiffSample.File.Path], true);
        await Assert.That(view.Canvas.Picks!.PickedCount).IsEqualTo(9);

        CommitDrafts.SetTicks(repo, [DiffSample.File.Path, "other.aleph"], false);
        await Assert.That(view.Canvas.Picks!.PickedCount).IsEqualTo(0);
    }

    // A commit's lines aren't picked; nor, with whitespace hidden, an uncommitted change's,
    // which a click on the numbers says why.
    [Test]
    public async Task NoPicking()
    {
        using var stub = DiffSample.Stub();
        var commit = new GitCommit("abc", [], "Ada", DateTimeOffset.UnixEpoch, [], "Subject");
        using (var committed = await Shown(new(Unique(), DiffSample.File, commit)))
        {
            await Assert.That(committed.Canvas.Picks).IsNull();
        }

        var (picks, hint) = DiffView.PicksFor(new(Unique(), DiffSample.File), DiffSample.Diff, hideWhitespace: true);
        await Assert.That(picks).IsNull();
        await Assert.That(hint).Contains("whitespace");

        var (renamedPicks, renamedHint) = DiffView.PicksFor(new(Unique(), DiffSample.File with { Kind = GitChange.Renamed, OldPath = "old.cs" }), DiffSample.Diff, hideWhitespace: false);
        await Assert.That(renamedPicks).IsNull();
        await Assert.That(renamedHint).IsNotNull();

        // Edited since, it is Modified, and still renamed.
        var (editedPicks, editedHint) = DiffView.PicksFor(new(Unique(), DiffSample.File with { Kind = GitChange.Modified, OldPath = "old.cs" }), DiffSample.Diff, hideWhitespace: false);
        await Assert.That(editedPicks).IsNull();
        await Assert.That(editedHint).IsEqualTo(renamedHint);
    }

    // Unified or split, kept for every diff after.
    [Test]
    public async Task Split()
    {
        using var stub = DiffSample.Stub();
        var settings = new Settings();
        using var view = await Shown(new(Unique(), DiffSample.File), settings);

        view.SetSplit(true);

        await Assert.That(settings.DiffSplit).IsTrue();
        await Assert.That(view.Canvas.Rows.Count(_ => _.Kind == DiffRowKind.Modified)).IsEqualTo(1);
    }

    // Along the header, as GitHub Desktop has them: the file, what happened to it over its status
    // icon, and how many lines were added and deleted over each count.
    [Test]
    public async Task HeaderTips()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var size = view.HeaderSize;
        var tips = new List<string>();
        for (var x = 0; x < size.Width; x++)
        {
            if (view.HeaderTipAt(new(x, size.Height / 2)) is { } tip &&
                (tips.Count == 0 || tips[^1] != tip))
            {
                tips.Add(tip);
            }
        }

        await Assert.That(tips).IsEquivalentTo(
            [
                "src/Scripting/ScriptRunner.cs, modified",
                "Modified",
                "8 lines added",
                "1 line deleted"
            ],
            CollectionOrdering.Matching);
    }

    // Dragged across, the text from the character pressed to the one let go, as an editor
    // selects it, not the whole lines; without the + or - before each.
    [Test]
    public async Task DraggingSelectsFromACharacterToAnother()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var canvas = view.Canvas;
        var options = Row(canvas, "        var options = BuildOptions();");

        Press(canvas, leftButtonDown, canvas.PointOf(new(options, 12), right: false));
        Press(canvas, mouseMove, canvas.PointOf(new(options + 3, 20), right: false));
        Press(canvas, leftButtonUp, canvas.PointOf(new(options + 3, 20), right: false));

        await Assert.That(canvas.SelectedText()).IsEqualTo(
            string.Join(
                Environment.NewLine,
                "options = BuildOptions();",
                "        var start = document.Reader.Position;",
                "        var written = document.Written;",
                "        var previous"));

        // Pressed again without dragging, nothing.
        Press(canvas, leftButtonDown, canvas.PointOf(new(options, 4), right: false));
        Press(canvas, leftButtonUp, canvas.PointOf(new(options, 4), right: false));
        await Assert.That(canvas.SelectedText()).IsEqualTo("");
    }

    // The pointer over the strip beside the numbers: the run of changes it is over is drawn
    // lighter, all of it and nothing else, moved along that run, to another, and off them to a
    // line both sides have; side by side too; and, shown one above the other again without the
    // pointer moving, the run of the row it is over as the rows are now, longer, rather than as
    // they were.
    [Test]
    public async Task StripLightsTheRunUnderThePointer()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        view.Height = 900;
        var canvas = view.Canvas;
        var deleted = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted);
        var written = Row(canvas, "        var written = document.Written;");
        var options = Row(canvas, "        var options = BuildOptions();");

        // Drawn as soon as the pointer moves, before what follows lets Windows say it left.
        var lit = new List<(List<int> Lit, List<int> Run)>();
        void HoverAndDraw(int row)
        {
            Press(canvas, mouseMove, canvas.StripPointOf(row), held: false);
            lit.Add((Lit(canvas), RunAround(canvas, row)));
        }

        HoverAndDraw(deleted + 2);
        HoverAndDraw(deleted + 5);
        HoverAndDraw(written);
        HoverAndDraw(options);
        HoverAndDraw(deleted + 3);
        view.SetSplit(true);
        HoverAndDraw(Row(canvas, "        var written = document.Written;"));
        var modified = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Modified);
        HoverAndDraw(modified + 1);
        view.SetSplit(false);
        lit.Add((Lit(canvas), RunAround(canvas, modified + 1)));

        await Assert.That(lit[0].Run.Count).IsEqualTo(8);
        await Assert.That(lit[2].Run).IsEquivalentTo([written]);
        await Assert.That(lit[3].Run).IsEmpty();
        await Assert.That(lit[5].Run.Count).IsEqualTo(1);
        await Assert.That(lit[6].Run.Count).IsEqualTo(7);
        await Assert.That(lit[7].Run.Count).IsEqualTo(8);
        foreach (var (rows, run) in lit)
        {
            await Assert.That(rows).IsEquivalentTo(run, CollectionOrdering.Matching);
        }
    }

    // The pointer moved from one line's numbers to the next's has only those two rows drawn
    // again, rather than all that shows, and drawing them draws their text alone, as all of it
    // drawn has it there. Moved from one line's text to another's, which is drawn the same under
    // it, nothing is drawn again; nor along the strip beside the numbers while it stays on a run
    // of changes, which is drawn again, all of it, as the pointer comes to it and as it leaves.
    [Test]
    public async Task ThePointerMovedDrawsOnlyTheRowsItIsDrawnOnAgain()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        view.Height = 1200;
        var canvas = view.Canvas;
        var deleted = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted);
        var context = Row(canvas, "        await document.Queue(AfterScript).ConfigureAwait(false);");
        var rowHeight = canvas.StripPointOf(1).Y - canvas.StripPointOf(0).Y;

        // Where rows are drawn, from the top of the first to the bottom of the last.
        (int Top, int Bottom) Span(int first, int last)
        {
            var top = canvas.StripPointOf(first).Y - rowHeight / 2;
            return (top, top + (last - first + 1) * rowHeight);
        }

        // What the pointer moved to a point has drawn again. Each is moved before anything is
        // waited for, which would let Windows say the pointer, not really there, had left.
        List<Rectangle> Moved(Point point)
        {
            Press(canvas, mouseMove, point, held: false);
            return canvas.HoverRedrawn.ToList();
        }

        Moved(Numbers(canvas, deleted));
        var numbers = Moved(Numbers(canvas, deleted + 1));

        // How many characters drawing a part of it draws, and what it draws there.
        using var whole = new Bitmap(canvas.Width, canvas.Height);
        using var part = new Bitmap(canvas.Width, canvas.Height);
        long Drawn(Bitmap bitmap, Rectangle clip)
        {
            using var graphics = Graphics.FromImage(bitmap);
            graphics.SetClip(clip);
            var before = canvas.CharactersMeasured;
            canvas.Draw(graphics, clip);
            return canvas.CharactersMeasured - before;
        }

        bool SameIn(Rectangle bounds)
        {
            for (var y = bounds.Top; y < bounds.Bottom; y++)
            {
                for (var x = bounds.Left; x < bounds.Right; x++)
                {
                    if (part.GetPixel(x, y).ToArgb() != whole.GetPixel(x, y).ToArgb())
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        var all = Drawn(whole, canvas.ClientRectangle);
        var two = numbers.Sum(_ => Drawn(part, _));
        var same = numbers.All(SameIn);

        var toText = Moved(canvas.PointOf(new(deleted + 1, 2), right: false));
        var alongText = Moved(canvas.PointOf(new(deleted + 2, 2), right: false));
        var toStrip = Moved(canvas.StripPointOf(deleted + 2));
        var alongStrip = Moved(canvas.StripPointOf(deleted + 4));
        var offStrip = Moved(canvas.StripPointOf(context));

        await Assert.That(numbers.Select(_ => (_.Top, _.Bottom))).IsEquivalentTo([Span(deleted, deleted), Span(deleted + 1, deleted + 1)], CollectionOrdering.Matching);
        await Assert.That(numbers.All(_ => _.Left == 0 && _.Width > canvas.Width / 2)).IsTrue();
        await Assert.That(two).IsGreaterThan(0);
        await Assert.That(two * 4).IsLessThan(all);
        await Assert.That(same).IsTrue();
        await Assert.That(toText.Select(_ => (_.Top, _.Bottom))).IsEquivalentTo([Span(deleted + 1, deleted + 1)], CollectionOrdering.Matching);
        await Assert.That(alongText).IsEmpty();
        await Assert.That(toStrip.Select(_ => (_.Top, _.Bottom))).IsEquivalentTo([Span(deleted, context - 1)], CollectionOrdering.Matching);
        await Assert.That(alongStrip).IsEmpty();
        await Assert.That(offStrip.Select(_ => (_.Top, _.Bottom))).IsEquivalentTo([Span(deleted, context - 1)], CollectionOrdering.Matching);
    }

    // The rows whose strip is drawn lighter, as the run the pointer is over is.
    static List<int> Lit(DiffCanvas canvas)
    {
        using var bitmap = new Bitmap(canvas.Width, canvas.Height);
        canvas.DrawToBitmap(bitmap, new(0, 0, canvas.Width, canvas.Height));
        var lit = new List<int>();
        for (var row = canvas.TopRow; row < canvas.Rows.Count; row++)
        {
            var point = canvas.StripPointOf(row);
            if (point.Y >= canvas.Height)
            {
                break;
            }

            if (bitmap.GetPixel(point.X, point.Y).ToArgb() == DiffStyle.PickedHover.ToArgb())
            {
                lit.Add(row);
            }
        }

        return lit;
    }

    // The rows of the run of changes a row is in, up to the lines both sides have either side.
    static List<int> RunAround(DiffCanvas canvas, int row)
    {
        bool IsChange(int index) =>
            canvas.Rows[index].Kind is DiffRowKind.Added or DiffRowKind.Deleted or DiffRowKind.Modified;

        if (!IsChange(row))
        {
            return [];
        }

        var first = row;
        while (first > 0 &&
               IsChange(first - 1))
        {
            first--;
        }

        var last = row;
        while (last < canvas.Rows.Count - 1 &&
               IsChange(last + 1))
        {
            last++;
        }

        return Enumerable.Range(first, last - first + 1).ToList();
    }

    // A double-click selects the word under it; a third click, the line, with its newline.
    [Test]
    public async Task DoubleAndTripleClicks()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var canvas = view.Canvas;
        var options = Row(canvas, "        var options = BuildOptions();");
        var inWord = canvas.PointOf(new(options, 14), right: false);

        Press(canvas, leftButtonDown, inWord);
        Press(canvas, leftButtonUp, inWord);
        Press(canvas, leftButtonDoubleClick, inWord);
        Press(canvas, leftButtonUp, inWord);
        await Assert.That(canvas.SelectedText()).IsEqualTo("options");

        Press(canvas, leftButtonDown, inWord);
        Press(canvas, leftButtonUp, inWord);
        await Assert.That(canvas.SelectedText()).IsEqualTo("        var options = BuildOptions();" + Environment.NewLine);
    }

    // Side by side, the selection is of the side dragged on, the old line or the new.
    [Test]
    public async Task SplitSelectsOneSide()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        view.SetSplit(true);
        var canvas = view.Canvas;
        var modified = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Modified);

        Press(canvas, leftButtonDown, canvas.PointOf(new(modified, 8), right: true));
        Press(canvas, mouseMove, canvas.PointOf(new(modified, 14), right: true));
        Press(canvas, leftButtonUp, canvas.PointOf(new(modified, 14), right: true));
        await Assert.That(canvas.SelectedText()).IsEqualTo("// The");

        Press(canvas, leftButtonDown, canvas.PointOf(new(modified, 8), right: false));
        Press(canvas, mouseMove, canvas.PointOf(new(modified, 16), right: false));
        Press(canvas, leftButtonUp, canvas.PointOf(new(modified, 16), right: false));
        await Assert.That(canvas.SelectedText()).IsEqualTo("document");
    }

    // Ctrl+A: every line, the hunks' headings left out, with no newline after the last.
    [Test]
    public async Task SelectAll()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var canvas = view.Canvas;

        canvas.SelectAll();

        var lines = canvas.Rows
            .Where(_ => _.Kind != DiffRowKind.Hunk)
            .Select(_ => (_.After ?? _.Before)!.Content);
        await Assert.That(canvas.SelectedText()).IsEqualTo(string.Join(Environment.NewLine, lines));
    }

    // A double-click's word: letters, digits and underscores together, or spaces, or else the
    // one character.
    [Test]
    public Task Words()
    {
        const string line = "    var my_name2 = a.b;";
        int[] characters = [10, 1, 20, 99];
        var (emptyStart, emptyEnd) = DiffCanvas.WordAt("", 0);

        return Verify(
                new
                {
                    words = characters.ToDictionary(_ => _, _ => $"[{WordAt(_)}]"),
                    inAnEmptyLine = $"{emptyStart}..{emptyEnd}"
                })
            .Snapshot(
                """
                {
                  words: {
                    1: [    ],
                    10: [my_name2],
                    20: [.],
                    99: [;]
                  },
                  inAnEmptyLine: 0..0
                }
                """);

        static string WordAt(int character)
        {
            var (start, end) = DiffCanvas.WordAt(line, character);
            return line[start..end];
        }
    }

    // Read again as it was, as it is whenever anything in the repository changes: it stays as
    // it was, expanded, scrolled and selected.
    [Test]
    public async Task ReadAgainUnchanged()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var canvas = view.Canvas;
        canvas.ExpandWhole();
        canvas.TopRow = 50;
        canvas.Select(new(52, 4), new(54, 12), right: false);
        var hunks = canvas.Hunks;
        var selected = canvas.SelectedText();
        await Assert.That(selected).IsNotEmpty();

        view.Reload();
        await Read(view);

        await Assert.That(canvas.Hunks).IsSameReferenceAs(hunks);
        await Assert.That(canvas.TopRow).IsEqualTo(50);
        await Assert.That(canvas.SelectedText()).IsEqualTo(selected);
    }

    // A change near the top of a long file, expanded whole, one above the other and side by
    // side: the gutter fits the largest number shown, the file's last line, rather than only the
    // hunk's, its numbers cut off at the left.
    [Test]
    public async Task ExpandedNumbersFitTheGutter()
    {
        var lines = Enumerable.Range(1, 12_000).Select(_ => $"line {_}").ToList();
        lines[9] = "line ten";
        var diff = (TextDiff) DiffParser.Parse("--- a/long.txt\n+++ b/long.txt\n@@ -8,5 +8,5 @@\n line 8\n line 9\n-line 10\n+line ten\n line 11\n line 12\n");
        using var stub = DiffSample.Stub(diff, lines);
        using var view = await Shown(new(Unique(), new("long.txt", null, GitChange.Modified)));
        var canvas = view.Canvas;
        using var font = ExplorerStyle.CodeFont(canvas.Font);

        canvas.ExpandWhole();
        var largest = canvas.Rows.Max(_ => Math.Max(_.Before?.OldNumber ?? 0, _.After?.NewNumber ?? 0));
        var needed = TextRenderer.MeasureText(largest.ToString(CultureInfo.InvariantCulture), font, Size.Empty, TextFormatFlags.NoPadding).Width;

        await Assert.That(largest).IsEqualTo(12_000);
        await Assert.That(canvas.NumberRoom).IsGreaterThanOrEqualTo(needed);
        view.SetSplit(true);
        await Assert.That(canvas.NumberRoom).IsGreaterThanOrEqualTo(needed);
    }

    // Read again once the file changed, a line more added above: the whole file still shows,
    // and the same line is at the top, though it is a row further down.
    [Test]
    public async Task ReadAgainChanged()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var canvas = view.Canvas;
        canvas.ExpandWhole();
        var row = OldRow(canvas, 130);
        canvas.TopRow = row;
        await Assert.That(canvas.TopRow).IsEqualTo(row);

        using var changed = DiffSample.Stub(DiffSample.MoreAdded, DiffSample.MoreAddedLines);
        view.Reload();
        await Read(view);

        await Assert.That(canvas.Hunks.Count).IsEqualTo(1);
        await Assert.That(canvas.CanExpand).IsFalse();
        await Assert.That(canvas.Rows.Count(_ => _.Kind == DiffRowKind.Added)).IsEqualTo(9);
        await Assert.That(canvas.TopRow).IsEqualTo(row + 1);
        await Assert.That(canvas.Rows[canvas.TopRow].Before!.OldNumber).IsEqualTo(130);
    }

    // Read again part way through picking lines by dragging down their numbers: the drag goes
    // on, and what it picked is noted once it ends.
    [Test]
    public async Task ReadAgainWhilePicking()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted) + 1;

        Press(canvas, leftButtonDown, Numbers(canvas, added));
        Press(canvas, mouseMove, Numbers(canvas, added + 1));
        view.Reload();
        await Read(view);
        Press(canvas, mouseMove, Numbers(canvas, added + 2));
        Press(canvas, leftButtonUp, Numbers(canvas, added + 2));

        // The three lines dragged over left out, of the nine.
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(6);
        await Assert.That(CommitDrafts.Of(repo).TickOf(DiffSample.File.Path)).IsNull();
    }

    // The file changed part way through the drag: the drag goes on over the diff it started on,
    // and the file as it is now shows once it is let go, ticked whole, as the lines picked were
    // of the diff before.
    [Test]
    public async Task ChangedWhilePicking()
    {
        var repo = Unique();
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(repo, DiffSample.File));
        var canvas = view.Canvas;
        var added = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted) + 1;

        Press(canvas, leftButtonDown, Numbers(canvas, added));
        Press(canvas, mouseMove, Numbers(canvas, added + 1));
        using var changed = DiffSample.Stub(DiffSample.MoreAdded, DiffSample.MoreAddedLines);
        view.Reload();
        await Read(view);
        Press(canvas, mouseMove, Numbers(canvas, added + 2));

        await Assert.That(canvas.Dragging).IsTrue();
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(6);
        await Assert.That(canvas.Rows.Count(_ => _.Kind == DiffRowKind.Added)).IsEqualTo(8);

        Press(canvas, leftButtonUp, Numbers(canvas, added + 2));

        await Assert.That(canvas.Rows.Count(_ => _.Kind == DiffRowKind.Added)).IsEqualTo(9);
        await Assert.That(canvas.Picks!.PickedCount).IsEqualTo(10);
        await Assert.That(CommitDrafts.Of(repo).TickOf(DiffSample.File.Path)).IsTrue();
    }

    // An uncommitted change's menu offers to discard the line right-clicked, or the lines
    // selected, and the hunk it is in, asking first; a commit's, as History shows it, neither.
    [Test]
    public async Task DiscardOnlyFromAnUncommittedChange()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        var canvas = view.Canvas;
        var added = Row(canvas, "        var written = document.Written;");
        var context = Row(canvas, "        var options = BuildOptions();");
        var heading = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Hunk);

        await Assert.That(Discards(canvas, added)).IsEquivalentTo(["Discard line…", "Discard hunk…"], CollectionOrdering.Matching);
        await Assert.That(Discards(canvas, context)).IsEquivalentTo(["Discard line… (not now)", "Discard hunk…"], CollectionOrdering.Matching);
        await Assert.That(Discards(canvas, heading)).IsEquivalentTo(["Discard line… (not now)", "Discard hunk…"], CollectionOrdering.Matching);

        // The lines selected, from the deleted line to the third added after it, right-clicked
        // among them.
        var deleted = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Deleted);
        canvas.Select(new(deleted, 2), new(deleted + 3, 4), right: false);
        await Assert.That(Discards(canvas, deleted + 1)).IsEquivalentTo(["Discard 4 lines…", "Discard hunk…"], CollectionOrdering.Matching);

        // Asked first: how many lines, of which file, and that it goes to the Recycle Bin.
        var asked = new List<string>();
        var ask = ChangesPane.AskDiscard;
        ChangesPane.AskDiscard = (_, question) =>
        {
            asked.Add(question);
            return DialogResult.Cancel;
        };
        try
        {
            canvas.MenuCommands(deleted + 1, right: false).Single(_ => _?.Text == "Discard 4 lines…")!.Action();
            await view.Discarding;
            canvas.MenuCommands(added, right: false).Single(_ => _?.Text == "Discard hunk…")!.Action();
            await view.Discarding;
        }
        finally
        {
            ChangesPane.AskDiscard = ask;
        }

        await Assert.That(asked).IsEquivalentTo(
            [
                "Discard 4 changed lines in src/Scripting/ScriptRunner.cs?\n\nThe file as it is now goes to the Recycle Bin.",
                "Discard the hunk of 1 changed line in src/Scripting/ScriptRunner.cs?\n\nThe file as it is now goes to the Recycle Bin."
            ],
            CollectionOrdering.Matching);

        var commit = new GitCommit("abc", [], "Ada", DateTimeOffset.UnixEpoch, [], "Subject");
        using var committed = await Shown(new(Unique(), DiffSample.File, commit));
        await Assert.That(Discards(committed.Canvas, added)).IsEmpty();
    }

    // The menu's Discard items for a row, one above the other, those that can't be chosen there
    // saying so.
    static List<string> Discards(DiffCanvas canvas, int row) =>
        canvas.MenuCommands(row, right: false)
            .OfType<QuickMenu.Command>()
            .Where(_ => _.Text.StartsWith("Discard", StringComparison.Ordinal))
            .Select(_ => _.Enabled ? _.Text : $"{_.Text} (not now)")
            .ToList();

    // Discard hunk, asked and answered, in a repository: the file as it is goes to the Recycle
    // Bin, the hunk's changes are taken out of it on disk, the other hunk's staying, and the diff
    // is read again, the Changes pane told to read the repository again too. A line of the other
    // hunk left out of the commit stays left out.
    [Test]
    public async Task DiscardingAHunk()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.CreateRepo("Repo");
        CodeCommandsTests.Scratch.Git(repo, "config", "core.autocrlf", "false");
        var path = Path.Combine(repo, "tracked.txt");
        var lines = Enumerable.Range(1, 20).Select(_ => $"line {_}").ToArray();
        await File.WriteAllTextAsync(path, string.Join('\n', lines) + "\n");
        CodeCommandsTests.Scratch.Git(repo, "commit", "-am", "Twenty");
        lines[2] = "line three";
        lines[14] = "line fifteen";
        var both = string.Join('\n', lines) + "\n";
        await File.WriteAllTextAsync(path, both);
        var bin = new CodeCommandsTests.Bin(scratch);
        var recycler = DiffView.Recycler;
        var ask = ChangesPane.AskDiscard;
        DiffView.Recycler = _ => bin.Recycle;
        ChangesPane.AskDiscard = (_, _) => DialogResult.OK;
        string? told = null;
        void Told(string discardedIn) =>
            told = discardedIn;
        DiffView.LinesDiscarded += Told;
        try
        {
            using var view = await Shown(new(repo, new("tracked.txt", null, GitChange.Modified)));
            var canvas = view.Canvas;
            canvas.PickLine(Row(canvas, "line three"), right: false);

            canvas.MenuCommands(Row(canvas, "line fifteen"), right: false).Single(_ => _?.Text == "Discard hunk…")!.Action();
            await view.Discarding;
            await Read(view);

            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(both.Replace("line fifteen", "line 15"));
            await Assert.That(bin.Read("Repo/tracked.txt")).IsEqualTo(both);
            await Assert.That(canvas.Rows.Where(_ => _.Kind is DiffRowKind.Added or DiffRowKind.Deleted).Select(_ => (_.After ?? _.Before)!.Content))
                .IsEquivalentTo(["line 3", "line three"], CollectionOrdering.Matching);
            await Assert.That(told).IsEqualTo(repo);
            await Assert.That(canvas.Picks!.IsPicked(canvas.Rows[Row(canvas, "line three")].After!.Index!.Value)).IsFalse();
            await Assert.That(canvas.Picks.IsPicked(canvas.Rows[Row(canvas, "line 3")].Before!.Index!.Value)).IsTrue();
            await Assert.That(CommitDrafts.Of(repo).TickOf("tracked.txt")).IsNull();
        }
        finally
        {
            DiffView.LinesDiscarded -= Told;
            DiffView.Recycler = recycler;
            ChangesPane.AskDiscard = ask;
            ActionLog.Reset();
        }
    }

    // Read, a diff is parsed and laid out in rows off the UI thread, which takes as long as the
    // diff is big: the rows shown are those made there.
    [Test]
    public async Task LaidOutOffTheUIThread()
    {
        var uiThread = Environment.CurrentManagedThreadId;
        using var stub = DiffSample.Stub();
        var readOn = new ConcurrentQueue<int>();
        var read = DiffView.Read;
        DiffView.Read = (source, hideWhitespace, evenIfLarge, cancel) =>
        {
            readOn.Enqueue(Environment.CurrentManagedThreadId);
            return read(source, hideWhitespace, evenIfLarge, cancel);
        };
        var laidOut = new ConcurrentQueue<(int Thread, DiffLayout Layout)>();
        var layOut = DiffView.LayOut;
        DiffView.LayOut = (diff, lines, split) =>
        {
            var layout = layOut(diff, lines, split);
            laidOut.Enqueue((Environment.CurrentManagedThreadId, layout));
            return layout;
        };
        try
        {
            using var view = await Shown(new(Unique(), DiffSample.File));

            await Assert.That(readOn.Single()).IsNotEqualTo(uiThread);
            var (thread, layout) = laidOut.Single();
            await Assert.That(thread).IsNotEqualTo(uiThread);
            await Assert.That(view.Canvas.Rows).IsSameReferenceAs(layout.Rows);
        }
        finally
        {
            DiffView.LayOut = layOut;
        }
    }

    // The file gone through for its code's colours off the UI thread too, as it is laid out,
    // which takes as long as the file is big: the colours drawn are those worked out there. A
    // file of a language without colours has none.
    [Test]
    public async Task ColouredOffTheUIThread()
    {
        var uiThread = Environment.CurrentManagedThreadId;
        using var stub = DiffSample.Stub();
        var coloured = new ConcurrentQueue<(int Thread, DiffSyntax? Syntax)>();
        var colour = DiffView.Colour;
        DiffView.Colour = (path, hunks, lines) =>
        {
            var syntax = colour(path, hunks, lines);
            coloured.Enqueue((Environment.CurrentManagedThreadId, syntax));
            return syntax;
        };
        try
        {
            using var view = await Shown(new(Unique(), DiffSample.File));

            var (thread, syntax) = coloured.Single();
            await Assert.That(thread).IsNotEqualTo(uiThread);
            await Assert.That(syntax!.Language.Name).IsEqualTo("C#");
            await Assert.That(view.Canvas.Syntax).IsSameReferenceAs(syntax);

            view.Show(new(Unique(), new("notes.txt", null, GitChange.Modified)));
            await Read(view);
            await Assert.That(view.Canvas.Syntax).IsNull();
        }
        finally
        {
            DiffView.Colour = colour;
        }
    }

    // Shown anyway, a diff too big to show straight away is parsed and laid out off the UI
    // thread, what it says staying until it is, rather than the window not answering.
    [Test]
    public async Task LargeShownAnywayOffTheUIThread()
    {
        var uiThread = Environment.CurrentManagedThreadId;
        using var stub = DiffSample.Stub(new LargeDiff(DiffSample.Patch));
        using var gate = new ManualResetEventSlim();
        var threads = new ConcurrentQueue<int>();
        var layOut = DiffView.LayOut;
        DiffView.LayOut = (diff, lines, split) =>
        {
            threads.Enqueue(Environment.CurrentManagedThreadId);
            gate.Wait(TimeSpan.FromSeconds(10));
            return layOut(diff, lines, split);
        };
        try
        {
            using var view = await Shown(new(Unique(), DiffSample.File));
            Descendants(view).OfType<AccentButton>().Single(_ => _.Text == "Show diff").PerformClick();
            await Pump.Until(() => !threads.IsEmpty);
            await Pump.For(TimeSpan.FromMilliseconds(100));

            await Assert.That(view.MessageText).IsEqualTo("This diff is too big to show straight away.");

            gate.Set();
            await Read(view);

            await Assert.That(view.MessageText).IsNull();
            await Assert.That(view.Canvas.Rows.Count(_ => _.Kind == DiffRowKind.Added)).IsEqualTo(8);
            await Assert.That(threads).DoesNotContain(uiThread);
        }
        finally
        {
            gate.Set();
            DiffView.LayOut = layOut;
        }
    }

    // One file shown, then another while the first is still being laid out: the second shows,
    // the first, laid out after it, thrown away.
    [Test]
    public async Task ALaterShowWins()
    {
        var slow = new Change("src/Slow.cs", null, GitChange.Modified);
        var slowDiff = DiffSample.MoreAdded;
        using var stub = DiffSample.Stub();
        DiffView.Read = (source, _, _, _) => source.File.Path == slow.Path ? slowDiff : DiffSample.Diff;
        using var gate = new ManualResetEventSlim();
        var layOut = DiffView.LayOut;
        DiffView.LayOut = (diff, lines, split) =>
        {
            if (ReferenceEquals(diff, slowDiff))
            {
                gate.Wait(TimeSpan.FromSeconds(10));
            }

            return layOut(diff, lines, split);
        };
        try
        {
            var repo = Unique();
            using var view = new DiffView(new())
            {
                Size = new(800, 400)
            };
            view.CreateControl();
            view.Show(new(repo, slow));
            var first = view.Reading;
            view.Show(new(repo, DiffSample.File));
            await Read(view);

            gate.Set();
            await Pump.Until(() => first.IsCompleted);
            await first;

            await Assert.That(view.Source!.File.Path).IsEqualTo(DiffSample.File.Path);
            await Assert.That(view.Canvas.Rows.Count(_ => _.Kind == DiffRowKind.Added)).IsEqualTo(8);
        }
        finally
        {
            gate.Set();
            DiffView.LayOut = layOut;
        }
    }

    // A file asked for, and read again before its diff shows, the changes read again as the
    // window comes to the front say, is read as one newly shown: not as the file still on
    // screen was, whole however big since that one's diff was text, nor keeping that one's
    // place down it.
    [Test]
    public async Task AFileReadAgainBeforeItShowsIsReadAsNewlyShown()
    {
        var other = new Change("src/Other.cs", null, GitChange.Modified);
        using var stub = DiffSample.Stub();
        var repo = Unique();
        using var view = await Shown(new(repo, DiffSample.File));
        var evenIfLarge = new ConcurrentBag<bool>();
        DiffView.Read = (source, _, large, _) =>
        {
            if (source.File.Path == other.Path)
            {
                evenIfLarge.Add(large);
            }

            return DiffSample.Diff;
        };

        view.Show(new(repo, other));
        view.Reload();
        await Read(view);

        await Assert.That(evenIfLarge).IsNotEmpty();
        await Assert.That(evenIfLarge).DoesNotContain(true);
    }

    // A minified line of a megabyte, tabs among it, drawn and scrolled along: only what shows of
    // it is measured and drawn, give or take, rather than all of it every time, and the pointer
    // still finds its characters where they are drawn.
    [Test]
    public async Task MeasuresOnlyWhatShowsOfALongLine()
    {
        var minified = string.Concat(Enumerable.Repeat("var a=1;\tb(", 100_000));
        var diff = (TextDiff) DiffParser.Parse($"--- a/min.js\n+++ b/min.js\n@@ -1 +1 @@\n-x\n+{minified}\n", evenIfLarge: true);
        using var stub = DiffSample.Stub(diff, [minified]);
        using var view = await Shown(new(Unique(), new("min.js", null, GitChange.Modified)));
        var canvas = view.Canvas;
        var row = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Added);
        var width = canvas.PointOf(new(row, 1), right: false).X - canvas.PointOf(new(row, 0), right: false).X;
        using var bitmap = new Bitmap(canvas.Width, canvas.Height);

        var measured = canvas.CharactersMeasured;
        canvas.DrawToBitmap(bitmap, new(0, 0, canvas.Width, canvas.Height));
        await Assert.That(canvas.CharactersMeasured - measured).IsLessThan(5_000);

        // Scrolled to the 600,000th character.
        const int character = 600_000;
        var across = DiffRows.Columns(minified.AsSpan(0, character)) * width;
        canvas.ScrolledAcross = across;
        await Assert.That(canvas.ScrolledAcross).IsEqualTo(across);
        measured = canvas.CharactersMeasured;
        canvas.DrawToBitmap(bitmap, new(0, 0, canvas.Width, canvas.Height));
        await Assert.That(canvas.CharactersMeasured - measured).IsLessThan(5_000);

        measured = canvas.CharactersMeasured;
        Press(canvas, leftButtonDown, canvas.PointOf(new(row, character), right: false));
        Press(canvas, mouseMove, canvas.PointOf(new(row, character + 12), right: false));
        Press(canvas, leftButtonUp, canvas.PointOf(new(row, character + 12), right: false));
        await Assert.That(canvas.SelectedText()).IsEqualTo(minified.Substring(character, 12));
        await Assert.That(canvas.CharactersMeasured - measured).IsLessThan(100_000);
    }

    // A precision touchpad's two-finger scroll sends a little of a notch at a time: ten twelfths
    // of a notch scroll as far as a notch does, down, up and sideways, rather than not at all,
    // and a notch of a wheel still scrolls as many rows as Windows says. What was left over
    // turning one way is dropped on turning the other.
    [Test]
    public async Task TouchpadScrolls()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        view.Width = 300;
        var canvas = view.Canvas;
        canvas.ExpandWhole();
        await Pump.NoModifiersHeld();
        var lines = Math.Max(1, SystemInformation.MouseWheelScrollLines);
        canvas.TopRow = 50;

        Wheel(canvas, mouseWheel, -120);
        await Assert.That(canvas.TopRow).IsEqualTo(50 + lines);
        Wheel(canvas, mouseWheel, -12, times: 10);
        await Assert.That(canvas.TopRow).IsEqualTo(50 + lines * 2);
        Wheel(canvas, mouseWheel, -12);
        var top = canvas.TopRow;
        Wheel(canvas, mouseWheel, 12, times: 10);
        await Assert.That(canvas.TopRow).IsEqualTo(top - lines);

        Wheel(canvas, mouseHorizontalWheel, 120);
        var notch = canvas.ScrolledAcross;
        await Assert.That(notch).IsGreaterThan(0);
        Wheel(canvas, mouseHorizontalWheel, 12, times: 10);
        await Assert.That(canvas.ScrolledAcross).IsEqualTo(notch * 2);
        Wheel(canvas, mouseHorizontalWheel, 12);
        var across = canvas.ScrolledAcross;
        Wheel(canvas, mouseHorizontalWheel, -12, times: 10);
        await Assert.That(canvas.ScrolledAcross).IsEqualTo(across - notch);
    }

    // A line of characters drawn wider than a column, CJK twice as wide or so, scrolls all the
    // way to its end: counted a column a character, as code's are, the room to scroll sideways
    // ran out part way along it.
    [Test]
    public async Task ALineOfWideCharactersScrollsToItsEnd()
    {
        var wide = string.Concat(Enumerable.Repeat("差分を表示する", 40));
        var patch = string.Join(
            '\n',
            "diff --git a/notes.txt b/notes.txt",
            "index 1111111..2222222 100644",
            "--- a/notes.txt",
            "+++ b/notes.txt",
            "@@ -1,1 +1,2 @@",
            " first",
            $"+{wide}",
            "");
        using var stub = DiffSample.Stub(DiffParser.Parse(patch), ["first", wide]);
        using var view = await Shown(new(Unique(), new("notes.txt", null, GitChange.Modified)));
        view.Width = 400;
        var canvas = view.Canvas;
        var row = canvas.Rows.ToList().FindIndex(_ => _.After?.Content == wide);

        canvas.ScrolledAcross = int.MaxValue;

        await Assert.That(canvas.PointOf(new(row, wide.Length), right: false).X).IsLessThanOrEqualTo(canvas.ClientSize.Width);
    }

    // Where a line wraps, in a room ten characters wide: after the last space or tab that fits,
    // or, in a word longer than the room, where it ends; spaces past the end staying there,
    // unseen, rather than taking the word before them down; a tab to the next multiple of four
    // columns of the line, which a piece after it starts in; and never through what draws as one
    // character.
    [Test]
    public async Task WhereLinesWrap()
    {
        using var canvas = new DiffCanvas();
        var room = canvas.CharWidth * 10;
        string[] contents =
        [
            "short",
            "ten chars!",
            "aaaa bbbb cccc",
            "abcdefghijklmnop",
            "ab abcdefghijklmno",
            "aaaaaaaaaa     bb",
            "\taaaaaa bbb"
        ];

        string Pieces(string content)
        {
            if (canvas.Wrapping(content, room) is not { } pieces)
            {
                return "(none)";
            }

            return string.Join(", ", pieces.Select(_ => $"{_.Start}..{_.End} at {_.Column}"));
        }

        await Verify(contents.ToDictionary(_ => $"[{_.Replace("\t", "\\t")}]", Pieces))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  [short]: (none),
                  [ten chars!]: (none),
                  [aaaa bbbb cccc]: 0..10 at 0, 10..14 at 10,
                  [abcdefghijklmnop]: 0..10 at 0, 10..16 at 10,
                  [ab abcdefghijklmno]: 0..3 at 0, 3..13 at 3, 13..18 at 13,
                  [aaaaaaaaaa     bb]: 0..15 at 0, 15..17 at 15,
                  [\taaaaaa bbb]: 0..8 at 0, 8..11 at 11
                }
                """);

        var emoji = string.Concat(Enumerable.Repeat("😀", 30));
        var wrapped = canvas.Wrapping(emoji, room)!;
        await Assert.That(wrapped.Length).IsGreaterThan(1);
        foreach (var piece in wrapped)
        {
            await Assert.That(char.IsLowSurrogate(emoji[piece.Start])).IsFalse();
        }
    }

    // Wrapped, a long line goes on down onto as many lines as it takes, each broken after a
    // space and fitting beside the numbers, rather than scrolling sideways, the row after it
    // below them all. Dragged from one of its lines down to another, the text between them is
    // selected; double-clicked on one, the word there. Kept for every diff after, and undone.
    [Test]
    public async Task WrapsLongLines()
    {
        var prose = string.Join(' ', Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 20));
        var diff = (TextDiff) DiffParser.Parse($"--- a/notes.md\n+++ b/notes.md\n@@ -1,2 +1,2 @@\n-x\n+{prose}\n after\n");
        using var stub = DiffSample.Stub(diff, [prose, "after"]);
        var settings = new Settings();
        using var view = await Shown(new(Unique(), new("notes.md", null, GitChange.Modified)), settings);
        var canvas = view.Canvas;
        var row = Row(canvas, prose);
        var after = Row(canvas, "after");
        await Assert.That(canvas.PiecesOf(row, right: false).Count).IsEqualTo(1);

        view.SetWrap(true);

        await Assert.That(settings.DiffWrap).IsTrue();
        var pieces = canvas.PiecesOf(row, right: false);
        await Assert.That(pieces.Count).IsGreaterThan(3);
        var top = canvas.PointOf(new(row, 0), right: false).Y;
        var lineHeight = canvas.PointOf(new(row, pieces[1].Start), right: false).Y - top;
        await Assert.That(lineHeight).IsGreaterThan(0);
        await Assert.That(canvas.PointOf(new(after, 0), right: false).Y - top).IsEqualTo(lineHeight * pieces.Count);
        for (var index = 0; index < pieces.Count; index++)
        {
            var piece = pieces[index];
            var last = prose.AsSpan(0, piece.End).TrimEnd(' ').Length - 1;
            var right = canvas.PointOf(new(row, last), right: false).X + canvas.CharWidth;
            await Assert.That(right).IsLessThanOrEqualTo(canvas.ClientSize.Width);
            await Assert.That(canvas.PointOf(new(row, piece.Start), right: false).Y).IsEqualTo(top + lineHeight * index);
            if (index < pieces.Count - 1)
            {
                await Assert.That(prose[piece.End - 1]).IsEqualTo(' ');
                await Assert.That(pieces[index + 1].Start).IsEqualTo(piece.End);
            }
        }

        canvas.ScrolledAcross = 100;
        await Assert.That(canvas.ScrolledAcross).IsEqualTo(0);

        var from = pieces[1].Start + 4;
        var to = pieces[2].Start + 9;
        Press(canvas, leftButtonDown, canvas.PointOf(new(row, from), right: false));
        Press(canvas, mouseMove, canvas.PointOf(new(row, to), right: false));
        Press(canvas, leftButtonUp, canvas.PointOf(new(row, to), right: false));
        await Assert.That(canvas.SelectedText()).IsEqualTo(prose[from..to]);

        var inWord = canvas.PointOf(new(row, pieces[2].Start + 1), right: false);
        Press(canvas, leftButtonDown, inWord);
        Press(canvas, leftButtonUp, inWord);
        Press(canvas, leftButtonDoubleClick, inWord);
        Press(canvas, leftButtonUp, inWord);
        var (start, end) = DiffCanvas.WordAt(prose, pieces[2].Start + 1);
        await Assert.That(canvas.SelectedText()).IsEqualTo(prose[start..end]);

        view.SetWrap(false);

        await Assert.That(settings.DiffWrap).IsFalse();
        await Assert.That(canvas.PiecesOf(row, right: false).Count).IsEqualTo(1);
        canvas.ScrolledAcross = 100;
        await Assert.That(canvas.ScrolledAcross).IsEqualTo(100);
    }

    // Wrapped side by side, a row is as tall as the longer of its sides: the old line short, the
    // new one long, the row after is below all of the new one's lines down. Pressed below the
    // short side's line, beside the long one's, the end of the short line.
    [Test]
    public async Task WrappedSideBySideTakesTheLongerSide()
    {
        var prose = string.Join(' ', Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 20));
        var diff = (TextDiff) DiffParser.Parse($"--- a/notes.md\n+++ b/notes.md\n@@ -1,2 +1,2 @@\n-short\n+{prose}\n after\n");
        using var stub = DiffSample.Stub(diff, [prose, "after"]);
        using var view = await Shown(new(Unique(), new("notes.md", null, GitChange.Modified)), new() { DiffSplit = true, DiffWrap = true });
        var canvas = view.Canvas;
        var row = canvas.Rows.ToList().FindIndex(_ => _.Kind == DiffRowKind.Modified);
        var after = canvas.Rows.ToList().FindIndex(_ => _.After?.Content == "after");
        var pieces = canvas.PiecesOf(row, right: true);

        await Assert.That(canvas.PiecesOf(row, right: false).Count).IsEqualTo(1);
        await Assert.That(pieces.Count).IsGreaterThan(3);
        var top = canvas.PointOf(new(row, 0), right: true).Y;
        var lineHeight = canvas.PointOf(new(row, pieces[1].Start), right: true).Y - top;
        await Assert.That(canvas.PointOf(new(after, 0), right: false).Y - top).IsEqualTo(lineHeight * pieces.Count);

        var below = canvas.PointOf(new(row, 2), right: false) with
        {
            Y = top + lineHeight * 2
        };
        Press(canvas, leftButtonDown, canvas.PointOf(new(row, 1), right: false));
        Press(canvas, mouseMove, below);
        Press(canvas, leftButtonUp, below);
        await Assert.That(canvas.SelectedText()).IsEqualTo("hort");
    }

    // Wrapped or not, and wrapped again narrower, the same row stays at the top.
    [Test]
    public async Task WrappingKeepsTheTopRow()
    {
        using var stub = DiffSample.Stub();
        using var view = await Shown(new(Unique(), DiffSample.File));
        view.Width = 300;
        var canvas = view.Canvas;
        canvas.ExpandWhole();
        canvas.TopRow = 50;

        view.SetWrap(true);
        await Assert.That(canvas.TopRow).IsEqualTo(50);
        await Assert.That(Enumerable.Range(0, canvas.Rows.Count).Any(_ => canvas.PiecesOf(_, right: false).Count > 1)).IsTrue();

        view.Width = 240;
        await Assert.That(canvas.TopRow).IsEqualTo(50);

        view.SetWrap(false);
        await Assert.That(canvas.TopRow).IsEqualTo(50);
    }

    // Scrolled into a diff with lines deleted and added above the top, then shown side by side,
    // one above the other again, expanded whole and collapsed: the line that was at the top still
    // is, though the rows above it are fewer or more, rather than whichever line is now as many
    // rows down as it was.
    [Test]
    public async Task ShownAnotherWayTheLineAtTheTopStays()
    {
        string[] patch =
        [
            "--- a/long.txt",
            "+++ b/long.txt",
            "@@ -7,12 +7,8 @@",
            " line 7",
            " line 8",
            " line 9",
            "-line 10",
            "-line 11",
            "-line 12",
            "-line 13",
            "-line 14",
            "-line 15",
            "+line ten",
            "+line eleven",
            " line 16",
            " line 17",
            " line 18",
            "@@ -37,7 +33,7 @@",
            " line 37",
            " line 38",
            " line 39",
            "-line 40",
            "+line forty",
            " line 41",
            " line 42",
            " line 43",
            ""
        ];
        string[] lines =
        [
            .. Enumerable.Range(1, 9).Select(_ => $"line {_}"),
            "line ten",
            "line eleven",
            .. Enumerable.Range(16, 24).Select(_ => $"line {_}"),
            "line forty",
            .. Enumerable.Range(41, 40).Select(_ => $"line {_}")
        ];
        using var stub = DiffSample.Stub((TextDiff) DiffParser.Parse(string.Join('\n', patch)), lines);
        using var view = await Shown(new(Unique(), new("long.txt", null, GitChange.Modified)));
        view.Height = 120;
        var canvas = view.Canvas;

        DiffRow Top() =>
            canvas.Rows[canvas.TopRow];

        // Under six lines deleted and the two added in their place, which side by side are four
        // rows fewer.
        var row = OldRow(canvas, 16);
        canvas.TopRow = row;
        await Assert.That(canvas.TopRow).IsEqualTo(row);
        view.SetSplit(true);
        await Assert.That(Top().Before?.OldNumber).IsEqualTo(16);
        view.SetSplit(false);
        await Assert.That(canvas.TopRow).IsEqualTo(row);

        // An added line, which side by side is beside a deleted one, rows further up.
        canvas.TopRow = Row(canvas, "line eleven");
        view.SetSplit(true);
        await Assert.That(Top().After?.Content).IsEqualTo("line eleven");
        view.SetSplit(false);
        await Assert.That(Top().Before?.OldNumber).IsEqualTo(11);

        // In the second hunk: expanded whole, the lines above the first and between the two come
        // above it, and go again.
        row = OldRow(canvas, 39);
        canvas.TopRow = row;
        await Assert.That(canvas.TopRow).IsEqualTo(row);
        canvas.ExpandWhole();
        await Assert.That(canvas.Rows.Count).IsEqualTo(84);
        await Assert.That(Top().Before?.OldNumber).IsEqualTo(39);
        canvas.Collapse();
        await Assert.That(canvas.TopRow).IsEqualTo(row);

        // A line only the whole file shows: collapsed, the first shown after it.
        canvas.ExpandWhole();
        canvas.TopRow = OldRow(canvas, 30);
        canvas.Collapse();
        await Assert.That(Top().Before?.OldNumber).IsEqualTo(37);
    }

    // Wrapped, a match on a line down far into a long line is scrolled to, that line down
    // showing, though the line's first is above the top.
    [Test]
    public async Task FindsIntoAWrappedLine()
    {
        var prose = string.Join(' ', Enumerable.Repeat("The quick brown fox jumps over the lazy dog.", 40)) + " zebra";
        var diff = (TextDiff) DiffParser.Parse($"--- a/notes.md\n+++ b/notes.md\n@@ -1,2 +1,2 @@\n-x\n+{prose}\n after\n");
        using var stub = DiffSample.Stub(diff, [prose, "after"]);
        using var view = await Shown(new(Unique(), new("notes.md", null, GitChange.Modified)), new() { DiffWrap = true });
        view.Height = 160;
        var canvas = view.Canvas;
        var row = Row(canvas, prose);

        canvas.Find("zebra", matchCase: false);

        var match = canvas.Matches.Single();
        var point = canvas.PointOf(new(row, match.Start), right: false);
        await Assert.That(point.Y).IsGreaterThanOrEqualTo(0);
        await Assert.That(point.Y).IsLessThan(canvas.ClientSize.Height);
        await Assert.That(canvas.PointOf(new(row, 0), right: false).Y).IsLessThan(0);
    }

    static IEnumerable<Control> Descendants(Control control) =>
        control.Controls
            .Cast<Control>()
            .SelectMany(_ => Descendants(_).Prepend(_));

    const int mouseMove = 0x0200;
    const int leftButtonDown = 0x0201;
    const int leftButtonUp = 0x0202;
    const int leftButtonDoubleClick = 0x0203;
    const int mouseWheel = 0x020A;
    const int mouseHorizontalWheel = 0x020E;

    // The wheel turned, or the touchpad swept, by delta, as many times, over the middle.
    static void Wheel(DiffCanvas canvas, int message, int delta, int times = 1)
    {
        var point = canvas.PointToScreen(new(canvas.Width / 2, canvas.Height / 2));
        for (var i = 0; i < times; i++)
        {
            NativeMethods.SendMessage(canvas.Handle, message, delta << 16, (point.Y << 16) | (point.X & 0xFFFF));
        }
    }

    // The row a line is drawn on, one above the other.
    static int Row(DiffCanvas canvas, string content) =>
        canvas.Rows.ToList().FindIndex(_ => (_.After ?? _.Before)?.Content == content);

    // The row of a line of the last commit's file.
    static int OldRow(DiffCanvas canvas, int number) =>
        canvas.Rows.ToList().FindIndex(_ => _.Before?.OldNumber == number);

    // Where a row's numbers are, to click or drag down.
    static Point Numbers(DiffCanvas canvas, int row) =>
        new(4, canvas.PointOf(new(row, 0), right: false).Y);

    // The button held for all but its letting go, as a drag has it, unless not held at all.
    static void Press(DiffCanvas canvas, int message, Point point, bool held = true)
    {
        var buttons = 0;
        if (held &&
            message != leftButtonUp)
        {
            buttons = 1;
        }

        NativeMethods.SendMessage(canvas.Handle, message, buttons, (point.Y << 16) | (point.X & 0xFFFF));
    }

    // As GitHub Desktop says it of a diff with nothing in it.
    [Test]
    public Task EmptyMessages()
    {
        (string File, Change Change, bool HideWhitespace)[] files =
        [
            ("new, and empty", new("a", null, GitChange.Untracked), false),
            ("renamed only", new("a", "b", GitChange.Renamed), false),
            ("modified, whitespace hidden", new("a", null, GitChange.Modified), true),
            ("modified, whitespace shown", new("a", null, GitChange.Modified), false)
        ];

        return Verify(files.ToDictionary(_ => _.File, _ => Message(_.Change, _.HideWhitespace)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  new, and empty: {
                    text: The file is empty.
                  },
                  renamed only: {
                    text: The file was renamed but not changed.
                  },
                  modified, whitespace hidden: {
                    text: Only whitespace changes found.,
                    button: Show whitespace changes
                  },
                  modified, whitespace shown: {
                    text: No content changes found.
                  }
                }
                """);

        static object Message(Change file, bool hideWhitespace)
        {
            var (text, button) = DiffView.EmptyMessage(file, hideWhitespace);
            return new
            {
                text,
                button
            };
        }
    }

    // Too big to show straight away: said, and shown when asked.
    [Test]
    public async Task Large()
    {
        using var stub = DiffSample.Stub(new LargeDiff(DiffSample.Patch));
        using var view = await Shown(new(Unique(), DiffSample.File));

        await Assert.That(view.MessageText).IsEqualTo("This diff is too big to show straight away.");
    }

    // Asked to show a diff too big to show straight away while another file, asked for since, is
    // still being read: nothing changes, and the other shows once read. The patch is the first
    // file's: shown for the other, it was the first's diff under the other's name, its lines
    // picked as the other's, and what was read of the other thrown away.
    [Test]
    public async Task ShowingALargeDiffAnywayWaitsForAFileAskedForSince()
    {
        var repo = Unique();
        var other = new DiffSource(repo, new("other.bin", null, GitChange.Modified));
        using var gate = new ManualResetEventSlim();
        var read = DiffView.Read;
        DiffView.Read = (file, _, _, _) =>
        {
            if (file.SameFile(other))
            {
                gate.Wait(TimeSpan.FromSeconds(10));
                return new BinaryDiff();
            }

            return new LargeDiff(DiffSample.Patch);
        };
        try
        {
            using var view = await Shown(new(repo, DiffSample.File));
            view.Show(other);
            Descendants(view).OfType<AccentButton>().Single(_ => _.Text == "Show diff").PerformClick();
            gate.Set();
            await Read(view);

            await Assert.That(view.MessageText).IsEqualTo("This binary file has changed.");
        }
        finally
        {
            gate.Set();
            DiffView.Read = read;
        }
    }

    // What a view doesn't show it lets go of: an image's pictures once a text diff shows, and a
    // text diff's lines once an image, or something said instead, does. Kept, hidden, they
    // stayed till another of their kind was shown, 33 MB each of a 4K screenshot.
    [Test]
    public async Task WhatIsHiddenIsLetGoOf()
    {
        using var stub = DiffSample.Stub();
        var repo = Unique();
        var picture = new DiffSource(repo, new("picture.png", null, GitChange.Modified));
        using var view = await Shown(new(repo, DiffSample.File));
        var text = view.Canvas.Rows.Count;

        using (DiffSample.Stub(new ImageDiff(Png(), Png())))
        {
            view.Show(picture);
            await Read(view);
        }

        var image = (view.Images.HoldsImages, view.Canvas.Rows.Count);
        view.Show(new(repo, DiffSample.File));
        await Read(view);
        var textAgain = (view.Images.HoldsImages, view.Canvas.Rows.Count > 0);

        using (DiffSample.Stub(new BinaryDiff()))
        {
            view.Show(picture);
            await Read(view);
        }

        await Assert.That(text).IsGreaterThan(0);
        await Assert.That(image).IsEqualTo((true, 0));
        await Assert.That(textAgain).IsEqualTo((false, true));
        await Assert.That((view.MessageText, view.Canvas.Rows.Count)).IsEqualTo(("This binary file has changed.", 0));
    }

    // An image diff read again, for a change elsewhere in the repository say, keeps the picture
    // of each side whose file is as it was, rather than reading it again, which took as long as
    // the first time, on the UI thread. A side whose file has changed is read.
    [Test]
    public async Task AnImageReadAgainKeepsWhatIsTheSame()
    {
        var picture = new DiffSource(Unique(), new("picture.png", null, GitChange.Modified));
        using var stub = DiffSample.Stub(new ImageDiff(Png(), Png(60)));
        using var view = await Shown(picture);
        var first = view.Images.Shown;

        using (DiffSample.Stub(new ImageDiff(Png(), Png(60))))
        {
            view.Show(picture);
            await Read(view);
        }

        var same = view.Images.Shown;
        using (DiffSample.Stub(new ImageDiff(Png(), Png(80))))
        {
            view.Show(picture);
            await Read(view);
        }

        var changed = view.Images.Shown;

        await Assert.That(same.Before).IsSameReferenceAs(first.Before);
        await Assert.That(same.After).IsSameReferenceAs(first.After);
        await Assert.That(changed.Before).IsSameReferenceAs(first.Before);
        await Assert.That(changed.After).IsNotSameReferenceAs(first.After);
        await Assert.That(changed.After!.Image.Width).IsEqualTo(80);
    }

    // A right-click copies the picture on its side of the middle: as it was on the left, as it
    // is on the right. On the clipboard as a PNG, still see-through where it was, as a bitmap,
    // and as the file it is, under its own name, a renamed one's as it was called then.
    [Test]
    public async Task CopyingEitherPicture()
    {
        var (old, current) = (Png(), Png(60));
        using var stub = DiffSample.Stub(new ImageDiff(old, current));
        using var view = await Shown(new(Unique(), new("images/logo.png", "art/emblem.png", GitChange.Renamed)));
        using var copies = new Copies();
        var images = view.Images;

        CopyAt(images, images.Width / 4, images.Width * 3 / 4);

        await Assert.That(copies.Pictures).IsEquivalentTo(["bitmap 40x30, PNG 40x30, alpha 0", "bitmap 60x30, PNG 60x30, alpha 0"], CollectionOrdering.Matching);
        await Assert.That(copies.Files.Select(_ => Path.GetFileName(_))).IsEquivalentTo(["emblem.png", "logo.png"], CollectionOrdering.Matching);
        await Assert.That(copies.Files.All(_ => _.StartsWith(ImageCopy.TempRoot, StringComparison.OrdinalIgnoreCase))).IsTrue();
        await Assert.That((await File.ReadAllBytesAsync(copies.Files[0])).SequenceEqual(old)).IsTrue();
        await Assert.That((await File.ReadAllBytesAsync(copies.Files[1])).SequenceEqual(current)).IsTrue();
    }

    // One added or deleted shows alone, and is the one copied whichever side of the middle is
    // right-clicked. With no picture showing there is nothing to copy, and no menu.
    [Test]
    public async Task CopyingAPictureAlone()
    {
        var repo = Unique();
        var picture = new DiffSource(repo, new("picture.png", null, GitChange.Modified));
        using var stub = DiffSample.Stub(new ImageDiff(null, Png(60)));
        using var view = await Shown(picture);
        using var copies = new Copies();
        var images = view.Images;
        CopyAt(images, images.Width / 4);

        using (DiffSample.Stub(new ImageDiff(Png(), null)))
        {
            view.Show(picture);
            await Read(view);
            CopyAt(images, images.Width * 3 / 4);
        }

        using (DiffSample.Stub())
        {
            view.Show(new(repo, DiffSample.File));
            await Read(view);
        }

        await Assert.That(copies.Pictures).IsEquivalentTo(["bitmap 60x30, PNG 60x30, alpha 0", "bitmap 40x30, PNG 40x30, alpha 0"], CollectionOrdering.Matching);
        await Assert.That(copies.Files.Select(_ => Path.GetFileName(_))).IsEquivalentTo(["picture.png", "picture.png"], CollectionOrdering.Matching);
        await Assert.That(images.MenuCommands(new(images.Width / 4, images.Height / 2))).IsEmpty();
    }

    // Stands in for the clipboard, and has the files of the pictures copied written to a folder
    // of its own, till disposed. What each copy put on the clipboard: the bitmap's size, and the
    // PNG's, with how see-through its first pixel is; and where the file is.
    sealed class Copies : IDisposable
    {
        Action<DataObject> setClipboard = ImageCopy.SetClipboard;
        string tempRoot = ImageCopy.TempRoot;
        CodeCommandsTests.Scratch scratch = new();

        public List<string> Pictures { get; } = [];

        public List<string> Files { get; } = [];

        public Copies()
        {
            ImageCopy.TempRoot = scratch.At("Images");
            ImageCopy.SetClipboard = data =>
            {
                var bitmap = data.GetImage()!;
                data.TryGetData<MemoryStream>("PNG", false, out var stream);
                using var png = new Bitmap(stream!);
                Pictures.Add($"bitmap {bitmap.Width}x{bitmap.Height}, PNG {png.Width}x{png.Height}, alpha {png.GetPixel(0, 0).A}");
                Files.AddRange(data.GetFileDropList().Cast<string>());
            };
        }

        public void Dispose()
        {
            ImageCopy.SetClipboard = setClipboard;
            ImageCopy.TempRoot = tempRoot;
            scratch.Dispose();
        }
    }

    // Copy image, from a right-click at each place across the pictures.
    static void CopyAt(ImageDiffView images, params int[] across)
    {
        foreach (var x in across)
        {
            images
                .MenuCommands(new(x, images.Height / 2))
                .Single(_ => _?.Text == "Copy image")!
                .Action();
        }
    }

    static byte[] Png(int width = 40)
    {
        using var bitmap = new Bitmap(width, 30);
        using var stream = new MemoryStream();
        bitmap.Save(stream, ImageFormat.Png);
        return stream.ToArray();
    }

    static string Unique() =>
        $@"C:\Repos\{Guid.NewGuid():N}";

    static async Task<DiffView> Shown(DiffSource source, Settings? settings = null)
    {
        var view = new DiffView(settings ?? new())
        {
            Size = new(800, 400)
        };
        view.CreateControl();
        view.Show(source);
        await Read(view);
        return view;
    }

    static async Task Read(DiffView view)
    {
        await Pump.Until(() => view.Reading.IsCompleted);
        await view.Reading;
    }
}
