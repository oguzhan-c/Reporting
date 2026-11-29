// ExcelSourceTests.cs: Excel kaynağı: belgeden üretilen .xlsx geri okunur (başlıklar alan, tipler hücrelerden).
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ExcelSourceTests
{
    private sealed record Row(string Product, decimal Price, DateTime Day);

    private static byte[] Workbook()
    {
        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(new ReportDocument
        {
            PageHeader = new ReportBand
            {
                Height = 6,
                Items = [new TextItem { Text = "Ürün Adı", Width = 40 }, new TextItem { Text = "Birim Fiyat", X = 40, Width = 30 }, new TextItem { Text = "Tarih", X = 70, Width = 30 }],
            },
            Detail = new ReportBand
            {
                Height = 6,
                Items =
                [
                    new TextItem { Text = "{[product]}", Width = 40 },
                    new TextItem { Text = "{[price]}", X = 40, Width = 30, Format = "N2" },
                    new TextItem { Text = "{[day]}", X = 70, Width = 30, Format = "dd.MM.yyyy", XlsxFormat = "dd.mm.yyyy" },
                ],
            },
        }, ReportDataSet.From(new[] { new Row("Çay", 12.5m, new DateTime(2025, 3, 4)), new Row("Kahve", 40m, new DateTime(2025, 3, 5)) }));
        return ReportDocumentExporter.Export(printed, ReportDocumentFormat.Xlsx);
    }

    [Fact]
    public async Task Excel_file_rows_are_read_with_types()
    {
        byte[] file = Workbook();
        var source = new ExcelReportSource("excel", () => new MemoryStream(file));

        Assert.Equal(["ürünAdı", "birimFiyat", "tarih"], source.Fields.Select(f => f.Name));
        Assert.Equal([ReportDataType.String, ReportDataType.Number, ReportDataType.Date], source.Fields.Select(f => f.Type));
        Assert.Equal("Birim Fiyat", source.Fields[1].Caption);

        var services = new ServiceCollection();
        services.AddCanReporting().AddSource(source);
        await using ServiceProvider provider = services.BuildServiceProvider();
        ReportRows rows = await provider.GetRequiredService<IReportService>().ReadRowsAsync(new ReportDefinition { DataSource = "excel" }, null, TestContext.Current.CancellationToken);

        Assert.Equal(2, rows.Data.Rows.Count);
        Assert.Equal("Kahve", rows.Data.Rows[1][0]);
        Assert.Equal(40m, rows.Data.Rows[1][1]);
        Assert.Equal(new DateTime(2025, 3, 4), rows.Data.Rows[0][2]);
    }
}
