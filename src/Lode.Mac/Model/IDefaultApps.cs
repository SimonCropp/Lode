/// <summary>
/// Which app macOS hands a kind of link, or folders, to by default, and making one that. Apart
/// from <see cref="IHead"/>, as it is asked of macOS itself, not of the window: a test, and a
/// screenshot, answers for it.
/// </summary>
interface IDefaultApps
{
    /// <summary>
    /// The app that opens the links of a scheme, as its path, or null where none does.
    /// </summary>
    string? ForLinks(string scheme);

    /// <summary>
    /// Makes the app at a path what opens the links of a scheme. False where macOS wouldn't.
    /// </summary>
    bool SetForLinks(string scheme, string app);

    /// <summary>
    /// The app folders open in, as its path: Finder, unless another has been made it.
    /// </summary>
    string? ForFolders();

    /// <summary>
    /// Makes the app at a path what folders open in, and what other apps show a file in. False
    /// where macOS wouldn't.
    /// </summary>
    bool SetForFolders(string app);

    /// <summary>
    /// Tells macOS of an app as it now is, once what it says it opens has changed.
    /// </summary>
    void Changed(string app);
}
