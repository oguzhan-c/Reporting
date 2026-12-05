// Dashboards/ReportDashboard.cs: gösterge paneli: ortak parametreli, ızgaraya yerleşen göstergeler (KPI, grafik, tablo).
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CanFx.Reporting;

[JsonConverter(typeof(JsonStringEnumConverter<ReportWidgetKind>))]
public enum ReportWidgetKind
{
    /// <summary>Tek sayı (genel toplam): ciro, sipariş sayısı.</summary>
    Kpi,

    Chart,

    Table,

    /// <summary>Gösterge (hız göstergesi, dairesel).</summary>
    Gauge,

    /// <summary>Pivot tablo.</summary>
    Pivot,

    /// <summary>Harita.</summary>
    Map,

    /// <summary>Statik resim.</summary>
    Image,

    /// <summary>Metin kutusu (HTML).</summary>
    Text,

    /// <summary>Filtre göstergesi (MasterFilter): diğer göstergeleri filtreler.</summary>
    Filter,

    /// <summary>Ağaç haritası.</summary>
    Treemap,

    /// <summary>Huni grafiği.</summary>
    Funnel,

    /// <summary>Aralık filtresi (tarih / sayı).</summary>
    RangeFilter,

    /// <summary>KPI kartı (başlık, değer, trend).</summary>
    Card,
}

[JsonConverter(typeof(JsonStringEnumConverter<ReportWidgetChart>))]
public enum ReportWidgetChart
{
    Bar,
    Line,
    Pie,
    Area,
    Scatter,
    Bubble,
    Funnel,
    Radar,
    Doughnut,
    Stacked,
    FullStacked,
    Waterfall,
}

/// <summary>Panelde bir gösterge: bir rapor tanımı ve nasıl gösterileceği.</summary>
public sealed record ReportDashboardWidget
{
    /// <summary>Panel içinde tekil ad.</summary>
    public string Name { get; init; } = string.Empty;

    public string? Title { get; init; }

    public ReportWidgetKind Kind { get; init; } = ReportWidgetKind.Chart;

    public ReportWidgetChart Chart { get; init; } = ReportWidgetChart.Bar;

    public ReportDefinition Definition { get; init; } = new();

    /// <summary>KPI ve grafikte gösterilen değerin adı; boşsa ilk değer.</summary>
    public string? Measure { get; init; }

    /// <summary>Izgarada genişlik (12 sütun üzerinden: 3 = dörtte bir).</summary>
    public int Width { get; init; } = 4;

    /// <summary>Izgarada yükseklik (satır sayısı).</summary>
    public int Height { get; init; } = 1;

    /// <summary>Gösterge filtre kaynağı mı: tıklanan değer diğer göstergelere filtre olarak verilir.</summary>
    public bool MasterFilter { get; init; }

    /// <summary>MasterFilter hedefleri: boşsa paneldeki tüm göstergeler; doluysa yalnızca bunlar.</summary>
    public List<string> FilterTargets { get; init; } = [];

    /// <summary>Ayrıntı raporu: tıklandığında açılacak raporun adı (<c>report:Ad</c> biçiminde).</summary>
    public string? DrillDownTarget { get; init; }

    /// <summary>Otomatik yenileme aralığı (saniye; 0 = kapalı).</summary>
    public int AutoRefreshSeconds { get; init; }

    /// <summary>Göstergenin sekme grubu: aynı gruptaki göstergeler sekmeli gösterilir.</summary>
    public string? TabGroup { get; init; }

    /// <summary>Konum ve boyut (ızgara koordinatları).</summary>
    public WidgetPosition? Position { get; init; }
}

/// <summary>
/// Gösterge paneli. Parametreler panelde bir kez sorulur ve adı aynı olan her göstergenin tanımına verilir. Her gösterge
/// kendi kaynağının yetkisiyle çalışır; yetkisi olmayan gösterge hata metniyle gelir, panelin kalanı çalışır.
/// </summary>
public sealed class ReportDashboard
{
    public string Name { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string? Description { get; set; }

    /// <summary>Panelin parametreleri (göstergelerin tanımlarında aynı adla bulunanlara verilir).</summary>
    public List<ReportParameter> Parameters { get; set; } = [];

    public List<ReportDashboardWidget> Widgets { get; set; } = [];

    /// <summary>Panelin JSON'u (<c>.cfxdashboard</c>).</summary>
    public static ReportDashboard Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize<ReportDashboard>(json, ReportDefinitionJson.Options) ?? throw new ReportDefinitionException(ReportText.Get("Panel dosyası boş."));
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException(ReportText.Format("Panel dosyası okunamadı: {0}", ex.Message));
        }
    }

    public string Serialize() => JsonSerializer.Serialize(this, ReportDefinitionJson.Options);

    /// <summary>Bütün hatalar: adlar, genişlikler ve her göstergenin tanımı (kaynağın alanlarına göre).</summary>
    public IReadOnlyList<string> Validate(Func<string, IReportDataSource?> sources, CanReportingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(Name))
            errors.Add(ReportText.Get("Panelin adı (Name) boş."));
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportDashboardWidget widget in Widgets)
        {
            string owner = string.IsNullOrWhiteSpace(widget.Name) ? "?" : widget.Name;
            if (string.IsNullOrWhiteSpace(widget.Name) || !names.Add(widget.Name))
                errors.Add(ReportText.Format("Gösterge adı boş ya da tekrar ediyor: '{0}'.", owner));
            if (widget.Width is < 1 or > 12 || widget.Height is < 1 or > 12)
                errors.Add(ReportText.Format("{0}: genişlik ve yükseklik 1 ile 12 arasında olmalı.", owner));
            if (widget.Definition.DataSource is not { Length: > 0 } sourceName || sources(sourceName) is not { } source)
            {
                errors.Add(ReportText.Format("{0}: '{1}' veri kaynağı yok.", owner, widget.Definition.DataSource));
                continue;
            }

            foreach (string error in widget.Definition.Validate(source.Fields, options?.ExpressionLimits, options?.Functions))
                errors.Add($"{owner}: {error}");
        }

        return errors;
    }
}

/// <summary>Göstergenin sonucu.</summary>
/// <param name="Name">Gösterge.</param>
/// <param name="Title">Başlık (boşsa tanımın başlığı).</param>
/// <param name="Kind">Tür.</param>
/// <param name="Chart">Grafik türü.</param>
/// <param name="Width">Genişlik (12 üzerinden).</param>
/// <param name="Height">Yükseklik.</param>
/// <param name="Measure">Gösterilen değerin sırası.</param>
/// <param name="Result">Sonuç (hata varsa boş).</param>
/// <param name="Error">Hata (yetki yok, tanım geçersiz).</param>
public sealed record ReportWidgetResult(
    string Name, string? Title, ReportWidgetKind Kind, ReportWidgetChart Chart, int Width, int Height, int Measure, ReportResult? Result, string? Error);

/// <summary>Panelin sonucu.</summary>
public sealed record ReportDashboardResult(string Name, string? Title, IReadOnlyList<ReportWidgetResult> Widgets, IReadOnlyDictionary<string, object?> Parameters);

/// <summary>Kayıtlı paneller (kodla ya da gömülü <c>.cfxdashboard</c> dosyaları).</summary>
public sealed class ReportDashboardLibrary
{
    private readonly Dictionary<string, ReportDashboard> _dashboards = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ReportDashboard> Dashboards => _dashboards.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public ReportDashboard? Find(string name) => _dashboards.GetValueOrDefault(name);

    public void Add(ReportDashboard dashboard)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        if (string.IsNullOrWhiteSpace(dashboard.Name))
            throw new ArgumentException(ReportText.Get("Panelin adı (Name) boş."), nameof(dashboard));
        if (!_dashboards.TryAdd(dashboard.Name, dashboard))
            throw new ArgumentException(ReportText.Format("'{0}' adlı panel zaten kayıtlı.", dashboard.Name), nameof(dashboard));
    }

    /// <summary>Assembly'ye gömülü <c>*.cfxdashboard</c> dosyaları (adı yoksa dosya adı).</summary>
    public void AddEmbedded(System.Reflection.Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".cfxdashboard", StringComparison.OrdinalIgnoreCase)))
        {
            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            ReportDashboard dashboard;
            try
            {
                dashboard = ReportDashboard.Deserialize(reader.ReadToEnd());
            }
            catch (ReportDefinitionException ex)
            {
                throw new ReportDefinitionException(ReportText.Format("{0}: {1}", resource, ex.Message));
            }

            if (string.IsNullOrWhiteSpace(dashboard.Name))
            {
                string name = resource[..^".cfxdashboard".Length];
                dashboard.Name = name[(name.LastIndexOf('.') + 1)..];
            }

            Add(dashboard);
        }
    }
}

/// <summary>Panelleri çalıştırır.</summary>
public interface IReportDashboardService
{
    IReadOnlyList<ReportDashboard> Dashboards { get; }

    ReportDashboard? Find(string name);

    /// <summary>
    /// Göstergeleri sırayla çalıştırır (aynı DbContext); her gösterge kendi tanımındaki parametreleri panelin değerlerinden
    /// alır. Göstergenin hatası (yetki, tanım, parametre değeri) yalnızca o göstergede görünür, panelin kalanı çalışır.
    /// </summary>
    Task<ReportDashboardResult> RunAsync(ReportDashboard dashboard, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default);
}

internal sealed class ReportDashboardService(IReportService reports, ReportDashboardLibrary library) : IReportDashboardService
{
    public IReadOnlyList<ReportDashboard> Dashboards => library.Dashboards;

    public ReportDashboard? Find(string name) => library.Find(name);

    public async Task<ReportDashboardResult> RunAsync(ReportDashboard dashboard, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dashboard);
        var values = new Dictionary<string, object?>(parameters ?? new Dictionary<string, object?>(), StringComparer.OrdinalIgnoreCase);
        var results = new List<ReportWidgetResult>(dashboard.Widgets.Count);
        foreach (ReportDashboardWidget widget in dashboard.Widgets)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReportResult? result = null;
            string? error = null;
            int measure = 0;
            try
            {
                // Yalnızca göstergenin tanımında olan parametreler verilir.
                ReportDefinition definition = widget.Definition;
                Dictionary<string, object?> own = values
                    .Where(v => definition.Parameters.Any(p => string.Equals(p.Name, v.Key, StringComparison.OrdinalIgnoreCase)))
                    .ToDictionary(v => v.Key, v => v.Value, StringComparer.OrdinalIgnoreCase);
                result = await reports.RunAsync(definition, own, cancellationToken).ConfigureAwait(false);
                if (widget.Measure is { Length: > 0 } name)
                    measure = Math.Max(0, result.Measures.ToList().FindIndex(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)));
            }
            catch (Exception ex) when (ex is ReportDefinitionException or ReportAccessDeniedException)
            {
                error = ex.Message;
            }

            results.Add(new ReportWidgetResult(widget.Name, widget.Title ?? widget.Definition.Title, widget.Kind, widget.Chart, widget.Width, widget.Height, measure, result, error));
        }

        return new ReportDashboardResult(dashboard.Name, dashboard.Title, results, values);
    }
}

public static class ReportDashboardServiceCollectionExtensions
{
    /// <summary>Kodla kurulmuş panel ekler.</summary>
    public static CanReportingBuilder AddDashboard(this CanReportingBuilder builder, ReportDashboard dashboard)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Library(builder.Services).Add(dashboard);
        return builder;
    }

    /// <summary>Assembly'lere gömülü <c>*.cfxdashboard</c> panelleri (<c>&lt;EmbeddedResource Include="Dashboards\**\*.cfxdashboard" /&gt;</c>).</summary>
    public static CanReportingBuilder AddDashboards(this CanReportingBuilder builder, params System.Reflection.Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ReportDashboardLibrary library = Library(builder.Services);
        foreach (System.Reflection.Assembly assembly in assemblies)
            library.AddEmbedded(assembly);
        return builder;
    }

    private static ReportDashboardLibrary Library(IServiceCollection services)
    {
        if (services.FirstOrDefault(d => d.ServiceType == typeof(ReportDashboardLibrary))?.ImplementationInstance is not ReportDashboardLibrary library)
        {
            library = new ReportDashboardLibrary();
            services.AddSingleton(library);
        }

        services.TryAddScoped<IReportDashboardService>(sp => new ReportDashboardService(sp.GetRequiredService<IReportService>(), sp.GetRequiredService<ReportDashboardLibrary>()));
        return library;
    }
}
