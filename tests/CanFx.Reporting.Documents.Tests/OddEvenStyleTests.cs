// OddEvenStyleTests.cs: tek/çift satır biçimleri (bant ve tablo satırı), bant / tablo satırı / hücre kuralları.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class OddEvenStyleTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 1500m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static readonly Dictionary<string, ReportStyle> Styles = new()
    {
        ["Odd"] = new ReportStyle { Background = "#FFFFFF", Color = "#333333" },
        ["Even"] = new ReportStyle { Background = "#EEEEEE", Color = "#333333" },
        ["Big"] = new ReportStyle { Bold = true, Background = "#FFC7CE" },
    };

    private static PrintedPage Page(ReportDocument document)
    {
        foreach ((string name, ReportStyle style) in Styles)
            document.Styles[name] = style;
        return Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales)).Pages);
    }

    [Fact]
    public void Detail_band_alternates_background_and_text_style()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                OddStyle = "Odd",
                EvenStyle = "Even",
                Items = [new TextItem { Text = "{[product]}", Width = 40 }, new TextItem { X = 50, Text = "{[amount]}", Width = 20, Color = "#0000FF" }],
            },
        };

        PrintedPage page = Page(document);
        List<PrintedRectangle> backgrounds = page.Elements.OfType<PrintedRectangle>().ToList();
        List<PrintedText> texts = page.Elements.OfType<PrintedText>().ToList();

        Assert.Equal(["#FFFFFF", "#EEEEEE", "#FFFFFF"], backgrounds.Select(b => b.Fill));
        Assert.Equal(["#333333", "#0000FF", "#333333", "#0000FF", "#333333", "#0000FF"], texts.Select(t => t.Color)); // öğenin değeri önce
        Assert.Equal(new string?[] { "#FFFFFF", "#FFFFFF", "#EEEEEE", "#EEEEEE", "#FFFFFF", "#FFFFFF" }, texts.Select(t => t.Background));
    }

    [Fact]
    public void Band_rule_wins_over_parity()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                OddStyle = "Odd",
                EvenStyle = "Even",
                Rules = [new FormattingRule { Condition = "[amount] > 1000", Style = "Big" }],
                Items = [new TextItem { Text = "{[product]}", Width = 40 }],
            },
        };

        Assert.Equal(["#FFFFFF", "#FFC7CE", "#FFFFFF"], Page(document).Elements.OfType<PrintedRectangle>().Select(b => b.Fill));
    }

    [Fact]
    public void Repeated_table_row_alternates_and_rules_apply_to_rows_and_cells()
    {
        var table = new TableItem
        {
            Width = 80,
            Columns = [40, 40],
            Rows =
            [
                new TableRow
                {
                    Repeat = true,
                    OddStyle = "Odd",
                    EvenStyle = "Even",
                    Rules = [new FormattingRule { Condition = "RowNumber() = 3", Style = "Big" }],
                    Cells =
                    [
                        new TableCell { Text = "{RowNumber()}. {[product]}" },
                        new TableCell { Text = "{[amount]}", Rules = [new FormattingRule { Condition = "[amount] > 1000", Style = "Big" }] },
                    ],
                },
            ],
        };
        var document = new ReportDocument { ReportFooter = new ReportBand { Height = 10, Items = [table] } };

        List<PrintedText> cells = Page(document).Elements.OfType<PrintedText>().ToList();

        Assert.Equal(["1. Çay", "2. Kahve", "3. Lokum"], cells.Where((_, i) => i % 2 == 0).Select(c => string.Join(" ", c.Lines)));
        Assert.Equal(new string?[] { "#FFFFFF", "#FFFFFF", "#EEEEEE", "#FFC7CE", "#FFC7CE", "#FFC7CE" }, cells.Select(c => c.Background));
        Assert.Equal([false, false, false, true, true, true], cells.Select(c => c.Bold));
        Assert.Equal("#333333", cells[0].Color);
    }

    [Fact]
    public void Validate_reports_unknown_odd_style_and_bad_row_rule()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                OddStyle = "Nope",
                Items =
                [
                    new TableItem
                    {
                        Rows = [new TableRow { Rules = [new FormattingRule { Condition = "[missing]", Style = "Big" }], Cells = [new TableCell { Text = "x" }] }],
                    },
                ],
            },
        };
        document.Styles["Big"] = new ReportStyle { Bold = true };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.StartsWith("Detail.OddStyle", StringComparison.Ordinal) && e.Contains("Nope", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Rows[0].Rules[0].Condition", StringComparison.Ordinal));
    }
}
