/// <summary>
/// How Preview NuGet updates words an update, whichever head lists it: the
/// <see href="https://learn.microsoft.com/nuget/consume-packages/minimum-package-publish-age">minimum publish ages</see>
/// offered, the one an update is held to, what it moves to and when that was published.
/// </summary>
static class NugetPreview
{
    /// <summary>
    /// The minimum publish ages offered, in whole hours, as nuget.config's minPublishAgeHours has
    /// them. One the settings have of another length is offered too.
    /// </summary>
    public static IReadOnlyList<int> MinPublishAgeChoices { get; } = [0, 24, 48, 72, 168, 336, 720];

    /// <summary>
    /// The minimum publish ages to offer where <paramref name="hours"/> is the one picked: those
    /// always offered, and it among them where it isn't one, from a settings file edited by hand say.
    /// </summary>
    public static List<int> MinPublishAges(int hours)
    {
        List<int> ages = [.. MinPublishAgeChoices];
        if (!ages.Contains(hours))
        {
            ages.Add(hours);
            ages.Sort();
        }

        return ages;
    }

    /// <summary>
    /// A minimum publish age, in hours, as the drop-down offers it: None, 1 day, 7 days, or in
    /// hours where it isn't whole days.
    /// </summary>
    public static string AgeText(int hours)
    {
        if (hours == 0)
        {
            return "None";
        }

        if (hours % 24 == 0)
        {
            var days = hours / 24;
            if (days == 1)
            {
                return "1 day";
            }

            return $"{days} days";
        }

        if (hours == 1)
        {
            return "1 hour";
        }

        return $"{hours} hours";
    }

    /// <summary>
    /// The minimum publish age an update is held to, as its row shows it: nuget.config's, where it
    /// sets one for the source the version was found in or exempts the package, otherwise the one
    /// picked, of <paramref name="hours"/>.
    /// </summary>
    public static string HeldTo(PackageChange change, int hours)
    {
        if (change.MinPublishAge is not { } age)
        {
            return AgeText(hours);
        }

        if (age <= TimeSpan.Zero)
        {
            return "Exempt in nuget.config";
        }

        return $"{AgeText((int) age.TotalHours)} in nuget.config";
    }

    /// <summary>
    /// What an update moves to: the version, or for a migration, the package that replaces it
    /// and its version.
    /// </summary>
    public static string To(PackageChange change)
    {
        if (change.Kind == PackageChangeKind.Migration)
        {
            return $"{change.Alternative} {change.To}";
        }

        return change.To.ToString();
    }

    /// <summary>
    /// When the version an update moves to was published, as long ago as History says it: "3
    /// days ago". Unknown where the source doesn't say.
    /// </summary>
    public static string Published(PackageChange change, DateTimeOffset now)
    {
        if (change.Published is not { } published)
        {
            return "Unknown";
        }

        var ago = GitBranches.Ago(published, now);
        if (ago == "just now")
        {
            return ago;
        }

        return $"{ago} ago";
    }
}
