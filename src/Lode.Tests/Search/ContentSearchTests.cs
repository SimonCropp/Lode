/// <summary>
/// Find in Files' search: what it reads, what it leaves out, and its results as Copy all
/// results gives them, which is how the Find Results tab lays them out.
/// </summary>
public class ContentSearchTests
{
    // Each encoding found, the one each file is in read, and a binary file left out.
    [Test]
    public async Task FindsInEachEncoding()
    {
        using var scratch = TextScratch();
        var results = await Find(new("alpha", ""), scratch.Root);

        await Verify(Text(results, scratch.Root))
            .Snapshot(
                """
                Searched 7 files for "alpha"

                {root}\hidden.txt:
                    1: hidden alpha

                {root}\latin.txt:
                    1: café alpha

                {root}\marked.txt:
                    1  first
                    2: alpha in marked

                {root}\plain.txt:
                    1: alpha beta
                    2  gamma
                    3: Alpha delta

                {root}\wide.txt:
                    1: wide alpha

                {root}\Sub\deep.cs:
                    1: // alpha

                7 matches across 6 files
                Left out: 1 binary file

                """);
    }

    [Test]
    public async Task HiddenFilesAreSearchedUnlessLeftOut()
    {
        using var scratch = TextScratch();
        var hidden = await Find(new("alpha", ""), scratch.Root);
        var notHidden = await Find(new("alpha", "", Hidden: false), scratch.Root);

        await Verify(
            new
            {
                hidden = Paths(hidden, scratch.Root),
                notHidden = Paths(notHidden, scratch.Root)
            })
            .Snapshot(
                """
                {
                  hidden: [
                    hidden.txt,
                    latin.txt,
                    marked.txt,
                    plain.txt,
                    wide.txt,
                    Sub\deep.cs
                  ],
                  notHidden: [
                    latin.txt,
                    marked.txt,
                    plain.txt,
                    wide.txt,
                    Sub\deep.cs
                  ]
                }
                """);
    }

    // A file named as a device is, which a redirect to nul leaves behind in a shell that isn't
    // Windows': Windows opens the device for it, which can't be read as a file. It is counted
    // as one that couldn't be read, and the files after it are still found.
    [Test]
    public async Task AFileNamedAsADeviceIsLeftOut()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, "a.txt", "alpha");
        Write(scratch.Root, "z.txt", "alpha");
        var device = $@"\\?\{scratch.At("nul")}";
        await File.WriteAllTextAsync(device, "alpha");
        try
        {
            var results = await Find(new("alpha", ""), scratch.Root);

            await Assert.That(Paths(results, scratch.Root)).IsEquivalentTo(["a.txt", "z.txt"]);
            await Assert.That(results.Counts.Unreadable).IsEqualTo(1);
        }
        finally
        {
            // By the same name, or the scratch folder couldn't be deleted.
            File.Delete(device);
        }
    }

    // In a file that ends its lines as Windows does, $ is each line's end, and . stops there.
    [Test]
    public async Task ARegexTakesEachLineToEndHoweverItIsEnded()
    {
        const string text = "foo\r\nbar foo\r\nfoo\nfoo";

        static List<string> Found(string pattern)
        {
            var matcher = Matcher.Create(new(pattern, "", Regex: true), out _)!;
            var matches = new List<(int Start, int Length)>();
            matcher.Find(text, matches);
            return matches
                .Select(_ => $"{_.Start}:{text.Substring(_.Start, _.Length)}")
                .ToList();
        }

        await Assert.That(Found("foo$")).IsEquivalentTo(["0:foo", "9:foo", "14:foo", "18:foo"]);
        await Assert.That(Found("^foo.*")).IsEquivalentTo(["0:foo", "14:foo", "18:foo"]);
        await Assert.That(Found("r.*")).IsEquivalentTo(["7:r foo"]);
    }

    // A line is what the results show as one: it ends at a line feed, or at the carriage return
    // before one, and at nothing else. A vertical tab, a form feed, as old C sources have
    // between functions, a next line, a line separator, as pasted text has, and a paragraph
    // separator are each within their line: . matches each, and neither ^ nor $ is at it. Each
    // ended a line: ^ replaced, to start each line with something, put it in the middle of one.
    [Test]
    public Task ARegexEndsALineOnlyAtItsLineEnding()
    {
        static string Found(char within)
        {
            var text = $"one{within}two\r\nthree{within}four\nfive{within}six";

            string Of(string pattern)
            {
                var matcher = Matcher.Create(new(pattern, "", Regex: true), out _)!;
                var matches = new List<(int Start, int Length)>();
                matcher.Find(text, matches);
                return string.Join(", ", matches.Select(_ => $"{_.Start}:{text.Substring(_.Start, _.Length).Replace(within, '|')}"));
            }

            return $"^ {Of("^")}; $ {Of("$")}; ^.*$ {Of("^.*$")}; e.[tfs] {Of("e.[tfs]")}";
        }

        return Verify(
            new Dictionary<string, string>
            {
                ["vertical tab"] = Found('\v'),
                ["form feed"] = Found('\f'),
                ["next line"] = Found('\u0085'),
                ["line separator"] = Found('\u2028'),
                ["paragraph separator"] = Found('\u2029')
            })
            .Snapshot(
                """
                {
                  form feed: ^ 0:, 9:, 20:; $ 7:, 19:, 28:; ^.*$ 0:one|two, 9:three|four, 20:five|six; e.[tfs] 2:e|t, 13:e|f, 23:e|s,
                  line separator: ^ 0:, 9:, 20:; $ 7:, 19:, 28:; ^.*$ 0:one|two, 9:three|four, 20:five|six; e.[tfs] 2:e|t, 13:e|f, 23:e|s,
                  next line: ^ 0:, 9:, 20:; $ 7:, 19:, 28:; ^.*$ 0:one|two, 9:three|four, 20:five|six; e.[tfs] 2:e|t, 13:e|f, 23:e|s,
                  paragraph separator: ^ 0:, 9:, 20:; $ 7:, 19:, 28:; ^.*$ 0:one|two, 9:three|four, 20:five|six; e.[tfs] 2:e|t, 13:e|f, 23:e|s,
                  vertical tab: ^ 0:, 9:, 20:; $ 7:, 19:, 28:; ^.*$ 0:one|two, 9:three|four, 20:five|six; e.[tfs] 2:e|t, 13:e|f, 23:e|s
                }
                """);
    }

    // A file that isn't UTF-8 is read a byte a character, so the … of one in Windows-1252, the
    // byte 85, is the next line character: Loading.*done finds "Loading… done" still, on the
    // one line the results show it as.
    [Test]
    public async Task ARegexFindsAcrossAnEllipsisInAFileThatIsNotUtf8()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        await File.WriteAllBytesAsync(scratch.At("log.txt"), [.. "Loading"u8, 0x85, .. " done\r\nnext\r\n"u8]);

        var results = await Find(new("Loading.*done$", "", Regex: true, ContextLines: 0), scratch.Root);

        await Assert.That(results.Files.Count).IsEqualTo(1);
        await Assert.That(results.FileAt(0).Lines.Select(_ => $"{_.Number}:{_.Text}")).IsEquivalentTo(["1:Loading\u0085 done"]);
    }

    // A carriage return with no line feed after it ends no line either, as the results show it
    // within its line: neither ^ nor $ is at it. Nor does . match one, as it matches none.
    [Test]
    public async Task ACarriageReturnAloneEndsNoLine()
    {
        const string text = "one\rtwo\r\nthree";

        static List<string> Found(string pattern)
        {
            var matcher = Matcher.Create(new(pattern, "", Regex: true), out _)!;
            var matches = new List<(int Start, int Length)>();
            matcher.Find(text, matches);
            return matches
                .Select(_ => $"{_.Start}:{text.Substring(_.Start, _.Length).Replace("\r", "<CR>")}")
                .ToList();
        }

        await Assert.That(Found("^")).IsEquivalentTo(["0:", "9:"], CollectionOrdering.Matching);
        await Assert.That(Found("$")).IsEquivalentTo(["7:", "14:"], CollectionOrdering.Matching);
        await Assert.That(Found(".+")).IsEquivalentTo(["0:one", "4:two", "9:three"], CollectionOrdering.Matching);
        await Assert.That(Found(@"e\st")).IsEquivalentTo(["2:e<CR>t"], CollectionOrdering.Matching);
    }

    // What turns each on and off in a pattern is followed: (?s) has . match any character at
    // all, a line ending too, to the end of the group it is in, or of (?s:) itself; (?-m) has $
    // only at the end of the text, where \Z is, each before the line ending the text ends with,
    // however it is ended, and never between its carriage return and its line feed. In a
    // class, and after a backslash, . and $ are themselves.
    [Test]
    public async Task ARegexFollowsWhatItsPatternTurnsOnAndOff()
    {
        const string text = "a.b$\r\nc\r\nd\r\n";

        static List<string> Found(string pattern)
        {
            var matcher = Matcher.Create(new(pattern, "", Regex: true), out _)!;
            var matches = new List<(int Start, int Length)>();
            matcher.Find(text, matches);
            return matches
                .Select(_ => $"{_.Start}:{text.Substring(_.Start, _.Length).Replace("\r", "<CR>").Replace("\n", "<LF>")}")
                .ToList();
        }

        await Assert.That(Found("(?s)b.*c")).IsEquivalentTo(["2:b$<CR><LF>c"]);
        await Assert.That(Found("(?s:b.*c).")).IsEmpty();
        await Assert.That(Found("(b(?s).*c).")).IsEmpty();
        await Assert.That(Found("(?s)b.*(?-s)c.*")).IsEquivalentTo(["2:b$<CR><LF>c"]);
        await Assert.That(Found("(?-m)$")).IsEquivalentTo(["10:", "12:"], CollectionOrdering.Matching);
        await Assert.That(Found(@"\w\Z")).IsEquivalentTo(["9:d"]);
        await Assert.That(Found(@"\w$")).IsEquivalentTo(["6:c", "9:d"], CollectionOrdering.Matching);
        await Assert.That(Found(@"a\.b\$")).IsEquivalentTo(["0:a.b$"]);
        await Assert.That(Found("[.$]+")).IsEquivalentTo(["1:.", "3:$"], CollectionOrdering.Matching);
        await Assert.That(Found("a(?#.$)[.]b")).IsEquivalentTo(["0:a.b"]);
        await Verify(
            new Dictionary<string, string>
            {
                ["any character of a line"] = Matcher.EitherLineEnding("a.*b"),
                ["a line's end"] = Matcher.EitherLineEnding("a$"),
                ["the text's end"] = Matcher.EitherLineEnding(@"a\Z"),
                ["not each line's end"] = Matcher.EitherLineEnding("(?-m)a$"),
                ["any character at all"] = Matcher.EitherLineEnding("(?s)a.(?-s)b."),
                ["to the end of its group"] = Matcher.EitherLineEnding("(a(?s).)."),
                ["for a group of its own"] = Matcher.EitherLineEnding("(?is-m:a.$)b.$"),
                ["after a backslash"] = Matcher.EitherLineEnding(@"a\.b\$"),
                ["in a class"] = Matcher.EitherLineEnding("[.$]"),
                ["in a comment"] = Matcher.EitherLineEnding("a(?#.$)b"),
                ["a control character"] = Matcher.EitherLineEnding(@"\c[.")
            })
            .Snapshot(
                """
                {
                  a control character: \c[[^\r\n],
                  a line's end: a(?=\r\n|(?<!\r)\n|\z),
                  after a backslash: a\.b\$,
                  any character at all: (?s)a.(?-s)b[^\r\n],
                  any character of a line: a[^\r\n]*b,
                  for a group of its own: (?is-m:a.(?=\r\n\z|(?<!\r)\n\z|\z))b[^\r\n](?=\r\n|(?<!\r)\n|\z),
                  in a class: [.$],
                  in a comment: a(?#.$)b,
                  not each line's end: (?-m)a(?=\r\n\z|(?<!\r)\n\z|\z),
                  the text's end: a(?=\r\n\z|(?<!\r)\n\z|\z),
                  to the end of its group: (a(?s).)[^\r\n]
                }
                """);
    }

    // A pattern .NET can't read says why of the pattern as typed, not of what it is rewritten
    // as to find each line's end, which is longer, and wrong where it says it went wrong.
    [Test]
    public async Task APatternThatCantBeReadIsQuotedAsTyped()
    {
        Matcher.Create(new("a.*$(", "", Regex: true, WholeWord: true), out var error);

        await Assert.That(error).IsEqualTo("The pattern can't be read: Invalid pattern 'a.*$(' at offset 5. Not enough )'s.");
    }

    // \n in a pattern matches a line ended as Windows ends it too, as in VS Code: foo\nbar finds
    // foo at one line's end and bar at the next's start however the file ends its lines, and
    // [^\n]* stops before the carriage return. \\n is a backslash and an n.
    [Test]
    public async Task ANewLineMatchesEitherLineEnding()
    {
        const string text = "foo\r\nbar\nfoo\nbar\r\nfoo\r\n\r\nbar x\\ny";

        static List<string> Found(string pattern)
        {
            var matcher = Matcher.Create(new(pattern, "", Regex: true), out _)!;
            var matches = new List<(int Start, int Length)>();
            matcher.Find(text, matches);
            return matches
                .Select(_ => $"{_.Start}:{text.Substring(_.Start, _.Length).Replace("\r", "<CR>").Replace("\n", "<LF>")}")
                .ToList();
        }

        await Assert.That(Found(@"foo\nbar")).IsEquivalentTo(["0:foo<CR><LF>bar", "9:foo<LF>bar"], CollectionOrdering.Matching);
        await Assert.That(Found(@"foo\n+bar")).IsEquivalentTo(["0:foo<CR><LF>bar", "9:foo<LF>bar", "18:foo<CR><LF><CR><LF>bar"], CollectionOrdering.Matching);
        await Assert.That(Found(@"bar[^\n]*")).IsEquivalentTo(["5:bar", "13:bar", "25:bar x\\ny"], CollectionOrdering.Matching);
        await Assert.That(Found(@"x\\ny")).IsEquivalentTo(["29:x\\ny"]);
        await Verify(
            new Dictionary<string, string>
            {
                ["line feed"] = Matcher.EitherLineEnding(@"foo\nbar"),
                ["quantified"] = Matcher.EitherLineEnding(@"\n+"),
                ["in a class"] = Matcher.EitherLineEnding(@"[^\n]"),
                ["] first in a class"] = Matcher.EitherLineEnding(@"[]\n]"),
                ["subtracted"] = Matcher.EitherLineEnding(@"[\s-[\n]]\n"),
                ["backslash"] = Matcher.EitherLineEnding(@"\\n"),
                ["escaped bracket"] = Matcher.EitherLineEnding(@"\[\n\]"),
                ["none"] = Matcher.EitherLineEnding(@"\r\t")
            })
            .Snapshot(
                """
                {
                  backslash: \\n,
                  escaped bracket: \[(?:\r?\n)\],
                  in a class: [^\r\n],
                  line feed: foo(?:\r?\n)bar,
                  none: \r\t,
                  quantified: (?:\r?\n)+,
                  subtracted: [\s-[\r\n]](?:\r?\n),
                  ] first in a class: []\r\n]
                }
                """);
    }

    // Lines either side of each match, ".." where lines are left out between them, and a match
    // over two lines putting both in.
    [Test]
    public async Task ContextAndGaps()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var lines = Enumerable.Range(1, 20).Select(_ => $"line {_}").ToList();
        lines[2] = "line 3 has needle";
        lines[14] = "line 15 has needle";
        lines[15] = "and needle again";
        await File.WriteAllTextAsync(scratch.At("lines.txt"), string.Join("\r\n", lines));

        var results = await Find(new("needle", ""), scratch.Root);
        var overLines = await Find(new(@"needle\r?\nand", "", Regex: true, ContextLines: 0), scratch.Root);

        await Verify(
            new
            {
                context = Text(results, scratch.Root),
                overLines = Text(overLines, scratch.Root)
            })
            .Snapshot(
                """
                {
                  context:
                Searched 1 file for "needle"

                {root}\lines.txt:
                    1  line 1
                    2  line 2
                    3: line 3 has needle
                    4  line 4
                    5  line 5
                   ..
                   13  line 13
                   14  line 14
                   15: line 15 has needle
                   16: and needle again
                   17  line 17
                   18  line 18

                3 matches across 1 file
                ,
                  overLines:
                Searched 1 file for "needle\r?\nand" (regex)

                {root}\lines.txt:
                   15: line 15 has needle
                   16: and needle again

                1 match across 1 file

                }
                """);
    }

    // A file is looked through as bytes before it is decoded, and left undecoded when they can't
    // hold a match. That must never leave out one that does: what is found in each is what
    // .NET's own search of its text finds, ı matching I and ſ S in any case.
    [Test]
    public async Task LookingThroughTheBytesFirstMissesNothing()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var files = new Dictionary<string, (byte[] Bytes, string Text)>
        {
            ["dotless.txt"] = Utf8("a fıle here"),
            ["longs.txt"] = Utf8("a ſtring here"),
            ["marked.txt"] = ([.. new UTF8Encoding(true).GetPreamble(), .. "File here"u8.ToArray()], "File here"),
            ["latin.txt"] = ([.. "caf"u8, 0xE9, .. " FILE"u8], "café FILE"),
            ["wide.txt"] = ([.. new UnicodeEncoding(false, true).GetPreamble(), .. Encoding.Unicode.GetBytes("wide file")], "wide file"),
            ["none.txt"] = Utf8("nothing to see")
        };
        foreach (var (name, (bytes, _)) in files)
        {
            await File.WriteAllBytesAsync(scratch.At(name), bytes);
        }

        foreach (var query in new FindQuery[] {new("file", ""), new("FILE", ""), new("string", ""), new("file", "", CaseSensitive: true)})
        {
            var found = Paths(await Find(query, scratch.Root), scratch.Root);
            var expected = files
                .Where(_ => _.Value.Text.Contains(query.Find, query.CaseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
                .Select(_ => _.Key)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToList();
            await Assert.That(found.Order(StringComparer.OrdinalIgnoreCase)).IsEquivalentTo(expected, CollectionOrdering.Matching);
        }
    }

    static (byte[] Bytes, string Text) Utf8(string text) =>
        (Encoding.UTF8.GetBytes(text), text);

    // A big file is looked through a megabyte at a time before it is read whole: a match across
    // two of those is still found, and a big file without one isn't read whole at all.
    [Test]
    public async Task AMatchAcrossTheChunksOfABigFile()
    {
        const int chunk = 1024 * 1024;
        using var scratch = new CodeCommandsTests.Scratch();
        var across = new byte[chunk * 3];
        Array.Fill(across, (byte) 'a');
        "Needle"u8.CopyTo(across.AsSpan(chunk - 3));
        await File.WriteAllBytesAsync(scratch.At("across.txt"), across);
        var without = new byte[chunk * 3];
        Array.Fill(without, (byte) 'a');
        await File.WriteAllBytesAsync(scratch.At("without.txt"), without);

        var anyCase = await Find(new("needle", ""), scratch.Root);
        var matchCase = await Find(new("Needle", "", CaseSensitive: true), scratch.Root);

        await Assert.That(Paths(anyCase, scratch.Root)).IsEquivalentTo(["across.txt"]);
        await Assert.That(Paths(matchCase, scratch.Root)).IsEquivalentTo(["across.txt"]);
        await Assert.That(anyCase.FileAt(0).Lines[0].Column).IsEqualTo(chunk - 2);
    }

    // A line of minified script is cut down round its first match.
    [Test]
    public async Task ALongLineIsCut()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        await File.WriteAllTextAsync(scratch.At("min.js"), new string('a', 500) + "needle" + new string('b', 500));

        var results = await Find(new("needle", ""), scratch.Root);
        var line = results.FileAt(0).Lines[0];

        await Verify(
            new
            {
                line.Text.Length,
                start = line.Text[..10],
                match = line.Text.Substring(line.Matches[0].Start, line.Matches[0].Length),
                line.Column
            })
            .Snapshot(
                """
                {
                  Length: 302,
                  start: …aaaaaaaaa,
                  match: needle,
                  Column: 501
                }
                """);
    }

    [Test]
    public Task Matching()
    {
        const string text = "Foo foo food FOO _foo foo_ f.o\nBar";

        static string Found(FindQuery query)
        {
            var matcher = Matcher.Create(query, out var error);
            if (matcher == null)
            {
                return $"error: {error}";
            }

            var matches = new List<(int Start, int Length)>();
            matcher.Find(text, matches);
            return string.Join(", ", matches.Select(_ => $"{_.Start}:{text.Substring(_.Start, _.Length).Replace("\n", "\\n")}"));
        }

        return Verify(
            new Dictionary<string, string>
            {
                ["any case"] = Found(new("foo", "")),
                ["case sensitive"] = Found(new("foo", "", CaseSensitive: true)),
                ["whole word"] = Found(new("foo", "", WholeWord: true)),
                ["whole word, case sensitive"] = Found(new("foo", "", CaseSensitive: true, WholeWord: true)),
                ["regex"] = Found(new("f.o", "", Regex: true)),
                ["regex, whole word"] = Found(new("f.o", "", Regex: true, WholeWord: true)),
                ["regex over lines"] = Found(new(@"f\.o\nB", "", Regex: true)),
                ["dot as text"] = Found(new("f.o", "")),
                ["nothing"] = Found(new("", "")),
                ["bad pattern"] = Found(new("(", "", Regex: true))
            })
            .Snapshot(
                """
                {
                  any case: 0:Foo, 4:foo, 8:foo, 13:FOO, 18:foo, 22:foo,
                  bad pattern: error: The pattern can't be read: Invalid pattern '(' at offset 1. Not enough )'s.,
                  case sensitive: 4:foo, 8:foo, 18:foo, 22:foo,
                  dot as text: 27:f.o,
                  nothing: error: Type what to find.,
                  regex: 0:Foo, 4:foo, 8:foo, 13:FOO, 18:foo, 22:foo, 27:f.o,
                  regex over lines: 27:f.o\nB,
                  regex, whole word: 0:Foo, 4:foo, 13:FOO, 27:f.o,
                  whole word: 0:Foo, 4:foo, 13:FOO,
                  whole word, case sensitive: 4:foo
                }
                """);
    }

    // Whole word wants no letter, digit or underscore either side of what a pattern finds, as
    // of plain text, whatever it starts and ends with. A word's edge was asked for either side,
    // which a $, a # or a ( has only against a word: \$foo was found run into one, x$foo, which
    // Replace then replaced, and not where it stood alone.
    [Test]
    [Arguments("a $foo b x$foo $foo_", "$foo", @"\$foo", "2")]
    [Arguments("#region A\n x#region", "#region", "#region", "0")]
    [Arguments("foo() foo(x", "foo(", @"foo\(", "0")]
    [Arguments("née nées née", "née", "n.e", "0, 9")]
    public async Task WholeWordIsOfAPatternAsOfText(string text, string plain, string pattern, string starts)
    {
        string Found(FindQuery query)
        {
            var matches = new List<(int Start, int Length)>();
            Matcher.Create(query, out _)!.Find(text, matches);
            return string.Join(", ", matches.Select(_ => _.Start));
        }

        await Assert.That(Found(new(plain, "", WholeWord: true))).IsEqualTo(starts);
        await Assert.That(Found(new(pattern, "", Regex: true, WholeWord: true))).IsEqualTo(starts);
    }

    // In a repository, only what git doesn't ignore: a tracked file in an ignored folder still,
    // and a repository nested in it by what that one ignores. Asked to, everything.
    [Test]
    public async Task WhatGitIgnoresIsLeftOutUnlessAskedFor()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.At("repo");
        Directory.CreateDirectory(repo);
        CodeCommandsTests.Scratch.Git(repo, "init");
        Write(repo, ".gitignore", "bin/\n*.log\n");
        Write(repo, @"src\Code.cs", "alpha");
        Write(repo, @"bin\Built.cs", "alpha");
        Write(repo, @"bin\Tracked.cs", "alpha");
        Write(repo, "run.log", "alpha");
        CodeCommandsTests.Scratch.Git(repo, "add", "-f", "bin/Tracked.cs");
        var nested = Path.Combine(repo, "Nested");
        Directory.CreateDirectory(nested);
        CodeCommandsTests.Scratch.Git(nested, "init");
        Write(nested, ".gitignore", "out/\n");
        Write(nested, "Kept.txt", "alpha");
        Write(nested, @"out\Left.txt", "alpha");

        var listed = new List<string>();
        GitScope? List(string top)
        {
            listed.Add(Path.GetRelativePath(scratch.Root, top));
            return GitScope.List(top, Cancel.None);
        }

        var notIgnored = await Find(new("alpha", ""), repo, List);
        var fromInside = await Find(new("alpha", ""), Path.Combine(repo, "src"), List);
        var everything = await Find(new("alpha", "", IncludeIgnored: true), repo, List);

        await Verify(
            new
            {
                notIgnored = Paths(notIgnored, repo),
                fromInside = Paths(fromInside, repo),
                everything = Paths(everything, repo),
                listed
            })
            .Snapshot(
                """
                {
                  notIgnored: [
                    bin\Tracked.cs,
                    Nested\Kept.txt,
                    src\Code.cs
                  ],
                  fromInside: [
                    src\Code.cs
                  ],
                  everything: [
                    run.log,
                    bin\Built.cs,
                    bin\Tracked.cs,
                    Nested\Kept.txt,
                    Nested\out\Left.txt,
                    src\Code.cs
                  ],
                  listed: [
                    repo,
                    repo\Nested,
                    repo
                  ]
                }
                """);
    }

    // In the code folder, which Lode watches, what git lists of a repository is kept until
    // something in it changes, so searching it again doesn't start git again. The window tests
    // of the Changes and History panes forget all GitCache knows when done, as PaneStubs does,
    // and the Find in Files ones keep what is listed, so this takes turns with them.
    [Test]
    [NotInParallel("windows")]
    public async Task WhatGitListsIsKeptInTheCodeFolderTillTheRepositoryChanges()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.At("Repo");
        Directory.CreateDirectory(repo);
        CodeCommandsTests.Scratch.Git(repo, "init");
        Write(repo, "first.txt", "alpha");
        GitCache.Watch(code.Root);
        // As the strip open keeps it.
        using var kept = GitCache.KeepSearchable();
        try
        {
            // What git init wrote heard first, so it isn't taken for a change after the listing.
            await Task.Delay(1500);
            var listed = 0;
            GitScope? List()
            {
                listed++;
                return GitScope.List(repo, Cancel.None);
            }

            var first = GitCache.Searchable(repo, List);
            var again = GitCache.Searchable(repo, List);
            var whileQuiet = listed;

            Write(repo, "second.txt", "alpha");
            var waited = Stopwatch.StartNew();
            GitScope? afterChange = null;
            while (listed == whileQuiet &&
                   waited.Elapsed < TimeSpan.FromSeconds(10))
            {
                await Task.Delay(50);
                afterChange = GitCache.Searchable(repo, List);
            }

            await Assert.That(whileQuiet).IsEqualTo(1);
            await Assert.That(again).IsSameReferenceAs(first);
            await Assert.That(listed).IsEqualTo(2);
            await Assert.That(afterChange!.HasFile(Path.Combine(repo, "second.txt"))).IsTrue();
        }
        finally
        {
            GitCache.LetGo(code.Root);
        }
    }

    // What git lists is kept only while something keeps it, a Find in Files strip open in a
    // window: once nothing does, it is let go of, and listed again every time till something
    // keeps it again. Nor is what a search running on lists kept, once it closed meanwhile.
    [Test]
    [NotInParallel("windows")]
    public async Task WhatGitListsIsLetGoOnceNothingKeepsIt()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = code.At("Repo");
        Directory.CreateDirectory(repo);
        CodeCommandsTests.Scratch.Git(repo, "init");
        Write(repo, "first.txt", "alpha");
        GitCache.Watch(code.Root);
        var kept = GitCache.KeepSearchable();
        var other = GitCache.KeepSearchable();
        try
        {
            // What git init wrote heard first, so it isn't taken for a change after the listing.
            await Task.Delay(1500);
            var listed = 0;

            GitScope? List()
            {
                listed++;
                return GitScope.List(repo, Cancel.None);
            }

            var first = GitCache.Searchable(repo, List);
            other.Dispose();
            var whileOneKeepsIt = GitCache.Searchable(repo, List);
            kept.Dispose();
            GitCache.Searchable(repo, List);
            GitCache.Searchable(repo, List);
            var listedWhileNothingKeepsIt = listed;

            kept = GitCache.KeepSearchable();
            GitCache.Searchable(
                repo,
                () =>
                {
                    kept.Dispose();
                    return List();
                });
            kept = GitCache.KeepSearchable();
            var afterClosingMeanwhile = GitCache.Searchable(repo, List);
            var again = GitCache.Searchable(repo, List);

            await Assert.That(whileOneKeepsIt).IsSameReferenceAs(first);
            await Assert.That(listedWhileNothingKeepsIt).IsEqualTo(3);
            await Assert.That(listed).IsEqualTo(5);
            await Assert.That(again).IsSameReferenceAs(afterClosingMeanwhile);
        }
        finally
        {
            kept.Dispose();
            other.Dispose();
            GitCache.LetGo(code.Root);
        }
    }

    // A repository's ignore rules are read the once, for every folder with nothing in it git
    // lists that is asked about, a bin or an empty one in each project say, from however many
    // threads at once: the repository was opened, and its rules read, again for each. What
    // each is said to be is the same: ignored by a pattern at the top or one further down, or
    // in a folder that is, and otherwise not.
    [Test]
    public async Task TheIgnoreRulesAreReadOnceForEveryFolderAskedAbout()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.At("repo");
        Directory.CreateDirectory(repo);
        CodeCommandsTests.Scratch.Git(repo, "init");
        Write(repo, ".gitignore", "bin/\n");
        Write(repo, @"src\.gitignore", "Out/\n!Project3/Out/\n");
        Write(repo, @"src\Code.cs", "alpha");
        var projects = Enumerable.Range(0, 40).Select(_ => Path.Combine(repo, "src", $"Project{_}")).ToList();
        foreach (var project in projects)
        {
            Directory.CreateDirectory(Path.Combine(project, "bin", "Debug"));
            Directory.CreateDirectory(Path.Combine(project, "Out"));
            Directory.CreateDirectory(Path.Combine(project, "Empty"));
        }

        var scope = GitScope.List(repo, Cancel.None)!;
        var opened = 0;
        var open = GitScope.OpenRepository;

        // Only this repository's: another test's search may be asking of its own meanwhile.
        GitScope.OpenRepository = _ =>
        {
            if (_ == repo)
            {
                Interlocked.Increment(ref opened);
            }

            return open(_);
        };
        var allowed = new ConcurrentDictionary<string, bool>();
        try
        {
            Parallel.ForEach(
                projects,
                _ =>
                {
                    foreach (var folder in new[] {"bin", @"bin\Debug", "Out", "Empty"})
                    {
                        var path = Path.Combine(_, folder);
                        allowed[Path.GetRelativePath(Path.Combine(repo, "src"), path)] = scope.AllowsFolder(path);
                    }
                });
        }
        finally
        {
            GitScope.OpenRepository = open;
        }

        await Assert.That(opened).IsEqualTo(1);
        await Assert.That(allowed.Count).IsEqualTo(160);
        await Assert.That(allowed.Where(_ => _.Value).Select(_ => _.Key).Order(StringComparer.Ordinal))
            .IsEquivalentTo(projects.Select(_ => $@"{Path.GetFileName(_)}\Empty").Append(@"Project3\Out").Order(StringComparer.Ordinal), CollectionOrdering.Matching);
    }

    // The set of files is made as large as all it can hold from the start, rather than grown as
    // it fills: each time it grew it dropped what it held, which for a large repository went to
    // the large object heap, which isn't compacted.
    [Test]
    public async Task TheSetOfFilesIsMadeOnce()
    {
        var listed = string.Concat(Enumerable.Range(0, 10_000).Select(_ => $"src/File{_}.cs\0"));

        var scope = GitScope.Parse(@"C:\Repo", new StringReader(listed));

        await Assert.That(scope.Count).IsEqualTo(10_000);
        await Assert.That(scope.Capacity).IsEqualTo(new HashSet<string>(10_000).Capacity);
    }

    // What git lists is read as it comes, a few characters at a time, as from its pipe, never as
    // one string of all of it, which for a large repository went to the large object heap. A
    // path the characters read end inside of is the same path once the rest come, and the last,
    // which git didn't end with a nul, is listed too.
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(7)]
    [Arguments(8192)]
    public async Task WhatGitListsIsReadAsItComes(int size)
    {
        const string listed = "README.md\0src/App/Program.cs\0src/App/Views/Main.cs\0docs/Guide.md\0Nested/\0src/Last.cs";

        var scope = GitScope.Parse(@"C:\Repo", new Trickle(listed, size));

        await Assert.That(scope.Count).IsEqualTo(5);
        await Assert.That(scope.HasFile(@"C:\Repo\README.md")).IsTrue();
        await Assert.That(scope.HasFile(@"C:\Repo\src\App\Program.cs")).IsTrue();
        await Assert.That(scope.HasFile(@"C:\Repo\src\App\Views\Main.cs")).IsTrue();
        await Assert.That(scope.HasFile(@"C:\Repo\docs\Guide.md")).IsTrue();
        await Assert.That(scope.HasFile(@"C:\Repo\src\Last.cs")).IsTrue();
        await Assert.That(scope.HasFile(@"C:\Repo\src\App")).IsFalse();
        await Assert.That(scope.HasFolder(@"C:\Repo\src\App\Views")).IsTrue();
        await Assert.That(scope.HasFolder(@"C:\Repo\Nested")).IsTrue();
        await Assert.That(scope.HasFile(@"C:\Repo\Nested")).IsFalse();
    }

    // Gives what it holds a few characters at a time, as a pipe gives git's output, and won't give
    // it all as one string.
    sealed class Trickle(string text, int size) : TextReader
    {
        int at;

        public override int Read(char[] buffer, int index, int count)
        {
            var length = Math.Min(Math.Min(count, size), text.Length - at);
            text.CopyTo(at, buffer, index, length);
            at += length;
            return length;
        }

        public override string ReadToEnd() =>
            throw new InvalidOperationException("Read as one string");
    }

    // The repositories git couldn't list are read for the results' summary while the search is
    // still going, each time the list is drawn, and added to by the walk, on its own thread, as
    // it comes to each. Read as the list they were added to, an add landing part way through a
    // read threw, in the window: what is read is what there was when it was asked for.
    [Test]
    public async Task TheRepositoriesNotListedAreReadWhileTheyAreAddedTo()
    {
        var report = new SearchWalk.Report();
        report.NotListed("one");
        var read = new List<string>();

        foreach (var repo in report.Unlisted)
        {
            read.Add(repo);
            report.NotListed("two");
        }

        await Assert.That(read).IsEquivalentTo(["one"]);
        await Assert.That(report.Unlisted).IsEquivalentTo(["one", "two"], CollectionOrdering.Matching);
    }

    // Git not taking the repository, it is searched whole, and the results say so.
    [Test]
    public async Task ARepositoryGitCantListIsSearchedWhole()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var repo = scratch.At("repo");
        Directory.CreateDirectory(Path.Combine(repo, ".git"));
        Write(repo, @"bin\Built.cs", "alpha");

        var results = await Find(new("alpha", ""), repo, _ => null);

        await Verify(Text(results, scratch.Root))
            .Snapshot(
                """
                Searched 1 file for "alpha"

                {root}\repo\bin\Built.cs:
                    1: alpha

                1 match across 1 file
                Git couldn't list what it ignores in {root}\repo, so all of it was searched

                """);
    }

    [Test]
    public Task Where()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Directory.CreateDirectory(scratch.At("Source"));
        Directory.CreateDirectory(scratch.At("Docs"));
        Directory.CreateDirectory(scratch.At("{One,Two}"));

        object Parsed(string text)
        {
            var where = SearchWhere.Parse(text, scratch.Root, [scratch.At("Docs"), scratch.At("Source")], out var error);
            if (where == null)
            {
                return $"error: {error?.Replace(scratch.Root, "{root}")}";
            }

            return new
            {
                roots = where.Roots.Select(_ => _.Replace(scratch.Root, "{root}")),
                includes = where.Includes.Select(_ => _.ToString()),
                excludes = where.Excludes.Select(_ => _.ToString())
            };
        }

        return Verify(
            new Dictionary<string, object>
            {
                ["empty"] = Parsed(""),
                ["relative folder"] = Parsed("Source"),
                ["full folder and patterns"] = Parsed($"{scratch.At("Docs")}, *.cs, -*.min.js, -node_modules/, -*\\obj\\"),
                ["open folders"] = Parsed("<open folders>, *.md"),
                ["missing"] = Parsed("Nowhere"),
                ["the same folder twice"] = Parsed("Source, source"),
                ["braces"] = Parsed("{Source,Docs}, *.{ts,tsx}, -{bin,obj}/, src/{App,Lib{,s}}/*.cs"),
                ["braces in quotes"] = Parsed("\"{One,Two}\"")
            })
            .Snapshot(
                """
                {
                  braces: {
                    roots: [
                      {root}\Source,
                      {root}\Docs
                    ],
                    includes: [
                      *.ts,
                      *.tsx,
                      src\App\*.cs,
                      src\Lib\*.cs,
                      src\Libs\*.cs
                    ],
                    excludes: [
                      bin\,
                      obj\
                    ]
                  },
                  braces in quotes: {
                    roots: [
                      {root}\{One,Two}
                    ],
                    includes: [],
                    excludes: []
                  },
                  empty: {
                    roots: [
                      {root}
                    ],
                    includes: [],
                    excludes: []
                  },
                  full folder and patterns: {
                    roots: [
                      {root}\Docs
                    ],
                    includes: [
                      *.cs
                    ],
                    excludes: [
                      *.min.js,
                      node_modules\,
                      *\obj\
                    ]
                  },
                  missing: error: There's no folder or file Nowhere.,
                  open folders: {
                    roots: [
                      {root}\Docs,
                      {root}\Source
                    ],
                    includes: [
                      *.md
                    ],
                    excludes: []
                  },
                  relative folder: {
                    roots: [
                      {root}\Source
                    ],
                    includes: [],
                    excludes: []
                  },
                  the same folder twice: {
                    roots: [
                      {root}\Source
                    ],
                    includes: [],
                    excludes: []
                  }
                }
                """);
    }

    // Opening the strip on another folder changes Where's folder, keeping its patterns, unless
    // it searches the open folders.
    [Test]
    public Task WhereWithAnotherFolder() =>
        Verify(
            new[]
            {
                SearchWhere.WithFolder(@"C:\Code, *.cs, -bin\", @"D:\Other"),
                SearchWhere.WithFolder("", @"D:\Other"),
                SearchWhere.WithFolder("<open folders>, *.cs", @"D:\Other"),
                SearchWhere.WithFolder(@"{C:\Code,C:\Docs}, *.{ts,tsx}, -{bin,obj}\", @"D:\Other")
            })
            .Snapshot(
                """
                [
                  D:\Other, *.cs, -bin\,
                  D:\Other,
                  <open folders>, *.cs,
                  D:\Other, *.{ts,tsx}, -{bin,obj}\
                ]
                """);

    [Test]
    public async Task IncludesAndExcludes()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, @"src\App.cs", "alpha");
        Write(scratch.Root, @"src\App.min.js", "alpha");
        Write(scratch.Root, @"src\App.js", "alpha");
        Write(scratch.Root, @"src\obj\Gen.cs", "alpha");
        Write(scratch.Root, @"node_modules\lib.js", "alpha");

        var cs = await Find(new("alpha", "*.cs"), scratch.Root);
        var notMinified = await Find(new("alpha", "*.js, -*.min.js, -node_modules\\"), scratch.Root);
        var notObj = await Find(new("alpha", @"-*\obj\"), scratch.Root);

        await Verify(
            new
            {
                cs = Paths(cs, scratch.Root),
                notMinified = Paths(notMinified, scratch.Root),
                notObj = Paths(notObj, scratch.Root)
            })
            .Snapshot(
                """
                {
                  cs: [
                    src\App.cs,
                    src\obj\Gen.cs
                  ],
                  notMinified: [
                    src\App.js
                  ],
                  notObj: [
                    node_modules\lib.js,
                    src\App.cs,
                    src\App.js,
                    src\App.min.js
                  ]
                }
                """);
    }

    // A pattern with a slash in it is matched against the path from the folder searched, either
    // slash, its * going across them.
    [Test]
    public async Task PatternsWithASlashMatchThePath()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, @"src\App.cs", "alpha");
        Write(scratch.Root, @"src\obj\Gen.cs", "alpha");
        Write(scratch.Root, @"tests\App.cs", "alpha");
        Write(scratch.Root, @"tests\obj\Gen.cs", "alpha");

        await Verify(await PathsFound(scratch.Root, @"src\*.cs", "SRC/App.?s", @"-src\obj\", @"-*\obj\Gen.cs"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  src\*.cs: [
                    src\App.cs,
                    src\obj\Gen.cs
                  ],
                  SRC/App.?s: [
                    src\App.cs
                  ],
                  -src\obj\: [
                    src\App.cs,
                    tests\App.cs,
                    tests\obj\Gen.cs
                  ],
                  -*\obj\Gen.cs: [
                    src\App.cs,
                    tests\App.cs
                  ]
                }
                """);
    }

    // ** as a part of its own, a slash after it, is any number of folders, none among them, as
    // in VS Code and .gitignore: src/**/*.cs takes the files in src itself, and -**/node_modules
    // leaves out the one at the top as well as those further down.
    [Test]
    public async Task AnyFoldersCanBeNone()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, "Top.cs", "alpha");
        Write(scratch.Root, @"src\App.cs", "alpha");
        Write(scratch.Root, @"src\obj\Gen.cs", "alpha");
        Write(scratch.Root, @"src\deep\obj\Deep.cs", "alpha");
        Write(scratch.Root, @"node_modules\lib.js", "alpha");
        Write(scratch.Root, @"src\node_modules\lib.js", "alpha");

        await Verify(await PathsFound(scratch.Root, "src/**/*.cs", @"**\*.cs", "src/**/obj/*.cs", "-**/node_modules"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  src/**/*.cs: [
                    src\App.cs,
                    src\deep\obj\Deep.cs,
                    src\obj\Gen.cs
                  ],
                  **\*.cs: [
                    Top.cs,
                    src\App.cs,
                    src\deep\obj\Deep.cs,
                    src\obj\Gen.cs
                  ],
                  src/**/obj/*.cs: [
                    src\deep\obj\Deep.cs,
                    src\obj\Gen.cs
                  ],
                  -**/node_modules: [
                    Top.cs,
                    src\App.cs,
                    src\deep\obj\Deep.cs,
                    src\obj\Gen.cs
                  ]
                }
                """);
    }

    // Braces are alternatives, as in VS Code's files to include, the commas between them not
    // ending the entry: *.{ts,tsx} is *.ts and *.tsx, rather than *.{ts and a folder tsx} that
    // isn't there. Braces in braces too, and in a folder's part of a pattern.
    [Test]
    public async Task BracesAreAlternatives()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, @"src\App.ts", "alpha");
        Write(scratch.Root, @"src\View.tsx", "alpha");
        Write(scratch.Root, @"src\Old.js", "alpha");
        Write(scratch.Root, @"src\Old.jsx", "alpha");
        Write(scratch.Root, @"tests\App.ts", "alpha");
        Write(scratch.Root, @"docs\App.ts", "alpha");
        Write(scratch.Root, @"bin\App.ts", "alpha");

        await Verify(await PathsFound(scratch.Root, "*.{ts,tsx}", "*.{ts,js{,x}}", "{src,tests}/*.ts", "-{bin,docs}/, *.ts"))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  *.{ts,tsx}: [
                    bin\App.ts,
                    docs\App.ts,
                    src\App.ts,
                    src\View.tsx,
                    tests\App.ts
                  ],
                  *.{ts,js{,x}}: [
                    bin\App.ts,
                    docs\App.ts,
                    src\App.ts,
                    src\Old.js,
                    src\Old.jsx,
                    tests\App.ts
                  ],
                  {src,tests}/*.ts: [
                    src\App.ts,
                    tests\App.ts
                  ],
                  -{bin,docs}/, *.ts: [
                    src\App.ts,
                    tests\App.ts
                  ]
                }
                """);
    }

    // A folder's name can have a comma in it, which otherwise ends an entry: in quotes it is the
    // one entry, and Where is given such a folder in them.
    [Test]
    public async Task AFolderWithACommaInItsName()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, @"Smith, John\notes.txt", "alpha");
        Write(scratch.Root, @"Smith, John\notes.md", "alpha");
        var folder = scratch.At("Smith, John");

        var where = SearchWhere.WithFolder(@"C:\Elsewhere, *.txt", folder);
        var results = await Find(new("alpha", where), scratch.Root);

        await Assert.That(where).IsEqualTo($"\"{folder}\", *.txt");
        await Assert.That(Paths(results, scratch.Root)).IsEquivalentTo([@"Smith, John\notes.txt"]);
    }

    // Folders one within another, as the open folders can be, and a file named that is in one
    // of them: each file is found the once, or Replace would replace in it twice.
    [Test]
    public async Task AFileUnderTwoOfTheFoldersIsFoundOnce()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, "Top.cs", "alpha");
        Write(scratch.Root, @"src\App.cs", "alpha");
        Write(scratch.Root, @"src\obj\Gen.cs", "alpha");

        var outerFirst = await Find(new("alpha", $@"{scratch.Root}, src, src\obj\Gen.cs"), scratch.Root);
        var innerFirst = await Find(new("alpha", $@"src\obj\Gen.cs, src, {scratch.Root}"), scratch.Root);

        await Assert.That(Paths(outerFirst, scratch.Root)).IsEquivalentTo(["Top.cs", @"src\App.cs", @"src\obj\Gen.cs"]);
        await Assert.That(Paths(innerFirst, scratch.Root)).IsEquivalentTo([@"src\obj\Gen.cs", @"src\App.cs", "Top.cs"], CollectionOrdering.Matching);
    }

    [Test]
    public async Task RowsAndTheMatchesTheyGoTo()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, "a.txt", "one\nneedle\nthree\nfour\nfive\nsix\nneedle");
        Write(scratch.Root, "b.txt", "needle");
        var results = await Find(new("needle", "", ContextLines: 1), scratch.Root);

        var rows = Enumerable.Range(0, results.RowCount)
            .Select(_ => $"{results.RowAt(_)}  {results.TextOf(results.RowAt(_)).Replace(scratch.Root, "{root}")}")
            .ToList();
        var forward = new List<int>();
        for (var at = results.NextMatchRow(0, true); at >= 0; at = results.NextMatchRow(at + 1, true))
        {
            forward.Add(at);
        }

        results.Remove(0);

        await Verify(
            new
            {
                rows,
                forward,
                back = results.NextMatchRow(results.RowCount - 1, false),
                afterRemovingTheFirst = Text(results, scratch.Root)
            })
            .Snapshot(
                """
                {
                  rows: [
                    Row { Kind = Heading, File = -1, Line = -1, Summary = -1 }  Searched 2 files for "needle",
                    Row { Kind = Blank, File = -1, Line = -1, Summary = -1 }  ,
                    Row { Kind = File, File = 0, Line = -1, Summary = -1 }  {root}\a.txt:,
                    Row { Kind = Line, File = 0, Line = 0, Summary = -1 }      1  one,
                    Row { Kind = Line, File = 0, Line = 1, Summary = -1 }      2: needle,
                    Row { Kind = Line, File = 0, Line = 2, Summary = -1 }      3  three,
                    Row { Kind = Gap, File = 0, Line = -1, Summary = -1 }     ..,
                    Row { Kind = Line, File = 0, Line = 3, Summary = -1 }      6  six,
                    Row { Kind = Line, File = 0, Line = 4, Summary = -1 }      7: needle,
                    Row { Kind = Blank, File = 0, Line = -1, Summary = -1 }  ,
                    Row { Kind = File, File = 1, Line = -1, Summary = -1 }  {root}\b.txt:,
                    Row { Kind = Line, File = 1, Line = 0, Summary = -1 }      1: needle,
                    Row { Kind = Blank, File = 1, Line = -1, Summary = -1 }  ,
                    Row { Kind = Summary, File = -1, Line = -1, Summary = 0 }  3 matches across 2 files
                  ],
                  forward: [
                    4,
                    8,
                    11
                  ],
                  back: 3,
                  afterRemovingTheFirst:
                Searched 2 files for "needle"

                {root}\b.txt:
                    1: needle

                1 match across 1 file

                }
                """);
    }

    // A line that matches taken out: the context shown for it alone goes with it, the matches
    // count one fewer, and the file goes once none of its lines that match are left. A match
    // over two lines goes whole, from either. A line of context has nothing to take out.
    [Test]
    public async Task TakingALineOut()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, "a.txt", "one\nneedle a\nthree\nneedle b\nfive\nsix\nseven\nneedle c\nnine");
        Write(scratch.Root, "b.txt", "needle");
        var results = await Find(new("needle", "", ContextLines: 1), scratch.Root);

        var fromContext = results.RemoveLine(0, 0);
        results.RemoveLine(0, 3);
        var oneOut = Text(results, scratch.Root);
        var skipped = results.FileAt(0).Skipped.Select(_ => $"{_.Number}: {_.Text}").ToList();
        results.RemoveLine(0, 1);
        results.RemoveLine(0, results.FileAt(0).Lines.ToList().FindIndex(_ => _.Text == "needle c"));
        var fileOut = Text(results, scratch.Root);

        using var overLines = new CodeCommandsTests.Scratch();
        Write(overLines.Root, "c.txt", "start\nneedle\nend\nneedle again\n");
        var over = await Find(new(@"needle(\nend)?", "", Regex: true, ContextLines: 0), overLines.Root);
        var before = Text(over, overLines.Root);
        over.RemoveLine(0, 1);

        await Verify(
            new
            {
                fromContext,
                oneOut,
                skipped,
                fileOut,
                before,
                afterTheSecondLine = Text(over, overLines.Root),
                over.FileAt(0).MatchCount
            })
            .Snapshot(
                """
                {
                  fromContext: false,
                  oneOut:
                Searched 2 files for "needle"

                {root}\a.txt:
                    1  one
                    2: needle a
                    3  three
                   ..
                    7  seven
                    8: needle c
                    9  nine

                {root}\b.txt:
                    1: needle

                3 matches across 2 files
                ,
                  skipped: [
                    4: needle b
                  ],
                  fileOut:
                Searched 2 files for "needle"

                {root}\b.txt:
                    1: needle

                1 match across 1 file
                ,
                  before:
                Searched 1 file for "needle(\nend)?" (regex)

                {root}\c.txt:
                    2: needle
                    3: end
                    4: needle again

                2 matches across 1 file
                ,
                  afterTheSecondLine:
                Searched 1 file for "needle(\nend)?" (regex)

                {root}\c.txt:
                    4: needle again

                1 match across 1 file
                ,
                  MatchCount: 1
                }
                """);
    }

    internal static CodeCommandsTests.Scratch TextScratch()
    {
        var scratch = new CodeCommandsTests.Scratch();
        File.WriteAllText(scratch.At("plain.txt"), "alpha beta\ngamma\nAlpha delta\n", new UTF8Encoding(false));
        File.WriteAllText(scratch.At("marked.txt"), "first\nalpha in marked\n", new UTF8Encoding(true));
        File.WriteAllText(scratch.At("wide.txt"), "wide alpha\n", new UnicodeEncoding(false, true));
        File.WriteAllBytes(scratch.At("latin.txt"), [.. "caf"u8, 0xE9, .. " alpha"u8]);
        File.WriteAllBytes(scratch.At("image.bin"), [.. "alpha"u8, 0, 1, 2]);
        File.WriteAllText(scratch.At("hidden.txt"), "hidden alpha\n");
        File.SetAttributes(scratch.At("hidden.txt"), FileAttributes.Hidden);
        Directory.CreateDirectory(scratch.At("Sub"));
        File.WriteAllText(scratch.At("Sub", "deep.cs"), "// alpha\n");
        return scratch;
    }

    static void Write(string folder, string relative, string content)
    {
        var path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    internal static async Task<FindResults> Find(FindQuery query, string folder, Func<string, GitScope?>? list = null)
    {
        var where = SearchWhere.Parse(query.Where, folder, [], out var error) ??
                    throw new(error);
        var matcher = Matcher.Create(query, out error) ??
                      throw new(error);
        var queue = new ConcurrentQueue<FileResult>();
        var counts = new ContentSearch.Counts();
        var report = new SearchWalk.Report();
        await ContentSearch.Run(query, where, matcher, null, list ?? (_ => GitScope.List(_, Cancel.None)), queue, counts, report, Cancel.None);
        var results = new FindResults(query)
        {
            Counts = counts,
            Report = report,
            Done = true
        };
        while (queue.TryDequeue(out var result))
        {
            results.Add(result);
        }

        return results;
    }

    internal static string Text(FindResults results, string root) =>
        results.ToText().Replace(root, "{root}");

    // A search stopped reads no more files: not the rest of those its workers were handed, 64
    // at once, each of which a worker went on through before it looked, a pattern that takes
    // too long over each taking that long over them all. Here it takes too long over the first
    // of them, and the search is stopped while it does.
    [Test]
    public async Task ASearchStoppedReadsNoMoreFiles()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        Write(scratch.Root, "a00.txt", new('x', 40));
        for (var index = 1; index < 60; index++)
        {
            Write(scratch.Root, $"a{index:00}.txt", "x");
        }

        var query = new FindQuery("(x+x+)+y", "", Regex: true);
        var where = SearchWhere.Parse("", scratch.Root, [], out _)!;
        var counts = new ContentSearch.Counts();
        using var cancel = new CancelSource();

        var searching = ContentSearch.Run(query, where, Matcher.Create(query, out _)!, null, _ => null, new(), counts, new(), cancel.Token);
        while (counts.Searched == 0)
        {
            await Task.Delay(10, cancel.Token);
        }

        await cancel.CancelAsync();

        await Assert.That(() => searching).Throws<OperationCanceledException>();
        await Assert.That(counts.Searched).IsEqualTo(1);
    }

    // A big file is read into buffers as big as it is, rather than borrowed from the shared
    // pool, which rounded each up to a power of two: made bigger as a bigger one is read, and
    // shared by every worker of every search, one big file at a time, until a search ends.
    [Test]
    [NotInParallel("big files")]
    public async Task ABigFileIsReadIntoBuffersAsBigAsItIs()
    {
        const int big = 5_000_001;
        var buffers = new TextFile.Buffers();
        var other = new TextFile.Buffers();
        byte[] bytes;
        char[] chars;
        int more;
        byte[] shared;
        try
        {
            bytes = buffers.Bytes(big);
            chars = buffers.Chars(big + 1);
            more = buffers.Bytes(big + 2).Length;
        }
        finally
        {
            buffers.Release();
        }

        try
        {
            shared = other.Bytes(big);
        }
        finally
        {
            other.Release();
        }

        TextFile.Buffers.LetGoOfBig();
        var letGo = TextFile.Buffers.HoldsBig;

        await Assert.That((bytes.Length, chars.Length, more, shared.Length)).IsEqualTo((big, big + 1, big + 2, big + 2));
        await Assert.That(letGo).IsFalse();
    }

    // A search lets go of what its big files were read into as it ends.
    [Test]
    [NotInParallel("big files")]
    public async Task ASearchLetsGoOfWhatItsBigFilesWereReadInto()
    {
        using var scratch = new CodeCommandsTests.Scratch();
        var line = new string('x', 99) + "\n";
        await File.WriteAllTextAsync(scratch.At("big.txt"), "needle\n" + string.Concat(Enumerable.Repeat(line, 60_000)));

        var results = await Find(new("needle", ""), scratch.Root);

        await Assert.That(results.Files.Count).IsEqualTo(1);
        await Assert.That(TextFile.Buffers.HoldsBig).IsFalse();
    }

    // One big file is read at a time, by any worker of any search: another waits its turn
    // until the first is done with, rather than each worker holding one at once.
    [Test]
    [NotInParallel("big files")]
    public async Task OneBigFileIsReadAtATime()
    {
        const int big = 5_000_001;
        var first = new TextFile.Buffers();
        var second = new TextFile.Buffers();
        first.Bytes(big);
        Task waiting;
        try
        {
            waiting = Task.Run(() => second.Bytes(big));
            await Task.Delay(300);
            await Assert.That(waiting.IsCompleted).IsFalse();
        }
        finally
        {
            first.Release();
        }

        try
        {
            await waiting.WaitAsync(TimeSpan.FromSeconds(10));
        }
        finally
        {
            second.Release();
        }
    }

    // Its turn waited for is given up once the search is cancelled.
    [Test]
    [NotInParallel("big files")]
    public async Task WaitingForABigFileEndsWithTheSearch()
    {
        const int big = 5_000_001;
        var first = new TextFile.Buffers();
        using var cancel = new CancelSource();
        var second = new TextFile.Buffers(cancel.Token);
        first.Bytes(big);
        try
        {
            // Not the search's token, for either: cancelled before it ran, the task would throw
            // without ever waiting, and waiting on it would throw without waiting for it, the test
            // passing without seeing the wait given up
            var waiting = Task.Run(() => second.Bytes(big), Cancel.None);
            await cancel.CancelAsync();
            await Assert.That(async () => await waiting.WaitAsync(TimeSpan.FromSeconds(10), Cancel.None)).Throws<OperationCanceledException>();
        }
        finally
        {
            first.Release();
            second.Release();
        }
    }

    static List<string> Paths(FindResults results, string root) =>
        results.Files.Select(_ => Path.GetRelativePath(root, _.Path)).ToList();

    // The paths each pattern finds alpha in, in order.
    static async Task<Dictionary<string, List<string>>> PathsFound(string root, params string[] patterns)
    {
        var found = new Dictionary<string, List<string>>();
        foreach (var pattern in patterns)
        {
            var results = await Find(new("alpha", pattern), root);
            found[pattern] = Paths(results, root).Order(StringComparer.Ordinal).ToList();
        }

        return found;
    }
}
