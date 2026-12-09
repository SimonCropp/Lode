/// <summary>
/// Opens a new GitHub issue on Lode's repository in the browser, with its title and body filled
/// in: from About, blank but for the version and OS, and after an error nothing caught, offered
/// with what went wrong, but for .NET having been removed from under Lode, which a restart puts
/// right.
/// </summary>
static class IssueLauncher
{
    const string repository = "https://github.com/SimonCropp/Lode";

    static ConcurrentDictionary<string, byte> raised = new();

    static string DefaultBody =>
        $"""
          * Lode Version: {Updates.Instance.Current.ToNormalizedString()}
          * OS: {Environment.OSVersion.VersionString}
         """;

    public static void Launch() =>
        OpenUrl(BuildUrl(""));

    /// <summary>
    /// The title is encoded as the body is. One built from a message carrying a file path had a
    /// '#' in it, which started a fragment and dropped the body and the rest of the title, or an
    /// '&amp;', which started a parameter GitHub does not have and cut the title short there.
    /// <paramref name="extraBody"/> is plain text, after the version and OS.
    /// </summary>
    internal static string BuildUrl(string title, string extraBody = "") =>
        $"{repository}/issues/new?title={WebUtility.UrlEncode(title)}&body={WebUtility.UrlEncode(DefaultBody + extraBody)}";

    /// <summary>
    /// Whether <paramref name="message"/> is being raised for the first time this run, and so
    /// whether to offer an issue for it at all: a failure that repeats, every paint or every
    /// tick, otherwise asked every time.
    /// </summary>
    internal static bool FirstTime(string message) =>
        raised.TryAdd(message, 0);

    public static void LaunchForException(string message, Exception exception) =>
        LaunchForException(message, exception, FrameworkFolders());

    /// <param name="frameworks">The folders of the frameworks Lode runs on: a test's own, as it
    /// can't take Lode's away.</param>
    internal static void LaunchForException(string message, Exception exception, IReadOnlyList<string> frameworks)
    {
        // Nothing in Lode to open an issue for, and only a restart puts it right. Said once a
        // run, as whatever else Lode then needs of that version fails the same way.
        if (RemovedFramework(exception, frameworks) is { } removed)
        {
            if (FirstTime(removed))
            {
                MessageBoxes.Show(
                    $"""
                     Lode can't load the rest of .NET it needs: the version it started on was removed while it ran, as an update of .NET removes the version it replaces.

                     {removed}

                     Exit Lode, from a window's menu or its tray icon's, and start it again. Started while it runs, Lode only opens another window of this one.
                     """,
                    "Lode",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            return;
        }

        if (!FirstTime(message))
        {
            return;
        }

        var text = $"""
                    An error occurred: {message}

                    {exception.GetType().Name}: {exception.Message}

                    Open an issue on GitHub?
                    """;
        if (Declined(text))
        {
            return;
        }

        OpenUrl(UrlForException(message, exception.ToString()));
    }

    /// <summary>
    /// The folder of a framework Lode runs on that is gone, should <paramref name="exception"/>
    /// be a failure to load something, or null. Lode, a dotnet tool, runs on the newest .NET
    /// installed when it starts, and then for days in the tray. An update of .NET meanwhile
    /// removes the version it replaces, folder and all, and an assembly of it Lode had yet to use
    /// can't be loaded the first time it is: Regex's, say, once a menu first has an outline icon
    /// to draw.
    /// </summary>
    static string? RemovedFramework(Exception exception, IReadOnlyList<string> frameworks)
    {
        if (!FailedToLoad(exception))
        {
            return null;
        }

        // A loop rather than a query, whose System.Linq might be one more assembly to load.
        foreach (var framework in frameworks)
        {
            if (!Directory.Exists(framework))
            {
                return framework;
            }
        }

        return null;
    }

    // What a type's initializer, or a call through reflection, threw is inside what reaches here.
    static bool FailedToLoad(Exception exception)
    {
        for (var inner = exception; inner != null; inner = inner.InnerException)
        {
            if (inner is
                FileNotFoundException or
                FileLoadException or
                DllNotFoundException)
            {
                return true;
            }
        }

        return false;
    }

    // .NET's and Windows Forms', each installed and updated apart, where each loads the rest of
    // its assemblies from.
    static IReadOnlyList<string> FrameworkFolders() =>
    [
        Path.GetDirectoryName(typeof(object).Assembly.Location)!,
        Path.GetDirectoryName(typeof(Form).Assembly.Location)!
    ];

    // GitHub turns away a link much longer than this, as VS Code's issue reporter, which keeps
    // to it too, found. A deep stack trace, once encoded, is longer.
    const int mostUrl = 7500;

    /// <summary>
    /// The issue for an exception, <paramref name="exception"/> being all it says of itself,
    /// its stack trace included. Where the link would be too long for GitHub to take, the trace
    /// is cut short from its end, the frames furthest from what threw, and says so.
    /// </summary>
    internal static string UrlForException(string message, string exception)
    {
        var url = BuildUrl(message, Body(exception));
        while (url.Length > mostUrl &&
               exception.Length > 0)
        {
            // A character of a stack trace is three at most once encoded, so cutting a third
            // of what is over never cuts more than is needed.
            var cut = Math.Max((url.Length - mostUrl) / 3, 1);
            exception = exception[..Math.Max(exception.Length - cut, 0)];
            url = BuildUrl(message, Body($"{exception}\n… cut short, the whole of it being too long for a link."));
        }

        return url;

        string Body(string text) =>
            $"""

              * Action: {message}
              * Exception:
             ```
             {text}
             ```
             """;
    }

    /// <summary>
    /// For a failure on a thread that must not wait on the question: a callback Windows is
    /// waiting on, or the finalizer thread. Asked from a thread of the pool.
    /// </summary>
    public static void LaunchForExceptionLater(string message, Exception exception) =>
        ThreadPool.QueueUserWorkItem(_ => LaunchForException(message, exception));

    /// <summary>
    /// Puts the question, and answers whether it was declined. A field so that a test can decline
    /// without anybody being asked: the box is modal, and a test run that reached it would wait
    /// there for a click.
    /// </summary>
    internal static Func<string, bool> Declined = text =>
        MessageBoxes.Show(
            text,
            "Lode Error",
            MessageBoxButtons.YesNo,
            MessageBoxIcon.Error) == DialogResult.No;

    /// <summary>
    /// Never thrown: no browser registered, or one that will not start, is nothing Lode can do
    /// anything about, and thrown from a click, or from reporting an error, it reached the UI
    /// thread in place of whatever was being reported.
    /// </summary>
    public static void OpenUrl(string url)
    {
        try
        {
            using var process = Process.Start(
                new ProcessStartInfo(url)
                {
                    UseShellExecute = true
                });
        }
        catch (Exception)
        {
        }
    }
}
