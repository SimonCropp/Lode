/// <summary>
/// Purge npm cache: clears the packages npm has fetched on this machine, as
/// <c>npm cache clean --force</c> does. The next install fetches what it needs again.
/// </summary>
static class NpmCache
{
    /// <summary>
    /// Where npm keeps what it fetches, for Open npm cache and the Actions panel to name: as
    /// <c>npm config get cache</c> would say, without the wait for npm to start. The
    /// environment's npm_config_cache, then the user's .npmrc, then npm's own default.
    /// </summary>
    public static string Folder() =>
        Folder(
            Environment.GetEnvironmentVariable("npm_config_cache"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));

    /// <summary>
    /// Where the cache is, given the environment's npm_config_cache, the folder the user's .npmrc
    /// is in, and the one npm's own default is in. Given in tests.
    /// </summary>
    internal static string Folder(string? fromEnvironment, string userProfile, string localAppData)
    {
        if (fromEnvironment is {Length: > 0})
        {
            return fromEnvironment;
        }

        var npmrc = Path.Combine(userProfile, ".npmrc");
        try
        {
            if (File.Exists(npmrc) &&
                FromNpmrc(File.ReadAllLines(npmrc)) is { } fromNpmrc)
            {
                return fromNpmrc;
            }
        }
        catch (Exception exception)
            when (exception is IOException or UnauthorizedAccessException)
        {
        }

        return Path.Combine(localAppData, "npm-cache");
    }

    /// <summary>
    /// The folder a purge measures to say how much it freed. Tests replace it, so they measure a
    /// folder of their own.
    /// </summary>
    internal static Func<string> Measured = Folder;

    /// <summary>
    /// The cache line of an .npmrc, <c>cache=D:\npm-cache</c>, or null without one.
    /// </summary>
    internal static string? FromNpmrc(IEnumerable<string> lines)
    {
        string? cache = null;
        foreach (var line in lines)
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('#') ||
                trimmed.StartsWith(';'))
            {
                continue;
            }

            var equals = trimmed.IndexOf('=');
            if (equals < 0 ||
                trimmed[..equals].Trim() != "cache")
            {
                continue;
            }

            // The last one wins, as npm reads them.
            cache = Environment.ExpandEnvironmentVariables(trimmed[(equals + 1)..].Trim().Trim('"'));
        }

        if (string.IsNullOrEmpty(cache))
        {
            return null;
        }

        return cache;
    }

    /// <summary>
    /// Clears the cache, once no update is running, which would be installing from it.
    /// </summary>
    public static async Task<ActionLog.Outcome> Purge(IProgress<string>? progress = null)
    {
        var gate = NpmUpdate.Gate;
        if (!await gate.WaitAsync(0))
        {
            progress?.Report("Waiting for Update npm packages to finish");
            await gate.WaitAsync();
        }

        try
        {
            if (Npm.Find("npm") is not { } npm)
            {
                return new(false, "Failed", Npm.NotInstalled("npm"));
            }

            // In the temp folder, as the folder Lode was started in could hold an .npmrc that puts
            // the cache somewhere else.
            var startInfo = Npm.StartInfo(npm, Path.GetTempPath(), "cache", "clean", "--force");
            var folder = Measured();
            var (before, exitCode, output, after) = await Task.Run(() =>
            {
                var before = CacheSize.Of([folder]);
                var (exitCode, output) = Npm.Run(startInfo);
                return (before, exitCode, output, CacheSize.Of([folder]));
            });
            return Outcome(exitCode, output, before, after);
        }
        catch (Exception exception)
        {
            return new(false, "Failed", exception.Message);
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// What npm said, as the Actions panel shows it. It warns, cleaning, that --force turns its
    /// protections off, which is what was asked for, so that is left out. The summary says how
    /// much was freed.
    /// </summary>
    internal static ActionLog.Outcome Outcome(int exitCode, string output, long before, long after)
    {
        var said = string.Join(
            '\n',
            output
                .Split('\n')
                .Select(_ => _.TrimEnd('\r'))
                .Where(_ => !_.Contains("Recommended protections disabled", StringComparison.Ordinal)));
        if (exitCode == 0)
        {
            return new(true, CacheSize.Cleared(before, after), said.Trim());
        }

        return new(false, "Failed", said.Trim());
    }
}
