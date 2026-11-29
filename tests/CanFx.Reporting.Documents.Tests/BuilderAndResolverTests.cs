// BuilderAndResolverTests.cs: akıcı kod API'si (ReportDocumentBuilder), rapor adresi (ad?argüman) ve çözücü (AddDocumentResolver).
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed class BuilderAndResolverTests
{
    private sealed record Sale(string Country, string Product, decimal Amount);

    private static readonly Sale[] Sales = [new("TR", "Çay", 10m), new("TR", "Kahve", 20m), new("DE", "Bier", 7m)];

    private static ReportDocument Built(string title = "Satışlar") => ReportDocumentBuilder.Create("Satislar")
        .Title(title)
        .Source("sales")
        .ReportHeader(b => b.Text(title, 100, t => t with { FontSize = 14, Bold = true }))
        .Group("[country]", g => g
            .Header(b => b.Text("{[country]}", 40))
            .Footer(b => b.Text("Toplam", 40).Text("{Sum([amount])}", 30)))
        .Detail(b => b.Text("{[product]}", 40).Text("{[amount]}", 30))
        .Sort("[amount]", descending: true)
        .Build(ReportDataSet.From(Sales).Fields);

    [Fact]
    public void Builder_lays_out_items_and_renders()
    {
        ReportDocument document = Built();

        Assert.Equal(["Satislar", "sales"], new[] { document.Name, document.DataSource });
        Assert.Equal(42, document.Detail!.Items[1].X); // 40 + 2 boşluk
        List<string> texts = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales)).Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines)).ToList();
        Assert.Equal(["Satışlar", "DE", "Bier", "7", "Toplam", "7", "TR", "Kahve", "20", "Çay", "10", "Toplam", "30"], texts);
    }

    [Fact]
    public void Builder_validates_against_fields()
    {
        Assert.Throws<ReportDefinitionException>(() => ReportDocumentBuilder.Create("x").Detail(b => b.Text("{[yok]}")).Build(ReportDataSet.From(Sales).Fields));
    }

    [Fact]
    public void Address_parses_name_and_arguments()
    {
        ReportDocumentAddress address = ReportDocumentAddress.Parse("Fatura%20Detay?tip=k%C4%B1sa&no=5&bos");

        Assert.Equal("Fatura Detay", address.Name);
        Assert.Equal("kısa", address.Arguments["TIP"]);
        Assert.Equal("5", address.Arguments["no"]);
        Assert.Equal(string.Empty, address.Arguments["bos"]);
        Assert.Equal("Fatura", ReportDocumentAddress.Parse("Fatura").ToString());
    }

    [Fact]
    public async Task Resolver_builds_report_from_arguments_before_library()
    {
        var services = new ServiceCollection();
        services.AddCanReporting()
            .AddDocument(Built("Gömülü"))
            .AddDocumentResolver((address, _, _, _) =>
                Task.FromResult(address.Name == "Satislar" && address.Arguments.TryGetValue("baslik", out string? title) ? Built(title) : null));
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService documents = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();

        Assert.Equal("Özel", (await documents.FindAsync("Satislar?baslik=%C3%96zel", cancellationToken: TestContext.Current.CancellationToken))!.Title);
        Assert.Equal("Gömülü", (await documents.FindAsync("Satislar", cancellationToken: TestContext.Current.CancellationToken))!.Title);
        Assert.Null(await documents.FindAsync("Yok?baslik=x", cancellationToken: TestContext.Current.CancellationToken));
    }
}
