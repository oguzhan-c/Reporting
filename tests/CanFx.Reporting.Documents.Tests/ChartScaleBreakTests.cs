// ChartScaleBreakTests.cs: değer ekseni kırılmaları: elle ve otomatik, parça başına tikler, kırılma işareti, doğrulama.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartScaleBreakTests
{
    private sealed record Sale(string Region, decimal Amount);

    private static readonly Sale[] Sales = [new("Ege", 5m), new("Marmara", 8m), new("Akdeniz", 10m), new("Karadeniz", 1000m)];

    private static List<PrintedElement> Elements(ChartItem chart) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { ReportFooter = new ReportBand { Height = 130, Items = [chart with { Width = 200, Height = 120 }] } }, ReportDataSet.From(Sales)).Pages)
            .Elements.ToList();

    private static ChartItem Chart() => new()
    {
        Kind = ChartKind.Column,
        Category = "[region]",
        Series = [new ChartSeries { Value = "Sum([amount])", Color = "#123456" }],
        ShowLegend = false,
    };

    private static List<string> Labels(List<PrintedElement> elements) => [.. elements.OfType<PrintedText>().Select(t => t.Lines[0])];

    [Fact]
    public void Auto_break_hides_the_empty_range_and_keeps_small_values_readable()
    {
        List<PrintedElement> plain = Elements(Chart());
        List<PrintedElement> broken = Elements(Chart() with { AutoScaleBreaks = true });

        // Kırılmasız eksende küçük değerlerin tiki yok; kırık eksende alt parçanın tikleri var.
        Assert.DoesNotContain("10", Labels(plain));
        Assert.Contains(Labels(broken), l => l is "10" or "20" or "25" or "50");
        Assert.Contains("1.000", Labels(broken));

        // Kırılma işareti: beyaz bant ve iki zikzak çizgi.
        Assert.Contains(broken, e => e is PrintedRectangle { Fill: "#FFFFFF" });
        Assert.Equal(2, broken.OfType<PrintedPath>().Count(p => p.Points.Count > 10 && p.Fill is null));

        // Küçük sütunlar kırık eksende daha uzun.
        double Height(List<PrintedElement> elements) => elements.OfType<PrintedRectangle>().Where(r => r.Fill == "#123456").Min(r => r.Height);
        Assert.True(Height(broken) > Height(plain) * 3);
    }

    [Fact]
    public void Manual_breaks_are_used_and_validated()
    {
        List<PrintedElement> broken = Elements(Chart() with { ScaleBreaks = [new ChartScaleBreak(50, 900)] });
        Assert.Contains(broken, e => e is PrintedRectangle { Fill: "#FFFFFF" });
        Assert.DoesNotContain(Labels(broken), l => l is "400" or "600");

        var document = new ReportDocument
        {
            ReportFooter = new ReportBand { Height = 50, Items = [Chart() with { Width = 50, Height = 40, ScaleBreaks = [new ChartScaleBreak(10, 5)], ValueLogarithmic = true }] },
        };
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);
        Assert.Contains(errors, e => e.Contains("ScaleBreaks[0]", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("logaritmik", StringComparison.Ordinal));
    }
}
