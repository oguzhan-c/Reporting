// PageItemsTests.cs: onay kutusu, sayfa bilgisi (başlangıç numarası, grup içi numara) ve sayfa sonu öğesi.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PageItemsTests
{
    private sealed record Row(string Group, string Name, bool? Flag);

    private static PrintedDocument Render(ReportDocument document, IEnumerable<Row> rows) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(rows));

    private static string Line(PrintedText text) => string.Join(" ", text.Lines);

    [Fact]
    public void CheckBox_draws_tick_indeterminate_and_label()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 6, Items = [new CheckBoxItem { Checked = "[flag]", Text = "{[name]}", Width = 40, Height = 5 }] },
        };

        PrintedPage page = Assert.Single(Render(document, [new("A", "açık", true), new("A", "boş", null), new("A", "kapalı", false)]).Pages);

        Assert.Single(page.Elements.OfType<PrintedPath>()); // yalnızca işaretli satırda tik
        Assert.Equal(4, page.Elements.OfType<PrintedRectangle>().Count()); // 3 kutu + belirsizin dolu karesi
        Assert.Equal(["açık", "boş", "kapalı"], page.Elements.OfType<PrintedText>().Select(Line));
        PrintedText label = page.Elements.OfType<PrintedText>().First();
        Assert.True(label.X > page.Elements.OfType<PrintedRectangle>().First().X + 5); // metin kutunun sağında
    }

    private static ReportDocument Paged(PageInfoItem info, bool groups = false) => new()
    {
        Groups = groups ? [new ReportGroup("[group]") { PageBreakBefore = true }] : [],
        Detail = new ReportBand { Height = 100, Items = [new TextItem { Text = "{[name]}", Width = 40 }] },
        PageFooter = new ReportBand { Height = 8, Items = [info with { Width = 60, Height = 6 }] },
    };

    private static List<string> Footers(PrintedDocument printed) =>
        printed.Pages.Select(p => Line(p.Elements.OfType<PrintedText>().Last())).ToList();

    [Fact]
    public void PageInfo_numbers_pages_with_format_and_start()
    {
        Row[] rows = [new("A", "1", true), new("A", "2", true), new("A", "3", true), new("A", "4", true), new("A", "5", true)];

        Assert.Equal(["Sayfa 1 / 3", "Sayfa 2 / 3", "Sayfa 3 / 3"], Footers(Render(Paged(new PageInfoItem { Format = "Sayfa {0} / {1}" }), rows)));
        Assert.Equal(["5", "6", "7"], Footers(Render(Paged(new PageInfoItem { Kind = PageInfoKind.PageNumber, StartPageNumber = 5 }), rows)));
        Assert.Equal(["{3}", "{3}", "{3}"], Footers(Render(Paged(new PageInfoItem { Kind = PageInfoKind.TotalPages, Format = "{{{1}}}" }), rows)));
    }

    [Fact]
    public void PageInfo_restarts_in_each_group()
    {
        Row[] rows = [new("A", "1", true), new("A", "2", true), new("A", "3", true), new("B", "4", true)];

        List<string> footers = Footers(Render(Paged(new PageInfoItem { RunningGroup = 1 }, groups: true), rows));

        Assert.Equal(["1 / 2", "2 / 2", "1 / 1"], footers);
    }

    [Fact]
    public void PageBreak_item_splits_the_band()
    {
        var document = new ReportDocument
        {
            ReportHeader = new ReportBand
            {
                Height = 30,
                Items = [new TextItem { Text = "önce", Width = 40 }, new PageBreakItem { Y = 12 }, new TextItem { Text = "sonra", Y = 20, Width = 40 }],
            },
        };

        PrintedDocument printed = Render(document, [new("A", "x", true)]);

        Assert.Equal(2, printed.Pages.Count);
        Assert.Equal(["önce"], printed.Pages[0].Elements.OfType<PrintedText>().Select(Line));
        Assert.Equal(["sonra"], printed.Pages[1].Elements.OfType<PrintedText>().Select(Line));
        Assert.Empty(printed.Pages.SelectMany(p => p.Elements).OfType<PrintedPageBreak>());
    }

    [Fact]
    public void Validate_reports_bad_running_group_and_checked_expression()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Items = [new PageInfoItem { RunningGroup = 2 }, new CheckBoxItem { Checked = "[missing]" }] },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Row("A", "x", true) }).Fields);

        Assert.Contains(errors, e => e.Contains("RunningGroup", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[1].Checked", StringComparison.Ordinal));
    }
}
