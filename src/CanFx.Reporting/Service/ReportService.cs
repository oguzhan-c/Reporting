// Service/ReportService.cs: IReportService: denetim, yetki, parametreler, çalıştırma; ayarlar ve DI kaydı.
using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace CanFx.Reporting;

/// <summary>
/// Raporlama ayarları (motor + etiketler). <see cref="Culture"/> boşsa isteğin kültürü kullanılır; etiketler boşsa
/// raporun dilindeki karşılıkları (<see cref="ReportText"/>).
/// </summary>
public sealed class CanReportingOptions
{
    public CultureInfo? Culture { get; set; }

    public int MaxCells { get; set; } = 2_000_000;

    /// <summary>Boş değerin etiketi; boşsa raporun dilinde "(Boş)".</summary>
    public string? NullLabel { get; set; }

    /// <summary>Top N dışında kalanların etiketi; boşsa raporun dilinde "Diğer".</summary>
    public string? OthersLabel { get; set; }

    /// <summary>Genel toplam satırı/sütunu; boşsa raporun dilinde "Genel toplam".</summary>
    public string? GrandTotalLabel { get; set; }

    /// <summary>Evet/hayır alanında doğru; boşsa raporun dilinde "Evet".</summary>
    public string? TrueLabel { get; set; }

    /// <summary>Evet/hayır alanında yanlış; boşsa raporun dilinde "Hayır".</summary>
    public string? FalseLabel { get; set; }

    /// <summary>İfade sınırları (uzunluk, derinlik, metin sonucu); kullanıcının yazdığı ifadeler için.</summary>
    public ReportExpressionLimits ExpressionLimits { get; set; } = ReportExpressionLimits.Default;

    /// <summary>Uygulamanın ifade fonksiyonları (<see cref="CanReportingBuilder.AddFunction"/>); yalnızca bellekte hesaplanır.</summary>
    public Dictionary<string, ReportFunction> Functions { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Kaynaktan okunan parametre seçeneklerinin en fazla sayısı (liste kutusu için).</summary>
    public int MaxParameterOptions { get; set; } = 1_000;
}

/// <summary>Raporları çalıştırır: tanımdaki veri kaynağını bulur, veritabanında ya da bellekte hesaplar.</summary>
public interface IReportService
{
    IReadOnlyList<IReportDataSource> DataSources { get; }

    IReportDataSource? Find(string name);

    /// <summary>
    /// Tanımı denetler (<see cref="ReportDefinition.EnsureValid"/>), yetkiyi sorar (<see cref="IReportAccessPolicy"/>
    /// kayıtlıysa), parametreleri çözer (<see cref="ResolveParametersAsync"/>) ve raporu çalıştırır.
    /// </summary>
    /// <param name="definition">Tanım.</param>
    /// <param name="parameters">Parametre değerleri (ad → değer; JSON değerleri de olur). Verilmeyenlere varsayılan uygulanır.</param>
    /// <param name="cancellationToken">İptal.</param>
    /// <exception cref="ReportDefinitionException">Veri kaynağı yok, tanım ya da parametre değeri geçersiz.</exception>
    /// <exception cref="ReportAccessDeniedException">Kayıtlı politika kaynağa izin vermedi.</exception>
    Task<ReportResult> RunAsync(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Parametre değerlerini çözer: tipine çevirir, verilmeyenlere varsayılanı uygular, zorunluluğu ve seçenekleri denetler
    /// (kaynaktan seçenekli parametrede değerin kaynakta olması gerekir).
    /// </summary>
    /// <exception cref="ReportDefinitionException">Değerlerden biri geçersiz (tüm hatalar <see cref="ReportDefinitionException.Errors"/>'ta).</exception>
    Task<IReadOnlyDictionary<string, object?>> ResolveParametersAsync(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Parametrenin seçenekleri (liste kutusu): sabit seçenekler ya da kaynaktaki farklı değerler. Seçenek filtresi diğer
    /// parametrelere bağlıysa (kademeli) onların <paramref name="parameters"/>'taki değerleri kullanılır.
    /// </summary>
    /// <exception cref="ReportDefinitionException">Parametre yok ya da tanım geçersiz.</exception>
    Task<IReadOnlyList<ReportParameterOption>> GetParameterOptionsAsync(
        ReportDefinition definition, string parameter, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gruplamadan satırlar (belge raporları): tanımı denetler, yetkiyi sorar, parametreleri çözer, filtreleri uygular ve
    /// hesaplanmış alanları ekler. Kaynak <see cref="IReportRowSource"/> olmalı.
    /// </summary>
    /// <exception cref="ReportDefinitionException">Kaynak satır okumayı desteklemiyor ya da tanım / parametre geçersiz.</exception>
    Task<ReportRows> ReadRowsAsync(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Pivot hücresinin ayrıntı satırları: hücreyi oluşturan ham satırları sayfalı ve sıralı döner. Tanım denetlenir, yetki
    /// sorulur, filtreler ve hücre anahtarlarından türetilen ön filtreler kaynakta uygulanır. Kaynak <see cref="IReportRowSource"/> olmalı.
    /// </summary>
    /// <exception cref="ReportDefinitionException">Kaynak satır okumayı desteklemiyor, tanım / parametre geçersiz ya da anahtarlar boyutlara uymuyor.</exception>
    Task<ReportDrillDownResult> DrillDownAsync(
        ReportDefinition definition, ReportDrillDownRequest request, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default);

    /// <summary>Raporlama ayarları (kültür, etiketler, ifade sınırları, fonksiyonlar).</summary>
    CanReportingOptions Options { get; }
}

/// <summary>Okunan satırlar ve çözülmüş parametre değerleri.</summary>
/// <param name="Data">Alanlar (hesaplanmışlar dahil) ve filtreye uyan satırlar.</param>
/// <param name="Parameters">Parametre değerleri (varsayılanlar uygulanmış).</param>
public sealed record ReportRows(ReportDataSet Data, IReadOnlyDictionary<string, object?> Parameters);

public static class ReportServiceExtensions
{
    /// <summary>Parametresiz (ya da varsayılanlarla) çalıştırır.</summary>
    public static Task<ReportResult> RunAsync(this IReportService reports, ReportDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reports);
        return reports.RunAsync(definition, null, cancellationToken);
    }
}

internal sealed partial class ReportService : IReportService
{
    private readonly CanReportingOptions _options;
    private readonly IServiceProvider _services;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger _logger;

    public ReportService(IEnumerable<IReportDataSource> sources, CanReportingOptions options, IServiceProvider services, TimeProvider? timeProvider = null, ILogger<ReportService>? logger = null)
    {
        DataSources = sources.ToArray();
        _options = options;
        _services = services;
        _timeProvider = timeProvider ?? TimeProvider.System;
        _logger = logger ?? NullLogger<ReportService>.Instance;
    }

    public IReadOnlyList<IReportDataSource> DataSources { get; }

    public IReportDataSource? Find(string name) => DataSources.FirstOrDefault(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    public async Task<ReportResult> RunAsync(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        IReportDataSource source = SourceOf(definition);

        using Activity? activity = ReportingTelemetry.Source.StartActivity("report.run");
        activity?.SetTag("can.report.source", source.Name);
        long started = Stopwatch.GetTimestamp();
        var tags = new TagList { { "can.report.source", source.Name } };
        try
        {
            Authorize(source);
            definition = ReportSemantics.Expand(definition, source);
            definition.EnsureValid(source.Fields, _options.ExpressionLimits, _options.Functions);

            ReportEngine engine = CreateEngine();
            Dictionary<string, object?> values = await ResolveAsync(definition, parameters, engine, cancellationToken).ConfigureAwait(false);
            ReportResult result = await source.RunAsync(definition.Bind(values), engine, _services, cancellationToken).ConfigureAwait(false);
            result = result with { Parameters = values };

            tags.Add("can.report.mode", result.Mode);
            activity?.SetTag("can.report.mode", result.Mode);
            if (result.ModeReason is { } reason)
            {
                tags.Add("can.report.fallback", reason.Code);
                activity?.SetTag("can.report.fallback", reason.Code);
                if (reason.Code == ReportModeReason.Translation)
                    LogTranslationFallback(_logger, source.Name, reason.Message);
                else
                    LogMemoryFallback(_logger, source.Name, reason.Code, reason.Message, result.MatchedRowCount);
            }

            tags.Add("can.outcome", "success");
            return result;
        }
        catch (Exception ex)
        {
            string outcome = ex switch
            {
                ReportDefinitionException => "invalid",
                ReportAccessDeniedException => "denied",
                OperationCanceledException => "cancelled",
                _ => "error",
            };
            tags.Add("can.outcome", outcome);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }
        finally
        {
            ReportingTelemetry.Runs.Add(1, tags);
            ReportingTelemetry.Duration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
        }
    }

    public CanReportingOptions Options => _options;

    public async Task<ReportRows> ReadRowsAsync(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        IReportDataSource source = SourceOf(definition);
        if (source is not IReportRowSource rowSource)
            throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı satır okumayı desteklemiyor (IReportRowSource).", source.Name));
        Authorize(source);
        definition = ReportSemantics.Expand(definition, source);
        definition.EnsureValid(source.Fields, _options.ExpressionLimits, _options.Functions);

        ReportEngine engine = CreateEngine();
        Dictionary<string, object?> values = await ResolveAsync(definition, parameters, engine, cancellationToken).ConfigureAwait(false);
        ReportDataSet data = await rowSource.ReadRowsAsync(definition.Bind(values), engine, _services, cancellationToken).ConfigureAwait(false);
        return new ReportRows(data, values);
    }

    public async Task<ReportDrillDownResult> DrillDownAsync(
        ReportDefinition definition, ReportDrillDownRequest request, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(request);
        IReportDataSource source = SourceOf(definition);
        if (source is not IReportRowSource rowSource)
            throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı satır okumayı desteklemiyor (IReportRowSource).", source.Name));
        Authorize(source);
        definition = ReportSemantics.Expand(definition, source);
        definition.EnsureValid(source.Fields, _options.ExpressionLimits, _options.Functions);

        ReportEngine engine = CreateEngine();
        Dictionary<string, object?> values = await ResolveAsync(definition, parameters, engine, cancellationToken).ConfigureAwait(false);
        ReportDefinition bound = definition.Bind(values);

        // Kaynak yalnızca hücreyle ilgili satırları okusun: anahtarlar kaba ön filtre olarak eklenir.
        ReportDefinition narrowed = bound.Copy();
        narrowed.Filters = [.. bound.Filters, .. ReportEngine.DrillDownPrefilters(bound, request)];
        ReportDataSet data = await rowSource.ReadRowsAsync(narrowed, engine, _services, cancellationToken).ConfigureAwait(false);
        return engine.DrillDownFiltered(bound, data, request);
    }

    public async Task<IReadOnlyDictionary<string, object?>> ResolveParametersAsync(
        ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        IReportDataSource source = SourceOf(definition);
        Authorize(source);
        definition.EnsureValid(source.Fields, _options.ExpressionLimits, _options.Functions);
        return await ResolveAsync(definition, parameters, CreateEngine(), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ReportParameterOption>> GetParameterOptionsAsync(
        ReportDefinition definition, string parameter, IReadOnlyDictionary<string, object?>? parameters = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentException.ThrowIfNullOrWhiteSpace(parameter);
        IReportDataSource source = SourceOf(definition);
        Authorize(source);
        definition.EnsureValid(source.Fields, _options.ExpressionLimits, _options.Functions);

        ReportParameter target = definition.Parameters.FirstOrDefault(p => string.Equals(p.Name, parameter, StringComparison.OrdinalIgnoreCase))
            ?? throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi raporda yok.", parameter));
        if (target.Options.Count > 0)
        {
            ReportParameter single = target with { MultiValue = false };
            return target.Options
                .Select(o =>
                {
                    object? value = ReportParameterResolver.Convert(single, o.Value);
                    return new ReportParameterOption(value, o.Label ?? Label(value));
                })
                .ToArray();
        }

        if (target.Lookup is null)
            return [];

        ReportEngine engine = CreateEngine();
        Dictionary<string, object?> values = await ReportParameterResolver
            .ResolveAsync(definition, parameters, engine.Options, lookupMatches: null, lenient: true, cancellationToken)
            .ConfigureAwait(false);
        return await LookupAsync(definition, target, values, only: null, engine, cancellationToken).ConfigureAwait(false);
    }

    private Task<Dictionary<string, object?>> ResolveAsync(ReportDefinition definition, IReadOnlyDictionary<string, object?>? parameters, ReportEngine engine, CancellationToken cancellationToken) =>
        ReportParameterResolver.ResolveAsync(
            definition,
            parameters,
            engine.Options,
            async (parameter, resolved, values, ct) =>
                (await LookupAsync(definition, parameter, resolved, values, engine, ct).ConfigureAwait(false)).Select(o => o.Value).ToArray(),
            lenient: false,
            cancellationToken);

    /// <summary>
    /// Kaynaktan seçenekler: değer (ve görünen ad) alanına göre gruplayan küçük bir rapor (veritabanında GROUP BY).
    /// <paramref name="only"/> verilirse yalnızca o değerler aranır (gelen değerin kaynakta olup olmadığı denetimi).
    /// </summary>
    private async Task<IReadOnlyList<ReportParameterOption>> LookupAsync(
        ReportDefinition definition, ReportParameter parameter, IReadOnlyDictionary<string, object?> resolved, IReadOnlyList<object?>? only,
        ReportEngine engine, CancellationToken cancellationToken)
    {
        ReportParameterLookup lookup = parameter.Lookup!;
        string sourceName = lookup.DataSource ?? definition.DataSource ?? string.Empty;
        IReportDataSource source = Find(sourceName) ?? throw new ReportDefinitionException(ReportText.Format("'{0}' parametresi: '{1}' veri kaynağı yok.", parameter.DisplayName, sourceName));
        Authorize(source);

        const string check = "__values";
        bool labelled = lookup.LabelField is { Length: > 0 } labelField && !string.Equals(labelField, lookup.ValueField, StringComparison.OrdinalIgnoreCase);
        string? filter = lookup.FilterExpression;
        if (only is not null)
            filter = string.IsNullOrWhiteSpace(filter) ? $"[{lookup.ValueField}] in (?{check})" : $"({filter}) and [{lookup.ValueField}] in (?{check})";

        var query = new ReportDefinition
        {
            DataSource = source.Name,
            // Yalnızca tipler gerekli (filtredeki ?ad'lar için); seçenekler ve varsayılanlar bu sorguda yok.
            Parameters =
            [
                .. definition.Parameters.Select(p => p with { Lookup = null, Options = [], DefaultExpression = null, DefaultValue = null }),
                new ReportParameter(check, parameter.Type) { MultiValue = true, AllowNull = true, MaxValues = int.MaxValue },
            ],
            FilterExpression = filter,
            Measures = { new ReportMeasure(null, ReportAggregate.Count) { Name = "count" } },
            ShowSubtotals = false,
            ShowRowGrandTotal = false,
            ShowColumnGrandTotal = false,
        };

        // Görünen ad varsa ona göre sıralanır: önce ad, sonra değer.
        int limit = only is null ? _options.MaxParameterOptions : Math.Max(1, only.Count);
        if (labelled)
        {
            query.Rows.Add(new ReportDimension(lookup.LabelField!) { Top = limit, ShowOthers = false });
            query.Rows.Add(new ReportDimension(lookup.ValueField));
        }
        else
        {
            query.Rows.Add(new ReportDimension(lookup.ValueField) { Top = limit, ShowOthers = false });
        }

        query.EnsureValid(source.Fields, _options.ExpressionLimits, _options.Functions);
        var values = new Dictionary<string, object?>(resolved, StringComparer.OrdinalIgnoreCase) { [check] = only?.ToArray() };
        ReportResult result = await source.RunAsync(query.Bind(values), engine, _services, cancellationToken).ConfigureAwait(false);

        int depth = query.Rows.Count;
        return result.Rows
            .Where(r => r.Kind == ReportHeaderKind.Item && r.Keys.Count == depth)
            .Select(r => labelled
                ? new ReportParameterOption(r.Keys[1], r.Labels[0])
                : new ReportParameterOption(r.Keys[0], r.Labels[0]))
            .Where(o => o.Value is not null)
            .Take(limit)
            .ToArray();
    }

    private string Label(object? value) =>
        ReportValue.ToText(value, _options.Culture ?? CultureInfo.CurrentCulture) ?? string.Empty;

    private IReportDataSource SourceOf(ReportDefinition definition) =>
        (string.IsNullOrWhiteSpace(definition.DataSource) ? null : Find(definition.DataSource))
            ?? throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı yok.", definition.DataSource));

    private void Authorize(IReportDataSource source)
    {
        if (_services.GetService<IReportAccessPolicy>() is { } policy && !policy.CanUse(source))
            throw new ReportAccessDeniedException(ReportText.Format("'{0}' veri kaynağını kullanma yetkin yok.", source.Name));
    }

    private ReportEngine CreateEngine() => new(new ReportEngineOptions
    {
        Culture = _options.Culture ?? CultureInfo.CurrentCulture,
        TimeProvider = _timeProvider,
        MaxCells = _options.MaxCells,
        NullLabel = _options.NullLabel,
        OthersLabel = _options.OthersLabel,
        GrandTotalLabel = _options.GrandTotalLabel,
        TrueLabel = _options.TrueLabel,
        FalseLabel = _options.FalseLabel,
        ExpressionLimits = _options.ExpressionLimits,
        Functions = _options.Functions,
    });

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "'{Source}' raporu bellekte hesaplandı ({Code}, {Rows} satır): {Reason}")]
    private static partial void LogMemoryFallback(ILogger logger, string source, string code, string reason, long rows);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "'{Source}' raporu veritabanında çevrilemedi, bellekte hesaplandı: {Reason}")]
    private static partial void LogTranslationFallback(ILogger logger, string source, string reason);
}

/// <summary>Veri kaynaklarının kaydı.</summary>
public sealed class CanReportingBuilder
{
    private readonly CanReportingOptions _options;

    internal CanReportingBuilder(IServiceCollection services, CanReportingOptions options)
    {
        Services = services;
        _options = options;
    }

    public IServiceCollection Services { get; }

    /// <summary>
    /// Sorgu üzerinde veri kaynağı (scoped servislerden alınır: DbContext, tenant filtresi dahil).
    /// </summary>
    /// <example>
    /// <code>
    /// .AddSource("sales", sp =&gt; sp.GetRequiredService&lt;AppDbContext&gt;().OrderLines.AsNoTracking(), o =&gt; o
    ///     .Field("unitPrice", "Birim fiyat", "C2")
    ///     .Hide("id", "tenantId"))
    /// </code>
    /// </example>
    /// <summary>
    /// Satır tipi <see cref="ReportSourceAttribute"/> ile işaretli kaynak: ad ve başlık işaretten alınır (Rider tasarımcısı
    /// da aynı adı görür).
    /// </summary>
    /// <exception cref="InvalidOperationException"><typeparamref name="T"/> işaretli değil.</exception>
    public CanReportingBuilder AddSource<T>(Func<IServiceProvider, IQueryable<T>> query, Action<ReportSourceOptions>? configure = null)
        where T : class
    {
        ReportSourceAttribute attribute = typeof(T).GetCustomAttributes(typeof(ReportSourceAttribute), inherit: false).OfType<ReportSourceAttribute>().FirstOrDefault()
            ?? throw new InvalidOperationException(ReportText.Format("{0} [ReportSource(\"ad\")] ile işaretli değil; adı verilerek ekle: AddSource(\"ad\", ...).", typeof(T).Name));
        return AddSource(attribute.Name, query, configure);
    }

    public CanReportingBuilder AddSource<T>(string name, Func<IServiceProvider, IQueryable<T>> query, Action<ReportSourceOptions>? configure = null)
        where T : class
    {
        var options = new ReportSourceOptions();
        configure?.Invoke(options);
        var source = new QueryableReportSource<T>(name, query, options);
        Services.AddSingleton<IReportDataSource>(source);
        return this;
    }

    /// <summary>
    /// İfade fonksiyonu ekler (ör. <c>KdvDahil([tutar])</c>). Veritabanına çevrilmez: kullanan rapor bellekte hesaplanır.
    /// Yerleşik bir fonksiyonla aynı adı taşıyamaz.
    /// </summary>
    public CanReportingBuilder AddFunction(ReportFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentException.ThrowIfNullOrWhiteSpace(function.Name);
        if (ReportExpression.BuiltInFunctions.Any(f => string.Equals(f.Name, function.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException(ReportText.Format("'{0}' yerleşik bir fonksiyon.", function.Name), nameof(function));
        _options.Functions[function.Name] = function;
        return this;
    }

    /// <summary>
    /// Satır düzeyi güvenlik: <typeparamref name="T"/> satırlarını kullanan her kaynağın sorgusuna eklenen süzgeç
    /// (veritabanında). Süzgeç <see langword="null"/> dönerse kısıt yok. Birden çok süzgeç "ve" ile birleşir.
    /// </summary>
    /// <example>
    /// <code>
    /// .AddRowFilter&lt;OrderRow&gt;(sp =&gt;
    /// {
    ///     ICurrentUser user = sp.GetRequiredService&lt;ICurrentUser&gt;();
    ///     return user.IsInRole("Admin") ? null : row =&gt; row.SalesPersonId == user.Id;
    /// })
    /// </code>
    /// </example>
    public CanReportingBuilder AddRowFilter<T>(Func<IServiceProvider, System.Linq.Expressions.Expression<Func<T, bool>>?> filter)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(filter);
        Services.AddSingleton(new ReportRowFilter<T>(null, filter));
        return this;
    }

    /// <summary>Yalnızca <paramref name="source"/> kaynağına satır düzeyi güvenlik süzgeci.</summary>
    public CanReportingBuilder AddRowFilter<T>(string source, Func<IServiceProvider, System.Linq.Expressions.Expression<Func<T, bool>>?> filter)
        where T : class
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(filter);
        Services.AddSingleton(new ReportRowFilter<T>(source, filter));
        return this;
    }

    /// <summary>Kendi veri kaynağın (API, saklı yordam, dosya ...).</summary>
    public CanReportingBuilder AddSource(IReportDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        Services.AddSingleton(source);
        return this;
    }

    /// <summary>
    /// Satırları her çalıştırmada kancadan alan kaynak (parametrelere göre veri: servis, API …). Satır dizileri
    /// <paramref name="fields"/> sırasında; filtreler ve özetler bellekte.
    /// </summary>
    /// <example>
    /// <code>
    /// .AddRowsSource("kur", [new("doviz", ReportDataType.String), new("alis", ReportDataType.Number)], async (ctx, ct) =&gt;
    ///     (await ctx.Services.GetRequiredService&lt;IKurServisi&gt;().GetirAsync((DateTime?)ctx.Parameters["tarih"], ct))
    ///         .Select(k =&gt; new object?[] { k.Doviz, k.Alis }))
    /// </code>
    /// </example>
    public CanReportingBuilder AddRowsSource(
        string name, IReadOnlyList<ReportField> fields, Func<ReportSourceContext, CancellationToken, Task<IEnumerable<object?[]>>> rows, Action<ReportSourceOptions>? configure = null) =>
        AddSource(new RowsReportSource(name, fields, rows, Configure(configure)));

    /// <summary>Nesnelerden kaynak (her çalıştırmada kancadan): özellikler alan olur, nesne koleksiyonları iç içe alan.</summary>
    public CanReportingBuilder AddObjectSource<T>(string name, Func<ReportSourceContext, CancellationToken, Task<IEnumerable<T>>> items, Action<ReportSourceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(items);
        return AddSource(new RowsReportSource(name, ReportDataSet.From(Array.Empty<T>()).Fields, async (context, cancellationToken) =>
            ReportDataSet.From(await items(context, cancellationToken).ConfigureAwait(false)).Rows, Configure(configure)));
    }

    /// <summary>
    /// JSON kaynağı: belge kancadan (her çalıştırmada; adres parametrelerden kurulabilir), satırlar <paramref name="rowsPath"/>
    /// dizisinden, alanlar iç içe yollarla.
    /// </summary>
    public CanReportingBuilder AddJsonSource(
        string name, IReadOnlyList<ReportJsonField> fields, Func<ReportSourceContext, CancellationToken, Task<Stream>> json, string? rowsPath = null,
        Action<ReportSourceOptions>? configure = null) =>
        AddSource(new JsonReportSource(name, fields, json, rowsPath, Configure(configure)));

    /// <summary>JSON metninden kaynak (sabit veri, örnek, test).</summary>
    public CanReportingBuilder AddJsonText(string name, IReadOnlyList<ReportJsonField> fields, string json, string? rowsPath = null, Action<ReportSourceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(json);
        return AddJsonSource(name, fields, (_, _) => Task.FromResult<Stream>(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json))), rowsPath, configure);
    }

    /// <summary>
    /// Excel (.xlsx) dosyasından kaynak: ilk satır başlık (alan adları camelCase), tipler hücrelerden; alanlar kayıtta dosyadan
    /// çıkarılır, satırlar her çalıştırmada okunur.
    /// </summary>
    /// <param name="name">Kaynağın adı.</param>
    /// <param name="path">Dosya yolu.</param>
    /// <param name="sheet">Çalışma sayfası adı; boşsa ilk sayfa.</param>
    /// <param name="configure">Başlık, yetki, alan başlıkları.</param>
    public CanReportingBuilder AddExcelFile(string name, string path, string? sheet = null, Action<ReportSourceOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return AddSource(new ExcelReportSource(name, () => File.OpenRead(path), sheet, Configure(configure)));
    }

    /// <summary>JSON dosyasından kaynak (her çalıştırmada okunur).</summary>
    public CanReportingBuilder AddJsonFile(string name, IReadOnlyList<ReportJsonField> fields, string path, string? rowsPath = null, Action<ReportSourceOptions>? configure = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        return AddJsonSource(name, fields, (_, _) => Task.FromResult<Stream>(File.OpenRead(path)), rowsPath, configure);
    }

    /// <summary>
    /// HTTP'den JSON kaynağı: adres parametrelerden kurulur (<paramref name="url"/>), istemci isteğin servislerinden
    /// (<paramref name="client"/>; ör. <c>IHttpClientFactory</c> ile adlı istemci, kimlik doğrulama başlıklarıyla).
    /// </summary>
    public CanReportingBuilder AddJsonHttp(
        string name, IReadOnlyList<ReportJsonField> fields, Func<IServiceProvider, HttpClient> client, Func<ReportSourceContext, string> url, string? rowsPath = null,
        Action<ReportSourceOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(url);
        return AddJsonSource(name, fields, async (context, cancellationToken) =>
        {
            HttpResponseMessage response = await client(context.Services).GetAsync(new Uri(url(context), UriKind.RelativeOrAbsolute), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                throw new ReportDefinitionException(ReportText.Format("'{0}' kaynağı okunamadı: HTTP {1}.", name, (int)response.StatusCode));
            }

            return await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        }, rowsPath, configure);
    }

    /// <summary>
    /// SQL kaynağı (ADO.NET): sorgu koddan, raporun parametreleri <c>@ad</c> komut parametresi olarak bağlanır.
    /// Bağlantı isteğin servislerinden (ör. <c>sp =&gt; new SqlConnection(cs)</c> ya da DbContext'in bağlantısı).
    /// </summary>
    /// <example>
    /// <code>
    /// .AddSqlSource("bakiye", [new("hesap", ReportDataType.String), new("tutar", ReportDataType.Number)],
    ///     sp =&gt; new NpgsqlConnection(sp.GetRequiredService&lt;IConfiguration&gt;().GetConnectionString("Rapor")),
    ///     "SELECT hesap, tutar FROM bakiye WHERE tarih &lt;= @tarih")
    /// </code>
    /// </example>
    public CanReportingBuilder AddSqlSource(
        string name, IReadOnlyList<ReportField> fields, Func<IServiceProvider, System.Data.Common.DbConnection> connection, string sql,
        Action<ReportSourceOptions>? configure = null, int? commandTimeout = null) =>
        AddSource(new SqlReportSource(name, fields, connection, sql, Configure(configure), commandTimeout));

    /// <summary>
    /// SQL kaynağı, bağlantı adıyla (DevExpress'teki kayıtlı bağlantı / ConnectionName): bağlantı dizesi
    /// <see cref="IReportConnectionStrings"/>'ten okunur (<see cref="AddConnectionStrings"/>; parola kodda ve raporda yok),
    /// bağlantı sağlayıcının fabrikasıyla açılır.
    /// </summary>
    /// <example>
    /// <code>
    /// .AddConnectionStrings(ad =&gt; configuration.GetConnectionString(ad))
    /// .AddSqlSource("siparisler", alanlar, SqlClientFactory.Instance, "Satis", "SELECT * FROM Siparisler WHERE Tarih &gt;= @baslangic")
    /// </code>
    /// </example>
    public CanReportingBuilder AddSqlSource(
        string name, IReadOnlyList<ReportField> fields, System.Data.Common.DbProviderFactory factory, string connectionName, string sql,
        Action<ReportSourceOptions>? configure = null, int? commandTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(factory);
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionName);
        return AddSqlSource(name, fields, services =>
        {
            string connectionString = services.GetService<IReportConnectionStrings>()?.Get(connectionName)
                ?? throw new ReportDefinitionException(ReportText.Format("'{0}' bağlantısı tanımlı değil (AddConnectionStrings).", connectionName));
            System.Data.Common.DbConnection connection = factory.CreateConnection()
                ?? throw new ReportDefinitionException(ReportText.Format("'{0}' bağlantısı açılamadı.", connectionName));
            connection.ConnectionString = connectionString;
            return connection;
        }, sql, configure, commandTimeout);
    }

    /// <summary>Bağlantı adı → bağlantı dizesi (ör. <c>IConfiguration.GetConnectionString</c>); SQL kaynakları adla kullanır.</summary>
    public CanReportingBuilder AddConnectionStrings(Func<string, string?> lookup)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        Services.AddSingleton<IReportConnectionStrings>(new DelegateConnectionStrings(lookup));
        return this;
    }

    private sealed class DelegateConnectionStrings(Func<string, string?> lookup) : IReportConnectionStrings
    {
        public string? Get(string name) => lookup(name);
    }

    /// <summary>
    /// Türetilmiş (adlı) sorgu: <paramref name="baseSource"/> kaynağının üstüne sabit filtreler ve hesaplanmış alanlar.
    /// </summary>
    /// <example>
    /// <code>
    /// .AddDerivedSource("aktifMusteriler", "musteriler", filters: [new ReportFilter("aktif", FilterOperator.Equal, [true])])
    /// </code>
    /// </example>
    public CanReportingBuilder AddDerivedSource(
        string name, string baseSource, IReadOnlyList<ReportFilter>? filters = null, IReadOnlyList<ReportCalculatedField>? calculated = null,
        string? caption = null, string? permission = null)
    {
        // Temel kaynak çalışırken kayıtlı kaynaklardan bulunur (kayıt sırası önemli değil).
        IReportDataSource[]? all = null;
        DerivedReportSource? self = null;
        IServiceCollection services = Services;
        self = new DerivedReportSource(name, baseSource, n =>
        {
            all ??= services.Where(d => d.ServiceType == typeof(IReportDataSource) && d.ImplementationInstance is IReportDataSource)
                .Select(d => (IReportDataSource)d.ImplementationInstance!).ToArray();
            return all.FirstOrDefault(s => !ReferenceEquals(s, self) && string.Equals(s.Name, n, StringComparison.OrdinalIgnoreCase));
        }, filters, calculated, caption, permission);
        return AddSource(self);
    }

    private static ReportSourceOptions Configure(Action<ReportSourceOptions>? configure)
    {
        var options = new ReportSourceOptions();
        configure?.Invoke(options);
        return options;
    }
}

public static class ReportingServiceCollectionExtensions
{
    /// <summary>Raporlama: <see cref="IReportService"/> ve veri kaynakları.</summary>
    public static CanReportingBuilder AddCanReporting(this IServiceCollection services, Action<CanReportingOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = services.FirstOrDefault(d => d.ServiceType == typeof(CanReportingOptions))?.ImplementationInstance as CanReportingOptions;
        if (options is null)
        {
            options = new CanReportingOptions();
            services.AddSingleton(options);
        }

        configure?.Invoke(options);
        services.TryAddSingleton<ISavedReportStore, InMemorySavedReportStore>(); // EF deposu bunu değiştirir
        services.TryAddScoped<IReportService>(sp => new ReportService(
            sp.GetServices<IReportDataSource>(),
            sp.GetRequiredService<CanReportingOptions>(),
            sp,
            sp.GetService<TimeProvider>(),
            sp.GetService<ILogger<ReportService>>()));
        return new CanReportingBuilder(services, options);
    }
}

/// <summary>Bağlantı adlarının bağlantı dizeleri (yapılandırmadan, kasadan …); rapor ve kod bağlantı dizesini görmez.</summary>
public interface IReportConnectionStrings
{
    /// <summary>Adın bağlantı dizesi; yoksa boş.</summary>
    string? Get(string name);
}
