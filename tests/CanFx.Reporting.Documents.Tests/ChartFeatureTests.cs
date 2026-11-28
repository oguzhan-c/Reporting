// ChartFeatureTests.cs: yığılmış / %100 grafikler, eğri, alandan seriler, sıralama, "Diğer", eksen, gösterge yeri, palet, boş metin.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartFeatureTests
{
    private sealed record Sale(string Month, string Region, decimal Amount);

    private static readonly Sale[] Sales =
    [
        new("Ocak", "Kuzey", 10m), new("Ocak", "Güney", 30m),
        new("Şubat", "Kuzey", 20m), new("Şubat", "Güney", 20m),
        new("Mart", "Kuzey", 50m),
        new("Nisan", "Güney", 5m),
    ];

    private static List<PrintedElement> Elements(ChartItem chart, IEnumerable<Sale>? rows = null) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { ReportFooter = new ReportBand { Height = 70, Items = [chart with { Width = 140, Height = 60 }] } }, ReportDataSet.From(rows ?? Sales)).Pages)
            .Elements.ToList();

    private static ChartItem ByRegion(ChartKind kind) => new()
    {
        Kind = kind,
        Category = "[month]",
        SeriesField = "[region]",
        Series = [new ChartSeries { Value = "Sum([amount])" }],
        ShowLegend = false,
    };

    private static List<string> Texts(List<PrintedElement> elements) => elements.OfType<PrintedText>().Select(t => string.Join(" ", t.Lines)).ToList();

    [Fact]
    public void Series_come_from_a_field_and_stack()
    {
        List<PrintedRectangle> bars = Elements(ByRegion(ChartKind.StackedColumn)).OfType<PrintedRectangle>().ToList();

        // Kuzey: Ocak, Şubat, Mart; Güney: Ocak, Şubat, Nisan.
        Assert.Equal(6, bars.Count);
        PrintedRectangle northJanuary = bars[0], southJanuary = bars[3];
        Assert.Equal(northJanuary.X, southJanuary.X, 3); // aynı sütunda
        Assert.Equal(northJanuary.Y, southJanuary.Y + southJanuary.Height, 1); // üst üste
        Assert.Equal(3, southJanuary.Height / northJanuary.Height, 1); // 30 / 10
        Assert.Equal(2, bars.Select(b => b.Fill).Distinct().Count());
    }

    [Fact]
    public void Full_stacked_columns_reach_the_same_height()
    {
        List<PrintedRectangle> bars = Elements(ByRegion(ChartKind.FullStackedColumn)).OfType<PrintedRectangle>().ToList();

        double january = bars[0].Height + bars[3].Height, february = bars[1].Height + bars[4].Height;
        Assert.Equal(january, february, 1);
        Assert.Contains("100%", Texts(Elements(ByRegion(ChartKind.FullStackedColumn))));
    }

    [Fact]
    public void Sorting_limit_and_others()
    {
        var chart = new ChartItem
        {
            Kind = ChartKind.Bar,
            Category = "[month]",
            Series = [new ChartSeries { Value = "Sum([amount])" }],
            SortBy = ChartSort.Value,
            SortDescending = true,
            MaxCategories = 2,
            ShowOthers = true,
        };

        List<string> texts = Texts(Elements(chart));

        // Mart 50, Ocak 40, Şubat 40, Nisan 5 → Mart, Diğer (Ocak + Şubat + Nisan)
        Assert.Contains("Mart", texts);
        Assert.Contains("Diğer", texts);
        Assert.DoesNotContain("Nisan", texts);
        List<PrintedRectangle> bars = Elements(chart).OfType<PrintedRectangle>().ToList();
        Assert.Equal(2, bars.Count);
        Assert.Equal(85.0 / 50.0, bars[1].Width / bars[0].Width, 2);
    }

    [Fact]
    public void Axis_bounds_titles_and_grid()
    {
        var chart = ByRegion(ChartKind.Column) with { ValueMax = 25, ValueAxisTitle = "Tutar", CategoryAxisTitle = "Ay", ShowGridLines = false };
        List<PrintedElement> elements = Elements(chart);

        Assert.Single(elements.OfType<PrintedLine>()); // yalnızca sıfır çizgisi
        PrintedText title = elements.OfType<PrintedText>().Single(t => t.Lines.SequenceEqual(["Tutar"]));
        Assert.Equal(90, title.Angle);
        Assert.Contains("Ay", Texts(elements));
        double tallest = elements.OfType<PrintedRectangle>().Max(r => r.Height);
        Assert.Equal(2, elements.OfType<PrintedRectangle>().Count(r => Math.Abs(r.Height - tallest) < 0.01)); // 30 ve 50 tepede kırpıldı
    }

    [Fact]
    public void Legend_on_the_right_and_palette()
    {
        var chart = ByRegion(ChartKind.Column) with { ShowLegend = true, LegendPosition = LegendPosition.Right, Palette = ChartPalette.Office };
        List<PrintedElement> elements = Elements(chart);

        PrintedText north = elements.OfType<PrintedText>().Single(t => t.Lines.SequenceEqual(["Kuzey"]));
        Assert.True(north.X > elements.OfType<PrintedRectangle>().Where(r => r.Width > 6).Max(r => r.X + r.Width)); // sütunların sağında
        Assert.Contains(elements.OfType<PrintedRectangle>(), r => r.Fill == "#4472C4");
    }

    [Fact]
    public void Spline_and_point_kinds()
    {
        List<PrintedPath> spline = Elements(new ChartItem { Kind = ChartKind.Spline, Category = "[month]", Series = [new ChartSeries { Value = "Sum([amount])" }] }).OfType<PrintedPath>().ToList();
        Assert.True(Assert.Single(spline).Points.Count > 4); // dört noktadan yumuşatılmış

        List<PrintedElement> points = Elements(new ChartItem { Kind = ChartKind.Point, Category = "[month]", Series = [new ChartSeries { Value = "Sum([amount])" }] });
        Assert.Empty(points.OfType<PrintedPath>());
        Assert.Equal(4, points.OfType<PrintedRectangle>().Count());
    }

    [Fact]
    public void Empty_chart_shows_the_empty_text()
    {
        List<string> texts = Texts(Elements(new ChartItem { Category = "[month]", EmptyText = "Satış yok" }, []));

        Assert.Equal(["Satış yok"], texts);
    }
}
