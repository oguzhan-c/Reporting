// PdfContentRenderTests.cs: PDF içeriği öğesi PNG'de: yollar ve renkler, gömülü TrueType metin, görüntü, döndürme, izin şifreli PDF.
using System.Globalization;
using System.Text;
using CanFx.Reporting.Documents;
using CanFx.Reporting.Documents.Tests;
using SkiaSharp;

namespace CanFx.Reporting.Skia.Tests;

public sealed class PdfContentRenderTests
{
    private static readonly SkiaReportImageRenderer Renderer = new();

    /// <summary>Kaynak PDF'in ilk sayfası, aynı ölçüde bir belgenin tamamını kaplayarak 72 dpi'da çizilir.</summary>
    private static SKBitmap Render(byte[] source, double width, double height)
    {
        var page = new PrintedPage(1, [new PrintedPdfPage(0, 0, width, height) { Data = source, PageWidth = width, PageHeight = height }]);
        byte[] png = Renderer.Render(new PrintedDocument(width, height, [page]), [page], ReportDocumentFormat.Png, new ImageExportOptions { Resolution = 72 }, null);
        return SKBitmap.Decode(png) ?? throw new InvalidOperationException("çözülemedi");
    }

    private static byte[] Pdf(PdfExportOptions? options, ReportFontCollection? fonts, params PrintedElement[] elements) =>
        ReportDocumentExporter.ToPdf(new PrintedDocument(200, 100, [new PrintedPage(1, elements)]), fonts: fonts, options: options);

    private static int Dark(SKBitmap bitmap, SKRectI area)
    {
        int count = 0;
        for (int x = area.Left; x < area.Right; x++)
        {
            for (int y = area.Top; y < area.Bottom; y++)
            {
                if (bitmap.GetPixel(x, y).Red < 100)
                    count++;
            }
        }

        return count;
    }

    [Fact]
    public void Paths_and_colors_are_drawn_where_the_pdf_draws_them()
    {
        byte[] source = Pdf(null, null, new PrintedRectangle(10, 10, 40, 20) { Fill = "#FF0000" }, new PrintedLine(0, 80, 200, 0) { Color = "#0000FF", Thickness = 4 });

        using SKBitmap bitmap = Render(source, 200, 100);
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(30, 20));
        Assert.Equal(new SKColor(255, 255, 255), bitmap.GetPixel(100, 40));
        Assert.Equal(new SKColor(0, 0, 255), bitmap.GetPixel(100, 80));
    }

    [Fact]
    public void Embedded_truetype_text_uses_the_glyph_outlines()
    {
        var fonts = new ReportFontCollection().Add("Test Sans", TestFont.Build());
        byte[] source = Pdf(null, fonts, new PrintedText(10, 20, 180, 50, ["AAAA"]) { FontFamily = "Test Sans", FontSize = 40, LineHeight = 48 });
        Assert.Contains("/FontFile2", Encoding.Latin1.GetString(source), StringComparison.Ordinal);

        using SKBitmap bitmap = Render(source, 200, 100);
        // 'A' glifi dolu kutu (0,05-0,55 em × 0,7 em): dört kutu ≈ 4 × 20 × 28 pt koyu.
        Assert.True(Dark(bitmap, new SKRectI(0, 0, 200, 100)) > 1800, "gömülü glifler çizilmedi");
    }

    [Fact]
    public void Images_in_the_source_are_drawn()
    {
        using var red = new SKBitmap(4, 4);
        red.Erase(new SKColor(255, 0, 0));
        using SKData encoded = red.Encode(SKEncodedImageFormat.Png, 100);
        byte[] source = Pdf(null, null, new PrintedImage(100, 20, 40, 40) { Data = encoded.ToArray(), PixelWidth = 4, PixelHeight = 4, ImageWidth = 40, ImageHeight = 40 });

        using SKBitmap bitmap = Render(source, 200, 100);
        SKColor pixel = bitmap.GetPixel(120, 40);
        Assert.True(pixel.Red > 200 && pixel.Green < 60 && pixel.Blue < 60, pixel.ToString());
        Assert.Equal(new SKColor(255, 255, 255), bitmap.GetPixel(60, 40));
    }

    [Fact]
    public void Rotated_pages_are_drawn_upright()
    {
        // 200 × 100 sayfa, /Rotate 90: görünen 100 × 200; soldaki şerit üste gelir.
        byte[] source = Classic(
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Rotate 90 /Contents 4 0 R /Resources << >> >>",
            "<< /Length 24 >>\nstream\n1 0 0 rg 0 0 50 100 re f\nendstream");

        using SKBitmap bitmap = Render(source, 100, 200);
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(50, 25));
        Assert.Equal(new SKColor(255, 255, 255), bitmap.GetPixel(50, 150));
    }

    [Fact]
    public void Permission_only_encrypted_pdf_is_drawn()
    {
        byte[] source = Pdf(new PdfExportOptions { OwnerPassword = "sahip", AllowPrint = false }, null, new PrintedRectangle(10, 10, 40, 20) { Fill = "#00FF00" });

        using SKBitmap bitmap = Render(source, 200, 100);
        Assert.Equal(new SKColor(0, 255, 0), bitmap.GetPixel(30, 20));
    }

    private static byte[] Classic(params string[] bodies)
    {
        var output = new MemoryStream();
        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));
        Write("%PDF-1.4\n");
        var offsets = new List<long>();
        for (int i = 0; i < bodies.Length; i++)
        {
            offsets.Add(output.Position);
            Write(string.Create(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{bodies[i]}\nendobj\n"));
        }

        long xref = output.Position;
        Write(string.Create(CultureInfo.InvariantCulture, $"xref\n0 {bodies.Length + 1}\n0000000000 65535 f \n"));
        foreach (long offset in offsets)
            Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write(string.Create(CultureInfo.InvariantCulture, $"trailer\n<< /Size {bodies.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"));
        return output.ToArray();
    }
}
