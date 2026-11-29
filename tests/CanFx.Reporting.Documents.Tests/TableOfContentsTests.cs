// TableOfContentsTests.cs: içindekiler öğesi: yer imleri son sayfa numaralarıyla, girinti, doldurma karakteri, başlık.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class TableOfContentsTests
{
    private sealed record Row(string Country, string City);

    private static readonly Row[] Rows = [new("Almanya", "Berlin"), new("Almanya", "Köln"), new("Türkiye", "İzmir")];

    private static ReportDocument Document(int maxLevel = 9) => new()
    {
        ReportHeader = new ReportBand { Height = 20, PageBreakAfter = true, Items = [new TableOfContentsItem { Title = "İçindekiler", Width = 120, Height = 10, MaxLevel = maxLevel }] },
        Groups = [new ReportGroup("[country]") { PageBreakBefore = true, Header = new ReportBand { Height = 8, Items = [new TextItem { Text = "{[country]}", Bookmark = "{[country]}", Width = 60 }] } }],
        Detail = new ReportBand { Height = 8, Items = [new TextItem { Text = "{[city]}", Bookmark = "{[city]}", Width = 60 }] },
    };

    private static PrintedDocument Render(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows));

    [Fact]
    public void Contents_list_bookmarks_with_final_page_numbers()
    {
        PrintedDocument printed = Render(Document());

        Assert.Equal(3, printed.Pages.Count); // içindekiler, Almanya, Türkiye
        List<PrintedText> toc = printed.Pages[0].Elements.OfType<PrintedText>().ToList();
        List<string> texts = toc.Select(t => t.Lines[0]).ToList();
        Assert.Equal("İçindekiler", texts[0]);
        Assert.Equal(["Almanya", "2", "Berlin", "2", "Köln", "2", "Türkiye", "3", "İzmir", "3"], texts.Where(t => !t.StartsWith('.') && t != "İçindekiler"));
        Assert.Contains(texts, t => t.StartsWith("....", StringComparison.Ordinal));

        PrintedText berlin = toc.Single(t => t.Lines[0] == "Berlin");
        PrintedText almanya = toc.Single(t => t.Lines[0] == "Almanya");
        Assert.True(berlin.X > almanya.X + 10, "alt düzey girintili");
        Assert.True(almanya.Bold);
        Assert.False(berlin.Bold);
    }

    [Fact]
    public void MaxLevel_limits_depth()
    {
        List<string> texts = Render(Document(maxLevel: 0)).Pages[0].Elements.OfType<PrintedText>().Select(t => t.Lines[0]).Where(t => !t.StartsWith('.')).ToList();

        Assert.Equal(["İçindekiler", "Almanya", "2", "Türkiye", "3"], texts);
    }
}
