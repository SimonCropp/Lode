/// <summary>
/// A link a code site gave to hand a repository to a desktop app, which reached Lode because
/// it took such links over (see <see cref="LinkHandler"/>): the repository's remote, and the
/// file in it the link names, if any.
/// </summary>
sealed record RepositoryLink(LinkHandler Handler, string Link, string Remote, string? File)
{
    /// <summary>
    /// The branch the link was for, a pull request's say, or null. Only a clone the link made is
    /// switched to it: one already in the code folder may have changes on its own branch.
    /// </summary>
    public string? Branch { get; init; }

    /// <summary>
    /// The repository a link names, or null when it names none Lode can tell. GitHub Desktop's
    /// are x-github-client://openRepo/{url}, with ?branch= and, for a file, &amp;filepath=.
    /// Visual Studio's are git-client://clone?repo={url, escaped}.
    /// </summary>
    public static RepositoryLink? Parse(string link)
    {
        if (LinkHandler.Of(link) is not { } handler)
        {
            return null;
        }

        var rest = link[(handler.Scheme.Length + 1)..].TrimStart('/');
        var question = rest.IndexOf('?');
        var path = question < 0 ? rest : rest[..question];
        var query = question < 0 ? "" : rest[(question + 1)..];
        var parameters = Query(query);

        string? remote;
        string? file = null;
        string? branch = null;
        if (handler == LinkHandler.GitHubDesktop)
        {
            const string openRepo = "openRepo/";
            if (!path.StartsWith(openRepo, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            remote = Uri.UnescapeDataString(path[openRepo.Length..]);
            file = parameters.GetValueOrDefault("filepath");
            branch = parameters.GetValueOrDefault("branch");
        }
        else
        {
            if (!path.TrimEnd('/').Equals("clone", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            remote = parameters.GetValueOrDefault("repo");
        }

        if (string.IsNullOrWhiteSpace(remote) ||
            RemoteSite.For(remote) == null)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(file))
        {
            file = null;
        }

        // One git would take for an option, which no branch's name can be.
        if (string.IsNullOrWhiteSpace(branch) ||
            branch.StartsWith('-'))
        {
            branch = null;
        }

        return new(handler, link, remote, file)
        {
            Branch = branch
        };
    }

    static Dictionary<string, string> Query(string query)
    {
        var parameters = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = pair.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            parameters.TryAdd(
                Unescape(pair[..equals]),
                Unescape(pair[(equals + 1)..]));
        }

        return parameters;
    }

    static string Unescape(string value) =>
        Uri.UnescapeDataString(value.Replace('+', ' '));

    /// <summary>
    /// The repository's page, the same for every url of it, as <see cref="RemoteSite.Canonical"/>
    /// has it.
    /// </summary>
    internal static string? Canonical(string remote) =>
        RemoteSite.Canonical(remote);

    /// <summary>
    /// The clone of the repository among those up to two levels into
    /// <paramref name="codeFolder"/>, the file the link names in it when that is there, or null
    /// for none. A clone ahead of a worktree or submodule of it.
    /// </summary>
    public string? Find(string codeFolder)
    {
        if (Canonical(Remote) is not { } wanted)
        {
            return null;
        }

        var repo = CodeCommands.FindRepos(codeFolder, codeFolder)
            .Where(_ => RemoteSite.OfRepo(_) is { } site &&
                        Canonical(site.Url) == wanted)
            .OrderBy(_ => Directory.Exists(Path.Combine(_, ".git")) ? 0 : 1)
            .FirstOrDefault();
        if (repo == null)
        {
            return null;
        }

        return In(repo);
    }

    /// <summary>
    /// The file the link names in <paramref name="repo"/>, a clone of the repository, when that
    /// is there; otherwise the clone.
    /// </summary>
    public string In(string repo)
    {
        if (File == null)
        {
            return repo;
        }

        try
        {
            var path = Path.GetFullPath(Path.Combine(repo, File.Replace('/', Path.DirectorySeparatorChar)));

            // Never somewhere outside the repository, however the link names it.
            if (Locations.IsWithin(path, repo) &&
                Path.Exists(path))
            {
                return path;
            }
        }
        catch (Exception exception)
            when (
                exception is
                    ArgumentException or
                    NotSupportedException or
                    PathTooLongException)
        {
        }

        return repo;
    }

    /// <summary>
    /// The repository's name as its site shows it: owner/name, or project/name on Azure DevOps.
    /// </summary>
    public string Name
    {
        get
        {
            var url = RemoteSite.For(Remote)?.Url ?? Remote;
            var parts = url.Split('/', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length >= 2)
            {
                var name = Uri.UnescapeDataString(parts[^1]);
                var owner = Uri.UnescapeDataString(parts[^2]);
                if (owner == "_git" && parts.Length >= 3)
                {
                    owner = Uri.UnescapeDataString(parts[^3]);
                }

                return $"{owner}/{name}";
            }

            return url;
        }
    }
}
