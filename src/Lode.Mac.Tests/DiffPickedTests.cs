/// <summary>
/// Several lines of a diff at once: dragged over or picked with Shift, then ticked, unticked,
/// copied and discarded together, and ticks dragged down.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class DiffPickedTests
{
    [Test]
    public async Task SpaceUnticksTheLinesDraggedOverAndTicksThemAgain()
    {
        using var window = await Shown(TestWindow.Open());

        Drag(window, window.Find("    line 31"), window.Find("line 32"));
        window.Key(KeyCodes.Space);

        await Assert.That(window.Diff()).Contains("  [ ]  30  +      line 31\n  [ ]  31  +  line 32");
        await Assert.That(window.Diff()).Contains("  [checkmark]  2  +  line two");

        window.Key(KeyCodes.Space);
        await Assert.That(window.Diff()).DoesNotContain("[ ]");
    }

    [Test]
    public async Task ShiftPicksTheRunToTheLineClicked()
    {
        using var window = await Shown(TestWindow.Open());

        window.Click("line 1");
        window.Click("line two", modifiers: InputModifiers.Shift);
        window.Key(KeyCodes.Space);

        await Assert.That(window.Diff()).Contains("  [ ]  2  -  line 2\n  [ ]  2  +  line two\n");
        await Assert.That(window.Diff()).Contains("  [checkmark]  21  -  line 21");
    }

    [Test]
    public async Task ShiftWithAnArrowTakesTheRunFurther()
    {
        using var window = await Shown(TestWindow.Open());

        window.Click("line 2");
        window.Key(KeyCodes.Down, InputModifiers.Shift);
        window.Key(KeyCodes.Space);
        await Assert.That(window.Diff()).Contains("  [ ]  2  -  line 2\n  [ ]  2  +  line two\n");

        window.Key(KeyCodes.Up, InputModifiers.Shift);
        window.Key(KeyCodes.Space);
        await Assert.That(window.Diff()).Contains("  [checkmark]  2  -  line 2\n  [ ]  2  +  line two\n");
    }

    [Test]
    public async Task ATickDraggedDownLeavesEachLinePassedAsTheFirst()
    {
        using var window = await Shown(TestWindow.Open());
        var from = DiffViewTests.Tick(window, "    line 31");
        var to = DiffViewTests.Tick(window, "line 32");

        window.ClickAt(from);
        await Assert.That(window.Diff()).Contains("  [ ]  30  +      line 31\n  [checkmark]  31  +  line 32");

        Move(window, to);
        await Assert.That(window.Diff()).Contains("  [ ]  30  +      line 31\n  [ ]  31  +  line 32");

        // Taken back up, the line come back over is as it was.
        Move(window, from);
        await Assert.That(window.Diff()).Contains("  [ ]  30  +      line 31\n  [checkmark]  31  +  line 32");
        window.Browser.Handle(new(InputKind.MouseUp, X: from.X, Y: from.Y));

        // Let go, nothing more is ticked by the pointer.
        Move(window, to);
        await Assert.That(window.Diff()).Contains("  [ ]  30  +      line 31\n  [checkmark]  31  +  line 32");
    }

    [Test]
    public async Task ATickOnOneOfSeveralLinesPickedIsForThemAll()
    {
        using var window = await Shown(TestWindow.Open());
        Drag(window, window.Find("line 2"), window.Find("line two"));

        window.ClickAt(DiffViewTests.Tick(window, "line two"));

        await Assert.That(window.Diff()).Contains("  [ ]  2  -  line 2\n  [ ]  2  +  line two\n");
    }

    [Test]
    public async Task LinesPickedAreCommittedWithoutTheRest()
    {
        using var window = TestWindow.Open();
        var repo = await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.ClickAt(ChangesPaneTests.Tick(window, "poem.txt"));

        Drag(window, window.Find("line 2"), window.Find("line two"));
        window.Key(KeyCodes.Space);
        window.Click("Summary (required)");
        window.Type("The second line");
        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("show", "--format=%s", "--unified=0", "HEAD")).EndsWith("-line 2\n+line two");
    }

    [Test]
    public async Task TheMenuOfSeveralLinesIsForThemAll()
    {
        using var window = await Shown(TestWindow.Open());
        Drag(window, window.Find("    line 31"), window.Find("line 32"));

        window.Head.MenuAnswers.Enqueue(6);
        window.RightClick("line 32");
        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: Copy Lines | - | Tick 2 Lines (greyed) | Untick 2 Lines | - | Discard 2 Lines…");
        await Assert.That(window.Diff()).Contains("  [ ]  30  +      line 31\n  [ ]  31  +  line 32");

        window.Head.MenuAnswers.Enqueue(5);
        window.RightClick("line 32");
        await Assert.That(window.Diff()).DoesNotContain("[ ]");

        window.Head.MenuAnswers.Enqueue(4);
        window.RightClick("line 32");
        await Assert.That(window.Head.Copied).IsEqualTo("\tline 31\nline 32");
    }

    [Test]
    public async Task SeveralLinesAreDiscardedTogether()
    {
        using var window = TestWindow.Open();
        var repo = await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        Drag(window, window.Find("    line 31"), window.Find("line 32"));
        window.Head.MenuAnswers.Enqueue(7);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClick("line 32");
        await window.GitDone();

        await Assert.That(window.Head.Log).Contains("ask: Discard 2 lines in poem.txt?");
        await Assert.That(await repo.Read("poem.txt")).EndsWith("line 29\nline 30\n");
        await Assert.That(await repo.Read("poem.txt")).Contains("line two");
    }

    [Test]
    public async Task CopyInTheMenuBarCopiesTheLinesPicked()
    {
        using var window = await Shown(TestWindow.Open());
        Drag(window, window.Find("line 2"), window.Find("line two"));

        window.Browser.Handle(new(InputKind.Command, MenuEntry.Copy));

        await Assert.That(window.Head.Copied).IsEqualTo("line 2\nline two");
    }

    [Test]
    public async Task SideBySideARunTakesBothSides()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffSplit = true;
        await Shown(window);

        // The one row of it is the side clicked's.
        window.Click("line two");
        window.Key(KeyCodes.Space);
        await Assert.That(window.Diff()).Contains("[checkmark]  2  -  line 2  [ ]  2  +  line two");

        window.Click("line 1");
        window.Click("line two", modifiers: InputModifiers.Shift);
        window.Key(KeyCodes.Space);
        await Assert.That(window.Diff()).Contains("[checkmark]  2  -  line 2  [checkmark]  2  +  line two");
        window.Key(KeyCodes.Space);
        await Assert.That(window.Diff()).Contains("[ ]  2  -  line 2  [ ]  2  +  line two");
    }

    // Dragged past the bottom, the rows are scrolled to what is there.
    [Test]
    public async Task ADragPastTheBottomScrolls()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("long.txt", string.Join('\n', Enumerable.Range(1, 200).Select(_ => $"row {_}")) + "\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("long.txt", last: true);
        var from = window.Find("row 1");

        window.ClickAt(from);
        for (var i = 0; i < 5; i++)
        {
            Move(window, new(from.X, window.Browser.DiffBounds.Bottom + 40));
        }

        await Assert.That(window.Diff().Split('\n')[1]).IsEqualTo("  [checkmark]  5  +  row 5");
    }

    static async Task<TestWindow> Shown(TestWindow window)
    {
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        return window;
    }

    static void Drag(TestWindow window, PointF from, PointF to)
    {
        window.ClickAt(from);
        Move(window, to);
        window.Browser.Handle(new(InputKind.MouseUp, X: to.X, Y: to.Y));
    }

    static void Move(TestWindow window, PointF to)
    {
        window.Browser.Draw();
        window.Browser.Handle(new(InputKind.MouseDragged, X: to.X, Y: to.Y));
    }
}
