// ReportDocumentLocalizationTests.cs: Aynı raporu başka dilde basmak: çeviriler, kültür, biçimler, denetim.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ReportDocumentLocalizationTests
{
    private static readonly Sale[] Sales =
    [
        new("İçecek", "Çay", 1234.5m, new DateTime(2024, 1, 15)),
        new("İçecek", "Kahve", 10m, new DateTime(2024, 2, 10)),
    ];

    private static ReportBand Band(double height, params ReportItem[] items) => new() { Height = height, Items = [.. items] };

    private static TextItem Text(string text, string? format = null) => new() { Width = 100, Height = 6, Text = text, Format = format };

    private static IEnumerable<string> Texts(PrintedDocument document) =>
        document.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines));

    private static ReportDocument Invoice() => new()
    {
        Title = "Satışlar",
        Culture = "tr-TR",
        Parameters = { new ReportParameter("min", ReportDataType.Number) { Caption = "En az tutar", AllowNull = true } },
        Filters = { ReportFilter.ForParameter("amount", FilterOperator.GreaterThanOrEqual, "min") },
        Detail = Band(6, Text("{[product]}: {[amount]}", "N2"), Text("{[orderDate]}", "d") with { X = 110, Width = 50 }),
        ReportFooter = Band(6, Text("Toplam: {Sum([amount])}", "N2")),
        PageFooter = Band(6, Text("Sayfa {PageNumber()} / {TotalPages()}")),
        Translations =
        {
            ["en"] = new Dictionary<string, string>
            {
                ["Satışlar"] = "Sales",
                ["En az tutar"] = "Minimum amount",
                ["Toplam: {Sum([amount])}"] = "Total: {Sum([amount])}",
                ["Sayfa {PageNumber()} / {TotalPages()}"] = "Page {PageNumber()} of {TotalPages()}",
            },
        },
    };

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("de-DE") });

    [Fact]
    public void Report_culture_is_used_by_default()
    {
        PrintedDocument printed = Engine().Render(Invoice(), ReportDataSet.From(Sales));

        Assert.Equal("tr-TR", printed.Culture);
        Assert.Equal("Satışlar", printed.Title);
        string[] texts = Texts(printed).ToArray();
        Assert.Contains("Çay: 1.234,50", texts);
        Assert.Contains("Toplam: 1.244,50", texts);
        Assert.Contains("15.01.2024", texts);
        Assert.Contains("Sayfa 1 / 1", texts);
    }

    [Fact]
    public void Same_report_prints_in_another_language_with_its_formats()
    {
        PrintedDocument printed = Engine().Render(Invoice(), ReportDataSet.From(Sales), culture: CultureInfo.GetCultureInfo("en-US"));

        Assert.Equal("en-US", printed.Culture);
        Assert.Equal("Sales", printed.Title);
        string[] texts = Texts(printed).ToArray();
        Assert.Contains("Çay: 1,234.50", texts); // veri çevrilmez, biçim değişir
        Assert.Contains("Total: 1,244.50", texts);
        Assert.Contains("1/15/2024", texts);
        Assert.Contains("Page 1 of 1", texts);
        Assert.Contains("<html lang=\"en-US\">", ReportDocumentExporter.ToHtml(printed), StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_translation_keeps_the_text_and_uses_the_culture_chain()
    {
        ReportDocument document = Invoice();
        document.Translations["en-GB"] = new Dictionary<string, string> { ["Satışlar"] = "Sales (UK)" };

        ReportDocument british = document.Localize(CultureInfo.GetCultureInfo("en-GB"));
        Assert.Equal("Sales (UK)", british.Title); // en-GB önce
        Assert.Equal("Minimum amount", british.Parameters[0].Caption); // sonra en
        Assert.Equal("{[product]}: {[amount]}", ((TextItem)british.Detail!.Items[0]).Text); // çevrilecek metin yok
        Assert.Equal("Satışlar", document.Title); // asıl rapor değişmez

        ReportDocument japanese = document.Localize(CultureInfo.GetCultureInfo("ja-JP"));
        Assert.Equal("Satışlar", japanese.Title);
    }

    [Fact]
    public void Translatable_texts_skip_pure_expressions()
    {
        Assert.Equal(
            ["Satışlar", "En az tutar", "Toplam: {Sum([amount])}", "Sayfa {PageNumber()} / {TotalPages()}"],
            Invoice().TranslatableTexts());
    }

    [Fact]
    public void Translations_are_validated()
    {
        ReportDocument document = Invoice();
        document.Culture = "xx-nope-123";
        document.Translations["en"]["Toplam: {Sum([amount])}"] = "Total: {Sum([amount)}";
        document.Translations["not a culture"] = new();

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.StartsWith("Culture: 'xx-nope-123'", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Translations[en] (ReportFooter):", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Translations[not a culture]: 'not a culture'", StringComparison.Ordinal));
    }

    [Fact]
    public void Translations_round_trip_in_the_report_file()
    {
        string json = ReportDocumentJson.Serialize(Invoice());
        ReportDocument read = ReportDocumentJson.Deserialize(json);

        Assert.Equal("tr-TR", read.Culture);
        Assert.Equal("Sales", read.Translate("Satışlar", CultureInfo.GetCultureInfo("EN-us")));
    }
}
