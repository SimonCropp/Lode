/// <summary>
/// An argument as it goes on a Windows command line, to be split from the rest as the program
/// started splits it: CommandLineToArgvW's rules, which C and .NET programs share.
/// </summary>
static class CommandLineText
{
    // The text in quotes, as one argument, as JumpList.Argument puts a folder, which can hold no
    // quotes.
    public static string Quoted(string text) =>
        $"\"{Escaped(text, beforeQuote: true)}\"";

    // The text as it goes inside quotes: each quote escaped by a backslash, and the backslashes
    // before it doubled, as otherwise they would escape that one; those at the end doubled too
    // where a quote follows, which they would otherwise escape. Backslashes before anything else
    // are as they are.
    public static string Escaped(string text, bool beforeQuote)
    {
        var builder = new StringBuilder();
        var backslashes = 0;
        foreach (var ch in text)
        {
            if (ch == '\\')
            {
                backslashes++;
                continue;
            }

            if (ch == '"')
            {
                builder.Append('\\', backslashes * 2 + 1);
            }
            else
            {
                builder.Append('\\', backslashes);
            }

            builder.Append(ch);
            backslashes = 0;
        }

        builder.Append('\\', beforeQuote ? backslashes * 2 : backslashes);
        return builder.ToString();
    }
}
