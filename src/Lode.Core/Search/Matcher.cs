/// <summary>
/// Finds what Find in Files looks for in a file's text: plain text, in any case unless asked
/// otherwise, looked for with what the processor can do many characters of at once, or a .NET
/// regular expression, with ^ and $ at each line's start and end, . stopping at its end, and \n
/// either line ending, however the file ends its lines: a line being what the results show as
/// one, ended by a line feed, or the carriage return before one, and by nothing else. Whole word
/// wants neither a letter, a digit nor an underscore either side.
/// </summary>
sealed class Matcher
{
    // How long a regular expression may take to find each match in a file before it is let go
    // of, as one that backtracks without end would never finish. Each, not the file: .NET
    // counts it afresh for every match.
    static TimeSpan regexTimeout = TimeSpan.FromSeconds(2);

    string find;
    bool namesCarriageReturn;
    bool wholeWord;
    SearchValues<string>? anyCase;

    // Plain text that is all ASCII, as bytes, for looking through a file's bytes before it is
    // decoded: and its first letter in either case.
    byte[]? asciiFind;
    SearchValues<byte>? asciiFirst;

    // Whether it has an i or an s, which, in any case, ı and ſ match: in .NET's ordinal any-case
    // comparison, those are the only characters beyond ASCII whose capitals are in it.
    bool hasIOrS;

    /// <summary>
    /// The regular expression, for a regex query: Replace uses it, for $1 and the like.
    /// </summary>
    public Regex? Regex { get; }

    Matcher(string find, bool wholeWord, SearchValues<string>? anyCase, Regex? regex)
    {
        this.find = find;
        namesCarriageReturn = regex != null && NamesCarriageReturn(find);
        this.wholeWord = wholeWord;
        this.anyCase = anyCase;
        Regex = regex;
        if (regex == null &&
            Ascii.IsValid(find))
        {
            asciiFind = Encoding.ASCII.GetBytes(find);
            var first = (byte) find[0];
            asciiFirst = SearchValues.Create((byte) char.ToLowerInvariant((char) first), (byte) char.ToUpperInvariant((char) first));
            hasIOrS = find.AsSpan().IndexOfAny("iIsS") >= 0;
        }
    }

    /// <summary>
    /// Whether <see cref="MayBeIn"/> can ever say a file holds no match: only for plain text
    /// that is all ASCII.
    /// </summary>
    public bool CanRuleOut => asciiFind != null;

    /// <summary>
    /// How far apart the parts a big file is looked through in must overlap, so a match across
    /// two is seen, and ı or ſ across two too.
    /// </summary>
    public int Overlap => Math.Max(1, (asciiFind?.Length ?? 0) - 1);

    // ı and ſ in UTF-8.
    static ByteSpan DotlessI => "ı"u8;
    static ByteSpan LongS => "ſ"u8;

    /// <summary>
    /// Whether a file's bytes could hold a match, looked through before they are decoded, as
    /// most files hold none, and decoding is most of the work of looking. False only where
    /// that is certain: for plain ASCII text, in a file in UTF-8 or Latin-1, in each of which an
    /// ASCII character is the one byte, and none of a character beyond it is one. In any case,
    /// beyond ASCII only ı matches an i, and ſ an s, so a file with either is decoded.
    /// </summary>
    /// <param name="atStart">The bytes are from the file's start, where a UTF-16 mark would be:
    /// a big file is looked through a part at a time.</param>
    public bool MayBeIn(ByteSpan bytes, bool atStart = true)
    {
        if (asciiFind == null ||
            (atStart &&
             (bytes.StartsWith(TextFile.Utf16Mark) ||
              bytes.StartsWith(TextFile.Utf16BigEndianMark))))
        {
            return true;
        }

        if (anyCase == null)
        {
            return bytes.IndexOf(asciiFind) >= 0;
        }

        if (hasIOrS &&
            (bytes.IndexOf(DotlessI) >= 0 ||
             bytes.IndexOf(LongS) >= 0))
        {
            return true;
        }

        var from = 0;
        while (from <= bytes.Length - asciiFind.Length)
        {
            var found = bytes[from..].IndexOfAny(asciiFirst!);
            if (found < 0)
            {
                return false;
            }

            var start = from + found;
            if (start + asciiFind.Length <= bytes.Length &&
                Ascii.EqualsIgnoreCase(bytes.Slice(start, asciiFind.Length), asciiFind))
            {
                return true;
            }

            from = start + 1;
        }

        return false;
    }

    /// <summary>
    /// What finds <paramref name="query"/>'s text, or null and, as <paramref name="error"/>,
    /// why there is none: nothing to find, or a pattern .NET can't read.
    /// </summary>
    public static Matcher? Create(FindQuery query, out string? error)
    {
        error = null;
        if (query.Find.Length == 0)
        {
            error = "Type what to find.";
            return null;
        }

        if (query.Regex)
        {
            var pattern = EitherLineEnding(query.Find);
            // No letter, digit or underscore either side, as of plain text, rather than a
            // word's edge either side, \b, which a pattern starting or ending with none of them,
            // \$foo say, has only against one: it was found run into a word, and not alone.
            if (query.WholeWord)
            {
                pattern = $@"(?<![\p{{L}}\p{{Nd}}_])(?:{pattern})(?![\p{{L}}\p{{Nd}}_])";
            }

            // Compiled, as it is made once a search and run over every file searched, whole.
            var options = RegexOptions.Multiline | RegexOptions.CultureInvariant | RegexOptions.Compiled;
            if (!query.CaseSensitive)
            {
                options |= RegexOptions.IgnoreCase;
            }

            try
            {
                return new(query.Find, false, null, new(pattern, options, regexTimeout));
            }
            catch (ArgumentException exception)
            {
                error = $"The pattern can't be read: {WhyUnread(query.Find, options) ?? exception.Message}";
                return null;
            }
        }

        SearchValues<string>? anyCase = null;
        if (!query.CaseSensitive)
        {
            anyCase = SearchValues.Create([query.Find], StringComparison.OrdinalIgnoreCase);
        }

        return new(query.Find, query.WholeWord, anyCase, null);
    }

    // What .NET says of a pattern it can't read, as typed: of the pattern as it is rewritten
    // here it quotes that, which is longer, and says where in that it went wrong. Null for one
    // it can read as typed.
    static string? WhyUnread(string typed, RegexOptions options)
    {
        try
        {
            _ = new Regex(typed, options & ~RegexOptions.Compiled);
            return null;
        }
        catch (ArgumentException exception)
        {
            return exception.Message;
        }
    }

    // What $ is rewritten as: before the line ending of a line ended as Windows ends it, before
    // a line feed with no carriage return before it, or at the end of the text. So never
    // between a carriage return and its line feed, which is the middle of a line ending.
    const string lineEnd = @"(?=\r\n|(?<!\r)\n|\z)";

    // What \Z is rewritten as, and $ where (?-m) has it not be each line's: the end of the
    // text, or before the line ending it ends with, ended either way.
    const string textEnd = @"(?=\r\n\z|(?<!\r)\n\z|\z)";

    // What . is rewritten as: any character but those of a line ending.
    const string withinLine = @"[^\r\n]";

    /// <summary>
    /// <paramref name="pattern"/> with a line being what the results show as one, however the
    /// file ends its lines: ended by a line feed, or by the carriage return and line feed
    /// Windows ends one with, and by nothing else. As .NET reads a pattern, $ is only before a
    /// line feed, so after the carriage return, where nothing typed ends, and . takes the
    /// carriage return, which Replace would then take from the line. Its AnyNewLine has both
    /// stop before the carriage return, but ends a line at a vertical tab, a form feed, a next
    /// line, which the … of a file in Windows-1252 is read as, and a line or paragraph separator
    /// too, each of which the results show within its line: Loading.*done didn't find
    /// "Loading… done", and ^ replaced, to start each line with something, put it after a form
    /// feed in the middle of one. So $ is rewritten as a line's end, never between a carriage
    /// return and its line feed, and \Z as the same of the last line; and . as any character but
    /// a carriage return or a line feed, which is one set of characters to look for, where any
    /// but the carriage return of a line ending is not, and was many times slower. ^ is after a
    /// line feed as it is. A carriage return with no line feed after it ends no line, so
    /// neither ^ nor $ is at it, though . doesn't match it. What a pattern turns on and off is
    /// followed, each to the end of the group it is in: (?s) has . be any character at all, and
    /// (?-m) has $ be only the end of the text. In a class, after a backslash and in a comment,
    /// each is left as it is.
    /// <para>
    /// Each \n in it matches a line ended as Windows ends it as well as one ended with a line
    /// feed alone, as VS Code's search does: \r?\n, so foo\nbar finds foo at the end of one line
    /// and bar at the start of the next, however the file ends its lines. In a class, [^\n] say,
    /// a carriage return goes beside it, so [^\n]* stops before a Windows line ending rather
    /// than taking its carriage return. \\n is a backslash and an n, and is left as it is.
    /// </para>
    /// </summary>
    internal static string EitherLineEnding(string pattern)
    {
        var builder = new StringBuilder(pattern.Length + 16);

        // How deep in classes it is: .NET's subtraction, [a-z-[aeiou]], puts one in another.
        var depth = 0;

        // What is on where it has got to, and what was on outside each group it is in, to go
        // back to as the group ends.
        var options = RegexOptions.Multiline;
        var outer = new Stack<RegexOptions>();
        for (var index = 0; index < pattern.Length; index++)
        {
            var character = pattern[index];
            if (character == '\\' &&
                index + 1 < pattern.Length)
            {
                index++;
                var escaped = pattern[index];
                if (escaped == 'Z' &&
                    depth == 0)
                {
                    builder.Append(textEnd);
                }
                else if (escaped != 'n')
                {
                    builder.Append(character).Append(escaped);

                    // \c and the character after it are a control character: \c[ opens no class.
                    if (escaped == 'c' &&
                        index + 1 < pattern.Length)
                    {
                        index++;
                        builder.Append(pattern[index]);
                    }
                }
                else if (depth > 0)
                {
                    builder.Append(@"\r\n");
                }
                else
                {
                    // In a group of its own, so a quantifier after it, \n+ say, is of both.
                    builder.Append(@"(?:\r?\n)");
                }

                continue;
            }

            if (depth == 0)
            {
                switch (character)
                {
                    case '.' when (options & RegexOptions.Singleline) == 0:
                        builder.Append(withinLine);
                        continue;
                    case '$' when (options & RegexOptions.Multiline) != 0:
                        builder.Append(lineEnd);
                        continue;
                    case '$':
                        builder.Append(textEnd);
                        continue;
                    case '(':
                        index = GroupStart(pattern, index, builder, ref options, outer);
                        continue;
                    case ')' when outer.Count > 0:
                        options = outer.Pop();
                        break;
                }
            }

            builder.Append(character);
            if (character == '[' &&
                (depth == 0 || pattern[index - 1] == '-'))
            {
                depth++;

                // A ] first in a class, or first after its ^, is one of its characters rather
                // than its end.
                if (index + 1 < pattern.Length &&
                    pattern[index + 1] == '^')
                {
                    index++;
                    builder.Append('^');
                }

                if (index + 1 < pattern.Length &&
                    pattern[index + 1] == ']')
                {
                    index++;
                    builder.Append(']');
                }
            }
            else if (character == ']' &&
                     depth > 0)
            {
                depth--;
            }
        }

        return builder.ToString();
    }

    // Writes the start of the group opening at index, as it is, and returns where its last
    // character written is. A group keeps what is on outside it, to go back to as it ends:
    // (?s:, turning on and off for itself, does so first. (?s) turns on and off for the rest of
    // the group it is in, and opens none. A comment, (?# to the next bracket, is written whole.
    static int GroupStart(string pattern, int index, StringBuilder builder, ref RegexOptions options, Stack<RegexOptions> outer)
    {
        var rest = pattern.AsSpan(index);
        if (rest.StartsWith("(?#"))
        {
            var length = rest.IndexOf(')') + 1;
            if (length == 0)
            {
                length = rest.Length;
            }

            builder.Append(rest[..length]);
            return index + length - 1;
        }

        if (rest.StartsWith("(?"))
        {
            var read = options;
            var on = true;
            var at = 2;
            for (; at < rest.Length; at++)
            {
                if (rest[at] is '-' or '+')
                {
                    on = rest[at] == '+';
                }
                else if (OptionOf(rest[at]) is not { } option)
                {
                    break;
                }
                else if (on)
                {
                    read |= option;
                }
                else
                {
                    read &= ~option;
                }
            }

            if (at < rest.Length &&
                rest[at] is ')' or ':')
            {
                if (rest[at] == ':')
                {
                    outer.Push(options);
                }

                options = read;
                builder.Append(rest[..(at + 1)]);
                return index + at;
            }
        }

        outer.Push(options);
        builder.Append('(');
        return index;
    }

    // What a letter turns on or off in a pattern, in either case, as .NET reads them.
    static RegexOptions? OptionOf(char letter) =>
        char.ToLowerInvariant(letter) switch
        {
            'i' => RegexOptions.IgnoreCase,
            'm' => RegexOptions.Multiline,
            'n' => RegexOptions.ExplicitCapture,
            's' => RegexOptions.Singleline,
            'x' => RegexOptions.IgnorePatternWhitespace,
            _ => null
        };

    /// <summary>
    /// A pattern's match, as it stands in a file whose lines end as Windows ends them, where
    /// \s, \W and [^;] can each be half of a line ending. One that starts between the carriage
    /// return and the line feed is no match: the line feed alone, before an empty line or the
    /// end, replaced, left the carriage return there with no line feed. One that ends between
    /// them ends before the carriage return instead, which stays with its line feed, and is no
    /// match where that leaves nothing of it: return\W finds the return at the end of a line,
    /// as it does where lines end with a line feed, rather than nothing. Not of a pattern that
    /// names the carriage return, \r to take them out of a file, which is asking for it.
    /// False for no match.
    /// </summary>
    public bool Whole(CharSpan text, ref int start, ref int length)
    {
        if (namesCarriageReturn)
        {
            return true;
        }

        if (Inside(text, start))
        {
            return false;
        }

        if (!Inside(text, start + length))
        {
            return true;
        }

        length--;
        return length > 0;

        static bool Inside(CharSpan text, int at) =>
            at > 0 &&
            at < text.Length &&
            text[at - 1] == '\r' &&
            text[at] == '\n';
    }

    // Whether the pattern has \r in it, the r escaped, and not the backslash before it: C:\\repos
    // is a backslash, then an r.
    static bool NamesCarriageReturn(string pattern)
    {
        for (var index = 0; index < pattern.Length - 1; index++)
        {
            if (pattern[index] != '\\')
            {
                continue;
            }

            if (pattern[index + 1] == 'r')
            {
                return true;
            }

            index++;
        }

        return false;
    }

    /// <summary>
    /// Adds where each match is in <paramref name="text"/> to <paramref name="matches"/>, in
    /// order. A regular expression taking too long throws
    /// <see cref="RegexMatchTimeoutException"/>, and a search stopped,
    /// <see cref="OperationCanceledException"/>.
    /// </summary>
    public void Find(CharSpan text, List<(int Start, int Length)> matches, Cancel cancel = default)
    {
        if (Regex != null)
        {
            foreach (var match in Regex.EnumerateMatches(text))
            {
                // Between matches, as .NET lets a pattern take that long over each of them, not
                // over the file: one slow to find each of many would otherwise go on to the
                // last of them, long after the search was stopped.
                cancel.ThrowIfCancellationRequested();
                var start = match.Index;
                var length = match.Length;
                if (Whole(text, ref start, ref length))
                {
                    matches.Add((start, length));
                }
            }

            return;
        }

        var from = 0;
        while (from <= text.Length - find.Length)
        {
            var rest = text[from..];
            int found;
            if (anyCase != null)
            {
                found = rest.IndexOfAny(anyCase);
            }
            else
            {
                found = rest.IndexOf(find, StringComparison.Ordinal);
            }

            if (found < 0)
            {
                return;
            }

            var start = from + found;
            if (wholeWord &&
                !IsWholeWord(text, start, find.Length))
            {
                from = start + 1;
                continue;
            }

            matches.Add((start, find.Length));
            from = start + find.Length;
        }
    }

    static bool IsWholeWord(CharSpan text, int start, int length)
    {
        if (start > 0 &&
            IsWordCharacter(text[start - 1]))
        {
            return false;
        }

        var end = start + length;
        return end >= text.Length ||
               !IsWordCharacter(text[end]);
    }

    static bool IsWordCharacter(char character) =>
        char.IsLetterOrDigit(character) ||
        character == '_';
}
