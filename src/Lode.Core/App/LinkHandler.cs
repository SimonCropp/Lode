/// <summary>
/// A kind of link a code site gives to hand a repository to a desktop app: the scheme it has,
/// what the site's button says, the app it is for, and whether that app takes the links back
/// when it starts. What takes them over is each system's own: the registry's on Windows, and
/// Launch Services' on a Mac.
/// </summary>
sealed record LinkHandler(string Id, string Scheme, string Buttons, string App, bool TakesBack)
{
    public static readonly LinkHandler GitHubDesktop = new(
        "gitHubDesktop",
        LinkSchemes.GitHubDesktop,
        "GitHub's Open with GitHub Desktop",
        "GitHub Desktop",
        TakesBack: true);

    public static readonly LinkHandler VisualStudio = new(
        "visualStudio",
        LinkSchemes.VisualStudio,
        "GitHub's Open with Visual Studio and Azure DevOps' Clone in Visual Studio",
        "Visual Studio",
        TakesBack: false);

    public static readonly IReadOnlyList<LinkHandler> All = [GitHubDesktop, VisualStudio];

    /// <summary>
    /// Whether <paramref name="argument"/> is a link of one of <see cref="All"/>, and which.
    /// </summary>
    public static LinkHandler? Of(string argument) =>
        All.FirstOrDefault(_ => argument.StartsWith(_.Scheme + ":", StringComparison.OrdinalIgnoreCase));
}
