// SemanticTests.cs: anlam katmanı: kaynakta tanımlı metrikler raporlarda adıyla kullanılır.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

public sealed record LineRow(string Category, decimal UnitPrice, int Quantity);

public sealed class SemanticTests
{
    private static readonly LineRow[] Lines = [new("A", 10m, 2), new("A", 5m, 4), new("B", 100m, 1)];

    private static ServiceProvider Services() =>
        new ServiceCollection()
            .AddCanReporting().AddSource("lines", _ => Lines.AsQueryable(), o => o
                .Metric("revenue", "[unitPrice] * [quantity]", ReportAggregate.Sum, "Ciro", "C2")
                .Metric(new ReportMetric("avgPrice", "[unitPrice]", ReportAggregate.Average) { Caption = "Ortalama fiyat" }))
            .Services.BuildServiceProvider();

    private static async Task<ReportResult> RunAsync(ReportDefinition definition)
    {
        using ServiceProvider provider = Services();
        using IServiceScope scope = provider.CreateScope();
        definition.DataSource = "lines";
        return await scope.ServiceProvider.GetRequiredService<IReportService>().RunAsync(definition, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Metric_is_used_by_name_with_its_aggregate_caption_and_format()
    {
        ReportResult result = await RunAsync(new ReportDefinition
        {
            Rows = { new ReportDimension("category") },
            Measures = { new ReportMeasure("revenue", ReportAggregate.Count) }, // özet metrikten: Sum
        });

        ReportResultMeasure measure = Assert.Single(result.Measures);
        Assert.Equal("Ciro", measure.Caption);
        Assert.Equal("C2", measure.Format);
        Assert.Equal(140m, result.Value(result.GrandTotalRow, result.GrandTotalColumn, measure.Name));
    }

    [Fact]
    public async Task Metric_can_be_filtered_and_used_in_expressions()
    {
        ReportResult result = await RunAsync(new ReportDefinition
        {
            FilterExpression = "[revenue] >= 20",
            CalculatedFields = { new ReportCalculatedField("withTax", "[revenue] * 1.2") },
            Measures = { new ReportMeasure("withTax", ReportAggregate.Sum) { Name = "tax" }, new ReportMeasure("avgPrice", ReportAggregate.Sum) { Name = "avg" } },
        });

        Assert.Equal(168m, result.Value(result.GrandTotalRow, result.GrandTotalColumn, "tax")); // (20 + 20 + 100) × 1,2
        Assert.Equal(115m / 3, (decimal)result.Value(result.GrandTotalRow, result.GrandTotalColumn, "avg")!, 10);
    }

    [Fact]
    public void Metric_cannot_shadow_a_field_or_repeat()
    {
        var options = new ReportSourceOptions().Metric("x", "1");
        Assert.Throws<ArgumentException>(() => options.Metric("X", "2"));
        Assert.Throws<ArgumentException>(() => new QueryableReportSource<LineRow>("l", _ => Lines.AsQueryable(), new ReportSourceOptions().Metric("quantity", "1")));
    }

    [Fact]
    public void Referenced_finds_metrics_in_text()
    {
        using ServiceProvider provider = Services();
        IReportDataSource source = provider.GetServices<IReportDataSource>().Single();

        Assert.Equal(["revenue"], ReportSemantics.Referenced(source, "Toplam: {Sum([revenue])} [category]").Select(m => m.Name));
    }
}
