/// <summary>
/// Clone a repository: those a site lists, less the ones in the code folder already, or an
/// address typed, cloned by the git installed into the code folder, and opened in a tab. The
/// site is the test's own, so nothing leaves the machine.
/// </summary>
[NotInParallel(nameof(ActionLog))]
public class CloneRepositoryTests
{
    [Test]
    public async Task TheRepositoriesASiteListsAreShownUnderTheirOwners()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);

        window.Run(Browser.Command.Clone);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clone a Repository
                  [magnifyingglass]  Filter, or type a url or owner/name
                  Your repositories
                > [lock]  lode-tests/secret  fork  GitHub
                  [book.closed]  lode-tests/work  GitHub
                  acme
                  [book.closed]  acme/widgets  GitHub
                  List Azure DevOps  Cancel  Clone
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task AzureDevOpsIsListedOnAsking()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);
        window.Run(Browser.Command.Clone);

        window.Click("List Azure DevOps", last: true);

        await Assert.That(window.Picker()).Contains("  shop / Storefront\n  [lock]  Storefront/api  Azure DevOps\n");
    }

    [Test]
    public async Task WhatASiteCouldNotListIsSaidUnderTheRows()
    {
        using var window = TestWindow.Open();
        window.Browser.Hosted = (_, _) => Task.FromResult(HostedListing.Failed("GitHub: not signed in. Sign in with gh auth login, then try again."));

        window.Run(Browser.Command.Clone);

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clone a Repository
                  [magnifyingglass]  Filter, or type a url or owner/name
                  GitHub: not signed in. Sign in with gh auth login, then try again.
                  List Azure DevOps  Cancel  Clone
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task ARepositoryInTheCodeFolderAlreadyIsLeftOut()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.Under(window, "code", "work");
        await repo.OnGitHub();
        window.Settings.CodeDirectory = Path.Combine(window.Root, "code");
        Lists(window, repo, "https://github.com/lode-tests/work.git");

        window.Run(Browser.Command.Clone);

        await Assert.That(window.Picker()).DoesNotContain("lode-tests/work");
        await Assert.That(window.Picker()).Contains("lode-tests/secret");
    }

    [Test]
    public async Task AnAddressTypedIsOfferedFirst()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);
        window.Run(Browser.Command.Clone);

        window.Type("octo/lode");

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clone a Repository
                  [magnifyingglass]  octo/lode
                > [arrow.down.circle]  Clone https://github.com/octo/lode.git
                  List Azure DevOps  Cancel  Clone
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task AWordTypedIsAFilterAndNoAddress()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);
        window.Run(Browser.Command.Clone);

        window.Type("widgets");

        await Assert.That(window.Picker()).IsEqualTo(
            """
                  Clone a Repository
                  [magnifyingglass]  widgets
                  acme
                > [book.closed]  acme/widgets  GitHub
                  List Azure DevOps  Cancel  Clone
                """.Replace("\r\n", "\n"));
    }

    [Test]
    public async Task TheOnePickedIsClonedIntoTheCodeFolderAndOpenedInATab()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        var code = window.Folder("code");
        window.Settings.CodeDirectory = code;
        Lists(window, repo);
        var destination = Path.Combine(code, "work");
        window.Head.PromptAnswers.Enqueue(destination);
        var tabs = window.Browser.Tabs.Count;

        window.Run(Browser.Command.Clone);
        window.Type("work");
        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(window.Head.Log).IsEquivalentTo([$"prompt: Clone lode-tests/work [{destination}]"]);
        await Assert.That(await File.ReadAllTextAsync(Path.Combine(destination, "readme.md"))).IsEqualTo("As committed");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(tabs + 1);
        await Assert.That(window.Where).IsEqualTo("code/work");
        await Assert.That(ActionLog.Entries[0].Title).IsEqualTo("Git clone");
        await Assert.That(window.Status).IsEqualTo("Git clone done");
    }

    [Test]
    public async Task WithNoCodeFolderItIsOfferedInTheFolderShown()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);
        window.Click("Home");

        window.Run(Browser.Command.Clone);
        window.Type("secret");
        window.Key(KeyCodes.Return);

        await Assert.That(window.Head.Log).IsEquivalentTo([$"prompt: Clone lode-tests/secret [{Path.Combine(window.Root, "secret")}]"]);
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task AFolderThatIsThereAlreadyIsRefused()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);
        window.Head.PromptAnswers.Enqueue(Path.Combine(window.Root, "docs"));

        window.Run(Browser.Command.Clone);
        window.Key(KeyCodes.Return);

        await Assert.That(window.Head.Log[^1]).IsEqualTo("ask: There is something at that path already");
        await Assert.That(ActionLog.Entries.Count).IsEqualTo(0);
    }

    [Test]
    public async Task ACloneThatFailsSaysWhyOnItsLineAndOpensNoTab()
    {
        using var window = TestWindow.Open();
        var repo = await TestRepo.In(window);
        Lists(window, repo);
        var destination = Path.Combine(window.Root, "nowhere");
        window.Head.PromptAnswers.Enqueue(destination);
        var tabs = window.Browser.Tabs.Count;

        window.Run(Browser.Command.Clone);
        window.Type("secret");
        window.Key(KeyCodes.Return);
        await window.GitDone();

        await Assert.That(window.Status).IsEqualTo("Git clone failed");
        await Assert.That(window.Browser.Tabs.Count).IsEqualTo(tabs);
        await Assert.That(Directory.Exists(destination)).IsFalse();
    }

    [Test]
    public async Task TheRepositoriesOverTheWindow()
    {
        using var window = TestWindow.Open(name: "Home", under: Path.GetTempPath());
        Lists(window, null, "https://github.com/lode-tests/work.git");

        window.Run(Browser.Command.Clone);
        window.Click("List Azure DevOps", last: true);

        await Verify(window.Svg(), "svg");
    }

    // What the sites are taken to list: one that can be cloned, the test's own origin, among
    // others that are nowhere.
    internal static void Lists(TestWindow window, TestRepo? repo, string? address = null) =>
        window.Browser.Hosted = (azure, _) =>
        {
            if (azure)
            {
                return Task.FromResult(
                    new HostedListing(
                        [
                            new("Azure DevOps", "shop / Storefront", "Storefront/api", Path.Combine(window.Root, "missing", "api.git"), "https://dev.azure.com/shop/Storefront/_git/api", false, true)
                        ],
                        []));
            }

            return Task.FromResult(
                new HostedListing(
                    [
                        new("GitHub", "acme", "acme/widgets", Path.Combine(window.Root, "missing", "widgets.git"), "https://github.com/acme/widgets", false, false),
                        new("GitHub", HostedRepos.YourRepositories, "lode-tests/work", address ?? repo?.Origin ?? "", "https://github.com/lode-tests/work", false, false),
                        new("GitHub", HostedRepos.YourRepositories, "lode-tests/secret", Path.Combine(window.Root, "missing", "secret.git"), "https://github.com/lode-tests/secret", true, true)
                    ],
                    []));
        };
}
