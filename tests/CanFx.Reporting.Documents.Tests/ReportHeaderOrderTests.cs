// ReportHeaderOrderTests.cs: ilk sayfada rapor başlığı sayfa başlığının üstünde basılır.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ReportHeaderOrderTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 36m, new DateTime(2024, 2, 10)),
    ];

    private static TextItem Text(double width, string text) => new() { Width = width, Height = 6, Text = text };

    [Fact]
    public void Report_header_is_printed_above_the_page_header_on_the_first_page()
    {
        var report = new ReportDocument
        {
            ReportHeader = new ReportBand { Height = 12, Items = [Text(100, "Satış raporu")] },
            PageHeader = new ReportBand { Height = 8, Items = [Text(60, "Ürün")] },
            Detail = new ReportBand { Height = 6, Items = [Text(60, "{[product]}")] },
        };

        PrintedDocument document = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(report, ReportDataSet.From(Sales));

        PrintedPage page = Assert.Single(document.Pages);
        double Top(string text) => page.Elements.OfType<PrintedText>().Single(t => string.Join(" ", t.Lines) == text).Y;
        Assert.True(Top("Satış raporu") < Top("Ürün"));
        Assert.True(Top("Ürün") < Top("Çay"));
        Assert.True(Top("Çay") < Top("Kahve"));
    }
}
