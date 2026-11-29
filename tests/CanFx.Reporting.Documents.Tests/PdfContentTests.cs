// PdfContentTests.cs: PDF içeriği: okuyucu (klasik xref, xref / nesne akışı, şifreli PDF), sayfa seçimi, ayrı sayfalar, form nesnesi.
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PdfContentTests
{
    private sealed record Row(string Name);

    private static byte[] Source(int pages) => ReportDocumentExporter.ToPdf(new PrintedDocument(595, 842,
        [.. Enumerable.Range(1, pages).Select(n => new PrintedPage(n, [new PrintedText(40, 40, 200, 12, [$"Ek sayfa {n}"]) { LineHeight = 12 }]))]));

    private static PrintedDocument Report(PdfContentItem item) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(new ReportDocument
        {
            ReportHeader = new ReportBand { Height = 200, KeepTogether = false, Items = [item with { Width = 180, Height = 200 }] },
        }, ReportDataSet.From(new[] { new Row("a") }));

    [Fact]
    public void Reader_lists_pages_of_a_classic_pdf()
    {
        var reader = new PdfDocumentReader(Source(3));

        Assert.Equal(3, reader.Pages.Count);
        Assert.Equal(new double[] { 0, 0, 595, 842 }, reader.Pages[1].Box);
        Assert.Contains("Tj", Encoding.Latin1.GetString(reader.Content(reader.Pages[0])), StringComparison.Ordinal);
    }

    [Fact]
    public void Reader_follows_xref_and_object_streams()
    {
        var reader = new PdfDocumentReader(CompressedPdf());

        PdfPageInfo page = Assert.Single(reader.Pages);
        Assert.Equal(new double[] { 0, 0, 200, 100 }, page.Box); // kalıtılan MediaBox
        Assert.Equal("BT ET\n", Encoding.Latin1.GetString(reader.Content(page)));
    }

    [Fact]
    public void Encrypted_or_foreign_files_are_refused()
    {
        byte[] encrypted = ReportDocumentExporter.ToPdf(new PrintedDocument(100, 100, [new PrintedPage(1, [])]), options: new PdfExportOptions { UserPassword = "x" });

        Assert.Throws<InvalidDataException>(() => new PdfDocumentReader(encrypted));
        Assert.Throws<InvalidDataException>(() => new PdfDocumentReader(Encoding.ASCII.GetBytes("PNG değil PDF de değil")));
    }

    [Fact]
    public void Selected_pages_print_on_their_own_report_pages()
    {
        PrintedDocument printed = Report(new PdfContentItem { Data = Convert.ToBase64String(Source(3)), PageRange = "2-3" });

        List<PrintedPdfPage> pdfPages = [.. printed.Pages.SelectMany(p => p.Elements.OfType<PrintedPdfPage>())];
        Assert.Equal([1, 2], pdfPages.Select(p => p.PageIndex));
        Assert.Equal(2, printed.Pages.Count(p => p.Elements.OfType<PrintedPdfPage>().Any()));
        Assert.Equal(595, pdfPages[0].PageWidth);

        PrintedDocument single = Report(new PdfContentItem { Data = Convert.ToBase64String(Source(3)), GenerateOwnPages = false });
        Assert.Single(single.Pages.SelectMany(p => p.Elements.OfType<PrintedPdfPage>()));
    }

    [Fact]
    public void Pdf_output_embeds_the_pages_as_form_objects()
    {
        PrintedDocument printed = Report(new PdfContentItem { Data = Convert.ToBase64String(Source(2)) });

        byte[] pdf = ReportDocumentExporter.ToPdf(printed);
        string text = Encoding.Latin1.GetString(pdf);
        Assert.Equal(2, (text.Length - text.Replace("/Subtype /Form", string.Empty, StringComparison.Ordinal).Length) / "/Subtype /Form".Length);
        Assert.Contains("/Pdf1 ", text, StringComparison.Ordinal);
        Assert.Contains("/BaseFont /Helvetica", text, StringComparison.Ordinal); // kaynağın yazı tipi kopyalandı
        Assert.Equal(printed.Pages.Count, new PdfDocumentReader(pdf).Pages.Count); // çıktı da geçerli PDF

        Assert.Contains("PDF sayfası 1", ReportDocumentExporter.ToHtml(printed), StringComparison.Ordinal);
    }

    [Fact]
    public void Unreadable_content_is_an_empty_box_and_missing_source_is_reported()
    {
        PrintedDocument printed = Report(new PdfContentItem { Data = Convert.ToBase64String(Encoding.ASCII.GetBytes("%PDF-bozuk")) });
        Assert.Empty(printed.Pages.SelectMany(p => p.Elements.OfType<PrintedPdfPage>()));

        var document = new ReportDocument { ReportHeader = new ReportBand { Height = 20, Items = [new PdfContentItem { Width = 20, Height = 20, PageRange = "x" }] } };
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Row("a") }).Fields);
        Assert.Contains(errors, e => e.Contains("PDF kaynağı", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("PageRange", StringComparison.Ordinal));
    }

    /// <summary>PDF 1.5: nesneler nesne akışında, çapraz başvuru akışı (sıkıştırılmış).</summary>
    private static byte[] CompressedPdf()
    {
        var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.5\n");
        long content = output.Position;
        Write("4 0 obj\n<< /Length 5 >>\nstream\nBT ET\nendstream\nendobj\n");

        string[] objects = ["<< /Type /Catalog /Pages 2 0 R >>", "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 100] >>", "<< /Type /Page /Parent 2 0 R /Contents 4 0 R /Resources << >> >>"];
        var body = new StringBuilder();
        var header = new StringBuilder();
        for (int i = 0; i < objects.Length; i++)
        {
            header.Append(CultureInfo.InvariantCulture, $"{i + 1} {body.Length} ");
            body.Append(objects[i]).Append(' ');
        }

        byte[] packed = Deflate(Encoding.Latin1.GetBytes(header.ToString() + body));
        long objectStream = output.Position;
        Write($"5 0 obj\n<< /Type /ObjStm /N 3 /First {header.Length} /Filter /FlateDecode /Length {packed.Length} >>\nstream\n");
        output.Write(packed);
        Write("\nendstream\nendobj\n");

        long xref = output.Position;
        var rows = new MemoryStream();
        void Row(int type, long field2, int field3)
        {
            rows.WriteByte((byte)type);
            rows.Write([(byte)(field2 >> 24), (byte)(field2 >> 16), (byte)(field2 >> 8), (byte)field2]);
            rows.Write([(byte)(field3 >> 8), (byte)field3]);
        }

        Row(0, 0, 65535);
        Row(2, 5, 0);
        Row(2, 5, 1);
        Row(2, 5, 2);
        Row(1, content, 0);
        Row(1, objectStream, 0);
        Row(1, xref, 0);
        byte[] table = Deflate(rows.ToArray());
        Write($"6 0 obj\n<< /Type /XRef /Size 7 /W [1 4 2] /Root 1 0 R /Filter /FlateDecode /Length {table.Length} >>\nstream\n");
        output.Write(table);
        Write($"\nendstream\nendobj\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }
}
