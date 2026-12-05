// ReportingEntityFrameworkStores.cs: belge raporları, dışa aktarma işleri ve abonelikler için EF Core depoları.
using CanFx.Reporting.Documents;
using CanFx.Reporting.Jobs;
using Microsoft.EntityFrameworkCore;

namespace CanFx.Reporting.EntityFrameworkCore;

/// <summary>Saklanan belge raporları (<c>ReportDocuments</c>).</summary>
public sealed class EfReportDocumentStore<TContext>(TContext context) : IReportDocumentStore
    where TContext : DbContext
{
    private DbSet<StoredReportDocument> Documents => context.Set<StoredReportDocument>();

    public async Task<IReadOnlyList<StoredReportDocument>> ListAsync(string? tenantId, CancellationToken cancellationToken = default)
    {
        List<StoredReportDocument> list = await Documents.AsNoTracking()
            .Where(d => d.TenantId == tenantId || d.TenantId == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return list.OrderBy(d => d.TenantId is null).ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<StoredReportDocument?> FindAsync(string? tenantId, string name, CancellationToken cancellationToken = default)
    {
        // Ad karşılaştırması veritabanının harmanlamasına bırakılmaz: adaylar okunur, burada karşılaştırılır.
        string lower = name.ToLowerInvariant();
        List<StoredReportDocument> candidates = await Documents
            .Where(d => (d.TenantId == tenantId || d.TenantId == null) && d.Name.ToLower() == lower)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates
            .Where(d => string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(d => d.TenantId is null)
            .FirstOrDefault();
    }

    public async Task SaveAsync(StoredReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (context.Entry(document).State == EntityState.Detached)
        {
            bool exists = await Documents.AsNoTracking().AnyAsync(d => d.Id == document.Id, cancellationToken).ConfigureAwait(false);
            if (exists)
                Documents.Update(document);
            else
                Documents.Add(document);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(StoredReportDocument document, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        Documents.Remove(document);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Dışa aktarma işleri (<c>ReportExports</c>).</summary>
public sealed class EfReportTemplateStore<TContext>(TContext context) : IReportTemplateStore
    where TContext : DbContext
{
    private DbSet<StoredReportTemplate> Templates => context.Set<StoredReportTemplate>();

    public async Task<IReadOnlyList<StoredReportTemplate>> ListAsync(string? tenantId, CancellationToken cancellationToken = default)
    {
        List<StoredReportTemplate> list = await Templates.AsNoTracking()
            .Where(t => t.TenantId == tenantId || t.TenantId == null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return list.OrderBy(t => t.TenantId is null).ThenBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    public async Task<StoredReportTemplate?> FindAsync(string? tenantId, string name, CancellationToken cancellationToken = default)
    {
        // Ad karşılaştırması veritabanının harmanlamasına bırakılmaz: adaylar okunur, burada karşılaştırılır.
        string lower = name.ToLowerInvariant();
        List<StoredReportTemplate> candidates = await Templates
            .Where(t => (t.TenantId == tenantId || t.TenantId == null) && t.Name.ToLower() == lower)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return candidates
            .Where(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.TenantId is null)
            .FirstOrDefault();
    }

    public async Task SaveAsync(StoredReportTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (context.Entry(template).State == EntityState.Detached)
        {
            bool exists = await Templates.AsNoTracking().AnyAsync(t => t.Id == template.Id, cancellationToken).ConfigureAwait(false);
            if (exists)
                Templates.Update(template);
            else
                Templates.Add(template);
        }

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(StoredReportTemplate template, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(template);
        Templates.Remove(template);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class EfReportExportStore<TContext>(TContext context) : IReportExportStore
    where TContext : DbContext
{
    private DbSet<ReportExportJob> Jobs => context.Set<ReportExportJob>();

    public async Task AddAsync(ReportExportJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        Jobs.Add(job);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<ReportExportJob?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Jobs.FirstOrDefaultAsync(j => j.Id == id, cancellationToken);

    public async Task UpdateAsync(ReportExportJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        if (context.Entry(job).State == EntityState.Detached)
            Jobs.Update(job);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Dosya içeriği okunmaz (liste).</summary>
    public async Task<IReadOnlyList<ReportExportJob>> ListAsync(string? tenantId, string userId, CancellationToken cancellationToken = default) =>
        await Jobs.AsNoTracking()
            .Where(j => j.TenantId == tenantId && j.UserId == userId)
            .OrderByDescending(j => j.CreatedAt)
            .Take(100)
            .Select(j => new ReportExportJob
            {
                Id = j.Id,
                TenantId = j.TenantId,
                UserId = j.UserId,
                Document = j.Document,
                ParametersJson = j.ParametersJson,
                Culture = j.Culture,
                Format = j.Format,
                Status = j.Status,
                Error = j.Error,
                CreatedAt = j.CreatedAt,
                StartedAt = j.StartedAt,
                CompletedAt = j.CompletedAt,
                ExpiresAt = j.ExpiresAt,
                Pages = j.Pages,
                FileName = j.FileName,
                ContentType = j.ContentType,
            })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        // DateTimeOffset karşılaştırması bazı sağlayıcılarda (SQLite) çevrilmez: süreler okunur, burada karşılaştırılır.
        var all = await Jobs.AsNoTracking().Select(j => new { j.Id, j.ExpiresAt }).ToListAsync(cancellationToken).ConfigureAwait(false);
        Guid[] expired = all.Where(j => j.ExpiresAt <= now).Select(j => j.Id).ToArray();
        if (expired.Length == 0)
            return 0;
        return await Jobs.Where(j => expired.Contains(j.Id)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>Abonelikler (<c>ReportSubscriptions</c>).</summary>
public sealed class EfReportSubscriptionStore<TContext>(TContext context) : IReportSubscriptionStore
    where TContext : DbContext
{
    private DbSet<ReportSubscription> Subscriptions => context.Set<ReportSubscription>();

    public async Task AddAsync(ReportSubscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        Subscriptions.Add(subscription);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task<ReportSubscription?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Subscriptions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

    public async Task UpdateAsync(ReportSubscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        if (context.Entry(subscription).State == EntityState.Detached)
            Subscriptions.Update(subscription);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(ReportSubscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        Subscriptions.Remove(subscription);
        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ReportSubscription>> ListAsync(string? tenantId, string ownerId, CancellationToken cancellationToken = default) =>
        await Subscriptions.AsNoTracking()
            .Where(s => s.TenantId == tenantId && s.OwnerId == ownerId)
            .OrderBy(s => s.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public async Task<IReadOnlyList<ReportSubscription>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default)
    {
        // DateTimeOffset karşılaştırması bazı sağlayıcılarda (SQLite) çevrilmez: etkinler okunur, burada süzülür.
        List<ReportSubscription> enabled = await Subscriptions
            .Where(s => s.Enabled && s.NextRunAt != null)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return enabled.Where(s => s.NextRunAt <= now).OrderBy(s => s.NextRunAt).Take(limit).ToArray();
    }
}
