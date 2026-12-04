/// <summary>
/// How much the folders of a cache take up, so Purge NuGet cache and Purge npm cache can say
/// how much they freed.
/// </summary>
static class CacheSize
{
    static EnumerationOptions options = new()
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    };

    /// <summary>
    /// The bytes the files in the folders take up. A folder that isn't there, or can't be read,
    /// counts as empty.
    /// </summary>
    public static long Of(IEnumerable<string> folders)
    {
        long total = 0;
        foreach (var folder in folders.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                if (Directory.Exists(folder))
                {
                    total += new DirectoryInfo(folder)
                        .EnumerateFiles("*", options)
                        .Sum(_ => _.Length);
                }
            }
            catch (Exception exception)
                when (
                    exception is
                        IOException or
                        UnauthorizedAccessException or
                        SecurityException)
            {
                // Unreadable, so not counted.
            }
        }

        return total;
    }

    /// <summary>
    /// The summary of a purge that went well: how much it freed, measured before and after, as
    /// what it cleared may have been in use and stayed.
    /// </summary>
    public static string Cleared(long before, long after)
    {
        var freed = before - after;
        if (freed <= 0)
        {
            return "Cleared";
        }

        return $"Cleared {Formatting.Size(freed)}";
    }
}
