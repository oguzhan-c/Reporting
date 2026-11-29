// ChartScatterTests.cs: saçılım ve kabarcık grafikleri (sayısal X ekseni), ters değer ekseni ve ters kategori sırası.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartScatterTests
{
    private sealed record Measure(decimal X, decimal Y, decimal W);

    private sealed record Point(string Name, decimal Value);

    private static readonly Measure[] Measures = [new(1m, 10m, 1m), new(5m, 20m, 9m), new(3m, 15m, 4m)];

    private static readonly Point[] Points = [new("A", 1m), new("B", 30m), new("C", 700m), new("D", 50m)];

    private static List<PrintedElement> Elements<T>(ChartItem chart, IEnumerable<T> rows) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { ReportFooter = new ReportBand { Height = 70, Items = [chart with { Width = 140, Height = 60 }] } }, ReportDataSet.From(rows)).Pages)
            .Elements.ToList();

    [Fact]
    public void Scatter_places_points_on_a_numeric_x_axis()
    {
        var chart = new ChartItem { Kind = ChartKind.Scatter, Category = "[x]", Series = [new ChartSeries { Value = "Sum([y])" }], ShowLegend = false };

        List<PrintedRectangle> dots = Elements(chart, Measures).OfType<PrintedRectangle>().Where(r => Math.Abs(r.Width - 4) < 0.01).OrderBy(r => r.X).ToList();

        Assert.Equal(3, dots.Count);
        Assert.True(dots[0].Y > dots[1].Y && dots[1].Y > dots[2].Y, "x büyüdükçe değer büyüyor");
        // x = 1, 3, 5 eşit aralıklı.
        Assert.Equal(dots[1].X - dots[0].X, dots[2].X - dots[1].X, 1);
    }

    [Fact]
    public void Bubble_size_follows_the_weight()
    {
        var chart = new ChartItem { Kind = ChartKind.Bubble, Category = "[x]", Series = [new ChartSeries { Value = "Sum([y])", Weight = "Sum([w])" }], ShowLegend = false };

        List<PrintedPath> bubbles = Elements(chart, Measures).OfType<PrintedPath>().Where(p => p.Closed).OrderBy(p => p.X + (p.Width / 2)).ToList();

        Assert.Equal(3, bubbles.Count);
        // ağırlık 1, 4, 9 → yarıçap 1 : 2 : 3
        Assert.True(bubbles[0].Width < bubbles[1].Width && bubbles[1].Width < bubbles[2].Width);
        Assert.Equal(3, bubbles[2].Width / bubbles[0].Width, 1);
    }

    [Fact]
    public void Reversed_value_axis_hangs_columns_from_the_top()
    {
        var chart = new ChartItem { Kind = ChartKind.Column, Category = "[name]", Series = [new ChartSeries { Value = "Sum([value])", Color = "#123456" }], ShowLegend = false };

        List<PrintedRectangle> normal = Elements(chart, Points).OfType<PrintedRectangle>().Where(r => r.Fill == "#123456").ToList();
        List<PrintedRectangle> reversed = Elements(chart with { ValueReversed = true }, Points).OfType<PrintedRectangle>().Where(r => r.Fill == "#123456").ToList();

        Assert.Equal(4, reversed.Count);
        Assert.All(normal, r => Assert.Equal(normal[0].Y + normal[0].Height, r.Y + r.Height, 2)); // tabanlar aynı
        Assert.All(reversed, r => Assert.Equal(reversed[0].Y, r.Y, 2)); // üstler aynı
    }

    [Fact]
    public void Reversed_categories_change_the_order()
    {
        var chart = new ChartItem { Kind = ChartKind.Column, Category = "[name]", Series = [new ChartSeries { Value = "Sum([value])" }], ShowLegend = false, CategoryReversed = true };

        List<PrintedText> labels = Elements(chart, Points).OfType<PrintedText>().Where(t => t.Lines is ["A"] or ["D"]).ToList();

        Assert.True(labels.Single(t => t.Lines[0] == "D").X < labels.Single(t => t.Lines[0] == "A").X);
    }
}
