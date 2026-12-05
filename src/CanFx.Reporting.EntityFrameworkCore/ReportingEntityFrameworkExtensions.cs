using CanFx.Reporting.Documents;
using CanFx.Reporting.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CanFx.Reporting.EntityFrameworkCore;

public static class ReportingModelBuilderExtensions
{
    /// <summary>
    /// Raporlama tabloları: <c>SavedReports</c> (pivot raporları; tanım JSON), <c>ReportDocuments</c> (veritabanında saklanan
    /// belge raporları), <c>ReportExports</c> (kuyruklu dışa aktarma ve dosyası), <c>ReportSubscriptions</c> (zamanlanmış
    /// gönderim). Hepsi aynı şemada.
    /// </summary>
    /// <example>
    /// <code>
    /// protected override void ConfigureModel(ModelBuilder modelBuilder)
    /// {
    ///     modelBuilder.ApplyCanReportingModel(schema: "reporting");
    /// }
    /// </code>
    /// </example>
    public static ModelBuilder ApplyCanReportingModel(this ModelBuilder modelBuilder, string tableName = "SavedReports", string? schema = null)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<SavedReport>(b =>
        {
            b.ToTable(tableName, schema);
            b.HasKey(r => r.Id);
            b.Property(r => r.Id).ValueGeneratedNever();
            b.Property(r => r.Name).HasMaxLength(SavedReport.NameMaxLength).IsRequired();
            b.Property(r => r.Description).HasMaxLength(SavedReport.DescriptionMaxLength);
            b.Property(r => r.DataSource).HasMaxLength(100).IsRequired();
            b.Property(r => r.Definition).IsRequired();
            b.Property(r => r.TenantId).HasMaxLength(64);
            b.Property(r => r.OwnerId).HasMaxLength(64).IsRequired();
            b.Property(r => r.OwnerName).HasMaxLength(200);
            b.HasIndex(r => new { r.TenantId, r.OwnerId });
            b.HasIndex(r => new { r.TenantId, r.IsShared });
        });

        modelBuilder.Entity<StoredReportDocument>(b =>
        {
            b.ToTable("ReportDocuments", schema);
            b.HasKey(d => d.Id);
            b.Property(d => d.Id).ValueGeneratedNever();
            b.Property(d => d.TenantId).HasMaxLength(64);
            b.Property(d => d.Name).HasMaxLength(StoredReportDocument.NameMaxLength).IsRequired();
            b.Property(d => d.Title).HasMaxLength(400);
            b.Property(d => d.DataSource).HasMaxLength(100);
            b.Property(d => d.Content).IsRequired();
            b.Property(d => d.UpdatedBy).HasMaxLength(200);
            b.Property(d => d.Version).IsConcurrencyToken();
            b.HasIndex(d => new { d.TenantId, d.Name }).IsUnique();
        });

        modelBuilder.Entity<StoredReportTemplate>(b =>
        {
            b.ToTable("ReportTemplates", schema);
            b.HasKey(t => t.Id);
            b.Property(t => t.Id).ValueGeneratedNever();
            b.Property(t => t.TenantId).HasMaxLength(64);
            b.Property(t => t.Name).HasMaxLength(StoredReportTemplate.NameMaxLength).IsRequired();
            b.Property(t => t.Title).HasMaxLength(400);
            b.Property(t => t.Category).HasMaxLength(100);
            b.Property(t => t.Content).IsRequired();
            b.Property(t => t.UpdatedBy).HasMaxLength(200);
            b.HasIndex(t => new { t.TenantId, t.Name }).IsUnique();
        });

        modelBuilder.Entity<ReportExportJob>(b =>
        {
            b.ToTable("ReportExports", schema);
            b.HasKey(j => j.Id);
            b.Property(j => j.Id).ValueGeneratedNever();
            b.Property(j => j.TenantId).HasMaxLength(64);
            b.Property(j => j.UserId).HasMaxLength(64);
            b.Property(j => j.Document).HasMaxLength(StoredReportDocument.NameMaxLength).IsRequired();
            b.Property(j => j.Culture).HasMaxLength(20);
            b.Property(j => j.Format).HasConversion<string>().HasMaxLength(10);
            b.Property(j => j.Status).HasConversion<string>().HasMaxLength(20);
            b.Property(j => j.Error).HasMaxLength(2000);
            b.Property(j => j.FileName).HasMaxLength(200);
            b.Property(j => j.ContentType).HasMaxLength(100);
            b.HasIndex(j => new { j.TenantId, j.UserId, j.CreatedAt });
            b.HasIndex(j => j.ExpiresAt);
        });

        modelBuilder.Entity<ReportSubscription>(b =>
        {
            b.ToTable("ReportSubscriptions", schema);
            b.HasKey(s => s.Id);
            b.Property(s => s.Id).ValueGeneratedNever();
            b.Property(s => s.TenantId).HasMaxLength(64);
            b.Property(s => s.OwnerId).HasMaxLength(64).IsRequired();
            b.Property(s => s.OwnerName).HasMaxLength(200);
            b.Property(s => s.Name).HasMaxLength(ReportSubscription.NameMaxLength).IsRequired();
            b.Property(s => s.Document).HasMaxLength(StoredReportDocument.NameMaxLength).IsRequired();
            b.Property(s => s.Culture).HasMaxLength(20);
            b.Property(s => s.Format).HasConversion<string>().HasMaxLength(10);
            b.Property(s => s.Schedule).HasMaxLength(100).IsRequired();
            b.Property(s => s.TimeZone).HasMaxLength(64);
            b.Property(s => s.Recipients).HasMaxLength(4000).IsRequired();
            b.Property(s => s.Subject).HasMaxLength(400);
            b.Property(s => s.LastError).HasMaxLength(2000);
            b.HasIndex(s => new { s.TenantId, s.OwnerId });
            b.HasIndex(s => new { s.Enabled, s.NextRunAt });
        });

        return modelBuilder;
    }
}

/// <summary>EF Core deposu: DbContext'te <see cref="ReportingModelBuilderExtensions.ApplyCanReportingModel"/> çağrılmış olmalı.</summary>
public sealed class EfSavedReportStore<TContext> : ISavedReportStore
    where TContext : DbContext
{
    private readonly TContext _context;

    public EfSavedReportStore(TContext context) => _context = context;

    private DbSet<SavedReport> Reports => _context.Set<SavedReport>();

    public async Task<IReadOnlyList<SavedReport>> ListAsync(string? tenantId, string userId, CancellationToken cancellationToken = default) =>
        await Reports.AsNoTracking()
            .Where(r => r.TenantId == tenantId && (r.OwnerId == userId || r.IsShared))
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<SavedReport?> FindAsync(Guid id, CancellationToken cancellationToken = default) =>
        Reports.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task AddAsync(SavedReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        Reports.Add(report);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateAsync(SavedReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        if (_context.Entry(report).State == EntityState.Detached)
            Reports.Update(report);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task DeleteAsync(SavedReport report, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(report);
        Reports.Remove(report);
        await _context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public static class ReportingEntityFrameworkBuilderExtensions
{
    /// <summary>
    /// Kaydedilmiş raporları, belge raporlarını, dışa aktarma işlerini ve abonelikleri <typeparamref name="TContext"/>'te
    /// saklar (bellek içi depoların yerine). <c>AddReportJobs</c>'tan önce ya da sonra çağrılabilir.
    /// </summary>
    public static CanReportingBuilder UseEntityFrameworkStore<TContext>(this CanReportingBuilder builder)
        where TContext : DbContext
    {
        ArgumentNullException.ThrowIfNull(builder);
        builder.Services.RemoveAll<ISavedReportStore>();
        builder.Services.AddScoped<ISavedReportStore, EfSavedReportStore<TContext>>();
        builder.Services.RemoveAll<IReportDocumentStore>();
        builder.Services.AddScoped<IReportDocumentStore, EfReportDocumentStore<TContext>>();
        builder.Services.RemoveAll<IReportTemplateStore>();
        builder.Services.AddScoped<IReportTemplateStore, EfReportTemplateStore<TContext>>();
        builder.Services.RemoveAll<IReportExportStore>();
        builder.Services.AddScoped<IReportExportStore, EfReportExportStore<TContext>>();
        builder.Services.RemoveAll<IReportSubscriptionStore>();
        builder.Services.AddScoped<IReportSubscriptionStore, EfReportSubscriptionStore<TContext>>();
        return builder;
    }
}
