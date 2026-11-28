// ImageTests.cs: Image öğesi: kaynaklar (sabit, alan, adlı görüntü), yerleşim, PNG çözme, PDF ve HTML çıktısı, denetim.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ImageTests
{
    // 2x2 RGBA (satır 1 Up süzgeçli): kırmızı, yarı saydam yeşil / mavi, tam saydam beyaz.
    private const string Rgba = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAF0lEQVR4nGP4z8Dwn+E/QwMTI5j+3wAAPHUG/hQ9sr8AAAAASUVORK5CYII=";

    // 3x1 paletli 1 bit (siyah, beyaz, siyah), tRNS: 0 numaralı renk saydam.
    private const string Palette = "iVBORw0KGgoAAAANSUhEUgAAAAMAAAABAQMAAAAhLob3AAAABlBMVEUAAAD///+l2Z/dAAAAAXRSTlMAQObYZgAAAApJREFUeJxjcAAAAEIAQSk39O8AAAAASUVORK5CYII=";

    // 1x1 16 bit gri (0x8001).
    private const string Gray16 = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABEAAAAABq7kcWAAAAC0lEQVR4nGNoYAQAAQQAgjmbwLoAAAAASUVORK5CYII=";

    // Yalnızca başlıkları olan 3x2 gri JPEG (PDF'e olduğu gibi girer).
    private const string Jpeg = "/9j/4AAQSkZJRgABAQAAAQABAAD/wAALCAACAAMBAREA/9oACAEBAAA/AAD/2Q==";

    private sealed record Product(string Name, byte[]? Photo);

    private static PrintedDocument Render(ReportDocument document, params Product[] products) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(products.Length == 0 ? new[] { new Product("a", null) } : products));

    private static PrintedImage Single(ImageItem item)
    {
        var document = new ReportDocument { ReportHeader = new ReportBand { Height = 20, Items = [item] } };
        return Assert.Single(Assert.Single(Render(document).Pages).Elements.OfType<PrintedImage>());
    }

    [Fact]
    public void Identify_reads_format_and_size()
    {
        Assert.Equal(("image/png", 2, 2), Info(Rgba));
        Assert.Equal(("image/jpeg", 3, 2), Info(Jpeg));
        Assert.Equal(("image/gif", 5, 4), Info(Convert.ToBase64String([.. "GIF89a"u8.ToArray(), 5, 0, 4, 0])));
        Assert.Null(ReportImage.Load("bm90IGFuIGltYWdl", null)); // "not an image"
        Assert.Null(ReportImage.Load("***", null));

        static (string, int, int) Info(string base64)
        {
            ReportImageData image = ReportImage.Load(base64, null)!;
            return (image.ContentType, image.PixelWidth, image.PixelHeight);
        }
    }

    [Fact]
    public void Png_is_decoded_with_filters_palette_transparency_and_16_bits()
    {
        Assert.True(ReportImage.TryDecodePng(Convert.FromBase64String(Rgba), out int w, out int h, out byte[] rgb, out byte[]? alpha));
        Assert.Equal((2, 2), (w, h));
        Assert.Equal(new byte[] { 255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 255 }, rgb);
        Assert.Equal(new byte[] { 255, 128, 255, 0 }, alpha);

        Assert.True(ReportImage.TryDecodePng(Convert.FromBase64String(Palette), out w, out _, out rgb, out alpha));
        Assert.Equal(3, w);
        Assert.Equal(new byte[] { 0, 0, 0, 255, 255, 255, 0, 0, 0 }, rgb);
        Assert.Equal(new byte[] { 0, 255, 0 }, alpha);

        Assert.True(ReportImage.TryDecodePng(Convert.FromBase64String(Gray16), out _, out _, out rgb, out alpha));
        Assert.Equal(new byte[] { 128, 128, 128 }, rgb);
        Assert.Null(alpha);

        Assert.False(ReportImage.TryDecodePng(Convert.FromBase64String(Jpeg), out _, out _, out _, out _));
    }

    [Fact]
    public void Sizing_and_alignment_place_the_image_in_the_box()
    {
        // Kutu 40 x 20 mm; görüntü 2x2 px = 1.5 x 1.5 pt.
        double box = TextLayout.Millimeters(20);

        PrintedImage stretch = Single(new ImageItem { Data = Rgba, Width = 40, Height = 20, Sizing = ImageSizing.Stretch });
        Assert.Equal((0d, 0d, stretch.Width, stretch.Height), (stretch.ImageX, stretch.ImageY, stretch.ImageWidth, stretch.ImageHeight));

        PrintedImage zoom = Single(new ImageItem { Data = Rgba, Width = 40, Height = 20 });
        Assert.Equal(box, zoom.ImageWidth, 3);
        Assert.Equal(box, zoom.ImageHeight, 3);
        Assert.Equal((zoom.Width - box) / 2, zoom.ImageX, 3); // ortada
        Assert.Equal(0, zoom.ImageY, 3);

        PrintedImage normal = Single(new ImageItem { Data = Rgba, Width = 40, Height = 20, Sizing = ImageSizing.Normal, Align = TextAlign.Right, VerticalAlign = VerticalAlign.Bottom });
        Assert.Equal((1.5, 1.5), (normal.ImageWidth, normal.ImageHeight));
        Assert.Equal(normal.Width - 1.5, normal.ImageX, 3);
        Assert.Equal(normal.Height - 1.5, normal.ImageY, 3);

        PrintedImage squeeze = Single(new ImageItem { Data = Rgba, Width = 40, Height = 20, Sizing = ImageSizing.Squeeze });
        Assert.Equal(1.5, squeeze.ImageWidth); // sığıyor: büyütülmez
    }

    [Fact]
    public void Source_reads_a_field_or_a_named_image_per_row()
    {
        var document = new ReportDocument
        {
            Images = { ["Logo"] = "data:image/jpeg;base64," + Jpeg },
            Detail = new ReportBand { Height = 10, Items = [new ImageItem { Source = "Coalesce([photo], 'Logo')", Width = 10, Height = 10 }] },
        };

        PrintedDocument printed = Render(document, new Product("a", Convert.FromBase64String(Rgba)), new Product("b", null));
        List<PrintedImage> images = Assert.Single(printed.Pages).Elements.OfType<PrintedImage>().ToList();

        Assert.Equal(["image/png", "image/jpeg"], images.Select(i => i.ContentType));
    }

    [Fact]
    public void Missing_image_leaves_an_empty_box()
    {
        var document = new ReportDocument { Detail = new ReportBand { Height = 10, Items = [new ImageItem { Source = "[photo]", Width = 10, Height = 10 }] } };

        PrintedPage page = Assert.Single(Render(document).Pages);

        Assert.Empty(page.Elements.OfType<PrintedImage>());
        Assert.Single(page.Elements.OfType<PrintedRectangle>());
    }

    [Fact]
    public void Pdf_embeds_png_with_soft_mask_and_jpeg_once()
    {
        var document = new ReportDocument
        {
            ReportHeader = new ReportBand
            {
                Height = 20,
                Items =
                [
                    new ImageItem { Data = Rgba, Width = 10, Height = 10 },
                    new ImageItem { Data = Jpeg, X = 20, Width = 10, Height = 10 },
                    new ImageItem { Data = Jpeg, X = 40, Width = 10, Height = 10 },
                ],
            },
        };

        string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(Render(document)));

        Assert.Contains("/XObject << /Im1 ", pdf, StringComparison.Ordinal);
        Assert.Contains("/SMask ", pdf, StringComparison.Ordinal);
        Assert.Equal(1, Count(pdf, "/DCTDecode")); // aynı JPEG bir kez
        Assert.Contains("/ColorSpace /DeviceGray /Filter /DCTDecode", pdf, StringComparison.Ordinal);

        static int Count(string text, string part) => (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;
    }

    [Fact]
    public void Html_uses_data_uri()
    {
        string html = ReportDocumentExporter.ToHtml(Render(new ReportDocument { ReportHeader = new ReportBand { Height = 20, Items = [new ImageItem { Data = Rgba }] } }));

        Assert.Contains("<img alt=\"\" src=\"data:image/png;base64,iVBOR", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_reports_unrecognized_image_and_bad_source()
    {
        var document = new ReportDocument
        {
            Images = { ["Bad"] = "bm90IGFuIGltYWdl" },
            Detail = new ReportBand
            {
                Height = 10,
                Items = [new ImageItem { Data = "nope" }, new ImageItem { Source = "[missing]" }, new ImageItem { Data = "Bad" }],
            },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Product("a", null) }).Fields);

        Assert.Contains(errors, e => e.StartsWith("Images[Bad]", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[0]", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[1].Source", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[2]", StringComparison.Ordinal));
    }
}
