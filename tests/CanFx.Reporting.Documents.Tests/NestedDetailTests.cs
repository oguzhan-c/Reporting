// NestedDetailTests.cs: iç içe koleksiyondan detay raporu (DataMember): ana satırın listesi, sıralama, filtre, boş liste, denetim.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class NestedDetailTests
{
    private sealed record Item(string Product, decimal Amount);

    private sealed record Invoice(int No, string Customer, List<Item> Items);

    private static readonly Invoice[] Invoices =
    [
        new(1, "Ayşe", [new("Çay", 10m), new("Kahve", 20m)]),
        new(2, "Mehmet", []),
        new(3, "Zeynep", [new("Lokum", 5m), new("Simit", 0m)]),
    ];

    private static ReportBand Band(string text) => new() { Height = 6, Items = [new TextItem { Text = text, Width = 100, Height = 6 }] };

    private static DetailReportBand Items(bool printWhenEmpty = false) => new()
    {
        DataMember = "items",
        PrintWhenEmpty = printWhenEmpty,
        Report = new ReportDocument
        {
            Filters = { new ReportFilter("amount", FilterOperator.GreaterThan, [0m]) },
            Sort = { new ReportSortKey("[amount]") { Descending = true } },
            Detail = Band("- {[product]}: {[amount]}"),
            ReportFooter = Band("Toplam: {Sum([amount])}"),
            NoData = Band("Kalem yok"),
        },
    };

    private static List<string> Texts(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Invoices))
            .Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines)).ToList();

    [Fact]
    public void Items_of_each_master_row_are_printed()
    {
        var document = new ReportDocument { Detail = Band("Fatura {[no]} - {[customer]}"), DetailReports = { Items() } };

        Assert.Equal(
            ["Fatura 1 - Ayşe", "- Kahve: 20", "- Çay: 10", "Toplam: 30", "Fatura 2 - Mehmet", "Fatura 3 - Zeynep", "- Lokum: 5", "Toplam: 5"],
            Texts(document));
    }

    [Fact]
    public void Empty_list_prints_no_data_when_asked()
    {
        var document = new ReportDocument { Detail = Band("{[customer]}"), DetailReports = { Items(printWhenEmpty: true) } };

        List<string> texts = Texts(document);

        Assert.Equal(["Mehmet", "Kalem yok"], texts.Skip(texts.IndexOf("Mehmet")).Take(2));
    }

    [Fact]
    public void Validate_requires_a_collection_field()
    {
        var document = new ReportDocument { Detail = Band("{[customer]}"), DetailReports = { Items() with { DataMember = "customer" } } };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Invoices).Fields);

        Assert.Contains(errors, e => e.Contains("'customer'", StringComparison.Ordinal) && e.Contains("koleksiyon", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_checks_child_expressions_against_item_fields()
    {
        var document = new ReportDocument { Detail = Band("{[customer]}"), DetailReports = { Items() } };
        document.DetailReports[0].Report.Detail = Band("{[yok]}");

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Invoices).Fields);

        Assert.Contains(errors, e => e.StartsWith("DetailReports[0]", StringComparison.Ordinal) && e.Contains("yok", StringComparison.Ordinal));
        Assert.DoesNotContain(errors, e => e.Contains("amount", StringComparison.Ordinal));
    }
}
