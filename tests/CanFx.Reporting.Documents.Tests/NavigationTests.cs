// NavigationTests.cs: yer imleri (belge haritası), bağlantılar, çapalar ve ayrıntı raporu bağlantısı; PDF / HTML çıktısı.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class NavigationTests
{
    private sealed record Row(string Group, string Name, int Id);

    private static readonly Row[] Rows = [new("A", "a1", 1), new("A", "a2", 2), new("B", "b 1", 3)];

    private static PrintedDocument Render(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows));

    private static ReportDocument Grouped(ReportItem detail) => new()
    {
        Groups = [new ReportGroup("[group]") { Header = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[group]}", Bookmark = "Grup {[group]}" }] } }],
        Detail = new ReportBand { Height = 6, Items = [detail] },
    };

    [Fact]
    public void Bookmarks_nest_by_group_level()
    {
        PrintedDocument printed = Render(Grouped(new TextItem { Text = "{[name]}", Bookmark = "{[name]}" }));

        Assert.Equal(["Grup A", "Grup B"], printed.Bookmarks.Select(b => b.Text));
        Assert.Equal(["a1", "a2"], printed.Bookmarks[0].Children.Select(b => b.Text));
        Assert.Equal(["b 1"], printed.Bookmarks[1].Children.Select(b => b.Text));
        Assert.True(printed.Bookmarks[0].Children[1].Y > printed.Bookmarks[0].Children[0].Y);
        Assert.All(printed.Bookmarks, b => Assert.Equal(1, b.Page));
    }

    [Fact]
    public void Explicit_level_flattens_tree()
    {
        PrintedDocument printed = Render(Grouped(new TextItem { Text = "{[name]}", Bookmark = "{[name]}", BookmarkLevel = 0 }));

        Assert.Equal(["Grup A", "a1", "a2", "Grup B", "b 1"], printed.Bookmarks.Select(b => b.Text));
    }

    [Fact]
    public void Url_anchor_and_drill_through_become_links()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Height = 6,
                Items =
                [
                    new TextItem { Text = "{[name]}", Width = 30, Url = "https://ornek.com/m?ad={[name]}", Anchor = "m{[id]}" },
                    new TextItem { Text = "kötü", X = 30, Width = 20, Url = "javascript:alert({[id]})" },
                    new TextItem { Text = "git", X = 50, Width = 20, Url = "#m1" },
                    new TextItem { Text = "detay", X = 70, Width = 20, DrillThrough = new ReportDrillThrough { Report = "Müşteri Detay", Parameters = { ["id"] = "[id]", ["ad"] = "[name]" } } },
                ],
            },
        };

        PrintedPage page = Assert.Single(Render(document).Pages);
        PrintedText[] texts = page.Elements.OfType<PrintedText>().ToArray();

        Assert.Equal("https://ornek.com/m?ad=a1", texts[0].Link);
        Assert.Equal("m1", texts[0].Anchor);
        Assert.Null(texts[1].Link);
        Assert.Equal("#m1", texts[2].Link);
        Assert.Equal("report:M%C3%BC%C5%9Fteri%20Detay?id=3&ad=b%201", texts[^1].Link);
    }

    [Fact]
    public void Pdf_has_outline_and_link_annotations()
    {
        var document = Grouped(new TextItem { Text = "{[name]}", Bookmark = "{[name]}", Url = "https://ornek.com/{[id]}", Anchor = "r{[id]}" });
        document.Detail!.Items.Add(new TextItem { Text = "ilk", X = 40, Url = "#r1" });
        PrintedDocument printed = Render(document);

        string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(printed));

        Assert.Contains("/Outlines", pdf, StringComparison.Ordinal);
        Assert.Contains("/PageMode /UseOutlines", pdf, StringComparison.Ordinal);
        Assert.Contains("/Type /Outlines", pdf, StringComparison.Ordinal);
        Assert.Contains("/URI (https://ornek.com/1)", pdf, StringComparison.Ordinal);
        Assert.Contains("/Dest [", pdf, StringComparison.Ordinal);
        Assert.Equal(6, CountOf(pdf, "/Title <FEFF")); // bilgi sözlüğü + 2 grup + 3 satır
    }

    [Fact]
    public void Html_has_map_links_and_anchors()
    {
        var document = Grouped(new TextItem { Text = "{[name]}", Bookmark = "{[name]}", Anchor = "r{[id]}", DrillThrough = new ReportDrillThrough { Report = "D", Parameters = { ["id"] = "[id]" } } });
        document.Detail!.Items.Add(new TextItem { Text = "ilk", X = 40, Url = "#r1" });

        string html = ReportDocumentExporter.ToHtml(Render(document));

        Assert.Contains("<nav class=\"cfx-map\">", html, StringComparison.Ordinal);
        Assert.Contains("href=\"#cfx-b0\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"cfx-b0\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"cfx-a-r1\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"#cfx-a-r1\"", html, StringComparison.Ordinal);
        Assert.Contains("data-report=\"report:D?id=1\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_rejects_unsafe_constant_url_and_empty_drill_report()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand
            {
                Items =
                [
                    new TextItem { Text = "x", Url = "javascript:alert(1)" },
                    new TextItem { Text = "y", Url = "https://ornek.com" },
                    new TextItem { Text = "z", DrillThrough = new ReportDrillThrough { Parameters = { ["id"] = "[yok]" } } },
                    new TextItem { Text = "w", Bookmark = "{[name", BookmarkLevel = -1 },
                ],
            },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Rows).Fields);

        Assert.Single(errors, e => e.Contains(".Url", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("DrillThrough", StringComparison.Ordinal) && e.Contains("boş", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("DrillThrough.Parameters[id]", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains(".Bookmark", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("BookmarkLevel", StringComparison.Ordinal));
    }

    private static int CountOf(string text, string part)
    {
        int count = 0;
        for (int at = text.IndexOf(part, StringComparison.Ordinal); at >= 0; at = text.IndexOf(part, at + 1, StringComparison.Ordinal))
            count++;
        return count;
    }
}
