// ReportTemplateTests.cs: rapor şablonları: gömülü şablonlar, otomatik eşleme, uygulama (yuva → alan) ve depo.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ReportTemplateTests
{
    private sealed record Row(string CategoryName, string ProductName, decimal Quantity, decimal LineTotal);

    private static readonly ReportField[] Fields =
    [
        new("categoryName", ReportDataType.String) { Caption = "Kategori" },
        new("productName", ReportDataType.String) { Caption = "Ürün" },
        new("orderDate", ReportDataType.Date),
        new("quantity", ReportDataType.Number) { Caption = "Adet" },
        new("lineTotal", ReportDataType.Number) { Caption = "Tutar" },
    ];

    private static ReportTemplateLibrary BuiltIn()
    {
        var library = new ReportTemplateLibrary();
        library.AddEmbedded(typeof(ReportTemplateLibrary).Assembly);
        return library;
    }

    private static List<string> Lines(PrintedDocument document) =>
        document.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).SelectMany(t => t.Lines).ToList();

    [Fact]
    public void Built_in_templates_are_loaded_and_consistent()
    {
        ReportTemplateLibrary library = BuiltIn();

        string[] expected =
        [
            "Belge", "Bilanco", "Ekstre", "EpostaBildirim", "EpostaDuyuru", "EpostaFatura", "EpostaHosgeldin", "EpostaOdemeHatirlatma",
            "EpostaSifreSifirlama", "EpostaSiparisOnayi", "EpostaStokUyarisi", "Fatura", "Fis", "FiyatEtiketi", "GrupluListe", "KayitKarti",
            "KritikStok", "Liste", "Mektup", "Menu", "Rozet", "SatisAnalizi", "SayimListesi", "StokDurum", "StokHareket", "UrunKartlari",
            "Yaslandirma",
        ];
        Assert.Equal(expected, library.Templates.Select(t => t.Name).Order(StringComparer.Ordinal).ToArray());
        Assert.All(library.Templates, t => Assert.True(t.BuiltIn));
        // düzende kullanılan her yuva tanımlı (yükleme bunu zaten denetler); yuvaların hepsi düzende kullanılıyor
        Assert.All(library.Templates, t => Assert.Equal(
            t.Slots.Select(s => s.Name).Order(StringComparer.OrdinalIgnoreCase),
            ReportTemplateApplier.UsedSlots(t).Order(StringComparer.OrdinalIgnoreCase)));
    }

    /// <summary>Her gömülü şablon, yuvaları kendi adlı alanlara eşlenerek uygulanır, doğrulanır ve örnek veriyle basılır.</summary>
    [Fact]
    public void Every_built_in_template_applies_validates_and_renders()
    {
        foreach (ReportTemplate template in BuiltIn().Templates)
        {
            ReportField[] fields = template.Slots.Select(s => new ReportField(s.Name, Enum.Parse<ReportDataType>(s.Type ?? nameof(ReportDataType.String), true))).ToArray();
            var mapping = template.Slots.ToDictionary(s => s.Name, s => s.Name);

            ReportDocument document = ReportTemplateApplier.Apply(template, "test", fields, mapping, "Deneme", "Deneme başlığı");

            Assert.Empty(ReportDocumentJson.Validate(document, fields));
            object?[] Row(int i) => fields.Select(f => f.Type switch
            {
                ReportDataType.Number => (object?)(10m * (i + 1)),
                ReportDataType.Date => new DateTime(2026, 1, 1 + i),
                ReportDataType.Boolean => i % 2 == 0,
                _ => $"Deger {i + 1}",
            }).ToArray();
            PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(
                document,
                ReportDataSet.From(fields.Select(f => (f.Name, f.Type)), Enumerable.Range(0, 4).Select(Row)));

            Assert.True(printed.Pages.Count > 0, template.Name);
            Assert.True(Lines(printed).Count > 0, template.Name);
        }
    }

    [Fact]
    public void Suggest_maps_slots_by_name_hints_and_leaves_the_rest_unmapped()
    {
        ReportTemplate template = BuiltIn().Find("GrupluListe")!;

        ReportTemplateSuggestion suggestion = ReportTemplateApplier.Suggest(template, Fields);

        Assert.Equal("categoryName", suggestion.Mapping["grup"]);
        Assert.Equal("productName", suggestion.Mapping["aciklama"]);
        Assert.Equal("quantity", suggestion.Mapping["adet"]);
        Assert.Equal("lineTotal", suggestion.Mapping["tutar"]);
        Assert.Empty(suggestion.Unmapped);

        // Tarih alanı olmayan kaynakta "Liste"nin tarih yuvası eşlenemez
        ReportField[] withoutDate = Fields.Where(f => f.Type != ReportDataType.Date).ToArray();
        Assert.Equal(["tarih"], ReportTemplateApplier.Suggest(BuiltIn().Find("Liste")!, withoutDate).Unmapped);
    }

    [Fact]
    public void Apply_produces_a_report_bound_to_the_source_that_renders_the_data()
    {
        ReportTemplate template = BuiltIn().Find("GrupluListe")!;
        IReadOnlyDictionary<string, string> mapping = ReportTemplateApplier.Suggest(template, Fields).Mapping;

        ReportDocument document = ReportTemplateApplier.Apply(template, "sales-lines", Fields, mapping, "SatisOzeti", "Satış özeti");

        Assert.Equal("sales-lines", document.DataSource);
        Assert.Equal("SatisOzeti", document.Name);
        Assert.Equal("Satış özeti", document.Title);
        Assert.DoesNotContain("[$", ReportDocumentJson.Serialize(document), StringComparison.Ordinal);
        Assert.Empty(ReportDocumentJson.Validate(document, Fields));

        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(
            document,
            ReportDataSet.From(new[] { new Row("İçecek", "Çay", 3, 30), new Row("İçecek", "Kahve", 2, 50), new Row("Yiyecek", "Simit", 5, 25) }));

        List<string> lines = Lines(printed);
        Assert.Contains("Satış özeti", lines);          // [$$title]
        Assert.Contains("Kategori: İçecek", lines);      // [$grup.caption]: {[$grup]}
        Assert.Contains("Kategori: Yiyecek", lines);
        Assert.Contains("Ürün", lines);                  // sütun başlığı: eşlenen alanın başlığı
        Assert.Contains("Çay", lines);
        Assert.Contains("80,00", lines);                 // İçecek grup toplamı (tutar)
    }

    [Fact]
    public void Apply_reports_every_mapping_problem_together()
    {
        ReportTemplate template = BuiltIn().Find("GrupluListe")!;
        var mapping = new Dictionary<string, string>
        {
            ["grup"] = "yok",                // kaynakta olmayan alan
            ["aciklama"] = "quantity",       // String isteyen yuvaya Number alan
            ["bilinmeyen"] = "productName",  // şablonda olmayan yuva
        };                                   // adet ve tutar eşlenmemiş

        ReportDefinitionException error = Assert.Throws<ReportDefinitionException>(
            () => ReportTemplateApplier.Apply(template, "sales-lines", Fields, mapping, "X"));

        Assert.Equal(5, error.Errors.Count);
    }

    [Fact]
    public void Templates_with_undefined_slots_or_bad_names_are_rejected()
    {
        const string undefinedSlot = """{ "name": "T", "slots": [ { "name": "a" } ], "document": { "detail": { "height": 6, "items": [ { "type": "text", "text": "{[$b]}", "width": 10, "height": 6 } ] } } }""";
        const string badName = """{ "name": "T", "slots": [ { "name": "a b" } ], "document": { } }""";

        Assert.Contains("'b'", Assert.Throws<ReportDefinitionException>(() => ReportTemplateJson.Deserialize(undefinedSlot)).Message, StringComparison.Ordinal);
        Assert.Contains("'a b'", Assert.Throws<ReportDefinitionException>(() => ReportTemplateJson.Deserialize(badName)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Template_json_round_trips()
    {
        ReportTemplate original = BuiltIn().Find("Belge")!;

        ReportTemplate copy = ReportTemplateJson.Deserialize(ReportTemplateJson.Serialize(original));

        Assert.Equal(original.Slots.Select(s => s.Name), copy.Slots.Select(s => s.Name));
        Assert.Equal(original.Slots.Select(s => s.Type), copy.Slots.Select(s => s.Type));
        Assert.Equal(ReportDocumentJson.Serialize(original.Document), ReportDocumentJson.Serialize(copy.Document));
    }

    [Fact]
    public async Task User_templates_override_built_ins_and_belong_to_their_tenant()
    {
        IReportTemplateService service = new ReportTemplateService(BuiltIn(), new InMemoryReportTemplateStore());
        ReportTemplate mine = ReportTemplateJson.Deserialize(ReportTemplateJson.Serialize(BuiltIn().Find("Liste")!));
        mine.Title = "Benim listem";
        var tenantA = new ReportRenderContext("a", "u1");
        var tenantB = new ReportRenderContext("b", "u2");

        await service.SaveAsync(mine, tenantA, "u1", TimeProvider.System, TestContext.Current.CancellationToken);

        Assert.Equal("Benim listem", (await service.FindAsync("Liste", tenantA, TestContext.Current.CancellationToken))!.Title);
        Assert.Equal("Liste", (await service.FindAsync("Liste", tenantB, TestContext.Current.CancellationToken))!.Title);   // başka tenant gömülüyü görür
        Assert.False(await service.DeleteAsync("Liste", tenantB, TestContext.Current.CancellationToken));                   // başkasının şablonu silinmez
        Assert.True(await service.DeleteAsync("Liste", tenantA, TestContext.Current.CancellationToken));
        Assert.Equal("Liste", (await service.FindAsync("Liste", tenantA, TestContext.Current.CancellationToken))!.Title);   // gömülü geri gelir
        Assert.False(await service.DeleteAsync("Liste", tenantA, TestContext.Current.CancellationToken));                   // gömülü silinmez
    }
}
