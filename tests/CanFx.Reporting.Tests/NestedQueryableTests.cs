// NestedQueryableTests.cs: EF Core kaynağında iç içe koleksiyon (detay raporunun DataMember'ı) tek sorguda izdüşümle okunur.
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

public sealed class OrderEntity
{
    public int Id { get; set; }

    public string Customer { get; set; } = "";

    public List<OrderLineEntity> Lines { get; set; } = [];
}

public sealed class OrderLineEntity
{
    public int Id { get; set; }

    public int OrderEntityId { get; set; }

    public string Product { get; set; } = "";

    public int Quantity { get; set; }
}

public sealed class OrdersDbContext(DbContextOptions<OrdersDbContext> options) : DbContext(options)
{
    public DbSet<OrderEntity> Orders => Set<OrderEntity>();
}

public sealed class NestedQueryableTests : IAsyncLifetime
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        await _connection.OpenAsync(TestContext.Current.CancellationToken);
        var services = new ServiceCollection();
        services.AddDbContext<OrdersDbContext>(o => o.UseSqlite(_connection));
        services.AddCanReporting().AddSource("orders", sp => sp.GetRequiredService<OrdersDbContext>().Orders.AsNoTracking(), o => o.Hide("id"));
        _services = services.BuildServiceProvider();

        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        OrdersDbContext db = scope.ServiceProvider.GetRequiredService<OrdersDbContext>();
        await db.Database.EnsureCreatedAsync(TestContext.Current.CancellationToken);
        db.Orders.Add(new OrderEntity { Customer = "Ayşe", Lines = [new() { Product = "Çay", Quantity = 2 }, new() { Product = "Kahve", Quantity = 1 }] });
        db.Orders.Add(new OrderEntity { Customer = "Mehmet" });
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        await _connection.DisposeAsync();
    }

    [Fact]
    public async Task Nested_collection_is_read_without_include()
    {
        await using AsyncServiceScope scope = _services.CreateAsyncScope();
        IReportService reports = scope.ServiceProvider.GetRequiredService<IReportService>();

        ReportField lines = reports.Find("orders")!.Fields.Single(f => f.Name == "lines");
        Assert.Contains(lines.Items!, f => f.Name == "product");

        ReportRows rows = await reports.ReadRowsAsync(new ReportDefinition { DataSource = "orders" }, null, TestContext.Current.CancellationToken);
        int customer = rows.Data.IndexOf("customer"), nested = rows.Data.IndexOf("lines");
        object?[] ayse = rows.Data.Rows.Single(r => (string?)r[customer] == "Ayşe");
        ReportDataSet detail = Assert.IsType<ReportDataSet>(ayse[nested]);
        Assert.Equal(["Çay", "Kahve"], detail.Rows.Select(r => (string?)r[detail.IndexOf("product")]).Order());
        object?[] mehmet = rows.Data.Rows.Single(r => (string?)r[customer] == "Mehmet");
        Assert.Empty(Assert.IsType<ReportDataSet>(mehmet[nested]).Rows);
    }
}
