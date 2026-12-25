// Clone a repository: one of those GitHub or Azure DevOps lists for the account git signs in
// with, or one typed, as a url or a GitHub repository's owner/name. It goes in a folder named
// for it in the code folder, runs in the Actions panel, and opens in a tab. The listing and the
// clone are the core's, as they are the Windows head's.

sealed partial class Browser
{
    sealed record CloneFrom(string Remote, string Name);

    /// <summary>
    /// Lists GitHub's repositories, and Azure DevOps' once those are asked for. Tests answer
    /// for the sites.
    /// </summary>
    public Func<bool, Cancel, Task<HostedListing>>? Hosted { get; set; }

    void CloneRepository()
    {
        var parent = settings.CodeDirectory ?? Tab.Folder;
        var github = new List<PickRow>();
        var azure = new List<PickRow>();
        var problems = new List<string>();
        var askedAzure = false;
        Picker? opened = null;
        opened = new()
        {
            Title = "Clone a Repository",
            Placeholder = "Filter, or type a url or owner/name",
            Message = "Finding the repositories on GitHub…",
            Accept = "Clone",
            Typed = TypedClone,
            Picked = row =>
            {
                if (row.Value is CloneFrom from)
                {
                    CloneInto(parent, from);
                }
            },
            Buttons =
            [
                new("List Azure DevOps", ListAzure)
            ]
        };
        Pick(opened);
        List(false);

        void ListAzure()
        {
            if (askedAzure ||
                opened == null)
            {
                return;
            }

            askedAzure = true;
            opened.Message = "Finding the repositories on Azure DevOps…";
            List(true);
        }

        // Off the main thread: a site is asked over the network, and git for its credential.
        void List(bool fromAzure) =>
            Read(
                () =>
                {
                    var cloned = HostedRepos.Cloned(settings.CodeDirectory);
                    var listing = ListHosted(fromAzure, cloned);
                    return (Listing: listing, Cloned: cloned);
                },
                read =>
                {
                    var rows = HostedRows(read.Listing.Repos.Where(_ => !HostedRepos.IsCloned(_, read.Cloned)).ToList());
                    if (fromAzure)
                    {
                        azure = rows;
                    }
                    else
                    {
                        github = rows;
                    }

                    problems.AddRange(read.Listing.Problems);
                    var message = string.Join('\n', problems);
                    if (message.Length == 0 &&
                        github.Count + azure.Count == 0)
                    {
                        message = "No repositories to clone that aren’t in the code folder already. A url or owner/name can be typed.";
                    }

                    if (opened != null)
                    {
                        Fill(opened, [.. github, .. azure], message.Length == 0 ? null : message);
                    }
                });
    }

    HostedListing ListHosted(bool fromAzure, HashSet<string> cloned)
    {
        try
        {
            if (Hosted != null)
            {
                return Hosted(fromAzure, Cancel.None).GetAwaiter().GetResult();
            }

            if (!fromAzure)
            {
                return HostedRepos.ListGitHub(RemoteSite.EnterpriseHosts(settings.GitHubEnterpriseHosts), Cancel.None).GetAwaiter().GetResult();
            }

            var organizations = settings.AzureDevOpsOrganizations
                .Concat(HostedRepos.OrganizationsCloned(cloned))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            return HostedRepos.ListAzureDevOps(organizations, Cancel.None).GetAwaiter().GetResult();
        }
        catch (Exception exception)
            when (exception is HttpRequestException or IOException or InvalidOperationException or OperationCanceledException)
        {
            return HostedListing.Failed(exception.Message);
        }
    }

    // Under their headings: Your repositories first, then each owner or project, as the
    // Windows head lists them.
    static List<PickRow> HostedRows(IReadOnlyList<HostedRepo> repos)
    {
        var rows = new List<PickRow>();
        var groups = repos
            .GroupBy(_ => _.Group)
            .OrderBy(_ => !_.Key.EndsWith(HostedRepos.YourRepositories, StringComparison.Ordinal))
            .ThenBy(_ => _.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            rows.Add(
                new(group.Key)
                {
                    Heading = true
                });
            foreach (var repo in group.OrderBy(_ => _.Name, StringComparer.OrdinalIgnoreCase))
            {
                rows.Add(
                    new(repo.Name)
                    {
                        Symbol = repo.Private ? "lock" : "book.closed",
                        Note = repo.Fork ? "fork" : "",
                        Detail = repo.Site,
                        Value = new CloneFrom(repo.CloneUrl, repo.Name)
                    });
            }
        }

        return rows;
    }

    // What is typed is an address where it has a slash or a colon and no space: a word of a
    // name being filtered for has neither.
    static PickRow? TypedClone(string typed)
    {
        if (typed.Contains(' ') ||
            !(typed.Contains('/') || typed.Contains(':')) ||
            GitClone.FromUrl(typed) is not var (remote, name))
        {
            return null;
        }

        return new($"Clone {remote}")
        {
            Symbol = "arrow.down.circle",
            Value = new CloneFrom(remote, name)
        };
    }

    // The folder is asked for, offered in the code folder and named for the repository, as
    // GitHub Desktop names one.
    void CloneInto(string parent, CloneFrom from)
    {
        var answer = head.Prompt(
            $"Clone {from.Name}",
            "The folder it is cloned into, which is made.",
            GitClone.Destination(parent, from.Name),
            "Clone");
        if (answer?.Trim() is not {Length: > 0} typed)
        {
            return;
        }

        var destination = Expanded(typed, home, Tab.Folder);
        if (Path.Exists(destination))
        {
            Tell("There is something at that path already", destination);
            return;
        }

        if (GitClone.Cloning().Contains(destination))
        {
            Tell("That folder is being cloned into already", destination);
            return;
        }

        // Its submodules too. One that can't be fetched fails the entry, saying so, but the
        // clone stays, and opens all the same, as one cancelled once it is cloned does.
        var cloned = false;
        Act(
            GitClone.ActionTitle,
            [destination],
            async (progress, cancel) =>
            {
                var result = await Task.Run(() => GitClone.Clone(from.Remote, destination, null, progress.Report, cancel), cancel);
                if (result.Succeeded)
                {
                    cloned = true;

                    // Cancel.None, not the token: the submodules watch the token themselves.
                    result = await Task.Run(() => GitClone.WithSubmodules(result, progress.Report, cancel), Cancel.None);
                }

                return CodeCommands.GitOutcome([result]);
            },
            entry =>
            {
                Finished(entry, null);
                if (cloned)
                {
                    Show(AddTab(destination));
                }
            });
    }
}
