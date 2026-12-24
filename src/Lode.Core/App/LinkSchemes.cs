/// <summary>
/// The schemes of the links code sites give to hand a repository to a desktop app, which reach
/// Lode on its command line once it has taken them over. Here, apart from the taking over, which
/// is the Windows registry's, for the launch that only has to tell a link from a folder.
/// </summary>
static class LinkSchemes
{
    public const string GitHubDesktop = "x-github-client";
    public const string VisualStudio = "git-client";

    public static IReadOnlyList<string> All { get; } = [GitHubDesktop, VisualStudio];

    public static bool IsLink(string argument) =>
        SchemeOf(argument) != null;

    /// <summary>
    /// The scheme the argument is a link of, or null for one that is no such link: a folder, a
    /// file, a switch.
    /// </summary>
    public static string? SchemeOf(string argument)
    {
        foreach (var scheme in All)
        {
            if (argument.Length > scheme.Length &&
                argument[scheme.Length] == ':' &&
                argument.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            {
                return scheme;
            }
        }

        return null;
    }
}
