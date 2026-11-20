// ReportSourceAttributeTests.cs: [ReportSource] ve [ReportField]: kaynak adı, başlıklar, biçimler, gizli alanlar.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

[ReportSource("orders", Caption = "Siparişler")]
public sealed record OrderRow(
    [property: ReportField(Caption = "Müşteri")] string Customer,
    [property: ReportField(Caption = "Tutar", Format = "N2")] decimal Amount,
    DateTime OrderDate,
    [property: ReportField(Hidden = true)] Guid TenantId);

public sealed record UnmarkedRow(string Name);

public sealed class ReportSourceAttributeTests
{
    private static readonly OrderRow[] Rows = [new("Ayşe", 10m, new DateTime(2025, 1, 1), Guid.NewGuid()), new("Mehmet", 5m, new DateTime(2025, 2, 1), Guid.NewGuid())];

    [Fact]
    public void Marked_type_gives_source_name_caption_and_fields()
    {
        var services = new ServiceCollection();
        services.AddCanReporting().AddSource(_ => Rows.AsQueryable());
        using ServiceProvider provider = services.BuildServiceProvider();
        IReportDataSource source = Assert.Single(provider.GetServices<IReportDataSource>());

        Assert.Equal("orders", source.Name);
        Assert.Equal("Siparişler", source.Caption);
        Assert.Equal(["customer", "amount", "orderDate"], source.Fields.Select(f => f.Name)); // gizli alan yok
        ReportField amount = source.Fields[1];
        Assert.Equal(("Tutar", "N2", ReportDataType.Number), (amount.Caption, amount.Format, amount.Type));
    }

    [Fact]
    public void Code_settings_override_the_marks()
    {
        var services = new ServiceCollection();
        services.AddCanReporting().AddSource(_ => Rows.AsQueryable(), o =>
        {
            o.Caption = "Satışlar";
            o.Field("customer", "Alıcı");
            o.Hide("orderDate");
        });
        using ServiceProvider provider = services.BuildServiceProvider();
        IReportDataSource source = Assert.Single(provider.GetServices<IReportDataSource>());

        Assert.Equal("Satışlar", source.Caption);
        Assert.Equal(["customer", "amount"], source.Fields.Select(f => f.Name));
        Assert.Equal("Alıcı", source.Fields[0].Caption);
    }

    [Fact]
    public void Data_set_from_objects_uses_the_marks_too()
    {
        ReportDataSet data = ReportDataSet.From(Rows);

        Assert.Equal(["customer", "amount", "orderDate"], data.Fields.Select(f => f.Name));
        Assert.Equal("Müşteri", data.Fields[0].Caption);
        Assert.Equal(3, data.Rows[0].Length);
    }

    [Fact]
    public void Unmarked_type_needs_a_name()
    {
        var builder = new ServiceCollection().AddCanReporting();
        var error = Assert.Throws<InvalidOperationException>(() => builder.AddSource(_ => new[] { new UnmarkedRow("x") }.AsQueryable()));
        Assert.Contains("UnmarkedRow", error.Message, StringComparison.Ordinal);
    }
}
