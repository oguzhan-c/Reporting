// SubreportTests.cs: Alt rapor: ana satıra bağlı süzme, adıyla rapor, verisiz alt rapor, denetim, servis.
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed record Order(int Id, string Customer);

public sealed record OrderLine(int OrderId, string Product, decimal Amount);

public sealed class SubreportTests
{
    private static readonly Order[] Orders = [new(1, "Ayşe"), new(2, "Mehmet"), new(3, "Zeynep")];

    private static readonly OrderLine[] Lines = [new(1, "Çay", 10m), new(1, "Kahve", 20m), new(2, "Lokum", 5m)];

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static ReportBand Band(params ReportItem[] items) => new() { Height = 6, Items = [.. items] };

    private static TextItem Text(string text, double x = 0, double y = 0) => new() { X = x, Y = y, Width = 100, Height = 6, Text = text };

    /// <summary>Siparişin kalemleri: orderId parametresiyle süzülür.</summary>
    private static ReportDocument LinesReport() => new()
    {
        DataSource = "lines",
        Parameters = { new ReportParameter("orderId", ReportDataType.Number) },
        Filters = { ReportFilter.ForParameter("orderId", FilterOperator.Equal, "orderId") },
        Detail = Band(Text("{[product]}: {[amount]}")),
        ReportFooter = Band(Text("Ara toplam: {Sum([amount])}")) with { Visible = "Count() > 0" },
        NoData = Band(Text("Kalem yok")),
    };

    private static ReportDocument OrdersReport(SubreportItem subreport) => new()
    {
        DataSource = "orders",
        Detail = Band(Text("Sipariş {[id]} - {[customer]}"), subreport with { X = 10, Y = 6, Width = 150 }),
    };

    private static SubreportItem Inline() => new() { Report = LinesReport(), Parameters = { ["orderId"] = "[id]" } };

    private static ReportDocumentSources Sources() => new() { Data = { ["lines"] = ReportDataSet.From(Lines) } };

    private static List<PrintedText> Texts(PrintedDocument document) => document.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).ToList();

    private static string Line(PrintedText text) => string.Join(" ", text.Lines);

    [Fact]
    public void Subreport_prints_the_rows_of_each_master_row()
    {
        PrintedDocument printed = Engine().Render(OrdersReport(Inline()), ReportDataSet.From(Orders), sources: Sources());

        Assert.Equal(
            ["Sipariş 1 - Ayşe", "Çay: 10", "Kahve: 20", "Ara toplam: 30", "Sipariş 2 - Mehmet", "Lokum: 5", "Ara toplam: 5", "Sipariş 3 - Zeynep", "Kalem yok"],
            Texts(printed).Select(Line));

        List<PrintedText> texts = Texts(printed);
        double left = TextLayout.Millimeters(15);
        Assert.Equal(left + TextLayout.Millimeters(10), texts[1].X, 3); // alt rapor öğenin konumunda
        Assert.True(texts[1].Y >= texts[0].Y + texts[0].Height - 0.01);
        Assert.True(texts[4].Y >= texts[3].Y + texts[3].Height - 0.01); // sonraki sipariş alt raporun altında
    }

    [Fact]
    public void Named_subreport_is_resolved_from_sources()
    {
        ReportDocument lines = LinesReport();
        var sources = new ReportDocumentSources { Reports = name => name == "Kalemler" ? lines : null, Data = { ["lines"] = ReportDataSet.From(Lines) } };
        var item = new SubreportItem { ReportName = "Kalemler", Parameters = { ["orderId"] = "[id]" } };

        PrintedDocument printed = Engine().Render(OrdersReport(item), ReportDataSet.From(Orders), sources: sources);

        Assert.Contains("Lokum: 5", Texts(printed).Select(Line));
    }

    [Fact]
    public void Subreport_without_its_data_fails_clearly()
    {
        var error = Assert.Throws<ReportDefinitionException>(() => Engine().Render(OrdersReport(Inline()), ReportDataSet.From(Orders)));
        Assert.Contains("'lines'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Subreport_links_and_contents_are_validated()
    {
        IReadOnlyList<ReportField> orderFields = ReportDataSet.From(Orders).Fields;
        var fields = new Dictionary<string, IReadOnlyList<ReportField>> { ["lines"] = ReportDataSet.From(Lines).Fields };

        var both = new SubreportItem { Report = LinesReport(), ReportName = "Kalemler" };
        Assert.Contains(ReportDocumentJson.Validate(OrdersReport(both), orderFields), e => e.Contains("Report ya da ReportName", StringComparison.Ordinal));

        var wrongLink = new SubreportItem { Report = LinesReport(), Parameters = { ["siparis"] = "[nope]" } };
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(OrdersReport(wrongLink), orderFields);
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[1].Parameters[siparis]:", StringComparison.Ordinal));
        Assert.Contains("Detail.Items[1]: 'siparis' parametresi alt raporda yok.", errors);
        Assert.Contains("Detail.Items[1]: alt raporun zorunlu 'orderId' parametresi bağlanmadı.", errors);

        ReportDocument broken = LinesReport();
        broken.Detail = Band(Text("{[nope]}"));
        errors = ReportDocumentJson.Validate(OrdersReport(new SubreportItem { Report = broken, Parameters = { ["orderId"] = "[id]" } }), orderFields, sourceFields: fields);
        Assert.Contains(errors, e => e.StartsWith("Detail.Items[1] → Detail.Items[0]:", StringComparison.Ordinal));
    }

    [Fact]
    public void Self_referencing_subreport_is_stopped()
    {
        ReportDocument loop = OrdersReport(new SubreportItem { ReportName = "Dongu" });
        var sources = new ReportDocumentSources { Reports = _ => loop, Data = { ["orders"] = ReportDataSet.From(Orders) } };

        var error = Assert.Throws<ReportDefinitionException>(() => Engine().Render(loop, ReportDataSet.From(Orders), sources: sources));
        Assert.Contains("çok derin", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Service_reads_subreport_sources()
    {
        var services = new ServiceCollection();
        services.AddCanReporting(o => o.Culture = CultureInfo.GetCultureInfo("tr-TR"))
            .AddSource("orders", _ => Orders.AsQueryable())
            .AddSource("lines", _ => Lines.AsQueryable())
            .AddDocuments();
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService reports = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();

        PrintedDocument printed = await reports.RenderAsync(OrdersReport(Inline()), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("Ara toplam: 30", Texts(printed).Select(Line));
        Assert.Equal(3, printed.RowCount);
    }
}
