// InheritanceTests.cs: rapor kalıtımı: değiştirilen özellikler, öğelerin ada göre birleşmesi, adlı listeler, sözlükler, zincir, döngü.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed class InheritanceTests
{
    public sealed class Row
    {
        public string Name { get; set; } = "";
    }

    private static readonly Row[] Rows = [new() { Name = "a" }, new() { Name = "b" }];

    private static ReportDocument Base() => new()
    {
        Name = "Temel",
        Title = "Temel rapor",
        DataSource = "rows",
        Page = new ReportPage { MarginTop = 25 },
        Parameters = [new ReportParameter("p1", ReportDataType.String) { Caption = "Bir" }],
        Styles = new(StringComparer.OrdinalIgnoreCase) { ["Baslik"] = new ReportStyle { Bold = true } },
        PageHeader = new ReportBand
        {
            Height = 12,
            Items = [new TextItem { Name = "Logo", Text = "LOGO", Width = 20 }, new TextItem { Name = "Unvan", Text = "Şirket", X = 30, Width = 50 }],
        },
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[name]}", Width = 40 }] },
    };

    private static ReportDocument Derived() => new()
    {
        Name = "Fatura",
        BaseReport = "Temel",
        Title = "Fatura",
        Parameters = [new ReportParameter("p1", ReportDataType.String) { Caption = "Bir (değişti)" }, new ReportParameter("p2", ReportDataType.Number) { AllowNull = true }],
        Styles = new(StringComparer.OrdinalIgnoreCase) { ["Tutar"] = new ReportStyle { Italic = true } },
        PageHeader = new ReportBand
        {
            Items = [new TextItem { Name = "Unvan", Text = "FATURA", X = 30, Width = 50 }, new TextItem { Name = "Tarih", Text = "{Today()}", X = 100, Width = 30 }],
        },
    };

    private static ReportDocument Resolve(ReportDocument document, params ReportDocument[] library) =>
        ReportDocumentInheritance.Resolve(document, name => library.FirstOrDefault(d => d.Name == name));

    [Fact]
    public void Derived_values_override_and_named_parts_merge()
    {
        ReportDocument merged = Resolve(Derived(), Base());

        Assert.Equal("Fatura", merged.Name);
        Assert.Null(merged.BaseReport);
        Assert.Equal("Fatura", merged.Title);
        Assert.Equal("rows", merged.DataSource); // temelden
        Assert.Equal(25, merged.Page.MarginTop);
        Assert.Equal(12, merged.PageHeader!.Height); // türeyen bantta yükseklik vermedi
        Assert.Equal(["Logo", "Unvan", "Tarih"], merged.PageHeader.Items.Select(i => i.Name));
        Assert.Equal("FATURA", ((TextItem)merged.PageHeader.Items[1]).Text);
        Assert.NotNull(merged.Detail);
        Assert.Equal(["p1", "p2"], merged.Parameters.Select(p => p.Name));
        Assert.Equal("Bir (değişti)", merged.Parameters[0].Caption);
        Assert.True(merged.Styles.ContainsKey("Baslik") && merged.Styles.ContainsKey("Tutar"));
        Assert.Equal("Şirket", ((TextItem)Base().PageHeader!.Items[1]).Text); // temel değişmez
    }

    [Fact]
    public void Chains_resolve_and_cycles_or_missing_bases_fail()
    {
        var leaf = new ReportDocument { Name = "Yaprak", BaseReport = "Fatura", Title = "Yaprak" };

        ReportDocument merged = Resolve(leaf, Base(), Derived());
        Assert.Equal("Yaprak", merged.Title);
        Assert.Equal(3, merged.PageHeader!.Items.Count);

        var loop = new ReportDocument { Name = "A", BaseReport = "B" };
        var other = new ReportDocument { Name = "B", BaseReport = "A" };
        Assert.Throws<ReportDefinitionException>(() => Resolve(loop, loop, other));
        Assert.Throws<ReportDefinitionException>(() => Resolve(new ReportDocument { BaseReport = "Yok" }));
    }

    [Fact]
    public async Task Rendering_uses_the_base_report()
    {
        var services = new ServiceCollection();
        services.AddCanReporting().AddSource("rows", _ => Rows.AsQueryable()).AddDocument(Base()).AddDocument(Derived());
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService documents = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();

        PrintedDocument printed = await documents.RenderAsync(documents.Find("Fatura")!, new Dictionary<string, object?> { ["p1"] = "x" }, cancellationToken: TestContext.Current.CancellationToken);

        List<string> texts = [.. printed.Pages[0].Elements.OfType<PrintedText>().Select(t => t.Lines[0])];
        Assert.Contains("LOGO", texts);
        Assert.Contains("FATURA", texts);
        Assert.Contains("a", texts);
        Assert.Equal("Fatura", printed.Title);
    }
}
