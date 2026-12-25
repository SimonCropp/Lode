/// <summary>
/// Find in Files' Replace: in each file found, every match of what was looked for, as the file
/// is now rather than as it was found, replaced, but for those on lines taken out of the
/// results. With a regular expression, the replacement can name its groups, $1 or ${name}, and
/// \n, \t, \r and \\ in it are a line break, a tab, a carriage return and a backslash, as in
/// VS Code, \n ending the line as the file's lines end. With Preserve case, it takes each
/// match's case: all capitals, all small, or a capital first. Each file is written back in the
/// encoding it was read in, byte order mark and all, and where it is, so it keeps its links and
/// attributes. One whose text wouldn't come back to the same bytes, a UTF-16 file with a broken
/// pair say, is left alone. What each was is kept in the temporary folder's Lode\Replace for
/// Undo, which puts back each file still as Replace left it, and Redo, each still as it was
/// before. One whose write fails part way is put back as it was.
/// </summary>
static class ReplaceInFiles
{
    public static string TempRoot { get; } = Path.Combine(Path.GetTempPath(), "Lode", "Replace");

    /// <param name="Error">Why the file was left alone: it is read-only, say.</param>
    public sealed record Failure(string Path, string Error);

    /// <summary>
    /// What Replace did: the files it changed as they are now, the replacements marked, how
    /// many it replaced, and those it couldn't change.
    /// </summary>
    public sealed record Outcome(IReadOnlyList<FileResult> Changed, int Replaced, IReadOnlyList<Failure> Failed, Replaced? Undo);

    /// <summary>
    /// Replaces what <paramref name="matcher"/> finds in each of <paramref name="files"/> with
    /// <paramref name="replacement"/>, leaving what is on each file's
    /// <see cref="FileResult.Skipped"/> lines as it is.
    /// </summary>
    public static Outcome Run(
        IReadOnlyList<FileResult> files,
        Matcher matcher,
        string replacement,
        bool preserveCase,
        int context,
        IProgress<string>? progress,
        Cancel cancel)
    {
        var kept = Path.Combine(TempRoot, Guid.NewGuid().ToString("N"));
        var changed = new List<FileResult>();
        var failed = new List<Failure>();
        var written = new List<Written>();
        var replaced = 0;

        // Which files were written, by what each is rather than by name. One with several
        // names, hard links, or reached through a link to its folder too, is found under each:
        // written under one it is written under all, and under the next what replaced it would
        // be looked through too, foo made foobar becoming foobarbar, which Undo, putting back
        // only a file still as Replace left it, would put back half of. It is replaced the once.
        var writtenFiles = new HashSet<(ulong Volume, ulong Low, ulong High)>();
        for (var index = 0; index < files.Count; index++)
        {
            // Stopped, what was written so far is still kept, for Undo.
            if (cancel.IsCancellationRequested)
            {
                break;
            }

            var found = files[index];
            var path = found.Path;
            progress?.Report($"{index + 1:N0} of {files.Count:N0} files");
            try
            {
                var identity = IdentityOf(path);
                if (identity is { } known &&
                    writtenFiles.Contains(known))
                {
                    continue;
                }

                // Numbered by the file, not by how many are written: one that fails keeps what it
                // was where the next would otherwise keep its own over it, and that copy may be
                // all there is of it.
                if (ReplaceIn(found, matcher, replacement, preserveCase, context, kept, index) is not { } done)
                {
                    continue;
                }

                written.Add(done.Written);
                changed.Add(done.Shown);
                replaced += done.Shown.MatchCount;
                if (identity is { } now)
                {
                    writtenFiles.Add(now);
                }
            }
            catch (Exception exception)
                when (WhyLeft(exception) is { } why)
            {
                failed.Add(new(path, why));
            }
        }

        Replaced? undo = null;
        if (written.Count > 0)
        {
            undo = new(written);
        }

        return new(changed, replaced, failed, undo);
    }

    // Which file a path names, the same for every name the file has. Null where the system
    // won't say, on a drive that keeps no such thing say, where each name is taken as a file of
    // its own.
    static (ulong Volume, ulong Low, ulong High)? IdentityOf(string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (PosixMethods.Identity(path) is var (device, file))
            {
                return (device, file, 0);
            }

            return null;
        }

        using var handle = File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (GetFileId(handle, FileIdInfo, out var id, (uint) Marshal.SizeOf<FileId>()))
        {
            return (id.Volume, id.Low, id.High);
        }

        return null;
    }

    // Whose refusal it was, where a file may not be written.
    static string System
    {
        get
        {
            if (OperatingSystem.IsWindows())
            {
                return "Windows";
            }

            if (OperatingSystem.IsMacOS())
            {
                return "macOS";
            }

            return "The system";
        }
    }

    static string Describe(Exception exception) =>
        exception switch
        {
            UnauthorizedAccessException => $"{System} didn't allow it to be written: it may be read-only.",
            RegexMatchTimeoutException => "The pattern took too long over it.",
            _ => exception.Message
        };

    // Why a file is left alone where it is no failing of Windows': it is binary, say.
    sealed class CantWriteBack(string message) : Exception(message);

    // A file Replace wrote: where it kept what the file was, and what it wrote, to put either
    // back, and the hash of each, to tell whether the file is still that.
    internal sealed record Written(string Path, string Before, string After, byte[] BeforeHash, byte[] AfterHash);

    /// <summary>
    /// What Replace would do to a file, worked out without writing anything, for Replace and for
    /// its preview both: the bytes the file is, and the text they are, in the encoding it was
    /// read in; the text it would write, where each replacement is in that, and where each match
    /// it replaces is in the text as it is; and the bytes it would write, null when it would
    /// change nothing.
    /// </summary>
    internal sealed record Planned(
        byte[] Bytes,
        string Before,
        string After,
        List<(int Start, int Length)> Ranges,
        List<(int Start, int Length)> Replaced,
        byte[]? AfterBytes);

    /// <summary>
    /// Reads <paramref name="found"/> as it is now and works out what Replace would make of it.
    /// Throws why it would be left alone instead, which <see cref="WhyLeft"/> says.
    /// </summary>
    internal static Planned Plan(FileResult found, Matcher matcher, string replacement, bool preserveCase)
    {
        var path = found.Path;
        if ((File.GetAttributes(path) & FileAttributes.ReadOnly) != 0)
        {
            throw new CantWriteBack("It is read-only.");
        }

        var bytes = File.ReadAllBytes(path);
        if (bytes.LongLength > TextFile.MostBytes)
        {
            throw new CantWriteBack($"It is over {TextFile.MostBytes / 1024 / 1024} MB.");
        }

        var file = TextFile.Decode(bytes, out _);
        if (file == null)
        {
            throw new CantWriteBack("It is binary.");
        }

        var text = file.Text.ToString();
        var kind = file.Kind;
        if (!TextFile.Encode(text, kind).AsSpan().SequenceEqual(bytes))
        {
            throw new CantWriteBack("Its text wouldn't be written back as the same bytes it was read from.");
        }

        var leave = LinesLeft(found, text, matcher);
        var replaced = new List<(int Start, int Length)>();
        var (newText, ranges) = Replace(text, matcher, replacement, preserveCase, leave, replaced);
        if (ranges.Count == 0 ||
            newText == text)
        {
            return new(bytes, text, text, [], [], null);
        }

        // What was read went back to the same bytes, checked above, but what replaces it may
        // not: a file that isn't UTF-8 is read a byte a character, and has no byte for most
        // characters, each of which would be written as a question mark.
        var after = TextFile.Encode(newText, kind);
        if (!TextFile.Holds(after, kind, newText))
        {
            throw new CantWriteBack("What replaces it has characters the file's encoding has none for.");
        }

        return new(bytes, text, newText, ranges, replaced, after);
    }

    /// <summary>
    /// Why Replace leaves a file alone, for what <see cref="Plan"/> or the write throws, or null
    /// for what is Lode's own failing, which is thrown on.
    /// </summary>
    internal static string? WhyLeft(Exception exception) =>
        exception is
            IOException or
            UnauthorizedAccessException or
            SecurityException or
            RegexMatchTimeoutException or
            CantWriteBack
            ? Describe(exception)
            : null;

    // The numbers of the lines taken out of the results, whose matches are left as they are,
    // each checked first to be still as it was found: the file edited since it was searched,
    // one could have moved, and its number be another line's now, which would be replaced in
    // its place, so the file is left alone.
    static IReadOnlySet<int>? LinesLeft(FileResult found, string text, Matcher matcher)
    {
        if (found.Skipped.Count == 0)
        {
            return null;
        }

        var matches = new List<(int Start, int Length)>();
        matcher.Find(text, matches);
        var now = FileResult.From(found.Path, text, matches, 0).Lines;
        foreach (var skipped in found.Skipped)
        {
            if (!now.Any(_ => _.Number == skipped.Number && _.Text == skipped.Text))
            {
                throw new CantWriteBack($"It has changed since it was searched: line {skipped.Number}, taken out of the results, isn't as it was.");
            }
        }

        return found.Skipped.Select(_ => _.Number).ToHashSet();
    }

    static (FileResult Shown, Written Written)? ReplaceIn(FileResult found, Matcher matcher, string replacement, bool preserveCase, int context, string kept, int number)
    {
        var path = found.Path;
        var plan = Plan(found, matcher, replacement, preserveCase);
        if (plan.AfterBytes is not { } after)
        {
            return null;
        }

        var bytes = plan.Bytes;
        Directory.CreateDirectory(kept);
        var before = Path.Combine(kept, $"{number}.before");
        var afterCopy = Path.Combine(kept, $"{number}.after");
        File.WriteAllBytes(before, bytes);
        File.WriteAllBytes(afterCopy, after);
        WriteInPlace(path, after, bytes, before);
        return (
            FileResult.From(path, plan.After, plan.Ranges, context),
            new(path, before, afterCopy, SHA256.HashData(bytes), SHA256.HashData(after)));
    }

    /// <summary>
    /// <paramref name="text"/> with every match replaced, but those on a line, numbered from 1,
    /// in <paramref name="leave"/>, and where each replacement is in it. Where each match
    /// replaced was in <paramref name="text"/> is added to <paramref name="replaced"/>, given
    /// one, in the same order.
    /// </summary>
    internal static (string Text, List<(int Start, int Length)> Ranges) Replace(
        string text,
        Matcher matcher,
        string replacement,
        bool preserveCase,
        IReadOnlySet<int>? leave = null,
        List<(int Start, int Length)>? replaced = null)
    {
        var builder = new StringBuilder(text.Length);
        var ranges = new List<(int Start, int Length)>();
        var lines = new LineCount(text);
        if (matcher.Regex is { } regex)
        {
            var escaped = Escaped(replacement, text);
            var readable = Readable(regex, escaped);
            var last = 0;
            foreach (Match match in regex.Matches(text))
            {
                // As Find has it: short of the carriage return of a line ending it ends in.
                var start = match.Index;
                var length = match.Length;
                if (!matcher.Whole(text, ref start, ref length) ||
                    lines.IsOnAny(start, length, leave))
                {
                    continue;
                }

                builder.Append(text, last, start - last);

                // Cut short, what replaces it is of what is left of it.
                string value;
                if (length == match.Length &&
                    readable)
                {
                    value = match.Result(escaped);
                }
                else
                {
                    value = Expanded(regex, match, escaped, text, start + length);
                }

                if (preserveCase)
                {
                    value = InCaseOf(match.Value, value);
                }

                replaced?.Add((start, length));
                ranges.Add((builder.Length, value.Length));
                builder.Append(value);
                last = start + length;
            }

            builder.Append(text, last, text.Length - last);
            return (builder.ToString(), ranges);
        }

        var matches = new List<(int Start, int Length)>();
        matcher.Find(text, matches);
        var position = 0;
        foreach (var (start, length) in matches)
        {
            if (lines.IsOnAny(start, length, leave))
            {
                continue;
            }

            builder.Append(text, position, start - position);
            var value = replacement;
            if (preserveCase)
            {
                value = InCaseOf(text.Substring(start, length), value);
            }

            replaced?.Add((start, length));
            ranges.Add((builder.Length, value.Length));
            builder.Append(value);
            position = start + length;
        }

        builder.Append(text, position, text.Length - position);
        return (builder.ToString(), ranges);
    }

    /// <summary>
    /// What replaces <paramref name="match"/>, as .NET makes it of
    /// <paramref name="replacement"/>, $1, ${name}, $&amp; and the rest, but for a match that
    /// ends at <paramref name="end"/>: one cut short of the carriage return of the line ending
    /// it was found to end in, which stays in the file. The match goes in without it, as does a
    /// group of it that found it, and what comes after the match starts with it. .NET knows the
    /// match only as it was found, and put the carriage return in with each, before the one
    /// left in the file: ,(\s) made ;$1 ended a line with two.
    /// </summary>
    // Whether .NET can read what replaces. It throws at a $ followed by more digits than a
    // number can have, $99999999999, which names no group and so is as typed, as $5 is with no
    // fifth group: what replaces is then worked out here, which has it so.
    static bool Readable(Regex regex, string replacement)
    {
        try
        {
            regex.Replace("", replacement, 0);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal static string Expanded(Regex regex, Match match, string replacement, string text, int end)
    {
        var found = match.Index + match.Length;
        var builder = new StringBuilder(replacement.Length);

        // What a group found: one that ends where the match was found to end, ends where the
        // match now does.
        void AppendGroup(int number)
        {
            var group = match.Groups[number];
            var length = group.Length;
            if (group.Index + length == found)
            {
                length = Math.Max(0, length - (found - end));
            }

            builder.Append(text, group.Index, length);
        }

        for (var index = 0; index < replacement.Length; index++)
        {
            var character = replacement[index];
            if (character != '$' ||
                index + 1 == replacement.Length)
            {
                builder.Append(character);
                continue;
            }

            if (GroupAfter(regex, replacement.AsSpan(index + 1), out var named) is { } number)
            {
                AppendGroup(number);
                index += named;
                continue;
            }

            switch (replacement[index + 1])
            {
                case '$':
                    builder.Append('$');
                    break;
                case '&':
                    builder.Append(text, match.Index, end - match.Index);
                    break;
                case '`':
                    builder.Append(text, 0, match.Index);
                    break;
                case '\'':
                    builder.Append(text, end, text.Length - end);
                    break;
                case '_':
                    builder.Append(text);
                    break;
                case '+':
                    // The last of the pattern's groups, as .NET has it, whichever found anything.
                    AppendGroup(regex.GetGroupNumbers()[^1]);
                    break;
                default:
                    // Standing for nothing, it is as typed.
                    builder.Append('$');
                    continue;
            }

            index++;
        }

        return builder.ToString();
    }

    // The group a $ is followed by the number or name of, $1, ${1} or ${name}, and how many
    // characters say so. Null where they name no group of the pattern's, and the $ is as typed.
    static int? GroupAfter(Regex regex, CharSpan rest, out int length)
    {
        CharSpan name;
        if (rest.Length > 1 &&
            rest[0] == '{')
        {
            var close = rest.IndexOf('}');
            if (close < 0)
            {
                length = 0;
                return null;
            }

            name = rest[1..close];
            length = close + 1;
        }
        else
        {
            length = rest.IndexOfAnyExceptInRange('0', '9');
            if (length < 0)
            {
                length = rest.Length;
            }

            name = rest[..length];
        }

        int number;
        if (name.ContainsAnyExceptInRange('0', '9'))
        {
            number = regex.GroupNumberFromName(name.ToString());
        }
        else if (!int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out number))
        {
            return null;
        }

        if (number < 0 ||
            regex.GroupNameFromNumber(number).Length == 0)
        {
            return null;
        }

        return number;
    }

    // Which lines the matches are on, counted on from the last as they come in order: a match
    // is on the line its first character is on through the line its last is, a line's ending
    // being the line's, as Find Results shows them.
    sealed class LineCount(string text)
    {
        int line = 1;
        int counted;

        int LineAt(int position)
        {
            line += text.AsSpan(counted, position - counted).Count('\n');
            counted = position;
            return line;
        }

        public bool IsOnAny(int start, int length, IReadOnlySet<int>? lines)
        {
            if (lines == null)
            {
                return false;
            }

            var first = LineAt(start);
            var last = LineAt(start + Math.Max(0, length - 1));
            for (var number = first; number <= last; number++)
            {
                if (lines.Contains(number))
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// A regular expression's replacement with \n, \t, \r and \\ in it the characters they
    /// stand for, as VS Code reads them, where .NET's would leave them as typed: \n, and \r\n,
    /// as the line ending most of <paramref name="text"/>'s lines end with, so a line broken in
    /// a file whose lines end as Windows ends them ends as the rest do. A backslash before
    /// anything else is left as typed.
    /// </summary>
    internal static string Escaped(string replacement, string text)
    {
        if (!replacement.Contains('\\'))
        {
            return replacement;
        }

        string? ending = null;
        var builder = new StringBuilder(replacement.Length);
        for (var index = 0; index < replacement.Length; index++)
        {
            var character = replacement[index];
            if (character != '\\' ||
                index + 1 == replacement.Length)
            {
                builder.Append(character);
                continue;
            }

            switch (replacement[index + 1])
            {
                case 'n':
                    builder.Append(ending ??= LineEndingOf(text));
                    index++;
                    break;
                case 'r' when replacement.AsSpan(index + 2).StartsWith(@"\n"):
                    builder.Append(ending ??= LineEndingOf(text));
                    index += 3;
                    break;
                case 'r':
                    builder.Append('\r');
                    index++;
                    break;
                case 't':
                    builder.Append('\t');
                    index++;
                    break;
                case '\\':
                    builder.Append('\\');
                    index++;
                    break;
                default:
                    builder.Append(character);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// The line ending most of <paramref name="text"/>'s lines end with: a line feed, or a
    /// carriage return and a line feed, as Windows ends them, where as many end each way, or
    /// none end yet, as VS Code ends a new line on Windows.
    /// </summary>
    internal static string LineEndingOf(CharSpan text)
    {
        var windows = text.Count("\r\n");
        var lineFeeds = text.Count('\n') - windows;
        if (lineFeeds > windows)
        {
            return "\n";
        }

        return "\r\n";
    }

    /// <summary>
    /// <paramref name="replacement"/> in the case of <paramref name="match"/>: all capitals, all
    /// small, or a capital first; otherwise as typed.
    /// </summary>
    internal static string InCaseOf(string match, string replacement)
    {
        if (replacement.Length == 0 ||
            !match.Any(char.IsLetter))
        {
            return replacement;
        }

        if (!match.Any(char.IsLower))
        {
            return replacement.ToUpperInvariant();
        }

        if (!match.Any(char.IsUpper))
        {
            return replacement.ToLowerInvariant();
        }

        var first = match.First(char.IsLetter);
        var rest = match[(match.IndexOf(first) + 1)..];
        if (char.IsUpper(first) &&
            !rest.Any(char.IsUpper))
        {
            return char.ToUpperInvariant(replacement[0]) + replacement[1..];
        }

        return replacement;
    }

    // Truncated and written, rather than replaced by a new file, so it keeps its identity: hard
    // links, its attributes, and a program watching it. A write that fails once it is truncated,
    // on a disk that fills as what replaces is longer, or a share that drops, would leave it
    // short or empty, so what it was is written back. Should that fail too, the copy at wasKept
    // is all there is of it, and the failure ends saying where that is. Unbuffered, so a write
    // that fails throws here, not later as the file is closed.
    static void WriteInPlace(string path, byte[] bytes, byte[] was, string wasKept)
    {
        using var stream = new FileStream(path, FileMode.Truncate, FileAccess.Write, FileShare.Read, bufferSize: 0);
        try
        {
            Write(stream, bytes);
        }
        catch (Exception exception)
        {
            try
            {
                stream.Position = 0;
                stream.SetLength(0);
                Write(stream, was);
            }
            catch (Exception putBack)
            {
                throw new IOException($"{Describe(exception)} It couldn't be put back as it was either: what it was is kept in {wasKept}", putBack);
            }

            throw;
        }
    }

    /// <summary>
    /// Writes bytes to a file truncated for them: what it is to be, or, should that fail, what it
    /// was. Tests fail it, as a disk that fills or a share that drops would.
    /// </summary>
    internal static Action<FileStream, byte[]> Write = (stream, bytes) => stream.Write(bytes);

    /// <summary>
    /// Takes away what Replace kept more than a day ago: the undo history doesn't outlast Lode.
    /// </summary>
    public static void ClearOldTemp()
    {
        if (!Directory.Exists(TempRoot))
        {
            return;
        }

        var before = DateTime.UtcNow.AddDays(-1);
        try
        {
            foreach (var folder in Directory.EnumerateDirectories(TempRoot))
            {
                if (Directory.GetLastWriteTimeUtc(folder) < before)
                {
                    try
                    {
                        Directory.Delete(folder, true);
                    }
                    catch (Exception exception)
                        when (
                            exception is
                                IOException or
                                UnauthorizedAccessException)
                    {
                        // Left for the next start.
                    }
                }
            }
        }
        catch (Exception exception)
            when (
                exception is
                    IOException or
                    UnauthorizedAccessException)
        {
            // Left for the next start.
        }
    }

    /// <summary>
    /// What a Replace wrote, to take back and to write again. Undo puts back what each file was,
    /// where it is still what Replace wrote; Redo writes again what Replace wrote, where it is
    /// still what it was. A file changed since is left as it is, and said so. Each says whether
    /// any file was written, and what of the rest.
    /// </summary>
    public sealed class Replaced
    {
        IReadOnlyList<Written> files;

        internal Replaced(IReadOnlyList<Written> files) =>
            this.files = files;

        /// <summary>
        /// What it was, for the menus: "replace in 3 files".
        /// </summary>
        public string Name
        {
            get
            {
                if (files.Count == 1)
                {
                    return "replace in 1 file";
                }

                return $"replace in {files.Count:N0} files";
            }
        }

        public (bool Any, string? Failure) Undo() =>
            Put(write: _ => _.Before, isNow: _ => _.After, whenIs: _ => _.AfterHash);

        public (bool Any, string? Failure) Redo() =>
            Put(write: _ => _.After, isNow: _ => _.Before, whenIs: _ => _.BeforeHash);

        // isNow is the copy of what the file is, when it is still that: where it is kept, should
        // the write fail and putting it back fail too.
        (bool Any, string? Failure) Put(Func<Written, string> write, Func<Written, string> isNow, Func<Written, byte[]> whenIs)
        {
            var left = new List<string>();
            var done = 0;
            foreach (var file in files)
            {
                try
                {
                    var now = File.Exists(file.Path) ? File.ReadAllBytes(file.Path) : null;
                    if (now == null ||
                        !SHA256.HashData(now).AsSpan().SequenceEqual(whenIs(file)))
                    {
                        left.Add($"{file.Path} has changed since");
                        continue;
                    }

                    WriteInPlace(file.Path, File.ReadAllBytes(write(file)), now, isNow(file));
                    done++;
                }
                catch (Exception exception)
                    when (
                        exception is
                            IOException or
                            UnauthorizedAccessException or
                            SecurityException)
                {
                    left.Add($"{file.Path}: {exception.Message}");
                }
            }

            string? failure = null;
            if (left.Count > 0)
            {
                failure = $"Left as they are:\n{string.Join('\n', left)}";
            }

            return (done > 0, failure);
        }
    }

    /// <summary>
    /// What a Replace did, as the Actions panel says it: how many it replaced, in how many
    /// files, those it couldn't write, and each file with its count.
    /// </summary>
    public static ActionLog.Outcome Summary(Outcome done)
    {
        var occurrences = $"{done.Replaced:N0} occurrences";
        if (done.Replaced == 1)
        {
            occurrences = "1 occurrence";
        }

        var summary = $"Replaced {occurrences} in {done.Changed.Count:N0} files";
        if (done.Failed.Count > 0)
        {
            summary += $", {done.Failed.Count:N0} couldn't be written";
        }

        var details = new StringBuilder();
        foreach (var failure in done.Failed)
        {
            details.AppendLine($"Not written: {failure.Path}: {failure.Error}");
        }

        foreach (var file in done.Changed)
        {
            details.AppendLine($"{file.Path}: {file.MatchCount:N0}");
        }

        return new(done.Failed.Count == 0, summary, details.ToString().TrimEnd());
    }
}
