// FunctionLibraryTests.cs: P2 fonksiyonları: saat/dakika ekleme, göreli tarih, matematik, metin, renk, çevirme.
using System.Globalization;

namespace CanFx.Reporting.Tests;

public sealed class FunctionLibraryTests
{
    private sealed class FixedTime(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly DateTime Now = new(2026, 11, 18, 10, 30, 0); // çarşamba

    private static object? Eval(string text, object? d = null, object? s = null)
    {
        var scope = new ReportExpressionScope(name => name switch { "d" => 0, "s" => 1, _ => -1 }) { Culture = CultureInfo.GetCultureInfo("tr-TR") };
        return ReportExpression.Parse(text, scope).Evaluate([d, s], new FixedTime(Now));
    }

    [Fact]
    public void Time_parts_and_arithmetic()
    {
        Assert.Equal(new DateTime(2026, 11, 18, 12, 30, 0), Eval("AddHours([d], 2)", Now));
        Assert.Equal(new DateTime(2026, 11, 18, 10, 45, 0), Eval("AddMinutes([d], 15)", Now));
        Assert.Equal(new DateTime(2026, 11, 18, 10, 30, 5), Eval("AddSeconds([d], 5)", Now));
        Assert.Equal(30m, Eval("Minute([d])", Now));
        Assert.Equal(26m, Eval("DateDiffHour([d], AddHours([d], 26))", Now));
        Assert.Equal(90m, Eval("DateDiffMinute([d], AddMinutes([d], 90))", Now));
    }

    [Theory]
    [InlineData("IsToday", "2026-11-18", true)]
    [InlineData("IsYesterday", "2026-11-17", true)]
    [InlineData("IsTomorrow", "2026-11-19", true)]
    [InlineData("IsThisWeek", "2026-11-16", true)]
    [InlineData("IsThisWeek", "2026-11-15", false)]
    [InlineData("IsLastWeek", "2026-11-15", true)]
    [InlineData("IsNextWeek", "2026-11-23", true)]
    [InlineData("IsThisMonth", "2026-11-30", true)]
    [InlineData("IsLastMonth", "2026-10-01", true)]
    [InlineData("IsNextMonth", "2026-12-31", true)]
    [InlineData("IsThisQuarter", "2026-10-05", true)]
    [InlineData("IsLastQuarter", "2026-09-30", true)]
    [InlineData("IsThisYear", "2026-01-01", true)]
    [InlineData("IsLastYear", "2025-06-01", true)]
    [InlineData("IsNextYear", "2027-06-01", true)]
    [InlineData("IsYearToDate", "2026-11-19", false)]
    [InlineData("IsMonthToDate", "2026-11-02", true)]
    [InlineData("IsBeyondThisYear", "2027-01-01", true)]
    [InlineData("IsPriorYear", "2024-12-31", true)]
    [InlineData("IsPriorYear", "2025-01-01", false)]
    public void Relative_dates_follow_today(string function, string date, bool expected) =>
        Assert.Equal(expected, Eval($"{function}([d])", DateTime.Parse(date, CultureInfo.InvariantCulture).AddHours(15)));

    [Fact]
    public void Relative_date_of_null_is_null() => Assert.Null(Eval("IsThisMonth([d])"));

    [Fact]
    public void Math_functions()
    {
        Assert.Equal(-1m, Eval("Sign(-3)"));
        Assert.Equal(2m, Eval("Log(100, 10)"));
        Assert.Equal(3m, Eval("Log10(1000)"));
        Assert.Null(Eval("Log(0)"));
        Assert.Equal(0m, Eval("Round(Sin(0), 6)"));
        Assert.Equal(1m, Eval("Round(Cos(0), 6)"));
        Assert.Equal(0.785398m, Eval("Round(Atan2(1, 1), 6)"));
    }

    [Fact]
    public void Text_functions()
    {
        Assert.Equal(true, Eval("IsNullOrEmpty([s])", s: ""));
        Assert.Equal(false, Eval("IsNullOrEmpty([s])", s: "a"));
        Assert.Equal(2m, Eval("CharIndex('c', 'abc')"));
        Assert.Equal(-1m, Eval("CharIndex('x', 'abc')"));
        Assert.Equal("abXc", Eval("Insert('abc', 2, 'X')"));
        Assert.Equal("ac", Eval("Remove('abc', 1, 1)"));
        Assert.Equal("00042", Eval("PadLeft('42', 5, '0')"));
        Assert.Equal("ab  ", Eval("PadRight('ab', 4)"));
        Assert.Equal(65m, Eval("Ascii('A')"));
        Assert.Equal("A", Eval("Char(65)"));
    }

    [Fact]
    public void Colors_and_conversions()
    {
        Assert.Equal("#FF8000", Eval("Argb(255, 128, 0)"));
        Assert.Equal("#0A0B0C", Eval("Argb(128, 10, 11, 12)"));
        Assert.Equal(12.5m, Eval("ToNumber('12.5')"));
        Assert.Equal(1234.5m, Eval("ToNumber('1.234,5')"));
        Assert.Null(Eval("ToNumber('abc')"));
        Assert.Equal(new DateTime(2026, 1, 31), Eval("ToDate('2026-01-31')"));
    }
}
