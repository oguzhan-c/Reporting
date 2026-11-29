// TaggedPdfTests.cs: etiketli PDF / PDF/UA-1: yapı ağacı, işaretli içerik, dil, alt metin; xref tutarlılığı (PDF/A ve imzayla birlikte).
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CanFx.Reporting.Documents.Tests;

public sealed class TaggedPdfTests
{
    private static readonly Sale[] Sales = [new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)), new("İçecek", "Kahve", 70m, new DateTime(2024, 1, 16))];

    private static ReportFontCollection Fonts() => new ReportFontCollection().Add("Test Sans", TestFont.Build(), bold: TestFont.Build("TestSans-Bold", bold: true));

    private static (PrintedDocument Printed, ReportFontCollection Fonts) Render()
    {
        ReportFontCollection fonts = Fonts();
        var document = new ReportDocument
        {
            Title = "Erişilebilir",
            Culture = "tr-TR",
            Font = "Test Sans",
            Detail = new ReportBand { Height = 8, Items = [new TextItem { Text = "AB", Width = 40 }, new LineItem { X = 50, Width = 20 }] },
        };
        return (new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }, fonts).Render(document, ReportDataSet.From(Sales)), fonts);
    }

    /// <summary>Her xref girdisi kendi nesnesinin başını gösterir.</summary>
    private static void AssertXref(byte[] bytes)
    {
        string pdf = Encoding.Latin1.GetString(bytes);
        int xref = int.Parse(Regex.Match(pdf, @"startxref\n(\d+)").Groups[1].Value, CultureInfo.InvariantCulture);
        string[] lines = pdf[xref..].Split('\n');
        int count = int.Parse(lines[1].Split(' ')[1], CultureInfo.InvariantCulture);
        for (int i = 1; i < count; i++)
        {
            long offset = long.Parse(lines[2 + i][..10], CultureInfo.InvariantCulture);
            Assert.StartsWith($"{i} 0 obj", pdf[(int)offset..], StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Tagged_pdf_has_structure_tree_language_and_metadata()
    {
        (PrintedDocument printed, ReportFontCollection fonts) = Render();
        byte[] bytes = ReportDocumentExporter.ToPdf(printed, fonts: fonts, options: new PdfExportOptions { Tagged = true });
        string pdf = Encoding.Latin1.GetString(bytes);

        Assert.Contains("/MarkInfo << /Marked true >>", pdf, StringComparison.Ordinal);
        Assert.Contains("/StructTreeRoot ", pdf, StringComparison.Ordinal);
        Assert.Contains("/DisplayDocTitle true", pdf, StringComparison.Ordinal);
        Assert.Contains("/StructParents 0 /Tabs /S", pdf, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(pdf, @"/Type /StructElem /S /P ").Count); // iki satırın metni; çizgiler süs
        Assert.Contains("/Type /StructElem /S /Document", pdf, StringComparison.Ordinal);
        Assert.Contains("<pdfuaid:part>1</pdfuaid:part>", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        Assert.DoesNotContain("<pdfaid:part>", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
        AssertXref(bytes);
    }

    [Fact]
    public void Tagged_archive_and_plain_files_keep_a_valid_xref()
    {
        (PrintedDocument printed, ReportFontCollection fonts) = Render();

        AssertXref(ReportDocumentExporter.ToPdf(printed, fonts: fonts, options: new PdfExportOptions { Tagged = true, PdfA = true }));
        AssertXref(ReportDocumentExporter.ToPdf(printed, fonts: fonts, options: new PdfExportOptions { PdfA = true }));
        AssertXref(ReportDocumentExporter.ToPdf(printed, fonts: fonts));
    }

    [Fact]
    public void Tagged_pdf_needs_embedded_fonts()
    {
        PrintedDocument plain = new ReportDocumentEngine(new ReportEngineOptions()).Render(
            new ReportDocument { Detail = new ReportBand { Height = 8, Items = [new TextItem { Text = "AB", Width = 40 }] } }, ReportDataSet.From(Sales));

        Assert.Throws<ReportDefinitionException>(() => ReportDocumentExporter.ToPdf(plain, options: new PdfExportOptions { Tagged = true }));
    }
}
