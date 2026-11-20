// Service/ReportSnapshotCache.cs: basılmış belgelerin önbelleği (aynı rapor + parametre + dil + kullanıcı → aynı sayfalar).
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CanFx.Reporting.Documents;

/// <summary>Önbellek ayarları (<c>AddDocumentCache</c>).</summary>
public sealed class ReportDocumentCacheOptions
{
    /// <summary>Basılmış belgenin önbellekte kalma süresi.</summary>
    public TimeSpan Duration { get; set; } = TimeSpan.FromMinutes(5);

    /// <summary>Bellek önbelleğinde en fazla belge (en eskiler atılır).</summary>
    public int MaxEntries { get; set; } = 200;
}

/// <summary>
/// Basılmış belgelerin önbelleği. Anahtar rapor adı, sürümü, dil, parametreler, tenant ve kullanıcıdan oluşur
/// (satır düzeyi güvenlikte kullanıcılar birbirinin sonucunu görmez). Varsayılan bellekte; Redis gibi paylaşılan bir
/// önbellek için kendi uygulamanı kaydet (değer <see cref="PrintedDocument"/>'ın JSON'u).
/// </summary>
public interface IReportSnapshotCache
{
    Task<PrintedDocument?> GetAsync(string key, CancellationToken cancellationToken = default);

    Task SetAsync(string key, PrintedDocument document, TimeSpan duration, CancellationToken cancellationToken = default);
}

/// <summary>Süreç içi önbellek (tek sunucu).</summary>
public sealed class InMemoryReportSnapshotCache(ReportDocumentCacheOptions options, TimeProvider? timeProvider = null) : IReportSnapshotCache
{
    private readonly ConcurrentDictionary<string, (PrintedDocument Document, DateTimeOffset Expires)> _entries = new(StringComparer.Ordinal);
    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    public Task<PrintedDocument?> GetAsync(string key, CancellationToken cancellationToken = default)
    {
        if (_entries.TryGetValue(key, out var entry))
        {
            if (entry.Expires > _time.GetUtcNow())
                return Task.FromResult<PrintedDocument?>(entry.Document);
            _entries.TryRemove(key, out _);
        }

        return Task.FromResult<PrintedDocument?>(null);
    }

    public Task SetAsync(string key, PrintedDocument document, TimeSpan duration, CancellationToken cancellationToken = default)
    {
        DateTimeOffset now = _time.GetUtcNow();
        _entries[key] = (document, now + duration);
        if (_entries.Count > Math.Max(1, options.MaxEntries))
        {
            foreach (KeyValuePair<string, (PrintedDocument Document, DateTimeOffset Expires)> old in _entries.OrderBy(e => e.Value.Expires).Take(_entries.Count - options.MaxEntries))
                _entries.TryRemove(old.Key, out _);
        }

        return Task.CompletedTask;
    }
}

internal static class ReportSnapshotKey
{
    /// <summary>Önbellek anahtarı: rapor, sürüm, dil, tenant, kullanıcı ve parametrelerin SHA-256 özeti.</summary>
    public static string For(ReportDocument document, int version, IReadOnlyDictionary<string, object?>? parameters, CultureInfo? culture, ReportRenderContext context)
    {
        var text = new StringBuilder()
            .Append(document.Name).Append('|').Append(version.ToString(CultureInfo.InvariantCulture)).Append('|')
            .Append(culture?.Name).Append('|').Append(context.TenantId).Append('|').Append(context.UserId).Append('|');
        if (parameters is not null)
        {
            foreach ((string name, object? value) in parameters.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                text.Append(name.ToLowerInvariant()).Append('=').Append(JsonSerializer.Serialize(value)).Append(';');
        }

        // Gömülü raporun içeriği de anahtarda: yeni sürüm dağıtılınca eski önbellek kullanılmaz.
        if (version == 0)
            text.Append('|').Append(ReportDocumentJson.Serialize(document));
        return "canfx:report:" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }
}
