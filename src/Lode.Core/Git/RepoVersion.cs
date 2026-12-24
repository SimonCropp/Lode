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
}
