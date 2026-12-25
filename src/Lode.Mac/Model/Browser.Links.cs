// What macOS hands Lode to open, once it has an app to hand it to: a folder, from Finder or
// dropped on the Dock's icon; a file another app wants shown; and the links code sites give to
// hand a repository to a desktop app, which open the repository in a tab from the code folder,
// as on Windows. One not there is cloned there, once asked, or the link goes to the app it was
// for. The parsing and the search of the code folder are the core's.

sealed partial class Browser
{
    /// <summary>
    /// Clones a linked repository: git's own clone, unless a test has one that asks no site.
    /// </summary>
    public Func<string, string, string?, Action<string>?, Cancel, CodeCommands.RepoResult> LinkClone { get; set; } = GitClone.Clone;

    /// <summary>
    /// Opens what Lode was handed, by macOS or by a later launch: a folder in the tab that
    /// shows it, or a new one, a file as its folder with the file picked, and a repository's
    /// link as the clone of it in the code folder.
    /// </summary>
    public void Arrive(IReadOnlyList<string> handed)
    {
        if (handed.Count == 0)
        {
            return;
        }

        if (picker != null)
        {
            ClosePicker();
        }

        foreach (var each in handed)
        {
            if (LinkSchemes.IsLink(each))
            {
                OpenLink(each);
            }
            else
            {
                ShowPath(each);
            }
        }
    }

    // The tab already showing the folder comes to the front: another app showing a file in the
    // same folder again and again leaves the one tab.
    void ShowPath(string path)
    {
        string full;
        try
        {
            full = Path.GetFullPath(path);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException)
        {
            return;
        }

        string? select = null;
        var folder = Path.TrimEndingDirectorySeparator(full) is {Length: > 0} trimmed ? trimmed : full;
        if (!Directory.Exists(full))
        {
            if (!File.Exists(full) ||
                Path.GetDirectoryName(full) is not { } parent)
            {
                return;
            }

            folder = parent;
            select = full;
        }

        var showing = Tabs.FindIndex(_ => _.Found == null && Locations.Same(_.Folder, folder));
        if (showing < 0)
        {
            Show(AddTab(folder, select));
            return;
        }

        Show(showing);
        if (select == null)
        {
            return;
        }

        var tab = Tabs[showing];
        if (tab.IndexOf(select) >= 0)
        {
            Select(tab, select);
            return;
        }

        // Not among what the tab has read: made since, so read again and picked then.
        tab.SelectWhenRead = select;
        Load(tab);
    }

    void OpenLink(string text)
    {
        // A GitHub Enterprise server's links are as github.com's.
        RemoteSite.UseGitHubEnterprise(settings.GitHubEnterpriseHosts);
        if (RepositoryLink.Parse(text) is not { } link)
        {
            // Another of the app's links, GitHub Desktop's sign-in say: the app's to open,
            // without asking, as macOS would have handed it on.
            if (LinkHandler.Of(text) is { } handler &&
                !Forward(handler, text))
            {
                head.Ask("Lode can’t tell which repository this link is for", $"And {handler.App} isn’t there to hand it to.\n\n{text}", ["OK"], true);
            }

            return;
        }

        var codeFolder = settings.CodeDirectory;
        if (codeFolder == null ||
            !Directory.Exists(codeFolder))
        {
            NoCodeFolder(link, codeFolder);
            return;
        }

        // Off the main thread: every repository up to two levels in is asked its origin.
        lastOutcome = $"Looking for {link.Name}";
        Dirty = true;
        Read(
            () => link.Find(codeFolder),
            found =>
            {
                lastOutcome = "";
                Dirty = true;
                if (found != null)
                {
                    ShowPath(found);
                    return;
                }

                NotCloned(link, codeFolder);
            });
    }

    // The app the links were for, as it was when Lode took them over, or null where there was
    // none, or it has gone since.
    string? AppBefore(LinkHandler handler)
    {
        if (settings.LinksTaken.TryGetValue(handler.Scheme, out var before) &&
            before.Length > 0 &&
            Directory.Exists(before))
        {
            return before;
        }

        return null;
    }

    // Hands a link to the app it was for. False where there is none to hand it to.
    bool Forward(LinkHandler handler, string link)
    {
        if (AppBefore(handler) is not { } app)
        {
            return false;
        }

        head.OpenWith(app, [link]);
        return true;
    }

    void NoCodeFolder(RepositoryLink link, string? codeFolder)
    {
        var why = codeFolder == null
            ? $"No code folder is chosen, so Lode can’t look for {link.Name}. Choose one in Settings."
            : $"Lode can’t find the code folder, {FromHome(codeFolder)}, to look for {link.Name} in. Choose another in Settings.";
        if (AppBefore(link.Handler) == null)
        {
            Tell("Lode can’t open that link", why);
            return;
        }

        var answer = head.Ask(
            "Lode can’t open that link",
            why,
            [$"Open in {link.Handler.App}", "Cancel"],
            false);
        if (answer == 0)
        {
            Forward(link.Handler, link.Link);
        }
    }

    // Cloned into the code folder, or handed to the app the link was for, which can clone it
    // elsewhere.
    void NotCloned(RepositoryLink link, string codeFolder)
    {
        var destination = GitClone.Destination(codeFolder, link.Name);
        var buttons = new List<string>
        {
            "Clone"
        };
        var forwards = AppBefore(link.Handler) != null;
        if (forwards)
        {
            buttons.Add($"Open in {link.Handler.App}");
        }

        buttons.Add("Cancel");
        var answer = head.Ask(
            $"{link.Name} isn’t cloned in the code folder",
            $"Lode looked for it up to two levels into {FromHome(codeFolder)}. It can be cloned to {FromHome(destination)}, then opened.",
            buttons,
            false);
        if (answer == 0)
        {
            CloneLinked(link, destination);
            return;
        }

        if (forwards &&
            answer == 1)
        {
            Forward(link.Handler, link.Link);
        }
    }

    // In the Actions panel, as a clone asked for in Lode is, and on the branch the link was
    // for, a pull request's say. Without its submodules, which are asked about once it is
    // cloned: a link from a web page could name any repository, and so its submodules any url.
    void CloneLinked(RepositoryLink link, string destination)
    {
        var url = RemoteSite.For(link.Remote)?.Url ?? link.Remote;
        var cloned = false;
        List<string> submodules = [];
        Act(
            GitClone.ActionTitle,
            [destination],
            async (progress, cancel) =>
            {
                var result = await Task.Run(() => LinkClone(url, destination, link.Branch, progress.Report, cancel), cancel);
                if (result.Succeeded)
                {
                    cloned = true;
                    submodules = await Task.Run(() => GitClone.SubmoduleUrls(destination), Cancel.None);
                }

                return CodeCommands.GitOutcome([result]);
            },
            entry =>
            {
                Finished(entry, null);
                if (!cloned)
                {
                    return;
                }

                if (submodules.Count > 0 &&
                    FetchesSubmodules(link, destination, submodules))
                {
                    FetchSubmodules(link, destination);
                    return;
                }

                ShowPath(link.In(destination));
            });
    }

    bool FetchesSubmodules(RepositoryLink link, string destination, IReadOnlyList<string> urls)
    {
        var from = string.Join('\n', urls.Select(_ => $"  {_}"));
        var answer = head.Ask(
            $"Fetch the submodules of {link.Name}?",
            $"It is cloned, to {FromHome(destination)}. Its submodules come from:\n\n{from}\n\nA link from a web page can name any repository, so Lode asks before fetching them. Those they have in turn can’t be seen until they are fetched. Left out, their folders stay empty: git submodule update --init --recursive fetches them later.",
            ["Fetch Them", "Open Without Them"],
            false);
        return answer == 0;
    }

    // The clone opens however this goes: one that can't be fetched fails the entry, saying why.
    void FetchSubmodules(RepositoryLink link, string destination) =>
        Act(
            "Git submodule update",
            [destination],
            async (progress, cancel) =>
            {
                // Cancel.None, not the token: the fetch watches the token itself.
                var result = await Task.Run(() => GitClone.FetchSubmodules(destination, progress.Report, cancel), Cancel.None);
                return CodeCommands.GitOutcome([result]);
            },
            entry =>
            {
                Finished(entry, null);
                ShowPath(link.In(destination));
            });
}
