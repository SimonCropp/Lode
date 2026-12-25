/// <summary>
/// A repository's version, read from its tags: the nearest tag back from the commit checked out
/// that names a version, as git describe --tags finds it among those alone. A tag names a version
/// where it starts with a digit, or with a v then a digit, as 1.2.3 and v1.2.3 do, and the
/// version is the tag without its v. Other tags, a release name say, are passed over.
/// </summary>
static class RepoVersion
{
    /// <summary>
    /// The patterns git describe --match is given for the tags that name a version.
    /// </summary>
    public static string[] Patterns = ["[0-9]*", "v[0-9]*", "V[0-9]*"];

    /// <summary>
    /// Whether <paramref name="tag"/> names a version, as <see cref="Patterns"/> match it.
    /// </summary>
    public static bool IsVersion(string tag)
    {
        if (tag.Length > 0 &&
            char.IsAsciiDigit(tag[0]))
        {
            return true;
        }

        return tag.Length > 1 &&
               tag[0] is 'v' or 'V' &&
               char.IsAsciiDigit(tag[1]);
    }

    /// <summary>
    /// The version <paramref name="tag"/> names, without its v. Null for a tag that names none.
    /// </summary>
    public static string? Of(string? tag)
    {
        if (tag == null ||
            !IsVersion(tag))
        {
            return null;
        }

        if (char.IsAsciiDigit(tag[0]))
        {
            return tag;
        }

        return tag[1..];
    }

    /// <summary>
    /// The tag after <paramref name="tag"/>, its last number one more: 2.0.1 after 2.0.0, v1.3
    /// after v1.2, 2024.01.06 after 2024.01.05. Null with none, or for one that isn't numbers
    /// and dots, a pre-release say, whose next there is no telling.
    /// </summary>
    public static string? NextTag(string? tag)
    {
        if (tag == null)
        {
            return null;
        }

        var prefix = "";
        var numbers = tag;
        if (tag.StartsWith('v') ||
            tag.StartsWith('V'))
        {
            prefix = tag[..1];
            numbers = tag[1..];
        }

        var parts = numbers.Split('.');
        if (parts.Length == 0 ||
            !parts.All(_ => _.Length > 0 && _.All(char.IsAsciiDigit)) ||
            !long.TryParse(parts[^1], out var last))
        {
            return null;
        }

        // Kept as wide as it was, where zeros made it so: without them, 2024.01.6 was offered
        // after 2024.01.05. One with no zero left to use grows, 100 after 099, as 10 after 9.
        parts[^1] = (last + 1)
            .ToString(CultureInfo.InvariantCulture)
            .PadLeft(parts[^1].Length, '0');
        return prefix + string.Join('.', parts);
    }
}
