/// <summary>
/// Matching by words, as the command palette matches its commands, and whatever else is
/// filtered as they are: branches, worktrees, repositories to clone, the authors suggested as
/// co-authors.
/// </summary>
static class WordMatch
{
    /// <summary>
    /// The items whose <paramref name="name"/> holds every word of <paramref name="search"/>,
    /// ignoring case. Those with a word starting with the first search word come first;
    /// otherwise the order is kept. With nothing to search for, the items themselves.
    /// </summary>
    public static IReadOnlyList<T> Match<T>(IReadOnlyList<T> items, Func<T, string> name, string search)
    {
        var words = search.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
        {
            return items;
        }

        return items
            .Where(item => words.All(word => name(item).Contains(word, StringComparison.CurrentCultureIgnoreCase)))
            .OrderBy(_ => !StartsAWord(name(_), words[0]))
            .ToList();
    }

    // "tab" starts a word of "Close tab" and "New tab", but not of "Stable".
    static bool StartsAWord(string name, string word)
    {
        foreach (var part in name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part.StartsWith(word, StringComparison.CurrentCultureIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
