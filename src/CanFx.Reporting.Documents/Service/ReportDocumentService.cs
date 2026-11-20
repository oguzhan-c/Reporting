// Service/ReportDocumentService.cs: IReportDocumentService, rapor kitaplığı (gömülü .cfxreport) ve DI kaydı.
using System.Globalization;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CanFx.Reporting.Documents;

/// <summary>Belge raporlarını çalıştırır: satırlar <see cref="IReportService"/>'ten (yetki, parametreler, filtreler), sayfalar motordan.</summary>
public interface IReportDocumentService
{
    /// <summary>Kayıtlı raporlar (gömülü <c>.cfxreport</c> dosyaları ve kodla eklenenler).</summary>
    IReadOnlyList<ReportDocument> Documents { get; }

    /// <summary>Adı verilen kayıtlı rapor (büyük/küçük harf duyarsız); yoksa <see langword="null"/>.</summary>
    ReportDocument? Find(string name);

    /// <summary>Raporu çalıştırıp sayfalar.</summary>
    /// <exception cref="ReportDefinitionException">Rapor ya da parametre değeri geçersiz.</exception>
    /// <exception cref="ReportAccessDeniedException">Kayıtlı politika kaynağa izin vermedi.</exception>
    /// <param name="document">Rapor.</param>
    /// <param name="parameters">Parametre değerleri.</param>
    /// <param name="culture">Basılacak dil ve kültür; boşsa raporun kültürü, o da boşsa <see cref="CanReportingOptions.Culture"/> ya da isteğin kültürü.</param>
    /// <param name="cancellationToken">İptal.</param>
    Task<PrintedDocument> RenderAsync(ReportDocument document, IReadOnlyDictionary<string, object?>? parameters = null, CultureInfo? culture = null, CancellationToken cancellationToken = default);
}

/// <summary>Kayıtlı belge raporları (uygulama açılırken yüklenir).</summary>
public sealed class ReportDocumentLibrary
{
    private readonly Dictionary<string, ReportDocument> _documents = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ReportDocument> Documents => _documents.Values.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public ReportDocument? Find(string name) => _documents.GetValueOrDefault(name);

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

internal sealed class ReportDocumentService(IReportService reports, ReportDocumentLibrary library, TimeProvider? timeProvider = null) : IReportDocumentService
{
    public IReadOnlyList<ReportDocument> Documents => library.Documents;

    public ReportDocument? Find(string name) => library.Find(name);

    public async Task<PrintedDocument> RenderAsync(ReportDocument document, IReadOnlyDictionary<string, object?>? parameters = null, CultureInfo? culture = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        CanReportingOptions options = reports.Options;
        IReportDataSource source = (string.IsNullOrWhiteSpace(document.DataSource) ? null : reports.Find(document.DataSource))
            ?? throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı yok.", document.DataSource));

        // Alt raporların kaynakları: her biri bir kez okunur (yetki denetimiyle), ana satırlara göre motorda süzülür.
        var sources = new ReportDocumentSources { Reports = library.Find };
        var sourceFields = new Dictionary<string, IReadOnlyList<ReportField>>(StringComparer.OrdinalIgnoreCase);
        foreach (string name in ReportDocumentSources.Subreports(document, library.Find).Select(s => s.DataSource).OfType<string>().Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IReportDataSource subSource = reports.Find(name) ?? throw new ReportDefinitionException(ReportText.Format("'{0}' veri kaynağı yok.", name));
            sourceFields[name] = subSource.Fields;
        }

        ReportDocumentJson.EnsureValid(document, source.Fields, options.ExpressionLimits, options.Functions, sourceFields, library.Find);
        foreach (string name in sourceFields.Keys)
            sources.Data[name] = (await reports.ReadRowsAsync(new ReportDefinition { DataSource = name }, null, cancellationToken).ConfigureAwait(false)).Data;

        ReportRows rows = await reports.ReadRowsAsync(document.ToDefinition(), parameters, cancellationToken).ConfigureAwait(false);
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
        });
        return engine.RenderFiltered(document, rows.Data, rows.Parameters, culture, sources);
    }
}

public static class ReportDocumentServiceCollectionExtensions
{
    /// <summary>
    /// Belge raporları: <see cref="IReportDocumentService"/> ve verilen assembly'lere gömülü <c>.cfxreport</c> dosyaları.
    /// Proje dosyasında: <c>&lt;EmbeddedResource Include="Reports\**\*.cfxreport" /&gt;</c>.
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
            sp.GetRequiredService<IReportService>(), sp.GetRequiredService<ReportDocumentLibrary>(), sp.GetService<TimeProvider>()));
        return library;
    }
}
