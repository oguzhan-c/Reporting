// PanelTests.cs: panel (iç içe öğeler, büyüme, denetim yolları), tablo hücresi RowSpan, çeviride görüntü ve detay raporları.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PanelTests
{
    private static readonly Sale[] Sales = [new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15))];

    private static PrintedPage Page(ReportDocument document) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales)).Pages);

    [Fact]
    public void Panel_places_children_relative_to_itself_and_grows()
    {
        var panel = new PanelItem
        {
            X = 20,
            Y = 5,
            Width = 60,
            Height = 10,
            Background = "#EEEEEE",
            Items =
            [
                new TextItem { X = 2, Y = 1, Width = 40, Text = "{[product]}" },
                new TextItem { X = 2, Y = 9, Width = 50, Height = 6, Text = "Satır 1\nSatır 2\nSatır 3" },
                new TextItem { X = 2, Y = 1, Width = 10, Text = "gizli", Visible = "false" },
            ],
        };
        PrintedPage page = Page(new ReportDocument { ReportHeader = new ReportBand { Height = 20, Items = [panel] } });

        PrintedRectangle box = Assert.Single(page.Elements.OfType<PrintedRectangle>());
        List<PrintedText> texts = page.Elements.OfType<PrintedText>().ToList();
        Assert.Equal(2, texts.Count);
        Assert.Equal(box.X + TextLayout.Millimeters(2), texts[0].X, 3);
        Assert.Equal(box.Y + TextLayout.Millimeters(1), texts[0].Y, 3);
        Assert.True(box.Height > TextLayout.Millimeters(10)); // üç satırlık metinle uzadı
        Assert.Equal("#EEEEEE", box.Fill);
    }

    [Fact]
    public void Validate_reaches_items_inside_panels()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Items = [new PanelItem { Items = [new TextItem { Text = "{[missing]}" }] }] },
        };

        Assert.Contains(ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields), e => e.StartsWith("Detail.Items[0].Items[0]", StringComparison.Ordinal));
    }

    [Fact]
    public void RowSpan_cell_covers_the_rows_below()
    {
        var table = new TableItem
        {
            Width = 90,
            Columns = [30, 30, 30],
            Rows =
            [
                new TableRow { Height = 6, Cells = [new TableCell { Text = "A", RowSpan = 2 }, new TableCell { Text = "B" }, new TableCell { Text = "C" }] },
                new TableRow { Height = 6, Cells = [new TableCell { Text = "D" }, new TableCell { Text = "E" }] },
            ],
        };
        List<PrintedText> cells = Page(new ReportDocument { ReportHeader = new ReportBand { Height = 20, Items = [table] } }).Elements.OfType<PrintedText>().ToList();

        PrintedText a = cells.Single(c => c.Lines.SequenceEqual(["A"]));
        PrintedText b = cells.Single(c => c.Lines.SequenceEqual(["B"]));
        PrintedText d = cells.Single(c => c.Lines.SequenceEqual(["D"]));
        Assert.Equal(TextLayout.Millimeters(12), a.Height, 3); // iki satır
        Assert.Equal(b.X, d.X, 3); // D, A'nın altını atlayıp ikinci sütundan başlar
    }

    [Fact]
    public void Localized_copy_keeps_images_and_detail_reports()
    {
        var document = new ReportDocument
        {
            Translations = { ["en"] = new Dictionary<string, string> { ["Merhaba"] = "Hello" } },
            Images = { ["Logo"] = "iVBORw0KGgo=" },
            DetailReports = { new DetailReportBand { ParentKey = "[a]", ChildKey = "[b]" } },
            ReportHeader = new ReportBand { Items = [new PanelItem { Items = [new TextItem { Text = "Merhaba" }] }] },
        };

        ReportDocument english = document.Localize(CultureInfo.GetCultureInfo("en"));

        Assert.Equal("iVBORw0KGgo=", english.Images["Logo"]);
        Assert.Single(english.DetailReports);
        Assert.Equal("Hello", Assert.IsType<TextItem>(Assert.IsType<PanelItem>(english.ReportHeader!.Items[0]).Items[0]).Text);
        Assert.Contains("Merhaba", document.TranslatableTexts());
    }
}
