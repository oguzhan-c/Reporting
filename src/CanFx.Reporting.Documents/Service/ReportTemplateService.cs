// Service/ReportTemplateService.cs: şablon kitaplığı (gömülü .cfxtemplate), kullanıcı şablonlarının deposu ve DI kaydı.
using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CanFx.Reporting.Documents;

/// <summary>Koda gömülü şablonlar (<c>.cfxtemplate</c>).</summary>
public sealed class ReportTemplateLibrary
{
    private readonly Dictionary<string, ReportTemplate> _templates = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<ReportTemplate> Templates => _templates.Values.OrderBy(t => t.Category).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public ReportTemplate? Find(string name) => _templates.GetValueOrDefault(name);

    public void Add(ReportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (string.IsNullOrWhiteSpace(template.Name))
            throw new ArgumentException(ReportText.Get("Şablonun adı (Name) boş."), nameof(template));
        ReportTemplateJson.EnsureConsistent(template);
        template.BuiltIn = true;
        if (!_templates.TryAdd(template.Name, template))
            throw new ArgumentException(ReportText.Format("'{0}' adlı şablon zaten kayıtlı.", template.Name), nameof(template));
    }

    /// <summary>Assembly'deki gömülü <c>.cfxtemplate</c> dosyalarını ekler (adı yoksa dosya adı kullanılır).</summary>
    public void AddEmbedded(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        foreach (string resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(ReportTemplateJson.Extension, StringComparison.OrdinalIgnoreCase)))
        {
            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            ReportTemplate template;
            try
            {
                template = ReportTemplateJson.Deserialize(reader.ReadToEnd());
            }
            catch (ReportDefinitionException ex)
            {
                throw new ReportDefinitionException($"'{resource}': {ex.Message}", ex) { Errors = ex.Errors };
            }

            if (string.IsNullOrWhiteSpace(template.Name))
            {
                string withoutExtension = resource[..^ReportTemplateJson.Extension.Length];
                template.Name = withoutExtension[(withoutExtension.LastIndexOf('.') + 1)..];
            }

            Add(template);
        }
    }
}

/// <summary>Veritabanında saklanan kullanıcı şablonu (tenant'a özel; gömülü şablonu aynı adla örter).</summary>
public sealed class StoredReportTemplate
{
    public const int NameMaxLength = 128;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string? TenantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string? Category { get; set; }

    /// <summary><c>.cfxtemplate</c> JSON'u.</summary>
    public string Content { get; set; } = "{}";

    public DateTimeOffset UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    public ReportTemplate Read()
    {
        ReportTemplate template = ReportTemplateJson.Deserialize(Content);
        template.Name = Name;
        return template;
    }

    public void Write(ReportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        Title = template.Title;
        Category = template.Category;
        Content = ReportTemplateJson.Serialize(template);
    }
}

public interface IReportTemplateStore
{
    /// <summary>Tenant'ın şablonları ve host'unkiler (<see cref="StoredReportTemplate.TenantId"/> boş olanlar).</summary>
    Task<IReadOnlyList<StoredReportTemplate>> ListAsync(string? tenantId, CancellationToken cancellationToken = default);

    /// <summary>Tenant'ın şablonu; yoksa host'unki.</summary>
    Task<StoredReportTemplate?> FindAsync(string? tenantId, string name, CancellationToken cancellationToken = default);

    /// <summary>Ekler ya da günceller (<see cref="StoredReportTemplate.Id"/>'ye göre).</summary>
    Task SaveAsync(StoredReportTemplate template, CancellationToken cancellationToken = default);

    Task DeleteAsync(StoredReportTemplate template, CancellationToken cancellationToken = default);
}

/// <summary>Bellekte saklanan şablonlar (test, tek süreç).</summary>
public sealed class InMemoryReportTemplateStore : IReportTemplateStore
{
    private readonly ConcurrentDictionary<Guid, StoredReportTemplate> _templates = new();

    public Task<IReadOnlyList<StoredReportTemplate>> ListAsync(string? tenantId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredReportTemplate>>(_templates.Values
            .Where(t => t.TenantId == tenantId || t.TenantId is null)
            .OrderBy(t => t.TenantId is null)
            .ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    public async Task<StoredReportTemplate?> FindAsync(string? tenantId, string name, CancellationToken cancellationToken = default) =>
        (await ListAsync(tenantId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));

    public Task SaveAsync(StoredReportTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        _templates[template.Id] = template;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(StoredReportTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        _templates.TryRemove(template.Id, out _);
        return Task.CompletedTask;
    }
}

/// <summary>Şablon galerisi: gömülü şablonlar ve (varsa) kullanıcı şablonları.</summary>
public interface IReportTemplateService
{
    /// <summary>Kullanıcının kendi şablonu aynı adlı gömülünün önüne geçer.</summary>
    Task<IReadOnlyList<ReportTemplate>> ListAsync(ReportRenderContext? context = null, CancellationToken cancellationToken = default);

    Task<ReportTemplate?> FindAsync(string name, ReportRenderContext? context = null, CancellationToken cancellationToken = default);

    /// <summary>Depo kayıtlıysa kullanıcı şablonlarını saklar; yoksa <see langword="false"/>.</summary>
    bool CanSave { get; }

    /// <exception cref="ReportDefinitionException">Şablon tutarsız ya da depo yok.</exception>
    Task SaveAsync(ReportTemplate template, ReportRenderContext? context, string? updatedBy, TimeProvider clock, CancellationToken cancellationToken = default);

    /// <summary>Tenant'ın kendi şablonunu siler; gömülü ya da başkasının şablonu silinmez (<see langword="false"/>).</summary>
    Task<bool> DeleteAsync(string name, ReportRenderContext? context, CancellationToken cancellationToken = default);
}

internal sealed class ReportTemplateService(ReportTemplateLibrary library, IReportTemplateStore? store = null) : IReportTemplateService
{
    public bool CanSave => store is not null;

    public async Task<IReadOnlyList<ReportTemplate>> ListAsync(ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, ReportTemplate>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportTemplate template in library.Templates)
            result[template.Name] = template;
        if (store is not null)
        {
            // Depo tenant'ınkileri önce verir: aynı adlıda ilki kazanır; saklanan şablon gömülüyü örter.
            var own = new Dictionary<string, ReportTemplate>(StringComparer.OrdinalIgnoreCase);
            foreach (StoredReportTemplate stored in await store.ListAsync(context?.TenantId, cancellationToken).ConfigureAwait(false))
            {
                if (own.ContainsKey(stored.Name))
                    continue;
                try
                {
                    own[stored.Name] = stored.Read();
                }
                catch (ReportDefinitionException)
                {
                    // bozuk kayıt listelenmez
                }
            }

            foreach (KeyValuePair<string, ReportTemplate> pair in own)
                result[pair.Key] = pair.Value;
        }

        return result.Values.OrderBy(t => t.Category).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<ReportTemplate?> FindAsync(string name, ReportRenderContext? context = null, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (store is not null && await store.FindAsync(context?.TenantId, name, cancellationToken).ConfigureAwait(false) is { } stored)
            return stored.Read();
        return library.Find(name);
    }

    public async Task SaveAsync(ReportTemplate template, ReportRenderContext? context, string? updatedBy, TimeProvider clock, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(clock);
        if (store is null)
            throw new ReportDefinitionException(ReportText.Get("Şablon deposu kayıtlı değil."));
        if (string.IsNullOrWhiteSpace(template.Name) || template.Name.Length > StoredReportTemplate.NameMaxLength)
            throw new ReportDefinitionException(ReportText.Format("Şablon adı en fazla {0} karakter olabilir.", StoredReportTemplate.NameMaxLength));
        ReportTemplateJson.EnsureConsistent(template);

        StoredReportTemplate stored = await store.FindAsync(context?.TenantId, template.Name, cancellationToken).ConfigureAwait(false) is { } existing && existing.TenantId == context?.TenantId
            ? existing
            : new StoredReportTemplate { TenantId = context?.TenantId, Name = template.Name };
        stored.Write(template);
        stored.UpdatedAt = clock.GetUtcNow();
        stored.UpdatedBy = updatedBy;
        await store.SaveAsync(stored, cancellationToken).ConfigureAwait(false);
    }

    public async Task<bool> DeleteAsync(string name, ReportRenderContext? context, CancellationToken cancellationToken = default)
    {
        if (store is null
            || await store.FindAsync(context?.TenantId, name, cancellationToken).ConfigureAwait(false) is not { } stored
            || stored.TenantId != context?.TenantId)
        {
            return false;
        }

        await store.DeleteAsync(stored, cancellationToken).ConfigureAwait(false);
        return true;
    }
}

public static class ReportTemplateServiceCollectionExtensions
{
    /// <summary>
    /// Rapor şablonları: kitaplıkla gelen hazır şablonlar (liste, gruplu liste, belge) ve verilen assembly'lere gömülü
    /// <c>.cfxtemplate</c> dosyaları. Proje dosyasında: <c>&lt;EmbeddedResource Include="Templates\**\*.cfxtemplate" /&gt;</c>.
    /// Kullanıcı şablonlarını saklamak için depo gerekir (<c>AddInMemoryTemplateStore</c> ya da EF Core deposu).
    /// </summary>
    public static CanReportingBuilder AddTemplates(this CanReportingBuilder builder, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(builder);
        ReportTemplateLibrary library = Library(builder.Services);
        foreach (Assembly assembly in assemblies)
            library.AddEmbedded(assembly);
        return builder;
    }

    /// <summary>Şablonların bellekte saklanması (test, tek süreç). EF Core için <c>UseEntityFrameworkStore</c> kendisi kaydeder.</summary>
    public static CanReportingBuilder AddInMemoryTemplateStore(this CanReportingBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        Library(builder.Services);
        builder.Services.TryAddSingleton<IReportTemplateStore, InMemoryReportTemplateStore>();
        return builder;
    }

    private static ReportTemplateLibrary Library(IServiceCollection services)
    {
        if (services.FirstOrDefault(d => d.ServiceType == typeof(ReportTemplateLibrary))?.ImplementationInstance is not ReportTemplateLibrary library)
        {
            library = new ReportTemplateLibrary();
            library.AddEmbedded(typeof(ReportTemplateLibrary).Assembly); // kitaplıkla gelen hazır şablonlar
            services.AddSingleton(library);
        }

        services.TryAddScoped<IReportTemplateService>(sp => new ReportTemplateService(
            sp.GetRequiredService<ReportTemplateLibrary>(), sp.GetService<IReportTemplateStore>()));
        return library;
    }
}
