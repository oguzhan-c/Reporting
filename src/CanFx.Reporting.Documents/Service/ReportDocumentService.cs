// Service/ReportDocumentService.cs: IReportDocumentService, rapor kitaplığı (gömülü .cfxreport) ve DI kaydı.
using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace CanFx.Reporting.Documents;

/// <summary>Belge raporlarını çalıştırır: satırlar <see cref="IReportService"/>'ten (yetki, parametreler, filtreler), sayfalar motordan.</summary>
public interface IReportDocumentService
{
    /// <summary>Kayıtlı raporlar (gömülü <c>.cfxreport</c> dosyaları ve kodla eklenenler).</summary>
    IReadOnlyList<ReportDocument> Documents { get; }

    /// <summary>Adı verilen kayıtlı rapor (büyük/küçük harf duyarsız); yoksa <see langword="null"/>.</summary>
    ReportDocument? Find(string name);

    /// <summary>Raporların yazı tipleri (<c>AddFonts</c>); dışa aktarırken PDF'e gömülür.</summary>
    ReportFontCollection Fonts { get; }

    /// <summary>Raporu çalıştırıp sayfalar.</summary>
    /// <exception cref="ReportDefinitionException">Rapor ya da parametre değeri geçersiz.</exception>
    /// <exception cref="ReportAccessDeniedException">Kayıtlı politika kaynağa izin vermedi.</exception>
    /// <param name="document">Rapor.</param>
    /// <param name="parameters">Parametre değerleri.</param>
    /// <param name="culture">Basılacak dil ve kültür; boşsa raporun kültürü, o da boşsa <see cref="CanReportingOptions.Culture"/> ya da isteğin kültürü.</param>
    /// <param name="cancellationToken">İptal.</param>
    Task<PrintedDocument> RenderAsync(ReportDocument document, IReadOnlyDictionary<string, object?>? parameters = null, CultureInfo? culture = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Raporu <paramref name="context"/> adına çalıştırır: alt raporlar tenant'ın saklanan raporlarından da bulunur,
    /// önbellek (<c>AddDocumentCache</c>) kayıtlıysa sonuç tenant + kullanıcı + parametrelere göre saklanır.
    /// </summary>
    Task<PrintedDocument> RenderAsync(
        ReportDocument document, IReadOnlyDictionary<string, object?>? parameters, CultureInfo? culture, ReportRenderContext? context, CancellationToken cancellationToken = default);

    /// <summary>
    /// <see cref="RenderAsync(ReportDocument, IReadOnlyDictionary{string, object?}?, CultureInfo?, ReportRenderContext?, CancellationToken)"/> gibi;
    /// sayfalama ilerlemesi <paramref name="progress"/>'e bildirilir (önbellekten gelirse bildirim yok).
    /// </summary>
    Task<PrintedDocument> RenderAsync(
        ReportDocument document, IReadOnlyDictionary<string, object?>? parameters, CultureInfo? culture, ReportRenderContext? context,
        IProgress<ReportRenderProgress>? progress, CancellationToken cancellationToken = default) =>
        RenderAsync(document, parameters, culture, context, cancellationToken);

    /// <summary>Gömülü raporlar + tenant'ın saklanan raporları (aynı adda saklanan geçerli).</summary>
    Task<IReadOnlyList<ReportDocument>> ListAsync(ReportRenderContext? context = null, CancellationToken cancellationToken = default);

    /// <summary>Rapor: önce tenant'ın saklananı, sonra gömülü; yoksa <see langword="null"/>.</summary>
    /// <exception cref="ReportDefinitionException">Saklanan raporun içeriği okunamadı.</exception>
    Task<ReportDocument?> FindAsync(string name, ReportRenderContext? context = null, CancellationToken cancellationToken = default);

    /// <summary>Saklanan raporlar (yoksa yalnızca gömülüler); web tasarımcısı ve <c>PUT /documents/{name}</c>.</summary>
    IReportDocumentStore? Store { get; }

    /// <summary>Parametre olayları kayıtlı (<see cref="IReportParameterEvents"/>): form değer değişince sunucuya sorar.</summary>
    bool HasParameterEvents => false;

    /// <summary>
    /// Temel raporlarla birleştirilmiş rapor (<see cref="ReportDocument.BaseReport"/>; temel raporlar tenant'ın saklananlarından
    /// ve gömülülerden bulunur); temel yoksa kendisi. Basarken kendiliğinden uygulanır.
    /// </summary>
    /// <exception cref="ReportDefinitionException">Temel rapor yok ya da kalıtım döngülü.</exception>
    Task<ReportDocument> InheritAsync(ReportDocument document, ReportRenderContext? context = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(document);

    /// <summary>Formda gösterilecek parametreler (<see cref="IReportParameterEvents.BeforeShowAsync"/> uygulanmış).</summary>
    Task<IReadOnlyList<ReportParameter>> ShowParametersAsync(ReportDocument document, ReportRenderContext? context = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportParameter>>(document.Parameters);

    /// <summary>Formda <paramref name="parameter"/> değişti: yeni değerler ve tanımlar (<see cref="IReportParameterEvents.ValueChangedAsync"/>).</summary>
    Task<ReportParameterChange> ParameterChangedAsync(
        ReportDocument document, string parameter, IReadOnlyDictionary<string, object?> values, ReportRenderContext? context = null, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ReportParameterChange(values, document.Parameters));
}

/// <summary>Kayıtlı belge raporları (uygulama açılırken yüklenir).</summary>
public sealed class ReportDocumentLibrary
{
    private readonly Dictionary<string, ReportDocument> _documents = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ReportStyleSheet> _styleSheets = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ReportDocument> Documents => _documents.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public ReportDocument? Find(string name) => _documents.GetValueOrDefault(name);

    /// <summary>Kayıtlı stil sayfaları.</summary>
    public IReadOnlyList<ReportStyleSheet> StyleSheets => _styleSheets.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Adı verilen stil sayfası; yoksa <see langword="null"/>.</summary>
    public ReportStyleSheet? FindStyleSheet(string name) => _styleSheets.GetValueOrDefault(name);

    /// <summary>Stil sayfası ekler; adı yoksa ya da aynı ad varsa hata.</summary>
    public void AddStyleSheet(ReportStyleSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        if (string.IsNullOrWhiteSpace(sheet.Name))
            throw new ArgumentException(ReportText.Get("Stil sayfasının adı (Name) boş."), nameof(sheet));
        if (!_styleSheets.TryAdd(sheet.Name, sheet))
            throw new ArgumentException(ReportText.Format("'{0}' adlı stil sayfası zaten kayıtlı.", sheet.Name), nameof(sheet));
    }

    /// <summary>Raporu ekler; adı yoksa hata, aynı ad ikinci kez eklenirse hata.</summary>
    public void Add(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(document.Name))
            throw new ArgumentException(ReportText.Get("Raporun adı (Name) boş."), nameof(document));
        if (!_documents.TryAdd(document.Name, document))
            throw new ArgumentException(ReportText.Format("'{0}' adlı rapor zaten kayıtlı.", document.Name), nameof(document));
    }

    /// <summary>
    /// Assembly'ye gömülü <c>*.cfxreport</c> dosyalarını yükler. Adı dosyada yoksa dosya adı kullanılır
    /// (<c>Reports/Fatura.cfxreport</c> → <c>Fatura</c>).
    /// </summary>
    /// <exception cref="ReportDefinitionException">Dosyalardan biri okunamadı (hangisi olduğu mesajda).</exception>
    public void AddEmbedded(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(ReportStyleSheet.Extension, StringComparison.OrdinalIgnoreCase)))
        {
            using Stream sheetStream = assembly.GetManifestResourceStream(resource)!;
            using var sheetReader = new StreamReader(sheetStream);
            ReportStyleSheet sheet;
            try
            {
                sheet = ReportStyleSheet.Deserialize(sheetReader.ReadToEnd());
            }
            catch (ReportDefinitionException ex)
            {
                throw new ReportDefinitionException($"'{resource}': {ex.Message}", ex);
            }

            if (string.IsNullOrWhiteSpace(sheet.Name))
            {
                string withoutExtension = resource[..^ReportStyleSheet.Extension.Length];
                sheet = sheet with { Name = withoutExtension[(withoutExtension.LastIndexOf('.') + 1)..] };
            }

            AddStyleSheet(sheet);
        }

        foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(ReportDocumentJson.Extension, StringComparison.OrdinalIgnoreCase)))
        {
            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            ReportDocument document;
            try
            {
                document = ReportDocumentJson.Deserialize(reader.ReadToEnd());
            }
            catch (ReportDefinitionException ex)
            {
                throw new ReportDefinitionException($"'{resource}': {ex.Message}", ex);
            }

            if (string.IsNullOrWhiteSpace(document.Name))
            {
                // Kaynak adı: Kök.Reports.Fatura.cfxreport → Fatura
                string withoutExtension = resource[..^ReportDocumentJson.Extension.Length];
                document.Name = withoutExtension[(withoutExtension.LastIndexOf('.') + 1)..];
            }

            Add(document);
        }
    }
}

internal sealed class ReportDocumentService(
    IReportService reports,
    ReportDocumentLibrary library,
    TimeProvider? timeProvider = null,
    ReportFontCollection? fonts = null,
    IReportDocumentStore? store = null,
    IReportSnapshotCache? cache = null,
    ReportDocumentCacheOptions? cacheOptions = null,
    IEnumerable<IReportDocumentResolver>? resolvers = null,
    IEnumerable<IReportDocumentEvents>? events = null,
    ILogger<ReportDocumentService>? logger = null,
    IReportFontLibrary? fontLibrary = null,
    IEnumerable<IReportParameterEvents>? parameterEvents = null) : IReportDocumentService
{
    private readonly IReportDocumentEvents[] _events = events?.ToArray() ?? [];
    private readonly IReportParameterEvents[] _parameterEvents = parameterEvents?.ToArray() ?? [];

    public bool HasParameterEvents => _parameterEvents.Length > 0;

    public async Task<ReportDocument> InheritAsync(ReportDocument document, ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (string.IsNullOrWhiteSpace(document.BaseReport))
            return document;
        var found = new Dictionary<string, ReportDocument?>(StringComparer.OrdinalIgnoreCase);
        string? next = document.BaseReport;
        for (int depth = 0; next is { Length: > 0 } && depth <= ReportDocumentInheritance.MaxDepth && !found.ContainsKey(next); depth++)
        {
            ReportDocument? baseDocument = await FindAsync(next, context, cancellationToken).ConfigureAwait(false);
            found[next] = baseDocument;
            next = baseDocument?.BaseReport;
        }

        return ReportDocumentInheritance.Resolve(document, name => found.GetValueOrDefault(name));
    }

    public async Task<IReadOnlyList<ReportParameter>> ShowParametersAsync(ReportDocument document, ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        document = await InheritAsync(document, context, cancellationToken).ConfigureAwait(false);
        if (_parameterEvents.Length == 0)
            return document.Parameters;
        var showing = new ReportParametersShowingEvent(document, context);
        foreach (IReportParameterEvents handler in _parameterEvents)
            await handler.BeforeShowAsync(showing, cancellationToken).ConfigureAwait(false);
        return showing.Parameters;
    }

    public async Task<ReportParameterChange> ParameterChangedAsync(
        ReportDocument document, string parameter, IReadOnlyDictionary<string, object?> values, ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(values);
        document = await InheritAsync(document, context, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<ReportParameter> shown = await ShowParametersAsync(document, context, cancellationToken).ConfigureAwait(false);
        if (_parameterEvents.Length == 0)
            return new ReportParameterChange(values, shown);
        var changed = new ReportParameterChangedEvent(document, parameter, values, shown, context);
        foreach (IReportParameterEvents handler in _parameterEvents)
            await handler.ValueChangedAsync(changed, cancellationToken).ConfigureAwait(false);
        return new ReportParameterChange(changed.Values, changed.Parameters);
    }

    // İz günlüğü (DevExpress'teki "Start / Stop: document creation"): süre, sayfa ve satır sayısı.
    private static readonly Action<ILogger, string, int, int, long, Exception?> Rendered = LoggerMessage.Define<string, int, int, long>(
        LogLevel.Information, new EventId(2101, "ReportRendered"), "Rapor üretildi: {Report}, {Pages} sayfa, {Rows} satır, {Elapsed} ms");

    private static readonly Action<ILogger, string, Exception?> Failed = LoggerMessage.Define<string>(
        LogLevel.Error, new EventId(2102, "ReportFailed"), "Rapor üretilemedi: {Report}");

    public IReadOnlyList<ReportDocument> Documents => library.Documents;

    public ReportFontCollection Fonts { get; } = fonts ?? ReportFontCollection.None;

    public IReportDocumentStore? Store => store;

    public ReportDocument? Find(string name) => library.Find(name);

    public async Task<IReadOnlyList<ReportDocument>> ListAsync(ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, ReportDocument>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportDocument document in library.Documents.Where(d => d.Name is { Length: > 0 }))
            result[document.Name!] = document;
        foreach (ReportDocument document in await StoredAsync(context, cancellationToken).ConfigureAwait(false))
            result[document.Name!] = document;
        return result.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<ReportDocument?> FindAsync(string name, ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        // Adres: ad ve argümanlar ("Fatura?tip=ozet"); önce kayıtlı çözücüler.
        ReportDocumentAddress address = ReportDocumentAddress.Parse(name);
        foreach (IReportDocumentResolver resolver in resolvers ?? [])
        {
            if (await resolver.ResolveAsync(address, context, cancellationToken).ConfigureAwait(false) is { } resolved)
                return resolved;
        }

        if (store is not null && await store.FindAsync(context?.TenantId, address.Name, cancellationToken).ConfigureAwait(false) is { } stored)
            return Read(stored);
        return library.Find(address.Name);
    }

    public Task<PrintedDocument> RenderAsync(ReportDocument document, IReadOnlyDictionary<string, object?>? parameters = null, CultureInfo? culture = null, CancellationToken cancellationToken = default) =>
        RenderAsync(document, parameters, culture, null, cancellationToken);

    public Task<PrintedDocument> RenderAsync(
        ReportDocument document, IReadOnlyDictionary<string, object?>? parameters, CultureInfo? culture, ReportRenderContext? context, CancellationToken cancellationToken = default) =>
        RenderAsync(document, parameters, culture, context, null, cancellationToken);

    public async Task<PrintedDocument> RenderAsync(
        ReportDocument document, IReadOnlyDictionary<string, object?>? parameters, CultureInfo? culture, ReportRenderContext? context,
        IProgress<ReportRenderProgress>? progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        document = (await InheritAsync(document, context, cancellationToken).ConfigureAwait(false)).WithStyleSheet(library.FindStyleSheet);

        // Önbellek: yalnızca kimin adına çalıştığı biliniyorsa (anahtarda tenant ve kullanıcı var).
        string? key = null;
        if (cache is not null && context is not null && document.Name is { Length: > 0 })
        {
            key = ReportSnapshotKey.For(document, document.StoredVersion, parameters, culture, context);
            if (await cache.GetAsync(key, cancellationToken).ConfigureAwait(false) is { } cached)
                return cached;
        }

        // Görüntüleyicinin durumu ($sort, $expand) parametre değildir: ayrılır (önbellek anahtarında kalır).
        (IReadOnlyDictionary<string, object?>? values, ReportInteraction interaction) = ReportInteraction.Split(parameters);

        // Parametre olayları: değerler değiştirilebilir, hata varsa rapor üretilmez.
        if (_parameterEvents.Length > 0)
        {
            var submitting = new ReportParametersSubmittingEvent(document, values ?? new Dictionary<string, object?>(), context);
            foreach (IReportParameterEvents handler in _parameterEvents)
                await handler.SubmitAsync(submitting, cancellationToken).ConfigureAwait(false);
            if (submitting.Errors.Count > 0)
                throw new ReportDefinitionException(ReportText.Get("Parametreler geçersiz.")) { Errors = submitting.Errors };
            values = submitting.Values;
        }
        long started = (timeProvider ?? TimeProvider.System).GetTimestamp();
        PrintedDocument printed;
        try
        {
            foreach (IReportDocumentEvents handler in _events)
                await handler.BeforeRenderAsync(new ReportRenderingEvent(document, values, context), cancellationToken).ConfigureAwait(false);
            printed = await RenderCoreAsync(interaction.ApplySort(document), values, culture, context, interaction, progress, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            if (logger is not null)
                Failed(logger, document.Name ?? document.Title ?? "?", e);
            foreach (IReportDocumentEvents handler in _events)
                await handler.OnErrorAsync(new ReportRenderErrorEvent(document, e, context), cancellationToken).ConfigureAwait(false);
            throw;
        }

        TimeSpan elapsed = (timeProvider ?? TimeProvider.System).GetElapsedTime(started);
        if (logger is not null)
            Rendered(logger, document.Name ?? document.Title ?? "?", printed.Pages.Count, printed.RowCount, (long)elapsed.TotalMilliseconds, null);
        foreach (IReportDocumentEvents handler in _events)
            await handler.AfterRenderAsync(new ReportRenderedEvent(document, printed, elapsed, context), cancellationToken).ConfigureAwait(false);
        if (key is not null)
            await cache!.SetAsync(key, printed, (cacheOptions ?? new ReportDocumentCacheOptions()).Duration, cancellationToken).ConfigureAwait(false);
        return printed;
    }

    private async Task<PrintedDocument> RenderCoreAsync(
        ReportDocument document, IReadOnlyDictionary<string, object?>? parameters, CultureInfo? culture, ReportRenderContext? context, ReportInteraction interaction,
        IProgress<ReportRenderProgress>? progress, CancellationToken cancellationToken)
    {
        CanReportingOptions options = reports.Options;
        IReportDataSource source = (string.IsNullOrWhiteSpace(document.DataSource) ? null : reports.Find(document.DataSource))
            ?? throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı yok.", document.DataSource));

        // Alt raporlar adıyla: önce tenant'ın saklanan raporları, sonra gömülüler.
        Dictionary<string, ReportDocument> stored = (await StoredAsync(context, cancellationToken).ConfigureAwait(false))
            .ToDictionary(d => d.Name!, StringComparer.OrdinalIgnoreCase);
        ReportDocument? Resolve(string name) => stored.GetValueOrDefault(name) ?? library.Find(name);

        // Alt raporların kaynakları: her biri bir kez okunur (yetki denetimiyle), ana satırlara göre motorda süzülür.
        var sources = new ReportDocumentSources
        {
            Reports = Resolve, StyleSheets = library.FindStyleSheet, Interaction = interaction, Progress = progress, Cancellation = cancellationToken,
            BeforePrint = _events.Length == 0 ? null : e =>
            {
                foreach (IReportDocumentEvents handler in _events)
                    handler.BeforePrint(e);
            },
        };
        var sourceFields = new Dictionary<string, IReadOnlyList<ReportField>>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in ReportDocumentSources.Subreports(document, Resolve).Select(s => s.DataSource).OfType<string>().Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IReportDataSource subSource = reports.Find(name) ?? throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı yok.", name));
            sourceFields[name] = subSource.Fields;
        }

        // Anlam katmanı: raporda [ad] olarak geçen metrikler alan gibi görünür, satırlarda hesaplanmış alan olarak gelir.
        IReadOnlyList<ReportMetric> metrics = ReportSemantics.Referenced(source, ReportDocumentJson.Serialize(document))
            .Where(m => !source.Fields.Any(f => string.Equals(f.Name, m.Name, StringComparison.OrdinalIgnoreCase))
                && !document.CalculatedFields.Any(c => string.Equals(c.Name, m.Name, StringComparison.OrdinalIgnoreCase)))
            .ToArray();
        IReadOnlyList<ReportField> fields = metrics.Count == 0
            ? source.Fields
            : [.. source.Fields, .. metrics.Select(m => new ReportField(m.Name, m.Type) { Caption = m.Caption, Format = m.Format })];

        ReportDocumentJson.EnsureValid(document, fields, options.ExpressionLimits, options.Functions, sourceFields, Resolve);
        foreach (string name in sourceFields.Keys)
            sources.Data[name] = (await reports.ReadRowsAsync(new ReportDefinition { DataSource = name }, null, cancellationToken).ConfigureAwait(false)).Data;

        // Raporun (ve alt raporlarının) seçtiği, henüz inmemiş yazı tipleri (Google Fonts): en çok RenderTimeout beklenir.
        if (fontLibrary is not null)
            await fontLibrary.EnsureAsync([document, .. ReportDocumentSources.Subreports(document, Resolve)], cancellationToken).ConfigureAwait(false);

        ReportDefinition definition = document.ToDefinition();
        if (metrics.Count > 0) // ToDefinition listeleri paylaşır: raporun kendi listesi değişmesin
            definition.CalculatedFields = [.. metrics.Select(m => new ReportCalculatedField(m.Name, m.Expression) { Caption = m.Caption }), .. definition.CalculatedFields];
        ReportRows rows = await reports.ReadRowsAsync(definition, parameters, cancellationToken).ConfigureAwait(false);
        var engine = new ReportDocumentEngine(new ReportEngineOptions
        {
            Culture = options.Culture ?? CultureInfo.CurrentCulture,
            TimeProvider = timeProvider ?? TimeProvider.System,
            MaxCells = options.MaxCells,
            NullLabel = options.NullLabel,
            OthersLabel = options.OthersLabel,
            GrandTotalLabel = options.GrandTotalLabel,
            TrueLabel = options.TrueLabel,
            FalseLabel = options.FalseLabel,
            ExpressionLimits = options.ExpressionLimits,
            Functions = options.Functions,
        }, Fonts);
        return engine.RenderFiltered(document, rows.Data, rows.Parameters, culture, sources);
    }

    /// <summary>Tenant'ın saklanan raporları (aynı ad: tenant'ınki host'unkinin önünde); okunamayanlar atlanır.</summary>
    private async Task<IReadOnlyList<ReportDocument>> StoredAsync(ReportRenderContext? context, CancellationToken cancellationToken)
    {
        if (store is null)
            return [];
        var result = new Dictionary<string, ReportDocument>(StringComparer.OrdinalIgnoreCase);
        foreach (StoredReportDocument stored in await store.ListAsync(context?.TenantId, cancellationToken).ConfigureAwait(false))
        {
            if (result.ContainsKey(stored.Name))
                continue;
            try
            {
                result[stored.Name] = Read(stored);
            }
            catch (ReportDefinitionException)
            {
                // bozuk kayıt listelenmez; açılmak istenirse FindAsync hatayı gösterir
            }
        }

        return result.Values.ToArray();
    }

    private static ReportDocument Read(StoredReportDocument stored)
    {
        ReportDocument document = stored.Read();
        document.StoredVersion = Math.Max(1, stored.Version);
        return document;
    }
}

public static class ReportDocumentServiceCollectionExtensions
{
    /// <summary>
    /// Belge raporları: <see cref="IReportDocumentService"/> ve verilen assembly'lere gömülü <c>.cfxreport</c> dosyaları.
    /// Proje dosyasında: <c>&lt;EmbeddedResource Include="Reports\**\*.cfxreport" /&gt;</c> (stil sayfaları <c>*.cfxstyles</c>).
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddCanReporting()
    ///     .AddSource("orders", sp =&gt; sp.GetRequiredService&lt;AppDbContext&gt;().OrderLines.AsNoTracking())
    ///     .AddDocuments(typeof(Program).Assembly);
    /// </code>
    /// </example>
    public static CanReportingBuilder AddDocuments(this CanReportingBuilder builder, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ReportDocumentLibrary library = Library(builder.Services);
        foreach (Assembly assembly in assemblies)
            library.AddEmbedded(assembly);
        builder.AddTemplates(assemblies); // hazır şablonlar ve assembly'lerdeki .cfxtemplate dosyaları
        return builder;
    }

    /// <summary>Raporların TrueType yazı tipleri (<see cref="ReportDocument.Font"/>): metin bu ölçülerle kaydırılır, PDF'e gömülür.</summary>
    public static CanReportingBuilder AddFonts(this CanReportingBuilder builder, ReportFontCollection fonts)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(fonts);
        builder.Services.AddSingleton(fonts);
        return builder;
    }

    /// <summary>
    /// Google Fonts: tasarımcı bütün kataloğu sunar (<see cref="IReportFontLibrary.CatalogAsync"/>, <c>GET /fonts</c>);
    /// seçilen aile arka planda iner (önbellek klasörüne, lisans dosyasıyla) ve raporlara eklenir. Rapor kaydedilince ya da
    /// basılırken kullandığı eksik aileler kendiliğinden indirilir; uygulama yeniden başlayınca önbellekten okunur.
    /// <c>AddFonts</c> ile verilen yazı tipleri de kullanılmaya devam eder.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddCanReporting()
    ///     .AddDocuments(typeof(Program).Assembly)
    ///     .AddGoogleFonts(o =&gt; o.CacheDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "fonts"));
    /// </code>
    /// </example>
    public static CanReportingBuilder AddGoogleFonts(this CanReportingBuilder builder, Action<GoogleFontsOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new GoogleFontsOptions();
        configure?.Invoke(options);
        // AddFonts sonradan çağrılırsa onun koleksiyonu kullanılır (son kayıt).
        builder.Services.TryAddSingleton(_ => new ReportFontCollection());
        builder.Services.TryAddSingleton<IReportFontLibrary>(sp => new GoogleFontLibrary(
            sp.GetRequiredService<ReportFontCollection>(), options, sp.GetService<ILogger<GoogleFontLibrary>>(), sp.GetService<TimeProvider>()));
        return builder;
    }

    /// <summary>
    /// Basılmış belgelerin önbelleği: aynı rapor, parametre, dil, tenant ve kullanıcı için süre dolana kadar yeniden
    /// çalıştırılmaz (görüntüleyicide sayfa yenileme, dışa aktarma). Varsayılan bellekte; <see cref="IReportSnapshotCache"/>
    /// kaydedilmişse o kullanılır.
    /// </summary>
    public static CanReportingBuilder AddDocumentCache(this CanReportingBuilder builder, Action<ReportDocumentCacheOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new ReportDocumentCacheOptions();
        configure?.Invoke(options);
        builder.Services.AddSingleton(options);
        builder.Services.TryAddSingleton<IReportSnapshotCache>(sp => new InMemoryReportSnapshotCache(options, sp.GetService<TimeProvider>()));
        return builder;
    }

    /// <summary>
    /// Raporların veritabanında da saklanması (tenant'a özel raporlar, gömülüyü özelleştirme). EF Core için
    /// <c>UseEntityFrameworkStore</c> kendisi kaydeder; bu yöntem bellekteki depoyu (test) ekler.
    /// </summary>
    public static CanReportingBuilder AddInMemoryDocumentStore(this CanReportingBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.TryAddSingleton<IReportDocumentStore, InMemoryReportDocumentStore>();
        return builder;
    }

    /// <summary>Stil sayfası ekler (raporlarda <c>"styleSheet": "ad"</c>); gömülü <c>.cfxstyles</c> dosyaları <c>AddDocuments</c> ile yüklenir.</summary>
    public static CanReportingBuilder AddStyleSheet(this CanReportingBuilder builder, ReportStyleSheet sheet)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Library(builder.Services).AddStyleSheet(sheet);
        return builder;
    }

    /// <summary>
    /// Rapor çözücü ekler: adı ve argümanları alıp raporu üretir (ör. <c>"Fatura?tip=ozet"</c>); başka rapor için
    /// <see langword="null"/> döner. Çözücüler kayıtlı raporlardan önce sorulur.
    /// </summary>
    /// <example>
    /// <code>
    /// .AddDocumentResolver((adres, ctx, sp, ct) =&gt; Task.FromResult(adres.Name == "Fatura"
    ///     ? FaturaRaporu.Kur(adres.Arguments.GetValueOrDefault("tip")) : null))
    /// </code>
    /// </example>
    public static CanReportingBuilder AddDocumentResolver(
        this CanReportingBuilder builder, Func<ReportDocumentAddress, ReportRenderContext?, IServiceProvider, CancellationToken, Task<ReportDocument?>> resolve)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ArgumentNullException.ThrowIfNull(resolve);
        Library(builder.Services);
        builder.Services.AddScoped<IReportDocumentResolver>(sp => new DelegateReportDocumentResolver(resolve, sp));
        return builder;
    }

    /// <summary>Kodla kurulmuş belge raporu ekler.</summary>
    public static CanReportingBuilder AddDocument(this CanReportingBuilder builder, ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Library(builder.Services).Add(document);
        return builder;
    }

    private static ReportDocumentLibrary Library(IServiceCollection services)
    {
        if (services.FirstOrDefault(d => d.ServiceType == typeof(ReportDocumentLibrary))?.ImplementationInstance is not ReportDocumentLibrary library)
        {
            library = new ReportDocumentLibrary();
            services.AddSingleton(library);
        }

        services.TryAddScoped<IReportDocumentService>(sp => new ReportDocumentService(
            sp.GetRequiredService<IReportService>(),
            sp.GetRequiredService<ReportDocumentLibrary>(),
            sp.GetService<TimeProvider>(),
            sp.GetService<ReportFontCollection>(),
            sp.GetService<IReportDocumentStore>(),
            sp.GetService<IReportSnapshotCache>(),
            sp.GetService<ReportDocumentCacheOptions>(),
            sp.GetServices<IReportDocumentResolver>(),
            sp.GetServices<IReportDocumentEvents>(),
            sp.GetService<ILogger<ReportDocumentService>>(),
            sp.GetService<IReportFontLibrary>(),
            sp.GetServices<IReportParameterEvents>()));
        return library;
    }
}
