// WordExportTests.cs: Word (DOCX) çıktısı: paket parçaları, sayfa başına bölüm, metin kutuları, bağlantı, yer imi, görüntü.
using System.Globalization;
using System.IO.Compression;
using System.Xml.Linq;

namespace CanFx.Reporting.Documents.Tests;

public sealed class WordExportTests
{
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAF0lEQVR4nGP4z8Dwn+E/QwMTI5j+3wAAPHUG/hQ9sr8AAAAASUVORK5CYII=";
    private static readonly XNamespace W = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";

    private sealed record Row(string Name, int Id);

    private static PrintedDocument Render(ReportDocument document, int rows) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Enumerable.Range(1, rows).Select(i => new Row($"Satır <{i}> & ğü", i))));

    private static ReportDocument Sample() => new()
    {
        Title = "Rapor & Liste",
        Detail = new ReportBand
        {
            Height = 150, // A4 gövdesi 267 mm: satır başına bir sayfa
            Items =
            [
                new TextItem { Text = "{[name]}", Width = 60, Bold = true, Url = "https://ornek.com/{[id]}", Anchor = "s{[id]}", BorderWidth = 1, BorderSides = "Bottom" },
                new TextItem { Text = "başa dön", X = 70, Width = 30, Url = "#s1", Angle = 90, Height = 30 },
                new LineItem { Y = 40, Width = 100, Height = 0 },
                new RectangleItem { Y = 50, Width = 20, Height = 10, Fill = "#FF0000" },
                new ImageItem { Data = Png, Y = 70, Width = 20, Height = 20 },
            ],
        },
    };

    private static ZipArchive Docx(PrintedDocument printed) =>
        new(new MemoryStream(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Docx)));

    private static string Part(ZipArchive zip, string path)
    {
        using var reader = new StreamReader(zip.GetEntry(path)!.Open());
        return reader.ReadToEnd();
    }

    [Fact]
    public void Docx_has_package_parts_and_one_section_per_page()
    {
        PrintedDocument printed = Render(Sample(), 3);
        Assert.Equal(3, printed.Pages.Count);
        using ZipArchive zip = Docx(printed);

        Assert.NotNull(zip.GetEntry("[Content_Types].xml"));
        Assert.NotNull(zip.GetEntry("word/styles.xml"));
        XDocument document = XDocument.Parse(Part(zip, "word/document.xml")); // iyi biçimli
        Assert.Equal(3, document.Descendants(W + "sectPr").Count());
        XElement size = document.Descendants(W + "pgSz").First();
        Assert.Equal(((long)Math.Round(printed.PageWidth * 20)).ToString(CultureInfo.InvariantCulture), (string?)size.Attribute(W + "w"));
        Assert.Contains("<dc:title>Rapor &amp; Liste</dc:title>", Part(zip, "docProps/core.xml"), StringComparison.Ordinal);
        Assert.Equal("docx", ReportDocumentExporter.FileExtension(ReportDocumentFormat.Docx).TrimStart('.'));
    }

    [Fact]
    public void Docx_keeps_text_links_anchors_and_images()
    {
        using ZipArchive zip = Docx(Render(Sample(), 2));
        XDocument document = XDocument.Parse(Part(zip, "word/document.xml"));
        string xml = document.ToString();

        Assert.Contains(document.Descendants(W + "t"), t => t.Value == "Satır <1> & ğü");
        Assert.Contains(document.Descendants(W + "hyperlink"), h => (string?)h.Attribute(W + "anchor") == "cfx1");
        Assert.Contains(document.Descendants(W + "bookmarkStart"), b => (string?)b.Attribute(W + "name") == "cfx1");
        Assert.Contains("vert=\"vert270\"", xml, StringComparison.Ordinal); // 90°: aşağıdan yukarı metin
        Assert.Contains("prst=\"line\"", xml, StringComparison.Ordinal);
        Assert.Contains("srgbClr val=\"FF0000\"", xml, StringComparison.Ordinal);

        string rels = Part(zip, "word/_rels/document.xml.rels");
        Assert.Contains("Target=\"https://ornek.com/1\" TargetMode=\"External\"", rels, StringComparison.Ordinal);
        Assert.Contains("media/image1.png", rels, StringComparison.Ordinal);
        Assert.NotNull(zip.GetEntry("word/media/image1.png"));
        Assert.Contains("Extension=\"png\"", Part(zip, "[Content_Types].xml"), StringComparison.Ordinal);
    }
}
