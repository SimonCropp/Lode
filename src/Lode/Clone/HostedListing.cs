/// <summary>
/// The repositories a site listed, and why any it couldn't list weren't: not signed in, say.
/// </summary>
sealed record HostedListing(IReadOnlyList<HostedRepo> Repos, IReadOnlyList<string> Problems)
{
    public static HostedListing Failed(string problem) =>
        new([], [problem]);
}