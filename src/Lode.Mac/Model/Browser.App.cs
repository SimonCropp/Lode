// Lode's app in Applications, and what macOS hands it: the macOS page of Settings. Lode.app is
// made there, and removed; each kind of repository link is taken over and given back on its own,
// as on the Links page of the Windows head's Options; and folders are, as its File Explorer page
// has Lode take Explorer's place. What macOS has is asked of it each time the page is shown: an
// app that takes its links back, as GitHub Desktop does, is seen to have.

sealed partial class Browser
{
    /// <summary>
    /// Lode's app, and what macOS hands to which app. None in a test that has nothing to do
    /// with it, where Settings has no macOS page.
    /// </summary>
    public LodeApp? App { get; set; }

    // How the app stands, as last asked: whether it is there, and what macOS hands it.
    sealed record Standing(bool Made, bool Foreign, IReadOnlySet<string> Links, bool Folders);

    Standing standing = new(false, false, new HashSet<string>(), false);

    // Finder, which folders are given back to where what had them before isn't known.
    const string finder = "/System/Library/CoreServices/Finder.app";

    void ReadStanding()
    {
        if (App is not { } app)
        {
            return;
        }

        var made = app.Bundle.IsLodes;
        var foreign = !made && Directory.Exists(app.Bundle.Location);
        var links = new HashSet<string>();
        var folders = false;
        if (made)
        {
            foreach (var handler in LinkHandler.All)
            {
                if (IsApp(app, app.Defaults.ForLinks(handler.Scheme)))
                {
                    links.Add(handler.Scheme);
                }
            }

            folders = IsApp(app, app.Defaults.ForFolders());
        }

        standing = new(made, foreign, links, folders);
        Dirty = true;
    }

    static bool IsApp(LodeApp app, string? path) =>
        path != null &&
        Locations.Same(Path.TrimEndingDirectorySeparator(path), app.Bundle.Location);

    List<OptionRow> AppRows()
    {
        var there = "Not there";
        if (standing.Made)
        {
            there = "In Applications";
        }
        else if (standing.Foreign)
        {
            there = "Not Lode’s";
        }

        var rows = new List<OptionRow>
        {
            new(Option.LodeApp, "Lode.app", "Lode in your Applications folder, to start from Finder, Spotlight or the Dock. The switches below need it.", there)
        };
        foreach (var handler in LinkHandler.All)
        {
            var held = standing.Links.Contains(handler.Scheme);
            var about = $"{handler.Buttons.Replace('\'', '’')}: the repository opens in a tab.";

            // Taken, and since taken back: by the app, as GitHub Desktop does when it starts.
            if (!held &&
                settings.LinksTaken.ContainsKey(handler.Scheme))
            {
                about = $"{handler.App} has taken its links back. A click has them open in Lode again.";
            }

            rows.Add(new(OptionOf(handler), $"{handler.App}’s links", about, On: held));
        }

        rows.Add(new(Option.Folders, "Folders open in Lode", "Folders other apps open, and files they show in Finder, come to Lode. The desktop stays Finder’s.", On: standing.Folders));
        return rows;
    }

    static Option OptionOf(LinkHandler handler)
    {
        if (handler == LinkHandler.GitHubDesktop)
        {
            return Option.GitHubDesktopLinks;
        }

        return Option.VisualStudioLinks;
    }

    // Lode.app, made or removed, each once asked.
    void ClickApp()
    {
        if (App is not { } app)
        {
            return;
        }

        ReadStanding();
        if (standing.Foreign)
        {
            Tell("That Lode.app isn’t one Lode made", $"{FromHome(app.Bundle.Location)} is left as it is. Move it away for Lode to make its own.");
            return;
        }

        if (standing.Made)
        {
            RemoveApp(app);
            return;
        }

        var answer = head.Ask(
            "Add Lode to Applications?",
            $"Lode.app is made at {FromHome(app.Bundle.Location)}, and Lode starts again from it, with the tabs it has.",
            ["Add", "Cancel"],
            false);
        if (answer == 0 &&
            MakeApp(app, settings.LinksTaken.Keys))
        {
            StartFromApp(app);
        }
    }

    // Whether the app was made, saying why where it wasn't.
    bool MakeApp(LodeApp app, IEnumerable<string> schemes)
    {
        if (app.Head is not { } source)
        {
            return app.Bundle.IsLodes;
        }

        if (app.Bundle.Make(source, app.Setup(schemes)) is { } problem)
        {
            head.Ask("Lode.app couldn’t be made", problem, ["OK"], true);
            return false;
        }

        app.Defaults.Changed(app.Bundle.Location);
        return true;
    }

    // Lode goes, and the shell that outlives it starts the app, which opens the tabs saved.
    void StartFromApp(LodeApp app)
    {
        app.AfterExit(AppStart.OpenCommand(app.Bundle.Location));
        Quit();
    }

    void RemoveApp(LodeApp app)
    {
        var message = "macOS hands Lode nothing from then on, and Lode is started with lode in a terminal.";
        if (app.Running)
        {
            message = "Lode quits to remove it, and starts again from the lode command, with the tabs it has. macOS hands Lode nothing from then on.";
        }

        if (head.Ask("Remove Lode.app from Applications?", message, ["Remove", "Cancel"], false) != 0)
        {
            return;
        }

        // What it was handed goes back to what had it, while there is still an app to say so of.
        foreach (var handler in LinkHandler.All)
        {
            if (settings.LinksTaken.ContainsKey(handler.Scheme))
            {
                GiveBackLinks(app, handler);
            }
        }

        if (standing.Folders ||
            settings.FoldersTakenFrom != null)
        {
            GiveBackFolders(app);
        }

        // A program can't delete what it is running from and go on: the rest of it is read
        // from there as it is needed.
        if (app.Running)
        {
            app.AfterExit(AppStart.RemoveCommand(app.Bundle.Location, app.Shim));
            Quit();
            return;
        }

        if (app.Bundle.Remove() is { } problem)
        {
            head.Ask("Lode.app couldn’t be removed", problem, ["OK"], true);
        }
        else
        {
            lastOutcome = "Lode.app removed";
        }

        ReadStanding();
    }

    // A kind of link, taken over or given back.
    void ClickLinks(LinkHandler handler)
    {
        if (App is not { } app)
        {
            return;
        }

        ReadStanding();
        if (standing.Links.Contains(handler.Scheme))
        {
            GiveBackLinks(app, handler);
            lastOutcome = $"{handler.App}’s links given back";
            ReadStanding();
            return;
        }

        if (!AppFor(app, $"{handler.App}’s links", [.. settings.LinksTaken.Keys, handler.Scheme], out var made))
        {
            return;
        }

        // What opened them before, to give them back to, and to hand on a link Lode can't
        // open. Kept from an earlier take where the app has taken them back since.
        var before = app.Defaults.ForLinks(handler.Scheme);
        if (before != null &&
            !IsApp(app, before))
        {
            settings.LinksTaken[handler.Scheme] = before;
        }
        else
        {
            settings.LinksTaken.TryAdd(handler.Scheme, "");
        }

        // The app says it opens them, which macOS has to be told before it will hand them over.
        var described = app.Bundle.Describe(app.Setup(settings.LinksTaken.Keys));
        if (described != null ||
            !app.Defaults.SetForLinks(handler.Scheme, app.Bundle.Location))
        {
            settings.LinksTaken.Remove(handler.Scheme);
            app.Bundle.Describe(app.Setup(settings.LinksTaken.Keys));
            app.Defaults.Changed(app.Bundle.Location);
            head.Ask($"macOS wouldn’t hand {handler.App}’s links to Lode", described ?? "They open as they did.", ["OK"], true);
        }
        else
        {
            lastOutcome = $"{handler.App}’s links open in Lode";
        }

        ReadStanding();
        if (made)
        {
            StartFromApp(app);
        }
    }

    // Back to the app that had them, where it is still there, and Lode's app no longer says it
    // opens them: with nothing else that does, they go nowhere, as before.
    void GiveBackLinks(LodeApp app, LinkHandler handler)
    {
        if (settings.LinksTaken.TryGetValue(handler.Scheme, out var before) &&
            before.Length > 0 &&
            Directory.Exists(before))
        {
            app.Defaults.SetForLinks(handler.Scheme, before);
        }

        settings.LinksTaken.Remove(handler.Scheme);
        app.Bundle.Describe(app.Setup(settings.LinksTaken.Keys));
        app.Defaults.Changed(app.Bundle.Location);
    }

    void ClickFolders()
    {
        if (App is not { } app)
        {
            return;
        }

        ReadStanding();
        if (standing.Folders)
        {
            GiveBackFolders(app);
            lastOutcome = "Folders open in Finder again";
            ReadStanding();
            return;
        }

        if (!AppFor(app, "folders", settings.LinksTaken.Keys, out var made))
        {
            return;
        }

        var before = app.Defaults.ForFolders();
        if (before == null ||
            IsApp(app, before))
        {
            before = finder;
        }

        if (app.Defaults.SetForFolders(app.Bundle.Location))
        {
            settings.FoldersTakenFrom = before;
            lastOutcome = "Folders open in Lode";
        }
        else
        {
            head.Ask("macOS wouldn’t hand folders to Lode", "They open as they did.", ["OK"], true);
        }

        ReadStanding();
        if (made)
        {
            StartFromApp(app);
        }
    }

    void GiveBackFolders(LodeApp app)
    {
        var before = settings.FoldersTakenFrom;
        if (before == null ||
            !Directory.Exists(before))
        {
            before = finder;
        }

        app.Defaults.SetForFolders(before);
        settings.FoldersTakenFrom = null;
    }

    // Whether there is an app for macOS to hand things to: Lode's, made here once asked where
    // it isn't there, with made saying that it was, and that Lode is to start again from it.
    bool AppFor(LodeApp app, string what, IEnumerable<string> schemes, out bool made)
    {
        made = false;
        if (standing.Made)
        {
            return true;
        }

        if (standing.Foreign)
        {
            Tell("That Lode.app isn’t one Lode made", $"{FromHome(app.Bundle.Location)} is left as it is. Move it away for Lode to make its own.");
            return false;
        }

        var answer = head.Ask(
            "This needs Lode.app",
            $"macOS hands {what} only to an app. Lode.app is made at {FromHome(app.Bundle.Location)}, and Lode starts again from it, with the tabs it has.",
            ["Add", "Cancel"],
            false);
        if (answer != 0 ||
            !MakeApp(app, schemes))
        {
            return false;
        }

        made = true;
        ReadStanding();
        return true;
    }

    // The Dock's menu for Lode, above macOS's own: a new tab, then the folders pinned and those
    // lately gone to, as the taskbar's jump list has them on Windows.
    const int dockBase = 4300;
    const int dockMostRecent = 10;

    List<string> dockFolders = [];

    /// <summary>
    /// The Dock's menu as it now stands. What is picked comes back as a command, to
    /// <see cref="Run(int)"/>.
    /// </summary>
    public IReadOnlyList<MenuEntry> DockMenu()
    {
        var items = new List<MenuEntry>
        {
            new((int) Command.NewWindow, "New Window"),
            new((int) Command.NewTab, "New Tab")
        };
        var folders = new List<string>();
        Add(settings.PinnedFolders);
        if (settings.ShowRecent)
        {
            Add(settings.RecentFolders
                .Where(_ => !settings.PinnedFolders.Any(pinned => Locations.Same(pinned, _)))
                .Take(dockMostRecent));
        }

        dockFolders = folders;
        return items;

        void Add(IEnumerable<string> listed)
        {
            var first = true;
            foreach (var folder in listed)
            {
                if (first)
                {
                    items.Add(MenuEntry.Line());
                    first = false;
                }

                items.Add(new(dockBase + folders.Count, BrowserTab.NameOf(folder)));
                folders.Add(folder);
            }
        }
    }

    // A folder of the Dock's menu: shown in the tab that has it, or a new one.
    bool RunDock(int id)
    {
        var index = id - dockBase;
        if (index < 0 ||
            index >= dockFolders.Count)
        {
            return false;
        }

        Arrive([dockFolders[index]]);
        return true;
    }
}
