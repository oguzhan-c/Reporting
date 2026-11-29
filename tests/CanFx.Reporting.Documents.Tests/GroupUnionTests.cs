// GroupUnionTests.cs: grup altlığı son detay satırıyla aynı sayfada (FooterWithLastDetail).
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class GroupUnionTests
{
    private sealed record Row(string Group, string Name);

    // A4 gövde 267 mm: 26 satır × 10 mm = 260 mm, 10 mm'lik altlık sığmaz.
    private static readonly Row[] Rows = Enumerable.Range(1, 26).Select(i => new Row("A", $"r{i}")).ToArray();

    private static PrintedDocument Render(bool union) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(new ReportDocument
        {
            Groups = [new ReportGroup("[group]") { FooterWithLastDetail = union, Footer = new ReportBand { Height = 10, Items = [new TextItem { Text = "Toplam {Count()}", Width = 60 }] } }],
            Detail = new ReportBand { Height = 10, Items = [new TextItem { Text = "{[name]}", Width = 60 }] },
        }, ReportDataSet.From(Rows));

    private static List<string> Texts(PrintedPage page) => page.Elements.OfType<PrintedText>().Select(t => t.Lines[0]).ToList();

    [Fact]
    public void Footer_can_be_left_alone_on_the_next_page()
    {
        PrintedDocument printed = Render(union: false);

        Assert.Equal(2, printed.Pages.Count);
        Assert.Equal(["Toplam 26"], Texts(printed.Pages[1]));
    }

    [Fact]
    public void Footer_with_last_detail_takes_the_last_row_along()
    {
        PrintedDocument printed = Render(union: true);

        Assert.Equal(2, printed.Pages.Count);
        Assert.Equal(["r26", "Toplam 26"], Texts(printed.Pages[1]));
        Assert.Contains("r25", Texts(printed.Pages[0]));
    }
}
