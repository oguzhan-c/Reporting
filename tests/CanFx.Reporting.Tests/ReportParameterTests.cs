using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

/// <summary>Parametreler (tip, varsayılan, kademeli seçenek, denetim), şema sürümü ve özet türleri.</summary>
public sealed class ReportParameterTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync();
        var services = new ServiceCollection();
        services.AddDbContext<SalesDbContext>(o => o.UseSqlite(_connection));
        services.AddCanReporting(o => o.Culture = System.Globalization.CultureInfo.GetCultureInfo("tr-TR"))
            .AddSource("sales", sp => sp.GetRequiredService<SalesDbContext>().Sales.AsNoTracking(), o => o.Hide("id"));
        _services = services.BuildServiceProvider();

        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        SalesDbContext db = scope.ServiceProvider.GetRequiredService<SalesDbContext>();
        await db.Database.EnsureCreatedAsync();
        db.Sales.AddRange(SalesData.Rows.Select(s => new SaleRow
        {
            OrderDate = s.OrderDate,
            Category = s.Category,
            Product = s.Product,
            Country = s.Country,
            Price = (double)s.UnitPrice,
            Quantity = s.Quantity,
            Discount = s.Discount,
            Customer = s.Customer,
        }));
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    private async Task<T> WithReports<T>(Func<IReportService, Task<T>> action)
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        return await action(scope.ServiceProvider.GetRequiredService<IReportService>());
    }

    /// <summary>Ülke (çok değerli, kaynaktan) ve tarih (varsayılanı ifade) parametreli sayım raporu.</summary>
    private static ReportDefinition CountByCategory() => new()
    {
        DataSource = "sales",
        Parameters =
        {
            new ReportParameter("from", ReportDataType.Date) { DefaultExpression = "AddYears(?to, -1)" }, // ?to'ya bağlı: önce o çözülür
            new ReportParameter("to", ReportDataType.Date) { DefaultValue = "2026-01-01" },
            new ReportParameter("countries", ReportDataType.String) { Caption = "Ülkeler", MultiValue = true, AllowNull = true, Lookup = new("country") },
        },
        FilterExpression = "[orderDate] >= ?from and [orderDate] < ?to",
        Filters = { ReportFilter.ForParameter("country", FilterOperator.In, "countries") },
        Rows = { new ReportDimension("category") },
    };

    [Fact]
    public async Task Parameters_filter_in_the_database_with_defaults_in_dependency_order()
    {
        ReportResult all = await WithReports(r => r.RunAsync(CountByCategory(), TestContext.Current.CancellationToken));
        Assert.Equal("database", all.Mode);
        Assert.Equal(4L, all.MatchedRowCount); // 2025 satırları
        Assert.Equal(new DateTime(2025, 1, 1), all.Parameters!["from"]);
        Assert.Null(all.Parameters["countries"]);

        ReportResult turkey = await WithReports(r => r.RunAsync(
            CountByCategory(), new Dictionary<string, object?> { ["countries"] = new[] { "TR" } }, TestContext.Current.CancellationToken));
        Assert.Equal("database", turkey.Mode);
        Assert.Equal(2L, turkey.MatchedRowCount);
        Assert.Equal(["İçecek", "Şekerleme", "Genel toplam"], turkey.RowLabels());
    }

    [Fact]
    public async Task Invalid_values_report_every_error()
    {
        ReportDefinitionException ex = await Assert.ThrowsAsync<ReportDefinitionException>(() => WithReports(r => r.RunAsync(
            CountByCategory(),
            new Dictionary<string, object?> { ["to"] = "yarın", ["countries"] = new[] { "TR", "FR" } },
            TestContext.Current.CancellationToken)));

        Assert.Contains(ex.Errors, e => e.Contains("'to' parametresi: 'yarın' tarih", StringComparison.Ordinal));
        Assert.Contains(ex.Errors, e => e.Contains("'Ülkeler': 'FR' geçerli seçeneklerden değil", StringComparison.Ordinal));

        ReportDefinition required = CountByCategory();
        required.Parameters[1] = required.Parameters[1] with { DefaultValue = null };
        ReportDefinitionException missing = await Assert.ThrowsAsync<ReportDefinitionException>(() => WithReports(r => r.RunAsync(required, TestContext.Current.CancellationToken)));
        Assert.Contains(missing.Errors, e => e.Contains("'to' parametresi zorunlu", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Cascading_options_follow_the_parent_parameter()
    {
        var definition = new ReportDefinition
        {
            DataSource = "sales",
            Parameters =
            {
                // Ürün listesi ülkeye bağlı; tanımda önce gelse de ülke önce çözülür.
                new ReportParameter("product", ReportDataType.String) { AllowNull = true, Lookup = new("product") { FilterExpression = "IsNull(?country) or [country] = ?country" } },
                new ReportParameter("country", ReportDataType.String) { AllowNull = true, Options = { new("TR", "Türkiye"), new("DE", "Almanya") } },
            },
        };

        IReadOnlyList<ReportParameterOption> germany = await WithReports(r => r.GetParameterOptionsAsync(
            definition, "product", new Dictionary<string, object?> { ["country"] = "DE" }, TestContext.Current.CancellationToken));
        Assert.Equal(["Çay", "Kahve", "Lokum", "Tuz"], germany.Select(o => (string?)o.Value));

        IReadOnlyList<ReportParameterOption> all = await WithReports(r => r.GetParameterOptionsAsync(definition, "product", null, TestContext.Current.CancellationToken));
        Assert.Equal(5, all.Count);

        IReadOnlyList<ReportParameterOption> countries = await WithReports(r => r.GetParameterOptionsAsync(definition, "country", null, TestContext.Current.CancellationToken));
        Assert.Equal(["Türkiye", "Almanya"], countries.Select(o => o.Label));
    }

    [Fact]
    public void Definition_errors_include_parameters()
    {
        var definition = new ReportDefinition
        {
            Parameters =
            {
                new ReportParameter("a", ReportDataType.Date) { DefaultExpression = "?b" },
                new ReportParameter("b", ReportDataType.Date) { DefaultExpression = "?a" },
                new ReportParameter("1x", ReportDataType.String),
                new ReportParameter("n", ReportDataType.Number) { DefaultExpression = "'metin'" },
                new ReportParameter("list", ReportDataType.String) { MultiValue = true },
            },
            Filters = { ReportFilter.ForParameter("category", FilterOperator.Equal, "list") },
        };

        IReadOnlyList<string> errors = definition.Validate(SalesData.DataSet.Fields);

        Assert.Contains(errors, e => e.Contains("döngüsel", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'1x'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'n' parametresi: varsayılan ifadenin sonucu", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("yalnızca In / NotIn", StringComparison.Ordinal));
    }

    [Fact]
    public void Engine_binds_parameters_when_called_directly()
    {
        var definition = new ReportDefinition
        {
            Parameters = { new ReportParameter("minQty", ReportDataType.Number) },
            FilterExpression = "[quantity] >= ?minQty",
        };

        ReportResult result = SalesData.Engine().Run(definition, SalesData.DataSet, new Dictionary<string, object?> { ["minQty"] = 5 });

        Assert.Equal(4L, result.MatchedRowCount);
        Assert.Equal(5m, result.Parameters!["minQty"]);
        Assert.Throws<ReportDefinitionException>(() => SalesData.Engine().Run(definition, SalesData.DataSet, new Dictionary<string, object?>()));
    }

    [Fact]
    public void Calculated_field_types_are_inferred()
    {
        ReportResult result = SalesData.Run(new ReportDefinition
        {
            CalculatedFields = { new ReportCalculatedField("size", "Iif([quantity] > 5, 'çok', 'az')") },
            Rows = { new ReportDimension("size") },
        });
        Assert.Equal(["az", "çok", "Genel toplam"], result.RowLabels());

        var invalid = new ReportDefinition
        {
            CalculatedFields = { new ReportCalculatedField("size", "Iif([quantity] > 5, 'çok', 'az')") },
            Rows = { new ReportDimension("size") { DateGrouping = DateGrouping.Year } },
        };
        Assert.Contains(invalid.Validate(SalesData.DataSet.Fields), e => e.Contains("tarih değil", StringComparison.Ordinal));
    }

    [Fact]
    public void Old_definitions_are_migrated_and_newer_ones_rejected()
    {
        ReportDefinition old = ReportDefinitionJson.Deserialize("""{"dataSource":"sales","rows":[{"field":"category"}]}""");
        Assert.Equal(ReportDefinitionJson.CurrentVersion, old.SchemaVersion);
        Assert.Equal("category", old.Rows[0].Field);

        string json = ReportDefinitionJson.Serialize(old);
        Assert.Contains($"\"schemaVersion\":{ReportDefinitionJson.CurrentVersion}", json, StringComparison.Ordinal);

        ReportDefinition roundTrip = ReportDefinitionJson.Deserialize(ReportDefinitionJson.Serialize(CountByCategory()));
        Assert.Equal(3, roundTrip.Parameters.Count);
        Assert.Equal("countries", roundTrip.Filters[0].Parameter);

        Assert.Throws<ReportDefinitionException>(() => ReportDefinitionJson.Deserialize("""{"schemaVersion":99}"""));
        Assert.Contains(new ReportDefinition { SchemaVersion = 99 }.Validate([]), e => e.Contains("daha yeni", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(ReportAggregate.Sum, ReportAggregateKind.Distributive)]
    [InlineData(ReportAggregate.Max, ReportAggregateKind.Distributive)]
    [InlineData(ReportAggregate.Average, ReportAggregateKind.Algebraic)]
    [InlineData(ReportAggregate.StdDev, ReportAggregateKind.Algebraic)]
    [InlineData(ReportAggregate.Median, ReportAggregateKind.Holistic)]
    [InlineData(ReportAggregate.CountDistinct, ReportAggregateKind.Holistic)]
    [InlineData(ReportAggregate.First, ReportAggregateKind.Holistic)]
    public void Aggregates_are_classified(ReportAggregate aggregate, ReportAggregateKind kind)
    {
        Assert.Equal(kind, ReportAggregates.KindOf(aggregate));
        Assert.Equal(kind != ReportAggregateKind.Holistic, ReportEngine.IsDecomposable(aggregate));
    }
}
