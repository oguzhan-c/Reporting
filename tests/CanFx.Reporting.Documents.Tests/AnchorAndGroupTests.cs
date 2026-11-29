// AnchorAndGroupTests.cs: dikey çapa (bant büyüyünce alta yapış / uza) ve sıralamasız grup (veri sırası, art arda değerler).
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class AnchorAndGroupTests
{
    private sealed record Row(string City, string Note);

    private static PrintedDocument Render(ReportDocument document, params Row[] rows) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(rows));

    [Fact]
    public void Anchored_items_follow_band_growth()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 10,
                Items =
                [
                    new TextItem { Text = "{[note]}", Width = 20, Height = 5 },
                    new LineItem { X = 30, Y = 9, Width = 20, Height = 0, AnchorVertical = VerticalAnchor.Bottom },
                    new RectangleItem { X = 60, Y = 0, Width = 5, Height = 10, AnchorVertical = VerticalAnchor.Both },
                    new RectangleItem { X = 70, Y = 0, Width = 5, Height = 10 },
                ],
            },
        };
        string longNote = string.Join(" ", Enumerable.Repeat("uzun not satırı", 20));

        PrintedPage page = Assert.Single(Render(document, new Row("A", longNote)).Pages);
        PrintedText text = page.Elements.OfType<PrintedText>().Single();
        double bottom = text.Y + text.Height;
        PrintedLine line = page.Elements.OfType<PrintedLine>().Single();
        PrintedRectangle[] boxes = page.Elements.OfType<PrintedRectangle>().OrderBy(b => b.X).ToArray();

        Assert.True(bottom > TextLayoutMm(10), "metin bandı büyütmeli");
        Assert.True(line.Y > text.Y + TextLayoutMm(9) + 1, "alta çapalı çizgi kaymalı");
        Assert.Equal(boxes[1].Y, boxes[0].Y, 3);
        Assert.True(boxes[0].Height > boxes[1].Height + 1, "iki uca çapalı kutu uzamalı");
    }

    private static double TextLayoutMm(double mm) => mm * 72 / 25.4;

    [Fact]
    public void Unsorted_group_keeps_data_order_and_runs()
    {
        var document = new ReportDocument
        {
            Groups = [new ReportGroup("[city]") { Unsorted = true, Header = new ReportBand { Height = 6, Items = [new TextItem { Text = "# {[city]}", Width = 40 }] } }],
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[note]}", Width = 40 }] },
        };

        List<string> texts = Render(document, new("İzmir", "1"), new("İzmir", "2"), new("Ankara", "3"), new("İzmir", "4"))
            .Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => t.Lines[0]).ToList();

        Assert.Equal(["# İzmir", "1", "2", "# Ankara", "3", "# İzmir", "4"], texts);
    }
}
