/// <summary>
/// Find in the diff shown: the bar Command and F opens over it, every match in its rows, the
/// one gone to, and the diff scrolled to it, down and across. And a long line taken across by
/// two fingers. Of a repository made for the test, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class DiffFindTests
{
    [Test]
    public async Task OverADiffTheSearchKeyOpensItsFindBar()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);

        // With no diff, it is the folder that is searched.
        window.Run(Browser.Command.Search);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Search);
        window.Key(KeyCodes.Escape);

        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);

        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.DiffFind);
        await Assert.That(window.Diff().Split('\n')[1]).IsEqualTo("  [magnifyingglass]  Find in diff  Aa  [chevron.up]  [chevron.down]  [xmark]");
        await Assert.That(window.Diff().Split('\n')[2]).IsEqualTo("  [checkmark]  @@ -1,5 +1,5 @@");
    }

    [Test]
    public async Task WhatIsTypedIsFoundInEveryRowAndTheFirstMatchGoneTo()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);

        window.Type("LINE 2");

        // The deleted second line, and every line in the twenties that shows: in any case.
        var (matches, current) = window.Browser.DiffMatches;
        await Assert.That(matches.Select(_ => _.Row)).IsEquivalentTo([2, 10, 11, 12, 13, 14, 16, 17]);
        await Assert.That(matches.All(_ => _ is {Start: 0, End: 6, Right: false})).IsTrue();
        await Assert.That(current).IsEqualTo(0);
        await Assert.That(window.Diff().Split('\n')[1]).IsEqualTo("  [magnifyingglass]  Aa  [chevron.up]  [chevron.down]  1 of 8  [xmark]");
    }

    [Test]
    public async Task EachMatchIsLitBehindItAndTheOneGoneToMore()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("ne 2");

        var items = window.Browser.Draw().Items;
        var character = window.Head.Width("0", FontRole.Mono);
        var first = items.Single(_ => _.Text == "line 2" && _.Font == FontRole.Mono).Bounds;
        var lit = items.Single(_ => _.Kind == ItemKind.Fill && _.Color == 0xFFFFD33D).Bounds;
        await Assert.That(lit.X).IsEqualTo(first.X + character * 2).Within(0.01f);
        await Assert.That(lit.Width).IsEqualTo(character * 4).Within(0.01f);
        await Assert.That(lit.Y).IsEqualTo(first.Y);
        await Assert.That(items.Count(_ => _.Kind == ItemKind.Fill && _.Color == 0xFFFFF5B1)).IsEqualTo(7);
    }

    [Test]
    public async Task ReturnGoesToTheNextMatchAndWithShiftToTheOneBeforeRoundTheEnds()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("line 2");

        window.Key(KeyCodes.Return);
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(1);
        await Assert.That(window.Diff()).Contains("  2 of 8  ");

        window.Key(KeyCodes.Return, InputModifiers.Shift);
        window.Key(KeyCodes.Return, InputModifiers.Shift);
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(7);

        window.Key(KeyCodes.Return);
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(0);

        // The buttons do as the keys, and leave the keyboard in the box.
        window.ClickAt(InBar(window, "chevron.down"));
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(1);
        window.ClickAt(InBar(window, "chevron.up"));
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(0);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.DiffFind);
    }

    [Test]
    public async Task NextMatchAndPreviousMatchAreTheDiffsWhileOneIsShown()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        // With nothing looked for yet, the bar is opened to say what.
        window.Run(Browser.Command.FindNext);
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.DiffFind);

        window.Type("line 2");
        window.Run(Browser.Command.FindNext);
        window.Run(Browser.Command.FindNext);
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(2);

        window.Run(Browser.Command.FindPrevious);
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(1);
    }

    [Test]
    public async Task InTheCaseTypedOnlyThatCaseIsFound()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("LINE T");
        await Assert.That(window.Browser.DiffMatches.Matches.Count).IsEqualTo(1);

        window.Click("Aa");

        await Assert.That(window.Browser.DiffMatches.Matches.Count).IsEqualTo(0);
        await Assert.That(window.Diff()).Contains("  No matches  ");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.DiffFind);

        window.Click("Aa");
        await Assert.That(window.Diff()).Contains("  1 of 1  ");
    }

    [Test]
    public async Task EscapeClosesTheBarAndThenTheDiff()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("line 2");

        window.Key(KeyCodes.Escape);

        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Diff()).DoesNotContain("magnifyingglass");
        await Assert.That(window.Browser.DiffMatches.Matches.Count).IsEqualTo(0);
        await Assert.That(window.Browser.ShowingDiff).IsTrue();

        window.Key(KeyCodes.Escape);
        await Assert.That(window.Browser.ShowingDiff).IsFalse();
    }

    [Test]
    public async Task WithTheKeyboardOnTheRowsEscapeStillClosesTheBarFirst()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("line 2");
        window.Click("line 19");
        await Assert.That(window.Browser.TypingIn).IsEqualTo(Browser.Typing.Rows);
        await Assert.That(window.Diff()).Contains("  1 of 8  ");

        window.Key(KeyCodes.Escape);
        await Assert.That(window.Diff()).DoesNotContain("magnifyingglass");
        await Assert.That(window.Browser.ShowingDiff).IsTrue();
    }

    [Test]
    public async Task TheBarsCrossClosesIt()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);

        window.ClickAt(InBar(window, "xmark"));

        await Assert.That(window.Diff()).DoesNotContain("magnifyingglass");
        await Assert.That(window.Browser.ShowingDiff).IsTrue();
    }

    [Test]
    public async Task AMatchOutOfViewIsScrolledToDownAndAcross()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var lines = Enumerable.Range(1, 200).Select(_ => $"row {_}").ToList();
        lines[149] = $"{new string('x', 300)} needle and more of the line after it";
        await repo.Write("long.txt", string.Join('\n', lines) + "\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("long.txt", last: true);
        window.Run(Browser.Command.Search);

        window.Type("needle");

        // Its row in view, and its characters: cut to what fits, the line is drawn from a
        // column that has the match in it.
        var drawn = window.Browser.Draw().Items.Single(_ => _.Font == FontRole.Mono && _.Text.Contains("needle"));
        await Assert.That(drawn.Text.Length).IsLessThan(200);
        await Assert.That(window.Diff()).Contains("  1 of 1  ");

        // One that shows from the start has the lines back at their start.
        window.Key(KeyCodes.Delete, InputModifiers.Command);
        window.Type("row 190");
        await Assert.That(window.Diff()).Contains("  +  row 190\n");
    }

    [Test]
    public async Task SideBySideEachSideHasItsOwnMatchesAndALineOnBothIsCountedOnce()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffSplit = true;
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);

        window.Type("line");

        // The row of the line that changed has one on each side, the old side's first.
        var matches = window.Browser.DiffMatches.Matches;
        await Assert.That(matches.Where(_ => _.Row == 2).Select(_ => _.Right)).IsEquivalentTo([false, true]);
        await Assert.That(matches.Count(_ => _.Row == 1)).IsEqualTo(1);

        // And the one on both is lit on both.
        var items = window.Browser.Draw().Items;
        var first = items.First(_ => _.Text == "line 1" && _.Font == FontRole.Mono).Bounds;
        await Assert.That(items.Count(_ => _.Kind == ItemKind.Fill && _.Bounds.Y == first.Y && _.Color is 0xFFFFD33D or 0xFFFFF5B1)).IsEqualTo(2);
    }

    [Test]
    public async Task TheMatchGoneToIsStillTheSameLinesOnceMoreOfTheFileIsShown()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("line 2");
        window.Key(KeyCodes.Return);
        window.Key(KeyCodes.Return);
        await Assert.That(window.Diff()).Contains("  3 of 8  ");

        // The lines between the first two hunks: none of them has a match, and a heading goes.
        window.Click("arrow.up.and.down");

        var (matches, current) = window.Browser.DiffMatches;
        await Assert.That(matches.Count).IsEqualTo(8);
        await Assert.That(current).IsEqualTo(2);

        // The whole file has every line in the twenties.
        window.Head.MenuAnswers.Enqueue(4);
        window.Click("ellipsis.circle");
        await Assert.That(window.Browser.DiffMatches.Matches.Count).IsEqualTo(11);
        await Assert.That(window.Browser.DiffMatches.Current).IsEqualTo(2);
    }

    [Test]
    public async Task WhatWasLookedForIsStillLookedForInTheNextDiff()
    {
        using var window = TestWindow.Open();
        var repo = await DiffViewTests.Edited(window);
        await repo.Write("other.txt", "a line\nanother line\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Run(Browser.Command.Search);
        window.Type("another");
        await Assert.That(window.Diff()).Contains("  No matches  ");

        window.Click("other.txt", last: true);

        await Assert.That(window.Browser.DiffMatches.Matches.Count).IsEqualTo(1);
        await Assert.That(window.Diff()).Contains("  1 match  ");
    }

    [Test]
    public async Task TwoFingersAcrossTakeALongLineAcross()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var words = string.Join(' ', Enumerable.Range(1, 80).Select(_ => $"word{_:00}"));
        await repo.Write("poem.txt", $"short\n{words}\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        var bounds = window.Browser.DiffBounds;
        var over = new PointF(bounds.X + bounds.Width / 2, bounds.Y + bounds.Height / 2);
        var character = window.Head.Width("0", FontRole.Mono);

        // Points add up to columns: seven of them, then seven more.
        window.Browser.Handle(new(InputKind.WheelAcross, X: over.X, Y: over.Y, Amount: character * 3.5f, Precise: true));
        await Assert.That(Long(window)).StartsWith("d01 word02");
        window.Browser.Handle(new(InputKind.WheelAcross, X: over.X, Y: over.Y, Amount: character * 3.5f, Precise: true));
        await Assert.That(Long(window)).StartsWith("word02 word03");

        // Back, and no further than the start.
        window.Browser.Handle(new(InputKind.WheelAcross, X: over.X, Y: over.Y, Amount: -character * 400, Precise: true));
        await Assert.That(Long(window)).StartsWith("word01 word02");

        // A wheel's line is a row's worth of points.
        window.Browser.Handle(new(InputKind.WheelAcross, X: over.X, Y: over.Y, Amount: 1));
        await Assert.That(Long(window)).DoesNotStartWith("word01");

        // Nothing of it over anything but the diff.
        var before = Long(window);
        window.Browser.Handle(new(InputKind.WheelAcross, X: 20, Y: bounds.Y + 40, Amount: 400, Precise: true));
        await Assert.That(Long(window)).IsEqualTo(before);
    }

    [Test]
    public async Task TheFindBarOverTheWindow()
    {
        using var window = TestWindow.Open();
        await DiffShownTests.Program(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);
        window.Run(Browser.Command.Search);
        window.Type("name");
        window.Key(KeyCodes.Return);

        await Verify(window.Svg(), "svg");
    }

    // Where a button of the find bar is: the bar is the first thing under the diff's own.
    static PointF InBar(TestWindow window, string symbol)
    {
        var bounds = window.Browser.DiffBounds;
        var button = window.Browser.Draw().Items.Single(_ =>
            _.Kind == ItemKind.Symbol &&
            _.Text == symbol &&
            bounds.Contains(_.Bounds) &&
            _.Bounds.Y > bounds.Y + 30 &&
            _.Bounds.Bottom < bounds.Y + 64).Bounds;
        return new(button.X + button.Width / 2, button.Y + button.Height / 2);
    }

    // The long line of the diff, as it is drawn.
    static string Long(TestWindow window) =>
        window.Browser.Draw().Items.Single(_ => _.Font == FontRole.Mono && _.Text.Contains("word0") && _.Text.Length > 20).Text;
}
