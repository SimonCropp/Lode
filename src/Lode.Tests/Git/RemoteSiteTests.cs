public class RemoteSiteTests
{
    // The repository's page, from origin's url however it is written: https, ssh, or git's
    // user@host:path, with or without .git. Azure DevOps under both its names.
    [Test]
    public async Task For()
    {
        static string? Site(string remote)
        {
            if (RemoteSite.For(remote) is not { } site)
            {
                return null;
            }

            return $"{site.Name} {site.Url}";
        }

        await Assert.That(Site("https://github.com/octo/repo.git")).IsEqualTo("GitHub https://github.com/octo/repo");
        await Assert.That(Site("https://github.com/octo/repo")).IsEqualTo("GitHub https://github.com/octo/repo");
        await Assert.That(Site("git@github.com:octo/repo.git")).IsEqualTo("GitHub https://github.com/octo/repo");
        await Assert.That(Site("ssh://git@github.com/octo/repo.git")).IsEqualTo("GitHub https://github.com/octo/repo");
        await Assert.That(Site("https://GitHub.com/octo/repo/")).IsEqualTo("GitHub https://github.com/octo/repo");
        await Assert.That(Site("https://gitlab.com/group/sub/repo.git")).IsEqualTo("GitLab https://gitlab.com/group/sub/repo");
        await Assert.That(Site("git@bitbucket.org:team/repo.git")).IsEqualTo("Bitbucket https://bitbucket.org/team/repo");
        await Assert.That(Site("https://dev.azure.com/org/Project/_git/repo")).IsEqualTo("Azure DevOps https://dev.azure.com/org/Project/_git/repo");
        await Assert.That(Site("https://org@dev.azure.com/org/Project/_git/repo")).IsEqualTo("Azure DevOps https://dev.azure.com/org/Project/_git/repo");
        await Assert.That(Site("git@ssh.dev.azure.com:v3/org/Project/repo")).IsEqualTo("Azure DevOps https://dev.azure.com/org/Project/_git/repo");
        await Assert.That(Site("org@vs-ssh.visualstudio.com:v3/org/Project/repo")).IsEqualTo("Azure DevOps https://dev.azure.com/org/Project/_git/repo");
        await Assert.That(Site("https://org.visualstudio.com/DefaultCollection/Project/_git/repo")).IsEqualTo("Azure DevOps https://org.visualstudio.com/DefaultCollection/Project/_git/repo");
    }

    // A remote ending in a slash after its .git is the repository still, without the .git: it
    // was kept, so every page made of it wasn't found. And Azure DevOps' is its address up to
    // the repository's name after _git, whatever page of it a link names, a pull request say,
    // with the project left out where the repository has its name, as Azure DevOps leaves it.
    // One with no _git in it, the older ssh address say, is none, rather than a page not there.
    [Test]
    [Arguments("https://github.com/octo/repo.git/", "GitHub https://github.com/octo/repo")]
    [Arguments("git@github.com:octo/repo.git/", "GitHub https://github.com/octo/repo")]
    [Arguments("https://gitlab.com/group/sub/repo.git/", "GitLab https://gitlab.com/group/sub/repo")]
    [Arguments("https://dev.azure.com/org/Project/_git/repo/pullrequest/12", "Azure DevOps https://dev.azure.com/org/Project/_git/repo")]
    [Arguments("https://dev.azure.com/org/_git/Repo", "Azure DevOps https://dev.azure.com/org/_git/Repo")]
    [Arguments("https://org.visualstudio.com/_git/Repo", "Azure DevOps https://org.visualstudio.com/_git/Repo")]
    [Arguments("https://org.visualstudio.com/Project/_git/repo/commit/abc", "Azure DevOps https://org.visualstudio.com/Project/_git/repo")]
    [Arguments("ssh://org@vs-ssh.visualstudio.com:22/DefaultCollection/Project/_ssh/repo", null)]
    [Arguments("https://dev.azure.com/org/Project/_git", null)]
    public async Task ARemoteIsItsRepositoryWhateverFollowsIt(string remote, string? site)
    {
        string? found = null;
        if (RemoteSite.For(remote) is { } read)
        {
            found = $"{read.Name} {read.Url}";
        }

        await Assert.That(found).IsEqualTo(site);
    }

    // A host has no slash in it: in git's own user@host:path, a slash before the colon makes
    // the whole a path. Everything before the colon was taken as the host, so a repository
    // link naming evil.example/x.visualstudio.com:Project/_git/Repo read as Azure DevOps',
    // and was cloned from https://evil.example/x.visualstudio.com/Project/_git/Repo.
    [Test]
    [Arguments("evil.example/x.visualstudio.com:Project/_git/Repo")]
    [Arguments("git@evil.example/x.visualstudio.com:Project/_git/Repo")]
    [Arguments(@"evil.example\x.visualstudio.com:Project/_git/Repo")]
    [Arguments("evil.example?x.visualstudio.com:Project/_git/Repo")]
    [Arguments("evil.example#x.visualstudio.com:Project/_git/Repo")]
    [Arguments("evil.example x.visualstudio.com:Project/_git/Repo")]
    public async Task AHostHasNoSlashInIt(string remote) =>
        await Assert.That(RemoteSite.For(remote)).IsNull();

    // A commit's page, where each site has them.
    [Test]
    public async Task CommitUrl()
    {
        await Assert.That(RemoteSite.For("https://github.com/octo/repo.git")!.CommitUrl("abc")).IsEqualTo("https://github.com/octo/repo/commit/abc");
        await Assert.That(RemoteSite.For("https://gitlab.com/group/repo.git")!.CommitUrl("abc")).IsEqualTo("https://gitlab.com/group/repo/-/commit/abc");
        await Assert.That(RemoteSite.For("git@bitbucket.org:team/repo.git")!.CommitUrl("abc")).IsEqualTo("https://bitbucket.org/team/repo/commits/abc");
        await Assert.That(RemoteSite.For("https://dev.azure.com/org/Project/_git/repo")!.CommitUrl("abc")).IsEqualTo("https://dev.azure.com/org/Project/_git/repo/commit/abc");
    }

    // A branch's page and a tag's, where each site has them, a name's slashes kept and anything
    // else a url can't hold escaped.
    [Test]
    public async Task BranchAndTagUrls()
    {
        var github = RemoteSite.For("https://github.com/octo/repo.git")!;
        var gitlab = RemoteSite.For("https://gitlab.com/group/repo.git")!;
        var bitbucket = RemoteSite.For("git@bitbucket.org:team/repo.git")!;
        var azure = RemoteSite.For("https://dev.azure.com/org/Project/_git/repo")!;

        await Assert.That(github.BranchUrl("feature/a#1")).IsEqualTo("https://github.com/octo/repo/tree/feature/a%231");
        await Assert.That(gitlab.BranchUrl("feature/a")).IsEqualTo("https://gitlab.com/group/repo/-/tree/feature/a");
        await Assert.That(bitbucket.BranchUrl("feature/a")).IsEqualTo("https://bitbucket.org/team/repo/src/feature/a");
        await Assert.That(azure.BranchUrl("feature/a")).IsEqualTo("https://dev.azure.com/org/Project/_git/repo?version=GBfeature%2Fa");

        await Assert.That(github.TagUrl("0.37.0")).IsEqualTo("https://github.com/octo/repo/releases/tag/0.37.0");
        await Assert.That(gitlab.TagUrl("0.37.0")).IsEqualTo("https://gitlab.com/group/repo/-/tags/0.37.0");
        await Assert.That(bitbucket.TagUrl("0.37.0")).IsEqualTo("https://bitbucket.org/team/repo/src/0.37.0");
        await Assert.That(azure.TagUrl("0.37.0")).IsEqualTo("https://dev.azure.com/org/Project/_git/repo?version=GT0.37.0");
    }

    // The page that creates a pull request from a branch, where each site has it, from origin
    // however it is written: GitHub's compare, the name's slashes kept as for its page, GitLab's
    // new merge request, Bitbucket's and Azure DevOps' new pull request, each with the branch as
    // a value, so its slashes escaped too, as is anything else a url can't hold.
    [Test]
    public async Task PullRequestUrl()
    {
        static string Url(string remote, string branch) =>
            RemoteSite.For(remote)!.PullRequestUrl(branch);

        await Assert.That(Url("https://github.com/octo/repo.git", "feature/a")).IsEqualTo("https://github.com/octo/repo/compare/feature/a?expand=1");
        await Assert.That(Url("git@github.com:octo/repo.git", "fix #1&2")).IsEqualTo("https://github.com/octo/repo/compare/fix%20%231%262?expand=1");
        await Assert.That(Url("https://gitlab.com/group/sub/repo.git", "feature/a")).IsEqualTo("https://gitlab.com/group/sub/repo/-/merge_requests/new?merge_request%5Bsource_branch%5D=feature%2Fa");
        await Assert.That(Url("ssh://git@gitlab.com/group/repo.git", "fix #1&2")).IsEqualTo("https://gitlab.com/group/repo/-/merge_requests/new?merge_request%5Bsource_branch%5D=fix%20%231%262");
        await Assert.That(Url("https://bitbucket.org/team/repo.git", "feature/a")).IsEqualTo("https://bitbucket.org/team/repo/pull-requests/new?source=feature%2Fa&t=1");
        await Assert.That(Url("git@bitbucket.org:team/repo.git", "fix #1&2")).IsEqualTo("https://bitbucket.org/team/repo/pull-requests/new?source=fix%20%231%262&t=1");
        await Assert.That(Url("https://dev.azure.com/org/Project/_git/repo", "feature/a")).IsEqualTo("https://dev.azure.com/org/Project/_git/repo/pullrequestcreate?sourceRef=feature%2Fa");
        await Assert.That(Url("git@ssh.dev.azure.com:v3/org/Project/repo", "fix #1&2")).IsEqualTo("https://dev.azure.com/org/Project/_git/repo/pullrequestcreate?sourceRef=fix%20%231%262");
        await Assert.That(Url("https://org.visualstudio.com/DefaultCollection/Project/_git/repo", "main")).IsEqualTo("https://org.visualstudio.com/DefaultCollection/Project/_git/repo/pullrequestcreate?sourceRef=main");
    }

    // The issues and pull requests a subject names, each once, with its page: #167 an issue on
    // each site, GitHub's page taking a pull request's too, and on Azure DevOps a work item in the
    // project; a Bitbucket merge's pull request #167 its pull request; !167 GitLab's merge request
    // and Azure DevOps' pull request, as is its merges' Merged PR 167, and nothing elsewhere. Not
    // inside a word, an entity, nor a number that is none.
    [Test]
    public async Task References()
    {
        static string Found(string remote, string subject) =>
            string.Join(", ", RemoteSite.For(remote)!.References(subject).Select(_ => $"{_.Text} {_.Url}"));

        const string github = "https://github.com/octo/repo.git";
        await Assert.That(Found(github, "Read t=\"d\" cells as ISO 8601 dates (#167)")).IsEqualTo("#167 https://github.com/octo/repo/issues/167");
        await Assert.That(Found(github, "Merge pull request #12 from octo/fix, fixes #3 and #12")).IsEqualTo("#12 https://github.com/octo/repo/issues/12, #3 https://github.com/octo/repo/issues/3");
        await Assert.That(Found(github, "#4: start of the line")).IsEqualTo("#4 https://github.com/octo/repo/issues/4");
        await Assert.That(Found(github, "Use C#10, page#2, &#167;, #0, #12abc, !5 and Merged PR 6")).IsEqualTo("");
        await Assert.That(Found(github, "No reference")).IsEqualTo("");

        await Assert.That(Found("https://gitlab.com/group/sub/repo.git", "Fix #7 (!8)")).IsEqualTo("#7 https://gitlab.com/group/sub/repo/-/issues/7, !8 https://gitlab.com/group/sub/repo/-/merge_requests/8");

        const string bitbucket = "git@bitbucket.org:team/repo.git";
        await Assert.That(Found(bitbucket, "Merged in feature/a (pull request #9)")).IsEqualTo("#9 https://bitbucket.org/team/repo/pull-requests/9");
        await Assert.That(Found(bitbucket, "Fix #10, !11")).IsEqualTo("#10 https://bitbucket.org/team/repo/issues/10");

        await Assert.That(Found("https://dev.azure.com/org/Project/_git/repo", "Merged PR 13: Fix #14, see !13")).IsEqualTo("PR 13 https://dev.azure.com/org/Project/_git/repo/pullrequest/13, #14 https://dev.azure.com/org/Project/_workitems/edit/14");
        await Assert.That(Found("https://org.visualstudio.com/DefaultCollection/Project/_git/repo", "Fix #15")).IsEqualTo("#15 https://org.visualstudio.com/DefaultCollection/Project/_workitems/edit/15");
    }

    // GitLab's are merge requests, everywhere else's pull requests, as each site calls them.
    [Test]
    public async Task PullRequestName()
    {
        await Assert.That(RemoteSite.For("https://github.com/octo/repo.git")!.PullRequestName).IsEqualTo("pull request");
        await Assert.That(RemoteSite.For("https://gitlab.com/group/repo.git")!.PullRequestName).IsEqualTo("merge request");
        await Assert.That(RemoteSite.For("git@bitbucket.org:team/repo.git")!.PullRequestName).IsEqualTo("pull request");
        await Assert.That(RemoteSite.For("https://dev.azure.com/org/Project/_git/repo")!.PullRequestName).IsEqualTo("pull request");
    }

    // A GitHub Enterprise server chosen in Options is GitHub, from origin however it is written,
    // a page of the repository's pasted from the browser too, with each page where github.com
    // has it: a commit's, a branch's, a tag's, and the compare that creates a pull request. Not
    // chosen, the server is no site Lode knows.
    [Test]
    public Task GitHubEnterprise()
    {
        IReadOnlySet<string> enterprise = new HashSet<string>(["github.contoso.com"]);
        string[] remotes =
        [
            "https://github.contoso.com/octo/repo.git",
            "https://GitHub.Contoso.com/octo/repo/",
            "git@github.contoso.com:octo/repo.git",
            "ssh://git@github.contoso.com:2222/octo/repo.git",
            "https://github.contoso.com/octo/repo/tree/main/src",
            "https://github.com/octo/repo.git",
            "https://github.contoso.com/octo"
        ];
        var site = RemoteSite.For("git@github.contoso.com:octo/repo.git", enterprise)!;

        return Verify(
                new
                {
                    chosen = remotes.ToDictionary(_ => _, _ => Site(_, enterprise)),
                    notChosen = Site("https://github.contoso.com/octo/repo.git", new HashSet<string>()),
                    commit = site.CommitUrl("abc"),
                    branch = site.BranchUrl("feature/a#1"),
                    tag = site.TagUrl("0.37.0"),
                    pullRequest = site.PullRequestUrl("feature/a"),
                    site.PullRequestName
                })
            .Snapshot(
                """
                {
                  chosen: {
                    git@github.contoso.com:octo/repo.git: GitHub https://github.contoso.com/octo/repo,
                    https://github.com/octo/repo.git: GitHub https://github.com/octo/repo,
                    https://github.contoso.com/octo: (none),
                    https://github.contoso.com/octo/repo.git: GitHub https://github.contoso.com/octo/repo,
                    https://GitHub.Contoso.com/octo/repo/: GitHub https://github.contoso.com/octo/repo,
                    https://github.contoso.com/octo/repo/tree/main/src: GitHub https://github.contoso.com/octo/repo,
                    ssh://git@github.contoso.com:2222/octo/repo.git: GitHub https://github.contoso.com/octo/repo
                  },
                  notChosen: (none),
                  commit: https://github.contoso.com/octo/repo/commit/abc,
                  branch: https://github.contoso.com/octo/repo/tree/feature/a%231,
                  tag: https://github.contoso.com/octo/repo/releases/tag/0.37.0,
                  pullRequest: https://github.contoso.com/octo/repo/compare/feature/a?expand=1,
                  PullRequestName: pull request
                }
                """);

        static string Site(string remote, IReadOnlySet<string> enterprise)
        {
            if (RemoteSite.For(remote, enterprise) is not { } site)
            {
                return "(none)";
            }

            return $"{site.Name} {site.Url}";
        }
    }

    // A server as typed in Options: its host, or a url of it, a repository's page say, in any
    // case. github.com needs no adding, and what names no host is left out.
    [Test]
    public async Task EnterpriseHosts() =>
        await Assert.That(RemoteSite.EnterpriseHosts(["GitHub.Contoso.com", "https://github.contoso.com/", "https://git.fabrikam.com/octo/repo", "github.com", "https://", "not a host!"]))
            .IsEquivalentTo(["github.contoso.com", "git.fabrikam.com"], CollectionOrdering.Matching);

    // Origins on no site Lode knows, or none at all, a folder say, have no page.
    [Test]
    public async Task NoSite()
    {
        await Assert.That(RemoteSite.For(@"C:\Code\origins\Repo.git")).IsNull();
        await Assert.That(RemoteSite.For("/srv/git/repo.git")).IsNull();
        await Assert.That(RemoteSite.For("https://git.example.com/repo.git")).IsNull();
        await Assert.That(RemoteSite.For("https://github.com/octo")).IsNull();
        await Assert.That(RemoteSite.For("")).IsNull();
    }

    // Origin's url, from the config's own section for it, not another remote's.
    [Test]
    public async Task OriginUrl()
    {
        string[] config =
        [
            "[core]",
            "\tbare = false",
            "[remote \"upstream\"]",
            "\turl = https://github.com/other/repo.git",
            "[remote \"origin\"]",
            "\tfetch = +refs/heads/*:refs/remotes/origin/*",
            "\turl = git@github.com:octo/repo.git",
            "[branch \"main\"]",
            "\tremote = origin"
        ];

        await Assert.That(RemoteSite.OriginUrl(config)).IsEqualTo("git@github.com:octo/repo.git");
        await Assert.That(RemoteSite.OriginUrl(["[core]", "\tbare = false"])).IsNull();
        await Assert.That(RemoteSite.RemoteUrl(config, "upstream")).IsEqualTo("https://github.com/other/repo.git");
        await Assert.That(RemoteSite.RemoteUrl(config, "elsewhere")).IsNull();
    }
}
