// BindingTests.cs: özellik ifadeleri (Bindings): metin, çizgi, dikdörtgen, bant, tablo satırı ve hücresi; renk adları; denetim.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class BindingTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 1500m, new DateTime(2024, 2, 10)),
        new("Şekerleme", "Lokum", -60m, new DateTime(2025, 6, 1)),
    ];

    private static PrintedPage Page(ReportDocument document) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales)).Pages);

    [Fact]
    public void Text_properties_follow_the_row()
    {
        var item = new TextItem
        {
            Text = "{[product]}",
            Width = 40,
            Color = "#111111",
            Bindings =
            {
                ["Color"] = "Iif([amount] < 0, 'Red', null)",
                ["bold"] = "[amount] > 1000",
                ["FontSize"] = "Iif([amount] > 1000, 12, null)",
                ["Align"] = "Iif([amount] > 1000, 'Right', 'Left')",
                ["Background"] = "Iif(RowNumber() % 2 = 0, '#eee', null)",
            },
        };
        var document = new ReportDocument { Detail = new ReportBand { Height = 6, Items = [item] } };

        List<PrintedText> texts = Page(document).Elements.OfType<PrintedText>().ToList();

        Assert.Equal(["#111111", "#111111", "#FF0000"], texts.Select(t => t.Color));
        Assert.Equal([false, true, false], texts.Select(t => t.Bold));
        Assert.Equal([9d, 12d, 9d], texts.Select(t => t.FontSize));
        Assert.Equal([TextAlign.Left, TextAlign.Right, TextAlign.Left], texts.Select(t => t.Align));
        Assert.Equal(new string?[] { null, "#EEEEEE", null }, texts.Select(t => t.Background));
    }

    [Fact]
    public void Binding_wins_over_rule_and_selects_named_style()
    {
        var item = new TextItem
        {
            Text = "{[product]}",
            Width = 40,
            Rules = [new FormattingRule { Condition = "true", Style = "Red" }],
            Bindings = { ["Color"] = "Iif([amount] > 1000, 'Blue', null)", ["Style"] = "Iif([amount] < 0, 'Loud', null)" },
        };
        var document = new ReportDocument
        {
            Styles =
            {
                ["Red"] = new ReportStyle { Color = "#C00000" },
                ["Loud"] = new ReportStyle { Bold = true, Color = "#00AA00" },
            },
            Detail = new ReportBand { Height = 6, Items = [item] },
        };

        List<PrintedText> texts = Page(document).Elements.OfType<PrintedText>().ToList();

        Assert.Equal(["#C00000", "#0000FF", "#00AA00"], texts.Select(t => t.Color));
        Assert.Equal([false, false, true], texts.Select(t => t.Bold));
    }

    [Fact]
    public void Shapes_and_band_background_are_bound()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                Bindings = { ["Fill"] = "Iif([amount] < 0, 'MistyRose', null)" },
                Items =
                [
                    new RectangleItem { Width = 10, Height = 4, Bindings = { ["Fill"] = "Iif([amount] > 1000, 'rgb(0, 128, 0)', null)" } },
                    new LineItem { X = 20, Width = 20, Height = 0, Bindings = { ["Color"] = "'Navy'", ["BorderWidth"] = "2" } },
                ],
            },
        };

        PrintedPage page = Page(document);
        List<PrintedRectangle> rectangles = page.Elements.OfType<PrintedRectangle>().ToList();
        PrintedLine line = page.Elements.OfType<PrintedLine>().First();

        Assert.Contains(rectangles, r => r.Fill == "#008000");
        Assert.Contains(rectangles, r => r.Fill == "#FFE4E1"); // bant arka planı (yalnızca eksi satır)
        Assert.Single(rectangles, r => r.Fill == "#FFE4E1");
        Assert.Equal("#000080", line.Color);
        Assert.Equal(2d, line.Thickness);
    }

    [Fact]
    public void Table_cell_binding_wins_over_row_binding()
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
                    Bindings = { ["Background"] = "Iif([amount] < 0, 'Yellow', null)", ["Italic"] = "[amount] < 0" },
                    Cells =
                    [
                        new TableCell { Text = "{[product]}" },
                        new TableCell { Text = "{[amount]}", Bindings = { ["Color"] = "Iif([amount] < 0, 'Red', null)", ["Background"] = "Iif([amount] < 0, 'White', null)" } },
                    ],
                },
            ],
        };
        var document = new ReportDocument { ReportFooter = new ReportBand { Height = 10, Items = [table] } };

        List<PrintedText> cells = Page(document).Elements.OfType<PrintedText>().ToList();

        Assert.Equal(6, cells.Count);
        Assert.Equal("#FFFF00", cells[4].Background);
        Assert.Equal("#FFFFFF", cells[5].Background);
        Assert.Equal("#FF0000", cells[5].Color);
        Assert.True(cells[4].Italic);
        Assert.False(cells[0].Italic);
        Assert.Null(cells[0].Background);
    }

    [Theory]
    [InlineData("#abc", "#AABBCC")]
    [InlineData("#00ff7f", "#00FF7F")]
    [InlineData("rgb(255, 0, 10)", "#FF000A")]
    [InlineData("lightgray", "#D3D3D3")]
    [InlineData("nope", null)]
    [InlineData("#12345", null)]
    [InlineData("rgb(300, 0, 0)", null)]
    public void Colors_are_normalized(string value, string? expected) => Assert.Equal(expected, ReportColor.Normalize(value));

    [Fact]
    public void Validate_reports_unknown_property_and_bad_expression()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                Items = [new TextItem { Text = "x", Bindings = { ["Colour"] = "'Red'", ["Color"] = "[missing]" } }],
            },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.Contains("Colour", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Bindings[Color]", StringComparison.Ordinal));
    }

    [Fact]
    public void Bindings_round_trip_through_json()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "x", Bindings = { ["Color"] = "'Red'" } }] },
        };

        ReportDocument read = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));

        Assert.Equal("'Red'", Assert.IsType<TextItem>(Assert.Single(read.Detail!.Items)).Bindings["Color"]);
    }
}
