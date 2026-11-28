// RunningTotalTests.cs: yürüyen toplamlar (RunningSum, RunningCount ...) ve PercentOfTotal; grup ve rapor kapsamı.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class RunningTotalTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 10m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 30m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static List<string> Texts(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales)).Pages.SelectMany(p => p.Elements).OfType<PrintedText>()
            .Select(t => string.Join(" ", t.Lines)).ToList();

    private static ReportDocument Grouped(string detail, string? footer = null) => new()
    {
        Groups = { new ReportGroup("[category]") { Footer = footer is null ? null : new ReportBand { Height = 6, Items = [new TextItem { Text = footer, Width = 60 }] } } },
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = detail, Width = 60 }] },
    };

    [Fact]
    public void RunningSum_restarts_per_group_by_default()
    {
        Assert.Equal(["10", "40", "60"], Texts(Grouped("{RunningSum([amount])}")));
    }

    [Fact]
    public void Report_scope_runs_across_groups()
    {
        Assert.Equal(["10", "40", "100"], Texts(Grouped("{RunningSum([amount], 'Report')}")));
        Assert.Equal(["1", "2", "3"], Texts(Grouped("{RunningCount('report')}")));
    }

    [Fact]
    public void Group_footer_shows_the_running_total_up_to_the_group()
    {
        List<string> texts = Texts(Grouped("{[product]}", "Kümülatif: {RunningSum([amount], 'Report')}"));

        Assert.Equal(["Çay", "Kahve", "Kümülatif: 40", "Lokum", "Kümülatif: 100"], texts);
    }

    [Fact]
    public void Running_min_max_avg()
    {
        Assert.Equal(["10 10 10", "10 30 20", "60 60 60"], Texts(Grouped("{RunningMin([amount])} {RunningMax([amount])} {RunningAvg([amount])}")));
    }

    [Fact]
    public void PercentOfTotal_divides_by_the_scope_total()
    {
        Assert.Equal(["%25", "%75", "%100"], Texts(Grouped("{PercentOfTotal([amount]):P0}")));
        Assert.Equal(["%10", "%30", "%60"], Texts(Grouped("{PercentOfTotal([amount], 'Report'):P0}")));
    }

    [Fact]
    public void Bad_scope_and_missing_value_are_errors()
    {
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(Grouped("{RunningSum([amount], 'Page')} {RunningSum()} {PercentOfTotal([product])}"), ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.Contains("'Page'", StringComparison.Ordinal));
    }
}
