// Service/ReportDocumentStore.cs: veritabanında saklanan belge raporları (tenant'a özel rapor, gömülüyü özelleştirme).
using System.Collections.Concurrent;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Saklanan belge raporu (<c>.cfxreport</c> içeriği). Gömülü raporla aynı adı taşırsa o tenant için gömülünün yerine
/// geçer (tenant'a özel düzen); silinince gömülü rapor geri gelir.
/// </summary>
public sealed class StoredReportDocument
{
    public const int NameMaxLength = 128;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Tenant; boşsa bütün tenant'larda (host).</summary>
    public string? TenantId { get; set; }

    /// <summary>Rapor adı (tenant içinde tekil, büyük/küçük harf duyarsız).</summary>
    public string Name { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string? DataSource { get; set; }

    /// <summary>Raporun JSON'u (<see cref="ReportDocumentJson.Serialize"/>).</summary>
    public string Content { get; set; } = "{}";

    /// <summary>Her kayıtta bir artar (önbellek anahtarı, eşzamanlı düzenleme).</summary>
    public int Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string? UpdatedBy { get; set; }

    /// <exception cref="ReportDefinitionException">İçerik okunamadı.</exception>
    public ReportDocument Read()
    {
        ReportDocument document = ReportDocumentJson.Deserialize(Content);
        document.Name = Name;
        return document;
    }

    public void Write(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        Title = document.Title;
        DataSource = document.DataSource;
        Content = ReportDocumentJson.Serialize(document);
    }
}

/// <summary>Saklanan belge raporları (EF Core: <c>UseEntityFrameworkStore</c>; varsayılan bellekte).</summary>
public interface IReportDocumentStore
{
    /// <summary>Tenant'ın raporları ve host raporları (tenant'ınki önce gelir).</summary>
    Task<IReadOnlyList<StoredReportDocument>> ListAsync(string? tenantId, CancellationToken cancellationToken = default);

    /// <summary>Tenant'ın raporu; yoksa host'unki.</summary>
    Task<StoredReportDocument?> FindAsync(string? tenantId, string name, CancellationToken cancellationToken = default);

    /// <summary>Ekler ya da günceller (<see cref="StoredReportDocument.Id"/>'ye göre).</summary>
    Task SaveAsync(StoredReportDocument document, CancellationToken cancellationToken = default);

    Task DeleteAsync(StoredReportDocument document, CancellationToken cancellationToken = default);
}

/// <summary>Bellekte saklanan belge raporları (test, tek süreç).</summary>
public sealed class InMemoryReportDocumentStore : IReportDocumentStore
{
    private readonly ConcurrentDictionary<Guid, StoredReportDocument> _documents = new();

    public Task<IReadOnlyList<StoredReportDocument>> ListAsync(string? tenantId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<StoredReportDocument>>(_documents.Values
            .Where(d => d.TenantId == tenantId || d.TenantId is null)
            .OrderBy(d => d.TenantId is null)
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    public async Task<StoredReportDocument?> FindAsync(string? tenantId, string name, CancellationToken cancellationToken = default) =>
        (await ListAsync(tenantId, cancellationToken).ConfigureAwait(false)).FirstOrDefault(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase));

    public Task SaveAsync(StoredReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        _documents[document.Id] = document;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(StoredReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        _documents.TryRemove(document.Id, out _);
        return Task.CompletedTask;
    }
}

/// <summary>
/// Raporun kimin adına çalıştığı: saklanan raporlar tenant'a göre bulunur, önbellek anahtarı kullanıcıyı içerir
/// (satır düzeyi güvenlik: farklı kullanıcı farklı satırlar görür).
/// </summary>
/// <param name="TenantId">Tenant.</param>
/// <param name="UserId">Kullanıcı.</param>
public sealed record ReportRenderContext(string? TenantId, string? UserId);
