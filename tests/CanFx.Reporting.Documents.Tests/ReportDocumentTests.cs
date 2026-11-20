using System.Globalization;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed record Sale(string Category, string Product, decimal Amount, DateTime OrderDate);

/// <summary>Belge motoru: gruplar, toplamlar, büyüyen metin, sayfalama, sayfa bilgisi ve toplamları, çıktılar.</summary>
public sealed class ReportDocumentTests
{
    /// <summary>Kategori toplamları: Çeşni 40, İçecek 206, Şekerleme 165; genel 411 (8 satır).</summary>
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 50m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 36m, new DateTime(2024, 2, 10)),
        new("İçecek", "Çay", 100m, new DateTime(2024, 4, 5)),
        new("Şekerleme", "Çikolata", 60m, new DateTime(2024, 7, 20)),
        new("Şekerleme", "Çikolata", 45m, new DateTime(2025, 1, 3)),
        new("İçecek", "Kahve", 20m, new DateTime(2025, 3, 12)),
        new("Çeşni", "Tuz", 40m, new DateTime(2025, 5, 30)),
        new("Şekerleme", "Lokum", 60m, new DateTime(2025, 6, 1)),
    ];

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static ReportBand Band(double height, params ReportItem[] items) => new() { Height = height, Items = [.. items] };

    private static TextItem Text(double x, double y, double width, double height, string text) => new() { X = x, Y = y, Width = width, Height = height, Text = text };

    private static IEnumerable<string> Texts(PrintedPage page) => page.Elements.OfType<PrintedText>().Select(t => string.Join(" ", t.Lines));

    private static ReportDocument SalesByCategory() => new()
    {
        Title = "Satışlar",
        ReportHeader = Band(12, Text(0, 0, 100, 8, "Satış raporu") with { Bold = true, FontSize = 14 }),
        PageHeader = Band(8, Text(0, 0, 60, 6, "Ürün"), Text(60, 0, 40, 6, "Tutar")),
        Groups =
        {
            new ReportGroup("[category]")
            {
                Header = Band(8, Text(0, 0, 100, 6, "Kategori: {[category]}")),
                Footer = Band(8, Text(0, 0, 100, 6, "Toplam: {Sum([amount])}")),
            },
        },
        Detail = Band(6, Text(5, 0, 55, 5, "{[product]}"), Text(60, 0, 40, 5, "{[amount]}") with { Align = TextAlign.Right }),
        ReportFooter = Band(8, Text(0, 0, 100, 6, "Genel toplam: {Sum([amount])} ({Count()} satır)")),
        PageFooter = Band(8, Text(0, 0, 100, 6, "Sayfa {PageNumber()} / {TotalPages()}")),
    };

    [Fact]
    public void Groups_and_totals_are_printed_in_order()
    {
        PrintedDocument document = Engine().Render(SalesByCategory(), ReportDataSet.From(Sales));

        PrintedPage page = Assert.Single(document.Pages);
        string[] texts = Texts(page).ToArray();
        Assert.Equal("Ürün", texts[0]); // sayfa başlığı en üstte
        Assert.Equal("Satış raporu", texts[2]);
        Assert.Equal(["Kategori: Çeşni", "Kategori: İçecek", "Kategori: Şekerleme"], texts.Where(t => t.StartsWith("Kategori", StringComparison.Ordinal)));
        Assert.Equal(["Toplam: 40", "Toplam: 206", "Toplam: 165"], texts.Where(t => t.StartsWith("Toplam", StringComparison.Ordinal)));
        Assert.Contains("Genel toplam: 411 (8 satır)", texts);
        Assert.Equal("Sayfa 1 / 1", texts[^1]);
        Assert.Equal(8, document.RowCount);

        // Bantlar alt alta: başlıklar ve satırlar sırayla aşağı iner.
        double[] tops = page.Elements.OfType<PrintedText>().Where(t => t.Lines[0].StartsWith("Kategori", StringComparison.Ordinal)).Select(t => t.Y).ToArray();
        Assert.True(tops[0] < tops[1] && tops[1] < tops[2]);
    }

    [Fact]
    public void Long_reports_are_paginated_with_repeated_group_headers_and_page_totals()
    {
        var rows = Enumerable.Range(0, 120).Select(i => new Sale(i < 60 ? "A" : "B", $"Ürün {i}", 1m, new DateTime(2025, 1, 1))).ToArray();
        ReportDocument document = SalesByCategory();
        document.Groups[0] = document.Groups[0] with { Header = Band(8, Text(0, 0, 100, 6, "Grup: {[category]}")) };
        document.PageFooter = Band(8, Text(0, 0, 100, 6, "Sayfa {PageNumber()} / {TotalPages()} · sayfa toplamı {Sum([amount])}"));

        PrintedDocument printed = Engine().Render(document, ReportDataSet.From(rows));

        int total = printed.Pages.Count;
        Assert.True(total >= 3, $"{total} sayfa");
        for (int i = 0; i < total; i++)
            Assert.StartsWith($"Sayfa {i + 1} / {total}", Texts(printed.Pages[i]).Last(), StringComparison.Ordinal);

        // Grup başlığı yeni sayfada tekrar basılır.
        Assert.Contains("Grup: A", Texts(printed.Pages[1]));

        // Sayfa toplamları satır sayısına eşit.
        // (Satırsız sayfada, ör. yalnızca altlıklar, toplam boştur.)
        decimal sum = printed.Pages.Sum(p => decimal.TryParse(Texts(p).Last().Split(' ')[^1], NumberStyles.Number, CultureInfo.GetCultureInfo("tr-TR"), out decimal value) ? value : 0);
        Assert.Equal(120m, sum);

        // Hiçbir öğe alt kenar boşluğunun altına taşmaz.
        double bottom = printed.PageHeight - TextLayout.Millimeters(15);
        Assert.All(printed.Pages.SelectMany(p => p.Elements), e => Assert.True(e.Y + e.Height <= bottom + 0.5, $"{e.Y + e.Height} > {bottom}"));
    }

    [Fact]
    public void Growing_text_pushes_items_below_and_band_grows()
    {
        var document = new ReportDocument
        {
            Detail = Band(10,
                Text(0, 0, 30, 5, "{[product]} için uzun bir açıklama metni, birkaç satıra kaydırılmalı"),
                Text(0, 5, 30, 5, "alt satır")),
        };

        PrintedDocument printed = Engine().Render(document, ReportDataSet.From(Sales.Take(2)));

        PrintedText[] texts = printed.Pages[0].Elements.OfType<PrintedText>().ToArray();
        Assert.True(texts[0].Lines.Count > 1);
        Assert.True(texts[1].Y >= texts[0].Y + texts[0].Height - 0.01, "alttaki öğe itilmeli");
        Assert.True(texts[2].Y >= texts[1].Y + texts[1].Height - 0.01, "ikinci satır büyümüş bandın altında başlamalı");
    }

    [Fact]
    public void Visibility_parameters_and_no_data_band()
    {
        var document = new ReportDocument
        {
            Parameters = { new ReportParameter("min", ReportDataType.Number) { DefaultValue = 0 } },
            FilterExpression = "[amount] >= ?min",
            Detail = Band(6, Text(0, 0, 60, 5, "{[product]}")) with { Visible = "[amount] > 50" },
            NoData = Band(8, Text(0, 0, 60, 6, "Kayıt yok")),
        };

        PrintedDocument visible = Engine().Render(document, ReportDataSet.From(Sales));
        Assert.Equal(["Çay", "Çikolata", "Lokum"], Texts(visible.Pages[0]).Order(StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: false)));

        PrintedDocument empty = Engine().Render(document, ReportDataSet.From(Sales), new Dictionary<string, object?> { ["min"] = 1000 });
        Assert.Equal(["Kayıt yok"], Texts(Assert.Single(empty.Pages)));
        Assert.Equal(1000m, empty.Parameters!["min"]);
    }

    [Fact]
    public void Validation_reports_every_problem()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("PageNumber()") },
            Detail = Band(6, Text(0, 0, 60, 5, "{[nope]}"), Text(0, 0, 60, 5, "x") with { Style = "yok" }, Text(0, 0, 60, 5, "{Sum([amount])")),
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.StartsWith("Groups[0].Expression", StringComparison.Ordinal) && e.Contains("fonksiyonu yok", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'nope' alanı yok", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'yok' biçimi yok", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("kapanmamış", StringComparison.Ordinal));
        Assert.Equal(4, errors.Count);
    }

    [Fact]
    public void Json_round_trip_keeps_items_and_rejects_newer_files()
    {
        string json = ReportDocumentJson.Serialize(SalesByCategory());
        Assert.Contains("\"type\": \"text\"", json, StringComparison.Ordinal);

        ReportDocument copy = ReportDocumentJson.Deserialize(json);
        Assert.Equal("[category]", copy.Groups[0].Expression);
        Assert.IsType<TextItem>(copy.Detail!.Items[1]);
        Assert.Equal(TextAlign.Right, ((TextItem)copy.Detail.Items[1]).Align);

        Assert.Throws<ReportDefinitionException>(() => ReportDocumentJson.Deserialize("""{"schemaVersion": 99}"""));
    }

    [Fact]
    public void Html_and_pdf_are_written()
    {
        PrintedDocument printed = Engine().Render(SalesByCategory(), ReportDataSet.From(Sales));

        string html = ReportDocumentExporter.ToHtml(printed);
        Assert.Contains("class=\"cfx-page\"", html, StringComparison.Ordinal);
        Assert.Contains("Kategori: Şekerleme", html, StringComparison.Ordinal);
        Assert.Contains("<title>Satışlar</title>", html, StringComparison.Ordinal);

        byte[] pdf = ReportDocumentExporter.ToPdf(printed, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        string text = System.Text.Encoding.Latin1.GetString(pdf);
        Assert.StartsWith("%PDF-1.7", text, StringComparison.Ordinal);
        Assert.Contains("/Count 1", text, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Service_reads_rows_through_the_reporting_service()
    {
        ReportDocument document = SalesByCategory();
        document.Name = "Satislar";
        document.DataSource = "sales";
        document.Parameters.Add(new ReportParameter("from", ReportDataType.Date) { DefaultValue = "2025-01-01" });
        document.FilterExpression = "[orderDate] >= ?from";

        var services = new ServiceCollection();
        services.AddCanReporting(o => o.Culture = CultureInfo.GetCultureInfo("tr-TR"))
            .AddSource("sales", _ => Sales.AsQueryable())
            .AddDocument(document);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService reports = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();

        ReportDocument found = Assert.Single(reports.Documents);
        Assert.Same(document, reports.Find("satislar"));
        PrintedDocument printed = await reports.RenderAsync(found, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(4, printed.RowCount); // 2025 satırları
        Assert.Contains("Genel toplam: 165 (4 satır)", Texts(printed.Pages[0]));
        Assert.Equal(new DateTime(2025, 1, 1), printed.Parameters!["from"]);
    }
}
