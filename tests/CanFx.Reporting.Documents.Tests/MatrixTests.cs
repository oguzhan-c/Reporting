// MatrixTests.cs: Matrix öğesi: çapraz tablo, grup kapsamı, sayfa bölme, denetim, çeviri ve JSON.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class MatrixTests
{
    /// <summary>İçecek 2024: 186, 2025: 20; Şekerleme 2024: 60, 2025: 105; Çeşni 2025: 40; genel 411.</summary>
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 36m, new DateTime(2024, 2, 10)),
        new("İçecek", "Çay", 100m, new DateTime(2024, 4, 5)),
        new("Şekerleme", "Çikolata", 60m, new DateTime(2024, 7, 20)),
        new("Şekerleme", "Çikolata", 45m, new DateTime(2025, 1, 3)),
        new("İçecek", "Kahve", 20m, new DateTime(2025, 3, 12)),
        new("Çeşni", "Tuz", 40m, new DateTime(2025, 5, 30)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static ReportDocumentEngine Engine(string culture = "tr-TR") => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo(culture) });

    private static MatrixItem ByCategoryAndYear() => new()
    {
        Width = 150,
        Rows = [new ReportDimension("category") { Caption = "Kategori" }],
        Columns = [new ReportDimension("orderDate") { DateGrouping = DateGrouping.Year }],
        Measures = [new ReportMeasure("amount", ReportAggregate.Sum) { Caption = "Ciro" }],
    };

    private static ReportDocument WithFooter(ReportItem item) => new() { ReportFooter = new ReportBand { Height = 10, Items = [item] } };

    private static List<PrintedText> Cells(PrintedDocument document) => document.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).ToList();

    /// <summary>Etiketi en soldaki sütunda olan satırın hücreleri, soldan sağa (aynı Y).</summary>
    private static string[] Row(List<PrintedText> cells, string label)
    {
        PrintedText first = cells.Where(c => c.Lines.Count > 0 && c.Lines[0] == label).MinBy(c => c.X)!;
        return cells.Where(c => Math.Abs(c.Y - first.Y) < 0.01).OrderBy(c => c.X).Select(c => string.Join(" ", c.Lines)).ToArray();
    }

    [Fact]
    public void Matrix_prints_cross_tab_with_totals()
    {
        List<PrintedText> cells = Cells(Engine().Render(WithFooter(ByCategoryAndYear()), ReportDataSet.From(Sales)));

        Assert.Equal(["Kategori", "2024", "2025", "Genel toplam"], Row(cells, "Kategori"));
        Assert.Equal(["İçecek", "186", "20", "206"], Row(cells, "İçecek"));
        Assert.Equal(["Çeşni", "", "40", "40"], Row(cells, "Çeşni"));
        Assert.Equal(["Genel toplam", "246", "165", "411"], Row(cells, "Genel toplam"));
        Assert.All(cells.Where(c => !c.Bold && c.Lines.Count == 1 && decimal.TryParse(c.Lines[0], CultureInfo.InvariantCulture, out _)), c => Assert.Equal(TextAlign.Right, c.Align));
    }

    [Fact]
    public void Matrix_in_group_footer_uses_the_group_rows()
    {
        var document = new ReportDocument
        {
            Groups =
            {
                new ReportGroup("[category]")
                {
                    Header = new ReportBand { Height = 6, Items = [new TextItem { Width = 100, Text = "# {[category]}" }] },
                    Footer = new ReportBand { Height = 6, Items = [new MatrixItem { Width = 100, Rows = [new ReportDimension("product")], Measures = [new ReportMeasure("amount", ReportAggregate.Sum)] }] },
                },
            },
        };

        List<string> texts = Cells(Engine().Render(document, ReportDataSet.From(Sales))).Select(c => string.Join(" ", c.Lines)).ToList();

        int drinks = texts.IndexOf("# İçecek");
        int sweets = texts.IndexOf("# Şekerleme");
        List<string> drinkTable = texts[drinks..sweets];
        Assert.Contains("Çay", drinkTable);
        Assert.Contains("150", drinkTable);
        Assert.DoesNotContain("Lokum", drinkTable);
    }

    [Fact]
    public void Long_matrix_breaks_between_rows()
    {
        Sale[] many = Enumerable.Range(1, 120).Select(i => new Sale("A", $"Ürün {i:000}", i, new DateTime(2025, 1, 1))).ToArray();
        var matrix = new MatrixItem { Width = 100, Rows = [new ReportDimension("product")], Measures = [new ReportMeasure("amount", ReportAggregate.Sum)] };
        var document = new ReportDocument
        {
            Page = new ReportPage { Size = PaperSize.A5 },
            ReportFooter = new ReportBand { Height = 10, KeepTogether = false, Items = [matrix] },
        };

        PrintedDocument printed = Engine().Render(document, ReportDataSet.From(many));

        Assert.True(printed.Pages.Count >= 2);
        List<PrintedText> cells = Cells(printed);
        Assert.Equal(120, cells.Count(c => c.Lines.Count == 1 && c.Lines[0].StartsWith("Ürün", StringComparison.Ordinal)));
        double rowHeight = cells[0].Height;
        Assert.All(cells, c => Assert.Equal(rowHeight, c.Height, 3)); // hiçbir hücre yarıdan kesilmedi
        double bottom = TextLayout.Millimeters(210 - 15);
        Assert.All(cells, c => Assert.True(c.Y + c.Height <= bottom + 0.01));
    }

    [Fact]
    public void Matrix_fields_are_validated()
    {
        ReportDocument document = WithFooter(ByCategoryAndYear() with { Rows = [new ReportDimension("nope")] });

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains("ReportFooter.Items[0]: Gruplama: 'nope' alanı yok.", errors);
    }

    [Fact]
    public void Matrix_captions_and_labels_are_translated()
    {
        ReportDocument document = WithFooter(ByCategoryAndYear());
        document.Translations["en"] = new Dictionary<string, string> { ["Kategori"] = "Category" };

        List<PrintedText> cells = Cells(Engine().Render(document, ReportDataSet.From(Sales), culture: CultureInfo.GetCultureInfo("en-US")));

        Assert.Equal(["Category", "2024", "2025", "Grand total"], Row(cells, "Category"));
        Assert.Contains("Kategori", document.TranslatableTexts());
        Assert.Contains("Ciro", document.TranslatableTexts());
    }

    [Fact]
    public void Matrix_round_trips_in_the_report_file()
    {
        string json = ReportDocumentJson.Serialize(WithFooter(ByCategoryAndYear()));
        Assert.Contains("\"type\": \"matrix\"", json, StringComparison.Ordinal);

        MatrixItem read = Assert.IsType<MatrixItem>(Assert.Single(ReportDocumentJson.Deserialize(json).ReportFooter!.Items));
        Assert.Equal("category", read.Rows[0].Field);
        Assert.Equal(DateGrouping.Year, read.Columns[0].DateGrouping);
    }
}
