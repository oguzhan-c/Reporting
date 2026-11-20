// FormattingRuleTests.cs: biçimlendirme kuralları (koşullu biçim) ve RowNumber() ile tek/çift satır.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class FormattingRuleTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 1500m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static List<PrintedText> Texts(ReportDocument document) =>
        Assert.Single(Engine().Render(document, ReportDataSet.From(Sales)).Pages).Elements.OfType<PrintedText>().ToList();

    private static ReportDocument Detail(params FormattingRule[] rules) => new()
    {
        Styles =
        {
            ["Big"] = new ReportStyle { Bold = true, Color = "#C00000" },
            ["Even"] = new ReportStyle { Background = "#EEEEEE" },
        },
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[product]}", Width = 40, Bold = false, Rules = [.. rules] }] },
    };

    [Fact]
    public void Matching_rule_overrides_the_item()
    {
        List<PrintedText> texts = Texts(Detail(new FormattingRule { Condition = "[amount] > 1000", Style = "Big" }));

        Assert.Equal([false, true, false], texts.Select(t => t.Bold));
        Assert.Equal("#C00000", texts[1].Color);
        Assert.Equal("#000000", texts[0].Color);
    }

    [Fact]
    public void RowNumber_gives_even_rows()
    {
        List<PrintedText> texts = Texts(Detail(new FormattingRule { Condition = "RowNumber() % 2 = 0", Style = "Even" }));

        Assert.Equal(new string?[] { null, "#EEEEEE", null }, texts.Select(t => t.Background));
    }

    [Fact]
    public void RowNumber_restarts_in_each_group()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") },
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{RowNumber()}", Width = 20 }] },
        };

        Assert.Equal(["1", "2", "1"], Texts(document).Select(t => string.Join(" ", t.Lines)));
    }

    [Fact]
    public void Later_rule_wins()
    {
        var document = Detail(
            new FormattingRule { Condition = "true", Style = "Big" },
            new FormattingRule { Condition = "true", Style = "Even" });
        document.Styles["Even"] = new ReportStyle { Background = "#EEEEEE", Bold = false };

        PrintedText first = Texts(document)[0];
        Assert.False(first.Bold);
        Assert.Equal("#C00000", first.Color); // önceki kuraldan; sonraki ezmedi
        Assert.Equal("#EEEEEE", first.Background);
    }

    [Fact]
    public void Validate_reports_unknown_style_and_bad_condition()
    {
        ReportDocument document = Detail(
            new FormattingRule { Condition = "[missing] > 1", Style = "Big" },
            new FormattingRule { Condition = "true", Style = "Nope" },
            new FormattingRule { Condition = " ", Style = "Big" });

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.StartsWith("Detail.Items[0].Rules[0].Condition", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Rules[1]", StringComparison.Ordinal) && e.Contains("Nope", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Rules[2]", StringComparison.Ordinal) && e.Contains("koşul boş", StringComparison.Ordinal));
    }

    [Fact]
    public void Rules_survive_json_round_trip()
    {
        ReportDocument document = Detail(new FormattingRule { Condition = "[amount] > 1000", Style = "Big" });

        ReportDocument read = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));

        FormattingRule rule = Assert.Single(read.Detail!.Items[0].Rules);
        Assert.Equal("[amount] > 1000", rule.Condition);
        Assert.Equal("Big", rule.Style);
    }
}
