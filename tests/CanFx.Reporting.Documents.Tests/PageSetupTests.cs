// PageSetupTests.cs: görüntüleyiciden sayfa yapısı ($page): yön, kağıt, kenar boşlukları; sınırlar ve JSON değeri.
using System.Globalization;
using System.Text.Json;

namespace CanFx.Reporting.Documents.Tests;

public sealed class PageSetupTests
{
    private sealed record Row(string Name);

    private static ReportDocument Document() => new() { Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[name]}", Width = 40 }] } };

    private static PrintedDocument Render(object? page) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(Document(), ReportDataSet.From(new[] { new Row("a") }), page is null ? null : new Dictionary<string, object?> { ["$page"] = page });

    [Fact]
    public void Orientation_and_paper_come_from_the_setup()
    {
        PrintedDocument portrait = Render(null);
        PrintedDocument landscape = Render(new ReportPageSetup { Size = PaperSize.A3, Orientation = PageOrientation.Landscape });

        Assert.True(portrait.PageHeight > portrait.PageWidth);
        Assert.True(landscape.PageWidth > landscape.PageHeight);
        Assert.Equal(420 * 72 / 25.4, landscape.PageWidth, 0);
    }

    [Fact]
    public void Margins_move_the_content_and_are_clamped()
    {
        PrintedText normal = Render(null).Pages[0].Elements.OfType<PrintedText>().Single();
        PrintedText wide = Render(new ReportPageSetup { MarginLeft = 40, MarginTop = 500 }).Pages[0].Elements.OfType<PrintedText>().Single();

        Assert.Equal(normal.X + (25 * 72 / 25.4), wide.X, 1); // 15 mm → 40 mm
        Assert.Equal(normal.Y + (85 * 72 / 25.4), wide.Y, 1); // 500 mm istendi, en çok 100 mm
    }

    [Fact]
    public void Setup_can_arrive_as_json()
    {
        JsonElement json = JsonDocument.Parse("""{"orientation":"Landscape","marginLeft":5}""").RootElement;

        PrintedDocument printed = Render(json);

        Assert.True(printed.PageWidth > printed.PageHeight);
    }
}
