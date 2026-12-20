public class FormattingTests
{
    static readonly long[] sizes =
    [
        0,
        1,
        1_023,
        1_024,
        1_025,
        10_240,
        150_000,
        1_048_576,
        1_500_000,
        123_456_789,
        1_073_741_824,
        500_107_862_016,
        2_000_398_934_016
    ];

    // Just under a megabyte is 1.00 MB, as Explorer rounds it up to the next unit: rounded to
    // a whole number of kilobytes it was 1,024 KB, which is no size. And so under each unit.
    [Test]
    [Arguments(1024L * 1024 - 1, "1.00 MB")]
    [Arguments(1024L * 1024 - 600, "1,023 KB")]
    [Arguments(1024L * 1024 * 1024 - 1, "1.00 GB")]
    [Arguments(1024L * 1024, "1.00 MB")]
    public async Task ASizeJustUnderAUnitIsOneOfIt(long bytes, string size) =>
        await Assert.That(Formatting.Size(bytes)).IsEqualTo(size);

    [Test]
    public Task Size() =>
        Verify(sizes.Select(_ => $"{_:N0} = {Formatting.Size(_)}"))
            .Snapshot(
                """
                [
                  0 = 0 bytes,
                  1 = 1 byte,
                  1,023 = 1,023 bytes,
                  1,024 = 1.00 KB,
                  1,025 = 1.00 KB,
                  10,240 = 10.0 KB,
                  150,000 = 146 KB,
                  1,048,576 = 1.00 MB,
                  1,500,000 = 1.43 MB,
                  123,456,789 = 118 MB,
                  1,073,741,824 = 1.00 GB,
                  500,107,862,016 = 466 GB,
                  2,000,398,934,016 = 1.82 TB
                ]
                """);

    [Test]
    public Task Kilobytes() =>
        Verify(sizes.Select(_ => $"{_:N0} = {Formatting.Kilobytes(_)}"))
            .Snapshot(
                """
                [
                  0 = 0 KB,
                  1 = 1 KB,
                  1,023 = 1 KB,
                  1,024 = 1 KB,
                  1,025 = 2 KB,
                  10,240 = 10 KB,
                  150,000 = 147 KB,
                  1,048,576 = 1,024 KB,
                  1,500,000 = 1,465 KB,
                  123,456,789 = 120,564 KB,
                  1,073,741,824 = 1,048,576 KB,
                  500,107,862,016 = 488,386,584 KB,
                  2,000,398,934,016 = 1,953,514,584 KB
                ]
                """);

    // Midnight and noon, a morning and an afternoon, each hour in two digits, am and pm in
    // lower case right after it, whatever the culture.
    [Test]
    public Task Modified()
    {
        var britain = CultureInfo.GetCultureInfo("en-GB");
        DateTime[] times =
        [
            new(2026, 11, 1, 13, 11, 0),
            new(2026, 3, 27, 7, 26, 0),
            new(2026, 12, 31, 0, 5, 0),
            new(2026, 6, 15, 12, 0, 0)
        ];

        return Verify(times.ToDictionary(_ => _.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), _ => Formatting.Modified(_, britain)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  2026-11-01 13:11: 01/11/2026 01:11pm,
                  2026-03-27 07:26: 27/03/2026 07:26am,
                  2026-12-31 00:05: 31/12/2026 12:05am,
                  2026-06-15 12:00: 15/06/2026 12:00pm
                }
                """);
    }

    // The date in the order, and with the separators, the region writes it, as Explorer's
    // column has it, so the 3rd of April doesn't read as the 4th of March in the United States;
    // the day and month in two digits, so the dates line up, and the year in full, where the
    // region has them shorter.
    [Test]
    public Task ModifiedFollowsTheRegion()
    {
        var shortYear = (CultureInfo) CultureInfo.GetCultureInfo("en-US").Clone();
        shortYear.DateTimeFormat.ShortDatePattern = "M/d/yy";
        var quoted = (CultureInfo) CultureInfo.GetCultureInfo("en-GB").Clone();
        quoted.DateTimeFormat.ShortDatePattern = "dd MMM 'yy' yy";
        var when = new DateTime(2026, 4, 3, 14, 5, 0);
        (string Region, CultureInfo Culture)[] regions =
        [
            ("en-US", CultureInfo.GetCultureInfo("en-US")),
            ("en-AU", CultureInfo.GetCultureInfo("en-AU")),
            ("en-GB", CultureInfo.GetCultureInfo("en-GB")),
            ("de-DE", CultureInfo.GetCultureInfo("de-DE")),
            ("en-US, as M/d/yy", shortYear),
            ("en-GB, as dd MMM 'yy' yy", quoted)
        ];

        return Verify(regions.ToDictionary(_ => _.Region, _ => Formatting.Modified(when, _.Culture)))
            .Snapshot(
                """
                {
                  de-DE: 03.04.2026 02:05pm,
                  en-AU: 03/04/2026 02:05pm,
                  en-GB: 03/04/2026 02:05pm,
                  en-GB, as dd MMM 'yy' yy: 03 Apr yy 2026 02:05pm,
                  en-US: 04/03/2026 02:05pm,
                  en-US, as M/d/yy: 04/03/2026 02:05pm
                }
                """);
    }

    // A commit's date and time, or a stash's, or a branch's last commit's, where the user is, as
    // the Date modified column says a file's, rather than how long ago, which a list couldn't be
    // scanned for a date by: already the 27th in Sydney, still the 26th in UTC.
    [Test]
    public Task DateAndTime()
    {
        var when = new DateTimeOffset(2026, 10, 26, 16, 41, 0, TimeSpan.Zero);
        TimeZoneInfo[] zones =
        [
            TimeZoneInfo.FindSystemTimeZoneById("AUS Eastern Standard Time"),
            TimeZoneInfo.Utc
        ];

        return Verify(
                zones.ToDictionary(
                    _ => _.Id,
                    _ => new
                    {
                        dateAndTime = Formatting.DateAndTime(when, _),
                        date = Formatting.Date(when, _)
                    }))
            .Snapshot(
                """
                {
                  AUS Eastern Standard Time: {
                    dateAndTime: 27/10/2026 03:41am,
                    date: 27/10/2026
                  },
                  UTC: {
                    dateAndTime: 26/10/2026 04:41pm,
                    date: 26/10/2026
                  }
                }
                """);
    }

    // The largest whole unit, in words, one without an s. Under a minute, or later than now, is
    // just now. A month is a calendar month, the day of the month reached.
    [Test]
    public Task Age()
    {
        var now = new DateTime(2026, 12, 3, 15, 30, 0);
        (string Ago, DateTime When)[] ages =
        [
            ("30 seconds ago", now.AddSeconds(-30)),
            ("5 minutes from now", now.AddMinutes(5)),
            ("a minute ago", now.AddMinutes(-1)),
            ("59 minutes ago", now.AddMinutes(-59)),
            ("an hour ago", now.AddHours(-1)),
            ("23 hours ago", now.AddHours(-23)),
            ("a day ago", now.AddDays(-1)),
            ("29 days ago", now.AddDays(-29)),
            ("30 days ago", now.AddDays(-30)),
            ("a month ago", now.AddMonths(-1)),
            ("11 months ago", now.AddMonths(-11)),
            ("a day short of 12 months ago", now.AddMonths(-12).AddDays(1)),
            ("a year ago", now.AddYears(-1)),
            ("3 years and 5 months ago", now.AddYears(-3).AddMonths(-5))
        ];

        return Verify(ages.ToDictionary(_ => _.Ago, _ => Formatting.Age(_.When, now)))
            .DontSortDictionaries()
            .Snapshot(
                """
                {
                  30 seconds ago: just now,
                  5 minutes from now: just now,
                  a minute ago: 1 min,
                  59 minutes ago: 59 min,
                  an hour ago: 1 hour,
                  23 hours ago: 23 hours,
                  a day ago: 1 day,
                  29 days ago: 29 days,
                  30 days ago: 1 month,
                  a month ago: 1 month,
                  11 months ago: 11 months,
                  a day short of 12 months ago: 11 months,
                  a year ago: 1 year,
                  3 years and 5 months ago: 3 years
                }
                """);
    }
}
