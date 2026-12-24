static class Formatting
{
    static string[] units = ["bytes", "KB", "MB", "GB", "TB", "PB"];

    public static string Kilobytes(long bytes) =>
        $"{(bytes + 1023) / 1024:N0} KB";

    /// <summary>
    /// The culture whose short date the Date modified column follows: the user's, as Windows'
    /// region settings have it. Tests pin it.
    /// </summary>
    internal static Func<CultureInfo> DateCulture { get; set; } = () => CultureInfo.CurrentCulture;

    /// <summary>
    /// When a file or folder was last changed, as the Date modified column shows it: the date in
    /// the order the region writes it, its day and month in two digits and its year in full, then
    /// the time on a twelve-hour clock: "01/11/2026 01:11pm" in Britain, "11/01/2026 01:11pm" in
    /// the United States, "03/12/2026 08:59pm" in Australia, which writes "3/12/2026". The time
    /// is the same whatever the culture, which would otherwise have a space before a capital PM.
    /// </summary>
    public static string Modified(DateTime when) =>
        Modified(when, DateCulture());

    /// <summary>
    /// As <see cref="Modified(DateTime)"/>, with the date as <paramref name="culture"/> writes it.
    /// </summary>
    internal static string Modified(DateTime when, CultureInfo culture)
    {
        var date = when.ToString(DateFormat(culture), culture);
        var time = when.ToString("hh:mm", CultureInfo.InvariantCulture);
        if (when.Hour < 12)
        {
            return $"{date} {time}am";
        }

        return $"{date} {time}pm";
    }

    /// <summary>
    /// When a commit was made, or a stash, or a branch last committed to, as History, Stashed
    /// changes and the branches say it: its date and time in <paramref name="zone"/>, as the Date
    /// modified column says a file's, "27/10/2026 03:41pm", rather than how long ago, "1 month",
    /// which a list could not be scanned for a date by.
    /// </summary>
    public static string DateAndTime(DateTimeOffset when, TimeZoneInfo zone) =>
        Modified(TimeZoneInfo.ConvertTime(when, zone).DateTime);

    /// <summary>
    /// As <see cref="DateAndTime"/>, the date alone, "27/10/2026": where a row hasn't room for
    /// the time too, a stash's, whose tooltip has it.
    /// </summary>
    public static string Date(DateTimeOffset when, TimeZoneInfo zone)
    {
        var culture = DateCulture();
        return TimeZoneInfo.ConvertTime(when, zone).DateTime.ToString(DateFormat(culture), culture);
    }

    /// <summary>
    /// How long ago a file or folder was last changed, as the Age column shows it: the largest
    /// whole unit, in words, "5 min", "3 hours", "2 days", "4 months", "1 year". Under a
    /// minute, or later than now, a clock set wrong say, is "just now".
    /// </summary>
    public static string Age(DateTime when) =>
        Age(when, DateTime.Now);

    /// <summary>
    /// As <see cref="Age(DateTime)"/>, as of <paramref name="now"/>.
    /// </summary>
    internal static string Age(DateTime when, DateTime now)
    {
        var elapsed = now - when;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return "just now";
        }

        if (elapsed < TimeSpan.FromHours(1))
        {
            // "min" for one minute or many, as "5 min" reads, rather than "5 mins".
            return $"{(int) elapsed.TotalMinutes} min";
        }

        if (elapsed < TimeSpan.FromDays(1))
        {
            return Count((int) elapsed.TotalHours, "hour");
        }

        if (elapsed < TimeSpan.FromDays(30))
        {
            return Count((int) elapsed.TotalDays, "day");
        }

        // Calendar months, less one where the day of the month is not yet reached: the 31st of
        // January to the 28th of February is not a month.
        var months = (now.Year - when.Year) * 12 + now.Month - when.Month;
        if (now.AddMonths(-months) < when)
        {
            months--;
        }

        // Thirty days or more, yet the day of the month not reached: still a month, rather than
        // back to days.
        months = Math.Max(months, 1);
        if (months < 12)
        {
            return Count(months, "month");
        }

        return Count(months / 12, "year");
    }

    static string Count(int count, string unit)
    {
        if (count == 1)
        {
            return $"1 {unit}";
        }

        return $"{count} {unit}s";
    }

    // A culture's short date, with the day and month in two digits and the year in four, so the
    // column's dates line up, kept for the culture
    // asked for last, as the column asks for every row's.
    sealed record DateFormatOf(CultureInfo Culture, string Format);

    static DateFormatOf? lastDateFormat;

    static string DateFormat(CultureInfo culture)
    {
        if (lastDateFormat is { } last &&
            ReferenceEquals(last.Culture, culture))
        {
            return last.Format;
        }

        var format = Padded(culture.DateTimeFormat.ShortDatePattern);
        lastDateFormat = new(culture, format);
        return format;
    }

    // A date pattern with each run of y, the year in however many digits, as yyyy, and a lone d
    // or M, the day or month in one digit where it can be, as dd or MM, leaving the day's and
    // month's names, ddd and MMM and longer, and what is quoted, or escaped, as they are.
    internal static string Padded(string pattern)
    {
        var full = new StringBuilder(pattern.Length + 2);
        var quote = '\0';
        for (var i = 0; i < pattern.Length; i++)
        {
            var character = pattern[i];
            if (quote != '\0')
            {
                full.Append(character);
                if (character == quote)
                {
                    quote = '\0';
                }

                continue;
            }

            switch (character)
            {
                case '\'' or '"':
                    quote = character;
                    full.Append(character);
                    break;
                case '\\' when i + 1 < pattern.Length:
                    full.Append(character).Append(pattern[++i]);
                    break;
                case 'y':
                    while (i + 1 < pattern.Length &&
                           pattern[i + 1] == 'y')
                    {
                        i++;
                    }

                    full.Append("yyyy");
                    break;
                case 'd' or 'M':
                    var run = 1;
                    while (i + 1 < pattern.Length &&
                           pattern[i + 1] == character)
                    {
                        i++;
                        run++;
                    }

                    full.Append(character, Math.Max(run, 2));
                    break;
                default:
                    full.Append(character);
                    break;
            }
        }

        return full.ToString();
    }

    public static string Size(long bytes)
    {
        if (bytes == 1)
        {
            return "1 byte";
        }

        if (bytes < 1024)
        {
            return $"{bytes:N0} bytes";
        }

        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        // What rounds to 1,024 of a unit is one of the next: a byte under a megabyte is 1.00 MB,
        // not 1,024 KB.
        if (value >= 1023.5 &&
            unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        var format = value >= 100 ? "N0" : value >= 10 ? "N1" : "N2";
        return $"{value.ToString(format)} {units[unit]}";
    }
}
