// TextFormatsTests.cs: düz metin (satır / sütun yerleşimi, sayfa ayırıcı), RTF (çerçeve, Unicode, şekil, resim), MHT (MIME parçaları).
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class TextFormatsTests
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4z8DwHwAFAAH/iZk9HQAAAABJRU5ErkJggg==");

    private static PrintedDocument Document() => new(595, 842,
    [
        new PrintedPage(1,
        [
            new PrintedText(40, 40, 100, 12, ["Müşteri"]) { LineHeight = 12, Bold = true },
            new PrintedText(200, 41, 80, 12, ["Tutar"]) { LineHeight = 12, Align = TextAlign.Right },
            new PrintedText(40, 60, 100, 24, ["Ayşe", "Çınar"]) { LineHeight = 12, Color = "#FF0000" },
            new PrintedRectangle(30, 30, 300, 80) { BorderColor = "#0000FF", BorderWidth = 1 },
            new PrintedImage(400, 40, 20, 20) { Data = Png, PixelWidth = 1, PixelHeight = 1, ImageWidth = 20, ImageHeight = 20 },
        ]),
        new PrintedPage(2, [new PrintedText(40, 40, 100, 12, ["İkinci"]) { LineHeight = 12 }]),
    ])
    { Title = "Satış {Rapor}" };

    [Fact]
    public void Text_keeps_rows_and_columns_and_separates_pages()
    {
        string text = ReportDocumentTextFormats.ToText(Document());

        string[] pages = text.Split('\f');
        Assert.Equal(2, pages.Length);
        string[] lines = pages[0].TrimEnd('\n').Split('\n');
        Assert.StartsWith("Müşteri", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("Tutar", lines[0], StringComparison.Ordinal);
        Assert.Contains("  ", lines[0], StringComparison.Ordinal); // sütun boşluğu
        Assert.Equal("Ayşe", lines[1]);
        Assert.Equal("Çınar", lines[2]);
        Assert.Equal("İkinci\n", pages[1]);
    }

    [Fact]
    public void Rtf_positions_frames_and_escapes_unicode()
    {
        string rtf = Encoding.ASCII.GetString(ReportDocumentTextFormats.ToRtf(Document()));

        Assert.StartsWith("{\\rtf1", rtf, StringComparison.Ordinal);
        Assert.EndsWith("}", rtf, StringComparison.Ordinal);
        Assert.Contains("\\posx800\\posy800", rtf, StringComparison.Ordinal); // 40 pt = 800 twip
        Assert.Contains("M\\u252?\\u351?teri", rtf, StringComparison.Ordinal);
        Assert.Contains("\\b ", rtf, StringComparison.Ordinal);
        Assert.Contains("\\qr", rtf, StringComparison.Ordinal);
        Assert.Contains("\\line ", rtf, StringComparison.Ordinal);
        Assert.Contains("\\red255\\green0\\blue0;", rtf, StringComparison.Ordinal);
        Assert.Contains("{\\sn shapeType}{\\sv 1}", rtf, StringComparison.Ordinal);
        Assert.Contains("\\pngblip", rtf, StringComparison.Ordinal);
        Assert.Contains("\\page", rtf, StringComparison.Ordinal);
        Assert.Contains("Sat\\u305?\\u351? \\{Rapor\\}", rtf, StringComparison.Ordinal);
    }

    [Fact]
    public void Mht_moves_embedded_images_into_parts()
    {
        byte[] file = ReportDocumentExporter.Export(Document(), ReportDocumentFormat.Mht);
        string mht = Encoding.ASCII.GetString(file);

        Assert.Contains("Content-Type: multipart/related; type=\"text/html\"", mht, StringComparison.Ordinal);
        Assert.Contains("Content-Location: part1.png", mht, StringComparison.Ordinal);
        Assert.Contains("Subject: =?utf-8?B?", mht, StringComparison.Ordinal);
        string boundary = mht.Split("boundary=\"")[1].Split('"')[0];
        string htmlPart = mht.Split("--" + boundary)[1];
        string html = Encoding.UTF8.GetString(Convert.FromBase64String(string.Concat(htmlPart.Split("\r\n\r\n", 2)[1].Split("\r\n"))));
        Assert.Contains("src=\"part1.png\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data:image/png", html, StringComparison.Ordinal);
        Assert.Equal("multipart/related", ReportDocumentExporter.ContentType(ReportDocumentFormat.Mht));
    }

    [Fact]
    public void Formats_have_types_and_extensions()
    {
        Assert.Equal(".rtf", ReportDocumentExporter.FileExtension(ReportDocumentFormat.Rtf));
        Assert.Equal("text/plain; charset=utf-8", ReportDocumentExporter.ContentType(ReportDocumentFormat.Text));
        Assert.Equal("Müşteri", Encoding.UTF8.GetString(ReportDocumentExporter.Export(Document(), ReportDocumentFormat.Text)).Split(' ')[0]);
    }
}
