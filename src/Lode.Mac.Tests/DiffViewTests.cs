/// <summary>
/// The diff of a file picked in Changes, or of one a commit picked in History changed, shown in
/// place of the rows: what it draws of a repository made for the test, and the lines of it
/// ticked into a commit, left out, or discarded, by the git installed.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class DiffViewTests
{
    [Test]
    public async Task AFilePickedInChangesShowsItsDiffInPlaceOfTheRows()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Diff()).IsEqualTo("");

        window.Click("poem.txt", last: true);

        // Each hunk under its heading, a line with the number it has on either side, and a tab
        // taken up to the next column that is a multiple of four.
        await Assert.That(window.Diff()).IsEqualTo(
            """
                  M  poem.txt  +3  −2  [ellipsis.circle]  [xmark]
                  [checkmark]  @@ -1,5 +1,5 @@
                  1  1  line 1
                  [checkmark]  2  -  line 2
                  [checkmark]  2  +  line two
                  3  3  line 3
                  4  4  line 4
                  5  5  line 5
                  [checkmark]  [arrow.up.and.down]  @@ -18,7 +18,6 @@ line 17
                  18  18  line 18
                  19  19  line 19
                  20  20  line 20
                  [checkmark]  21  -  line 21
                  22  21  line 22
                  23  22  line 23
                  24  23  line 24
                  [checkmark]  [arrow.up.and.down]  @@ -28,3 +27,5 @@ line 27
                  28  27  line 28
                  29  28  line 29
                  30  29  line 30
                  [checkmark]  30  +      line 31
                  [checkmark]  31  +  line 32
                """.Replace("\r\n", "\n"));
        await Assert.That(window.Pane()).Contains("> [checkmark]  M  poem.txt");
    }

    [Test]
    public async Task ThePartOfALineThatChangedIsLitBehindIt()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        var items = window.Browser.Draw().Items;
        var was = items.Single(_ => _ is {Text: "line 2", Font: FontRole.Mono}).Bounds;
        var now = items.Single(_ => _ is {Text: "line two", Font: FontRole.Mono}).Bounds;
        var character = Browser.CodeCharacter(window.Head);

        // "line " is the same in both, so what is lit starts five characters in: one character
        // of the line that went, and three of the one that took its place.
        var litWas = items.Single(_ => _.Kind == ItemKind.Fill && _.Color == DiffColors.Changed(false, false)).Bounds;
        var litNow = items.Single(_ => _.Kind == ItemKind.Fill && _.Color == DiffColors.Changed(true, false)).Bounds;
        await Assert.That(litWas.X - was.X).IsEqualTo(5 * character).Within(0.01f);
        await Assert.That(litWas.Width).IsEqualTo(character).Within(0.01f);
        await Assert.That(litNow.X - now.X).IsEqualTo(5 * character).Within(0.01f);
        await Assert.That(litNow.Width).IsEqualTo(3 * character).Within(0.01f);
        await Assert.That(litNow.Y).IsEqualTo(now.Y);
    }

    [Test]
    public async Task TheCrossAndEscapePutTheRowsBack()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.Click("xmark");
        await Assert.That(window.Diff()).IsEqualTo("");
        await Assert.That(window.Headers).Contains("Name");

        // Still picked in the pane, and picked again its diff is back.
        window.Click("poem.txt", last: true);
        await Assert.That(window.Diff()).IsNotEqualTo("");

        window.Key(KeyCodes.Escape);
        await Assert.That(window.Diff()).IsEqualTo("");
    }

    [Test]
    public async Task ALinesBoxLeavesItOutOfTheCommit()
    {
        using var window = TestWindow.Open();
        var repo = await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.ClickAt(Tick(window, "line 32"));

        await Assert.That(window.Diff()).Contains("  [-]  [arrow.up.and.down]  @@ -28,3 +27,5 @@ line 27\n");
        await Assert.That(window.Diff()).Contains("  [checkmark]  30  +      line 31\n  [ ]  31  +  line 32");
        await Assert.That(window.Pane()).Contains("> [-]  M  poem.txt");

        window.Click("Summary (required)");
        window.Type("All but the last line");
        window.Click("Commit to main");
        await window.GitDone();

        // What went in has every change but the line left out, which is still uncommitted.
        var committed = await repo.Git("show", "HEAD:poem.txt");
        await Assert.That(committed).Contains("line two");
        await Assert.That(committed).DoesNotContain("line 21\n");
        await Assert.That(committed).EndsWith("line 30\n\tline 31");
        await Assert.That(await repo.Git("status", "--porcelain")).IsEqualTo(" M poem.txt");
        await Assert.That(window.Diff()).IsEqualTo(
            """
                  M  poem.txt  +1  −0  [ellipsis.circle]  [xmark]
                  [checkmark]  [chevron.up]  @@ -28,3 +28,4 @@ line 28
                  28  28  line 29
                  29  29  line 30
                  30  30      line 31
                  [checkmark]  31  +  line 32
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task AHunksBoxTicksOrUnticksEveryLineOfIt()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.ClickAt(Tick(window, "@@ -1,5 +1,5 @@"));

        await Assert.That(window.Diff()).Contains("  [ ]  @@ -1,5 +1,5 @@\n  1  1  line 1\n  [ ]  2  -  line 2\n  [ ]  2  +  line two\n");
        await Assert.That(window.Diff()).Contains("  [checkmark]  21  -  line 21");

        // With one of its lines ticked again a hunk is ticked in part, and its box then ticks
        // the rest.
        window.ClickAt(Tick(window, "line two"));
        await Assert.That(window.Diff()).Contains("  [-]  @@ -1,5 +1,5 @@\n  1  1  line 1\n  [ ]  2  -  line 2\n  [checkmark]  2  +  line two\n");

        window.ClickAt(Tick(window, "@@ -1,5 +1,5 @@"));
        await Assert.That(window.Diff()).Contains("  [checkmark]  @@ -1,5 +1,5 @@\n  1  1  line 1\n  [checkmark]  2  -  line 2\n  [checkmark]  2  +  line two\n");
        await Assert.That(window.Pane()).Contains("> [checkmark]  M  poem.txt");
    }

    [Test]
    public async Task WithEveryLineLeftOutTheFileIsUntickedAndItsOwnBoxTicksThemAllAgain()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.ClickAt(Tick(window, "@@ -1,5 +1,5 @@"));
        window.ClickAt(Tick(window, "@@ -18,7 +18,6 @@ line 17"));
        window.ClickAt(Tick(window, "@@ -28,3 +27,5 @@ line 27"));

        await Assert.That(window.Pane()).Contains("> [ ]  M  poem.txt");

        window.ClickAt(ChangesPaneTests.Tick(window, "poem.txt"));

        await Assert.That(window.Pane()).Contains("> [checkmark]  M  poem.txt");
        await Assert.That(window.Diff()).DoesNotContain("[ ]");
    }

    [Test]
    public async Task DiscardingALineTakesItOutOfTheFileWhichGoesToTheTrashFirst()
    {
        using var window = TestWindow.Open();
        var repo = await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Head.MenuAnswers.Enqueue(2);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClick("line 32");
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo(
        [
            "menu: Copy Line | - | Discard Added Line… | Discard Hunk…",
            "ask: Discard the added line in poem.txt?",
            "trash: poem.txt"
        ]);
        await Assert.That(await repo.Read("poem.txt")).EndsWith("line 30\n\tline 31\n");
        await Assert.That(window.Diff()).DoesNotContain("line 32");
        await Assert.That(window.Diff()).Contains("  [checkmark]  30  +      line 31");
    }

    [Test]
    public async Task DiscardingAHunkPutsBackWhatItChanged()
    {
        using var window = TestWindow.Open();
        var repo = await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Head.MenuAnswers.Enqueue(3);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClick("@@ -1,5 +1,5 @@");
        await window.GitDone();

        await Assert.That(window.Head.Log[0]).IsEqualTo("menu: Discard Hunk…");
        await Assert.That(window.Head.Log[1]).IsEqualTo("ask: Discard the hunk in poem.txt?");
        await Assert.That(await repo.Read("poem.txt")).StartsWith("line 1\nline 2\nline 3\n");
        await Assert.That(window.Diff()).StartsWith("  M  poem.txt  +2  −1  [ellipsis.circle]  [xmark]\n  [checkmark]  [chevron.up]  @@ -18,7 +18,6 @@ line 17");
    }

    [Test]
    public async Task ADiscardNotGoneAheadWithDiscardsNothing()
    {
        using var window = TestWindow.Open();
        var repo = await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClick("line 32");

        await Assert.That(window.Head.Messages[^1]).IsEqualTo("The file as it is now goes to the Trash first, so it can be got back.");
        await Assert.That(window.Head.Buttons[^1]).IsEqualTo("Cancel | Discard");
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
        await Assert.That(await repo.Read("poem.txt")).EndsWith("line 32\n");
    }

    [Test]
    public async Task LinesLeftOutOfTheCommitStayLeftOutOnceOthersAreDiscarded()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.ClickAt(Tick(window, "line 32"));
        window.Head.MenuAnswers.Enqueue(3);
        window.Head.AskAnswers.Enqueue(1);

        window.RightClick("@@ -1,5 +1,5 @@");
        await window.GitDone();

        await Assert.That(window.Diff()).DoesNotContain("line two");
        await Assert.That(window.Diff()).Contains("  [checkmark]  30  +      line 31\n  [ ]  31  +  line 32");
        await Assert.That(window.Pane()).Contains("> [-]  M  poem.txt");
    }

    [Test]
    public async Task AFileNewToGitHasLinesToPickAndNoneToDiscard()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("new.txt", "one\ntwo\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("new.txt", last: true);

        await Assert.That(window.Diff()).IsEqualTo(
            """
                  U  new.txt  +2  −0  [ellipsis.circle]  [xmark]
                  [checkmark]  @@ -0,0 +1,2 @@
                  [checkmark]  1  +  one
                  [checkmark]  2  +  two
                """.Replace("\r\n", "\n"));

        window.RightClick("two");

        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy Line | - | Discard Added Line… (greyed) | Discard Hunk… (greyed)"]);

        window.ClickAt(Tick(window, "two"));
        window.Click("Summary (required)");
        window.Type("The first line");
        window.Click("Commit to main");
        await window.GitDone();

        await Assert.That(await repo.Git("show", "HEAD:new.txt")).IsEqualTo("one");
    }

    [Test]
    public async Task CopyLineCopiesWhatTheLineSays()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.Head.MenuAnswers.Enqueue(1);

        window.RightClick("    line 31");

        // As the file has it, the tab it starts with a tab.
        await Assert.That(window.Head.Copied).IsEqualTo("\tline 31");
    }

    [Test]
    public async Task AFileOfTheCommitPickedShowsWhatTheCommitChangedWithNothingToTick()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowHistory);
        window.Click("A poem");
        window.Click("poem.txt", last: true);

        var diff = window.Diff().Split('\n');
        await Assert.That(diff[0]).StartsWith("  A  poem.txt · ");
        await Assert.That(diff[0]).EndsWith("  +30  −0  [ellipsis.circle]  [xmark]");
        await Assert.That(diff[1]).IsEqualTo("  @@ -0,0 +1,30 @@");
        await Assert.That(diff[2]).IsEqualTo("  1  +  line 1");
        await Assert.That(window.Diff()).DoesNotContain("[checkmark]");

        // Nothing of a commit is discarded.
        window.RightClick("line 1");
        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Copy Line"]);

        // Another commit picked, the diff of the one before goes.
        window.Click("Initial");
        await Assert.That(window.Diff()).IsEqualTo("");
    }

    [Test]
    public async Task TheDiffOfChangesIsNotShownBesideHistoryNorThatOfACommitBesideChanges()
    {
        using var window = TestWindow.Open();
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        window.Run(Browser.Command.ShowHistory);
        await Assert.That(window.Diff()).IsEqualTo("");

        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Diff()).StartsWith("  M  poem.txt");

        // The pane put away, the rows are back.
        window.Run(Browser.Command.ShowChanges);
        await Assert.That(window.Diff()).IsEqualTo("");
        await Assert.That(window.Headers).Contains("Name");
    }

    [Test]
    public async Task TheKeysAndTheWheelScrollTheDiffByWholeLines()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("long.txt", string.Join('\n', Enumerable.Range(1, 200).Select(_ => $"row {_}")) + "\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("long.txt", last: true);
        await Assert.That(First()).IsEqualTo("  [checkmark]  @@ -0,0 +1,200 @@");
        await Assert.That(window.Browser.Draw().Scrollers.Any(_ => _.Id == 9)).IsTrue();

        // With the keyboard on the diff: on the files of Changes, the arrows go down those.
        window.Click("row 1");

        window.Key(KeyCodes.Down);
        await Assert.That(First()).IsEqualTo("  [checkmark]  1  +  row 1");

        window.Key(KeyCodes.End);
        await Assert.That(window.Diff()).EndsWith("  [checkmark]  200  +  row 200");

        window.Key(KeyCodes.Home);
        await Assert.That(First()).IsEqualTo("  [checkmark]  @@ -0,0 +1,200 @@");

        window.Key(KeyCodes.PageDown);
        var paged = First();
        await Assert.That(paged).IsNotEqualTo("  [checkmark]  @@ -0,0 +1,200 @@");
        window.Key(KeyCodes.PageUp);
        await Assert.That(First()).IsEqualTo("  [checkmark]  @@ -0,0 +1,200 @@");

        // Three lines of a wheel are three of the folder's rows high, which is four of a diff's.
        var middle = window.Browser.DiffBounds;
        window.Browser.Handle(new(InputKind.Wheel, X: middle.X + 40, Y: middle.Y + 100, Amount: 3));
        await Assert.That(First()).IsEqualTo("  [checkmark]  4  +  row 4");

        window.Browser.Handle(new(InputKind.ScrollTo, 9, Value: 18 * 50));
        await Assert.That(First()).IsEqualTo("  [checkmark]  50  +  row 50");

        string First() =>
            window.Diff().Split('\n')[1];
    }

    // The rows are not to be seen while a diff is in their place, so nothing is done to the
    // one picked among them: no key, and no command of the menu bar's.
    [Test]
    public async Task WhatIsPickedAmongTheRowsBehindADiffIsLeftAlone()
    {
        using var window = TestWindow.Open();
        var repo = await Edited(window);
        window.Click("readme.md");
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);

        // The keyboard on the diff, not on the files of Changes, which Return opens.
        window.Click("line two");

        window.Run(Browser.Command.Trash);
        window.Key(KeyCodes.Return);
        window.Key(KeyCodes.Delete, InputModifiers.Command);

        await Assert.That(window.Head.Log.Count).IsEqualTo(0);
        await Assert.That(File.Exists(Path.Combine(repo.Folder, "readme.md"))).IsTrue();
        await Assert.That(window.Diff()).IsNotEqualTo("");
    }

    [Test]
    public async Task TheDiffIsReadAgainAsTheFileChangesAndPutAwayOnceItHasNoChange()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Write("readme.md", "As changed\n");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("readme.md", last: true);
        await Assert.That(window.Diff()).Contains("+  As changed");

        await repo.Write("readme.md", "As changed again\n");
        window.Run(Browser.Command.Refresh);
        await Assert.That(window.Diff()).Contains("+  As changed again");

        await repo.Git("checkout", "--", "readme.md");
        window.Run(Browser.Command.Refresh);
        await Assert.That(window.Diff()).IsEqualTo("");
    }

    [Test]
    public async Task APictureIsShownAsItWasBesideItAsItIs()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var picture = Path.Combine(repo.Folder, "dot.png");
        await File.WriteAllBytesAsync(picture, [0x89, 0x50, 0x4E, 0x47, 0, 1, 2, 3]);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("dot.png", last: true);

        await Assert.That(window.Diff()).IsEqualTo("  U  dot.png  [xmark]\n  Added\n  [picture]");

        await repo.Git("add", "dot.png");
        await repo.Git("commit", "--quiet", "-m", "A dot");
        await File.WriteAllBytesAsync(picture, [0x89, 0x50, 0x4E, 0x47, 0, 9, 9, 9, 9]);
        window.Run(Browser.Command.Refresh);
        window.Click("dot.png", last: true);

        await Assert.That(window.Diff()).IsEqualTo("  M  dot.png  [xmark]\n  Before  After\n  [picture]  [picture]");

        // Each drawn from a file of its own, named for what is in it, with the bytes it had.
        var pictures = window.Browser.Draw().Items
            .Where(_ => _.Kind == ItemKind.Image)
            .Select(_ => _.Text)
            .ToList();
        await Assert.That(pictures.Count).IsEqualTo(2);
        await Assert.That(pictures[0]).IsNotEqualTo(pictures[1]);
        await Assert.That((await File.ReadAllBytesAsync(pictures[0])).Length).IsEqualTo(8);
        await Assert.That((await File.ReadAllBytesAsync(pictures[1])).Length).IsEqualTo(9);
        await Assert.That(Path.GetExtension(pictures[1])).IsEqualTo(".png");
    }

    [Test]
    public async Task AFileThatIsNotTextSaysSo()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await File.WriteAllBytesAsync(Path.Combine(repo.Folder, "data.bin"), new byte[64]);
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("data.bin", last: true);

        await Assert.That(window.Diff()).IsEqualTo("  U  data.bin  [xmark]\n  A binary file: none of it can be shown as lines.");
    }

    [Test]
    public async Task PartWayThroughAMergeNoLineIsPicked()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        await repo.Git("checkout", "--quiet", "-b", "feature");
        await repo.Commit("feature.txt", "Feature\n", "Feature");
        await repo.Git("checkout", "--quiet", "main");
        await repo.Commit("main.txt", "Main\n", "Main");
        await repo.Git("merge", "--no-commit", "--no-ff", "feature");
        window.Run(Browser.Command.Refresh);
        window.Run(Browser.Command.ShowChanges);
        window.Click("feature.txt", last: true);

        await Assert.That(window.Diff()).IsEqualTo(
            """
                  A  feature.txt  +1  −0  [ellipsis.circle]  [xmark]
                  @@ -0,0 +1 @@
                  1  +  Feature
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public Task TheDiffOverTheWindow() =>
        Shown(false);

    [Test]
    public Task TheDiffOverTheWindowInDark() =>
        Shown(true);

    // Each in a folder of its own, named for the test: what is typed for a commit is kept by
    // its repository's path for as long as the process runs.
    static async Task Shown(bool dark, [CallerMemberName] string member = "")
    {
        using var window = TestWindow.Open(member: member);
        window.Browser.SystemDark = dark;
        await Edited(window);
        window.Run(Browser.Command.ShowChanges);
        window.Click("poem.txt", last: true);
        window.ClickAt(Tick(window, "line 32"));
        window.Click("Summary (required)");
        window.Type("Reword the second line");
        window.Key(KeyCodes.Return);
        window.Type("And drop the twenty first.");

        await Verify(window.Svg(), "svg");
    }

    // The box at the left of the line of the diff that says a text.
    internal static PointF Tick(TestWindow window, string text) =>
        new(window.Browser.DiffBounds.X + 12, window.Find(text).Y);

    // A poem committed, then its second line changed, a line taken out further down, and two
    // added at its end, the first starting with a tab: three hunks.
    internal static async Task<TestRepo> Edited(TestWindow window)
    {
        var repo = await TestRepo.In(window);
        var lines = Enumerable.Range(1, 30).Select(_ => $"line {_}").ToList();
        await repo.Commit("poem.txt", string.Join('\n', lines) + "\n", "A poem");
        lines[1] = "line two";
        lines.RemoveAt(20);
        lines.Add("\tline 31");
        lines.Add("line 32");
        await repo.Write("poem.txt", string.Join('\n', lines) + "\n");
        window.Run(Browser.Command.Refresh);
        return repo;
    }
}
