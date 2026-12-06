// PostgresSourceTests.cs: EF Core kaynağı gerçek PostgreSQL'de: süzgecin SQL'e çevrilmesi, tarih parametreleri, ilişki alanları.
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace CanFx.Reporting.Postgres.Tests;

public sealed class PgCategory
{
    public int Id { get; set; }

    public string Name { get; set; } = "";
}

public sealed class PgSale
{
    public int Id { get; set; }

    public int CategoryId { get; set; }

    public string Product { get; set; } = "";

    public decimal Amount { get; set; }

    /// <summary>UTC: PostgreSQL'de <c>timestamp with time zone</c>.</summary>
    public DateTime SoldAt { get; set; }
}

/// <summary>canfxgen'in ürettiği satır tipinin biçimi: atamalı özellikler, ilişki alanı alt sorguyla.</summary>
public sealed class PgSaleRow
{
    public string Product { get; init; } = "";

    public decimal Amount { get; init; }

    public DateTime SoldAt { get; init; }

    public string? CategoryName { get; init; }
}

public sealed class PgDbContext(DbContextOptions<PgDbContext> options) : DbContext(options)
{
    public DbSet<PgCategory> Categories => Set<PgCategory>();

    public DbSet<PgSale> Sales => Set<PgSale>();
}

/// <summary>
/// <c>CAN_TEST_POSTGRES</c> (ör. <c>Host=localhost;Username=postgres;Password=...</c>) verilirse çalışır. Her çalışma kendi
/// veritabanını (<c>canfx_test_...</c>) oluşturur ve sonunda siler; bağlantı metnindeki veritabanına dokunmaz.
/// </summary>
public sealed class PostgresSourceTests : IAsyncLifetime
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("CAN_TEST_POSTGRES");

    private readonly List<string> _sql = [];
    private ServiceProvider? _services;

    private static bool Enabled => !string.IsNullOrWhiteSpace(Server);

    public async ValueTask InitializeAsync()
    {
        if (!Enabled)
            return;

        var connection = new NpgsqlConnectionStringBuilder(Server) { Database = "canfx_test_" + Guid.NewGuid().ToString("N") };
        var services = new ServiceCollection();
        services.AddDbContext<PgDbContext>(o => o
            .UseNpgsql(connection.ConnectionString)
            .LogTo(message => { lock (_sql) _sql.Add(message); }, [Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.CommandExecuted]));
        services.AddCanReporting().AddSource("sales", sp =>
        {
            PgDbContext db = sp.GetRequiredService<PgDbContext>();
            return db.Sales.AsNoTracking().Select(s => new PgSaleRow
            {
                Product = s.Product,
                Amount = s.Amount,
                SoldAt = s.SoldAt,
                CategoryName = db.Categories.Where(c => c.Id == s.CategoryId).Select(c => c.Name).FirstOrDefault(),
            });
        });
        _services = services.BuildServiceProvider();

        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        PgDbContext context = scope.ServiceProvider.GetRequiredService<PgDbContext>();
        await context.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        context.Categories.AddRange(new PgCategory { Id = 1, Name = "İçecek" }, new PgCategory { Id = 2, Name = "Şekerleme" });
        context.Sales.AddRange(
            new PgSale { CategoryId = 1, Product = "Çay", Amount = 5m, SoldAt = new DateTime(2025, 6, 15, 10, 0, 0, DateTimeKind.Utc) },
            new PgSale { CategoryId = 1, Product = "Kahve", Amount = 20m, SoldAt = new DateTime(2025, 7, 20, 10, 0, 0, DateTimeKind.Utc) },
            new PgSale { CategoryId = 2, Product = "Lokum", Amount = 30m, SoldAt = new DateTime(2025, 9, 5, 10, 0, 0, DateTimeKind.Utc) });
        await context.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is null)
            return;

        await using (AsyncServiceScope scope = _services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<PgDbContext>().Database.EnsureDeletedAsync(TestContext.Current.CancellationToken);
        await _services.DisposeAsync();
    }

    private async Task<List<string?>> Products(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null)
    {
        await using AsyncServiceScope scope = _services!.CreateAsyncScope();
        lock (_sql)
            _sql.Clear();
        ReportRows rows = await scope.ServiceProvider.GetRequiredService<IReportService>().ReadRowsAsync(definition, parameters, TestContext.Current.CancellationToken);
        int product = rows.Data.IndexOf("product");
        return rows.Data.Rows.Select(r => (string?)r[product]).Order(StringComparer.Ordinal).ToList();
    }

    [Fact]
    public async Task Filter_runs_over_projected_rows()
    {
        Assert.SkipUnless(Enabled, "CAN_TEST_POSTGRES verilmedi.");

        Assert.Equal(["Kahve", "Lokum"], await Products(new ReportDefinition { DataSource = "sales", FilterExpression = "[amount] > 10" }));
        AssertFilteredInDatabase();
    }

    [Fact]
    public async Task Relation_field_is_read_and_filtered()
    {
        Assert.SkipUnless(Enabled, "CAN_TEST_POSTGRES verilmedi.");

        Assert.Equal(["Kahve", "Çay"], await Products(new ReportDefinition { DataSource = "sales", FilterExpression = "[categoryName] = 'İçecek'" }));
    }

    [Theory]
    [InlineData("2025-06-01", "2025-08-31")]
    [InlineData("2025-06-01T00:00:00Z", "2025-08-31T00:00:00Z")]
    [InlineData("2025-06-01T00:00:01Z", "2025-08-31T23:59:59Z")]
    public async Task Date_range_parameters_filter_a_timestamptz_column(string from, string to)
    {
        Assert.SkipUnless(Enabled, "CAN_TEST_POSTGRES verilmedi.");
        var definition = new ReportDefinition
        {
            DataSource = "sales",
            Parameters =
            [
                new ReportParameter("baslangic", ReportDataType.Date) { AllowNull = true },
                new ReportParameter("bitis", ReportDataType.Date) { AllowNull = true },
            ],
            FilterExpression = "(IsNull(?baslangic) or [soldAt] >= ?baslangic) and (IsNull(?bitis) or [soldAt] <= ?bitis)",
        };

        List<string?> products = await Products(definition, new Dictionary<string, object?> { ["baslangic"] = from, ["bitis"] = to });

        Assert.Equal(["Kahve", "Çay"], products);
        AssertFilteredInDatabase();
    }

    [Theory]
    [InlineData("2025-06-01", "2025-08-31")]
    [InlineData("2025-06-01T00:00:00Z", "2025-08-31T23:59:59Z")]
    public async Task Pivot_with_a_date_range_is_grouped_in_the_database(string from, string to)
    {
        Assert.SkipUnless(Enabled, "CAN_TEST_POSTGRES verilmedi.");
        var definition = new ReportDefinition
        {
            DataSource = "sales",
            Parameters = [new ReportParameter("baslangic", ReportDataType.Date), new ReportParameter("bitis", ReportDataType.Date)],
            FilterExpression = "[soldAt] >= ?baslangic and [soldAt] <= ?bitis",
            Rows = { new ReportDimension("product") },
            Measures = { new ReportMeasure("amount", ReportAggregate.Sum) { Name = "total" } },
            ShowRowGrandTotal = false,
        };

        await using AsyncServiceScope scope = _services!.CreateAsyncScope();
        lock (_sql)
            _sql.Clear();
        ReportResult result = await scope.ServiceProvider.GetRequiredService<IReportService>()
            .RunAsync(definition, new Dictionary<string, object?> { ["baslangic"] = from, ["bitis"] = to }, TestContext.Current.CancellationToken);

        Assert.Equal(["Kahve", "Çay"], result.Rows.Select(r => r.Label).Order(StringComparer.Ordinal));
        Assert.Equal(25m, result.Rows.Select((_, r) => Convert.ToDecimal(result.Value(r, 0, 0), System.Globalization.CultureInfo.InvariantCulture)).Sum());
        Assert.True(result.Mode == "database", "Gruplama veritabanında yapılmalıydı: " + result.ModeReason?.Message);
        lock (_sql)
            Assert.Contains("GROUP BY", _sql[^1], StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Satırları getiren son sorgu süzgeçli olmalı: süzme belleğe düşmedi.</summary>
    private void AssertFilteredInDatabase()
    {
        lock (_sql)
        {
            string last = _sql.Last(s => s.Contains("SELECT", StringComparison.Ordinal));
            Assert.Contains("WHERE", last, StringComparison.Ordinal);
        }
    }
}
