// Wizard/ReportWizardTemplates.cs: Sihirbaz şablonları: hazır rapor düzenleri ve yapılandırmaları.
// Rider eklentisi şablon listesini gösterir; kullanıcı seçer ve sihirbaz otomatik doldurulur.
namespace CanFx.Reporting;

/// <summary>
/// Sihirbaz şablonu: hazır rapor düzeni. Rider eklentisinde şablon galerisinde gösterilir;
/// kullanıcı bir şablon seçtiğinde sihirbaz adımları otomatik doldurulur.
/// </summary>
public sealed class ReportWizardTemplate
{
    /// <summary>Şablonun tekil adı (programatik erişim).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Kullanıcıya gösterilen başlık.</summary>
    public string? Title { get; set; }

    /// <summary>Açıklama.</summary>
    public string? Description { get; set; }

    /// <summary>Kategori (ör. "Satış", "Finans", "İK").</summary>
    public string? Category { get; set; }

    /// <summary>Rapor türü.</summary>
    public ReportWizardType Type { get; set; } = ReportWizardType.Table;

    /// <summary>Varsayılan düzen türü.</summary>
    public WizardLayoutType Layout { get; set; } = WizardLayoutType.Tabular;

    /// <summary>Renk teması.</summary>
    public WizardColorTheme Theme { get; set; } = WizardColorTheme.Default;

    /// <summary>Şablonun veri yuvaları: kullanıcı alanları bu yuvalara sürükler.</summary>
    public List<ReportWizardTemplateSlot> Slots { get; set; } = [];

    /// <summary>Kitaplıkla gelen yerleşik şablon (silinemez).</summary>
    public bool BuiltIn { get; set; }

    /// <summary>Önizleme görüntüsünün dosya yolu veya base64 verisi.</summary>
    public string? PreviewImage { get; set; }
}

/// <summary>Şablonun bir veri yuvası: kullanıcı alanları bu yuvalara eşler.</summary>
public sealed class ReportWizardTemplateSlot
{
    /// <summary>Yuvanın adı (programatik).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Kullanıcıya gösterilen başlık.</summary>
    public string? Caption { get; set; }

    /// <summary>Açıklama (araç ipucu).</summary>
    public string? Description { get; set; }

    /// <summary>Yuvaya yalnızca bu türde alan eşlenir; boşsa her tür.</summary>
    public ReportDataType? Type { get; set; }

    /// <summary>Yuvanın rolü (satır, sütun, değer, detay).</summary>
    public WizardFieldRole Role { get; set; } = WizardFieldRole.Detail;

    /// <summary>Zorunlu mu (boş bırakılamaz).</summary>
    public bool Required { get; set; }

    /// <summary>Otomatik eşleme ipuçları: alan adı veya başlığı bu değerlerden biriyle eşleşirse otomatik seçilir.</summary>
    public List<string> Hints { get; set; } = [];
}

/// <summary>Kayıtlı şablon kitaplığı.</summary>
public sealed class ReportWizardTemplateLibrary
{
    private readonly List<ReportWizardTemplate> _templates = [];

    /// <summary>Tüm şablonlar.</summary>
    public IReadOnlyList<ReportWizardTemplate> Templates => _templates;

    /// <summary>Şablon ekler.</summary>
    public void Add(ReportWizardTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (string.IsNullOrWhiteSpace(template.Name))
            throw new ArgumentException(ReportText.Get("Şablonun adı (Name) boş."), nameof(template));
        _templates.Add(template);
    }

    /// <summary>Yerleşik şablonları yükler.</summary>
    public void AddBuiltIn()
    {
        // Düz tablo şablonu
        Add(new ReportWizardTemplate
        {
            Name = "table-basic",
            Title = "Düz Tablo",
            Description = "Basit düz tablo raporu: seçilen alanlar sütun olarak listelenir.",
            Category = "Temel",
            Type = ReportWizardType.Table,
            Layout = WizardLayoutType.Tabular,
            BuiltIn = true,
            Slots =
            [
                new() { Name = "group", Caption = "Gruplama Alanı", Role = WizardFieldRole.Row },
                new() { Name = "detail1", Caption = "Detay Alan 1", Role = WizardFieldRole.Detail, Required = true },
                new() { Name = "detail2", Caption = "Detay Alan 2", Role = WizardFieldRole.Detail },
                new() { Name = "value", Caption = "Toplam Alanı", Role = WizardFieldRole.Value, Type = ReportDataType.Number },
            ],
        });

        // Çapraz tablo (pivot) şablonu
        Add(new ReportWizardTemplate
        {
            Name = "crosstab-basic",
            Title = "Çapraz Tablo",
            Description = "Satır ve sütun boyutlarıyla özetlenmiş çapraz tablo raporu.",
            Category = "Temel",
            Type = ReportWizardType.CrossTab,
            Layout = WizardLayoutType.CrossTab,
            BuiltIn = true,
            Slots =
            [
                new() { Name = "row", Caption = "Satır Boyutu", Role = WizardFieldRole.Row, Required = true },
                new() { Name = "column", Caption = "Sütun Boyutu", Role = WizardFieldRole.Column },
                new() { Name = "value", Caption = "Değer", Role = WizardFieldRole.Value, Type = ReportDataType.Number, Required = true },
            ],
        });

        // Grafik şablonu
        Add(new ReportWizardTemplate
        {
            Name = "chart-bar",
            Title = "Çubuk Grafik",
            Description = "Kategorilere göre çubuk grafik raporu.",
            Category = "Grafik",
            Type = ReportWizardType.Chart,
            BuiltIn = true,
            Slots =
            [
                new() { Name = "category", Caption = "Kategori", Role = WizardFieldRole.Row, Required = true },
                new() { Name = "value", Caption = "Değer", Role = WizardFieldRole.Value, Type = ReportDataType.Number, Required = true },
            ],
        });

        // Etiket şablonu
        Add(new ReportWizardTemplate
        {
            Name = "label-address",
            Title = "Adres Etiketi",
            Description = "3 sütunlu posta etiketi (70×36 mm).",
            Category = "Etiket",
            Type = ReportWizardType.Label,
            BuiltIn = true,
            Slots =
            [
                new() { Name = "name", Caption = "Ad Soyad", Role = WizardFieldRole.Detail, Required = true, Hints = ["ad", "name", "isim", "adSoyad"] },
                new() { Name = "address", Caption = "Adres", Role = WizardFieldRole.Detail, Required = true, Hints = ["adres", "address"] },
                new() { Name = "city", Caption = "Şehir", Role = WizardFieldRole.Detail, Hints = ["sehir", "il", "city"] },
                new() { Name = "zip", Caption = "Posta Kodu", Role = WizardFieldRole.Detail, Hints = ["postaKodu", "zip", "postalCode"] },
            ],
        });

        // Satış özeti şablonu
        Add(new ReportWizardTemplate
        {
            Name = "sales-summary",
            Title = "Satış Özeti",
            Description = "Ürün kategorisine ve aya göre satış özeti: toplam, ortalama, adet.",
            Category = "Satış",
            Type = ReportWizardType.CrossTab,
            Layout = WizardLayoutType.CrossTab,
            Theme = WizardColorTheme.Blue,
            BuiltIn = true,
            Slots =
            [
                new() { Name = "category", Caption = "Kategori", Role = WizardFieldRole.Row, Required = true, Hints = ["kategori", "category", "grup", "group"] },
                new() { Name = "date", Caption = "Tarih", Role = WizardFieldRole.Column, Type = ReportDataType.Date, Required = true, Hints = ["tarih", "date", "siparisTarihi", "orderDate"] },
                new() { Name = "amount", Caption = "Tutar", Role = WizardFieldRole.Value, Type = ReportDataType.Number, Required = true, Hints = ["tutar", "amount", "toplam", "total", "ciro", "revenue"] },
            ],
        });
    }
}
