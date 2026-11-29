// ChartPaneMarkerTests.cs: çoklu panel (ayrı değer eksenleri, kategoriler en altta), nokta işaretleri, çizgi stili ve kalınlığı.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartPaneMarkerTests
{
    private sealed record Sale(string Region, decimal Amount, int Count);

    private static readonly Sale[] Sales = [new("Ege", 1000m, 1), new("Marmara", 3000m, 2), new("Akdeniz", 2000m, 3)];

    private static List<PrintedElement> Elements(ChartItem chart) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { ReportFooter = new ReportBand { Height = 90, Items = [chart with { Width = 140, Height = 80 }] } }, ReportDataSet.From(Sales)).Pages)
            .Elements.ToList();

    private static ChartItem Chart(params ChartSeries[] series) => new() { Kind = ChartKind.Line, Category = "[region]", Series = [.. series], ShowLegend = false };

    [Fact]
    public void Panes_stack_series_with_their_own_axes_and_one_category_axis()
    {
        List<PrintedElement> elements = Elements(Chart(
            new ChartSeries { Value = "Sum([amount])", Color = "#111111" },
            new ChartSeries { Value = "Sum([count])", Color = "#222222", Pane = 1 }));

        List<PrintedText> texts = [.. elements.OfType<PrintedText>()];
        Assert.Single(texts, t => t.Lines[0] == "Ege"); // kategoriler yalnızca alt panelde
        PrintedPath amount = elements.OfType<PrintedPath>().Single(p => p.Stroke == "#111111");
        PrintedPath count = elements.OfType<PrintedPath>().Single(p => p.Stroke == "#222222");
        Assert.True(amount.Y + amount.Height < count.Y, "ilk panel üstte"); // paneller üst üste binmez
        Assert.Contains(texts, t => t.Lines[0] == "3.000"); // tutar ekseni
        Assert.Equal(2, elements.OfType<PrintedLine>().Count(l => l.Thickness == 0.75)); // her panelin kendi ekseni
        Assert.True(texts.Single(t => t.Lines[0] == "Ege").Y > count.Y);
    }

    [Fact]
    public void Markers_and_line_styles_follow_the_series()
    {
        List<PrintedElement> elements = Elements(Chart(new ChartSeries
        {
            Value = "Sum([amount])", Color = "#ABCDEF", Marker = ChartMarker.Circle, MarkerSize = 6, LineStyle = LineDash.Dash, LineWidth = 3,
        }));

        PrintedPath line = elements.OfType<PrintedPath>().Single(p => p.Stroke == "#ABCDEF");
        Assert.Equal(LineDash.Dash, line.Dash);
        Assert.Equal(3, line.StrokeWidth);
        List<PrintedPath> circles = [.. elements.OfType<PrintedPath>().Where(p => p.Fill == "#ABCDEF" && p.Closed)];
        Assert.Equal(3, circles.Count);
        Assert.All(circles, c => Assert.Equal(16, c.Points.Count));
        Assert.Equal(6, circles[0].Width, 1);

        Assert.DoesNotContain(Elements(Chart(new ChartSeries { Value = "Sum([amount])", Color = "#ABCDEF", Marker = ChartMarker.None })).OfType<PrintedRectangle>(), r => r.Fill == "#ABCDEF");
    }

    [Fact]
    public void Pane_and_sizes_are_validated()
    {
        var document = new ReportDocument
        {
            ReportFooter = new ReportBand { Height = 50, Items = [Chart(new ChartSeries { Value = "Count()", Pane = 12, MarkerSize = 0 }) with { Width = 50, Height = 40 }] },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);
        Assert.Contains(errors, e => e.Contains("Pane", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("işaret boyutu", StringComparison.Ordinal));
    }
}
