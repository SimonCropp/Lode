using ModelContextProtocol;

/// <summary>
/// The Git column as an MCP tool, over a scratch code folder with a repository for each way one
/// can stand, each read as the assistant is given it: the JSON, with what has nothing to say left
/// out.
/// </summary>
public class RepositoryToolsTests
{
    static RepositoryTools Tools(string? codeFolder) =>
        new(
            new(
                () => new()
                {
                    CodeDirectory = codeFolder
                },
                TimeProvider.System));

    static string Git(string repo, params string[] arguments) =>
        CodeCommandsTests.Scratch.Git(repo, arguments);

    // As the assistant reads it, by its folder's name, and with no commit, which a test can't fix.
    static string Describe(CodeCommandsTests.Scratch code, RepositoryTools.RepositoryState state)
    {
        state = state with
        {
            Repository = code.Relative(state.Repository)
        };
        if (state.DetachedAt != null)
        {
            state = state with
            {
                DetachedAt = "{commit}"
            };
        }

        return JsonSerializer.Serialize(state, McpHost.ToolSerializerOptions);
    }

    // Each with something to say, in the order of their paths: a change not committed, a commit
    // to push, one to pull, a branch to publish, one whose remote branch is gone, a commit checked
    // out, and a fork upstream has moved on from. Those with nothing to say, a clone of the
    // repository pushed from, and the fork's upstream, are counted.
    [Test]
    public async Task ListsThoseWithSomethingToSay()
    {
        using var code = new CodeCommandsTests.Scratch();
        code.CreateRepo("Clean");
        await File.WriteAllTextAsync(Path.Combine(code.CreateRepo("Changed"), "new.txt"), "new");
        var ahead = code.CreateRepo("Ahead");
        await File.WriteAllTextAsync(Path.Combine(ahead, "tracked.txt"), "ahead");
        Git(ahead, "commit", "-am", "Ahead");
        var behind = code.CreateRepo("Behind");
        var elsewhere = code.Clone("Behind", "BehindElsewhere");
        await File.WriteAllTextAsync(Path.Combine(elsewhere, "tracked.txt"), "elsewhere");
        Git(elsewhere, "commit", "-am", "Elsewhere");
        Git(elsewhere, "push");
        Git(behind, "fetch");
        Git(code.CreateRepo("Unpublished"), "switch", "-c", "feature");
        var gone = code.CreateRepo("Gone");
        Git(gone, "switch", "-c", "merged");
        Git(gone, "push", "-u", "origin", "merged");
        Git(gone, "push", "origin", "--delete", "merged");
        Git(code.CreateRepo("Detached"), "switch", "--detach");
        var fork = code.CreateFork("Fork");
        code.CommitUpstream("Fork", "upstream.txt", "upstream");
        Git(fork, "fetch", "upstream");

        var listing = await Tools(code.Root).ListRepositories();

        await Assert.That(listing.Folder).IsEqualTo(code.Root);
        await Assert.That(listing.CleanLeftOut).IsEqualTo(3);
        await Assert.That(listing.Repositories.Select(_ => Describe(code, _))).IsEquivalentTo(
            [
                """{"repository":"Ahead","branch":"main","upstream":"origin/main","ahead":1}""",
                """{"repository":"Behind","branch":"main","upstream":"origin/main","behind":1}""",
                """{"repository":"Changed","branch":"main","upstream":"origin/main","changes":1}""",
                """{"repository":"Detached","branch":null,"detachedAt":"{commit}"}""",
                """{"repository":"Fork","branch":"main","upstream":"origin/main","forkBehind":1}""",
                """{"repository":"Gone","branch":"merged","upstream":"origin/merged","upstreamGone":true}""",
                """{"repository":"Unpublished","branch":"feature","unpublished":true}"""
            ],
            CollectionOrdering.Matching);
    }

    // A repository given as the folder is that one alone, and with includeClean it is listed
    // with nothing to say.
    [Test]
    public async Task IncludeCleanListsEveryOne()
    {
        using var code = new CodeCommandsTests.Scratch();
        var clean = code.CreateRepo("Clean");
        code.CreateRepo("Other");

        var listing = await Tools(null).ListRepositories(clean, includeClean: true);

        await Assert.That(listing.CleanLeftOut).IsEqualTo(0);
        await Assert.That(listing.Repositories.Select(_ => Describe(code, _))).IsEquivalentTo(
            ["""{"repository":"Clean","branch":"main","upstream":"origin/main"}"""]);
    }

    [Test]
    public async Task WithoutACodeFolderAFolderIsAskedFor()
    {
        var thrown = await Assert.That(() => Tools(null).ListRepositories()).Throws<McpException>();

        await Assert.That(thrown!.Message).StartsWith("No code folder is chosen in Lode's Options");
    }
}
