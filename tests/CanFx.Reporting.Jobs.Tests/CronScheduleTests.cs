// CronScheduleTests.cs: cron ifadesi ve sonraki çalışma zamanı (saat dilimi dahil).
namespace CanFx.Reporting.Jobs.Tests;

public sealed class CronScheduleTests
{
    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) => new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    [Fact]
    public void Weekdays_at_eight_skip_the_weekend()
    {
        CronSchedule cron = CronSchedule.Parse("0 8 * * 1-5");

        // 2026-11-20 cuma 09:00 → pazartesi 23 Kasım 08:00
        Assert.Equal(Utc(2026, 11, 23, 8, 0), cron.Next(Utc(2026, 11, 20, 9, 0), TimeZoneInfo.Utc));
        Assert.Equal(Utc(2026, 11, 20, 8, 0), cron.Next(Utc(2026, 11, 20, 7, 59), TimeZoneInfo.Utc));
    }

    [Fact]
    public void Steps_lists_and_ranges()
    {
        Assert.Equal(Utc(2026, 1, 1, 10, 15), CronSchedule.Parse("*/15 * * * *").Next(Utc(2026, 1, 1, 10, 0), TimeZoneInfo.Utc));
        Assert.Equal(Utc(2026, 1, 15, 0, 0), CronSchedule.Parse("0 0 1,15 * *").Next(Utc(2026, 1, 2, 0, 0), TimeZoneInfo.Utc));
        Assert.Equal(Utc(2026, 1, 1, 12, 0), CronSchedule.Parse("0 8-18/4 * * *").Next(Utc(2026, 1, 1, 8, 30), TimeZoneInfo.Utc));
        Assert.Equal(Utc(2026, 1, 4, 0, 0), CronSchedule.Parse("@weekly").Next(Utc(2026, 1, 1, 0, 0), TimeZoneInfo.Utc)); // pazar
        Assert.Equal(Utc(2026, 1, 4, 6, 0), CronSchedule.Parse("0 6 * * 7").Next(Utc(2026, 1, 1, 0, 0), TimeZoneInfo.Utc)); // 7 = pazar
    }

    [Fact]
    public void Time_zone_is_respected()
    {
        TimeZoneInfo istanbul = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul"); // UTC+3

        DateTimeOffset? next = CronSchedule.Parse("0 8 * * *").Next(Utc(2026, 6, 1, 6, 0), istanbul);

        Assert.Equal(Utc(2026, 6, 2, 5, 0), next!.Value.ToUniversalTime()); // İstanbul 09:00 geçti → ertesi gün 08:00 = 05:00 UTC
    }

    [Fact]
    public void Impossible_date_has_no_next_run()
    {
        Assert.Null(CronSchedule.Parse("0 0 30 2 *").Next(Utc(2026, 1, 1, 0, 0), TimeZoneInfo.Utc));
    }

    [Theory]
    [InlineData("")]
    [InlineData("* * * *")]
    [InlineData("60 * * * *")]
    [InlineData("* 24 * * *")]
    [InlineData("*/0 * * * *")]
    [InlineData("5-1 * * * *")]
    [InlineData("a * * * *")]
    public void Invalid_expressions_are_rejected(string expression)
    {
        Assert.Throws<ReportDefinitionException>(() => CronSchedule.Parse(expression));
        Assert.False(CronSchedule.TryParse(expression, out _));
    }
}
