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
    public async Task Modified()
    {
        var britain = CultureInfo.GetCultureInfo("en-GB");
        await Assert.That(Formatting.Modified(new(2026, 11, 1, 13, 11, 0), britain)).IsEqualTo("01/11/2026 01:11pm");
        await Assert.That(Formatting.Modified(new(2026, 3, 27, 7, 26, 0), britain)).IsEqualTo("27/03/2026 07:26am");
        await Assert.That(Formatting.Modified(new(2026, 12, 31, 0, 5, 0), britain)).IsEqualTo("31/12/2026 12:05am");
        await Assert.That(Formatting.Modified(new(2026, 6, 15, 12, 0, 0), britain)).IsEqualTo("15/06/2026 12:00pm");
    }

    // The date in the order, and with the separators, the region writes it, as Explorer's
    // column has it, so the 3rd of April doesn't read as the 4th of March in the United States;
    // the day and month in two digits, so the dates line up, and the year in full, where the
    // region has them shorter.
    [Test]
    public async Task ModifiedFollowsTheRegion()
    {
        var shortYear = (CultureInfo) CultureInfo.GetCultureInfo("en-US").Clone();
        shortYear.DateTimeFormat.ShortDatePattern = "M/d/yy";
        var quoted = (CultureInfo) CultureInfo.GetCultureInfo("en-GB").Clone();
        quoted.DateTimeFormat.ShortDatePattern = "dd MMM 'yy' yy";
        var when = new DateTime(2026, 4, 3, 14, 5, 0);

        await Assert.That(Formatting.Modified(when, CultureInfo.GetCultureInfo("en-US"))).IsEqualTo("04/03/2026 02:05pm");
        await Assert.That(Formatting.Modified(when, CultureInfo.GetCultureInfo("en-AU"))).IsEqualTo("03/04/2026 02:05pm");
        await Assert.That(Formatting.Modified(when, CultureInfo.GetCultureInfo("en-GB"))).IsEqualTo("03/04/2026 02:05pm");
        await Assert.That(Formatting.Modified(when, CultureInfo.GetCultureInfo("de-DE"))).IsEqualTo("03.04.2026 02:05pm");
        await Assert.That(Formatting.Modified(when, shortYear)).IsEqualTo("04/03/2026 02:05pm");
        await Assert.That(Formatting.Modified(when, quoted)).IsEqualTo("03 Apr yy 2026 02:05pm");
    }

    // A commit's date and time, or a stash's, or a branch's last commit's, where the user is, as
    // the Date modified column says a file's, rather than how long ago, which a list couldn't be
    // scanned for a date by: already the 27th in Sydney, still the 26th in UTC.
    [Test]
    public async Task DateAndTime()
    {
        var when = new DateTimeOffset(2026, 10, 26, 16, 41, 0, TimeSpan.Zero);
        var sydney = TimeZoneInfo.FindSystemTimeZoneById("AUS Eastern Standard Time");

        await Assert.That(Formatting.DateAndTime(when, sydney)).IsEqualTo("27/10/2026 03:41am");
        await Assert.That(Formatting.DateAndTime(when, TimeZoneInfo.Utc)).IsEqualTo("26/10/2026 04:41pm");
        await Assert.That(Formatting.Date(when, sydney)).IsEqualTo("27/10/2026");
        await Assert.That(Formatting.Date(when, TimeZoneInfo.Utc)).IsEqualTo("26/10/2026");
    }

    // The largest whole unit, in words, one without an s. Under a minute, or later than now, is
    // just now. A month is a calendar month, the day of the month reached.
    [Test]
    public async Task Age()
    {
        var now = new DateTime(2026, 12, 3, 15, 30, 0);
        await Assert.That(Formatting.Age(now.AddSeconds(-30), now)).IsEqualTo("just now");
        await Assert.That(Formatting.Age(now.AddMinutes(5), now)).IsEqualTo("just now");
        await Assert.That(Formatting.Age(now.AddMinutes(-1), now)).IsEqualTo("1 min");
        await Assert.That(Formatting.Age(now.AddMinutes(-59), now)).IsEqualTo("59 min");
        await Assert.That(Formatting.Age(now.AddHours(-1), now)).IsEqualTo("1 hour");
        await Assert.That(Formatting.Age(now.AddHours(-23), now)).IsEqualTo("23 hours");
        await Assert.That(Formatting.Age(now.AddDays(-1), now)).IsEqualTo("1 day");
        await Assert.That(Formatting.Age(now.AddDays(-29), now)).IsEqualTo("29 days");
        await Assert.That(Formatting.Age(now.AddDays(-30), now)).IsEqualTo("1 month");
        await Assert.That(Formatting.Age(now.AddMonths(-1), now)).IsEqualTo("1 month");
        await Assert.That(Formatting.Age(now.AddMonths(-11), now)).IsEqualTo("11 months");
        await Assert.That(Formatting.Age(now.AddMonths(-12).AddDays(1), now)).IsEqualTo("11 months");
        await Assert.That(Formatting.Age(now.AddYears(-1), now)).IsEqualTo("1 year");
        await Assert.That(Formatting.Age(now.AddYears(-3).AddMonths(-5), now)).IsEqualTo("3 years");
    }
}
