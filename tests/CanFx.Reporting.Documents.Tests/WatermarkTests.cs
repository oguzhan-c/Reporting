// WatermarkTests.cs: filigran (metin, açı, sayfa listesi, arkada / önde), sayfa rengi ve boş alanı doldurma.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class WatermarkTests
{
    private sealed record Row(string Name);

    private static PrintedDocument Render(ReportDocument document, IEnumerable<Row> rows) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(rows));

    private static Row[] Rows(int count) => Enumerable.Range(1, count).Select(i => new Row($"Satır {i}")).ToArray();

    private static ReportDocument Paged(ReportWatermark? watermark = null, string? color = null) => new()
    {
        Page = new ReportPage { Color = color },
        Watermark = watermark,
        Detail = new ReportBand { Height = 100, Items = [new TextItem { Text = "{[name]}", Width = 40 }] },
    };

    [Fact]
    public void Watermark_text_is_rotated_and_limited_to_pages()
    {
        PrintedDocument printed = Render(Paged(new ReportWatermark { Text = "TASLAK {[name]}", Angle = 45, Pages = "1,3" }), Rows(5));

        Assert.Equal(3, printed.Pages.Count);
        List<PrintedText?> marks = printed.Pages.Select(p => p.Elements.OfType<PrintedText>().FirstOrDefault(t => t.IsDecoration)).ToList();
        Assert.NotNull(marks[0]);
        Assert.Null(marks[1]);
        Assert.NotNull(marks[2]);
        Assert.Equal(45, marks[0]!.Angle);
        Assert.Equal("TASLAK Satır 1", string.Join(" ", marks[0]!.Lines));
        Assert.Equal("TASLAK Satır 5", string.Join(" ", marks[2]!.Lines));
    }

    [Fact]
    public void Watermark_goes_behind_or_in_front_of_content()
    {
        PrintedPage behind = Render(Paged(new ReportWatermark { Text = "GİZLİ" }), Rows(1)).Pages[0];
        PrintedPage front = Render(Paged(new ReportWatermark { Text = "GİZLİ", ShowBehind = false, Angle = -45 }), Rows(1)).Pages[0];

        Assert.True(behind.Elements.OfType<PrintedText>().First().IsDecoration);
        Assert.True(front.Elements.OfType<PrintedText>().Last().IsDecoration);
        Assert.Equal(315, front.Elements.OfType<PrintedText>().Last().Angle); // negatif açı 0-360 aralığına
    }

    [Fact]
    public void Page_color_is_painted_first()
    {
        PrintedPage page = Render(Paged(color: "#FFF8E1"), Rows(1)).Pages[0];

        PrintedRectangle fill = Assert.IsType<PrintedRectangle>(page.Elements[0]);
        Assert.Equal("#FFF8E1", fill.Fill);
        Assert.Equal(0, fill.X);
        Assert.Equal(0, fill.Y);
    }

    [Fact]
    public void FillEmptySpace_repeats_empty_detail_before_report_footer()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 20, FillEmptySpace = true, Items = [new RectangleItem { Width = 40, Height = 20 }, new TextItem { Text = "{[name]}", Width = 40 }] },
            ReportFooter = new ReportBand { Height = 10, Items = [new TextItem { Text = "Son", Width = 40 }] },
        };

        PrintedPage page = Assert.Single(Render(document, Rows(2)).Pages);

        int rectangles = page.Elements.OfType<PrintedRectangle>().Count();
        Assert.True(rectangles > 5, $"yalnızca {rectangles} kutu");
        PrintedText footer = page.Elements.OfType<PrintedText>().Last();
        Assert.Equal("Son", footer.Lines[0]);
        Assert.True(page.Elements.OfType<PrintedRectangle>().Max(r => r.Y + r.Height) <= footer.Y + 0.01);
    }

    [Fact]
    public void FillEmptySpace_skips_empty_report()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 20, FillEmptySpace = true, Items = [new RectangleItem { Width = 40, Height = 20 }] },
        };

        PrintedDocument printed = Render(document, []);

        Assert.Empty(printed.Pages.SelectMany(p => p.Elements).OfType<PrintedRectangle>());
    }

    [Fact]
    public void Validate_reports_watermark_and_fill_errors()
    {
        var document = new ReportDocument
        {
            Watermark = new ReportWatermark { Text = "{[yok", Image = "bozuk", Pages = "x" },
            ReportHeader = new ReportBand { Height = 5, FillEmptySpace = true },
            Detail = new ReportBand(),
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Rows(1)).Fields);

        Assert.Contains(errors, e => e.StartsWith("Watermark: ", StringComparison.Ordinal) && e.Contains("görüntü", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'x'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("FillEmptySpace", StringComparison.Ordinal));
    }
}
