// RowFilterTests.cs: satır düzeyi güvenlik (AddRowFilter): pivot, satır okuma ve parametre seçenekleri süzülür.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

public sealed record OwnedRow(string Owner, string Region, decimal Amount);

/// <summary>Testte istek başına kullanıcı (scoped).</summary>
public sealed class TestUser
{
    public string? Name { get; set; }

    public bool IsAdmin { get; set; }
}

public sealed class RowFilterTests
{
    private static readonly OwnedRow[] Rows =
    [
        new("ayse", "Ege", 10m),
        new("ayse", "Marmara", 20m),
        new("mehmet", "Ege", 5m),
    ];

    private static ServiceProvider Services(string? onlySource = null)
    {
        var services = new ServiceCollection();
        services.AddScoped<TestUser>();
        CanReportingBuilder builder = services.AddCanReporting()
            .AddSource("owned", _ => Rows.AsQueryable(), o => o.DatabaseMode = false)
            .AddSource("other", _ => Rows.AsQueryable(), o => o.DatabaseMode = false);
        System.Linq.Expressions.Expression<Func<OwnedRow, bool>>? Filter(IServiceProvider sp)
        {
            TestUser user = sp.GetRequiredService<TestUser>();
            if (user.IsAdmin)
                return null;
            string? name = user.Name;
            return row => row.Owner == name;
        }

        if (onlySource is null)
            builder.AddRowFilter<OwnedRow>(Filter);
        else
            builder.AddRowFilter<OwnedRow>(onlySource, Filter);
        return services.BuildServiceProvider();
    }

    private static async Task<decimal?> Total(IServiceProvider provider, string user, bool admin = false, string source = "owned")
    {
        using IServiceScope scope = provider.CreateScope();
        TestUser current = scope.ServiceProvider.GetRequiredService<TestUser>();
        current.Name = user;
        current.IsAdmin = admin;
        var definition = new ReportDefinition { DataSource = source, Measures = { new ReportMeasure("amount", ReportAggregate.Sum) } };
        ReportResult result = await scope.ServiceProvider.GetRequiredService<IReportService>().RunAsync(definition, TestContext.Current.CancellationToken);
        return result.Values[0][0] is { } value ? Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture) : null;
    }

    [Fact]
    public async Task Rows_are_filtered_for_the_user_and_admin_sees_all()
    {
        using ServiceProvider provider = Services();

        Assert.Equal(30m, await Total(provider, "ayse"));
        Assert.Equal(5m, await Total(provider, "mehmet"));
        Assert.Equal(35m, await Total(provider, "boss", admin: true));
    }

    [Fact]
    public async Task Filter_can_target_a_single_source()
    {
        using ServiceProvider provider = Services(onlySource: "owned");

        Assert.Equal(5m, await Total(provider, "mehmet", source: "owned"));
        Assert.Equal(35m, await Total(provider, "mehmet", source: "other"));
    }

    [Fact]
    public async Task Row_reading_and_parameter_options_are_filtered_too()
    {
        using ServiceProvider provider = Services();
        using IServiceScope scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<TestUser>().Name = "mehmet";
        IReportService reports = scope.ServiceProvider.GetRequiredService<IReportService>();
        var definition = new ReportDefinition
        {
            DataSource = "owned",
            Parameters = [new ReportParameter("region", ReportDataType.String) { AllowNull = true, Lookup = new ReportParameterLookup("region") }],
        };

        ReportRows rows = await reports.ReadRowsAsync(definition, null, TestContext.Current.CancellationToken);
        IReadOnlyList<ReportParameterOption> regions = await reports.GetParameterOptionsAsync(definition, "region", null, TestContext.Current.CancellationToken);

        Assert.Single(rows.Data.Rows);
        Assert.Equal(["Ege"], regions.Select(o => o.Value));
    }
}
