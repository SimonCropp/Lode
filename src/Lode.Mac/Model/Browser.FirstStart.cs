// What a new install is asked once its first window is up, as the Windows head asks in a dialog
// before it: the code folder, without which a git command in a folder of repositories is for none
// of them and nothing is fetched in the background, and the appearance. Each is in Settings too.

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
}
