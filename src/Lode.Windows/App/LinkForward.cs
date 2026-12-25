/// <summary>
/// Hands a link on to the app it was for, by the command the registry had for it before Lode
/// took such links over (see <see cref="RepositoryLinks"/>).
/// </summary>
static class LinkForward
{
    /// <summary>
    /// The program and arguments that run <paramref name="command"/>, a registry command, for
    /// <paramref name="link"/>: "%1" in it is the link, and with none the link goes on the end,
    /// either way as one argument, whatever it holds (see <see cref="WithLink"/>). A Squirrel
    /// app's versioned copy (GitHub Desktop's app-3.6.11) that an update has since removed is
    /// swapped for the stub above it, which starts whichever copy is current.
    /// </summary>
    internal static (string Program, string Arguments)? Split(string command, string link)
    {
        command = command.Trim();
        string program;
        string arguments;
        if (command.StartsWith('"'))
        {
            var close = command.IndexOf('"', 1);
            if (close < 0)
            {
                return null;
            }

            program = command[1..close];
            arguments = command[(close + 1)..].Trim();
        }
        else
        {
            var space = command.IndexOf(' ');
            program = space < 0 ? command : command[..space];
            arguments = space < 0 ? "" : command[(space + 1)..].Trim();
        }

        program = Environment.ExpandEnvironmentVariables(program);
        if (arguments.Contains("%1", StringComparison.Ordinal))
        {
            arguments = WithLink(arguments, link);
        }
        else
        {
            arguments = $"{arguments} {Quoted(link)}".Trim();
        }

        if (!File.Exists(program) &&
            Path.GetDirectoryName(program) is { } folder &&
            Path.GetFileName(folder).StartsWith("app-", StringComparison.OrdinalIgnoreCase) &&
            Path.GetDirectoryName(folder) is { } above)
        {
            var stub = Path.Combine(above, Path.GetFileName(program));
            if (File.Exists(stub))
            {
                program = stub;
            }
        }

        return (program, arguments);
    }

    /// <summary>
    /// The command's arguments with <paramref name="link"/> for each %1, as the one argument it
    /// reached Lode as, exactly, as the app splits its command line (CommandLineToArgvW's rules,
    /// which C and .NET programs share). A link from a .url file or another program, rather than
    /// a browser, which escapes them, can hold quotes, which put in as they are would end the
    /// argument early and start arguments of the link's own, and backslashes, which before a
    /// quote escape it. Where %1 is in quotes already, as "%1" is, the link goes in them escaped;
    /// where it is bare, in quotes of its own.
    /// </summary>
    static string WithLink(string arguments, string link)
    {
        var builder = new StringBuilder();
        var quoted = false;
        var backslashes = 0;
        for (var i = 0; i < arguments.Length; i++)
        {
            var ch = arguments[i];
            if (ch == '%' &&
                i + 1 < arguments.Length &&
                arguments[i + 1] == '1')
            {
                if (quoted)
                {
                    var beforeQuote = i + 2 < arguments.Length && arguments[i + 2] == '"';
                    builder.Append(Escaped(link, beforeQuote));
                }
                else
                {
                    builder.Append(Quoted(link));
                }

                i++;
                backslashes = 0;
                continue;
            }

            // A quote opens or closes quotes unless an odd number of backslashes escape it.
            if (ch == '"' &&
                backslashes % 2 == 0)
            {
                quoted = !quoted;
            }

            backslashes = ch == '\\' ? backslashes + 1 : 0;
            builder.Append(ch);
        }

        return builder.ToString();
    }

    internal static string Quoted(string text) =>
        CommandLineText.Quoted(text);

    static string Escaped(string text, bool beforeQuote) =>
        CommandLineText.Escaped(text, beforeQuote);

    /// <summary>
    /// Hands the link to the app it was for, as Windows would have before Lode took the links
    /// over. False when there is none, or it would not start.
    /// </summary>
    public static bool Forward(this RepositoryLink link, RepositoryLinks links)
    {
        if (links.ForwardCommand(link.Handler) is not { } command ||
            Split(command, link.Link) is not var (program, arguments))
        {
            return false;
        }

        // Never back to Lode, which would only ask again.
        if (Path.GetFileNameWithoutExtension(program).Equals("lode", StringComparison.OrdinalIgnoreCase) ||
            arguments.Contains("Lode.dll", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments)
            {
                UseShellExecute = false
            });
            return true;
        }
        catch (Exception exception)
            when (
                exception is
                    Win32Exception or
                    InvalidOperationException or
                    FileNotFoundException)
        {
            return false;
        }
    }
}
