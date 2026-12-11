/// <summary>
/// A branch's or tag's name as git takes it, made of what was typed as GitHub Desktop makes it:
/// each run of what git refuses in a name, a space say, a dash.
/// </summary>
static partial class RefName
{
    // What git check-ref-format refuses: control characters, space and DEL, ~ ^ : ? * [ \, @{,
    // two dots or more, and, of each part of the name between slashes, a dot first or last and
    // .lock last; a part with nothing in it, so two slashes together, or one first or last.
    // And | " < >, which git takes but Windows doesn't, as a branch is a file under .git.
    [GeneratedRegex(@"[\x00-\x20\x7F~^:?*\[\\|""<>]+|@\{|\.\.+|\.lock(?=/|\z)|(?<![^/])\.|\.(?=/|\z)|/{2,}|^/|/\z")]
    private static partial Regex Refused();

    // Git takes a name starting with - or + as an option.
    [GeneratedRegex("^[-+]+")]
    private static partial Regex Leading();

    /// <summary>
    /// <paramref name="typed"/> made a name git takes: "SponsorCheck 0.28.0" SponsorCheck-0.28.0.
    /// Empty where nothing of it would do, "..." say.
    /// </summary>
    public static string Sanitized(string typed)
    {
        // Until nothing more is refused: what is taken off the start can leave a dot or a slash
        // first, which is refused in its turn.
        var name = typed;
        while (true)
        {
            var made = Leading().Replace(Refused().Replace(name, "-"), "");
            if (made == name)
            {
                break;
            }

            name = made;
        }

        // Names git keeps for itself: HEAD, and @, its short form.
        if (name is "HEAD" or "@")
        {
            return "";
        }

        return name;
    }
}
