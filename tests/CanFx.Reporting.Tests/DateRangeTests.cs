// DateRangeTests.cs: aralık parametresi (Range): hazır aralıklar, çevirme, ?ad_Start / ?ad_End, Between filtresi, denetim.
using System.Globalization;
using System.Text.Json;

namespace CanFx.Reporting.Tests;

public sealed class DateRangeTests
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private static readonly DateTime Today = new(2026, 11, 18); // çarşamba

    private static ReportEngineOptions Options() => new()
    {
        Culture = CultureInfo.GetCultureInfo("tr-TR"),
        TimeProvider = new FixedTime(new DateTimeOffset(Today.AddHours(10), TimeSpan.Zero)),
    };

    [Theory]
    [InlineData("Today", "2026-11-18", "2026-11-18")]
    [InlineData("yesterday", "2026-11-17", "2026-11-17")]
    [InlineData("ThisWeek", "2026-11-16", "2026-11-22")]
    [InlineData("LastWeek", "2026-11-09", "2026-11-15")]
    [InlineData("ThisMonth", "2026-11-01", "2026-11-30")]
    [InlineData("LastMonth", "2026-10-01", "2026-10-31")]
    [InlineData("ThisQuarter", "2026-10-01", "2026-12-31")]
    [InlineData("LastQuarter", "2026-07-01", "2026-09-30")]
    [InlineData("ThisYear", "2026-01-01", "2026-12-31")]
    [InlineData("LastYear", "2025-01-01", "2025-12-31")]
    [InlineData("Last7Days", "2026-11-12", "2026-11-18")]
    [InlineData("Last30Days", "2026-10-20", "2026-11-18")]
    [InlineData("MonthToDate", "2026-11-01", "2026-11-18")]
    [InlineData("YearToDate", "2026-01-01", "2026-11-18")]
    public void Presets_resolve_relative_to_today(string name, string start, string end)
    {
        Assert.True(ReportDateRange.TryResolve(name, Today, DayOfWeek.Monday, out DateTime from, out DateTime to));
        Assert.Equal(DateTime.Parse(start, CultureInfo.InvariantCulture), from);
        Assert.Equal(DateTime.Parse(end, CultureInfo.InvariantCulture), to);
    }

    [Fact]
    public void Unknown_preset_is_false()
    {
        Assert.False(ReportDateRange.TryResolve("NextCentury", Today, DayOfWeek.Monday, out _, out _));
    }

    [Fact]
    public void Range_accepts_arrays_objects_and_presets_and_ends_the_day()
    {
        var parameter = new ReportParameter("donem", ReportDataType.Date) { Range = true };

        var fromArray = (object?[])ReportParameterResolver.ConvertRange(parameter, new object?[] { "2026-01-01", "2026-01-31" }, Today, DayOfWeek.Monday)!;
        Assert.Equal(new DateTime(2026, 1, 1), fromArray[0]);
        Assert.Equal(new DateTime(2026, 2, 1).AddTicks(-1), fromArray[1]);

        JsonElement json = JsonDocument.Parse("""{"Start": "2026-03-01", "end": "2026-03-02"}""").RootElement;
        var fromJson = (object?[])ReportParameterResolver.ConvertRange(parameter, json, Today, DayOfWeek.Monday)!;
        Assert.Equal(new DateTime(2026, 3, 1), fromJson[0]);

        var fromPreset = (object?[])ReportParameterResolver.ConvertRange(parameter, "LastMonth", Today, DayOfWeek.Monday)!;
        Assert.Equal(new DateTime(2026, 10, 1), fromPreset[0]);
        Assert.Equal(new DateTime(2026, 11, 1).AddTicks(-1), fromPreset[1]);

        Assert.Null(ReportParameterResolver.ConvertRange(parameter, new object?[] { null, null }, Today, DayOfWeek.Monday));
        Assert.Throws<ReportDefinitionException>(() => ReportParameterResolver.ConvertRange(parameter, new object?[] { "2026-02-01", "2026-01-01" }, Today, DayOfWeek.Monday));
        Assert.Throws<ReportDefinitionException>(() => ReportParameterResolver.ConvertRange(parameter, new object?[] { "2026-02-01", null }, Today, DayOfWeek.Monday));
        Assert.Throws<ReportDefinitionException>(() => ReportParameterResolver.ConvertRange(parameter, "Sometime", Today, DayOfWeek.Monday));
    }

    [Fact]
    public async Task Resolve_uses_the_default_preset_and_exposes_the_ends()
    {
        var definition = new ReportDefinition
        {
            Parameters = { new ReportParameter("donem", ReportDataType.Date) { Range = true, DefaultRange = "ThisMonth" } },
        };

        Dictionary<string, object?> values = await ReportParameterResolver.ResolveAsync(definition, null, Options(), null, lenient: false, CancellationToken.None);
        Dictionary<string, ReportParameterBinding> bindings = ReportParameterResolver.Bindings(definition.Parameters, values);

        Assert.Equal(new DateTime(2026, 11, 1), bindings["donem_Start"].Value);
        Assert.Equal(new DateTime(2026, 12, 1).AddTicks(-1), bindings["donem_End"].Value);

        ReportExpression expression = ReportExpression.Parse("[d] between (?donem_Start, ?donem_End)", new ReportExpressionScope(name => name == "d" ? 0 : -1) { Parameters = bindings });
        Assert.Equal(true, expression.Evaluate([new DateTime(2026, 11, 30, 18, 0, 0)]));
        Assert.Equal(false, expression.Evaluate([new DateTime(2026, 12, 1)]));
    }

    [Fact]
    public async Task Supplied_preset_name_wins()
    {
        var definition = new ReportDefinition
        {
            Parameters = { new ReportParameter("donem", ReportDataType.Date) { Range = true, DefaultRange = "ThisMonth" } },
        };

        Dictionary<string, object?> values = await ReportParameterResolver.ResolveAsync(
            definition, new Dictionary<string, object?> { ["donem"] = "LastYear" }, Options(), null, lenient: false, CancellationToken.None);

        Assert.Equal(new DateTime(2025, 1, 1), ((object?[])values["donem"]!)[0]);
    }

    [Fact]
    public void Validate_reports_bad_range_settings()
    {
        var definition = new ReportDefinition
        {
            Parameters =
            {
                new ReportParameter("a", ReportDataType.String) { Range = true },
                new ReportParameter("b", ReportDataType.Date) { Range = true, DefaultRange = "Someday" },
                new ReportParameter("c", ReportDataType.Date) { DefaultRange = "ThisMonth" },
                new ReportParameter("d", ReportDataType.Date) { Range = true, MultiValue = true },
            },
        };

        IReadOnlyList<string> errors = definition.Validate([]);

        Assert.Contains(errors, e => e.Contains("'a'", StringComparison.Ordinal) && e.Contains("tarih ya da sayı", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Someday", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'c'", StringComparison.Ordinal) && e.Contains("DefaultRange", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'d'", StringComparison.Ordinal) && e.Contains("çok değerli", StringComparison.Ordinal));
    }
}
