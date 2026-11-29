/// <summary>
/// The repository a fork was made from: the url to fetch it from, and its default branch.
/// </summary>
sealed record ForkParent(string Url, string DefaultBranch);