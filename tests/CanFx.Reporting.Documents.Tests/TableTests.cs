// TableTests.cs: Table öğesi: sütunlar, büyüyen satırlar, tekrarlanan satırlar, bölünen tabloda başlık tekrarı.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class TableTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 36m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static TableCell Cell(string text, int span = 1) => new() { Text = text, ColSpan = span };

    /// <summary>Başlık + her satır için kalem + toplam.</summary>
    private static TableItem Lines() => new()
    {
        Width = 100,
        Columns = [60, 40],
        Rows =
        [
            new TableRow { Header = true, Cells = [Cell("Ürün"), Cell("Tutar")] },
            new TableRow { Repeat = true, Cells = [Cell("{[product]}"), Cell("{[amount]}") with { Align = TextAlign.Right }] },
            new TableRow { Bold = true, Cells = [Cell("Toplam: {Sum([amount])}", span: 2)] },
        ],
    };

    private static List<PrintedText> Cells(PrintedPage page) => page.Elements.OfType<PrintedText>().ToList();

    private static string Text(PrintedText cell) => string.Join(" ", cell.Lines);

    [Fact]
    public void Table_places_cells_in_columns_and_repeats_rows()
    {
        var document = new ReportDocument { ReportFooter = new ReportBand { Height = 10, Items = [Lines()] } };
        List<PrintedText> cells = Cells(Assert.Single(Engine().Render(document, ReportDataSet.From(Sales)).Pages));

        Assert.Equal(["Ürün", "Tutar", "Çay", "50", "Kahve", "36", "Lokum", "60", "Toplam: 146"], cells.Select(Text));
        double left = TextLayout.Millimeters(15);
        Assert.Equal(left, cells[0].X, 3);
        Assert.Equal(left + TextLayout.Millimeters(60), cells[1].X, 3);
        Assert.Equal(TextLayout.Millimeters(100), cells[^1].Width, 3); // iki sütunu kaplar
        Assert.True(cells[0].Bold); // başlık satırı kalın
        Assert.Equal(TextAlign.Right, cells[3].Align);
        Assert.True(cells[2].Y > cells[0].Y && cells[4].Y > cells[2].Y);
    }

    [Fact]
    public void Row_grows_to_the_tallest_cell()
    {
        var table = new TableItem
        {
            Width = 60,
            Columns = [30, 30],
            Rows = [new TableRow { Cells = [Cell(string.Join(" ", Enumerable.Repeat("uzun", 30))), Cell("kısa")] }],
        };
        var document = new ReportDocument { ReportHeader = new ReportBand { Height = 6, Items = [table] } };

        List<PrintedText> cells = Cells(Assert.Single(Engine().Render(document, ReportDataSet.From(Sales)).Pages));

        Assert.True(cells[0].Lines.Count > 3);
        Assert.Equal(cells[0].Height, cells[1].Height, 3); // aynı satırın hücreleri aynı yükseklikte
    }

    [Fact]
    public void Repeated_rows_follow_the_group()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { Footer = new ReportBand { Height = 6, Items = [Lines()] } } },
        };

        List<string> texts = Cells(Assert.Single(Engine().Render(document, ReportDataSet.From(Sales)).Pages)).Select(Text).ToList();

        Assert.Equal(["Toplam: 86", "Toplam: 60"], texts.Where(t => t.StartsWith("Toplam", StringComparison.Ordinal)));
        Assert.Equal(2, texts.Count(t => t == "Ürün"));
    }

    [Fact]
    public void Split_table_repeats_its_header_on_every_page()
    {
        Sale[] many = Enumerable.Range(1, 80).Select(i => new Sale("A", $"Ürün {i:00}", i, new DateTime(2025, 1, 1))).ToArray();
        var document = new ReportDocument
        {
            Page = new ReportPage { Size = PaperSize.A5 },
            ReportFooter = new ReportBand { Height = 10, KeepTogether = false, Items = [Lines()] },
        };

        PrintedDocument printed = Engine().Render(document, ReportDataSet.From(many));

        Assert.True(printed.Pages.Count >= 3);
        double top = TextLayout.Millimeters(15);
        foreach (PrintedPage page in printed.Pages)
        {
            List<PrintedText> cells = Cells(page);
            Assert.Equal(["Ürün", "Tutar"], cells.Where(c => Math.Abs(c.Y - top) < 0.01).OrderBy(c => c.X).Select(Text)); // sayfanın en üstünde başlık
            Assert.Single(cells, c => Text(c) == "Ürün");
        }

        List<string> products = printed.Pages.SelectMany(Cells).Select(Text).Where(t => t.StartsWith("Ürün ", StringComparison.Ordinal)).ToList();
        Assert.Equal(Enumerable.Range(1, 80).Select(i => $"Ürün {i:00}"), products); // her satır bir kez
        double bottom = TextLayout.Millimeters(210 - 15);
        Assert.All(printed.Pages.SelectMany(Cells), c => Assert.True(c.Y + c.Height <= bottom + 0.01));
    }

    [Fact]
    public void Split_matrix_repeats_its_header_too()
    {
        Sale[] many = Enumerable.Range(1, 80).Select(i => new Sale("A", $"Ürün {i:00}", i, new DateTime(2025, 1, 1))).ToArray();
        var matrix = new MatrixItem { Width = 100, Rows = [new ReportDimension("product") { Caption = "Ürün adı" }], Measures = [new ReportMeasure("amount", ReportAggregate.Sum) { Caption = "Ciro" }] };
        var document = new ReportDocument { Page = new ReportPage { Size = PaperSize.A5 }, ReportFooter = new ReportBand { Height = 10, Items = [matrix] } };

        PrintedDocument printed = Engine().Render(document, ReportDataSet.From(many));

        Assert.True(printed.Pages.Count >= 2);
        Assert.All(printed.Pages, p => Assert.Single(Cells(p), c => Text(c) == "Ürün adı"));
    }

    [Fact]
    public void Table_cells_are_validated_and_translated()
    {
        TableItem table = Lines() with { Rows = [new TableRow { Cells = [Cell("{Sum([amount]"), Cell("x", span: 0)] }] };
        var document = new ReportDocument { ReportFooter = new ReportBand { Items = [table] } };
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);
        Assert.Contains(errors, e => e.StartsWith("ReportFooter.Items[0].Rows[0].Cells[0]:", StringComparison.Ordinal));
        Assert.Contains("ReportFooter.Items[0].Rows[0].Cells[1]: ColSpan en az 1 olmalı.", errors);

        var translated = new ReportDocument { ReportFooter = new ReportBand { Items = [Lines()] } };
        translated.Translations["en"] = new Dictionary<string, string> { ["Ürün"] = "Product", ["Toplam: {Sum([amount])}"] = "Total: {Sum([amount])}" };
        List<string> texts = Cells(Engine().Render(translated, ReportDataSet.From(Sales), culture: CultureInfo.GetCultureInfo("en-US")).Pages[0]).Select(Text).ToList();
        Assert.Contains("Product", texts);
        Assert.Contains("Total: 146", texts);
        Assert.Equal(["Ürün", "Tutar", "Toplam: {Sum([amount])}"], translated.TranslatableTexts());
    }

    [Fact]
    public void Table_round_trips_in_the_report_file()
    {
        var document = new ReportDocument { ReportFooter = new ReportBand { Items = [Lines()] } };
        string json = ReportDocumentJson.Serialize(document);
        Assert.Contains("\"type\": \"table\"", json, StringComparison.Ordinal);

        TableItem read = Assert.IsType<TableItem>(Assert.Single(ReportDocumentJson.Deserialize(json).ReportFooter!.Items));
        Assert.True(read.Rows[0].Header);
        Assert.True(read.Rows[1].Repeat);
        Assert.Equal(2, read.Rows[2].Cells[0].ColSpan);
    }
}
