// ChartLabelTests.cs: grafik değer etiketinin deseni ({A}, {S}, {V}, {VP}).
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartLabelTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 30m, new DateTime(2024, 1, 15)),
        new("Şekerleme", "Lokum", 70m, new DateTime(2025, 6, 1)),
    ];

    private static List<string> Labels(ChartKind kind, string? pattern)
    {
        var chart = new ChartItem
        {
            Kind = kind,
            Category = "[category]",
            Series = [new ChartSeries { Value = "Sum([amount])", Caption = "Tutar" }],
            ShowValues = true,
            ShowLegend = false,
            LabelPattern = pattern,
            Width = 150,
            Height = 80,
        };
        var document = new ReportDocument { ReportFooter = new ReportBand { Height = 90, Items = [chart] } };
        return Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
                .Render(document, ReportDataSet.From(Sales)).Pages)
            .Elements.OfType<PrintedText>().Select(t => string.Join(" ", t.Lines)).ToList();
    }

    [Fact]
    public void Pattern_combines_argument_value_and_percent()
    {
        List<string> labels = Labels(ChartKind.Column, "{A}: {V:N0} ({VP})");

        Assert.Contains("İçecek: 30 (%30)", labels);
        Assert.Contains("Şekerleme: 70 (%70)", labels);
    }

    [Fact]
    public void Pie_uses_the_pattern_instead_of_percent()
    {
        List<string> labels = Labels(ChartKind.Pie, "{S} {VP:P1}");

        Assert.Contains("Tutar %30,0", labels);
    }

    [Fact]
    public void Braces_and_unknown_tokens_stay()
    {
        var series = new ChartLayout.Series("Seri", "#000000", [1, 3]);
        var chart = new ChartItem { LabelPattern = "{{V}} {X} {V}" };

        Assert.Equal("{V} {X} 1", ChartLayout.ValueText(chart, "a", series, 1, "N0", (v, f) => v.ToString(f, CultureInfo.InvariantCulture)));
    }
}
