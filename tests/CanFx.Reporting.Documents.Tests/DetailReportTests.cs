// DetailReportTests.cs: detay raporu (master-detail): ilişkiyle bağlanan alt satırlar, gruplar, sayfalama, denetim.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class DetailReportTests
{
    private static readonly Order[] Orders = [new(1, "Ayşe"), new(2, "Mehmet"), new(3, "Zeynep")];

    private static readonly OrderLine[] Lines = [new(1, "Çay", 10m), new(1, "Kahve", 20m), new(2, "Lokum", 5m)];

    private static ReportBand Band(string text, double height = 6) => new() { Height = height, Items = [new TextItem { Text = text, Width = 100, Height = 6 }] };

    private static DetailReportBand LineDetails(bool printWhenEmpty = false) => new()
    {
        ParentKey = "[id]",
        ChildKey = "[orderId]",
        PrintWhenEmpty = printWhenEmpty,
        Report = new ReportDocument
        {
            DataSource = "lines",
            Sort = { new ReportSortKey("[amount]") { Descending = true } },
            ReportHeader = Band("Kalemler"),
            Detail = Band("{RowNumber()}. {[product]}: {[amount]}"),
            ReportFooter = Band("Ara toplam: {Sum([amount])}"),
            NoData = Band("Kalem yok"),
        },
    };

    private static PrintedDocument Render(ReportDocument document) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Orders), sources: new ReportDocumentSources { Data = { ["lines"] = ReportDataSet.From(Lines) } });

    private static List<string> Texts(PrintedDocument document) =>
        document.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines)).ToList();

    [Fact]
    public void Child_rows_follow_each_master_row()
    {
        var document = new ReportDocument
        {
            DataSource = "orders",
            Detail = Band("Sipariş {[id]} - {[customer]}"),
            DetailReports = { LineDetails() },
            ReportFooter = Band("Sipariş sayısı: {Count()}"),
        };

        Assert.Equal(
            ["Sipariş 1 - Ayşe", "Kalemler", "1. Kahve: 20", "2. Çay: 10", "Ara toplam: 30", "Sipariş 2 - Mehmet", "Kalemler", "1. Lokum: 5", "Ara toplam: 5", "Sipariş 3 - Zeynep", "Sipariş sayısı: 3"],
            Texts(Render(document)));
    }

    [Fact]
    public void PrintWhenEmpty_prints_the_no_data_band()
    {
        var document = new ReportDocument { DataSource = "orders", Detail = Band("{[customer]}"), DetailReports = { LineDetails(printWhenEmpty: true) } };

        List<string> texts = Texts(Render(document));

        Assert.Equal(["Zeynep", "Kalemler", "Kalem yok"], texts.Skip(texts.IndexOf("Zeynep")).Take(3));
    }

    [Fact]
    public void Page_totals_count_only_master_rows()
    {
        var document = new ReportDocument
        {
            DataSource = "orders",
            Detail = Band("{[customer]}"),
            DetailReports = { LineDetails() },
            PageFooter = Band("Sayfada {Count()} sipariş"),
        };

        Assert.Contains("Sayfada 3 sipariş", Texts(Render(document)));
    }

    [Fact]
    public void Long_detail_reports_break_across_pages()
    {
        OrderLine[] many = Enumerable.Range(1, 80).Select(i => new OrderLine(1, $"Ürün {i}", i)).ToArray();
        var document = new ReportDocument { DataSource = "orders", Detail = Band("{[customer]}"), DetailReports = { LineDetails() } };

        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Orders), sources: new ReportDocumentSources { Data = { ["lines"] = ReportDataSet.From(many) } });

        Assert.True(printed.Pages.Count > 1);
        Assert.Equal(80, Texts(printed).Count(t => t.Contains("Ürün", StringComparison.Ordinal)));
    }

    [Fact]
    public void Validate_checks_keys_and_the_child_report()
    {
        var document = new ReportDocument
        {
            DataSource = "orders",
            DetailReports =
            {
                new DetailReportBand { ParentKey = "[id]", ChildKey = "[missing]", Report = new ReportDocument { DataSource = "lines", Detail = Band("{[nope]}") } },
                new DetailReportBand { Report = new ReportDocument() },
            },
        };
        var sourceFields = new Dictionary<string, IReadOnlyList<ReportField>> { ["lines"] = ReportDataSet.From(Lines).Fields };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Orders).Fields, sourceFields: sourceFields);

        Assert.Contains(errors, e => e.StartsWith("DetailReports[0].ChildKey", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("DetailReports[0] → Detail", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("DetailReports[1]: ParentKey", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("DetailReports[1]: detay raporunun", StringComparison.Ordinal));
    }
}
