// CrossBandTests.cs: çapraz bant çizgi / kutu: başlangıç bandından bitiş bandına, sayfa değişince bölünür.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class CrossBandTests
{
    private sealed record Row(string Group, string Name);

    private static PrintedDocument Render(ReportDocument document, int rows) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Enumerable.Range(1, rows).Select(i => new Row(i <= 2 ? "A" : "B", $"r{i}"))));

    private static ReportDocument Document(CrossBandItem item, double detailHeight = 8) => new()
    {
        CrossBandItems = [item],
        Groups =
        [
            new ReportGroup("[group]")
            {
                Header = new ReportBand { Height = 8, Items = [new TextItem { Text = "{[group]}", Width = 40 }] },
                Footer = new ReportBand { Height = 8, Items = [new TextItem { Text = "son", Width = 40 }] },
            },
        ],
        Detail = new ReportBand { Height = detailHeight, Items = [new TextItem { Text = "{[name]}", Width = 40 }] },
    };

    [Fact]
    public void Box_spans_each_group_from_header_to_footer()
    {
        PrintedPage page = Assert.Single(Render(Document(new CrossBandItem { Kind = CrossBandKind.Box, StartBand = "Groups[0].Header", EndBand = "Groups[0].Footer", Width = 100, Thickness = 1 }), 3).Pages);

        PrintedRectangle[] boxes = page.Elements.OfType<PrintedRectangle>().Where(r => r.BorderWidth == 1).ToArray();
        Assert.Equal(2, boxes.Length); // A ve B
        double mm8 = 8 * 72 / 25.4;
        Assert.Equal(4 * mm8, boxes[0].Height, 1); // başlık + 2 detay + altlık
        Assert.Equal(3 * mm8, boxes[1].Height, 1);
        Assert.Equal(boxes[0].Y + boxes[0].Height, boxes[1].Y, 1);
    }

    [Fact]
    public void Line_is_split_across_pages()
    {
        PrintedDocument printed = Render(Document(new CrossBandItem { StartBand = "Groups[0].Header", EndBand = "Groups[0].Footer", X = 2 }, detailHeight: 150), 2);

        Assert.True(printed.Pages.Count >= 2);
        PrintedLine[] lines = printed.Pages.SelectMany(p => p.Elements.OfType<PrintedLine>()).ToArray();
        Assert.True(lines.Length >= 2);
        Assert.All(lines, l => Assert.Equal(0, l.Width));
    }

    [Fact]
    public void Validate_rejects_unknown_band()
    {
        var document = Document(new CrossBandItem { StartBand = "Yok", EndBand = "Detail" });

        Assert.Contains(ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Row("A", "x") }).Fields), e => e.Contains("'Yok'", StringComparison.Ordinal));
    }
}
