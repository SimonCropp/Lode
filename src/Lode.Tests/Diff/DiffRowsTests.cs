public class DiffRowsTests
{
    // Where a run of a colour can end, worked out for places further along a line each time, as
    // the runs of a line are drawn, the walk from the line's start going on from where the last
    // stopped, is where it is for each place alone, walked from the start: letters with marks
    // on them, emoji of several joined, surrogate pairs, a carriage return and its line feed.
    [Test]
    public async Task SplittingFurtherAlongALineIsAsSplittingFromItsStart()
    {
        string[] lines =
        [
            "plain ascii only",
            "cafe\u0301 = \"re\u0301sume\u0301\"; // \U0001F468\u200D\U0001F469\u200D\U0001F467 done",
            "x\r\ny\U0001F600z\u0301\u0302w",
            "\u0915\u094D\u0937 a\u0308b \U0001F1EC\U0001F1E7!"
        ];
        foreach (var line in lines)
        {
            for (var step = 1; step <= 3; step++)
            {
                var walked = 0;
                for (var index = 0; index <= line.Length; index += step)
                {
                    var alone = DiffRows.SplitAtOrAfter(line, index);
                    var further = DiffRows.SplitAtOrAfter(line, index, ref walked);
                    await Assert.That(further).IsEqualTo(alone);
                }
            }
        }
    }

    const string patch =
        """
        --- a/file.txt
        +++ b/file.txt
        @@ -1,5 +1,5 @@
         one
        -var insert = index;
        -gone
        +var insertions = index;
        +var previous = script;
        +added
         five

        """;

    // One above the other: every deleted line of a run before every added one.
    [Test]
    public async Task Unified()
    {
        var rows = DiffRows.Build(Hunks(), split: false);

        await Assert.That(rows.Select(Describe))
            .IsEquivalentTo(
            [
                "Hunk",
                "Context one|one",
                "Deleted var insert = index;|",
                "Deleted gone|",
                "Added |var insertions = index;",
                "Added |var previous = script;",
                "Added |added",
                "Context five|five"
            ]);
    }

    // Side by side: each deleted line beside the added line in the same place in the run, the
    // added line left over on its own.
    [Test]
    public async Task Split()
    {
        var rows = DiffRows.Build(Hunks(), split: true);

        await Assert.That(rows.Select(Describe))
            .IsEquivalentTo(
            [
                "Hunk",
                "Context one|one",
                "Modified var insert = index;|var insertions = index;",
                "Modified gone|var previous = script;",
                "Added |added",
                "Context five|five"
            ]);
    }

    // No part is shown changed in a run with more added lines than deleted, as on github.com.
    [Test]
    public async Task ChangedOnlyWithAsManyEachSide()
    {
        var rows = DiffRows.Build(Hunks(), split: true);

        await Assert.That(rows.All(_ => _.BeforeChanged == null && _.AfterChanged == null)).IsTrue();

        var even = (TextDiff) DiffParser.Parse("--- a/f\n+++ b/f\n@@ -1 +1 @@\n-var insert = index;\n+var insertions = index;\n");
        var row = DiffRows.Build(even.Hunks, split: true)[1];
        await Assert.That(row.BeforeChanged).IsNull();
        await Assert.That(row.AfterChanged).IsEqualTo(new ChangedRange(10, 4));
    }

    // What is left once the start and end both share are taken off; nothing of a line the same.
    [Test]
    public async Task Changed()
    {
        await Assert.That(DiffRows.Changed("_document.Source.Index = insert;", "_document.Source.Position = insert;"))
            .IsEqualTo((new ChangedRange(17, 5), new ChangedRange(17, 8)));
        await Assert.That(DiffRows.Changed("same", "same")).IsEqualTo((null, null));
        await Assert.That(DiffRows.Changed("aaa", "aaaa")).IsEqualTo((null, new ChangedRange(3, 1)));
    }

    // What draws as one character is changed whole, rather than split where the two lines
    // differ: an emoji, two characters, changed for one sharing the first of them, or the second;
    // a letter with a mark on it; and an emoji of several, joined.
    [Test]
    public Task ChangedWholeCharacters()
    {
        (string Change, string Before, string After)[] changes =
        [
            // 😀 to 😃, and 😀 to 𐘀, which shares the second.
            ("an emoji to one sharing its first half", "'\U0001F600'", "'\U0001F603'"),
            ("an emoji to one sharing its second half", "a\U0001F600", "a\U00010600"),
            // An e with an acute accent on it, to an e, and to an a with one.
            ("an accented e to an e", "cafe\u0301", "cafe"),
            ("an accented e to an accented a", "e\u0301x", "a\u0301x"),
            // A family of a man, a woman and a girl, to one with a boy.
            ("a family to another", "\U0001F468\u200D\U0001F469\u200D\U0001F467!", "\U0001F468\u200D\U0001F469\u200D\U0001F466!")
        ];

        return Verify(changes.ToDictionary(_ => _.Change, _ => Ranges(_.Before, _.After)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  an emoji to one sharing its first half: 1..3 to 1..3,
                  an emoji to one sharing its second half: 1..3 to 1..3,
                  an accented e to an e: 3..5 to 3..4,
                  an accented e to an accented a: 0..2 to 0..2,
                  a family to another: 0..8 to 0..8
                }
                """);

        static string Ranges(string before, string after)
        {
            var (changedBefore, changedAfter) = DiffRows.Changed(before, after);
            return $"{Range(changedBefore)} to {Range(changedAfter)}";
        }

        static string Range(ChangedRange? range)
        {
            if (range is not (var start, var length))
            {
                return "(none)";
            }

            return $"{start}..{start + length}";
        }
    }

    // Lines too long have nothing shown changed.
    [Test]
    public async Task LongLines()
    {
        var longer = new string('x', DiffRows.MaxChangedLineLength);
        var diff = (TextDiff) DiffParser.Parse($"--- a/f\n+++ b/f\n@@ -1 +1 @@\n-{longer}a\n+{longer}b\n");

        var row = DiffRows.Build(diff.Hunks, split: true)[1];

        await Assert.That(row.BeforeChanged).IsNull();
        await Assert.That(row.AfterChanged).IsNull();
    }

    static IReadOnlyList<DiffHunk> Hunks() =>
        ((TextDiff) DiffParser.Parse(patch)).Hunks;

    static string Describe(DiffRow row)
    {
        if (row.Kind == DiffRowKind.Hunk)
        {
            return "Hunk";
        }

        return $"{row.Kind} {row.Before?.Content}|{row.After?.Content}";
    }
}
