/// <summary>
/// How a diff is shown: its code in the colours of its language, changes in whitespace alone
/// left out, the old file beside the new, more of the file around its hunks, and a long line
/// taken across. Of a repository made for the test, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class DiffShownTests
{
    const string options = "menu: Hide Whitespace Changes | - | Unified (ticked) | Side by Side | - | Show the Whole File | Show Only the Changes (greyed)";

    [Test]
    public async Task CodeIsInTheColoursOfItsLanguage()
    {
        using var window = TestWindow.Open();
        await Code(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("app.cs", last: true);

        var items = window.Browser.Draw().Items;
        await Assert.That(Colour(items, "static string")).IsEqualTo(0xFFD73A49u);
        await Assert.That(Colour(items, "\"two\"")).IsEqualTo(0xFF032F62u);
        await Assert.That(Colour(items, "// renamed")).IsEqualTo(0xFF6A737Du);

        // Each run is where the characters before it put it, so the line reads as it is.
        await Assert.That(window.Diff()).Contains("  [checkmark]  3  +  static string Name() => \"two\"; // renamed\n");
        var character = window.Head.Width("0", FontRole.Mono);
        var keyword = items.Last(_ => _.Text == "static string" && _.Font == FontRole.Mono).Bounds;
        var comment = items.Single(_ => _.Text == "// renamed").Bounds;
        await Assert.That((comment.X - keyword.X) / character).IsEqualTo(31f).Within(0.01f);
    }

    [Test]
    public async Task InDarkTheColoursAreThoseOfDark()
    {
        using var window = TestWindow.Open();
        window.Settings.Theme = Theme.Dark;
        await Code(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("app.cs", last: true);

        var items = window.Browser.Draw().Items;

        await Assert.That(Colour(items, "static string")).IsEqualTo(0xFFF97583u);
        await Assert.That(Colour(items, "// renamed")).IsEqualTo(0xFF959DA5u);
    }

    [Test]
    public async Task AFileOfNoLanguageIsOneColour()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        var items = window.Browser.Draw().Items;

        await Assert.That(Colour(items, "line two")).IsEqualTo(Palette.Light.Text);
    }

    // Where a run of it starts can't be told from how many characters are before it.
    [Test]
    public async Task ALineWithCharactersWiderThanAColumnIsOneColour()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Commit("app.cs", "class App;\n", "An app");
        await repo.Write("app.cs", "class App; // 日本語\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("app.cs", last: true);

        var items = window.Browser.Draw().Items;

        await Assert.That(Colour(items, "class App; // 日本語")).IsEqualTo(Palette.Light.Text);
    }

    [Test]
    public async Task TheButtonInTheBarOffersHowItIsShown()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.Click("ellipsis.circle");

        await Assert.That(window.Head.Log).IsEquivalentTo([options]);
    }

    [Test]
    public async Task HidingWhitespaceChangesLeavesThemOutAndNoLineIsPicked()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Commit("poem.txt", "one\ntwo\nthree\n", "A poem");
        await repo.Write("poem.txt", "one\n    two\nthird\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        await Assert.That(window.Diff()).Contains("  [checkmark]  2  +      two\n");

        window.Head.MenuAnswers.Enqueue(1);
        window.Click("ellipsis.circle");

        await Assert.That(window.Settings.DiffHideWhitespace).IsTrue();
        await Assert.That(window.Diff()).IsEqualTo(
            """
                  M  poem.txt  +1  −1  [ellipsis.circle]  [xmark]
                  Lines can’t be picked with whitespace changes hidden.
                  @@ -1,3 +1,3 @@
                  1  1  one
                  2  2      two
                  3  -  three
                  3  +  third
                """.Replace("\r\n", "\n"));

        // Nothing of it is discarded either: the lines shown are not the patch git made.
        window.Head.Log.Clear();
        window.RightClick("third");
        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy Line | - | Discard Added Line… (greyed) | Discard Hunk… (greyed)"]);

        // Shown again, the lines are picked as they were.
        window.Head.MenuAnswers.Enqueue(1);
        window.Click("ellipsis.circle");
        await Assert.That(window.Settings.DiffHideWhitespace).IsFalse();
        await Assert.That(window.Diff()).Contains("  [checkmark]  2  +      two\n");
        await Assert.That(window.Diff()).DoesNotContain("whitespace");
    }

    [Test]
    public async Task ACommitsDiffSaysNothingOfPickingWithWhitespaceHidden()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffHideWhitespace = true;
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowHistory);
        window.Click("A poem");
        window.Click("poem.txt", last: true);

        await Assert.That(window.Diff()).DoesNotContain("whitespace");
        await Assert.That(window.Diff()).Contains("  1  +  line 1\n");
    }

    [Test]
    public async Task SideBySideHasTheOldBesideTheNew()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.Head.MenuAnswers.Enqueue(3);
        window.Click("ellipsis.circle");

        await Assert.That(window.Settings.DiffSplit).IsTrue();
        var lines = window.Diff().Split('\n');
        await Assert.That(lines[1]).IsEqualTo("  [checkmark]  @@ -1,5 +1,5 @@");
        await Assert.That(lines[2]).IsEqualTo("  1  line 1  1  line 1");

        // A line changed is one row: as it was on the left, as it is on the right.
        await Assert.That(lines[3]).IsEqualTo("  [checkmark]  2  -  line 2  [checkmark]  2  +  line two");

        // One deleted, or added, has nothing beside it.
        await Assert.That(window.Diff()).Contains("\n  [checkmark]  21  -  line 21\n");
        await Assert.That(window.Diff()).Contains("\n  [checkmark]  31  +  line 32");

        // Each half is as wide as the other, the new one starting where the old ends.
        var items = window.Browser.Draw().Items;
        var bounds = window.Browser.DiffBounds;
        var was = items.Single(_ => _.Text == "line 2" && _.Font == FontRole.Mono).Bounds;
        var now = items.Single(_ => _.Text == "line two" && _.Font == FontRole.Mono).Bounds;
        await Assert.That(now.X - was.X).IsEqualTo((bounds.Width - window.Head.ScrollerWidth) / 2).Within(8f);

        // The menu says so the next time.
        window.Head.Log.Clear();
        window.Click("ellipsis.circle");
        await Assert.That(window.Head.Log[0]).Contains("| Unified | Side by Side (ticked) |");
    }

    [Test]
    public async Task SideBySideEachSideOfARowIsPickedOnItsOwn()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffSplit = true;
        var repo = await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        var draft = CommitDrafts.Of(repo.Folder);

        // The box of the old half leaves the deleted line out, and the new half's is as it was.
        window.ClickAt(DiffViewTests.Tick(window, "line 2"));
        await Assert.That(window.Diff()).Contains("\n  [ ]  2  -  line 2  [checkmark]  2  +  line two\n");

        var half = (window.Browser.DiffBounds.Width - window.Head.ScrollerWidth) / 2;
        var tick = DiffViewTests.Tick(window, "line 2");
        window.ClickAt(new(tick.X + half, tick.Y));
        await Assert.That(window.Diff()).Contains("\n  [ ]  2  -  line 2  [ ]  2  +  line two\n");
        await Assert.That(draft.Picks.ContainsKey("poem.txt")).IsTrue();
    }

    [Test]
    public async Task SideBySideARowsMenuIsForTheSideClicked()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffSplit = true;
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.RightClick("line 2");
        window.RightClick("line two");

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Copy Line | - | Discard Deleted Line… | Discard Hunk…",
            "menu: Copy Line | - | Discard Added Line… | Discard Hunk…"
        ]);
    }

    [Test]
    public async Task ADiffLaidOutOneWayIsShownTheOtherOnceTheSettingChanges()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        // As another window's diff would change it.
        window.Settings.DiffSplit = true;

        await Assert.That(window.Diff()).Contains("\n  [checkmark]  2  -  line 2  [checkmark]  2  +  line two\n");
    }

    [Test]
    public async Task AnArrowShowsTheLinesBetweenTwoHunks()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        await Assert.That(Headings(window)).IsEqualTo(3);
        await Assert.That(window.Diff()).DoesNotContain("line 10");

        // The gap is short, so one arrow shows all of it, and the two hunks are one.
        window.Click("arrow.up.and.down");

        await Assert.That(Headings(window)).IsEqualTo(2);
        await Assert.That(window.Diff()).Contains("\n  5  5  line 5\n  6  6  line 6\n");
        await Assert.That(window.Diff()).Contains("\n  17  17  line 17\n  18  18  line 18\n");

        // What it brought in is no change: it has no box, and the boxes are as they were.
        await Assert.That(window.Diff()).Contains("\n  [checkmark]  2  -  line 2\n");
    }

    [Test]
    public async Task AboveTheFirstHunkAnArrowShowsTwentyLinesMore()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var lines = Enumerable.Range(1, 80).Select(_ => $"line {_}").ToList();
        await repo.Commit("poem.txt", string.Join('\n', lines) + "\n", "A poem");
        lines[59] = "line sixty";
        await repo.Write("poem.txt", string.Join('\n', lines) + "\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        await Assert.That(window.Diff()).Contains("  [checkmark]  [chevron.up]  @@ -57,7 +57,7 @@ line 56\n  57  57  line 57\n");

        window.Click("chevron.up");

        // The heading stays where it was, with the lines under it, so the top is as it was.
        await Assert.That(window.Diff()).Contains("  [checkmark]  [chevron.up]  @@ -37,27 +37,27 @@");
        await Assert.That(window.Diff()).Contains("\n  37  37  line 37\n");
        await Assert.That(window.Diff()).DoesNotContain("  36  36  line 36");

        // And under the last, one for the rest of the file.
        window.Key(KeyCodes.End);
        await Assert.That(window.Diff()).EndsWith("\n  63  63  line 63\n  [chevron.down]");
        window.Click("chevron.down");
        window.Key(KeyCodes.End);
        await Assert.That(window.Diff()).EndsWith("\n  80  80  line 80");
        await Assert.That(window.Diff()).DoesNotContain("[chevron.down]");
    }

    [Test]
    public async Task TheWholeFileIsShownAndThenOnlyItsChangesAgain()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.Head.MenuAnswers.Enqueue(4);
        window.Click("ellipsis.circle");

        await Assert.That(Headings(window)).IsEqualTo(1);
        await Assert.That(window.Diff()).Contains("\n  10  10  line 10\n");
        await Assert.That(window.Diff()).Contains("\n  25  24  line 25\n");

        window.Head.Log.Clear();
        window.Head.MenuAnswers.Enqueue(5);
        window.Click("ellipsis.circle");

        await Assert.That(window.Head.Log[0]).EndsWith("| Show the Whole File (greyed) | Show Only the Changes");
        await Assert.That(Headings(window)).IsEqualTo(3);
        await Assert.That(window.Diff()).DoesNotContain("line 10");
    }

    [Test]
    public async Task ShownTheWholeFileTheLineAtTheTopStaysThere()
    {
        using var window = TestWindow.Open();
        window.Browser.Size = new(1100, 400);
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Key(KeyCodes.End);
        var top = window.Diff().Split('\n')[1];
        await Assert.That(top).DoesNotContain("@@");

        window.Head.MenuAnswers.Enqueue(4);
        window.Click("ellipsis.circle");

        await Assert.That(window.Diff().Split('\n')[1]).IsEqualTo(top);

        // As it does when only the changes are shown again.
        window.Head.MenuAnswers.Enqueue(5);
        window.Click("ellipsis.circle");
        await Assert.That(window.Diff().Split('\n')[1]).IsEqualTo(top);
    }

    [Test]
    public async Task ShownTheWholeFileFromTheTopItsHeadingIsStillThere()
    {
        using var window = TestWindow.Open();
        await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.Head.MenuAnswers.Enqueue(3);
        window.Click("ellipsis.circle");
        window.Head.MenuAnswers.Enqueue(4);
        window.Click("ellipsis.circle");

        await Assert.That(window.Diff().Split('\n')[1]).Contains("@@ -1,");
    }

    [Test]
    public async Task MoreOfTheFileShownIsStillShownOnceTheFileChanges()
    {
        using var window = TestWindow.Open();
        var repo = await DiffViewTests.Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Click("arrow.up.and.down");
        await Assert.That(window.Diff()).Contains("\n  6  6  line 6\n");

        var text = await repo.Read("poem.txt");
        await repo.Write("poem.txt", text.Replace("line 4\n", "line four\n"));
        window.Run(Browser.Command.Refresh);

        await Assert.That(window.Diff()).Contains("  +  line four\n");
        await Assert.That(window.Diff()).Contains("\n  6  6  line 6\n");
    }

    [Test]
    public async Task AFileWhoseLinesWereNotReadHasNoArrows()
    {
        using var window = TestWindow.Open();
        var repo = await DiffViewTests.Edited(window);
        File.Delete(Path.Combine(repo.Folder, "poem.txt"));
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        await Assert.That(window.Diff()).DoesNotContain("[chevron");
        await Assert.That(window.Diff()).DoesNotContain("[arrow");

        window.Click("ellipsis.circle");
        await Assert.That(window.Head.Log[0]).EndsWith("| Show the Whole File (greyed) | Show Only the Changes (greyed)");
    }

    [Test]
    public async Task LeftAndRightTakeALongLineAcross()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var words = string.Join(' ', Enumerable.Range(1, 80).Select(_ => $"word{_:00}"));
        await repo.Commit("poem.txt", "short\n", "A poem");
        await repo.Write("poem.txt", $"short\n{words}\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        // Cut where the room ends, with no more of it handed over than fits.
        var character = window.Head.Width("0", FontRole.Mono);
        var first = Line(window, "word01");
        await Assert.That(first.Text.Length).IsLessThan(words.Length);
        await Assert.That(first.Bounds.X + first.Text.Length * character).IsLessThanOrEqualTo(window.Browser.DiffBounds.Right);

        window.Key(KeyCodes.Right);
        window.Key(KeyCodes.Right);

        // Eight columns on, from the same place: every line goes with it.
        var across = Line(window, "ord02 word03");
        await Assert.That(across.Bounds.X).IsEqualTo(first.Bounds.X);
        await Assert.That(window.Diff()).Contains("\n  1  1\n");

        window.Key(KeyCodes.Left);
        window.Key(KeyCodes.Left);
        window.Key(KeyCodes.Left);
        await Assert.That(Line(window, "word01").Text).IsEqualTo(first.Text);

        // No further than leaves the end of the longest line in view.
        for (var press = 0; press < 400; press++)
        {
            window.Key(KeyCodes.Right);
        }

        var last = window.Browser.Draw().Items.Single(_ => _.Font == FontRole.Mono && _.Text.EndsWith("word80"));
        await Assert.That(last.Text.Length).IsGreaterThan(40);
    }

    [Test]
    public async Task TheOldBesideTheNewOverTheWindow()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffSplit = true;
        await Program(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task CodeWithMoreOfTheFileShownInDark()
    {
        using var window = TestWindow.Open();
        window.Browser.SystemDark = true;
        await Program(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);
        window.Click("arrow.up.and.down");
        window.Hover("chevron.up");

        await Verify(window.Svg(), "svg");
    }

    [Test]
    public async Task WhitespaceHiddenOverTheWindow()
    {
        using var window = TestWindow.Open();
        window.Settings.DiffHideWhitespace = true;
        await Indented(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("Program.cs", last: true);

        await Verify(window.Svg(), "svg");
    }

    static CanvasItem Line(TestWindow window, string start) =>
        window.Browser.Draw().Items.Single(_ => _.Font == FontRole.Mono && _.Text.StartsWith(start));

    static uint Colour(IReadOnlyList<CanvasItem> items, string text) =>
        items.Last(_ => _.Text == text && _.Font == FontRole.Mono).Color;

    static int Headings(TestWindow window) =>
        window.Diff().Split('\n').Count(_ => _.Contains("@@ -"));

    const string program =
        """
        // Greets whoever runs it, as often as it is told to.
        using System;

        namespace Greeter;

        static class Program
        {
            const int Times = 3;

            static void Main(string[] args)
            {
                var name = "world";
                if (args.Length > 0)
                {
                    name = args[0];
                }

                for (var index = 0; index < Times; index++)
                {
                    Console.WriteLine($"Hello, {name}!");
                }
            }

            /* How many letters a name has. */
            static int Letters(string name) =>
                name.Length;

            static bool IsShort(string name) =>
                Letters(name) < 4;
        }

        """;

    // A program committed, then changed in three places: a number, with a comment after it, a
    // line of the loop, and a method taken out near its end.
    internal static async Task<TestRepo> Program(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        var text = program.Replace("\r\n", "\n");
        await repo.Commit("Program.cs", text, "A greeter");
        var changed = text
            .Replace("const int Times = 3;", "const int Times = 5; // two more")
            .Replace("Console.WriteLine($\"Hello, {name}!\");", "Console.WriteLine($\"Hello, {name}! ({index + 1} of {Times})\");")
            .Replace("    static bool IsShort(string name) =>\n        Letters(name) < 4;\n", "    static bool IsLong(string name) =>\n        Letters(name) > 12;\n");
        await repo.Write("Program.cs", changed);
        window.Run(Browser.Command.Refresh);
        return repo;
    }

    // The program with its loop put inside an if: every line of the loop further in, which
    // is a change in whitespace alone, and the two lines of the if.
    internal static async Task<TestRepo> Indented(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        var text = program.Replace("\r\n", "\n");
        await repo.Commit("Program.cs", text, "A greeter");
        const string loop = "        for (var index = 0; index < Times; index++)\n        {\n            Console.WriteLine($\"Hello, {name}!\");\n        }\n";
        var inside = string.Concat(loop.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(_ => $"    {_}\n"));
        await repo.Write("Program.cs", text.Replace(loop, $"        if (name.Length > 0)\n        {{\n{inside}        }}\n"));
        window.Run(Browser.Command.Refresh);
        return repo;
    }

    // A class committed, then one of its lines changed: a keyword, a string and a comment on it.
    static async Task<TestRepo> Code(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        await repo.Commit(
            "app.cs",
            """
                class App
                {
                    static string Name() => "one";
                }

                """.Replace("\r\n", "\n"),
            "An app");
        await repo.Write(
            "app.cs",
            """
                class App
                {
                    static string Name() => "two"; // renamed
                }

                """.Replace("\r\n", "\n"));
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
