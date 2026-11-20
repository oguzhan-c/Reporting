// ReportSubscriptions.cs: zamanlanmış rapor gönderimi: abonelik kaydı, depo ve cron'a göre çalıştıran tekrarlayan iş.
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using CanFx.BackgroundJobs;
using CanFx.Mailing;
using CanFx.MultiTenancy;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CanFx.Reporting.Jobs;

/// <summary>
/// Abonelik: rapor belirli zamanlarda (cron) sahibinin adına basılır ve alıcılara e-posta eki olarak gönderilir.
/// Sahibinin rolleri ve yetkileri abonelik kaydedilirken alınır (yetkisi değişirse abonelik yeniden kaydedilmeli).
/// </summary>
public sealed class ReportSubscription
{
    public const int NameMaxLength = 128;

    public Guid Id { get; set; } = Guid.CreateVersion7();

    public string? TenantId { get; set; }

    public string OwnerId { get; set; } = string.Empty;

    public string? OwnerName { get; set; }

    /// <summary>Sahibinin rolleri ve yetkileri (JSON).</summary>
    public string IdentityJson { get; set; } = "{}";

    public string Name { get; set; } = string.Empty;

    public string Document { get; set; } = string.Empty;

    public string ParametersJson { get; set; } = "{}";

    public string? Culture { get; set; }

    public ReportDocumentFormat Format { get; set; } = ReportDocumentFormat.Pdf;

    /// <summary>Cron ifadesi (<see cref="CronSchedule"/>).</summary>
    public string Schedule { get; set; } = "0 8 * * 1-5";

    /// <summary>Saat dilimi (IANA: <c>Europe/Istanbul</c>); boşsa UTC.</summary>
    public string? TimeZone { get; set; }

    /// <summary>Alıcılar (virgül ya da noktalı virgülle).</summary>
    public string Recipients { get; set; } = string.Empty;

    public string? Subject { get; set; }

    public bool Enabled { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? NextRunAt { get; set; }

    public DateTimeOffset? LastRunAt { get; set; }

    /// <summary>Son çalıştırmanın hatası (başarılıysa boş).</summary>
    public string? LastError { get; set; }

    public IReadOnlyList<string> RecipientList() =>
        Recipients.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public TimeZoneInfo Zone() =>
        string.IsNullOrWhiteSpace(TimeZone) ? TimeZoneInfo.Utc : TimeZoneInfo.FindSystemTimeZoneById(TimeZone);

    /// <summary>Sonraki çalışma zamanını hesaplar (devre dışıysa boş).</summary>
    public void Plan(DateTimeOffset now) =>
        NextRunAt = Enabled ? CronSchedule.Parse(Schedule).Next(now, Zone()) : null;
}

/// <summary>Aboneliklerin deposu (EF Core: <c>UseEntityFrameworkStore</c>; varsayılan bellekte).</summary>
public interface IReportSubscriptionStore
{
    Task AddAsync(ReportSubscription subscription, CancellationToken cancellationToken = default);

    Task<ReportSubscription?> FindAsync(Guid id, CancellationToken cancellationToken = default);

    Task UpdateAsync(ReportSubscription subscription, CancellationToken cancellationToken = default);

    Task DeleteAsync(ReportSubscription subscription, CancellationToken cancellationToken = default);

    /// <summary>Kullanıcının abonelikleri.</summary>
    Task<IReadOnlyList<ReportSubscription>> ListAsync(string? tenantId, string ownerId, CancellationToken cancellationToken = default);

    /// <summary>Zamanı gelmiş (etkin, <see cref="ReportSubscription.NextRunAt"/> ≤ şimdi) abonelikler; bütün tenant'lar.</summary>
    Task<IReadOnlyList<ReportSubscription>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default);
}

public sealed class InMemoryReportSubscriptionStore : IReportSubscriptionStore
{
    private readonly ConcurrentDictionary<Guid, ReportSubscription> _subscriptions = new();

    public Task AddAsync(ReportSubscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        _subscriptions[subscription.Id] = subscription;
        return Task.CompletedTask;
    }

    public Task<ReportSubscription?> FindAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(_subscriptions.GetValueOrDefault(id));

    public Task UpdateAsync(ReportSubscription subscription, CancellationToken cancellationToken = default) => AddAsync(subscription, cancellationToken);

    public Task DeleteAsync(ReportSubscription subscription, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        _subscriptions.TryRemove(subscription.Id, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ReportSubscription>> ListAsync(string? tenantId, string ownerId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportSubscription>>(_subscriptions.Values
            .Where(s => s.TenantId == tenantId && s.OwnerId == ownerId)
            .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray());

    public Task<IReadOnlyList<ReportSubscription>> ListDueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<ReportSubscription>>(_subscriptions.Values
            .Where(s => s.Enabled && s.NextRunAt is { } next && next <= now)
            .OrderBy(s => s.NextRunAt)
            .Take(limit)
            .ToArray());
}

/// <summary>
/// Tekrarlayan iş: zamanı gelen abonelikleri sahibinin adına (kendi scope'unda, kendi tenant'ında) basar ve e-postayla
/// gönderir; ardından süresi dolan dışa aktarmaları siler ve yarıda kalan işleri başarısız sayar.
/// </summary>
internal sealed partial class ReportSchedulerJob(
    IServiceScopeFactory scopes,
    IReportSubscriptionStore subscriptions,
    IReportExportStore exports,
    ReportJobOptions options,
    ILogger<ReportSchedulerJob> logger,
    TimeProvider? timeProvider = null) : IBackgroundJob
{
    public async Task ExecuteAsync(CancellationToken cancellationToken)
    {
        TimeProvider clock = timeProvider ?? TimeProvider.System;
        DateTimeOffset now = clock.GetUtcNow();
        foreach (ReportSubscription subscription in await subscriptions.ListDueAsync(now, 50, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            await RunAsync(subscription, clock, cancellationToken).ConfigureAwait(false);
        }

        int deleted = await exports.DeleteExpiredAsync(now, cancellationToken).ConfigureAwait(false);
        if (deleted > 0)
            LogExpired(logger, deleted);
    }

    /// <summary>Tek abonelik: sonraki zaman önce yazılır (aynı abonelik iki kez gönderilmesin), sonra basılır ve gönderilir.</summary>
    internal async Task RunAsync(ReportSubscription subscription, TimeProvider clock, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        subscription.LastRunAt = now;
        try
        {
            subscription.Plan(now);
        }
        catch (Exception ex) when (ex is ReportDefinitionException or TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            subscription.Enabled = false;
            subscription.NextRunAt = null;
            subscription.LastError = ex.Message;
            await subscriptions.UpdateAsync(subscription, cancellationToken).ConfigureAwait(false);
            return;
        }

        await subscriptions.UpdateAsync(subscription, cancellationToken).ConfigureAwait(false);

        try
        {
            await using AsyncServiceScope scope = scopes.CreateAsyncScope();
            IServiceProvider services = scope.ServiceProvider;
            services.GetService<TenantContext>()?.Set(subscription.TenantId);
            ReportJobUser user = JsonSerializer.Deserialize<ReportJobUser>(subscription.IdentityJson)
                ?? new ReportJobUser(subscription.OwnerId, subscription.OwnerName, [], []);
            if (user.UserId != subscription.OwnerId)
                user = user with { UserId = subscription.OwnerId };

            ReportExportResult result = await ReportJobRunner.RenderAsync(
                services, user, subscription.TenantId, subscription.Document, subscription.ParametersJson, subscription.Culture, subscription.Format, cancellationToken)
                .ConfigureAwait(false);

            IEmailSender sender = services.GetRequiredService<IEmailSender>();
            CultureInfo culture = string.IsNullOrWhiteSpace(subscription.Culture) ? CultureInfo.CurrentCulture : CultureInfo.GetCultureInfo(subscription.Culture);
            string subject = string.IsNullOrWhiteSpace(subscription.Subject)
                ? string.Format(culture, options.MailSubject, result.Title, now)
                : subscription.Subject!;
            var message = new EmailMessage(subject)
            {
                HtmlBody = $"<p>{WebUtility.HtmlEncode(result.Title)}</p><p>{WebUtility.HtmlEncode(subscription.Name)} · {result.Pages} {WebUtility.HtmlEncode(ReportText.Get("sayfa", culture))}</p>",
            };
            if (!string.IsNullOrWhiteSpace(options.MailFrom))
                message.From = new EmailAddress(options.MailFrom);
            foreach (string recipient in subscription.RecipientList())
                message.To.Add(new EmailAddress(recipient));
            message.Attachments.Add(new EmailAttachment(result.FileName, result.Content, result.ContentType));
            await sender.SendAsync(message, cancellationToken).ConfigureAwait(false);
            subscription.LastError = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            subscription.LastError = ex.Message;
            LogFailed(logger, ex, subscription.Id, subscription.Name);
        }

        await subscriptions.UpdateAsync(subscription, CancellationToken.None).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Süresi dolan {Count} rapor dışa aktarması silindi.")]
    private static partial void LogExpired(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Rapor aboneliği {Id} ({Name}) gönderilemedi.")]
    private static partial void LogFailed(ILogger logger, Exception exception, Guid id, string name);
}
