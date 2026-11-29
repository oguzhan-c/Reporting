// PdfArchiveTests.cs: PDF/A-2b: XMP üst verisi, sRGB çıktı amacı, gömülmemiş yazı tipi ve şifrelemeyle birlikte hata.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PdfArchiveTests
{
    private static readonly Sale[] Sales = [new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15))];

    private static ReportFontCollection Fonts() => new ReportFontCollection().Add("Test Sans", TestFont.Build(), bold: TestFont.Build("TestSans-Bold", bold: true));

    private static ReportDocument Document(string? font) => new()
    {
        Title = "Arşiv",
        Font = font,
        ReportHeader = new ReportBand { Height = 10, Items = [new TextItem { Text = "AB", Width = 80, Url = "https://ornek.com" }] },
    };

    private static PrintedDocument Render(ReportFontCollection? fonts, string? font) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }, fonts).Render(Document(font), ReportDataSet.From(Sales));

    [Fact]
    public void PdfA_adds_metadata_and_output_intent()
    {
        ReportFontCollection fonts = Fonts();
        byte[] bytes = ReportDocumentExporter.ToPdf(Render(fonts, "Test Sans"), new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), fonts, new PdfExportOptions { PdfA = true, Author = "Oğuzhan" });
        string pdf = Encoding.Latin1.GetString(bytes);
        string utf8 = Encoding.UTF8.GetString(bytes);

        Assert.Contains("/OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1", pdf, StringComparison.Ordinal);
        Assert.Contains("/Type /Metadata /Subtype /XML", pdf, StringComparison.Ordinal);
        Assert.Contains("<pdfaid:part>2</pdfaid:part><pdfaid:conformance>B</pdfaid:conformance>", utf8, StringComparison.Ordinal);
        Assert.Contains("<rdf:li xml:lang=\"x-default\">Arşiv</rdf:li>", utf8, StringComparison.Ordinal);
        Assert.Contains("<rdf:li>Oğuzhan</rdf:li>", utf8, StringComparison.Ordinal);
        Assert.Contains("<xmp:CreateDate>2026-01-01T00:00:00Z</xmp:CreateDate>", utf8, StringComparison.Ordinal);
        Assert.Contains("/CreationDate (D:20260101000000Z)", pdf, StringComparison.Ordinal);
        Assert.Contains("/Subtype /Link /F 4", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("/F1 4 0 R", pdf, StringComparison.Ordinal); // gömülmeyen Helvetica kaynaklarda yok
    }

    [Fact]
    public void PdfA_requires_embedded_fonts_and_no_encryption()
    {
        Assert.Throws<ReportDefinitionException>(() => ReportDocumentExporter.ToPdf(Render(null, null), options: new PdfExportOptions { PdfA = true }));

        ReportFontCollection fonts = Fonts();
        Assert.Throws<ReportDefinitionException>(() =>
            ReportDocumentExporter.ToPdf(Render(fonts, "Test Sans"), fonts: fonts, options: new PdfExportOptions { PdfA = true, UserPassword = "x" }));
    }
}
