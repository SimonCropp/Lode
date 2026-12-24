/// <summary>
/// What the npm registry says the newest version of a package is: its latest dist-tag, the
/// version <c>npm install</c> takes when asked for none. A prerelease is published under a tag
/// of its own, next or beta say, so isn't offered, as npm wouldn't offer it.
/// </summary>
static class NpmRegistry
{
    const string registry = "https://registry.npmjs.org/";

    // The clients whose registry answered with a package's document where it had not with its
    // dist-tags, a mirror that hasn't them to ask for say: asked for them no more, as each ask
    // would be a request for nothing. By client, so for as long as one update: the next asks
    // again, should it have been only a moment's refusal.
    static ConditionalWeakTable<HttpClient, object> withoutTags = new();

    /// <summary>
    /// A client asking for the abbreviated metadata npm install reads, much smaller than a
    /// package's whole document, where a document is asked for.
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
    /// one published to a registry of a company's own. Asked of its dist-tags alone, a few
    /// hundred bytes: its document, read for its dist-tags, lists every version there has been,
    /// megabytes of them for typescript or react even abbreviated, fetched for each package of
    /// an update. The document is asked for where the dist-tags aren't answered with.
    /// </summary>
    public static async Task<string?> LatestVersion(HttpClient client, string package, Cancel cancel = default)
    {
        var tagsAsked = !withoutTags.TryGetValue(client, out _);
        if (tagsAsked &&
            await LatestTag(client, package, cancel) is { } tagged)
        {
            return tagged;
        }

        using var response = await client.GetAsync(Url(package), cancel);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancel);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancel);
        var latest = Latest(document);

        // A package the registry hasn't got has neither, which says nothing of its dist-tags.
        if (tagsAsked &&
            latest != null)
        {
            withoutTags.TryAdd(client, registry);
        }

        return latest;
    }

    // The latest of the package's dist-tags, asked for on their own. Null where they aren't
    // answered with: no such package, or a registry that refuses, or says something else.
    static async Task<string?> LatestTag(HttpClient client, string package, Cancel cancel)
    {
        using var response = await client.GetAsync(TagsUrl(package), cancel);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(cancel);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancel);
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("latest", out var latest) &&
                latest.ValueKind == JsonValueKind.String)
            {
                return latest.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    /// <summary>
    /// A scoped package's slash is escaped, as npm sends it: @types%2fnode.
    /// </summary>
    internal static string Url(string package) =>
        registry + package.Replace("/", "%2f");

    /// <summary>
    /// Where the registry has a package's dist-tags alone, as npm dist-tag asks for them.
    /// </summary>
    internal static string TagsUrl(string package) =>
        $"{registry}-/package/{package.Replace("/", "%2f")}/dist-tags";

    internal static string? Latest(JsonDocument document)
    {
        // A registry, or what stands in front of one, can answer with something else, a list or
        // a string: asked for a property, that throws.
        if (document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("dist-tags", out var tags) &&
            tags.ValueKind == JsonValueKind.Object &&
            tags.TryGetProperty("latest", out var latest) &&
            latest.ValueKind == JsonValueKind.String)
        {
            return latest.GetString();
        }

        return null;
    }
}
