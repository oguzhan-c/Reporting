// InlineFormatTests.cs: metinde satır içi biçim ({ifade:biçim}) ve FormatString.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class InlineFormatTests
{
    private static readonly Sale[] Sales = [new("İçecek", "Çay", 1234.5m, new DateTime(2024, 1, 15))];

    private static string Render(string text, string? format = null)
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = text, Format = format, Width = 120 }] },
        };
        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales));
        return string.Join(" ", Assert.Single(printed.Pages).Elements.OfType<PrintedText>().Single().Lines);
    }

    [Fact]
    public void Part_format_overrides_the_item_format()
    {
        Assert.Equal("Tarih: 15.01.2024, tutar: 1.234,50", Render("Tarih: {[orderDate]:dd.MM.yyyy}, tutar: {[amount]}", "N2"));
        Assert.Equal("1.235", Render("{[amount]:N0}"));
        Assert.Equal("Saat 00:00", Render("Saat {[orderDate]:HH:mm}")); // biçimde ':' olabilir
        Assert.Equal("a:b", Render("{'a:b'}")); // tırnak içindeki ':' biçim değil
    }

    [Fact]
    public void FormatString_and_field_format_in_expressions()
    {
        Assert.Equal("Çay - 1.234,50 TL", Render("{FormatString('{0} - {1:N2} TL', [product], [amount])}"));
        Assert.Equal("15.01.2024", Render("{[orderDate!dd.MM.yyyy]}"));
    }
}
