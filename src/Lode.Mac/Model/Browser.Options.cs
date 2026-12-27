// Settings, which the Windows head calls Options: a page drawn over the folder's rows, opened by
// Lode > Settings…, with a row for each setting that a click changes, scrolled where there are
// more than the window has room for. There is no window of its own for them yet, and a path or a
// number is asked for as Go to Folder asks for one, not typed in a box on the page. Each change is saved as it is made. Where Lode has an app to make of
// itself, there is a second page, macOS, for that and for what macOS hands it: Browser.App.cs.

sealed partial class Browser
{
    const float optionsHeading = 40;
    const float optionHeight = 44;
    const int optionsScroller = 10;

    // How far down the rows are scrolled.
    float optionsScroll;

    /// <summary>
    /// Whether the settings are shown, in place of the folder's rows.
    /// </summary>
    public bool ShowingOptions { get; private set; }

    enum Option
    {
        CodeFolder,
        Appearance,
        HiddenFiles,
        FollowTree,
        RecentFolders,
        TextEditor,
        CloseUnusedTabs,
        UnusedTabHours,
        PromotedFiles,
        SearchIgnored,
        BackgroundFetch,
        FetchEvery,
        MinPublishAge,
        PurgePermanently,
        PurgeKeeps,
        ChangesStartUnticked,
        TerminalApp,
        FirstStart,
        PurgeSettings,
        LodeApp,
        GitHubDesktopLinks,
        VisualStudioLinks,
        Folders
    }

    /// <summary>
    /// The pages of the settings.
    /// </summary>
    public enum OptionsTab
    {
        General,
        MacOS
    }

    /// <summary>
    /// Which page of the settings is shown.
    /// </summary>
    public OptionsTab OptionsShown { get; private set; }

    // What macOS has is asked as its page is gone to, not at each draw.
    void ShowOptions(OptionsTab tab)
    {
        OptionsShown = tab;
        optionsScroll = 0;
        if (tab == OptionsTab.MacOS)
        {
            ReadStanding();
        }

        Dirty = true;
    }

    /// <summary>
    /// A setting's row: what it is, a line on what it is for, and how it stands, as words or,
    /// for one that is on or off, as a switch.
    /// </summary>
    readonly record struct OptionRow(Option Option, string Title, string About, string Value = "", bool? On = null);

    // The page: where the headers and the rows are, down to the Actions panel or the status line.
    RectangleF OptionsPage =>
        new(ListLeft, Top, Math.Max(0, Size.Width - ListLeft), Math.Max(0, Size.Height - Top - statusHeight - BottomHeight));

    // Where the rows are: the page under its heading.
    RectangleF OptionsRows
    {
        get
        {
            var page = OptionsPage;
            return new(page.X, page.Y + optionsHeading, page.Width, Math.Max(0, page.Height - optionsHeading));
        }
    }

    void ScrollOptions(float to) =>
        optionsScroll = Math.Clamp(to, 0, Math.Max(0, OptionRows().Count * optionHeight - OptionsRows.Height));

    List<OptionRow> OptionRows()
    {
        if (OptionsShown == OptionsTab.MacOS &&
            App != null)
        {
            return AppRows();
        }

        var code = "None";
        if (settings.CodeDirectory is { } folder)
        {
            code = FromHome(folder);
        }

        List<OptionRow> rows =
        [
            new(Option.CodeFolder, "Code folder", "Where your git repositories are. A git command in a folder of them is for every one.", code),
            new(Option.Appearance, "Appearance", "Light, dark, or as macOS is.", settings.Theme.ToString()),
            new(Option.HiddenFiles, "Hidden files", "Shown, greyed, or left out and counted in the status line.", On: settings.ShowHidden),
            new(Option.FollowTree, "Sidebar follows the tab", "The sidebar’s folders open down to the folder the tab shows.", On: settings.ExpandToOpenFolder),
            new(Option.RecentFolders, "Recent folders", "The sidebar lists the folders lately gone to.", On: settings.ShowRecent),
            new(Option.TextEditor, "Text editor", "Where Open in Editor opens text files, and Find Results a file at its line.", EditorText()),
            new(Option.CloseUnusedTabs, "Close tabs not looked at", "Tabs no window has shown for a time are closed. Reopen Closed Tab brings one back.", On: settings.CloseUnusedTabs),
            new(Option.UnusedTabHours, "Close them after", "How long a tab goes unlooked at before it is closed.", GitState.CountOf(Math.Max(1, settings.UnusedTabHours), "hour")),
            new(Option.PromotedFiles, "Promoted files", "Files just below a repository’s root that are listed at the root too, src/Lode.slnx say.", PromotedText()),
            new(Option.SearchIgnored, "Search what git ignores", "The search box looks through what git ignores too, bin and node_modules say.", On: settings.SearchIgnored),
            new(Option.BackgroundFetch, "Fetch in the background", "What origin has, for the repository showing, where it is in the code folder.", On: settings.FetchInBackground),
            new(Option.FetchEvery, "Fetch every", "How long a repository goes between background fetches.", Minutes(BackgroundFetch.Interval(settings))),
            new(Option.MinPublishAge, "NuGet minimum publish age", "How long a version has been out before Update NuGet Packages moves to it, where nuget.config sets none.", NugetPreview.AgeText(settings.NuGetMinPublishAgeHours)),
            new(Option.PurgePermanently, "Purge deletes for good", "Git Purge offers deleting outright first, rather than moving what it finds to the Trash.", On: settings.PurgePermanently),
            new(Option.PurgeKeeps, "Purge keeps", "What Git Purge leaves, though git doesn’t track it: patterns as .gitignore has them.", string.Join(' ', settings.PurgeKeeps)),
            new(Option.ChangesStartUnticked, "Changes start unticked", "No file goes in a commit until it is ticked, or staged. Otherwise all do until one is staged.", On: settings.ChangesStartUnticked),
            new(Option.TerminalApp, "Terminal", "The app Open in Terminal opens a folder in.", TerminalText())
        ];

        // Which is what says how Lode is started again.
        if (App != null)
        {
            rows.Add(new(Option.FirstStart, "Restart as first start", "Lode starts again asking what it asked the first time, with the settings and tabs it has.", "Restart…"));
            rows.Add(new(Option.PurgeSettings, "Purge settings and restart", "Lode starts again as a new install: every setting, window and tab is forgotten.", "Purge…"));
        }

        return rows;
    }

    // A path as it is said from the home folder, where it is in it: ~/Code.
    string FromHome(string path)
    {
        if (Locations.Same(path, home))
        {
            return "~";
        }

        if (Locations.IsWithin(path, home))
        {
            return $"~{path[home.Length..]}";
        }

        return path;
    }

    static string Minutes(TimeSpan interval)
    {
        var minutes = (int) interval.TotalMinutes;
        if (minutes % 60 == 0)
        {
            return GitState.CountOf(minutes / 60, "hour");
        }

        return GitState.CountOf(minutes, "minute");
    }

    void DrawOptions(Canvas canvas)
    {
        var palette = Palette;
        var page = OptionsPage;
        var heading = new RectangleF(page.X, page.Y, page.Width, optionsHeading);
        var area = OptionsRows;
        var options = OptionRows();
        ScrollOptions(optionsScroll);
        var total = options.Count * optionHeight;
        var scroller = total > area.Height ? head.ScrollerWidth : 0;

        // The rows first, as the folder's are: one the window is too short for is drawn over by
        // the heading, the Actions panel or the status line, and is clicked only where it shows.
        var y = area.Y - optionsScroll;
        foreach (var option in options)
        {
            var row = new RectangleF(page.X, y, page.Width - scroller, optionHeight);
            y += optionHeight;
            if (row.IntersectsWith(area))
            {
                DrawOption(canvas, option, row, area);
            }
        }

        if (scroller > 0)
        {
            canvas.Scrollers.Add(new(
                optionsScroller,
                new(area.Right - scroller, area.Y, scroller, area.Height),
                (int) optionsScroll,
                (int) area.Height,
                (int) total));
        }

        canvas.Fill(heading, palette.Background);
        canvas.Fill(new(heading.X, heading.Bottom - 1, heading.Width, 1), palette.Edge);
        canvas.Text(new(heading.X + 24, heading.Y, Math.Max(0, heading.Width - 140), optionsHeading), "Settings", palette.Text, FontRole.Bold);
        if (App != null)
        {
            DrawOptionsTabs(canvas, heading.X + 24 + head.Width("Settings", FontRole.Bold) + 20, heading);
        }

        var done = new RectangleF(heading.Right - 24 - 64, heading.Y + 8, 64, 24);
        canvas.Fill(done, Hovered(done) ? palette.Selection : palette.Accent, 6);
        canvas.Text(done, "Done", palette.SelectedText, flags: ItemFlags.Center);
        canvas.Tip(done, "Back to the folder");
        hits.Add(new(done, HitKind.OptionsDone));
        hits.Add(new(page, HitKind.OptionsPage));
    }

    // The pages, beside the heading: the one shown lit, as the tab shown is among the tabs.
    void DrawOptionsTabs(Canvas canvas, float x, RectangleF heading)
    {
        var palette = Palette;
        foreach (var tab in Enum.GetValues<OptionsTab>())
        {
            var name = tab == OptionsTab.MacOS ? "macOS" : "General";
            var bounds = new RectangleF(x, heading.Y + 8, head.Width(name, FontRole.Body) + 24, 24);
            var shown = tab == OptionsShown;
            if (shown ||
                Hovered(bounds))
            {
                canvas.Fill(bounds, palette.Hover, 6);
            }

            canvas.Text(bounds, name, shown ? palette.Text : palette.Dim, flags: ItemFlags.Center);
            hits.Add(new(bounds, HitKind.OptionsTab, (int) tab));
            x = bounds.Right + 4;
        }
    }

    void DrawOption(Canvas canvas, OptionRow option, RectangleF row, RectangleF area)
    {
        var palette = Palette;
        var shown = RectangleF.Intersect(row, area);
        if (Hovered(shown))
        {
            canvas.Fill(RectangleF.Inflate(row, -6, -2), palette.Hover, 5);
        }

        // How it stands at the right, in what room it needs up to half the row, and what it is
        // in the rest.
        var right = row.Right - 24;
        float value = 34;
        if (option.On is { } on)
        {
            DrawSwitch(canvas, new(right - value, row.Y + 12, value, 20), on);
        }
        else
        {
            value = Math.Min(head.Width(option.Value, FontRole.Body) + 4, row.Width / 2);
            canvas.Text(new(right - value, row.Y, value, optionHeight), option.Value, palette.Accent, flags: ItemFlags.Right);
        }

        var left = row.X + 24;
        var width = right - value - 16 - left;
        canvas.Text(new(left, row.Y + 5, width, 18), option.Title, palette.Text);
        canvas.Text(new(left, row.Y + 23, width, 16), option.About, palette.Dim, FontRole.Small);
        hits.Add(new(shown, HitKind.Option, (int) option.Option));
    }

    // A switch, as System Settings draws one: lit with its knob at the right while it is on.
    void DrawSwitch(Canvas canvas, RectangleF bounds, bool on)
    {
        var palette = Palette;
        canvas.Fill(bounds, on ? palette.Accent : palette.Edge, bounds.Height / 2);
        var knob = bounds.Height - 4;
        var x = on ? bounds.Right - knob - 2 : bounds.X + 2;
        canvas.Fill(new(x, bounds.Y + 2, knob, knob), 0xFFFFFFFF, knob / 2);
    }

    void ClickOption(Option option, InputEvent input)
    {
        switch (option)
        {
            case Option.CodeFolder:
                ChooseCodeFolder();
                break;
            case Option.Appearance:
                ChooseAppearance(input);
                break;
            case Option.HiddenFiles:
                ShowHidden(!settings.ShowHidden);
                break;
            case Option.BackgroundFetch:
                settings.FetchInBackground = !settings.FetchInBackground;
                break;
            case Option.FollowTree:
                settings.ExpandToOpenFolder = !settings.ExpandToOpenFolder;
                followed = null;
                break;
            case Option.RecentFolders:
                settings.ShowRecent = !settings.ShowRecent;
                break;
            case Option.SearchIgnored:
                settings.SearchIgnored = !settings.SearchIgnored;
                break;
            case Option.TextEditor:
                ChooseEditor(input);
                break;
            case Option.CloseUnusedTabs:
                settings.CloseUnusedTabs = !settings.CloseUnusedTabs;
                break;
            case Option.UnusedTabHours:
                ChooseUnusedTabHours();
                break;
            case Option.PromotedFiles:
                ChoosePromotedFiles();
                break;
            case Option.FetchEvery:
                ChooseFetchMinutes();
                break;
            case Option.MinPublishAge:
                ChooseMinPublishAge(input);
                break;
            case Option.PurgePermanently:
                settings.PurgePermanently = !settings.PurgePermanently;
                break;
            case Option.PurgeKeeps:
                ChoosePurgeKeeps();
                break;
            case Option.ChangesStartUnticked:
                // Read again for the ticks nobody has set to be as it says.
                settings.ChangesStartUnticked = !settings.ChangesStartUnticked;
                ReadPane(Tab);
                break;
            case Option.TerminalApp:
                ChooseTerminal(input);
                break;
            case Option.FirstStart:
                RestartAsFirstStart();
                break;
            case Option.PurgeSettings:
                PurgeSettings();
                break;
            case Option.LodeApp:
                ClickApp();
                break;
            case Option.GitHubDesktopLinks:
                ClickLinks(LinkHandler.GitHubDesktop);
                break;
            case Option.VisualStudioLinks:
                ClickLinks(LinkHandler.VisualStudio);
                break;
            case Option.Folders:
                ClickFolders();
                break;
        }

        settings.Save();
    }

    void ChooseMinPublishAge(InputEvent input)
    {
        var ages = NugetPreview.MinPublishAges(settings.NuGetMinPublishAgeHours);
        var items = ages
            .Select((hours, index) => new MenuEntry(index + 1, NugetPreview.AgeText(hours), Checked: hours == settings.NuGetMinPublishAgeHours))
            .ToList();
        var chosen = head.Menu(items, input.X, input.Y);
        if (chosen > 0 &&
            chosen <= ages.Count)
        {
            settings.NuGetMinPublishAgeHours = ages[chosen - 1];
        }
    }

    // Asked for as a number of hours, and at least one.
    void ChooseUnusedTabHours()
    {
        var answer = head.Prompt(
            "Close Tabs Not Looked At",
            "How many hours a tab goes without being the one a window shows before it is closed.",
            Math.Max(1, settings.UnusedTabHours).ToString(CultureInfo.InvariantCulture),
            "Set");
        if (answer != null &&
            int.TryParse(answer.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var hours) &&
            hours >= 1)
        {
            settings.UnusedTabHours = Math.Min(hours, 24 * 365);
        }
    }

    string PromotedText()
    {
        if (settings.PromotedFiles.Count == 0)
        {
            return "None";
        }

        return string.Join(' ', settings.PromotedFiles);
    }

    /// <summary>
    /// The files Settings names to list at a repository's root too, from the folders just below
    /// it. Null where it names none.
    /// </summary>
    internal PromotedFiles? Promoted
    {
        get
        {
            if (settings.PromotedFiles.Count > 0 &&
                PromotedFiles.Parse(settings.PromotedFiles) is {IsEmpty: false} patterns)
            {
                return patterns;
            }

            return null;
        }
    }

    // Typed with spaces between, as they are shown. Empty promotes none. Every tab is read
    // again, and watched again, for what is now promoted to it.
    void ChoosePromotedFiles()
    {
        var answer = head.Prompt(
            "Promoted Files",
            "The files to list at a repository’s root too, from the folders just below it, with a space between. A whole name, or one with a * for the rest of it: *.slnx Directory.*.props",
            string.Join(' ', settings.PromotedFiles),
            "Set");
        if (answer == null)
        {
            return;
        }

        settings.PromotedFiles = answer
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var tab in Tabs.Where(_ => _.Found == null))
        {
            Went?.Invoke(tab);
            Load(tab);
        }
    }

    // Typed with spaces between, as they are shown. Empty keeps nothing.
    void ChoosePurgeKeeps()
    {
        var answer = head.Prompt(
            "Purge Keeps",
            "What Git Purge leaves though git doesn’t track it, as .gitignore patterns with a space between: .env *.user .idea/",
            string.Join(' ', settings.PurgeKeeps),
            "Set");
        if (answer == null)
        {
            return;
        }

        settings.PurgeKeeps = answer
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct()
            .ToList();
    }

    void ShowHidden(bool show)
    {
        settings.ShowHidden = show;
        foreach (var each in Tabs)
        {
            // What a search found beneath was found with the hidden ones as they were.
            if (each.Filter.Length > 0)
            {
                SetFilter(each, each.Filter);
            }
            else
            {
                Arrange(each);
            }
        }

        RereadTree();
    }

    // Asked for as a path, offering the folder shown where there is none yet: going to the
    // folder first, then here, sets it with a Return. Empty is no code folder.
    void ChooseCodeFolder()
    {
        var answer = head.Prompt(
            "Code Folder",
            "The path of the folder your git repositories are in. Empty for none.",
            settings.CodeDirectory ?? Tab.Folder,
            "Set");
        if (answer == null)
        {
            return;
        }

        var typed = answer.Trim();
        if (typed.Length == 0)
        {
            settings.CodeDirectory = null;
            return;
        }

        var path = Expanded(typed, home, Tab.Folder);
        if (!Directory.Exists(path))
        {
            head.Ask("There is no folder at that path", path, ["OK"], true);
            return;
        }

        settings.CodeDirectory = Path.TrimEndingDirectorySeparator(path) is {Length: > 0} trimmed ? trimmed : path;
    }

    void ChooseAppearance(InputEvent input)
    {
        var themes = Enum.GetValues<Theme>();
        var items = themes
            .Select((theme, index) => new MenuEntry(index + 1, theme.ToString(), Checked: theme == settings.Theme))
            .ToList();
        var chosen = head.Menu(items, input.X, input.Y);
        if (chosen > 0 &&
            chosen <= themes.Length)
        {
            settings.Theme = themes[chosen - 1];
        }
    }

    void ChooseFetchMinutes()
    {
        var answer = head.Prompt(
            "Fetch Every",
            $"How many minutes a repository goes between background fetches: from {BackgroundFetch.MinimumMinutes} to {BackgroundFetch.MaximumMinutes:N0}, which is a day.",
            ((int) BackgroundFetch.Interval(settings).TotalMinutes).ToString(CultureInfo.InvariantCulture),
            "Set");
        if (answer == null)
        {
            return;
        }

        if (!int.TryParse(answer.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var minutes))
        {
            head.Ask("That isn’t a number of minutes", answer.Trim(), ["OK"], true);
            return;
        }

        settings.FetchMinutes = Math.Clamp(minutes, BackgroundFetch.MinimumMinutes, BackgroundFetch.MaximumMinutes);
    }
}
