// ScopedExpressionTests.cs: koşullu toplamalar (SumIf, CountIf …), iç içe koleksiyon toplamları ([liste][koşul].Sum(x)), üst kapsam [^.alan].
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ScopedExpressionTests
{
    private sealed record Item(string Product, decimal Amount);

    private sealed record Invoice(int No, string Customer, decimal Limit, bool Paid, List<Item> Items);

    private static readonly Invoice[] Invoices =
    [
        new(1, "Ayşe", 15m, true, [new("Çay", 10m), new("Kahve", 20m)]),
        new(2, "Mehmet", 0m, false, [new("Su", 0m)]),
        new(3, "Zeynep", 4m, true, [new("Lokum", 5m), new("Simit", 3m)]),
    ];

    private static ReportBand Band(string text) => new() { Height = 6, Items = [new TextItem { Text = text, Width = 150, Height = 6 }] };

    private static List<string> Texts(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Invoices))
            .Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines)).ToList();

    [Fact]
    public void Conditional_aggregates_count_matching_rows()
    {
        var document = new ReportDocument
        {
            ReportFooter = Band("{CountIf([paid])} / {Count()} ödendi, limit toplamı {SumIf([limit], [paid])}, en küçük {MinIf([limit], [limit] > 0)}"),
        };

        Assert.Equal(["2 / 3 ödendi, limit toplamı 19, en küçük 4"], Texts(document));
    }

    [Fact]
    public void Nested_collection_aggregates_per_row()
    {
        var document = new ReportDocument
        {
            Detail = Band("{[customer]}: {[items].Sum([amount])} / {[items].Count()} / {[items][[amount] > 4].Count()} / {Iif([items].Exists(), 'var', 'yok')} / {[items][[amount] > [^.limit]].Count()}"),
        };

        Assert.Equal(
            ["Ayşe: 30 / 2 / 2 / var / 1", "Mehmet: 0 / 1 / 0 / var / 0", "Zeynep: 8 / 2 / 1 / var / 1"],
            Texts(document));
    }

    [Fact]
    public void Nested_aggregate_works_in_calculated_fields_and_sort()
    {
        var document = new ReportDocument
        {
            CalculatedFields = { new ReportCalculatedField("toplam", "[items].Sum([amount])") },
            Sort = { new ReportSortKey("[toplam]") },
            Detail = Band("{[customer]} {[toplam]}"),
        };

        Assert.Equal(["Mehmet 0", "Zeynep 8", "Ayşe 30"], Texts(document));
    }

    [Fact]
    public void Detail_report_reads_master_fields_with_caret()
    {
        var document = new ReportDocument
        {
            Detail = Band("{[no]}"),
            DetailReports =
            {
                new DetailReportBand { DataMember = "items", Report = new ReportDocument { Detail = Band("{[product]} ({[^.customer]}, {[amount] + [^.limit]})") } },
            },
        };

        Assert.Equal(["1", "Çay (Ayşe, 25)", "Kahve (Ayşe, 35)", "2", "Su (Mehmet, 0)", "3", "Lokum (Zeynep, 9)", "Simit (Zeynep, 7)"], Texts(document));
    }

    [Fact]
    public void Caret_without_parent_is_an_error()
    {
        var document = new ReportDocument { Detail = Band("{[^.customer]}") };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Invoices).Fields);

        Assert.Contains(errors, e => e.Contains("üst kapsam yok", StringComparison.Ordinal));
    }

    [Fact]
    public void Collection_aggregate_rejects_unknown_function()
    {
        var document = new ReportDocument { Detail = Band("{[items].Total([amount])}") };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Invoices).Fields);

        Assert.Contains(errors, e => e.Contains("koleksiyon toplaması değil", StringComparison.Ordinal));
    }
}
