// ExportOptionsTests.cs: dışa aktarma seçenekleri: PDF bilgileri, AES-128 şifreleme (bilinen değerler), izinler, sayfa aralığı, CSV, Excel.
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ExportOptionsTests
{
    private sealed record Row(string Name);

    private static PrintedDocument Render(ReportDocument document, int rows = 3) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Enumerable.Range(1, rows).Select(i => new Row($"r{i}"))));

    private static ReportDocument Paged(ReportExportOptions? options = null) => new()
    {
        Title = "Satışlar",
        ExportOptions = options,
        Detail = new ReportBand { Height = 150, Items = [new TextItem { Text = "{[name]}", Bookmark = "{[name]}", Url = "https://ornek.com/{[name]}" }] },
    };

    private static string Latin(byte[] bytes) => Encoding.Latin1.GetString(bytes);

    private static string Hex(string text) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";

    [Fact]
    public void Encryption_matches_reference_values()
    {
        // Başvuru: ISO 32000-1 algoritma 2, 3, 5 (Python ile üretilip qpdf / pypdf ile açılarak doğrulandı).
        PdfEncryption encryption = PdfEncryption.Create("ac", "sahip", -3900, Enumerable.Range(0, 16).Select(i => (byte)i).ToArray());

        Assert.Equal("dce10e1848cd9b7b3f1e6e8bdaf5ae9b3af37538e4398890b00af9754490737e", Convert.ToHexString(encryption.O).ToLowerInvariant());
        Assert.Equal("ec67a38bbd1993b22cc77b527d349d7c", Convert.ToHexString(encryption.U[..16]).ToLowerInvariant());
        Assert.Equal("b79b998384718d30e7b8b3fccb31635c", Convert.ToHexString(encryption.Key).ToLowerInvariant());
    }

    [Fact]
    public void Permissions_map_to_bits()
    {
        Assert.Equal(-4, PdfEncryption.PermissionsOf(new PdfExportOptions()));
        Assert.Equal(-1852, PdfEncryption.PermissionsOf(new PdfExportOptions { AllowCopy = false, AllowModify = false, AllowAnnotations = false }));
        Assert.Equal(-3904 + 8 + 1024 + 16 + 512 + 32 + 256, PdfEncryption.PermissionsOf(new PdfExportOptions { AllowPrint = false }));
    }

    [Fact]
    public void Strings_are_encrypted_with_object_key()
    {
        PdfEncryption encryption = PdfEncryption.Create("x", "y", -4, new byte[16]);

        string body = encryption.EncryptStrings(7, "<< /Title <FEFF0041> /URI (a\\(b\\)\\\\c) /D [1 0 R] >>");

        Assert.StartsWith("<< /Title <", body, StringComparison.Ordinal);
        Assert.DoesNotContain("(", body, StringComparison.Ordinal);
        string[] hex = body.Split('<', '>').Where(p => p.Length > 30 && p.All(char.IsAsciiHexDigit)).ToArray();
        Assert.Equal(2, hex.Length);
        Assert.Equal([0xFE, 0xFF, 0x00, 0x41], Decrypt(encryption, 7, Convert.FromHexString(hex[0])));
        Assert.Equal("a(b)\\c", Encoding.Latin1.GetString(Decrypt(encryption, 7, Convert.FromHexString(hex[1]))));
    }

    private static byte[] Decrypt(PdfEncryption encryption, int number, byte[] data)
    {
        byte[] key = MD5.HashData([.. encryption.Key, (byte)number, 0, 0, 0, 0, (byte)'s', (byte)'A', (byte)'l', (byte)'T']);
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptCbc(data.AsSpan(16), data.AsSpan(0, 16), PaddingMode.PKCS7);
    }

    [Fact]
    public void Pdf_with_password_is_encrypted()
    {
        string pdf = Latin(ReportDocumentExporter.Export(Render(Paged()), ReportDocumentFormat.Pdf, options: new ReportExportOptions { Pdf = new PdfExportOptions { UserPassword = "1234" } }));

        Assert.Contains("/Filter /Standard /V 4 /R 4 /Length 128", pdf, StringComparison.Ordinal);
        Assert.Contains("/CFM /AESV2", pdf, StringComparison.Ordinal);
        Assert.Matches(@"/Encrypt \d+ 0 R /ID \[<[0-9A-F]{32}> <[0-9A-F]{32}>\]", pdf);
        Assert.DoesNotContain("/URI (https", pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("CanFx.Reporting", pdf, StringComparison.Ordinal); // üretici de şifreli
    }

    [Fact]
    public void Pdf_without_options_is_plain_with_id()
    {
        string pdf = Latin(ReportDocumentExporter.Export(Render(Paged()), ReportDocumentFormat.Pdf));

        Assert.DoesNotContain("/Encrypt", pdf, StringComparison.Ordinal);
        Assert.Contains("/ID [<", pdf, StringComparison.Ordinal);
        Assert.Contains("/PageMode /UseOutlines", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Report_options_and_runtime_options_merge()
    {
        var document = Paged(new ReportExportOptions { Pdf = new PdfExportOptions { Author = "Oğuzhan", Subject = "Aylık", ShowDocumentMap = false } });

        string pdf = Latin(ReportDocumentExporter.Export(Render(document), ReportDocumentFormat.Pdf, options: new ReportExportOptions { Pdf = new PdfExportOptions { Subject = "Yıllık", Keywords = "satış" } }));

        Assert.Contains("/Author " + Hex("Oğuzhan"), pdf, StringComparison.Ordinal);
        Assert.Contains("/Subject " + Hex("Yıllık"), pdf, StringComparison.Ordinal);
        Assert.Contains("/Keywords " + Hex("satış"), pdf, StringComparison.Ordinal);
        Assert.Contains("/Title " + Hex("Satışlar"), pdf, StringComparison.Ordinal);
        Assert.DoesNotContain("/PageMode", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Page_range_limits_pages_and_bookmarks()
    {
        PrintedDocument printed = Render(Paged(new ReportExportOptions { PageRange = "2-" }));
        Assert.Equal(3, printed.Pages.Count);

        PrintedDocument part = printed.WithPages("2-");
        Assert.Equal([2, 3], part.Pages.Select(p => p.Number));
        Assert.Equal(["r2", "r3"], part.Bookmarks.Select(b => b.Text));

        string pdf = Latin(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Pdf));
        Assert.Contains("/Type /Pages /Kids [", pdf, StringComparison.Ordinal);
        Assert.Contains("/Count 2 >>", pdf, StringComparison.Ordinal);
        string html = Encoding.UTF8.GetString(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Html, options: new ReportExportOptions { PageRange = "1,3" }));
        Assert.Equal(2, html.Split("class=\"cfx-page\"").Length - 1);
    }

    [Fact]
    public void Html_map_can_be_hidden()
    {
        string html = Encoding.UTF8.GetString(ReportDocumentExporter.Export(Render(Paged()), ReportDocumentFormat.Html, options: new ReportExportOptions { Html = new HtmlExportOptions { ShowDocumentMap = false } }));

        Assert.DoesNotContain("cfx-map\">", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Csv_separator_and_bom_and_sheet_name()
    {
        var document = new ReportDocument
        {
            Title = "Liste",
            ExportOptions = new ReportExportOptions { Csv = new CsvExportOptions { Separator = "\\t", IncludeBom = false }, Xlsx = new XlsxExportOptions { SheetName = "Müşteriler" } },
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[name]}", Width = 30 }, new TextItem { Text = "x", X = 30, Width = 30 }] },
        };
        PrintedDocument printed = Render(document);

        byte[] csv = ReportDocumentExporter.Export(printed, ReportDocumentFormat.Csv);
        Assert.NotEqual(0xEF, csv[0]);
        Assert.StartsWith("r1\tx\r\n", Encoding.UTF8.GetString(csv), StringComparison.Ordinal);

        using var zip = new ZipArchive(new MemoryStream(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Xlsx)));
        using var reader = new StreamReader(zip.GetEntry("xl/workbook.xml")!.Open());
        Assert.Contains("name=\"Müşteriler\"", reader.ReadToEnd(), StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_reports_option_errors()
    {
        var document = new ReportDocument
        {
            ExportOptions = new ReportExportOptions { PageRange = "a-b", Csv = new CsvExportOptions { Separator = ";;" }, Xlsx = new XlsxExportOptions { SheetName = "a/b" } },
            Detail = new ReportBand(),
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Row("x") }).Fields);

        Assert.Contains(errors, e => e.StartsWith("ExportOptions.PageRange", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("ExportOptions.Csv.Separator", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("ExportOptions.Xlsx.SheetName", StringComparison.Ordinal));
    }
}
