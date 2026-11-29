/// <summary>
/// A repository on a site, for Clone to list: which site, the heading it is listed under (Your
/// repositories, an organization, an Azure DevOps project), its name as the site shows it, and
/// the urls to clone it from and to open it at.
/// </summary>
sealed record HostedRepo(string Site, string Group, string Name, string CloneUrl, string WebUrl, bool Fork, bool Private);