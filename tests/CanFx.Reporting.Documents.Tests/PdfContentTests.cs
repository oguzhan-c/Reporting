// PdfContentTests.cs: PDF içeriği: okuyucu (klasik xref, xref / nesne akışı, süzgeçler, şifreli PDF, döndürme), sayfa seçimi, ayrı sayfalar, form nesnesi.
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
    public void Permission_only_encryption_is_decrypted()
    {
        // Yalnızca sahip parolası (izin kısıtı): açma parolası yok, içerik çözülür.
        byte[] restricted = ReportDocumentExporter.ToPdf(
            new PrintedDocument(595, 842, [new PrintedPage(1, [new PrintedText(40, 40, 200, 12, ["Gizli değil"]) { LineHeight = 12 }])]),
            options: new PdfExportOptions { OwnerPassword = "sahip", AllowCopy = false });
        Assert.Contains("/Encrypt", Encoding.Latin1.GetString(restricted), StringComparison.Ordinal);

        var reader = new PdfDocumentReader(restricted);
        Assert.Contains("Tj", Encoding.Latin1.GetString(reader.Content(reader.Pages[0])), StringComparison.Ordinal);

        PrintedDocument printed = Report(new PdfContentItem { Data = Convert.ToBase64String(restricted) });
        byte[] pdf = ReportDocumentExporter.ToPdf(printed);
        Assert.DoesNotContain("/Encrypt", Encoding.Latin1.GetString(pdf), StringComparison.Ordinal); // çözülmüş kopya
        Assert.Contains("Tj", Encoding.Latin1.GetString(new PdfDocumentReader(pdf).Decode(FirstForm(pdf))), StringComparison.Ordinal);
    }

    [Fact]
    public void Rotated_pages_keep_their_display_size_and_orientation()
    {
        byte[] source = Classic(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /Rotate 90 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Contents 4 0 R /Resources << >> >>",
            StreamObject(string.Empty, "1 0 0 rg 0 0 50 100 re f"));

        PdfPageInfo page = Assert.Single(new PdfDocumentReader(source).Pages);
        Assert.Equal(90, page.Rotate); // sayfa ağacından kalıtıldı
        Assert.Equal(100, page.Width);
        Assert.Equal(200, page.Height);
        Assert.Equal(new double[] { 0, -1, 1, 0, 0, 200 }, page.Matrix);

        PrintedDocument printed = Report(new PdfContentItem { Data = Convert.ToBase64String(source) });
        PrintedPdfPage placed = printed.Pages.SelectMany(p => p.Elements.OfType<PrintedPdfPage>()).Single();
        Assert.Equal(100, placed.PageWidth);
        Assert.Equal(200, placed.PageHeight);
        Assert.Contains("/Matrix [0 -1 1 0 0 200]", Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(printed)), StringComparison.Ordinal);
    }

    [Fact]
    public void Content_streams_with_other_filters_are_decoded()
    {
        byte[] source = Classic(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Contents [4 0 R 5 0 R] >>",
            StreamObject("/Filter /ASCIIHexDecode", "4254 2045 54>"),
            StreamObject("/Filter [/ASCII85Decode]", "<~87cURD]i,\"Ebo7~>"));

        var reader = new PdfDocumentReader(source);
        Assert.Equal("BT ET\nHello World\n", Encoding.Latin1.GetString(reader.Content(reader.Pages[0])));

        // PDF başvurusundaki LZW örneği ve uzunluk kodlaması.
        Assert.Equal("-----A---B", Encoding.ASCII.GetString(PdfFilters.Lzw(Convert.FromHexString("800B6050220C0C8501"), 1)));
        Assert.Equal("abcxxx", Encoding.ASCII.GetString(PdfFilters.RunLength([2, (byte)'a', (byte)'b', (byte)'c', 254, (byte)'x', 128])));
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

    /// <summary>İlk form nesnesi (içe aktarılan sayfa).</summary>
    private static PdfStreamValue FirstForm(byte[] pdf)
    {
        var reader = new PdfDocumentReader(pdf);
        for (int number = 1; number < 200; number++)
        {
            if (reader.Get(number) is PdfStreamValue { } stream && (stream.Dictionary["Subtype"] as PdfName)?.Value == "Form" && stream.Dictionary["Matrix"] is not null)
                return stream;
        }

        throw new InvalidOperationException("form yok");
    }

    /// <summary>Klasik çapraz başvuru tablolu PDF: gövdeler sırayla 1, 2, … numaralı nesneler.</summary>
    private static byte[] Classic(params string[] bodies)
    {
        var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.4\n");
        var offsets = new List<long>();
        for (int i = 0; i < bodies.Length; i++)
        {
            offsets.Add(output.Position);
            Write($"{i + 1} 0 obj\n{bodies[i]}\nendobj\n");
        }

        long xref = output.Position;
        Write($"xref\n0 {bodies.Length + 1}\n0000000000 65535 f \n");
        foreach (long offset in offsets)
            Write($"{offset:D10} 00000 n \n");
        Write($"trailer\n<< /Size {bodies.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }

    private static string StreamObject(string dictionary, string data) => $"<< {dictionary} /Length {data.Length} >>\nstream\n{data}\nendstream";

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
