/// <summary>
/// The Tag and Version columns, of a folder listing repositories: each one's most recent tag,
/// and the version the nearest tag back that names one gives it.
/// </summary>
public class TagColumnTests
{
    // Home, wide enough for every column, with three repositories in it besides its own.
    static TestWindow Tagged([CallerMemberName] string member = "")
    {
        var window = TestWindow.Open(name: "Home", member: member);
        window.Browser.Size = new(1400, 628);
        Tag(window);
        return window;
    }

    // Three repositories more in the folder shown: what git says of each is by its name.
    internal static void Tag(TestWindow window)
    {
        foreach (var name in new[]
                 {
                     "alpha",
                     "beta",
                     "gamma"
                 })
        {
            window.Folder($"{name}/.git");

            // Making its .git changed its date.
            window.Folder(name);
        }

        window.Reader = (repo, _) =>
            Path.GetFileName(repo) switch
            {
                "alpha" => new("main", "0123456789abcdef", 0, 0, [])
                {
                    Tag = "v1.10.0",
                    Version = "1.10.0"
                },
                "beta" => new("main", "0123456789abcdef", 0, 0, [])
                {
                    Tag = "summer-release",
                    Version = "1.9.2"
                },
                "gamma" => new("main", "0123456789abcdef", 0, 0, [])
                {
                    Tag = "2.0.0",
                    Version = "2.0.0"
                },
                _ => new("main", "0123456789abcdef", 0, 0, [])
            };
        window.Run(Browser.Command.Refresh);
    }

    [Test]
    public async Task AFolderListingRepositoriesSaysEachOnesTagAndVersion()
    {
        using var window = Tagged();

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Tag | Version | Date Modified | Kind | Size");
        await Assert.That(window.Names).StartsWith("alpha, beta, docs, gamma, repo");
        await Assert.That(window.Cells("Tag")).StartsWith("v1.10.0 | summer-release |  | 2.0.0 |  | ");
        await Assert.That(window.Cells("Version")).StartsWith("1.10.0 | 1.9.2 |  | 2.0.0 |  | ");
    }

    // Neither has anything to say where none of them has a tag.
    [Test]
    public async Task WithNoRepositoryTaggedThereIsNeither()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Size = new(1400, 628);

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Kind | Size");
    }

    // With tags that name no version, there is a Tag column and no Version.
    [Test]
    public async Task WithTagsThatNameNoVersionThereIsNoVersionColumn()
    {
        using var window = TestWindow.Open(name: "Home");
        window.Browser.Size = new(1400, 628);
        window.State = window.State with
        {
            Tag = "summer-release"
        };

        window.Run(Browser.Command.Refresh);

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Tag | Date Modified | Kind | Size");
    }

    // The files and folders of a repository have no tag of their own.
    [Test]
    public async Task InARepositoryThereIsNeither()
    {
        using var window = Tagged();

        window.Click("alpha", clicks: 2);

        await Assert.That(window.Headers).DoesNotContain("Tag");
        await Assert.That(window.Headers).DoesNotContain("Version");
    }

    [Test]
    public async Task WhatTheSearchBoxFindsHasNeither()
    {
        using var window = Tagged();
        window.Run(Browser.Command.Search);

        window.Type("notes");

        await Assert.That(window.Headers).IsEqualTo("Name | Git | Folder | Date Modified | Kind | Size");
    }

    [Test]
    public async Task TheHeadersMenuHidesAndShowsThem()
    {
        using var window = Tagged();
        window.Head.MenuAnswers.Enqueue(2);
        window.Head.MenuAnswers.Enqueue(2);

        window.RightClick("Kind");
        await Assert.That(window.Head.Log).IsEquivalentTo(["menu: Git (ticked) | Tag (ticked) | Version (ticked) | Date Modified (ticked) | Age | Kind (ticked) | Size (ticked)"]);
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Version | Date Modified | Kind | Size");

        // Under the key the Windows head keeps for the same column.
        await Assert.That(window.Settings.HiddenColumns).IsEquivalentTo(["Tag"]);

        window.RightClick("Kind");
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Tag | Version | Date Modified | Kind | Size");
    }

    // By their numbers as numbers, 1.10 after 1.9, with those that have none first.
    [Test]
    public async Task AFolderIsSortedByVersion()
    {
        using var window = Tagged();

        window.Click("Version");

        await Assert.That(window.Browser.SortedBy).IsEqualTo(SortColumn.Version);
        await Assert.That(window.Names).IsEqualTo("docs, repo, beta, alpha, gamma, .hidden, build.sh, notes.txt, photo 2.png, photo 10.png");

        window.Click("Version");
        await Assert.That(window.Names).StartsWith("gamma, alpha, beta, ");
    }

    [Test]
    public async Task AFolderIsSortedByTag()
    {
        using var window = Tagged();

        window.Click("Tag");

        await Assert.That(window.Names).StartsWith("docs, repo, gamma, beta, alpha");
    }

    // Beside a git pane, say: they go after the kind and before the size.
    [Test]
    public async Task InANarrowWindowTheyGiveWayAfterTheKind()
    {
        using var window = Tagged();

        window.Browser.Size = new(1100, 628);
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Tag | Version | Date Modified | Size");

        window.Browser.Size = new(950, 628);
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Tag | Date Modified | Size");

        window.Browser.Size = new(800, 628);
        await Assert.That(window.Headers).IsEqualTo("Name | Git | Date Modified | Size");
    }

    [Test]
    public async Task AFolderOfRepositoriesWithTheirTagsAndVersions()
    {
        using var window = Tagged();
        window.Browser.Size = new(1240, 628);

        await Verify(window.Svg(), "svg");
    }
}
