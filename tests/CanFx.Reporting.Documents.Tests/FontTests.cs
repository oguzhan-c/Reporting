// FontTests.cs: TrueType okuma, alt küme, metin ölçüsü ve PDF/HTML'e gömme.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class FontTests
{
    private static readonly Sale[] Sales = [new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15))];

    private static ReportFontCollection Fonts() => new ReportFontCollection().Add("Test Sans", TestFont.Build(), bold: TestFont.Build("TestSans-Bold", bold: true));

    private static ReportDocument Document(string? font = "Test Sans") => new()
    {
        Title = "Yazı tipi",
        Font = font,
        ReportHeader = new ReportBand { Height = 10, Items = [new TextItem { Text = "AğB", Width = 80 }, new TextItem { Y = 5, Text = "ZA", Bold = true, Width = 80 }] },
    };

    private static ReportDocumentEngine Engine(ReportFontCollection? fonts) =>
        new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }, fonts);

    [Fact]
    public void Reads_metrics_and_character_map()
    {
        var font = new TrueTypeFont(TestFont.Build());

        Assert.Equal(1000, font.UnitsPerEm);
        Assert.Equal(800, font.Ascender);
        Assert.Equal(-200, font.Descender);
        Assert.Equal("TestSans-Regular", font.PostScriptName);
        Assert.Equal(1, font.GlyphId('A'));
        Assert.Equal(2, font.GlyphId('ğ'));
        Assert.Equal(0, font.GlyphId('Q')); // yok: .notdef
        Assert.Equal((600 + 550 + 620) * 10 / 1000.0, font.Width("AğB", 10), 6);
    }

    [Fact]
    public void Directory_groups_files_by_family_and_style()
    {
        string directory = Path.Combine(Path.GetTempPath(), "canfx-fonts-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "a.ttf"), TestFont.Build("TestSans-Bold", bold: true));
            File.WriteAllBytes(Path.Combine(directory, "b.ttf"), TestFont.Build());
            File.WriteAllBytes(Path.Combine(directory, "c.ttf"), TestFont.Build("Other-Regular", family: "Other"));

            var fonts = new ReportFontCollection();
            IReadOnlyList<string> families = fonts.AddDirectory(directory);

            Assert.Equal(["Other", "Test Sans"], families.Order(StringComparer.Ordinal));
            Assert.Equal("TestSans-Regular", fonts.Face("Test Sans", bold: false, italic: false)!.PostScriptName);
            Assert.Equal("TestSans-Bold", fonts.Face("Test Sans", bold: true, italic: false)!.PostScriptName);
            Assert.Equal("Other-Regular", fonts.Face("Other", bold: true, italic: false)!.PostScriptName); // kalın yok: düz
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public void Subset_keeps_used_glyphs_and_their_components()
    {
        var font = new TrueTypeFont(TestFont.Build());

        byte[] subset = font.Subset([3]); // 'B' bileşik: 'A' (1) de kalmalı

        Assert.True(TestFont.GlyphLength(subset, 3) > 0);
        Assert.True(TestFont.GlyphLength(subset, 1) > 0);
        Assert.True(TestFont.GlyphLength(subset, 0) > 0); // .notdef her zaman
        Assert.Equal(0, TestFont.GlyphLength(subset, 2));
        Assert.Equal(0, TestFont.GlyphLength(subset, 4));
    }

    [Fact]
    public void Rejects_files_that_are_not_truetype()
    {
        Assert.Throws<ReportDefinitionException>(() => new TrueTypeFont(Encoding.ASCII.GetBytes("OTTO and more bytes")));
        Assert.Throws<ReportDefinitionException>(() => new TrueTypeFont(new byte[40]));
    }

    [Fact]
    public void Text_is_measured_and_marked_with_the_family()
    {
        PrintedDocument document = Engine(Fonts()).Render(Document(), ReportDataSet.From(Sales));

        List<PrintedText> texts = document.Pages[0].Elements.OfType<PrintedText>().ToList();
        Assert.All(texts, t => Assert.Equal("Test Sans", t.FontFamily));
    }

    [Fact]
    public void Unknown_family_falls_back_to_helvetica()
    {
        PrintedDocument document = Engine(Fonts()).Render(Document("Nope"), ReportDataSet.From(Sales));

        Assert.All(document.Pages[0].Elements.OfType<PrintedText>(), t => Assert.Null(t.FontFamily));
    }

    [Fact]
    public void Wrapping_uses_the_font_widths()
    {
        // 18 mm (51 pt): Helvetica'da "ZZZZ ZZZZ" 46,5 pt (sığar), test yazı tipinde 52,7 pt (sığmaz).
        var document = new ReportDocument
        {
            Font = "Test Sans",
            ReportHeader = new ReportBand { Height = 10, Items = [new TextItem { Text = "ZZZZ ZZZZ ZZZZ ZZZZ", Width = 18, Padding = 0 }] },
        };

        PrintedText withFont = Engine(Fonts()).Render(document, ReportDataSet.From(Sales)).Pages[0].Elements.OfType<PrintedText>().Single();
        PrintedText helvetica = Engine(null).Render(document, ReportDataSet.From(Sales)).Pages[0].Elements.OfType<PrintedText>().Single();

        Assert.True(withFont.Lines.Count > helvetica.Lines.Count, $"{withFont.Lines.Count} / {helvetica.Lines.Count}");
    }

    [Fact]
    public void Pdf_embeds_a_type0_subset_with_widths_and_unicode_map()
    {
        ReportFontCollection fonts = Fonts();
        PrintedDocument document = Engine(fonts).Render(Document(), ReportDataSet.From(Sales));

        string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(document, fonts: fonts));

        Assert.Contains("/Subtype /Type0", pdf, StringComparison.Ordinal);
        Assert.Contains("/Encoding /Identity-H", pdf, StringComparison.Ordinal);
        Assert.Contains("+TestSans-Regular", pdf, StringComparison.Ordinal);
        Assert.Contains("+TestSans-Bold", pdf, StringComparison.Ordinal);
        Assert.Contains("/W [1 [600] 2 [550] 3 [620]]", pdf, StringComparison.Ordinal);
        Assert.Contains("/FontFile2", pdf, StringComparison.Ordinal);
        Assert.Contains("/ToUnicode", pdf, StringComparison.Ordinal);
        Assert.Contains("/CIDToGIDMap /Identity", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Pdf_without_fonts_still_uses_helvetica()
    {
        PrintedDocument document = Engine(null).Render(Document(), ReportDataSet.From(Sales));

        string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(document));

        Assert.DoesNotContain("/Type0", pdf, StringComparison.Ordinal);
        Assert.Contains("/BaseFont /Helvetica", pdf, StringComparison.Ordinal);
    }

    [Fact]
    public void Html_embeds_used_faces()
    {
        ReportFontCollection fonts = Fonts();
        PrintedDocument document = Engine(fonts).Render(Document(), ReportDataSet.From(Sales));

        string html = ReportDocumentExporter.ToHtml(document, fonts);

        Assert.Contains("@font-face{font-family:'Test Sans'", html, StringComparison.Ordinal);
        Assert.Contains("font-weight:bold", html, StringComparison.Ordinal);
        Assert.Contains("font-family:'Test Sans',Helvetica", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Document_font_survives_json_and_localization()
    {
        ReportDocument document = Document();
        document.Translations["en"] = new Dictionary<string, string> { ["Yazı tipi"] = "Font" };

        ReportDocument read = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));

        Assert.Equal("Test Sans", read.Font);
        Assert.Equal("Test Sans", read.Localize(CultureInfo.GetCultureInfo("en")).Font);
    }
}
