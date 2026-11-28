// TextOptionsTests.cs: metin seçenekleri: NullValueText, döndürme (Angle), üç nokta (Trimming), art arda aynı değerler.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class TextOptionsTests
{
    private sealed record Row(string Category, string Product, decimal? Price);

    private static readonly Row[] Rows =
    [
        new("İçecek", "Çay", 12.5m),
        new("İçecek", "Kahve", null),
        new("Şekerleme", "Lokum", 30m),
    ];

    private static PrintedDocument Render(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows));

    private static List<PrintedText> Detail(TextItem item, bool shrink = false) =>
        Assert.Single(Render(new ReportDocument { Detail = new ReportBand { Height = 6, CanShrink = shrink, Items = [item] } }).Pages)
            .Elements.OfType<PrintedText>().ToList();

    [Fact]
    public void NullValueText_replaces_empty_values()
    {
        List<PrintedText> texts = Detail(new TextItem { Text = "Fiyat: {[price]}", Format = "N2", NullValueText = "-", Width = 40 });

        Assert.Equal(["Fiyat: 12,50", "Fiyat: -", "Fiyat: 30,00"], texts.Select(t => string.Join(" ", t.Lines)));
    }

    [Fact]
    public void Suppress_hides_repeated_values()
    {
        List<PrintedText> texts = Detail(new TextItem { Text = "{[category]}", Width = 40, ProcessDuplicates = DuplicateMode.Suppress });

        Assert.Equal([1, 0, 1], texts.Select(t => t.Lines.Count));
        Assert.Equal(texts[0].Height, texts[1].Height);
    }

    [Fact]
    public void SuppressAndShrink_collapses_the_box()
    {
        List<PrintedText> texts = Detail(new TextItem { Text = "{[category]}", Width = 40, ProcessDuplicates = DuplicateMode.SuppressAndShrink }, shrink: true);

        Assert.Equal(0, texts[1].Height);
        Assert.True(texts[2].Y - texts[0].Y < TextLayout.Millimeters(12) - 0.01); // ortadaki bant küçüldü
    }

    [Fact]
    public void Merge_joins_the_borders()
    {
        List<PrintedText> texts = Detail(new TextItem { Text = "{[category]}", Width = 40, BorderWidth = 0.5, ProcessDuplicates = DuplicateMode.Merge });

        Assert.Equal([true, false, true], texts.Select(t => t.BorderTop));
        Assert.Equal([false, true, true], texts.Select(t => t.BorderBottom));
        Assert.Empty(texts[1].Lines);
    }

    [Fact]
    public void Rotated_text_wraps_to_the_box_height_and_is_exported()
    {
        var item = new TextItem { Text = "Dikey başlık metni", Width = 8, Height = 40, Angle = 90, CanGrow = true };
        var document = new ReportDocument { ReportHeader = new ReportBand { Height = 45, Items = [item] } };
        PrintedDocument printed = Render(document);
        PrintedText text = Assert.Single(Assert.Single(printed.Pages).Elements.OfType<PrintedText>());

        Assert.Equal(90, text.Angle);
        Assert.Single(text.Lines); // 40 mm'lik genişliğe sığar
        Assert.Equal(TextLayout.Millimeters(40), text.Height, 3); // büyümez
        Assert.Contains("rotate(-90deg)", ReportDocumentExporter.ToHtml(printed), StringComparison.Ordinal);
        Assert.NotEmpty(ReportDocumentExporter.ToPdf(printed));
    }

    [Fact]
    public void Ellipsis_ends_the_last_visible_line()
    {
        var item = new TextItem { Text = "Çok uzun bir ürün açıklaması burada devam ediyor", Width = 25, Height = 5, CanGrow = false, Trimming = TextTrimming.Ellipsis };
        PrintedText text = Detail(item)[0];

        Assert.Single(text.Lines);
        Assert.EndsWith("…", text.Lines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Ellipsis_trims_by_measure()
    {
        Assert.Equal(["abc", "de…"], TextLayout.Ellipsis(["abc", "def", "ghi"], 2, 3, s => s.Length));
        Assert.Equal(["ab…"], TextLayout.Ellipsis(["abcdef"], 1, 3, s => s.Length)); // tek satır taşıyor
        Assert.Equal(["abc"], TextLayout.Ellipsis(["abc"], 1, 3, s => s.Length));
    }

    [Fact]
    public void Validate_rejects_odd_angles()
    {
        var document = new ReportDocument { Detail = new ReportBand { Items = [new TextItem { Text = "x", Angle = 400 }] } };

        Assert.Contains(ReportDocumentJson.Validate(document, ReportDataSet.From(Rows).Fields), e => e.Contains("Angle", StringComparison.Ordinal));
    }
}
