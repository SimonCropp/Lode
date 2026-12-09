/// <summary>
/// The issue URL Lode opens after an error. Its title is built from a message that can carry a
/// file path, so it holds whatever characters the path does.
/// </summary>
public class IssueLauncherTests
{
    [Test]
    public async Task A_hash_in_the_title_does_not_start_a_fragment()
    {
        // Perfectly ordinary in a solution directory, and everything after it would be read by
        // the browser as a fragment: no body, and a title ending at the hash
        const string message = @"Could not find a part of the path 'C:\code\C#\readme.md'";

        var url = IssueLauncher.BuildUrl(message);

        await Assert.That(url).DoesNotContain("#");
        await Assert.That(Query(url)["title"]).IsEqualTo(message);
        await Assert.That(Query(url)["body"]).IsNotEmpty();
    }

    [Test]
    public async Task An_ampersand_in_the_title_does_not_truncate_it()
    {
        const string message = "Could not rename 'R&D.txt'";

        var url = IssueLauncher.BuildUrl(message);

        await Assert.That(Query(url)["title"]).IsEqualTo(message);
        await Assert.That(Query(url)["body"]).IsNotEmpty();
    }

    /// <summary>
    /// Handed over as plain text and encoded once, after the version and OS.
    /// </summary>
    [Test]
    public async Task Keeps_the_body_it_is_given()
    {
        var url = IssueLauncher.BuildUrl("TheTitle", "\n * Action: R&D #1");

        var body = Query(url)["body"];
        await Assert.That(url).StartsWith("https://github.com/SimonCropp/Lode/issues/new?");
        await Assert.That(body).Contains("* Lode Version:");
        await Assert.That(body).EndsWith("* Action: R&D #1");
    }

    /// <summary>
    /// GitHub turns away a link that is too long, which a deep stack trace makes one: it is cut
    /// short from its end, keeping the frames nearest what threw, and says so.
    /// </summary>
    [Test]
    public async Task A_long_stack_trace_is_cut_to_what_a_link_can_hold()
    {
        var frames = Enumerable
            .Range(1, 200)
            .Select(_ => $@"   at Lode.Some.Type.Method{_}(String path) in C:\Code\Lode\src\Lode\Some\Type.cs:line {_}");
        var exception = $"System.InvalidOperationException: Broken\n{string.Join('\n', frames)}";

        var whole = IssueLauncher.UrlForException("Search failed", "System.InvalidOperationException: Broken\n   at Lode.Some.Type.Method1()");
        var cut = IssueLauncher.UrlForException("Search failed", exception);

        var body = Query(cut)["body"].ReplaceLineEndings("\n");
        await Assert.That(Query(whole)["body"].ReplaceLineEndings("\n")).EndsWith("   at Lode.Some.Type.Method1()\n```");
        await Assert.That(cut.Length).IsLessThanOrEqualTo(7500);
        await Assert.That(cut.Length).IsGreaterThan(7000);
        await Assert.That(body).Contains("Type.Method1(String path)");
        await Assert.That(body).DoesNotContain("Type.Method200(");
        await Assert.That(body).EndsWith("… cut short, the whole of it being too long for a link.\n```");
    }

    [Test]
    public async Task A_message_is_raised_once_a_run()
    {
        var message = Guid.NewGuid().ToString();

        await Assert.That(IssueLauncher.FirstTime(message)).IsTrue();
        await Assert.That(IssueLauncher.FirstTime(message)).IsFalse();
        await Assert.That(IssueLauncher.FirstTime(Guid.NewGuid().ToString())).IsTrue();
    }

    // An error nothing caught asks whether to open an issue, saying what went wrong, once a run
    // for each message. Declined here, so no browser opens.
    [Test]
    // Declined is swapped, which every window test's error relies on.
    [NotInParallel("windows")]
    public async Task An_error_asks_once_a_run_saying_what_went_wrong()
    {
        var message = $"Couldn't read {Guid.NewGuid():N}";
        var asked = new List<string>();
        var declined = IssueLauncher.Declined;
        IssueLauncher.Declined = text =>
        {
            asked.Add(text);
            return true;
        };
        try
        {
            IssueLauncher.LaunchForException(message, new IOException("The file is in use."));
            IssueLauncher.LaunchForException(message, new IOException("The file is in use."));
        }
        finally
        {
            IssueLauncher.Declined = declined;
        }

        await Assert.That(asked).IsEquivalentTo(
            [
                $"""
                 An error occurred: {message}

                 IOException: The file is in use.

                 Open an issue on GitHub?
                 """
            ]);
    }

    /// <summary>
    /// An update of .NET, while Lode ran, removed the version Lode started on, and the first
    /// assembly of it Lode then used couldn't be loaded. Nothing in Lode to open an issue for: it
    /// says to restart instead, once a run, however much more then fails to load, a type's
    /// initializer's included.
    /// </summary>
    [Test]
    // MessageBoxes and Declined are swapped, which every window test's error relies on.
    [NotInParallel("windows")]
    public async Task A_load_failure_with_dotnet_removed_says_to_restart_once_a_run()
    {
        var removed = Path.Combine(Path.GetTempPath(), "LodeTests", $"Removed.{Guid.NewGuid():N}", "11.0.0");
        IReadOnlyList<string> frameworks = [Path.GetTempPath(), removed];
        var (told, asked) = Answering(() =>
        {
            IssueLauncher.LaunchForException(
                "Could not load file or assembly 'System.Text.RegularExpressions'",
                new FileNotFoundException("Could not load file or assembly 'System.Text.RegularExpressions'", "System.Text.RegularExpressions"),
                frameworks);
            IssueLauncher.LaunchForException(
                "The type initializer for 'Zip' threw an exception.",
                new TypeInitializationException("Zip", new FileLoadException("Could not load file or assembly 'System.IO.Compression'")),
                frameworks);
        });

        await Assert.That(asked).IsEmpty();
        await Assert.That(told).IsEquivalentTo(
        [
            ("Lode", MessageBoxButtons.OK, MessageBoxIcon.Warning,
                $"""
                 Lode can't load the rest of .NET it needs: the version it started on was removed while it ran, as an update of .NET removes the version it replaces.

                 {removed}

                 Exit Lode, from a window's menu or its tray icon's, and start it again. Started while it runs, Lode only opens another window of this one.
                 """)
        ]);
    }

    /// <summary>
    /// A load failure with .NET there, a file of Lode's own gone say, and any other error with
    /// .NET removed, are offered as issues as ever.
    /// </summary>
    [Test]
    // MessageBoxes and Declined are swapped, which every window test's error relies on.
    [NotInParallel("windows")]
    public async Task Anything_else_still_offers_an_issue()
    {
        var removed = Path.Combine(Path.GetTempPath(), "LodeTests", $"Removed.{Guid.NewGuid():N}", "11.0.0");
        var loadFailure = $"Could not load file or assembly 'PlatformHeads.{Guid.NewGuid():N}'";
        var inUse = $"Couldn't read {Guid.NewGuid():N}";
        var (told, asked) = Answering(() =>
        {
            IssueLauncher.LaunchForException(loadFailure, new FileNotFoundException(loadFailure), [Path.GetTempPath()]);
            IssueLauncher.LaunchForException(inUse, new IOException("The file is in use."), [removed]);
        });

        await Assert.That(told).IsEmpty();
        await Assert.That(asked).IsEquivalentTo(
            [
                $"""
                 An error occurred: {loadFailure}

                 FileNotFoundException: {loadFailure}

                 Open an issue on GitHub?
                 """,
                $"""
                 An error occurred: {inUse}

                 IOException: The file is in use.

                 Open an issue on GitHub?
                 """
            ],
            CollectionOrdering.Matching);
    }

    // What raising errors put up: the boxes Lode told the user in, with their caption, buttons
    // and icon, and the questions whether to open an issue, each declined.
    static (List<(string caption, MessageBoxButtons buttons, MessageBoxIcon icon, string text)> told, List<string> asked) Answering(Action raise)
    {
        var told = new List<(string caption, MessageBoxButtons buttons, MessageBoxIcon icon, string text)>();
        var asked = new List<string>();
        var showing = MessageBoxes.Showing;
        var declined = IssueLauncher.Declined;
        MessageBoxes.Showing = (_, text, caption, buttons, icon, _) =>
        {
            told.Add((caption, buttons, icon, text));
            return DialogResult.OK;
        };
        IssueLauncher.Declined = text =>
        {
            asked.Add(text);
            return true;
        };
        try
        {
            raise();
        }
        finally
        {
            MessageBoxes.Showing = showing;
            IssueLauncher.Declined = declined;
        }

        return (told, asked);
    }

    static Dictionary<string, string> Query(string url) =>
        url[(url.IndexOf('?') + 1)..]
            .Split('&')
            .Select(_ => _.Split('=', 2))
            .ToDictionary(_ => _[0], _ => WebUtility.UrlDecode(_[1]));
}
