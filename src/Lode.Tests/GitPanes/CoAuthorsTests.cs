using static CodeCommandsTests;
using static CodeCommandsTests.Scratch;

/// <summary>
/// Co-authors, as Changes adds them to a commit: what is typed read as Name &lt;email&gt;, the
/// trailers written as git reads them, the history's authors suggested, and a commit's trailers
/// taken back out to commit again.
/// </summary>
public class CoAuthorsTests
{
    static readonly CoAuthors.Author grace = new("Grace Hopper", "grace@example.com");
    static readonly CoAuthors.Author alan = new("Alan Turing", "alan@example.com");
    static readonly CoAuthors.Author ada = new("Ada Lovelace", "ada@example.com");

    // Each Name <email>, whatever is between them, the same email once; anything else, a name
    // with no email yet say, none at all, so Commit waits for it.
    [Test]
    public Task Parse()
    {
        string[] typed =
        [
            "",
            " , ",
            "Grace Hopper <grace@example.com>, Alan Turing <alan@example.com>; ",
            "Grace Hopper<grace@example.com>Alan Turing <alan@example.com>",
            "Grace Hopper <grace@example.com>, G. Hopper <GRACE@example.com>",
            "Hopper, Grace <grace@example.com>",
            "Grace Hopper",
            "Grace Hopper <grace@example.com>, Alan",
            "Grace Hopper <grace@example.com",
            "<grace@example.com>",
            "Grace Hopper <>",
            "Grace Hopper <grace @example.com>"
        ];

        return Verify(typed.ToDictionary(_ => $"[{_}]", Parsed))
            .Snapshot(
                """
                {
                  [ , ]: (none),
                  [<grace@example.com>]: (incomplete),
                  [Grace Hopper <>]: (incomplete),
                  [Grace Hopper <grace @example.com>]: (incomplete),
                  [Grace Hopper <grace@example.com>, Alan Turing <alan@example.com>; ]: [Grace Hopper <grace@example.com>] [Alan Turing <alan@example.com>],
                  [Grace Hopper <grace@example.com>, Alan]: (incomplete),
                  [Grace Hopper <grace@example.com>, G. Hopper <GRACE@example.com>]: [Grace Hopper <grace@example.com>],
                  [Grace Hopper <grace@example.com]: (incomplete),
                  [Grace Hopper<grace@example.com>Alan Turing <alan@example.com>]: [Grace Hopper <grace@example.com>] [Alan Turing <alan@example.com>],
                  [Grace Hopper]: (incomplete),
                  [Hopper, Grace <grace@example.com>]: [Hopper, Grace <grace@example.com>],
                  []: (none)
                }
                """);

        static string Parsed(string text)
        {
            if (CoAuthors.Parse(text) is not { } authors)
            {
                return "(incomplete)";
            }

            if (authors.Count == 0)
            {
                return "(none)";
            }

            return string.Join(' ', authors.Select(_ => $"[{_.Name} <{_.Email}>]"));
        }
    }

    // The trailers after a blank line, a paragraph of their own after the summary or the
    // description, or among the trailers the description ends in, so git reads them all; one
    // there already not added again. As git interpret-trailers reads them, and as the commit made
    // with the message has them.
    [Test]
    public async Task TrailersInGitsForm()
    {
        using var scratch = new Scratch();
        var summaryOnly = CoAuthors.WithTrailers(GitChanges.Message("Fix", ""), [grace, alan]);
        var described = CoAuthors.WithTrailers(GitChanges.Message("Fix", "Why.\r\nAnd more.\r\n"), [grace]);
        var signed = CoAuthors.WithTrailers(GitChanges.Message("Fix", "Why.\r\n\r\nSigned-off-by: Test <test@example.com>"), [grace]);
        var already = CoAuthors.WithTrailers("Fix\n\nCo-authored-by:Grace Hopper <grace@example.com>", [grace, alan]);

        await Assert.That(CoAuthors.WithTrailers("Fix", [])).IsEqualTo("Fix");
        await Assert.That(summaryOnly).IsEqualTo("Fix\n\nCo-authored-by: Grace Hopper <grace@example.com>\nCo-authored-by: Alan Turing <alan@example.com>");
        await Assert.That(described).IsEqualTo("Fix\n\nWhy.\nAnd more.\n\nCo-authored-by: Grace Hopper <grace@example.com>");
        await Assert.That(signed).IsEqualTo("Fix\n\nWhy.\n\nSigned-off-by: Test <test@example.com>\nCo-authored-by: Grace Hopper <grace@example.com>");
        await Assert.That(already).IsEqualTo("Fix\n\nCo-authored-by:Grace Hopper <grace@example.com>\nCo-authored-by: Alan Turing <alan@example.com>");

        async Task<string> Parsed(string message)
        {
            var file = scratch.At($"{Guid.NewGuid():N}.txt");
            await File.WriteAllTextAsync(file, message);
            return Git(scratch.Root, "interpret-trailers", "--parse", file);
        }

        await Assert.That(await Parsed(summaryOnly)).IsEqualTo("Co-authored-by: Grace Hopper <grace@example.com>\nCo-authored-by: Alan Turing <alan@example.com>");
        await Assert.That(await Parsed(described)).IsEqualTo("Co-authored-by: Grace Hopper <grace@example.com>");
        await Assert.That(await Parsed(signed)).IsEqualTo("Signed-off-by: Test <test@example.com>\nCo-authored-by: Grace Hopper <grace@example.com>");

        var repo = scratch.CreateRepo("Repo");
        await File.WriteAllTextAsync(Path.Combine(repo, "tracked.txt"), "edited");
        var result = GitChanges.Commit(repo, GitChanges.Read(repo, Cancel.None)!.Files, merging: false, described, Cancel.None);

        await Assert.That(result.Succeeded).IsTrue();
        await Assert.That(Git(repo, "log", "-1", "--format=%(trailers:key=Co-authored-by,valueonly)")).IsEqualTo("Grace Hopper <grace@example.com>");
        await Assert.That(Git(repo, "log", "-1", "--format=%B")).IsEqualTo(described);
    }

    // Whether a paragraph is trailers, as git takes the last to be: every line Token: value, or
    // one carried on, indented.
    [Test]
    public Task IsTrailerBlock()
    {
        string[] paragraphs =
        [
            "Signed-off-by: Test <test@example.com>",
            "Fixes: #12\nCo-authored-by: Grace Hopper <grace@example.com>",
            "Long-key: a value\n  carried on",
            "Why it was done.",
            "Why: it was done.\nAnd then more",
            "Not a key here: value",
            ""
        ];

        return Verify(paragraphs.ToDictionary(_ => $"[{_.Replace("\n", "\\n")}]", CoAuthors.IsTrailerBlock))
            .Snapshot(
                """
                {
                  [Fixes: #12\nCo-authored-by: Grace Hopper <grace@example.com>]: true,
                  [Long-key: a value\n  carried on]: true,
                  [Not a key here: value]: false,
                  [Signed-off-by: Test <test@example.com>]: true,
                  [Why it was done.]: false,
                  [Why: it was done.\nAnd then more]: false,
                  []: false
                }
                """);
    }

    // A commit's message put back to commit again: the co-authors its trailers name come out of
    // the description, into the co-authors, the rest of the description kept.
    [Test]
    public Task Take()
    {
        string[] messages =
        [
            "Why.",
            "Co-authored-by: Grace Hopper <grace@example.com>",
            "Why.\n\nCo-authored-by: Grace Hopper <grace@example.com>\nco-authored-by: Alan Turing <alan@example.com>",
            "Why.\n\nCo-authored-by: Grace Hopper <grace@example.com>\nSigned-off-by: Test <test@example.com>",
            // Only the trailers: a line of the description that says co-authored isn't one.
            "Co-authored-by: Grace Hopper <grace@example.com>\n\nWhy."
        ];

        return Verify(messages.ToDictionary(_ => $"[{Escaped(_)}]", Taken))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  [Why.]: {
                    description: [Why.],
                    coAuthors: []
                  },
                  [Co-authored-by: Grace Hopper <grace@example.com>]: {
                    description: [],
                    coAuthors: [Grace Hopper <grace@example.com>]
                  },
                  [Why.\n\nCo-authored-by: Grace Hopper <grace@example.com>\nco-authored-by: Alan Turing <alan@example.com>]: {
                    description: [Why.],
                    coAuthors: [Grace Hopper <grace@example.com>, Alan Turing <alan@example.com>]
                  },
                  [Why.\n\nCo-authored-by: Grace Hopper <grace@example.com>\nSigned-off-by: Test <test@example.com>]: {
                    description: [Why.\n\nSigned-off-by: Test <test@example.com>],
                    coAuthors: [Grace Hopper <grace@example.com>]
                  },
                  [Co-authored-by: Grace Hopper <grace@example.com>\n\nWhy.]: {
                    description: [Co-authored-by: Grace Hopper <grace@example.com>\n\nWhy.],
                    coAuthors: []
                  }
                }
                """);

        static object Taken(string message)
        {
            var (description, coAuthors) = CoAuthors.Take(message);
            return new
            {
                description = $"[{Escaped(description)}]",
                coAuthors = $"[{coAuthors}]"
            };
        }

        static string Escaped(string text) =>
            text.Replace("\n", "\\n");
    }

    // What is being typed matches the history's authors by name or email, but for those typed
    // already; picked, it is put in place of what was typed, with a comma after for the next.
    [Test]
    public async Task SuggestAndPick()
    {
        IReadOnlyList<CoAuthors.Author> authors = [grace, alan, ada];

        await Assert.That(CoAuthors.Suggest(authors, "", 0).Matches).IsEmpty();
        var (start, end, matches) = CoAuthors.Suggest(authors, "gr", 2);
        await Assert.That((start, end)).IsEqualTo((0, 2));
        await Assert.That(matches).IsEquivalentTo([grace]);
        await Assert.That(CoAuthors.Suggest(authors, "turing", 6).Matches).IsEquivalentTo([alan]);
        await Assert.That(CoAuthors.Suggest(authors, "ada@", 4).Matches).IsEquivalentTo([ada]);

        var typed = "Grace Hopper <grace@example.com>, a";
        (start, end, matches) = CoAuthors.Suggest(authors, typed, typed.Length);
        await Assert.That((start, end)).IsEqualTo((typed.Length - 1, typed.Length));
        await Assert.That(matches).IsEquivalentTo([alan, ada], CollectionOrdering.Matching);

        var (text, caret) = CoAuthors.Pick(typed, start, end, ada);
        await Assert.That(text).IsEqualTo("Grace Hopper <grace@example.com>, Ada Lovelace <ada@example.com>, ");
        await Assert.That(caret).IsEqualTo(text.Length);

        // In the middle, what follows is kept, after the comma.
        typed = "Grace Hopper <grace@example.com>, tur, Ada Lovelace <ada@example.com>";
        (start, end, matches) = CoAuthors.Suggest(authors, typed, typed.IndexOf("tur", StringComparison.Ordinal) + 3);
        await Assert.That(matches).IsEquivalentTo([alan]);
        (text, caret) = CoAuthors.Pick(typed, start, end, alan);
        await Assert.That(text).IsEqualTo("Grace Hopper <grace@example.com>, Alan Turing <alan@example.com>, Ada Lovelace <ada@example.com>");
        await Assert.That(text[..caret]).IsEqualTo("Grace Hopper <grace@example.com>, Alan Turing <alan@example.com>, ");

        // A co-author typed whole has nothing to suggest.
        typed = "Grace Hopper <grace@example.com>";
        await Assert.That(CoAuthors.Suggest(authors, typed, typed.Length).Matches).IsEmpty();
        await Assert.That(CoAuthors.Suggest(authors, typed, 3).Matches).IsEmpty();
    }

    // Who has committed lately, as the history names them, newest first, a .mailmap mapping their
    // names and emails, each email once, and not who is committing now. None before the first
    // commit.
    [Test]
    public async Task SuggestionsComeFromTheHistory()
    {
        using var scratch = new Scratch();
        var repo = scratch.CreateRepo("Repo");
        Git(repo, "commit", "--allow-empty", "-m", "Ada's", "--author=Ada Lovelace <ada@example.com>");
        Git(repo, "commit", "--allow-empty", "-m", "Grace's", "--author=Grace Hopper <grace@example.com>");
        Git(repo, "commit", "--allow-empty", "-m", "Grace's, by her old email", "--author=G. Hopper <ghopper@old.example.com>");
        Git(repo, "commit", "--allow-empty", "-m", "Alan's", "--author=Alan Turing <alan@example.com>");
        Git(repo, "commit", "--allow-empty", "-m", "Their own");
        await File.WriteAllTextAsync(Path.Combine(repo, ".mailmap"), "Grace Hopper <grace@example.com> <ghopper@old.example.com>\n");

        var read = CoAuthors.Read(repo, Cancel.None);

        await Assert.That(read.Select(_ => _.Text)).IsEquivalentTo(
            [
                "Alan Turing <alan@example.com>",
                "Grace Hopper <grace@example.com>",
                "Ada Lovelace <ada@example.com>"
            ],
            CollectionOrdering.Matching);

        var empty = scratch.At("Empty");
        Directory.CreateDirectory(empty);
        Git(empty, "init", "--initial-branch=main");

        await Assert.That(CoAuthors.Read(empty, Cancel.None)).IsEmpty();
    }
}
