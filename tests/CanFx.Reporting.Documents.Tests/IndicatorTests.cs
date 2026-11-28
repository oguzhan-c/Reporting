// IndicatorTests.cs: sparkline (dizi alanı ve kapsamın satırları, görünümler, vurgular) ve gauge (yay, çubuk, hedef, aralık).
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class IndicatorTests
{
    private sealed record Product(string Name, decimal[] Monthly, decimal Amount);

    private static readonly Product[] Products =
    [
        new("Çay", [3m, 5m, -2m, 8m], 30m),
        new("Kahve", [1m, 2m, 3m], 70m),
    ];

    private static PrintedPage Page(ReportDocument document) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Products)).Pages);

    [Fact]
    public void Sparkline_uses_the_row_array()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 8, Items = [new SparklineItem { Value = "[monthly]", Width = 30, Height = 6 }] },
        };

        PrintedPage page = Page(document);

        List<PrintedPath> lines = page.Elements.OfType<PrintedPath>().ToList();
        Assert.Equal([4, 3], lines.Select(l => l.Points.Count));
        Assert.Equal(3, page.Elements.OfType<PrintedRectangle>().Count()); // son noktalar (2) + eksi nokta (1)
    }

    [Fact]
    public void Sparkline_bars_over_the_scope_rows()
    {
        var document = new ReportDocument
        {
            ReportFooter = new ReportBand { Height = 8, Items = [new SparklineItem { Value = "[amount]", View = SparklineView.Bar, Width = 30, Height = 6 }] },
        };

        List<PrintedRectangle> bars = Page(document).Elements.OfType<PrintedRectangle>().ToList();

        Assert.Equal(2, bars.Count);
        Assert.True(bars[1].Height > bars[0].Height * 2); // 70 / 30
    }

    [Fact]
    public void Gauge_draws_value_target_ranges_and_text()
    {
        var gauge = new GaugeItem
        {
            Value = "Sum([amount])",
            Target = "90",
            Maximum = 120,
            Ranges = [new GaugeRange(0, 60, "#E04B4B"), new GaugeRange(60, 120, "#3BB273")],
            Width = 40,
            Height = 25,
        };
        PrintedPage circular = Page(new ReportDocument { ReportFooter = new ReportBand { Height = 30, Items = [gauge] } });

        Assert.Equal(["100"], circular.Elements.OfType<PrintedText>().Single().Lines);
        Assert.Equal(4, circular.Elements.OfType<PrintedPath>().Count()); // zemin + 2 aralık + değer
        Assert.Equal(2, circular.Elements.OfType<PrintedLine>().Count()); // ibre + hedef

        PrintedPage linear = Page(new ReportDocument { ReportFooter = new ReportBand { Height = 30, Items = [gauge with { Kind = GaugeKind.Linear }] } });
        List<PrintedRectangle> rects = linear.Elements.OfType<PrintedRectangle>().ToList();
        Assert.Equal(4, rects.Count); // zemin + 2 aralık + değer
        Assert.Equal(rects[0].Width * 100 / 120, rects[3].Width, 3);
    }

    [Fact]
    public void Validate_checks_gauge_bounds()
    {
        var document = new ReportDocument { Detail = new ReportBand { Items = [new GaugeItem { Minimum = 10, Maximum = 5 }, new SparklineItem { Value = "[nope]" }] } };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Products).Fields);

        Assert.Contains(errors, e => e.Contains("Maximum", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[1].Value", StringComparison.Ordinal));
    }
}
