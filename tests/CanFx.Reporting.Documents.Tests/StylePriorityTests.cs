// StylePriorityTests.cs: biçim önceliği (StyleFirst), erişilebilir açıklama (alt metin) ve kural sayfası (RuleSheet).
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class StylePriorityTests
{
    private sealed record Row(string Name, decimal Amount);

    private static readonly Row[] Rows = [new("a", 5m), new("b", 500m)];

    private static PrintedDocument Render(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows));

    private static ReportDocument Document(params ReportItem[] items) => new()
    {
        Styles = { ["Büyük"] = new ReportStyle { FontSize = 14 }, ["Kırmızı"] = new ReportStyle { Color = "#FF0000" } },
        RuleSheet = { ["Yüksek"] = new FormattingRule { Condition = "[amount] > 100", Style = "Kırmızı" } },
        Detail = new ReportBand { Height = 8, Items = [.. items] },
    };

    [Fact]
    public void Style_first_lets_the_named_style_win()
    {
        PrintedDocument normal = Render(Document(new TextItem { Text = "{[name]}", Width = 30, FontSize = 8, Style = "Büyük" }));
        PrintedDocument styled = Render(Document(new TextItem { Text = "{[name]}", Width = 30, FontSize = 8, Style = "Büyük", StyleFirst = true }));

        Assert.Equal(8, normal.Pages[0].Elements.OfType<PrintedText>().First().FontSize);
        Assert.Equal(14, styled.Pages[0].Elements.OfType<PrintedText>().First().FontSize);
    }

    [Fact]
    public void Rule_sheet_rules_apply_by_name_and_unknown_names_are_reported()
    {
        List<PrintedText> texts = Render(Document(new TextItem { Text = "{[name]}", Width = 30, RuleNames = ["Yüksek"] })).Pages[0].Elements.OfType<PrintedText>().ToList();

        Assert.Equal("#000000", texts[0].Color);
        Assert.Equal("#FF0000", texts[1].Color);
        Assert.Contains(ReportDocumentJson.Validate(Document(new TextItem { Text = "x", Width = 10, RuleNames = ["Yok"] }), ReportDataSet.From(Rows).Fields), e => e.Contains("'Yok'", StringComparison.Ordinal));
    }

    [Fact]
    public void Accessible_description_reaches_the_output()
    {
        PrintedDocument printed = Render(Document(new TextItem { Text = "{[name]}", Width = 30, AccessibleDescription = "Müşteri adı" }));

        Assert.Equal("Müşteri adı", printed.Pages[0].Elements.OfType<PrintedText>().First().Alt);
        Assert.Contains($"aria-label=\"{System.Net.WebUtility.HtmlEncode("Müşteri adı")}\"", ReportDocumentExporter.ToHtml(printed), StringComparison.Ordinal);
    }
}
