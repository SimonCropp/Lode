public class DiffExpansionTests
{
    // A 100 line file, line 30 and line 80 changed, or the lines given: hunks far apart, each
    // with three lines of context either side.
    static IReadOnlyList<string> FileLines() =>
    [
        .. Enumerable.Range(1, 100)
            .Select(_ => $"line {_}")
    ];

    static IReadOnlyList<DiffHunk> Hunks(params int[] changes)
    {
        if (changes.Length == 0)
        {
            changes = [30, 80];
        }

        var lines = FileLines();
        var patch = new StringBuilder("--- a/f\n+++ b/f\n");
        foreach (var changed in changes)
        {
            patch.Append($"@@ -{changed - 3},7 +{changed - 3},7 @@\n");
            for (var number = changed - 3; number <= changed + 3; number++)
            {
                if (number == changed)
                {
                    patch.Append($"-old {number}\n+{lines[number - 1]}\n");
                    continue;
                }

                patch.Append($" {lines[number - 1]}\n");
            }
        }

        return ((TextDiff) DiffParser.Parse(patch.ToString())).Hunks;
    }

    [Test]
    public async Task Bottom()
    {
        var hunks = DiffExpansion.WithBottom(Hunks(), 100, 100);

        await Assert.That(hunks.Count).IsEqualTo(3);
        await Assert.That(hunks[2].IsBottom).IsTrue();
        await Assert.That(hunks[2].Expansion).IsEqualTo(HunkExpansion.Down);
        await Assert.That(hunks[2].Header).IsEqualTo(new(84, 17, 84, 17));

        // None once the last hunk reaches the end of the file.
        var atEnd = DiffExpansion.WithBottom(Hunks(30, 97), 100, 100);
        await Assert.That(atEnd.Count).IsEqualTo(2);
    }

    // A file emptied has no rest of the file to show below its lines, all deleted: none was
    // counted as one, so it had an arrow down, and an Expand whole file, that did nothing.
    [Test]
    public async Task NoBottomForAFileEmptied()
    {
        var emptied = ((TextDiff) DiffParser.Parse("--- a/f\n+++ b/f\n@@ -1,3 +0,0 @@\n-one\n-two\n-three\n")).Hunks;

        var hunks = DiffExpansion.WithBottom(emptied, 3, 0);

        await Assert.That(hunks.Count).IsEqualTo(1);
        await Assert.That(hunks[0].Expansion).IsEqualTo(HunkExpansion.None);
    }

    // With diff.context set to 0 a hunk can be of lines added only, or deleted only, and git
    // names the side with none by the line before it, not the line it starts at: -29,0 is
    // after line 29. Taken as starting there, the lines an arrow showed were numbered one too
    // low on that side, and below lines deleted, the line above them was shown again.
    [Test]
    public async Task OfAHunkWithNoLinesOnOneSide()
    {
        static IReadOnlyList<DiffHunk> Parse(string hunk) =>
            ((TextDiff) DiffParser.Parse($"--- a/f\n+++ b/f\n{hunk}")).Hunks;

        static string Shown(DiffLine line) =>
            $"{line.OldNumber} {line.NewNumber} {line.Text}";

        // Line 30 added: the file before had 99 lines, each after it one lower.
        var added = Parse("@@ -29,0 +30,1 @@\n+line 30\n");
        var addedUp = DiffExpansion.Expand(added, 0, up: true, FileLines())!;
        var addedDown = DiffExpansion.Expand(DiffExpansion.WithBottom(added, 99, 100), 0, up: false, FileLines())!;

        // A line deleted after line 29: the file before had 101, each after it one higher.
        var deleted = Parse("@@ -30,1 +29,0 @@\n-gone\n");
        var deletedUp = DiffExpansion.Expand(deleted, 0, up: true, FileLines())!;
        var deletedDown = DiffExpansion.Expand(DiffExpansion.WithBottom(deleted, 101, 100), 0, up: false, FileLines())!;
        var whole = DiffExpansion.ExpandWhole(DiffExpansion.WithBottom(deleted, 101, 100), FileLines())!;

        await Assert.That(added[0].Expansion).IsEqualTo(HunkExpansion.Up);
        await Assert.That(Shown(addedUp[0].Lines[0])).IsEqualTo("10 10  line 10");
        await Assert.That(Shown(addedUp[0].Lines[19])).IsEqualTo("29 29  line 29");
        await Assert.That(addedUp[0].Header).IsEqualTo(new(10, 20, 10, 21));
        await Assert.That(Shown(addedDown[0].Lines[1])).IsEqualTo("30 31  line 31");
        await Assert.That(addedDown[0].Header).IsEqualTo(new(30, 20, 30, 21));
        await Assert.That(Shown(deletedUp[0].Lines[19])).IsEqualTo("29 29  line 29");
        await Assert.That(deletedUp[0].Header).IsEqualTo(new(10, 21, 10, 20));
        await Assert.That(Shown(deletedDown[0].Lines[1])).IsEqualTo("31 30  line 30");
        await Assert.That(deletedDown[0].Header).IsEqualTo(new(30, 21, 30, 20));
        await Assert.That(whole.Single().Header).IsEqualTo(new(1, 101, 1, 100));
        await Assert.That(whole[0].Lines.Select(_ => _.NewNumber).OfType<int>()).IsEquivalentTo(Enumerable.Range(1, 100), CollectionOrdering.Matching);
    }

    // With no context, diff.context=0, a hunk of lines only added names the line before it,
    // -29,0: read again, what was shown above it is shown again, all 20 lines, and nothing
    // below it, where nothing was. Taken for the hunk's own first line, the line named was
    // left out of what is above, one line fewer, and found below the hunk, one line more.
    [Test]
    public async Task AsShownWithNoContext()
    {
        static IReadOnlyList<DiffHunk> Read() =>
            DiffExpansion.WithBottom(
                ((TextDiff) DiffParser.Parse("--- a/f\n+++ b/f\n@@ -29,0 +30,1 @@\n+line 30\n@@ -60,1 +60,0 @@\n-gone\n")).Hunks,
                100,
                100);

        var shown = DiffExpansion.Expand(Read(), 1, up: true, FileLines())!;
        shown = DiffExpansion.Expand(shown, 0, up: true, FileLines())!;

        var expanded = DiffExpansion.ExpandAsShown(Read(), shown, FileLines());

        await Assert.That(shown[0].Header).IsEqualTo(new(10, 20, 10, 21));
        await Assert.That(expanded.Select(_ => _.Header))
            .IsEquivalentTo<IEnumerable<HunkHeader>, HunkHeader>(shown.Select(_ => _.Header), CollectionOrdering.Matching);
    }

    // Up from the first hunk: 20 lines above it, as context, numbered on both sides and never to
    // pick.
    [Test]
    public async Task Up()
    {
        var hunks = DiffExpansion.Expand(Hunks(), 0, up: true, FileLines())!;

        var first = hunks[0];
        await Assert.That(first.Header).IsEqualTo(new(7, 27, 7, 27));
        await Assert.That(first.Heading).IsEqualTo("@@ -7,27 +7,27 @@");
        await Assert.That(first.Lines[0]).IsEqualTo(new(DiffLineKind.Context, " line 7", null, 7, 7));
        await Assert.That(first.Expansion).IsEqualTo(HunkExpansion.Up);

        // And the rest of the way to the top.
        var top = DiffExpansion.Expand(hunks, 0, up: true, FileLines())!;
        await Assert.That(top[0].Header).IsEqualTo(new(1, 33, 1, 33));
        await Assert.That(top[0].Expansion).IsEqualTo(HunkExpansion.None);
        await Assert.That(DiffExpansion.Expand(top, 0, up: true, FileLines())).IsNull();
    }

    // Down from the first hunk, then up from the second, until they meet and are one.
    [Test]
    public async Task Merges()
    {
        var hunks = DiffExpansion.Expand(Hunks(), 0, up: false, FileLines())!;
        await Assert.That(hunks.Count).IsEqualTo(2);
        await Assert.That(hunks[0].Header).IsEqualTo(new(27, 27, 27, 27));
        await Assert.That(hunks[1].Expansion).IsEqualTo(HunkExpansion.Both);

        hunks = DiffExpansion.Expand(hunks, 1, up: true, FileLines())!;
        await Assert.That(hunks.Count).IsEqualTo(2);
        await Assert.That(hunks[1].Header).IsEqualTo(new(57, 27, 57, 27));

        // The three lines left between them are a short gap, all shown at once.
        await Assert.That(hunks[1].Expansion).IsEqualTo(HunkExpansion.Short);
        hunks = DiffExpansion.Expand(hunks, 1, up: true, FileLines())!;
        await Assert.That(hunks.Count).IsEqualTo(1);
        await Assert.That(hunks[0].Header).IsEqualTo(new(27, 57, 27, 57));
        await Assert.That(hunks[0].Lines.Select(_ => _.NewNumber).OfType<int>()).IsEquivalentTo(Enumerable.Range(27, 57));
    }

    // Down into the hunk for the rest of the file, which goes once there is nothing below.
    [Test]
    public async Task Down()
    {
        var hunks = DiffExpansion.WithBottom(Hunks(), 100, 100);

        hunks = DiffExpansion.Expand(hunks, 1, up: false, FileLines())!;
        await Assert.That(hunks.Count).IsEqualTo(2);
        await Assert.That(hunks[1].Header).IsEqualTo(new(77, 24, 77, 24));
        await Assert.That(hunks[1].Lines[^1].NewNumber).IsEqualTo(100);
    }

    [Test]
    public async Task Whole()
    {
        var hunks = DiffExpansion.ExpandWhole(DiffExpansion.WithBottom(Hunks(), 100, 100), FileLines())!;

        await Assert.That(hunks.Count).IsEqualTo(1);
        await Assert.That(hunks[0].Header).IsEqualTo(new(1, 100, 1, 100));
        await Assert.That(hunks[0].Lines.Count(_ => _.Kind == DiffLineKind.Delete)).IsEqualTo(2);
    }

    // The file changed between the two hunks: what was shown above each is shown above it
    // again, and nothing next to the hunk that is new, nor below the last, where nothing was.
    [Test]
    public async Task AsShown()
    {
        var shown = DiffExpansion.WithBottom(Hunks(), 100, 100);
        shown = DiffExpansion.Expand(shown, 1, up: true, FileLines())!;
        shown = DiffExpansion.Expand(shown, 0, up: true, FileLines())!;
        var hunks = DiffExpansion.WithBottom(Hunks(30, 50, 80), 100, 100);

        var expanded = DiffExpansion.ExpandAsShown(hunks, shown, FileLines());

        await Assert.That(expanded.Select(_ => _.Header))
            .IsEquivalentTo<IEnumerable<HunkHeader>, HunkHeader>(
            [
                new(7, 27, 7, 27),
                new(47, 7, 47, 7),
                new(57, 27, 57, 27),
                new(84, 17, 84, 17)
            ],
            CollectionOrdering.Matching);
        await Assert.That(expanded[0].Expansion).IsEqualTo(HunkExpansion.Up);
        await Assert.That(expanded[2].Expansion).IsEqualTo(HunkExpansion.Short);

        // All of the file shown: all of it again, one hunk.
        var whole = DiffExpansion.ExpandAsShown(hunks, DiffExpansion.ExpandWhole(shown, FileLines())!, FileLines());
        await Assert.That(whole.Select(_ => _.Header)).IsEquivalentTo([new HunkHeader(1, 100, 1, 100)]);

        // Only what git showed: nothing.
        var unexpanded = DiffExpansion.WithBottom(Hunks(), 100, 100);
        await Assert.That(DiffExpansion.ExpandAsShown(hunks, unexpanded, FileLines())).IsSameReferenceAs(hunks);
    }

    [Test]
    public async Task LinesOf()
    {
        await Assert.That(DiffExpansion.LinesOf("one\r\ntwo\r\n")).IsEquivalentTo(["one", "two"]);
        await Assert.That(DiffExpansion.LinesOf("one\ntwo")).IsEquivalentTo(["one", "two"]);
        await Assert.That(DiffExpansion.LinesOf("")).IsEmpty();
    }

    // Lines of nothing are lines, the last of them only where nothing ends it, and carriage
    // returns count for nothing at a line's end, alone, more than one, or after the last line
    // ending, but are kept within it.
    [Test]
    [Arguments("\n", new[] { "" })]
    [Arguments("\r\n", new[] { "" })]
    [Arguments("\r", new[] { "" })]
    [Arguments("one\n\n", new[] { "one", "" })]
    [Arguments("\n\none", new[] { "", "", "one" })]
    [Arguments("one\r\r\ntwo", new[] { "one", "two" })]
    [Arguments("one\r\n\r", new[] { "one", "" })]
    [Arguments("one\rtwo\nthree\r", new[] { "one\rtwo", "three" })]
    public async Task LinesOfOddEndings(string text, string[] expected) =>
        await Assert.That(DiffExpansion.LinesOf(text)).IsEquivalentTo(expected, CollectionOrdering.Matching);
}
