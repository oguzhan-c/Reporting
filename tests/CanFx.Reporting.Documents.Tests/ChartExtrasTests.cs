// ChartExtrasTests.cs: tarih ekseni (aya / çeyreğe göre), seri süzgeci, ikincil eksen, not etiketi, pasta döndürme ve yönü.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartExtrasTests
{
    private sealed record Sale(DateTime Day, string Region, decimal Amount, int Count);

    private static readonly Sale[] Sales =
    [
        new(new DateTime(2025, 3, 5), "Ege", 10m, 1),
        new(new DateTime(2025, 1, 20), "Ege", 20m, 100),
        new(new DateTime(2025, 1, 2), "Marmara", 30m, 200),
        new(new DateTime(2025, 2, 14), "Ege", 40m, 300),
    ];

    private static List<PrintedElement> Elements(ChartItem chart) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { ReportFooter = new ReportBand { Height = 70, Items = [chart with { Width = 140, Height = 60 }] } }, ReportDataSet.From(Sales)).Pages)
            .Elements.ToList();

    private static List<string> Texts(List<PrintedElement> elements) => elements.OfType<PrintedText>().Select(t => t.Lines[0]).ToList();

    private static ChartItem Chart(ChartKind kind = ChartKind.Column) =>
        new() { Kind = kind, Category = "[day]", Series = [new ChartSeries { Value = "Sum([amount])", Color = "#123456" }], ShowLegend = false };

    [Fact]
    public void Dates_are_grouped_by_month_in_time_order()
    {
        List<string> texts = Texts(Elements(Chart() with { CategoryDateGroup = ChartDateGroup.Month }));

        int jan = texts.IndexOf("Oca 2025"), feb = texts.IndexOf("Şub 2025"), mar = texts.IndexOf("Mar 2025");
        Assert.True(jan >= 0 && jan < feb && feb < mar, string.Join(" | ", texts));
        Assert.Equal(3, Elements(Chart() with { CategoryDateGroup = ChartDateGroup.Month }).OfType<PrintedRectangle>().Count(r => r.Fill == "#123456"));
        Assert.Contains("1. çeyrek 2025", Texts(Elements(Chart() with { CategoryDateGroup = ChartDateGroup.Quarter })));
    }

    [Fact]
    public void Series_filter_keeps_only_matching_rows()
    {
        ChartItem chart = Chart() with
        {
            CategoryDateGroup = ChartDateGroup.Year,
            Series = [new ChartSeries { Value = "Sum([amount])", Color = "#123456", Filter = "[region] = 'Ege'" }],
            ShowValues = true,
        };

        Assert.Contains("70", Texts(Elements(chart))); // 10 + 20 + 40
    }

    [Fact]
    public void Secondary_axis_gets_its_own_scale_on_the_right()
    {
        ChartItem chart = Chart(ChartKind.Line) with
        {
            CategoryDateGroup = ChartDateGroup.Month,
            Series = [new ChartSeries { Value = "Sum([amount])" }, new ChartSeries { Value = "Sum([count])", SecondaryAxis = true }],
        };

        List<PrintedText> labels = Elements(chart).OfType<PrintedText>().ToList();
        Assert.Contains(labels, t => t.Lines[0] == "300" && t.Align == TextAlign.Left); // sağ eksen
        Assert.DoesNotContain(labels, t => t.Lines[0] == "300" && t.Align == TextAlign.Right);
    }

    [Fact]
    public void Annotation_is_drawn_at_the_point()
    {
        ChartItem chart = Chart() with { CategoryDateGroup = ChartDateGroup.Month, Annotations = [new ChartAnnotation("Şub 2025") { Text = "Kampanya" }] };

        Assert.Contains("Kampanya", Texts(Elements(chart)));
        Assert.DoesNotContain("Yok", Texts(Elements(chart with { Annotations = [new ChartAnnotation("Nisan") { Text = "Yok" }] })));
    }

    [Fact]
    public void Pie_rotation_and_direction_move_the_first_slice()
    {
        ChartItem pie = new() { Kind = ChartKind.Pie, Category = "[region]", Series = [new ChartSeries { Value = "Sum([amount])" }], ShowLegend = false };

        PrintedPath normal = Elements(pie).OfType<PrintedPath>().First();
        PrintedPath rotated = Elements(pie with { PieRotation = 90 }).OfType<PrintedPath>().First();
        PrintedPath counter = Elements(pie with { PieClockwise = false }).OfType<PrintedPath>().First();

        Assert.NotEqual(normal.X, rotated.X, 1);
        Assert.True(normal.X + (normal.Width / 2) > counter.X + (counter.Width / 2), "saat yönünde ilk dilim sağda, tersinde solda");
    }
}
