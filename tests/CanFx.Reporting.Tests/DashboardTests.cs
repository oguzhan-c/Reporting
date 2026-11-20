// DashboardTests.cs: gösterge panelleri: ortak parametre, gösterge başına hata, JSON ve denetim.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

public sealed class DashboardTests
{
    private static readonly LineRow[] Lines = [new("A", 10m, 2), new("A", 5m, 4), new("B", 100m, 1)];

    private static ReportDashboard Dashboard() => new()
    {
        Name = "Satis",
        Title = "Satış paneli",
        Parameters = [new ReportParameter("category", ReportDataType.String) { AllowNull = true }],
        Widgets =
        [
            new ReportDashboardWidget
            {
                Name = "ciro",
                Kind = ReportWidgetKind.Kpi,
                Width = 3,
                Definition = new ReportDefinition
                {
                    DataSource = "lines",
                    Parameters = [new ReportParameter("category", ReportDataType.String) { AllowNull = true }],
                    FilterExpression = "IsNull(?category) or [category] = ?category",
                    Measures = { new ReportMeasure("quantity", ReportAggregate.Sum) { Name = "adet" } },
                },
            },
            new ReportDashboardWidget
            {
                Name = "kategoriler",
                Kind = ReportWidgetKind.Chart,
                Chart = ReportWidgetChart.Pie,
                Definition = new ReportDefinition { DataSource = "lines", Rows = { new ReportDimension("category") } },
            },
            new ReportDashboardWidget { Name = "bozuk", Definition = new ReportDefinition { DataSource = "lines", Rows = { new ReportDimension("missing") } } },
        ],
    };

    private static ServiceProvider Services() =>
        new ServiceCollection()
            .AddCanReporting().AddSource("lines", _ => Lines.AsQueryable()).AddDashboard(Dashboard())
            .Services.BuildServiceProvider();

    [Fact]
    public async Task Widgets_run_with_the_shared_parameters_and_errors_stay_in_their_widget()
    {
        using ServiceProvider provider = Services();
        using IServiceScope scope = provider.CreateScope();
        IReportDashboardService dashboards = scope.ServiceProvider.GetRequiredService<IReportDashboardService>();

        ReportDashboardResult result = await dashboards.RunAsync(dashboards.Find("satis")!, new Dictionary<string, object?> { ["category"] = "A" }, TestContext.Current.CancellationToken);

        ReportWidgetResult kpi = result.Widgets[0];
        Assert.Equal(6m, kpi.Result!.Value(kpi.Result.GrandTotalRow, kpi.Result.GrandTotalColumn, "adet"));
        Assert.Equal(ReportWidgetChart.Pie, result.Widgets[1].Chart);
        Assert.NotNull(result.Widgets[1].Result); // parametresi olmayan gösterge de çalışır
        Assert.Null(result.Widgets[2].Result);
        Assert.Contains("missing", result.Widgets[2].Error, StringComparison.Ordinal);
    }

    [Fact]
    public void Dashboard_survives_json_and_is_validated()
    {
        ReportDashboard read = ReportDashboard.Deserialize(Dashboard().Serialize());

        Assert.Equal(3, read.Widgets.Count);
        Assert.Equal(ReportWidgetKind.Kpi, read.Widgets[0].Kind);
        Assert.Equal("lines", read.Widgets[0].Definition.DataSource);

        using ServiceProvider provider = Services();
        IReportDataSource source = provider.GetServices<IReportDataSource>().Single();
        IReadOnlyList<string> errors = read.Validate(name => name == "lines" ? source : null);
        Assert.Single(errors);
        Assert.StartsWith("bozuk:", errors[0], StringComparison.Ordinal);
        Assert.Throws<ReportDefinitionException>(() => ReportDashboard.Deserialize("{ bozuk"));
    }
}
