// Wizard/ReportWizard.cs: Sihirbaz modeli: adımlar, alanlar, düzenler ve yapılandırmalar.
// Rider eklentisi bu modeli kullanarak rapor sihirbazını çalıştırır (web'de sihirbaz yok).
namespace CanFx.Reporting;

/// <summary>Sihirbaz rapor türü.</summary>
public enum ReportWizardType
{
    /// <summary>Düz tablo raporu.</summary>
    Table,

    /// <summary>Çapraz tablo (pivot) raporu.</summary>
    CrossTab,

    /// <summary>Grafik raporu.</summary>
    Chart,

    /// <summary>Etiket (posta etiketi, barkod) raporu.</summary>
    Label,
}

/// <summary>Sihirbaz adımının durumu.</summary>
public enum WizardStepStatus
{
    Pending,
    Active,
    Completed,
    Skipped,
}

/// <summary>Alanın sihirbaz rolü: satır, sütun, değer veya detay.</summary>
public enum WizardFieldRole
{
    /// <summary>Satır boyutu (gruplama).</summary>
    Row,

    /// <summary>Sütun boyutu (çapraz tabloda).</summary>
    Column,

    /// <summary>Ölçü / değer alanı.</summary>
    Value,

    /// <summary>Detay alanı (düz tablo sütunu).</summary>
    Detail,
}

/// <summary>Sıralama yönü.</summary>
public enum SortDirection
{
    Ascending,
    Descending,
}

/// <summary>Rapor düzeni türü.</summary>
public enum WizardLayoutType
{
    /// <summary>Düz tablo: her satır bir kayıt.</summary>
    Tabular,

    /// <summary>Grup başlıklı tablo: her grup kendi bölümünde.</summary>
    Grouped,

    /// <summary>Çapraz tablo (satır × sütun matrisi).</summary>
    CrossTab,

    /// <summary>Mektup / serbest düzen.</summary>
    FreeForm,
}

/// <summary>Sayfa yönü.</summary>
public enum PageOrientation
{
    Portrait,
    Landscape,
}

/// <summary>Kağıt boyutu.</summary>
public enum PaperSize
{
    A4,
    A3,
    A5,
    Letter,
    Legal,
    Custom,
}

/// <summary>Renk teması.</summary>
public enum WizardColorTheme
{
    Default,
    Blue,
    Green,
    Red,
    Purple,
    Orange,
    Dark,
    Light,
}

/// <summary>Grafik türü (sihirbaz).</summary>
public enum WizardChartType
{
    Bar,
    Line,
    Pie,
    Area,
    Scatter,
    Doughnut,
    Funnel,
    Radar,
    Stacked,
}

// ================================================================ sihirbaz adımları

/// <summary>Sihirbaz adımı (soyut): her adım bir panele karşılık gelir.</summary>
public abstract class ReportWizardStep
{
    /// <summary>Adımın başlığı (Rider eklentisi gösterir).</summary>
    public abstract string Title { get; }

    /// <summary>Durum (etkin adım kullanıcının üzerinde çalıştığı).</summary>
    public WizardStepStatus Status { get; set; } = WizardStepStatus.Pending;

    /// <summary>Adımı doğrular: hata mesajları (boşsa geçerli).</summary>
    public abstract IReadOnlyList<string> Validate();
}

/// <summary>Veri kaynağı seçimi adımı.</summary>
public sealed class DataSourceStep : ReportWizardStep
{
    public override string Title => "Veri Kaynağı";

    /// <summary>Kullanılabilir veri kaynakları (sihirbaz açılınca doldurulur).</summary>
    public List<WizardDataSourceInfo> AvailableSources { get; set; } = [];

    /// <summary>Seçilen kaynağın adı.</summary>
    public string? SelectedSource { get; set; }

    /// <summary>Seçilen kaynağın alanları (PopulateFieldsAsync doldurur).</summary>
    public List<ReportField> SelectedFields { get; set; } = [];

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(SelectedSource))
            errors.Add(ReportText.Get("Veri kaynağı seçilmedi."));
        return errors;
    }
}

/// <summary>Sihirbazda gösterilen veri kaynağı bilgisi.</summary>
public sealed class WizardDataSourceInfo
{
    public string Name { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public List<ReportField> Fields { get; set; } = [];
}

/// <summary>Alan seçimi ve rol ataması adımı.</summary>
public sealed class FieldSelectionStep : ReportWizardStep
{
    public override string Title => "Alan Seçimi";

    /// <summary>Seçilen alanlar ve rolleri.</summary>
    public List<WizardFieldSelection> Selections { get; set; } = [];

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (Selections.Count == 0)
            errors.Add(ReportText.Get("En az bir alan seçilmeli."));
        return errors;
    }
}

/// <summary>Kullanıcının seçtiği alan ve rolü.</summary>
public sealed class WizardFieldSelection
{
    /// <summary>Alan adı.</summary>
    public string Field { get; set; } = string.Empty;

    /// <summary>Kullanıcının verdiği başlık (boşsa alanın başlığı).</summary>
    public string? Caption { get; set; }

    /// <summary>Alan rolü.</summary>
    public WizardFieldRole Role { get; set; } = WizardFieldRole.Detail;

    /// <summary>Görüntüleme sırası.</summary>
    public int Order { get; set; }

    /// <summary>Toplam türü (Value rolünde).</summary>
    public ReportAggregate Aggregate { get; set; } = ReportAggregate.Sum;

    /// <summary>Biçim (ör. "N2", "P1").</summary>
    public string? Format { get; set; }
}

/// <summary>Gruplama adımı: satır grupları ve sıralama.</summary>
public sealed class GroupingStep : ReportWizardStep
{
    public override string Title => "Gruplama";

    /// <summary>Grup tanımları (sıralı).</summary>
    public List<WizardGroupDefinition> Groups { get; set; } = [];

    /// <summary>Ara toplamları göster.</summary>
    public bool ShowSubtotals { get; set; } = true;

    /// <summary>Genel toplam göster.</summary>
    public bool ShowGrandTotal { get; set; } = true;

    public override IReadOnlyList<string> Validate() => [];
}

/// <summary>Grup tanımı: alan, sıralama, tarih gruplama.</summary>
public sealed class WizardGroupDefinition
{
    public string Field { get; set; } = string.Empty;
    public SortDirection SortDirection { get; set; } = SortDirection.Ascending;
    public DateGrouping DateGrouping { get; set; } = DateGrouping.None;
    public decimal? RangeSize { get; set; }
    public int TopN { get; set; }
}

/// <summary>Özet (ölçü) adımı: toplam, ortalama, sayım gibi hesaplamalar.</summary>
public sealed class SummaryStep : ReportWizardStep
{
    public override string Title => "Özet";

    /// <summary>Özet tanımları.</summary>
    public List<WizardSummaryDefinition> Summaries { get; set; } = [];

    public override IReadOnlyList<string> Validate() => [];
}

/// <summary>Özet tanımı: alan, toplam türü, biçim.</summary>
public sealed class WizardSummaryDefinition
{
    public string Field { get; set; } = string.Empty;
    public ReportAggregate Aggregate { get; set; } = ReportAggregate.Sum;
    public string? Caption { get; set; }
    public string? Format { get; set; }
    public MeasureDisplay Display { get; set; } = MeasureDisplay.Value;
}

/// <summary>Filtre adımı: statik filtreler ve parametreler.</summary>
public sealed class FilterStep : ReportWizardStep
{
    public override string Title => "Filtre";

    /// <summary>Filtre tanımları.</summary>
    public List<WizardFilterDefinition> Filters { get; set; } = [];

    /// <summary>Serbest filtre ifadesi (ör. "Tutar > 100 AND Tarih >= Today()").</summary>
    public string? FilterExpression { get; set; }

    public override IReadOnlyList<string> Validate() => [];
}

/// <summary>Filtre tanımı: alan, işleç, değerler; parametre olarak da kullanılabilir.</summary>
public sealed class WizardFilterDefinition
{
    public string Field { get; set; } = string.Empty;
    public FilterOperator Operator { get; set; } = FilterOperator.Equal;
    public List<string> Values { get; set; } = [];

    /// <summary>Parametre olarak mı? (kullanıcıya sorulur).</summary>
    public bool IsParameter { get; set; }

    /// <summary>Parametre adı.</summary>
    public string? ParameterName { get; set; }

    /// <summary>Parametre başlığı.</summary>
    public string? ParameterCaption { get; set; }
}

/// <summary>Düzen adımı: sayfa, kenar boşlukları, yönlendirme.</summary>
public sealed class LayoutStep : ReportWizardStep
{
    public override string Title => "Düzen";

    /// <summary>Düzen türü.</summary>
    public WizardLayoutType Layout { get; set; } = WizardLayoutType.Tabular;

    /// <summary>Sayfa yönü.</summary>
    public PageOrientation Orientation { get; set; } = PageOrientation.Portrait;

    /// <summary>Kağıt boyutu.</summary>
    public PaperSize PaperSize { get; set; } = PaperSize.A4;

    /// <summary>Özel kağıt genişliği (mm).</summary>
    public double? CustomWidth { get; set; }

    /// <summary>Özel kağıt yüksekliği (mm).</summary>
    public double? CustomHeight { get; set; }

    /// <summary>Sol kenar boşluğu (mm).</summary>
    public double MarginLeft { get; set; } = 15;

    /// <summary>Üst kenar boşluğu (mm).</summary>
    public double MarginTop { get; set; } = 15;

    /// <summary>Sağ kenar boşluğu (mm).</summary>
    public double MarginRight { get; set; } = 15;

    /// <summary>Alt kenar boşluğu (mm).</summary>
    public double MarginBottom { get; set; } = 15;

    public override IReadOnlyList<string> Validate() => [];
}

/// <summary>Grafik adımı: grafik türü ve eksenleri (Chart rapor türünde).</summary>
public sealed class ChartStep : ReportWizardStep
{
    public override string Title => "Grafik";

    /// <summary>Grafik türü.</summary>
    public WizardChartType ChartType { get; set; } = WizardChartType.Bar;

    /// <summary>Kategori alanı (X ekseni).</summary>
    public string? CategoryField { get; set; }

    /// <summary>Değer alanı (Y ekseni).</summary>
    public string? ValueField { get; set; }

    /// <summary>Seri alanı (çoklu seri).</summary>
    public string? SeriesField { get; set; }

    /// <summary>3B efekt.</summary>
    public bool Is3D { get; set; }

    /// <summary>Veri etiketleri göster.</summary>
    public bool ShowLabels { get; set; } = true;

    /// <summary>Açıklama göster.</summary>
    public bool ShowLegend { get; set; } = true;

    public override IReadOnlyList<string> Validate()
    {
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(CategoryField))
            errors.Add(ReportText.Get("Kategori alanı seçilmedi."));
        if (string.IsNullOrWhiteSpace(ValueField))
            errors.Add(ReportText.Get("Değer alanı seçilmedi."));
        return errors;
    }
}

/// <summary>Etiket adımı: etiket boyutları ve sütun sayısı (Label rapor türünde).</summary>
public sealed class LabelStep : ReportWizardStep
{
    public override string Title => "Etiket";

    /// <summary>Etiket genişliği (mm).</summary>
    public double LabelWidth { get; set; } = 70;

    /// <summary>Etiket yüksekliği (mm).</summary>
    public double LabelHeight { get; set; } = 36;

    /// <summary>Sütun sayısı.</summary>
    public int Columns { get; set; } = 3;

    /// <summary>Yatay boşluk (mm).</summary>
    public double HorizontalGap { get; set; } = 2.5;

    /// <summary>Dikey boşluk (mm).</summary>
    public double VerticalGap { get; set; } = 0;

    public override IReadOnlyList<string> Validate() => [];
}

/// <summary>Stil adımı: renk teması, yazı tipi, kenarlık.</summary>
public sealed class StyleStep : ReportWizardStep
{
    public override string Title => "Stil";

    /// <summary>Renk teması.</summary>
    public WizardColorTheme Theme { get; set; } = WizardColorTheme.Default;

    /// <summary>Yazı tipi ailesi.</summary>
    public string? FontFamily { get; set; }

    /// <summary>Yazı boyutu (pt).</summary>
    public double FontSize { get; set; } = 10;

    /// <summary>Satır çizgileri göster.</summary>
    public bool ShowGridLines { get; set; } = true;

    /// <summary>Alternatif satır rengi (zebra).</summary>
    public bool AlternatingRows { get; set; } = true;

    /// <summary>Başlık satırı arka plan rengi.</summary>
    public string? HeaderBackground { get; set; }

    /// <summary>Başlık satırı metin rengi.</summary>
    public string? HeaderForeground { get; set; }

    public override IReadOnlyList<string> Validate() => [];
}

/// <summary>Önizleme adımı: son adım, rapor başlığı ve açıklama.</summary>
public sealed class PreviewStep : ReportWizardStep
{
    public override string Title => "Önizleme";

    /// <summary>Raporun başlığı.</summary>
    public string? ReportTitle { get; set; }

    /// <summary>Raporun açıklaması.</summary>
    public string? ReportDescription { get; set; }

    public override IReadOnlyList<string> Validate() => [];
}
