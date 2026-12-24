/// <summary>
/// What Lode was started to do. Arguments that are not switches are folders or files to open,
/// apart from virtual folders Lode cannot show.
/// </summary>
sealed record CommandLine(CommandKind Kind, IReadOnlyList<string> Paths, string? Error = null)
{
    /// <summary>
    /// Virtual folders, Control Panel or the Recycle Bin say, named as the shell names them
    /// ("::{CLSID}" and what follows), which open in File Explorer. Replace takes the explore
    /// verb on Folder, which apps also ask for these, so they reach Lode beside real folders.
    /// This PC is not one of them: Lode shows it.
    /// </summary>
    public IReadOnlyList<string> ForExplorer { get; init; } = [];

    /// <summary>
    /// Links a code site gave for a desktop app, GitHub Desktop or Visual Studio, which reach
    /// Lode once it has taken them over (see <see cref="LinkSchemes"/>). Each opens the
    /// repository it names from the code folder.
    /// </summary>
    public IReadOnlyList<string> Links { get; init; } = [];

    static bool IsLink(string argument) =>
        LinkSchemes.IsLink(argument);

    /// <summary>
    /// <see cref="Paths"/> as full paths. A relative one is from the folder this launch was
    /// started in, which only this launch knows: a copy of Lode already running, which the
    /// paths are handed to, was started somewhere else.
    /// </summary>
    public IReadOnlyList<string> FullPaths() =>
        Paths
            .Select(_ => Locations.Normalize(_) ?? _)
            .ToList();

    public const string Usage =
        """
        Usage: lode [folder or file ...]
               lode --replace-explorer
               lode --restore-explorer
               lode --mcp

          folder or file      Open each in a tab. A file opens its folder with the file selected.
                              With none, the tabs from last time are reopened.
          --replace-explorer  Open folders, drives and Win+E in Lode instead of File Explorer,
                              for the current Windows account.
          --restore-explorer  Undo --replace-explorer, so File Explorer opens them again.
          --mcp               Run an MCP server over stdin and stdout, for an AI assistant to
                              say where each repository stands, and clean up branches.
          --help              Show this help.
        """;

    /// <summary>
    /// <see cref="Usage"/> off Windows, where there is no File Explorer to take the place of.
    /// </summary>
    public const string UnixUsage =
        """
        Usage: lode [folder or file ...]
               lode --mcp

          folder or file      Open each in a tab. A file opens its folder with the file selected.
                              With none, the tabs from last time are reopened.
          --mcp               Run an MCP server over stdin and stdout, for an AI assistant to
                              say where each repository stands, and clean up branches.
          --help              Show this help.
        """;

    public static CommandLine Parse(IReadOnlyList<string> arguments)
    {
        // An empty argument, "" from a shortcut or a script whose variable was unset say, names
        // nothing. Kept, it ended the paths handed to the copy of Lode running, a line of nothing
        // being their end, and those after it were never opened.
        var given = arguments
            .Where(_ => !string.IsNullOrWhiteSpace(_))
            .ToList();
        var switches = given.Where(IsSwitch).ToList();
        if (switches.Count == 0)
        {
            return new(
                CommandKind.Open,
                given
                    .Where(_ => !Locations.IsVirtual(_) &&
                                !IsLink(_)).ToList())
            {
                ForExplorer = given.Where(Locations.IsVirtual).ToList(),
                Links = given.Where(IsLink).ToList()
            };
        }

        if (given.Count > 1)
        {
            return new(CommandKind.Help, [], "Pass one switch on its own, without folders or files.");
        }

        return switches[0].ToLowerInvariant() switch
        {
            "--replace-explorer" => new(CommandKind.ReplaceExplorer, []),
            "--restore-explorer" => new(CommandKind.RestoreExplorer, []),
            "--mcp" => new(CommandKind.Mcp, []),
            "--help" or "-h" or "-?" or "/?" => new(CommandKind.Help, []),
            var unknown => new(CommandKind.Help, [], $"Unknown option: {unknown}")
        };
    }

    // "/?" is the Windows way of asking for help. Other arguments that start with a slash are
    // left as paths, since "/" can begin one.
    static bool IsSwitch(string argument) =>
        argument.StartsWith('-') || argument == "/?";
}
