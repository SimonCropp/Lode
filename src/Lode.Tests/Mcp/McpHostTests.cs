using ModelContextProtocol.Client;

/// <summary>
/// <c>lode --mcp</c> run as an assistant runs it: Lode.exe started with its stdin and stdout
/// piped to the SDK's client, which keeps stdin open between calls, as an assistant does.
/// </summary>
public class McpHostTests
{
    // Git, started by a tool while the server's transport waited to read stdin, was held up
    // till that read came back, at the next message, which the client, waiting on the answer,
    // never sent: the call hung until the client gave up.
    [Test]
    public async Task AnswersWhileStdinStaysOpen()
    {
        using var code = new CodeCommandsTests.Scratch();
        var repo = await BranchCleanupTests.Repo(code);
        using var timeout = new CancelSource(TimeSpan.FromMinutes(1));
        var transport = new StdioClientTransport(
            new()
            {
                Name = "Lode",
                Command = Path.Combine(AppContext.BaseDirectory, "Lode.exe"),
                Arguments = ["--mcp"]
            });
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: timeout.Token);

        var tools = await client.ListToolsAsync(cancellationToken: timeout.Token);
        var listed = await client.CallToolAsync(
            "list_stale_branches",
            new Dictionary<string, object?>
            {
                ["folder"] = repo
            },
            cancellationToken: timeout.Token);

        await Assert.That(client.ServerInfo!.Name).IsEqualTo("Lode");
        await Assert.That(client.ServerInstructions!).StartsWith("Lode is the user's file manager");
        await Assert.That(tools.Select(_ => _.Name)).IsEquivalentTo(["list_repositories", "list_stale_branches", "delete_branches"]);
        await Assert.That(listed.IsError).IsNotEqualTo(true);
        var branches = listed.StructuredContent!.Value
            .GetProperty("repositories")[0]
            .GetProperty("branches")
            .EnumerateArray()
            .Select(_ => _.GetProperty("name").GetString()!);
        await Assert.That(branches).IsEquivalentTo(["merged", "squashed", "gone"]);
    }
}
