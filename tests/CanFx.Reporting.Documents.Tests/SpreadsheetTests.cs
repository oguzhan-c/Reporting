// SpreadsheetTests.cs: belgeden Excel ve CSV: ızgara, sayılar, sayfa başlığının bir kez alınması.
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class SpreadsheetTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 1234.5m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static ReportDocument List(int detailHeight = 6) => new()
    {
        Title = "Satış listesi",
        PageHeader = new ReportBand { Height = 8, Items = [new TextItem { Text = "Ürün", Width = 60, Bold = true }, new TextItem { X = 60, Text = "Tutar", Width = 40, Bold = true }] },
        Detail = new ReportBand
        {
            Height = detailHeight,
            Items = [new TextItem { Text = "{[product]}", Width = 60 }, new TextItem { X = 60, Text = "{[amount]}", Format = "N2", Width = 40, Align = TextAlign.Right }],
        },
        PageFooter = new ReportBand { Height = 8, Items = [new TextItem { Text = "Sayfa {PageNumber()}", Width = 100 }] },
    };

    private static string Csv(ReportDocument document, IEnumerable<Sale>? rows = null) =>
        Encoding.UTF8.GetString(ReportDocumentSpreadsheet.ToCsv(Engine().Render(document, ReportDataSet.From(rows ?? Sales)))).TrimStart('﻿');

    [Fact]
    public void Csv_has_a_row_per_line_and_column_per_box()
    {
        string[] lines = Csv(List()).Split("\r\n", StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Ürün;Tutar", lines[0]);
        Assert.Equal("Çay;50,00", lines[1]);
        Assert.Equal("Kahve;1.234,50", lines[2]);
        Assert.Equal("Sayfa 1;", lines[^1]);
    }

    [Fact]
    public void Page_header_and_footer_are_taken_once()
    {
        Sale[] many = Enumerable.Range(1, 120).Select(i => new Sale("A", $"Ürün {i:000}", i, new DateTime(2025, 1, 1))).ToArray();
        string csv = Csv(List(), many);

        PrintedDocument printed = Engine().Render(List(), ReportDataSet.From(many));
        Assert.True(printed.Pages.Count > 1);
        Assert.Equal(1, csv.Split("\r\n").Count(l => l.StartsWith("Ürün;", StringComparison.Ordinal)));
        Assert.Equal(1, csv.Split("\r\n").Count(l => l.StartsWith("Sayfa", StringComparison.Ordinal)));
        Assert.Contains("Ürün 120;", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_guards_against_formulas()
    {
        Sale[] rows = [new("A", "=HYPERLINK(\"x\")", 1m, new DateTime(2025, 1, 1))];

        Assert.Contains("'=HYPERLINK", Csv(List(), rows), StringComparison.Ordinal);
    }

    [Fact]
    public void Xlsx_writes_numbers_as_numbers_and_keeps_text()
    {
        byte[] file = ReportDocumentSpreadsheet.ToXlsx(Engine().Render(List(), ReportDataSet.From(Sales)));

        using var zip = new ZipArchive(new MemoryStream(file));
        string sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        string styles = new StreamReader(zip.GetEntry("xl/styles.xml")!.Open()).ReadToEnd();
        string workbook = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open()).ReadToEnd();

        Assert.Contains("<v>1234.5</v>", sheet, StringComparison.Ordinal);
        Assert.Contains(">Kahve<", sheet, StringComparison.Ordinal);
        Assert.Contains("formatCode=\"#,##0.00\"", styles, StringComparison.Ordinal);
        Assert.Contains("<b />", styles.Replace("<b/>", "<b />", StringComparison.Ordinal), StringComparison.Ordinal);
        Assert.Contains("name=\"Satış listesi\"", workbook, StringComparison.Ordinal);
    }

    [Fact]
    public void Box_spanning_columns_is_merged()
    {
        ReportDocument document = List();
        document.ReportFooter = new ReportBand { Height = 8, Items = [new TextItem { Text = "Toplam: {Sum([amount])}", Width = 100 }] };

        byte[] file = ReportDocumentSpreadsheet.ToXlsx(Engine().Render(document, ReportDataSet.From(Sales)));

        using var zip = new ZipArchive(new MemoryStream(file));
        string sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();
        Assert.Contains("<mergeCell ref=\"A", sheet, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1.234,50", 1234.5, 2, false)]
    [InlineData("%12", 0.12, 0, true)]
    [InlineData("₺5", 5, 0, false)]
    [InlineData("-3", -3, 0, false)]
    public void Numbers_are_recognized_in_the_culture(string text, double expected, int decimals, bool percent)
    {
        Assert.True(DocumentGrid.TryNumber(text, CultureInfo.GetCultureInfo("tr-TR"), out decimal value, out int places, out bool isPercent));
        Assert.Equal((decimal)expected, value);
        Assert.Equal(decimals, places);
        Assert.Equal(percent, isPercent);
    }

    [Theory]
    [InlineData("Çay")]
    [InlineData("12 adet")]
    [InlineData("")]
    public void Text_is_not_a_number(string text) =>
        Assert.False(DocumentGrid.TryNumber(text, CultureInfo.GetCultureInfo("tr-TR"), out _, out _, out _));
}
