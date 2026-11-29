// ImageExportTests.cs: PNG / JPEG sözleşmesi: çizici yoksa hata, sayfa başına ZIP, tek görüntü, MIME / uzantı, boyut sınırı, seçenekler.
using System.IO.Compression;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ImageExportTests
{
    /// <summary>Çağrıları kaydeden sahte çizici: sayfa numaralarını bayt olarak döner.</summary>
    private sealed class FakeRenderer : IReportImageRenderer
    {
        public List<(IReadOnlyList<PrintedPage> Pages, ReportDocumentFormat Format, ImageExportOptions Options)> Calls { get; } = [];

        public byte[] Render(PrintedDocument document, IReadOnlyList<PrintedPage> pages, ReportDocumentFormat format, ImageExportOptions options, ReportFontCollection? fonts)
        {
            Calls.Add((pages, format, options));
            return [.. pages.Select(p => (byte)p.Number)];
        }
    }

    private static PrintedDocument Document(int pages) =>
        new(595, 842, Enumerable.Range(1, pages).Select(n => new PrintedPage(n, [new PrintedText(10, 10, 100, 12, [$"Sayfa {n}"])])).ToList());

    [Fact]
    public void Without_a_renderer_images_are_reported()
    {
        var error = Assert.Throws<ReportDefinitionException>(() => ReportDocumentExporter.Export(Document(1), ReportDocumentFormat.Png));
        Assert.Contains("AddSkiaImageExport", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void One_page_is_a_single_image_with_defaults()
    {
        var renderer = new FakeRenderer();
        byte[] file = ReportDocumentExporter.Export(Document(1), ReportDocumentFormat.Png, images: renderer);

        Assert.Equal(new byte[] { 1 }, file);
        (IReadOnlyList<PrintedPage> pages, ReportDocumentFormat format, ImageExportOptions options) = Assert.Single(renderer.Calls);
        Assert.Single(pages);
        Assert.Equal(ReportDocumentFormat.Png, format);
        Assert.Equal(96, options.Resolution);
        Assert.Equal(90, options.Quality);
        Assert.Equal("image/png", ReportDocumentExporter.ContentType(ReportDocumentFormat.Png, file));
        Assert.Equal(".png", ReportDocumentExporter.FileExtension(ReportDocumentFormat.Png, file));
    }

    [Fact]
    public void Several_pages_are_zipped_one_file_per_page()
    {
        var renderer = new FakeRenderer();
        byte[] file = ReportDocumentExporter.Export(Document(3), ReportDocumentFormat.Jpeg, images: renderer);

        Assert.Equal(3, renderer.Calls.Count);
        using var zip = new ZipArchive(new MemoryStream(file));
        Assert.Equal(["001.jpg", "002.jpg", "003.jpg"], zip.Entries.Select(e => e.FullName));
        using var second = new MemoryStream();
        zip.Entries[1].Open().CopyTo(second);
        Assert.Equal(new byte[] { 2 }, second.ToArray());
        Assert.Equal("application/zip", ReportDocumentExporter.ContentType(ReportDocumentFormat.Jpeg, file));
        Assert.Equal(".zip", ReportDocumentExporter.FileExtension(ReportDocumentFormat.Jpeg, file));
    }

    [Fact]
    public void Single_file_gets_every_page_and_page_range_applies()
    {
        var renderer = new FakeRenderer();
        var options = new ReportExportOptions { PageRange = "2-", Image = new ImageExportOptions { SingleFile = true, Resolution = 1000, Quality = 0 } };
        byte[] file = ReportDocumentExporter.Export(Document(3), ReportDocumentFormat.Png, options: options, images: renderer);

        Assert.Equal(new byte[] { 2, 3 }, file);
        ImageExportOptions resolved = Assert.Single(renderer.Calls).Options;
        Assert.Equal(600, resolved.Resolution);
        Assert.Equal(1, resolved.Quality);
    }

    [Fact]
    public void Too_large_single_images_are_refused()
    {
        var options = new ReportExportOptions { Image = new ImageExportOptions { SingleFile = true, Resolution = 600 } };
        Assert.Throws<ReportDefinitionException>(() => ReportDocumentExporter.Export(Document(40), ReportDocumentFormat.Png, options: options, images: new FakeRenderer()));
    }

    [Fact]
    public void Report_options_are_validated()
    {
        var document = new ReportDocument
        {
            ExportOptions = new ReportExportOptions { Image = new ImageExportOptions { Resolution = 10, Quality = 101 } },
            Detail = new ReportBand { Height = 5 },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, []);
        Assert.Contains(errors, e => e.Contains("Image.Resolution", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Image.Quality", StringComparison.Ordinal));
    }
}
