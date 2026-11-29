// DataSourceTests.cs: kanca kaynağı (parametreyle), nesne kaynağı (iç içe koleksiyon), JSON (iç içe yol, dizi), SQL (ADO.NET, @parametre), türetilmiş sorgu.
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

public sealed class DataSourceTests
{
    private static async Task<ReportRows> ReadAsync(Action<CanReportingBuilder> configure, ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null)
    {
        var services = new ServiceCollection();
        configure(services.AddCanReporting());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IReportService>().ReadRowsAsync(definition, parameters);
    }

    private static object?[] Column(ReportRows rows, string field) => rows.Data.Rows.Select(r => r[rows.Data.IndexOf(field)]).ToArray();

    [Fact]
    public async Task Rows_hook_receives_parameters_each_run()
    {
        var seen = new List<object?>();
        ReportRows rows = await ReadAsync(
            b => b.AddRowsSource("kur", [new ReportField("doviz", ReportDataType.String), new ReportField("alis", ReportDataType.Number)], (context, _) =>
            {
                seen.Add(context.Parameters["en"]);
                decimal floor = Convert.ToDecimal(context.Parameters["en"], System.Globalization.CultureInfo.InvariantCulture);
                IEnumerable<object?[]> all = [["USD", 34.1m], ["EUR", 37.2m], ["GBP", 43.5m]];
                return Task.FromResult(all.Where(r => (decimal)r[1]! >= floor));
            }),
            new ReportDefinition { DataSource = "kur", Parameters = { new ReportParameter("en", ReportDataType.Number) { DefaultValue = "35" } } });

        Assert.Equal(["EUR", "GBP"], Column(rows, "doviz"));
        Assert.Equal(35m, Convert.ToDecimal(Assert.Single(seen), System.Globalization.CultureInfo.InvariantCulture));
    }

    private sealed record Line(string Product, decimal Amount);

    private sealed record Order(int Id, string Customer, List<Line> Lines);

    [Fact]
    public void Objects_with_collections_become_nested_fields()
    {
        ReportDataSet data = ReportDataSet.From(new[] { new Order(1, "Ada", [new("Kalem", 10), new("Defter", 25)]) });

        ReportField lines = data.Fields[data.IndexOf("lines")];
        Assert.Equal(["product", "amount"], lines.Items!.Select(f => f.Name));
        ReportDataSet nested = Assert.IsType<ReportDataSet>(data.Rows[0][data.IndexOf("lines")]);
        Assert.Equal(2, nested.Rows.Count);
        Assert.Equal("Defter", nested.Rows[1][0]);
    }

    private const string Json = """
        { "data": { "items": [
          { "id": 1, "customer": { "name": "Ada", "address": { "city": "İzmir" } }, "total": "12.50", "paid": true, "date": "2026-03-01", "lines": [ { "sku": "A", "qty": 2 } ] },
          { "id": 2, "customer": { "name": "Can" }, "total": 7, "paid": false, "date": null }
        ] } }
        """;

    private static readonly ReportJsonField[] JsonFields =
    [
        new("id", ReportDataType.Number),
        new("customer", ReportDataType.String, "customer.name"),
        new("city", ReportDataType.String, "customer.address.city"),
        new("total", ReportDataType.Number),
        new("paid", ReportDataType.Boolean),
        new("date", ReportDataType.Date),
        new("lines", ReportDataType.String) { Items = [new("sku", ReportDataType.String), new("qty", ReportDataType.Number)] },
    ];

    [Fact]
    public async Task Json_source_reads_nested_paths_and_arrays()
    {
        ReportRows rows = await ReadAsync(b => b.AddJsonText("siparis", JsonFields, Json, "data.items"), new ReportDefinition { DataSource = "siparis" });

        Assert.Equal(["Ada", "Can"], Column(rows, "customer"));
        Assert.Equal(["İzmir", null], Column(rows, "city"));
        Assert.Equal([12.50m, 7m], Column(rows, "total"));
        Assert.Equal([true, false], Column(rows, "paid"));
        Assert.Equal(new DateTime(2026, 3, 1), Column(rows, "date")[0]);
        ReportDataSet lines = Assert.IsType<ReportDataSet>(Column(rows, "lines")[0]);
        Assert.Equal("A", lines.Rows[0][0]);
        Assert.Empty(Assert.IsType<ReportDataSet>(Column(rows, "lines")[1]).Rows);
    }

    [Fact]
    public async Task Json_source_applies_report_filters()
    {
        var definition = new ReportDefinition { DataSource = "siparis", Filters = { new ReportFilter("paid", FilterOperator.Equal, [true]) } };

        ReportRows rows = await ReadAsync(b => b.AddJsonText("siparis", JsonFields, Json, "data.items"), definition);

        Assert.Equal(["Ada"], Column(rows, "customer"));
    }

    [Fact]
    public async Task Sql_source_binds_parameters()
    {
        const string connection = "Data Source=raporsql;Mode=Memory;Cache=Shared";
        await using var keep = new SqliteConnection(connection);
        await keep.OpenAsync(TestContext.Current.CancellationToken);
        await using (SqliteCommand create = keep.CreateCommand())
        {
            create.CommandText = "CREATE TABLE bakiye (hesap TEXT, tutar REAL); INSERT INTO bakiye VALUES ('100', 5), ('120', 15), ('320', 25);";
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        ReportRows rows = await ReadAsync(
            b => b.AddSqlSource("bakiye", [new ReportField("hesap", ReportDataType.String), new ReportField("tutar", ReportDataType.Number)],
                _ => new SqliteConnection(connection), "SELECT hesap, tutar FROM bakiye WHERE tutar >= @alt ORDER BY hesap"),
            new ReportDefinition { DataSource = "bakiye", Parameters = { new ReportParameter("alt", ReportDataType.Number) } },
            new Dictionary<string, object?> { ["alt"] = 10 });

        Assert.Equal(["120", "320"], Column(rows, "hesap"));
    }

    [Fact]
    public async Task Sql_source_uses_a_named_connection()
    {
        const string connection = "Data Source=raporadli;Mode=Memory;Cache=Shared";
        await using var keep = new SqliteConnection(connection);
        await keep.OpenAsync(TestContext.Current.CancellationToken);
        await using (SqliteCommand create = keep.CreateCommand())
        {
            create.CommandText = "CREATE TABLE hesap (ad TEXT); INSERT INTO hesap VALUES ('kasa'), ('banka');";
            await create.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        ReportRows rows = await ReadAsync(
            b => b.AddConnectionStrings(name => name == "Muhasebe" ? connection : null)
                .AddSqlSource("hesap", [new ReportField("ad", ReportDataType.String)], SqliteFactory.Instance, "Muhasebe", "SELECT ad FROM hesap ORDER BY ad"),
            new ReportDefinition { DataSource = "hesap" });

        Assert.Equal(["banka", "kasa"], Column(rows, "ad"));
        await Assert.ThrowsAsync<ReportDefinitionException>(() => ReadAsync(
            b => b.AddSqlSource("yok", [new ReportField("ad", ReportDataType.String)], SqliteFactory.Instance, "Tanimsiz", "SELECT 1"),
            new ReportDefinition { DataSource = "yok" }));
    }

    [Fact]
    public async Task Derived_source_adds_filters_and_calculated_fields()
    {
        ReportRows rows = await ReadAsync(
            b => b
                .AddDerivedSource("odenen", "siparis", filters: [new ReportFilter("paid", FilterOperator.Equal, [true])], calculated: [new ReportCalculatedField("kdvli", "[total] * 1.2")])
                .AddJsonText("siparis", JsonFields, Json, "data.items"),
            new ReportDefinition { DataSource = "odenen" });

        Assert.Equal(["Ada"], Column(rows, "customer"));
        Assert.Equal(15m, Convert.ToDecimal(Column(rows, "kdvli")[0], System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Derived_source_reports_typed_fields()
    {
        var services = new ServiceCollection();
        services.AddCanReporting()
            .AddJsonText("siparis", JsonFields, Json, "data.items")
            .AddDerivedSource("odenen", "siparis", calculated: [new ReportCalculatedField("kdvli", "[total] * 1.2")]);
        using ServiceProvider provider = services.BuildServiceProvider();

        IReportDataSource derived = provider.GetServices<IReportDataSource>().Single(s => s.Name == "odenen");

        Assert.Equal(ReportDataType.Number, derived.Fields.Single(f => f.Name == "kdvli").Type);
        Assert.Contains(derived.Fields, f => f.Name == "city");
    }
}
