// ChartTests.cs: grafik öğesi: kategoriler, seriler, sütun/pasta çizimi, çıktılar ve denetim.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 36m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static ReportDocument WithChart(ChartItem chart) => new()
    {
        ReportFooter = new ReportBand { Height = 70, Items = [chart with { Width = 120, Height = 60 }] },
    };

    private static ChartItem ByCategory(ChartKind kind) => new()
    {
        Kind = kind,
        Category = "[category]",
        Series = [new ChartSeries { Value = "Sum([amount])", Caption = "Tutar" }],
    };

    private static List<PrintedElement> Elements(ReportDocument document) =>
        Assert.Single(Engine().Render(document, ReportDataSet.From(Sales)).Pages).Elements.ToList();

    [Fact]
    public void Column_chart_draws_one_bar_per_category_in_proportion()
    {
        List<PrintedRectangle> bars = Elements(WithChart(ByCategory(ChartKind.Column))).OfType<PrintedRectangle>().ToList();

        Assert.Equal(2, bars.Count); // İçecek 86, Şekerleme 60 (tek seri: gösterge yok)
        Assert.True(bars[0].Height > bars[1].Height);
        Assert.Equal(86.0 / 60.0, bars[0].Height / bars[1].Height, 2);
        Assert.All(bars, b => Assert.Equal(ChartLayout.Palette[0], b.Fill));
    }

    [Fact]
    public void Category_labels_and_axis_are_printed()
    {
        List<string> texts = Elements(WithChart(ByCategory(ChartKind.Column))).OfType<PrintedText>().Select(t => string.Join(" ", t.Lines)).ToList();

        Assert.Contains("İçecek", texts);
        Assert.Contains("Şekerleme", texts);
        Assert.Contains("0", texts); // eksenin sıfırı
    }

    [Fact]
    public void Pie_chart_draws_a_slice_per_category_and_a_legend()
    {
        List<PrintedElement> elements = Elements(WithChart(ByCategory(ChartKind.Pie) with { ShowValues = true }));

        Assert.Equal(2, elements.OfType<PrintedPath>().Count());
        Assert.All(elements.OfType<PrintedPath>(), p => Assert.True(p.Closed));
        List<string> texts = elements.OfType<PrintedText>().Select(t => string.Join(" ", t.Lines)).ToList();
        Assert.Contains("İçecek", texts); // gösterge
        Assert.Contains(texts, t => t.Contains("59", StringComparison.Ordinal)); // 86/146 = %59
    }

    [Fact]
    public void Several_series_get_palette_colors_and_a_legend()
    {
        ChartItem chart = ByCategory(ChartKind.Column) with
        {
            Series = [new ChartSeries { Value = "Sum([amount])", Caption = "Tutar" }, new ChartSeries { Value = "Count()", Caption = "Adet" }],
        };

        List<PrintedElement> elements = Elements(WithChart(chart));

        Assert.Contains(elements.OfType<PrintedRectangle>(), r => r.Fill == ChartLayout.Palette[1]);
        Assert.Contains(elements.OfType<PrintedText>(), t => t.Lines.Count == 1 && t.Lines[0] == "Adet");
    }

    [Fact]
    public void Line_chart_is_a_path_through_the_points()
    {
        PrintedPath line = Elements(WithChart(ByCategory(ChartKind.Line))).OfType<PrintedPath>().Single();

        Assert.False(line.Closed);
        Assert.Equal(2, line.Points.Count);
        Assert.Equal(ChartLayout.Palette[0], line.Stroke);
    }

    [Fact]
    public void Chart_in_group_footer_uses_the_group_rows()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { Footer = new ReportBand { Height = 50, Items = [new ChartItem { Category = "[product]", Width = 80, Height = 40 }] } } },
        };

        Assert.Equal(3, Elements(document).OfType<PrintedRectangle>().Count()); // İçecek: Çay, Kahve; Şekerleme: Lokum (Count)
    }

    [Fact]
    public void Html_draws_svg_and_pdf_draws_paths()
    {
        PrintedDocument printed = Engine().Render(WithChart(ByCategory(ChartKind.Doughnut)), ReportDataSet.From(Sales));

        Assert.Contains("<svg", ReportDocumentExporter.ToHtml(printed), StringComparison.Ordinal);
        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(printed)), StringComparison.Ordinal);
    }

    [Fact]
    public void Chart_parts_are_not_exported_to_csv()
    {
        ReportDocument document = WithChart(ByCategory(ChartKind.Column));
        document.ReportHeader = new ReportBand { Height = 8, Items = [new TextItem { Text = "Başlık", Width = 50 }] };

        string csv = Encoding.UTF8.GetString(ReportDocumentSpreadsheet.ToCsv(Engine().Render(document, ReportDataSet.From(Sales))));

        Assert.Contains("Başlık", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("Şekerleme", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_reports_bad_expressions()
    {
        ChartItem chart = new() { Category = "[missing]", Series = [new ChartSeries { Value = "Sum([nope])" }, new ChartSeries { Value = " " }] };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(WithChart(chart), ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.Contains("Category", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Series[0]", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Series[1]", StringComparison.Ordinal));
    }

    [Fact]
    public void Chart_survives_json_and_translates_its_texts()
    {
        ReportDocument document = WithChart(ByCategory(ChartKind.Bar) with { Title = "Satışlar" });
        document.Translations["en"] = new Dictionary<string, string> { ["Satışlar"] = "Sales", ["Tutar"] = "Amount" };

        ReportDocument read = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));
        ChartItem chart = Assert.IsType<ChartItem>(read.ReportFooter!.Items[0]);
        Assert.Equal(ChartKind.Bar, chart.Kind);
        Assert.Contains("Satışlar", read.TranslatableTexts());

        ChartItem english = Assert.IsType<ChartItem>(read.Localize(CultureInfo.GetCultureInfo("en")).ReportFooter!.Items[0]);
        Assert.Equal("Sales", english.Title);
        Assert.Equal("Amount", english.Series[0].Caption);
    }
}
