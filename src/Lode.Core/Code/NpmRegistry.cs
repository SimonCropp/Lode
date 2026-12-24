/// <summary>
/// What the npm registry says the newest version of a package is: its latest dist-tag, the
/// version <c>npm install</c> takes when asked for none. A prerelease is published under a tag
/// of its own, next or beta say, so isn't offered, as npm wouldn't offer it.
/// </summary>
static class NpmRegistry
{
    const string registry = "https://registry.npmjs.org/";

    /// <summary>
    /// A client asking for the abbreviated metadata npm install reads, much smaller than a
    /// package's whole document.
    /// </summary>
    public static HttpClient Client()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All
        };
        var client = new HttpClient(handler);
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.npm.install-v1+json");
        return client;
    }

    /// <summary>
    /// The package's latest version, or null where the registry has no such package, as for
    /// one published to a registry of a company's own.
    /// </summary>
    public static async Task<string?> LatestVersion(HttpClient client, string package, Cancel cancel = default)
    {
        using var response = await client.GetAsync(Url(package), cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancel);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancel);
        return Latest(document);
    }

    /// <summary>
    /// A scoped package's slash is escaped, as npm sends it: @types%2fnode.
    /// </summary>
    internal static string Url(string package) =>
        registry + package.Replace("/", "%2f");

    internal static string? Latest(JsonDocument document)
    {
        if (document.RootElement.TryGetProperty("dist-tags", out var tags) &&
            tags.ValueKind == JsonValueKind.Object &&
            tags.TryGetProperty("latest", out var latest) &&
            latest.ValueKind == JsonValueKind.String)
        {
            return latest.GetString();
        }

        return null;
    }
}
