// ReportExports.cs: kuyruklu dışa aktarma: iş kaydı, depo, kuyruğa atma ve arka planda çalıştırma.
using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using CanFx.Application;
using CanFx.BackgroundJobs;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Jobs;

public enum ReportExportStatus
{
    Queued,
    Running,
    Completed,
    Failed,
}

/// <summary>Dışa aktarma işi: istek, durum ve (tamamlanınca) dosya. Süresi dolunca silinir.</summary>
public sealed class ReportExportJob
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string? TenantId { get; set; }

    /// <summary>İsteyen kullanıcı (yalnızca o görür ve indirir).</summary>
    public string? UserId { get; set; }

    /// <summary>İsteyenin rolleri ve yetkileri (JSON): iş onun adına çalışır.</summary>
    public string IdentityJson { get; set; } = "{}";

    public string Document { get; set; } = string.Empty;

    /// <summary>Parametre değerleri (JSON nesnesi).</summary>
    public string ParametersJson { get; set; } = "{}";

    public string? Culture { get; set; }

    public ReportDocumentFormat Format { get; set; } = ReportDocumentFormat.Pdf;

    public ReportExportStatus Status { get; set; } = ReportExportStatus.Queued;

    public string? Error { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? StartedAt { get; set; }

    public DateTimeOffset? CompletedAt { get; set; }

    /// <summary>Bu zamandan sonra iş ve dosyası silinir.</summary>
    public DateTimeOffset ExpiresAt { get; set; }

    public int Pages { get; set; }

    public string? FileName { get; set; }

    public string? ContentType { get; set; }

    public byte[]? Content { get; set; }
}

/// <summary>Dışa aktarma işlerinin deposu (EF Core: <c>UseEntityFrameworkStore</c>; varsayılan bellekte).</summary>
public interface IReportExportStore
{
    Task AddAsync(ReportExportJob job, CancellationToken cancellationToken = default);

    Task<ReportExportJob?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task UpdateAsync(ReportExportJob job, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının işleri (yeniden eskiye; dosya içeriği olmadan da dönebilir).</summary>
    Task<IReadOnlyList<ReportExportJob>> ListAsync(string? tenantId, string userId, CancellationToken cancellationToken = default);

    /// <summary>Süresi dolanları siler; silinen sayısı.</summary>
    Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default);
}

public sealed class InMemoryReportExportStore : IReportExportStore
{
    private readonly ConcurrentDictionary<Guid, ReportExportJob> _jobs = new();

    public Task AddAsync(ReportExportJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        _jobs[job.Id] = job;
        return Task.CompletedTask;
    }

    public Task<ReportExportJob?> FindAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_jobs.GetValueOrDefault(id));

    public Task UpdateAsync(ReportExportJob job, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(job);
        _jobs[job.Id] = job;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ReportExportJob>> ListAsync(string? tenantId, string userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportExportJob>>(_jobs.Values
            .Where(j => j.TenantId == tenantId && j.UserId == userId)
            .OrderByDescending(j => j.CreatedAt)
            .ToArray());

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        int count = 0;
        foreach (ReportExportJob job in _jobs.Values.Where(j => j.ExpiresAt <= now).ToArray())
        {
            if (_jobs.TryRemove(job.Id, out _))
                count++;
        }

        return Task.FromResult(count);
    }
}

/// <summary>Arka plan işlerinin ayarları (<c>AddReportJobs</c>).</summary>
public sealed class ReportJobOptions
{
    /// <summary>Dışa aktarılan dosyanın saklanma süresi.</summary>
    public TimeSpan ExportRetention { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Kullanıcı başına aynı anda bekleyen / çalışan en fazla iş.</summary>
    public int MaxPendingExportsPerUser { get; set; } = 5;

    /// <summary>Bu süreden uzun "çalışıyor" kalan iş başarısız sayılır (uygulama yeniden başladıysa).</summary>
    public TimeSpan StaleAfter { get; set; } = TimeSpan.FromMinutes(30);

    /// <summary>Aboneliklerin denetlenme aralığı.</summary>
    public TimeSpan SchedulerInterval { get; set; } = TimeSpan.FromMinutes(1);

    /// <summary>Abonelik e-postasının gönderen adresi; boşsa e-posta servisinin varsayılanı.</summary>
    public string? MailFrom { get; set; }

    /// <summary>Abonelik e-postasının konusu: {0} rapor başlığı, {1} tarih.</summary>
    public string MailSubject { get; set; } = "{0} ({1:d})";
}

/// <summary>Dışa aktarma isteği.</summary>
/// <param name="Document">Rapor adı.</param>
/// <param name="Format">Biçim.</param>
public sealed record ReportExportRequest(string Document, ReportDocumentFormat Format)
{
    public IReadOnlyDictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }
}

/// <summary>Kuyruklu dışa aktarma: iş hemen döner, rapor arka planda basılır, dosya iş kaydında saklanır.</summary>
public interface IReportExportService
{
    /// <summary>İşi kuyruğa atar (geçerli kullanıcı ve tenant adına).</summary>
    /// <exception cref="ReportDefinitionException">Rapor yok ya da kullanıcının bekleyen iş sınırı doldu.</exception>
    Task<ReportExportJob> EnqueueAsync(ReportExportRequest request, CancellationToken cancellationToken = default);
}

internal sealed class ReportExportService(
    IReportExportStore store,
    IBackgroundJobQueue queue,
    IServiceProvider services,
    ReportJobOptions options,
    TimeProvider? timeProvider = null) : IReportExportService
{
    public async Task<ReportExportJob> EnqueueAsync(ReportExportRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ICurrentUser user = services.GetService<ICurrentUser>() ?? NullCurrentUser.Instance;
        string? tenant = (services.GetService<ICurrentTenant>() ?? NullCurrentTenant.Instance).Id?.ToString();
        if (user.Id is null)
            throw new ReportAccessDeniedException(ReportText.Get("Raporlama yetkin yok."));

        IReportDocumentService documents = services.GetRequiredService<IReportDocumentService>();
        if (await documents.FindAsync(request.Document, new ReportRenderContext(tenant, user.Id), cancellationToken).ConfigureAwait(false) is null)
            throw new ReportDefinitionException(ReportText.Get("Rapor bulunamadı."));

        IReadOnlyList<ReportExportJob> mine = await store.ListAsync(tenant, user.Id, cancellationToken).ConfigureAwait(false);
        if (mine.Count(j => j.Status is ReportExportStatus.Queued or ReportExportStatus.Running) >= options.MaxPendingExportsPerUser)
            throw new ReportDefinitionException(ReportText.Format("Aynı anda en fazla {0} dışa aktarma bekleyebilir.", options.MaxPendingExportsPerUser));

        DateTimeOffset now = (timeProvider ?? TimeProvider.System).GetUtcNow();
        var job = new ReportExportJob
        {
            TenantId = tenant,
            UserId = user.Id,
            IdentityJson = JsonSerializer.Serialize(ReportJobUser.From(user)),
            Document = request.Document,
            ParametersJson = JsonSerializer.Serialize(request.Parameters ?? new Dictionary<string, JsonElement>()),
            Culture = request.Culture,
            Format = request.Format,
            CreatedAt = now,
            ExpiresAt = now + options.ExportRetention,
        };
        await store.AddAsync(job, cancellationToken).ConfigureAwait(false);
        await queue.EnqueueAsync<ReportExportBackgroundJob, Guid>(job.Id, cancellationToken).ConfigureAwait(false);
        return job;
    }
}

/// <summary>Kuyruktaki dışa aktarmayı isteyen kullanıcı adına çalıştırır.</summary>
internal sealed class ReportExportBackgroundJob(IServiceProvider services, IReportExportStore store, TimeProvider? timeProvider = null) : IBackgroundJob<Guid>
{
    public async Task ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        if (await store.FindAsync(id, cancellationToken).ConfigureAwait(false) is not { Status: ReportExportStatus.Queued } job)
            return;
        TimeProvider clock = timeProvider ?? TimeProvider.System;
        job.Status = ReportExportStatus.Running;
        job.StartedAt = clock.GetUtcNow();
        await store.UpdateAsync(job, cancellationToken).ConfigureAwait(false);

        try
        {
            ReportJobUser user = JsonSerializer.Deserialize<ReportJobUser>(job.IdentityJson) ?? new ReportJobUser(job.UserId, null, [], []);
            ReportExportResult result = await ReportJobRunner.RenderAsync(
                services, user, job.TenantId, job.Document, job.ParametersJson, job.Culture, job.Format, cancellationToken).ConfigureAwait(false);
            job.Content = result.Content;
            job.FileName = result.FileName;
            job.ContentType = result.ContentType;
            job.Pages = result.Pages;
            job.Status = ReportExportStatus.Completed;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            job.Status = ReportExportStatus.Failed;
            job.Error = ex.Message;
        }

        job.CompletedAt = clock.GetUtcNow();
        await store.UpdateAsync(job, CancellationToken.None).ConfigureAwait(false);
    }
}

/// <param name="Content">Dosya.</param>
/// <param name="FileName">Dosya adı.</param>
/// <param name="ContentType">MIME türü.</param>
/// <param name="Pages">Sayfa sayısı.</param>
/// <param name="Title">Raporun basılan başlığı.</param>
public sealed record ReportExportResult(byte[] Content, string FileName, string ContentType, int Pages, string Title);

/// <summary>İşlerin ortak çalıştırma yolu: kimliği ayarla, raporu bul, bas, dosyaya çevir.</summary>
internal static class ReportJobRunner
{
    public static async Task<ReportExportResult> RenderAsync(
        IServiceProvider services, ReportJobUser user, string? tenantId, string name, string parametersJson, string? culture,
        ReportDocumentFormat format, CancellationToken cancellationToken)
    {
        // Kimlik, rapor servisleri çözülmeden önce: yetki ve satır süzgeçleri bu kullanıcıyla çalışır.
        services.GetRequiredService<ReportJobIdentity>().Set(user);
        IReportDocumentService documents = services.GetRequiredService<IReportDocumentService>();
        var context = new ReportRenderContext(tenantId, user.UserId);
        ReportDocument document = await documents.FindAsync(name, context, cancellationToken).ConfigureAwait(false)
            ?? throw new ReportDefinitionException(ReportText.Get("Rapor bulunamadı."));
        IReportService reports = services.GetRequiredService<IReportService>();
        if (reports.Find(document.DataSource ?? string.Empty) is { Permission: { Length: > 0 } permission }
            && !services.GetRequiredService<ICurrentUser>().HasPermission(permission))
        {
            throw new ReportAccessDeniedException(ReportText.Get("Bu veri kaynağına erişim yetkin yok."));
        }

        Dictionary<string, JsonElement> values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(parametersJson) ?? new();
        IReadOnlyDictionary<string, object?> parameters = values.ToDictionary(p => p.Key, p => (object?)p.Value, StringComparer.OrdinalIgnoreCase);
        CultureInfo? target = string.IsNullOrWhiteSpace(culture) ? null : CultureInfo.GetCultureInfo(culture);

        PrintedDocument printed = await documents.RenderAsync(document, parameters, target, context, cancellationToken).ConfigureAwait(false);
        byte[] content = ReportDocumentExporter.Export(
            printed, format, documents.Fonts, (services.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow(), images: services.GetService<IReportImageRenderer>());
        string title = printed.Title ?? name;
        return new ReportExportResult(
            content, FileName(title) + ReportDocumentExporter.FileExtension(format, content), ReportDocumentExporter.ContentType(format, content), printed.Pages.Count, title);
    }

    /// <summary>Dosya adı: geçersiz karakterler <c>_</c>, en çok 80 karakter.</summary>
    internal static string FileName(string title)
    {
        char[] invalid = [.. Path.GetInvalidFileNameChars(), '"', '\\', '/', ':', '*', '?', '<', '>', '|'];
        string name = new(title.Trim().Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray());
        name = name.Length > 80 ? name[..80] : name;
        return string.IsNullOrWhiteSpace(name) ? "rapor" : name;
    }
}
