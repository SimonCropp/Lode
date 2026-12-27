// What a new install is asked once its first window is up, as the Windows head asks in a dialog
// before it: the code folder, without which a git command in a folder of repositories is for none
// of them and nothing is fetched in the background, and the appearance. Each is in Settings too.
// And the two rows of Settings that have Lode start over, to be asked it again: with the settings
// it has, or as a new install, with none.

sealed partial class Browser
{
    /// <summary>
    /// Asks a new install for the settings that matter most, and saves them, whatever was
    /// answered, so it isn't asked again.
    /// </summary>
    internal void AskFirstSettings()
    {
        // The window as it stands, for the questions to be over rather than over nothing.
        DrawNow?.Invoke();
        if (head.Ask(
                "Welcome to Lode",
                "Pick the folder your git repositories are in, for Lode to fetch the one you are looking at, and to run a git command on every repository in a folder at once. It can be changed in Settings.",
                ["Choose Code Folder…", "Skip"],
                false) == 0 &&
            head.ChooseFolder("Pick the folder your git repositories are in.", home, "Choose") is {Length: > 0} code)
        {
            settings.CodeDirectory = Path.TrimEndingDirectorySeparator(code);
        }

        // In the order of Theme's values, the first being as macOS is.
        var theme = head.Ask(
            "How should Lode look?",
            "This can be changed in Settings too, from the Lode menu.",
            ["As macOS Is", "Light", "Dark"],
            false);
        settings.Theme = theme switch
        {
            1 => Theme.Light,
            2 => Theme.Dark,
            _ => Theme.System
        };
        settings.Save();
        Dirty = true;
    }

    void RestartAsFirstStart()
    {
        if (App is not { } app ||
            head.Ask(
                "Restart Lode as at its first start?",
                "Lode closes and starts again, asking for the code folder and how it looks. The other settings, and the windows and tabs open, stay as they are.",
                ["Restart", "Cancel"],
                false) != 0 ||
            !MayClose())
        {
            return;
        }

        settings.FirstStartNext = true;
        StartAgain(app);
    }

    void PurgeSettings()
    {
        // Cancel first, as what a Return picks: there is no undoing it.
        if (App is not { } app ||
            head.Ask(
                "Purge Lode’s settings?",
                "Every setting goes back to how a new install has it, and Lode forgets the windows and tabs open. They can’t be brought back. Lode then starts again, asking what it asked the first time. Links and folders that open in Lode still do.",
                ["Cancel", "Purge and Restart"],
                true) != 1 ||
            !MayClose())
        {
            return;
        }

        try
        {
            settings.Purge();
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    SecurityException)
        {
            head.Ask("Lode’s settings couldn’t be purged", exception.Message, ["OK"], true);
            return;
        }

        StartAgain(app);
    }

    // Lode goes, and the shell that outlives it starts it again. The windows are saved as at any
    // quit, though not where the settings were just purged, which nothing is saved over.
    void StartAgain(LodeApp app)
    {
        app.AfterExit(app.StartCommand);
        End();
    }
}
