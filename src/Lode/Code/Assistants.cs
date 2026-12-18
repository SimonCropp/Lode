/// <summary>
/// An AI app that takes a prompt through a link it registers with Windows, so Lode can open it
/// with the prompt already typed, left for the user to read and send, rather than leave it on the
/// clipboard to paste. As BuildMonitor finds and opens them.
/// <para>
/// Found by its link's scheme rather than by where it is installed: the link is what is about to
/// be opened, and an app whose scheme nothing answers opens nothing however it was installed. The
/// Claude desktop app is a packaged app, with no executable on any path to look for.
/// </para>
/// </summary>
/// <param name="Id">What the settings keep for it, so a rename of <paramref name="Name"/> does
/// not lose the choice.</param>
/// <param name="Name">What Options and the buttons call it.</param>
/// <param name="Scheme">The scheme of its link, which is how it is found.</param>
/// <param name="Template">The link, with <c>{prompt}</c> and <c>{directory}</c> where the escaped
/// prompt and the folder it is about go.</param>
/// <param name="MaxPrompt">The longest prompt it keeps whole. The Claude app cuts a longer one
/// short without a word.</param>
/// <param name="MaxLink">The longest link it takes, counted escaped.</param>
sealed record Assistant(string Id, string Name, string Scheme, string Template, int MaxPrompt, int MaxLink)
{
    /// <summary>
    /// The link for <paramref name="prompt"/>, or null where it would not arrive whole: a prompt
    /// cut short, missing the line that says not to push, reads as complete.
    /// </summary>
    public string? Link(string prompt, string directory)
    {
        if (prompt.Length > MaxPrompt)
        {
            return null;
        }

        // Both escaped before they go in, which turns a brace into %7B, so neither can carry a
        // placeholder for the other's Replace to find.
        var link = Template
            .Replace("{directory}", Uri.EscapeDataString(directory))
            .Replace("{prompt}", Uri.EscapeDataString(prompt));
        if (link.Length > MaxLink)
        {
            return null;
        }

        return link;
    }
}

/// <summary>
/// The AI apps Lode can hand a prompt to, which of them this machine has, and which one Options
/// picks: the first found, by default, or one named, or none, leaving prompts on the clipboard.
/// Only apps whose link fills their prompt box and waits, so nothing starts work in a repository
/// before the user has read what it was asked.
/// </summary>
static class Assistants
{
    /// <summary>
    /// The setting that keeps prompts on the clipboard even where an app is found.
    /// </summary>
    public const string Clipboard = "clipboard";

    /// <summary>
    /// The setting's default, and its label in Options: the first of <see cref="Known"/> that is
    /// found, so an app installed later is picked up without a visit to Options.
    /// </summary>
    public const string FirstFoundLabel = "First AI app found";

    public const string ClipboardLabel = "Clipboard only";

    /// <summary>
    /// In the order the first found is taken from. The Claude app and Claude Code start in the
    /// folder the link names. Cursor's link has nowhere to say a folder, so the prompt names it.
    /// The Claude app keeps 14,336 characters of a prompt, Claude Code 5,000; Cursor takes links
    /// up to 8,000 characters.
    /// </summary>
    public static readonly IReadOnlyList<Assistant> Known =
    [
        new("claude", "Claude", "claude", "claude://code/new?folder={directory}&q={prompt}", MaxPrompt: 14_336, MaxLink: 24_000),
        new("claude-code", "Claude Code in a terminal", "claude-cli", "claude-cli://open?cwd={directory}&q={prompt}", MaxPrompt: 5_000, MaxLink: 24_000),
        new("cursor", "Cursor", "cursor", "cursor://anysphere.cursor-deeplink/prompt?text={prompt}", MaxPrompt: int.MaxValue, MaxLink: 8_000)
    ];

    /// <summary>
    /// The apps Windows has a handler for, in <see cref="Known"/> order. Tests swap it, so they
    /// never ask Windows.
    /// </summary>
    internal static Func<IReadOnlyList<Assistant>> Installed { get; set; } = () => Find(ClaudeDesktop.HasApp);

    /// <summary>
    /// The setting, as Options keeps it. Program points it at the settings loaded.
    /// </summary>
    internal static Func<string> Setting { get; set; } = () => "";

    /// <summary>
    /// Opens a link. Tests swap it to see what would be opened, without opening it.
    /// </summary>
    internal static Action<string> StartLink { get; set; } = static link =>
    {
        var startInfo = new ProcessStartInfo(link)
        {
            UseShellExecute = true
        };
        Process.Start(startInfo)?.Dispose();
    };

    /// <summary>
    /// Puts text on the clipboard. Tests swap it.
    /// </summary>
    internal static Action<string> SetClipboardText { get; set; } = System.Windows.Forms.Clipboard.SetText;

    public static List<Assistant> Find(Func<string, bool> hasHandler) =>
        Known.Where(_ => hasHandler(_.Scheme)).ToList();

    /// <summary>
    /// The app the setting picks, or null to leave prompts on the clipboard. One named that is no
    /// longer found falls back to the clipboard rather than to whatever else is found: a prompt
    /// opening in an app nobody chose reads as something having gone wrong.
    /// </summary>
    public static Assistant? Resolve(string setting, IReadOnlyList<Assistant> installed)
    {
        if (setting == Clipboard)
        {
            return null;
        }

        if (ById(setting) is { } chosen)
        {
            return installed.FirstOrDefault(_ => _.Id == chosen.Id);
        }

        // Empty, or an id this version does not know, as a later version's would be.
        if (installed.Count == 0)
        {
            return null;
        }

        return installed[0];
    }

    /// <summary>
    /// The app the current setting picks among those installed now.
    /// </summary>
    public static Assistant? Chosen() =>
        Resolve(Setting(), Installed());

    public static Assistant? ById(string id) =>
        Known.FirstOrDefault(_ => _.Id == id);

    /// <summary>
    /// What Options' drop down shows for a setting. An id this version does not know shows as the
    /// default, which is also what <see cref="Resolve"/> takes it as.
    /// </summary>
    public static string Label(string setting)
    {
        if (setting == Clipboard)
        {
            return ClipboardLabel;
        }

        if (ById(setting) is { } assistant)
        {
            return assistant.Name;
        }

        return FirstFoundLabel;
    }

    /// <summary>
    /// The setting a label in the drop down stands for: the reverse of <see cref="Label"/>.
    /// </summary>
    public static string SettingOf(string label)
    {
        if (label == ClipboardLabel)
        {
            return Clipboard;
        }

        if (Known.FirstOrDefault(_ => _.Name == label) is { } assistant)
        {
            return assistant.Id;
        }

        return "";
    }

    /// <summary>
    /// The drop down's choices: the default, the clipboard, and each app found. One the setting
    /// names that is no longer found stays listed, so the drop down shows the setting as it is.
    /// </summary>
    public static List<string> Labels(IReadOnlyList<Assistant> installed, string selected) =>
    [
        FirstFoundLabel,
        ClipboardLabel,
        .. Known
            .Where(_ => installed.Contains(_) || _.Name == selected)
            .Select(_ => _.Name)
    ];

    /// <summary>
    /// The most sessions opened at once without asking first. More, from a pull of a folder of
    /// repositories say, the user is asked, so a click doesn't fill the screen unawares.
    /// </summary>
    public const int OpenWithoutAsking = 3;

    /// <summary>
    /// What a button handing <paramref name="count"/> prompts to <paramref name="assistant"/>
    /// says, <paramref name="what"/> being what they are asked: how many where there are several,
    /// so it is plain that a click opens a session for each.
    /// </summary>
    public static string ButtonText(Assistant? assistant, int count, string what)
    {
        if (assistant == null)
        {
            return count == 1 ? $"Copy prompt to {what} with AI" : $"Copy {count} prompts to {what} with AI";
        }

        var verb = char.ToUpperInvariant(what[0]) + what[1..];
        return count == 1 ? $"{verb} with {assistant.Name}" : $"{verb} {count} with {assistant.Name}";
    }

    /// <summary>
    /// Hands each prompt, for the folder beside it, to <paramref name="assistant"/>, a session
    /// each, asking first where that is more than <see cref="OpenWithoutAsking"/>. Each after the
    /// first waits <see cref="Pause"/>, as an app handed its links in a burst may not open them
    /// all. Any that can't go, too long for its link, the app gone, or with no app, go on the
    /// clipboard instead, all together, and the user is told.
    /// </summary>
    public static async Task Hand(Assistant? assistant, IReadOnlyList<(string Directory, string Prompt)> prompts)
    {
        if (assistant != null &&
            prompts.Count > OpenWithoutAsking &&
            !Confirm(OpenManyQuestion(assistant, prompts.Select(_ => _.Directory).ToList())))
        {
            return;
        }

        var left = new List<string>();
        var opened = 0;
        foreach (var (directory, prompt) in prompts)
        {
            if (assistant?.Link(prompt, directory) is { } link)
            {
                if (opened > 0)
                {
                    await Pause();
                }

                if (TryStart(link))
                {
                    opened++;
                    continue;
                }
            }

            left.Add(prompt);
        }

        if (left.Count == 0)
        {
            return;
        }

        try
        {
            SetClipboardText(string.Join($"{Environment.NewLine}{Environment.NewLine}", left));
        }
        catch (ExternalException)
        {
            // Another process is holding the clipboard open.
            return;
        }

        if (assistant != null)
        {
            Told(CopiedInstead(assistant, left.Count));
        }
    }

    internal static string OpenManyQuestion(Assistant assistant, IReadOnlyList<string> directories) =>
        $"Open {directories.Count} sessions in {assistant.Name}, one for each of:\n\n" +
        string.Join("\n", directories.Select(_ => Path.GetFileName(_.TrimEnd(Path.DirectorySeparatorChar)))) +
        "\n\nEach has its prompt typed, for you to read and send.";

    internal static string CopiedInstead(Assistant assistant, int count) =>
        count == 1
            ? $"The prompt couldn't be opened in {assistant.Name}, so it was copied to the clipboard to paste into one."
            : $"{count} prompts couldn't be opened in {assistant.Name}, so they were copied to the clipboard, together, to paste into one.";

    /// <summary>
    /// The wait between one link opened and the next. Tests swap it for none.
    /// </summary>
    internal static Func<Task> Pause { get; set; } = static () => Task.Delay(TimeSpan.FromSeconds(1.5));

    /// <summary>
    /// Asks the user, yes or no. Tests swap it.
    /// </summary>
    internal static Func<string, bool> Confirm { get; set; } = static text =>
        MessageBoxes.Show(text, "Lode", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;

    /// <summary>
    /// Tells the user something. Tests swap it.
    /// </summary>
    internal static Action<string> Told { get; set; } = static text =>
        MessageBoxes.Show(text, "Lode", MessageBoxButtons.OK, MessageBoxIcon.Information);

    static bool TryStart(string link)
    {
        try
        {
            StartLink(link);
            return true;
        }
        catch (Exception exception)
            when (exception is
                      Win32Exception or
                      InvalidOperationException)
        {
            // The app was removed since it was found, say.
            return false;
        }
    }
}
