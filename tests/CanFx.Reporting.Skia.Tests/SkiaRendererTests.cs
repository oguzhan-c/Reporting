// SkiaRendererTests.cs: Skia ile PNG / JPEG: boyut (çözünürlük), renkler, metin, saydamlık, tek görüntüde sayfalar, ZIP, DI kaydı.
using System.Globalization;
using System.IO.Compression;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace CanFx.Reporting.Skia.Tests;

public sealed class SkiaRendererTests
{
    private const double Width = 200, Height = 100;

    private static PrintedDocument Document(params PrintedPage[] pages) => new(Width, Height, pages);

    private static PrintedPage Page(int number) => new(number,
    [
        new PrintedRectangle(10, 10, 40, 20) { Fill = "#FF0000" },
        new PrintedLine(0, 50, 200, 0) { Color = "#0000FF", Thickness = 2 },
        new PrintedPath(60, 10, 40, 40) { Points = [new(0, 40), new(20, 0), new(40, 40)], Closed = true, Fill = "#00FF00" },
        new PrintedText(110, 10, 80, 30, ["Merhaba Dünya", "İkinci satır"]) { FontSize = 12, LineHeight = 14, Bold = true, Color = "#000000", Underline = true },
        new PrintedText(10, 60, 30, 30, ["Dikey"]) { FontSize = 8, LineHeight = 10, Angle = 90, BorderWidth = 1, BorderTop = true, BorderBottom = true, BorderLeft = true, BorderRight = true },
    ]);

    private static readonly SkiaReportImageRenderer Renderer = new();

    private static ImageExportOptions Options(int resolution = 72, bool transparent = false) => new() { Resolution = resolution, Quality = 90, Transparent = transparent };

    private static SKBitmap Decode(byte[] file) => SKBitmap.Decode(file) ?? throw new InvalidOperationException("çözülemedi");

    [Fact]
    public void Png_has_the_page_size_at_the_resolution_and_draws_shapes()
    {
        byte[] png = Renderer.Render(Document(Page(1)), [Page(1)], ReportDocumentFormat.Png, Options(144), null);

        using SKBitmap bitmap = Decode(png);
        Assert.Equal(400, bitmap.Width);
        Assert.Equal(200, bitmap.Height);
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(60, 40));       // kutunun ortası (30, 20) pt
        Assert.Equal(new SKColor(255, 255, 255), bitmap.GetPixel(4, 4));     // boş alan
        Assert.Equal(new SKColor(0, 0, 255), bitmap.GetPixel(300, 100));     // çizgi (150, 50) pt
        Assert.Equal(new SKColor(0, 255, 0), bitmap.GetPixel(160, 70));      // üçgenin içi (80, 35) pt
    }

    [Fact]
    public void Text_is_drawn_inside_its_box()
    {
        PrintedPage page = new(1, [new PrintedText(10, 10, 180, 40, ["MMMMMMMM"]) { FontSize = 24, LineHeight = 28 }]);
        using SKBitmap bitmap = Decode(Renderer.Render(Document(page), [page], ReportDocumentFormat.Png, Options(), null));

        int dark = 0;
        for (int x = 10; x < 190; x++)
        {
            for (int y = 10; y < 50; y++)
            {
                if (bitmap.GetPixel(x, y).Red < 128)
                    dark++;
            }
        }

        Assert.True(dark > 200, dark.ToString(CultureInfo.InvariantCulture));
        Assert.Equal(new SKColor(255, 255, 255), bitmap.GetPixel(5, 60));
    }

    [Fact]
    public void Transparent_png_keeps_empty_areas_clear_and_jpeg_is_white()
    {
        using SKBitmap png = Decode(Renderer.Render(Document(Page(1)), [Page(1)], ReportDocumentFormat.Png, Options(transparent: true), null));
        Assert.Equal(0, png.GetPixel(2, 2).Alpha);

        byte[] jpeg = Renderer.Render(Document(Page(1)), [Page(1)], ReportDocumentFormat.Jpeg, Options(transparent: true), null);
        Assert.Equal(new byte[] { 0xFF, 0xD8 }, jpeg[..2]);
        using SKBitmap decoded = Decode(jpeg);
        Assert.True(decoded.GetPixel(2, 2).Red > 240);
    }

    [Fact]
    public void Single_file_stacks_the_pages()
    {
        byte[] png = Renderer.Render(Document(Page(1), Page(2)), [Page(1), Page(2)], ReportDocumentFormat.Png, Options(), null);

        using SKBitmap bitmap = Decode(png);
        Assert.Equal(200, bitmap.Width);
        Assert.Equal(200, bitmap.Height);
        Assert.Equal(new SKColor(255, 0, 0), bitmap.GetPixel(30, 120)); // ikinci sayfanın kutusu
    }

    [Fact]
    public void Images_are_drawn_scaled_into_their_rectangle()
    {
        using var source = new SKBitmap(2, 2);
        source.Erase(new SKColor(255, 0, 255));
        using SKData encoded = source.Encode(SKEncodedImageFormat.Png, 100);
        PrintedPage page = new(1, [new PrintedImage(20, 20, 50, 50) { Data = encoded.ToArray(), PixelWidth = 2, PixelHeight = 2, ImageWidth = 50, ImageHeight = 50 }]);

        using SKBitmap bitmap = Decode(Renderer.Render(Document(page), [page], ReportDocumentFormat.Png, Options(), null));
        Assert.Equal(new SKColor(255, 0, 255), bitmap.GetPixel(45, 45));
        Assert.Equal(new SKColor(255, 255, 255), bitmap.GetPixel(80, 80));
    }

    [Fact]
    public void Registered_renderer_exports_pages_as_a_zip_of_pngs()
    {
        var services = new ServiceCollection();
        services.AddCanReporting().AddSkiaImageExport();
        using ServiceProvider provider = services.BuildServiceProvider();
        IReportImageRenderer renderer = provider.GetRequiredService<IReportImageRenderer>();

        byte[] file = ReportDocumentExporter.Export(Document(Page(1), Page(2)), ReportDocumentFormat.Png, images: renderer);

        using var zip = new ZipArchive(new MemoryStream(file));
        Assert.Equal(2, zip.Entries.Count);
        using var first = new MemoryStream();
        zip.Entries[0].Open().CopyTo(first);
        using SKBitmap bitmap = Decode(first.ToArray());
        Assert.Equal(267, bitmap.Width); // 200 pt, 96 nokta / inç
    }
}
