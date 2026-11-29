// BandStyleTests.cs: yazı biçimi mirası (rapor → bant → öğe), bant kenarlığı ve alt bantlar.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class BandStyleTests
{
    private sealed record Row(string Name);

    private static readonly Row[] Rows = [new("a"), new("b")];

    private static PrintedDocument Render(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows));

    [Fact]
    public void Font_settings_are_inherited_from_report_and_band()
    {
        PrintedDocument printed = Render(new ReportDocument
        {
            DefaultStyle = new ReportStyle { FontSize = 12, Color = "#112233", Background = "#FF0000" },
            Styles = { ["Koyu"] = new ReportStyle { Bold = true } },
            Detail = new ReportBand
            {
                Height = 8,
                Style = "Koyu",
                Items = [new TextItem { Text = "{[name]}", Width = 30 }, new TextItem { Text = "x", X = 30, Width = 20, FontSize = 7 }],
            },
        });

        List<PrintedText> texts = printed.Pages[0].Elements.OfType<PrintedText>().ToList();
        PrintedText name = texts.First(t => t.Lines[0] == "a");
        Assert.Equal(12, name.FontSize);
        Assert.True(name.Bold);
        Assert.Equal("#112233", name.Color);
        Assert.Null(name.Background); // arka plan miras kalmaz
        Assert.Equal(7, texts.First(t => t.Lines[0] == "x").FontSize); // öğenin kendi değeri önce
    }

    [Fact]
    public void Band_border_and_sub_bands_print_under_the_band()
    {
        PrintedDocument printed = Render(new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                BorderWidth = 1,
                BorderColor = "#00FF00",
                Items = [new TextItem { Text = "{[name]}", Width = 30 }],
                SubBands =
                [
                    new ReportBand { Height = 5, Items = [new TextItem { Text = "alt {[name]}", Width = 30 }] },
                    new ReportBand { Height = 5, Visible = "[name] = 'b'", Items = [new TextItem { Text = "yalnız b", Width = 30 }] },
                ],
            },
        });

        List<PrintedText> texts = printed.Pages[0].Elements.OfType<PrintedText>().ToList();
        Assert.Equal(["a", "alt a", "b", "alt b", "yalnız b"], texts.Select(t => t.Lines[0]));
        Assert.True(texts[1].Y > texts[0].Y && texts[2].Y > texts[1].Y);
        Assert.Equal(2, printed.Pages[0].Elements.OfType<PrintedRectangle>().Count(r => r.BorderColor == "#00FF00"));
    }

    [Fact]
    public void Unknown_band_style_is_reported()
    {
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(new ReportDocument { Detail = new ReportBand { Style = "Yok" } }, ReportDataSet.From(Rows).Fields);

        Assert.Contains(errors, e => e.Contains("Detail.Style", StringComparison.Ordinal));
    }
}
