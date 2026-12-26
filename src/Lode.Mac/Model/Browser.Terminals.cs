// The terminal Open in Terminal opens a folder in: macOS's own, or another picked in Settings, from
// those installed that open a folder handed to them, or any app at all.

sealed partial class Browser
{
    static string[] terminalBundles =
    [
        "Ghostty.app",
        "iTerm.app",
        "kitty.app",
        "Warp.app"
    ];

    const int terminalOwn = 1;
    const int terminalOther = 2;
    const int terminalBase = 10;

    void OpenTerminal(string folder)
    {
        // One gone since it was picked is macOS's own again.
        if (settings.TerminalApp is { } app &&
            Editors.Exists(app))
        {
            head.OpenWith(app, [folder]);
            return;
        }

        head.OpenTerminal(folder);
    }

    string TerminalText()
    {
        if (settings.TerminalApp is { } app &&
            Editors.Exists(app))
        {
            return AppName(app);
        }

        return "Terminal";
    }

    void ChooseTerminal(InputEvent input)
    {
        var chosen = settings.TerminalApp;
        var apps = terminalBundles
            .Select(Editors.PathOf)
            .OfType<string>()
            .ToList();
        if (chosen != null &&
            Editors.Exists(chosen) &&
            !apps.Contains(chosen))
        {
            apps.Add(chosen);
        }

        List<MenuEntry> items = [new(terminalOwn, "Terminal", Checked: TerminalText() == "Terminal")];
        items.AddRange(apps.Select((app, index) => new MenuEntry(terminalBase + index, AppName(app), Checked: app == chosen)));
        items.Add(MenuEntry.Line());
        items.Add(new(terminalOther, "Other…"));
        var picked = head.Menu(items, input.X, input.Y);
        switch (picked)
        {
            case terminalOwn:
                settings.TerminalApp = null;
                break;
            case terminalOther:
                if (head.ChooseApp("Pick the app to open folders in from Open in Terminal.") is {Length: > 0} other)
                {
                    settings.TerminalApp = other;
                }

                break;
            case >= terminalBase when picked - terminalBase < apps.Count:
                settings.TerminalApp = apps[picked - terminalBase];
                break;
        }
    }
}
