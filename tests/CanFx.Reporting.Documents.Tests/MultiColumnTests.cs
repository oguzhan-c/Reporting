// MultiColumnTests.cs: çok sütunlu detay: soldan sağa / yukarıdan aşağı diziliş, gruplarla yeniden başlama, sütun genişliği.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class MultiColumnTests
{
    private static Sale[] Sales(int count, string category = "A") =>
        Enumerable.Range(1, count).Select(i => new Sale(category, $"p{i}", i, new DateTime(2024, 1, 1))).ToArray();

    private static PrintedDocument Render(ReportDocument document, Sale[] sales) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(sales));

    private static ReportBand Detail(ColumnDirection direction, double height = 10, string? background = null) => new()
    {
        Height = height,
        ColumnCount = 2,
        ColumnSpacing = 10,
        ColumnDirection = direction,
        Background = background,
        Items = [new TextItem { Text = "{[product]}", Width = 40, Height = 5 }],
    };

    private static List<PrintedText> Texts(PrintedPage page) => page.Elements.OfType<PrintedText>().ToList();

    [Fact]
    public void Across_then_down_fills_rows()
    {
        PrintedDocument printed = Render(new ReportDocument { Detail = Detail(ColumnDirection.AcrossThenDown) }, Sales(5));
        List<PrintedText> texts = Texts(Assert.Single(printed.Pages));

        double left = texts[0].X, step = texts[1].X - texts[0].X;
        double width = (new ReportPage().ContentWidth - 10) / 2;
        Assert.Equal(TextLayout.Millimeters(width + 10), step, 3);
        Assert.Equal([0, 1, 0, 1, 0], texts.Select(t => (int)Math.Round((t.X - left) / step)));
        Assert.Equal(texts[0].Y, texts[1].Y);
        Assert.Equal(texts[0].Y + TextLayout.Millimeters(10), texts[2].Y, 3);
        Assert.Equal(texts[2].Y + TextLayout.Millimeters(10), texts[4].Y, 3);
    }

    [Fact]
    public void Down_then_across_fills_columns_then_pages()
    {
        PrintedDocument printed = Render(new ReportDocument { Detail = Detail(ColumnDirection.DownThenAcross, height: 50) }, Sales(14));

        Assert.Equal(2, printed.Pages.Count);
        List<PrintedText> first = Texts(printed.Pages[0]);
        var columns = first.GroupBy(t => Math.Round(t.X, 2)).ToList();
        Assert.Equal(2, columns.Count);
        Assert.Equal(columns[0].Count(), columns[1].Count()); // ilk sayfada iki sütun dolu
        Assert.Equal(columns[0].First().Y, columns[1].First().Y, 3); // ikinci sütun yukarıdan başlar
        Assert.Equal("p1", string.Join(" ", first[0].Lines));
        Assert.Equal($"p{columns[0].Count() + 1}", string.Join(" ", columns[1].First().Lines));
        Assert.Equal(14, printed.Pages.Sum(p => Texts(p).Count));
    }

    [Fact]
    public void Each_group_starts_at_the_first_column()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { Header = new ReportBand { Height = 8, Items = [new TextItem { Text = "Grup {[category]}", Width = 60 }] } } },
            Detail = Detail(ColumnDirection.AcrossThenDown),
        };
        Sale[] sales = [.. Sales(3, "A"), .. Sales(2, "B")];

        List<PrintedText> texts = Texts(Assert.Single(Render(document, sales).Pages));

        Assert.Equal(["Grup A", "p1", "p2", "p3", "Grup B", "p1", "p2"], texts.Select(t => string.Join(" ", t.Lines)));
        Assert.Equal(texts[1].X, texts[6 - 1].X, 3); // B'nin ilk satırı ilk sütunda
        Assert.True(texts[4].Y >= texts[3].Y + TextLayout.Millimeters(10) - 0.01); // grup başlığı en uzun sütunun altında
    }

    [Fact]
    public void Band_background_is_as_wide_as_a_column()
    {
        PrintedDocument printed = Render(new ReportDocument { Detail = Detail(ColumnDirection.AcrossThenDown, background: "#EEEEEE") }, Sales(2));
        List<PrintedRectangle> backgrounds = Assert.Single(printed.Pages).Elements.OfType<PrintedRectangle>().ToList();

        Assert.Equal(2, backgrounds.Count);
        Assert.Equal(TextLayout.Millimeters((new ReportPage().ContentWidth - 10) / 2), backgrounds[0].Width, 3);
    }

    [Fact]
    public void Subreport_detail_is_laid_out_in_columns()
    {
        var sub = new ReportDocument { DataSource = "items", Detail = Detail(ColumnDirection.AcrossThenDown) };
        var document = new ReportDocument
        {
            ReportHeader = new ReportBand { Height = 40, Items = [new SubreportItem { Report = sub, Width = 180, Height = 10 }] },
        };
        var sources = new ReportDocumentSources { Data = { ["items"] = ReportDataSet.From(Sales(3)) } };

        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales(1)), sources: sources);
        List<PrintedText> texts = Texts(Assert.Single(printed.Pages));

        Assert.Equal(3, texts.Count);
        Assert.Equal(texts[0].Y, texts[1].Y, 3); // aynı satır
        Assert.True(texts[1].X > texts[0].X + 1);
        Assert.Equal(texts[0].X, texts[2].X, 3); // alt satırın ilk sütunu
        Assert.Equal(texts[0].Y + TextLayout.Millimeters(10), texts[2].Y, 3);
    }

    [Fact]
    public void Detail_report_rows_use_columns()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[category]}", Width = 40 }] },
            DetailReports =
            {
                new DetailReportBand
                {
                    ParentKey = "[category]",
                    ChildKey = "[category]",
                    Report = new ReportDocument { DataSource = "items", Detail = Detail(ColumnDirection.AcrossThenDown) },
                },
            },
            PageFooter = new ReportBand { Height = 6, Items = [new TextItem { Text = "{Count()}", Width = 20 }] },
        };
        var sources = new ReportDocumentSources { Data = { ["items"] = ReportDataSet.From(Sales(2)) } };

        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales(1)), sources: sources);
        List<PrintedText> texts = Texts(Assert.Single(printed.Pages));

        Assert.Equal(["A", "p1", "p2", "1"], texts.Select(t => string.Join(" ", t.Lines)));
        Assert.Equal(texts[1].Y, texts[2].Y, 3); // iki alt satır yan yana
        Assert.True(texts[2].X > texts[1].X + 1);
    }

    [Fact]
    public void Validate_rejects_columns_outside_detail_and_too_wide()
    {
        var document = new ReportDocument
        {
            ReportHeader = new ReportBand { ColumnCount = 2 },
            Detail = new ReportBand { ColumnCount = 3, ColumnWidth = 100 },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales(1)).Fields);

        Assert.Contains(errors, e => e.StartsWith("ReportHeader: çok sütun", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail: sütunlar", StringComparison.Ordinal));
    }
}
