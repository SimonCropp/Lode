/// <summary>
/// The site a repository's origin is on, GitHub or Azure DevOps say, with the repository's page
/// there, for the status bar to link to.
/// </summary>
sealed partial record RemoteSite(string Name, string Url)
{
    /// <summary>
    /// An issue or pull request a commit's subject names: as it names it, #167 say, and its page
    /// on the site.
    /// </summary>
    public sealed record Reference(string Text, string Url);

    // #167 or !167, not inside a word, as C#10 or page#2, nor an entity, as &#167;; or Azure
    // DevOps' Merged PR 167, as its merges say.
    [GeneratedRegex(@"(?<![\w&])(?<text>(?<sign>[#!])(?<number>[1-9][0-9]{0,8}))(?!\w)|\bMerged (?<text>PR (?<number>[1-9][0-9]{0,8}))\b")]
    private static partial Regex Mention();

    /// <summary>
    /// The issues and pull requests a commit's subject names, each once, in the order named, for
    /// History's View #167 on. #167 is an issue on each site, GitHub's page for one taking a pull
    /// request's number too, and a work item on Azure DevOps; but on Bitbucket a pull request where
    /// it says so, as its merges do. !167 is a merge request on GitLab and a pull request on Azure
    /// DevOps, as is Merged PR 167, and names nothing elsewhere.
    /// </summary>
    public IReadOnlyList<Reference> References(string subject)
    {
        var found = new List<Reference>();
        foreach (Match match in Mention().Matches(subject))
        {
            var number = match.Groups["number"].Value;
            var url = (Name, match.Groups["sign"].Value) switch
            {
                ("GitLab", "#") => $"{Url}/-/issues/{number}",
                ("GitLab", "!") => $"{Url}/-/merge_requests/{number}",
                ("Bitbucket", "#") when subject[..match.Index].EndsWith("pull request ", StringComparison.OrdinalIgnoreCase) => $"{Url}/pull-requests/{number}",
                ("Bitbucket", "#") => $"{Url}/issues/{number}",
                ("Azure DevOps", "#") => $"{ProjectUrl}/_workitems/edit/{number}",
                ("Azure DevOps", "!" or "") => $"{Url}/pullrequest/{number}",
                (_, "#") => $"{Url}/issues/{number}",
                _ => null
            };
            if (url != null &&
                found.All(_ => _.Url != url))
            {
                found.Add(new(match.Groups["text"].Value, url));
            }
        }

        return found;
    }

    // Azure DevOps' project, the repository's page up to its _git, where its work items are.
    string ProjectUrl
    {
        get
        {
            var git = Url.IndexOf("/_git/", StringComparison.Ordinal);
            if (git < 0)
            {
                return Url;
            }

            return Url[..git];
        }
    }

    /// <summary>
    /// A commit's page on the site, for History's View on: GitLab's under /-/, Bitbucket's
    /// under /commits/.
    /// </summary>
    public string CommitUrl(string sha) =>
        Name switch
        {
            "GitLab" => $"{Url}/-/commit/{sha}",
            "Bitbucket" => $"{Url}/commits/{sha}",
            _ => $"{Url}/commit/{sha}"
        };

    /// <summary>
    /// A branch's page on the site, its files as the branch has them, for the status bar's View
    /// on: GitLab's under /-/tree/, Bitbucket's under /src/, Azure DevOps' as a version.
    /// </summary>
    public string BranchUrl(string branch) =>
        Name switch
        {
            "GitLab" => $"{Url}/-/tree/{InPath(branch)}",
            "Bitbucket" => $"{Url}/src/{InPath(branch)}",
            "Azure DevOps" => $"{Url}?version=GB{Uri.EscapeDataString(branch)}",
            _ => $"{Url}/tree/{InPath(branch)}"
        };

    /// <summary>
    /// A tag's page on the site, for the status bar's View on: GitHub's has the tag's release,
    /// where it has one, GitLab's the tag, Bitbucket's and Azure DevOps' its files.
    /// </summary>
    public string TagUrl(string tag) =>
        Name switch
        {
            "GitLab" => $"{Url}/-/tags/{Uri.EscapeDataString(tag)}",
            "Bitbucket" => $"{Url}/src/{InPath(tag)}",
            "Azure DevOps" => $"{Url}?version=GT{Uri.EscapeDataString(tag)}",
            _ => $"{Url}/releases/tag/{InPath(tag)}"
        };

    /// <summary>
    /// The page that creates a pull request from a branch origin has, as GitHub Desktop's Create
    /// pull request opens it, into the default branch, which each site picks: GitHub's compare,
    /// which in a fork compares with the repository it was made from, GitLab's new merge
    /// request, Bitbucket's and Azure DevOps' new pull request, as each links to one from what
    /// it says to a push. The branch is a value in the url for all but GitHub, so escaped whole,
    /// its slashes too.
    /// </summary>
    public string PullRequestUrl(string branch) =>
        Name switch
        {
            "GitLab" => $"{Url}/-/merge_requests/new?merge_request%5Bsource_branch%5D={Uri.EscapeDataString(branch)}",
            "Bitbucket" => $"{Url}/pull-requests/new?source={Uri.EscapeDataString(branch)}&t=1",
            "Azure DevOps" => $"{Url}/pullrequestcreate?sourceRef={Uri.EscapeDataString(branch)}",
            _ => $"{Url}/compare/{InPath(branch)}?expand=1"
        };

    /// <summary>
    /// What the site calls a pull request: GitLab a merge request.
    /// </summary>
    public string PullRequestName =>
        Name == "GitLab" ? "merge request" : "pull request";

    // A branch's or tag's name in a url's path: each part escaped, the slashes between kept, as
    // the sites take feature/x.
    static string InPath(string name) =>
        string.Join('/', name.Split('/').Select(Uri.EscapeDataString));

    /// <summary>
    /// The site origin is on, read from the repository's config, as git would take too long for
    /// every folder gone into. Null without an origin, or one on a site Lode doesn't know.
    /// </summary>
    public static RemoteSite? OfRepo(string repo)
    {
        if (UrlOf(repo, "origin") is not { } url)
        {
            return null;
        }

        return For(url);
    }

    /// <summary>
    /// The site a repository's issues and pull requests are on, for History's View #167 on: a
    /// fork's are on the repository it was made from, upstream, where the commits it brings in
    /// were merged, and where a fork's pull requests go; any other's on origin's site. Null where
    /// neither is on a site Lode knows.
    /// </summary>
    public static RemoteSite? OfIssues(string repo)
    {
        if (UpstreamUrl(repo) is { } upstream &&
            For(upstream) is { } site)
        {
            return site;
        }

        return OfRepo(repo);
    }

    /// <summary>
    /// The url of the repository's upstream remote, the repository a fork was made from, as
    /// GitHub Desktop names it, read from its config as <see cref="OfRepo"/> reads origin's. Null
    /// for a repository that isn't a fork, or has no upstream remote to say it is one.
    /// </summary>
    public static string? UpstreamUrl(string repo) =>
        UrlOf(repo, "upstream");

    /// <summary>
    /// Whether the repository has a remote called <paramref name="remote"/>, read from its config
    /// as <see cref="UpstreamUrl"/> is.
    /// </summary>
    internal static bool HasRemote(string repo, string remote) =>
        UrlOf(repo, remote) != null;

    static string? UrlOf(string repo, string remote)
    {
        try
        {
            if (CodeCommands.GitDirectory(repo) is not { } git)
            {
                return null;
            }

            return RemoteUrl(File.ReadAllLines(Path.Combine(CodeCommands.CommonDirectory(git), "config")), remote);
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException or
                    ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The url of the [remote "origin"] section of a git config, or null.
    /// </summary>
    internal static string? OriginUrl(IEnumerable<string> config) =>
        RemoteUrl(config, "origin");

    /// <summary>
    /// The url of the [remote "<paramref name="remote"/>"] section of a git config, or null.
    /// </summary>
    internal static string? RemoteUrl(IEnumerable<string> config, string remote)
    {
        var section = $"[remote \"{remote}\"]";
        var inRemote = false;
        foreach (var raw in config)
        {
            var line = raw.Trim();
            if (line.StartsWith('['))
            {
                inRemote = line.Equals(section, StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inRemote)
            {
                continue;
            }

            var equals = line.IndexOf('=');
            if (equals > 0 &&
                line[..equals].Trim().Equals("url", StringComparison.OrdinalIgnoreCase))
            {
                return line[(equals + 1)..].Trim().Trim('"');
            }
        }

        return null;
    }

    /// <summary>
    /// The GitHub Enterprise servers, by host, in lower case, from
    /// <see cref="Settings.GitHubEnterpriseHosts"/>: put in as Lode starts, and again as Options
    /// changes them. Each is GitHub, its pages laid out as github.com's are.
    /// </summary>
    internal static IReadOnlySet<string> GitHubEnterprise { get; private set; } = new HashSet<string>();

    /// <summary>
    /// Makes the servers <paramref name="hosts"/> name GitHub Enterprise, each a host, or a url
    /// of one, as it might be pasted from the browser.
    /// </summary>
    internal static void UseGitHubEnterprise(IEnumerable<string> hosts)
    {
        var servers = EnterpriseHosts(hosts).ToHashSet(StringComparer.Ordinal);
        if (servers.SetEquals(GitHubEnterprise))
        {
            return;
        }

        GitHubEnterprise = servers;

        // The site each repository's origin is on is kept with what was read of it, and may be
        // another now, or none: each is read again, and its views told, rather than shown
        // without its View on GitHub, or with one to nowhere, until something in it changes.
        GitCache.AllChanged(null);
    }

    /// <summary>
    /// The hosts of the GitHub Enterprise servers <paramref name="typed"/> names, each once, in
    /// the order typed, leaving out what names none.
    /// </summary>
    internal static List<string> EnterpriseHosts(IEnumerable<string> typed) =>
        typed
            .Select(EnterpriseHost)
            .OfType<string>()
            .Distinct(StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// The host of a GitHub Enterprise server, in lower case, from its host, or a url of one:
    /// github.example.com, https://github.example.com/ or a repository's page there. Null for
    /// nothing a host, or github.com, which needs no adding.
    /// </summary>
    internal static string? EnterpriseHost(string typed)
    {
        typed = typed.Trim();
        if (!typed.Contains("://", StringComparison.Ordinal))
        {
            typed = $"https://{typed}";
        }

        if (!Uri.TryCreate(typed, UriKind.Absolute, out var uri) ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6))
        {
            return null;
        }

        var host = uri.Host.ToLowerInvariant();
        if (host == "github.com")
        {
            return null;
        }

        return host;
    }

    /// <summary>
    /// The site and page for a remote's url, as https, ssh, or git's user@host:path. GitHub,
    /// GitHub Enterprise's servers in <see cref="GitHubEnterprise"/>, GitLab, Bitbucket and Azure
    /// DevOps, under its dev.azure.com name and its older visualstudio.com one.
    /// </summary>
    internal static RemoteSite? For(string remote) =>
        For(remote, GitHubEnterprise);

    /// <param name="gitHubEnterprise">The GitHub Enterprise servers, by host, in lower case.</param>
    internal static RemoteSite? For(string remote, IReadOnlySet<string> gitHubEnterprise)
    {
        if (HostAndPath(remote.Trim()) is not var (host, path))
        {
            return null;
        }

        // The slashes first: a remote ending .git/ is the repository without its .git too.
        path = path.Trim('/');
        if (path.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^4];
        }

        var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
        host = host.ToLowerInvariant();

        // As github.com: the owner and name, whatever page of the repository it is.
        if (parts.Length >= 2 &&
            gitHubEnterprise.Contains(host))
        {
            return new("GitHub", $"https://{host}/{parts[0]}/{parts[1]}");
        }

        switch (host)
        {
            case "github.com" when parts.Length >= 2:
                return new("GitHub", $"https://github.com/{parts[0]}/{parts[1]}");
            case "gitlab.com" when parts.Length >= 2:
                return new("GitLab", $"https://gitlab.com/{path}");
            case "bitbucket.org" when parts.Length >= 2:
                return new("Bitbucket", $"https://bitbucket.org/{parts[0]}/{parts[1]}");
            case "dev.azure.com" when AzureRepository(parts, 1) is { } repository:
                return new("Azure DevOps", $"https://dev.azure.com/{repository}");

            // Over ssh: v3/organization/project/repository.
            case "ssh.dev.azure.com" or "vs-ssh.visualstudio.com" when parts is ["v3", var organization, var project, var repository]:
                return new("Azure DevOps", $"https://dev.azure.com/{organization}/{project}/_git/{repository}");
        }

        if (host.EndsWith(".visualstudio.com", StringComparison.Ordinal) &&
            AzureRepository(parts, 0) is { } inCollection)
        {
            return new("Azure DevOps", $"https://{host}/{inCollection}");
        }

        return null;
    }

    // An Azure DevOps path up to its repository, the name after _git, whatever page of it
    // follows, a pull request say: organization/Project/_git/repo, or without the project
    // where the repository has its name. At least <paramref name="before"/> parts come before
    // the _git, the organization under dev.azure.com. Null with no _git, or no name after it.
    static string? AzureRepository(string[] parts, int before)
    {
        var git = Array.IndexOf(parts, "_git");
        if (git < before ||
            git + 1 >= parts.Length)
        {
            return null;
        }

        return string.Join('/', parts[..(git + 2)]);
    }

    // A url's host and path, or those of git's scp-like user@host:path.
    static (string Host, string Path)? HostAndPath(string remote)
    {
        if (remote.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(remote, UriKind.Absolute, out var uri) ||
                uri.Host.Length == 0)
            {
                return null;
            }

            return (uri.Host, uri.AbsolutePath);
        }

        var colon = remote.IndexOf(':');
        var at = remote.IndexOf('@');

        // A drive letter, C:\..., is a folder, not a host.
        if (colon < 2 ||
            at > colon)
        {
            return null;
        }

        // A name a host can have, with no slash in it, nor anything else a url's host ends at:
        // git itself takes a slash before the colon to make the whole a path. Taken as the
        // host, with its end one a site is known by, x.visualstudio.com say, what was before
        // the slash was the host of the url made of it, anyone's.
        var host = remote[(at + 1)..colon];
        if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
        {
            return null;
        }

        return (host, remote[(colon + 1)..]);
    }

    /// <summary>
    /// The repository's page, the same for every url of it: https or ssh, with a user name or
    /// without, Azure DevOps under its dev.azure.com name or its older visualstudio.com one, and
    /// either case, as the sites take any.
    /// </summary>
    internal static string? Canonical(string remote)
    {
        if (For(remote) is not { } site)
        {
            return null;
        }

        var url = Uri.UnescapeDataString(site.Url);
        const string visualStudio = ".visualstudio.com/";
        var host = url.IndexOf(visualStudio, StringComparison.OrdinalIgnoreCase);
        if (host > 0)
        {
            const string https = "https://";
            var organization = url[https.Length..host];
            url = $"https://dev.azure.com/{organization}/{url[(host + visualStudio.Length)..]}";
        }

        // Older Azure DevOps urls name the collection, which dev.azure.com has one of.
        url = url.Replace("/DefaultCollection/", "/", StringComparison.OrdinalIgnoreCase);
        return url.ToLowerInvariant();
    }
}
