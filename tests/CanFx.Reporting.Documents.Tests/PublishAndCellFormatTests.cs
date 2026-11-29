// PublishAndCellFormatTests.cs: dışa aktarılmayan öğe (CanPublish) ve Excel hücre biçimi (XlsxFormat).
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PublishAndCellFormatTests
{
    private sealed record Row(string Name, decimal Amount, DateTime Day);

    private static readonly Row[] Rows = [new("Çay", 1234.5m, new DateTime(2025, 3, 4))];

    private static PrintedDocument Render() =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                Items =
                [
                    new TextItem { Text = "{[name]}", Width = 30 },
                    new TextItem { Text = "{[amount]}", X = 30, Width = 30, Format = "N2", XlsxFormat = "#,##0.00 \"₺\"" },
                    new TextItem { Text = "{[day]}", X = 60, Width = 30, Format = "dd.MM.yyyy", XlsxFormat = "dd.mm.yyyy" },
                    new TextItem { Text = "yalnız ekranda", X = 90, Width = 40, CanPublish = false },
                ],
            },
        }, ReportDataSet.From(Rows));

    [Fact]
    public void Unpublished_item_is_shown_but_not_exported()
    {
        PrintedDocument printed = Render();

        Assert.Contains(printed.Pages[0].Elements.OfType<PrintedText>(), t => t.Lines[0] == "yalnız ekranda");
        string html = Encoding.UTF8.GetString(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Html));
        string csv = Encoding.UTF8.GetString(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Csv));
        Assert.DoesNotContain("yalnız ekranda", html, StringComparison.Ordinal);
        Assert.DoesNotContain("yalnız ekranda", csv, StringComparison.Ordinal);
        Assert.Contains("Çay", csv, StringComparison.Ordinal);
    }

    [Fact]
    public void Xlsx_uses_the_cell_format_and_writes_dates_as_serial_days()
    {
        using var zip = new ZipArchive(new MemoryStream(ReportDocumentExporter.Export(Render(), ReportDocumentFormat.Xlsx)));
        string styles = new StreamReader(zip.GetEntry("xl/styles.xml")!.Open()).ReadToEnd();
        string sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open()).ReadToEnd();

        Assert.Contains("formatCode=\"#,##0.00 &quot;₺&quot;\"", styles, StringComparison.Ordinal);
        Assert.Contains("formatCode=\"dd.mm.yyyy\"", styles, StringComparison.Ordinal);
        Assert.Contains($"<v>{new DateTime(2025, 3, 4).ToOADate().ToString(CultureInfo.InvariantCulture)}</v>", sheet, StringComparison.Ordinal);
    }
}
