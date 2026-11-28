// RulesVisibilityTests.cs: kurallar her öğede (çizgi, dikdörtgen, panel), kuralla gizleme (öğe, bant), stil sayfası.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class RulesVisibilityTests
{
    private sealed record Row(string Name, decimal Amount);

    private static readonly Row[] Rows = [new("a", 5m), new("b", -3m), new("c", 12m)];

    private static PrintedDocument Render(ReportDocument document, ReportDocumentSources? sources = null) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows), sources: sources);

    private static List<string> Texts(PrintedDocument printed) =>
        printed.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines)).ToList();

    [Fact]
    public void Rule_hides_item_and_band()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                Rules = [new FormattingRule { Condition = "[amount] > 10", Visible = false }],
                Items =
                [
                    new TextItem { Text = "{[name]}", Width = 20 },
                    new TextItem { Text = "eksi", X = 20, Width = 20, Rules = [new FormattingRule { Condition = "[amount] >= 0", Visible = false }] },
                ],
            },
        };

        Assert.Equal(["a", "b", "eksi"], Texts(Render(document)));
    }

    [Fact]
    public void Later_rule_can_show_again_and_style_can_hide()
    {
        var document = new ReportDocument
        {
            Styles = { ["Gizli"] = new ReportStyle { Visible = false } },
            Detail = new ReportBand
            {
                Height = 6,
                Items =
                [
                    new TextItem
                    {
                        Text = "{[name]}",
                        Width = 20,
                        Style = "Gizli",
                        Rules = [new FormattingRule { Condition = "[amount] > 0", Visible = true }],
                    },
                ],
            },
        };

        Assert.Equal(["a", "c"], Texts(Render(document)));
    }

    [Fact]
    public void Rules_style_shapes()
    {
        var document = new ReportDocument
        {
            Styles = { ["Kirmizi"] = new ReportStyle { Color = "#FF0000", Background = "#FFEEEE", BorderWidth = 2 } },
            Detail = new ReportBand
            {
                Height = 10,
                Items =
                [
                    new LineItem { Width = 20, Height = 0, Rules = [new FormattingRule { Condition = "[amount] < 0", Style = "Kirmizi" }] },
                    new RectangleItem { Y = 2, Width = 20, Height = 5, Rules = [new FormattingRule { Condition = "[amount] < 0", Style = "Kirmizi" }] },
                ],
            },
        };

        PrintedDocument printed = Render(document);
        PrintedLine[] lines = printed.Pages.SelectMany(p => p.Elements.OfType<PrintedLine>()).ToArray();
        PrintedRectangle[] boxes = printed.Pages.SelectMany(p => p.Elements.OfType<PrintedRectangle>()).ToArray();

        Assert.Equal(["#000000", "#FF0000", "#000000"], lines.Select(l => l.Color));
        Assert.Equal(2, lines[1].Thickness);
        Assert.Equal([null, "#FFEEEE", null], boxes.Select(b => b.Fill));
    }

    [Fact]
    public void Style_sheet_styles_merge_under_report_styles()
    {
        var sheet = new ReportStyleSheet
        {
            Name = "Kurumsal",
            Styles = { ["Baslik"] = new ReportStyle { FontSize = 20, Bold = true }, ["Not"] = new ReportStyle { FontSize = 7 } },
        };
        var document = new ReportDocument
        {
            StyleSheet = "Kurumsal",
            Styles = { ["Not"] = new ReportStyle { FontSize = 8 } },
            ReportHeader = new ReportBand { Height = 10, Items = [new TextItem { Text = "Başlık", Style = "Baslik", Width = 50, Height = 9 }, new TextItem { Text = "not", Style = "Not", X = 60, Width = 20 }] },
        };

        PrintedDocument printed = Render(document, new ReportDocumentSources { StyleSheets = n => n == "Kurumsal" ? sheet : null });
        PrintedText[] texts = printed.Pages[0].Elements.OfType<PrintedText>().ToArray();

        Assert.Equal(20, texts[0].FontSize);
        Assert.True(texts[0].Bold);
        Assert.Equal(8, texts[1].FontSize); // raporun kendi biçimi önde
    }

    [Fact]
    public void Missing_style_sheet_is_an_error_and_unmerged_document_validates()
    {
        var document = new ReportDocument
        {
            StyleSheet = "Yok",
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "x", Style = "Baslik" }] },
        };

        Assert.Empty(ReportDocumentJson.Validate(document, ReportDataSet.From(Rows).Fields)); // tasarımcıda sayfa bilinmez
        ReportDefinitionException error = Assert.Throws<ReportDefinitionException>(() => Render(document, new ReportDocumentSources { StyleSheets = _ => null }));
        Assert.Contains("'Yok'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Style_sheet_json_round_trips()
    {
        ReportStyleSheet sheet = ReportStyleSheet.Deserialize("""
            // yorum olabilir
            { "name": "Kurumsal", "styles": { "baslik": { "fontSize": 14, "bold": true, "visible": true }, } }
            """);

        Assert.Equal("Kurumsal", sheet.Name);
        Assert.Equal(14, sheet.Styles["Baslik"].FontSize);
        Assert.Contains("\"fontSize\": 14", ReportStyleSheet.Serialize(sheet), StringComparison.Ordinal);
    }

    [Fact]
    public void Rule_without_style_or_visible_is_an_error()
    {
        var document = new ReportDocument { Detail = new ReportBand { Items = [new TextItem { Text = "x", Rules = [new FormattingRule { Condition = "true" }] }] } };

        Assert.Contains(ReportDocumentJson.Validate(document, ReportDataSet.From(Rows).Fields), e => e.Contains("Visible", StringComparison.Ordinal));
    }
}
