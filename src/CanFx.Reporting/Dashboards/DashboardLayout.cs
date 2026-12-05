// Dashboards/DashboardLayout.cs: Panel düzeni: konum, sekme, otomatik yenileme ve etkileşim.
namespace CanFx.Reporting;

/// <summary>Gösterge paneli düzeni: göstergelerin konumları ve panelin genel ayarları.</summary>
public sealed class DashboardLayout
{
    /// <summary>Sütun sayısı (varsayılan 12 — Bootstrap ızgarası).</summary>
    public int Columns { get; set; } = 12;

    /// <summary>Satır yüksekliği (piksel).</summary>
    public int RowHeight { get; set; } = 80;

    /// <summary>Göstergeler arası boşluk (piksel).</summary>
    public int Gap { get; set; } = 8;

    /// <summary>Sekmeler: aynı panelde birden çok görünüm.</summary>
    public List<DashboardTab> Tabs { get; set; } = [];

    /// <summary>Otomatik yenileme (panel geneli; gösterge bazında da ayarlanabilir).</summary>
    public DashboardAutoRefresh? AutoRefresh { get; set; }

    /// <summary>Tema (panel geneli).</summary>
    public DashboardTheme? Theme { get; set; }
}

/// <summary>Panel sekmesi: birden çok görünüm.</summary>
public sealed class DashboardTab
{
    /// <summary>Sekmenin adı (tekil).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Sekmenin başlığı (kullanıcıya gösterilir).</summary>
    public string? Title { get; set; }

    /// <summary>Bu sekmedeki gösterge adları.</summary>
    public List<string> Widgets { get; set; } = [];
}

/// <summary>Otomatik yenileme ayarları.</summary>
public sealed class DashboardAutoRefresh
{
    /// <summary>Yenileme aralığı (saniye).</summary>
    public int IntervalSeconds { get; set; } = 30;

    /// <summary>Varsayılan olarak açık mı.</summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>Panel teması: renkler ve yazı tipi.</summary>
public sealed class DashboardTheme
{
    /// <summary>Birincil renk (başlıklar, vurgu).</summary>
    public string? PrimaryColor { get; set; }

    /// <summary>İkincil renk (arka plan).</summary>
    public string? SecondaryColor { get; set; }

    /// <summary>Arka plan rengi.</summary>
    public string? BackgroundColor { get; set; }

    /// <summary>Metin rengi.</summary>
    public string? TextColor { get; set; }

    /// <summary>Yazı tipi ailesi.</summary>
    public string? FontFamily { get; set; }

    /// <summary>Karanlık tema.</summary>
    public bool DarkMode { get; set; }
}

/// <summary>Gösterge konumu (ızgara koordinatları).</summary>
public sealed class WidgetPosition
{
    /// <summary>Sol sütun (0 tabanlı).</summary>
    public int Column { get; set; }

    /// <summary>Üst satır (0 tabanlı).</summary>
    public int Row { get; set; }

    /// <summary>Sütun genişliği.</summary>
    public int Width { get; set; } = 4;

    /// <summary>Satır yüksekliği.</summary>
    public int Height { get; set; } = 1;
}

/// <summary>Gösterge etkileşimi: MasterFilter ve DrillDown ayarları.</summary>
public sealed class WidgetInteraction
{
    /// <summary>MasterFilter etkin: tıklanan değer diğerlerine filtre olarak verilir.</summary>
    public bool MasterFilter { get; set; }

    /// <summary>Çoklu seçim: birden fazla değer filtrelenebilir.</summary>
    public bool MultipleSelection { get; set; }

    /// <summary>Filtre hedefleri: boşsa paneldeki tüm göstergeler.</summary>
    public List<string> FilterTargets { get; set; } = [];

    /// <summary>Ayrıntı raporu: tıklandığında açılacak raporun adı.</summary>
    public string? DrillDownTarget { get; set; }

    /// <summary>İç içe ayrıntı: boyutlarda derinleşme.</summary>
    public bool DrillDownEnabled { get; set; }
}
