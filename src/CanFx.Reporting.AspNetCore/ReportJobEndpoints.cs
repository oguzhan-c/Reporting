// ReportJobEndpoints.cs: kuyruklu dışa aktarma ve zamanlanmış gönderim (abonelik) uçları.
using System.Text.Json;
using CanFx.Reporting.Documents;
using CanFx.Reporting.Jobs;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore;

/// <summary>Görüntüleyiciden e-posta (DevExpress'teki "E-Mail As"): belge dışa aktarılıp ek olarak gönderilir.</summary>
public sealed record ReportDocumentEmailRequest(IReadOnlyList<string> Recipients, ReportDocumentFormat Format = ReportDocumentFormat.Pdf)
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }

    /// <summary>Konu; boşsa raporun başlığı.</summary>
    public string? Subject { get; init; }

    /// <summary>İletinin metni (düz metin).</summary>
    public string? Message { get; init; }
}

/// <summary>Kuyruklu dışa aktarma isteği.</summary>
public sealed record ReportExportJobRequest(string Document, ReportDocumentFormat Format = ReportDocumentFormat.Pdf)
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }
}

public sealed record ReportExportJobDto(
    Guid Id,
    string Document,
    ReportDocumentFormat Format,
    ReportExportStatus Status,
    string? Error,
    DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt,
    DateTimeOffset ExpiresAt,
    int Pages,
    string? FileName);

/// <summary>Abonelik (kaydetme ve güncelleme).</summary>
public sealed record ReportSubscriptionRequest(string Name, string Document, string Schedule, string Recipients)
{
    public ReportDocumentFormat Format { get; init; } = ReportDocumentFormat.Pdf;

    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }

    /// <summary>IANA saat dilimi (<c>Europe/Istanbul</c>); boşsa UTC.</summary>
    public string? TimeZone { get; init; }

    public string? Subject { get; init; }

    public bool Enabled { get; init; } = true;
}

public sealed record ReportSubscriptionDto(
    Guid Id,
    string Name,
    string Document,
    ReportDocumentFormat Format,
    string Schedule,
    string? TimeZone,
    string Recipients,
    string? Subject,
    string? Culture,
    IReadOnlyDictionary<string, JsonElement> Parameters,
    bool Enabled,
    DateTimeOffset? NextRunAt,
    DateTimeOffset? LastRunAt,
    string? LastError);

public static partial class ReportingEndpoints
{
    private static void MapJobs(RouteGroupBuilder group, CanReportingEndpointOptions options)
    {
        RouteGroupBuilder exports = group.MapGroup("/exports");

        exports.MapPost("/", async (ReportExportJobRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (http.RequestServices.GetService<IReportExportService>() is not { } service)
                return NotFound(ReportText.Get("Arka plan dışa aktarma kayıtlı değil (AddReportJobs)."));
            (_, _, IResult? error) = await FindDocumentAsync(scope, http, request?.Document ?? string.Empty).ConfigureAwait(false);
            if (error is not null)
                return error;
            if (ParseCulture(request!.Culture, out _) is { } invalid)
                return invalid;

            try
            {
                ReportExportJob job = await service.EnqueueAsync(
                    new CanFx.Reporting.Jobs.ReportExportRequest(request.Document, request.Format) { Parameters = request.Parameters, Culture = request.Culture },
                    http.RequestAborted).ConfigureAwait(false);
                return TypedResults.Accepted($"{http.Request.PathBase}{http.Request.Path.Value?.TrimEnd('/')}/{job.Id}", ToDto(job, scope));
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }
            catch (ReportAccessDeniedException e)
            {
                return Forbidden(e.Message);
            }
        });

        exports.MapGet("/", async (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting || scope.User.Id is null)
                return Forbidden();
            if (http.RequestServices.GetService<IReportExportStore>() is not { } store)
                return TypedResults.Ok(Array.Empty<ReportExportJobDto>());
            IReadOnlyList<ReportExportJob> jobs = await store.ListAsync(scope.TenantId, scope.User.Id, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(jobs.Select(j => ToDto(j, scope)).ToArray());
        });

        exports.MapGet("/{id:guid}", async (Guid id, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportExportJob? job, IResult? error) = await OwnJobAsync(scope, http, id).ConfigureAwait(false);
            return error ?? TypedResults.Ok(ToDto(job!, scope));
        });

        exports.MapGet("/{id:guid}/file", async (Guid id, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportExportJob? job, IResult? error) = await OwnJobAsync(scope, http, id).ConfigureAwait(false);
            if (error is not null)
                return error;
            if (job!.Status != ReportExportStatus.Completed || job.Content is null)
                return TypedResults.Problem(detail: ReportText.Get("Dışa aktarma henüz tamamlanmadı."), statusCode: StatusCodes.Status409Conflict, title: ReportText.Get("Hazır değil"));
            return TypedResults.File(job.Content, job.ContentType ?? "application/octet-stream", job.FileName ?? "rapor");
        });

        MapSubscriptions(group.MapGroup("/subscriptions"), options);

        // Görüntüleyiciden e-posta: istek sahibinin yetkisiyle üretilir, dışa aktarılıp ek olarak gönderilir (en çok 20 alıcı).
        group.MapPost("/documents/{name}/email", async (string name, ReportDocumentEmailRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (http.RequestServices.GetService<CanFx.Mailing.IEmailSender>() is not { } sender)
                return NotFound(ReportText.Get("E-posta gönderimi kayıtlı değil (IEmailSender)."));
            List<string> recipients = request?.Recipients?.Select(r => r.Trim()).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
            if (recipients.Count is 0 or > 20 || recipients.Any(r => !System.Net.Mail.MailAddress.TryCreate(r, out _)))
                return Invalid(ReportText.Get("1 ile 20 arasında geçerli e-posta adresi verin."), null);

            (PrintedDocument? printed, IReportDocumentService? service, IResult? error) =
                await RenderDocumentAsync(scope, http, name, request!.Parameters, request.Culture).ConfigureAwait(false);
            if (error is not null)
                return error;

            string title = FirstText(printed!.Title, name) ?? name;
            byte[] file;
            try
            {
                file = ReportDocumentExporter.Export(printed, request.Format, service!.Fonts, scope.Clock.GetUtcNow(), images: http.RequestServices.GetService<IReportImageRenderer>());
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }

            var message = new CanFx.Mailing.EmailMessage(string.IsNullOrWhiteSpace(request.Subject) ? title : request.Subject.Trim())
            {
                HtmlBody = $"<p>{System.Net.WebUtility.HtmlEncode(request.Message ?? title).Replace("\n", "<br>", StringComparison.Ordinal)}</p>",
            };
            if (http.RequestServices.GetService<ReportJobOptions>()?.MailFrom is { Length: > 0 } from)
                message.From = new CanFx.Mailing.EmailAddress(from);
            foreach (string recipient in recipients)
                message.To.Add(new CanFx.Mailing.EmailAddress(recipient));
            message.Attachments.Add(new CanFx.Mailing.EmailAttachment(FileName(title) + ReportDocumentExporter.FileExtension(request.Format, file), file, ReportDocumentExporter.ContentType(request.Format, file)));
            await sender.SendAsync(message, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.NoContent();
        });
    }

    /// <summary>İş yoksa ya da başkasınınsa 404.</summary>
    private static async Task<(ReportExportJob? Job, IResult? Error)> OwnJobAsync(Scope scope, HttpContext http, Guid id)
    {
        if (!scope.Access.CanUseReporting || scope.User.Id is null)
            return (null, Forbidden());
        if (http.RequestServices.GetService<IReportExportStore>() is not { } store
            || await store.FindAsync(id, http.RequestAborted).ConfigureAwait(false) is not { } job
            || job.UserId != scope.User.Id
            || job.TenantId != scope.TenantId
            || job.ExpiresAt <= scope.Clock.GetUtcNow())
        {
            return (null, NotFound(ReportText.Get("Dışa aktarma bulunamadı.")));
        }

        return (job, null);
    }

    /// <summary>Uygulama yeniden başladıysa yarıda kalan iş başarısız görünür.</summary>
    private static ReportExportJobDto ToDto(ReportExportJob job, Scope scope)
    {
        ReportExportStatus status = job.Status;
        string? error = job.Error;
        TimeSpan stale = scope.Jobs?.StaleAfter ?? TimeSpan.FromMinutes(30);
        if (status is ReportExportStatus.Queued or ReportExportStatus.Running && (job.StartedAt ?? job.CreatedAt) + stale < scope.Clock.GetUtcNow())
        {
            status = ReportExportStatus.Failed;
            error = ReportText.Get("Dışa aktarma yarıda kaldı; yeniden dene.");
        }

        return new ReportExportJobDto(job.Id, job.Document, job.Format, status, error, job.CreatedAt, job.CompletedAt, job.ExpiresAt, job.Pages, job.FileName);
    }

    // ------------------------------------------------------------------ abonelikler

    private static void MapSubscriptions(RouteGroupBuilder subscriptions, CanReportingEndpointOptions options)
    {
        subscriptions.MapGet("/", async (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanSubscribe || scope.User.Id is null)
                return Forbidden();
            if (http.RequestServices.GetService<IReportSubscriptionStore>() is not { } store)
                return TypedResults.Ok(Array.Empty<ReportSubscriptionDto>());
            IReadOnlyList<ReportSubscription> list = await store.ListAsync(scope.TenantId, scope.User.Id, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(list.Select(s => ToDto(s)).ToArray());
        });

        subscriptions.MapPost("/", async (ReportSubscriptionRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (await ValidateSubscriptionAsync(scope, http, request, options).ConfigureAwait(false) is { } error)
                return error;
            IReportSubscriptionStore store = http.RequestServices.GetRequiredService<IReportSubscriptionStore>();
            var subscription = new ReportSubscription { TenantId = scope.TenantId, OwnerId = scope.User.Id!, CreatedAt = scope.Clock.GetUtcNow() };
            Apply(subscription, request, scope);
            await store.AddAsync(subscription, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Created($"{http.Request.PathBase}{http.Request.Path.Value?.TrimEnd('/')}/{subscription.Id}", ToDto(subscription));
        });

        subscriptions.MapPut("/{id:guid}", async (Guid id, ReportSubscriptionRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportSubscription? subscription, IResult? notFound) = await OwnSubscriptionAsync(scope, http, id).ConfigureAwait(false);
            if (notFound is not null)
                return notFound;
            if (await ValidateSubscriptionAsync(scope, http, request, options).ConfigureAwait(false) is { } error)
                return error;
            Apply(subscription!, request, scope);
            await http.RequestServices.GetRequiredService<IReportSubscriptionStore>().UpdateAsync(subscription!, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(ToDto(subscription!));
        });

        subscriptions.MapDelete("/{id:guid}", async (Guid id, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportSubscription? subscription, IResult? notFound) = await OwnSubscriptionAsync(scope, http, id).ConfigureAwait(false);
            if (notFound is not null)
                return notFound;
            await http.RequestServices.GetRequiredService<IReportSubscriptionStore>().DeleteAsync(subscription!, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.NoContent();
        });

        // Hemen gönder: sonraki zaman şimdi yapılır, zamanlayıcı bir dakika içinde alır.
        subscriptions.MapPost("/{id:guid}/run", async (Guid id, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportSubscription? subscription, IResult? notFound) = await OwnSubscriptionAsync(scope, http, id).ConfigureAwait(false);
            if (notFound is not null)
                return notFound;
            subscription!.Enabled = true;
            subscription.NextRunAt = scope.Clock.GetUtcNow();
            await http.RequestServices.GetRequiredService<IReportSubscriptionStore>().UpdateAsync(subscription, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Accepted((string?)null, ToDto(subscription));
        });
    }

    private static async Task<(ReportSubscription? Subscription, IResult? Error)> OwnSubscriptionAsync(Scope scope, HttpContext http, Guid id)
    {
        if (!scope.Access.CanSubscribe || scope.User.Id is null)
            return (null, Forbidden());
        if (http.RequestServices.GetService<IReportSubscriptionStore>() is not { } store
            || await store.FindAsync(id, http.RequestAborted).ConfigureAwait(false) is not { } subscription
            || subscription.OwnerId != scope.User.Id
            || subscription.TenantId != scope.TenantId)
        {
            return (null, NotFound(ReportText.Get("Abonelik bulunamadı.")));
        }

        return (subscription, null);
    }

    private static async Task<IResult?> ValidateSubscriptionAsync(Scope scope, HttpContext http, ReportSubscriptionRequest? request, CanReportingEndpointOptions options)
    {
        if (!scope.Access.CanSubscribe || scope.User.Id is null)
            return Forbidden(ReportText.Get("Rapor aboneliği yetkin yok."));
        if (http.RequestServices.GetService<IReportSubscriptionStore>() is null)
            return NotFound(ReportText.Get("Zamanlanmış gönderim kayıtlı değil (AddReportJobs)."));
        if (request is null)
            return Invalid(ReportText.Get("Abonelik boş."));

        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > ReportSubscription.NameMaxLength)
            errors["name"] = [ReportText.Format("Ad zorunlu, en fazla {0} karakter.", ReportSubscription.NameMaxLength)];
        if (!CronSchedule.TryParse(request.Schedule ?? string.Empty, out _))
            errors["schedule"] = [ReportText.Format("Zamanlama geçersiz: '{0}' (beş alan: dakika saat gün ay haftanın-günü).", request.Schedule)];
        if (!string.IsNullOrWhiteSpace(request.TimeZone) && !TimeZoneInfo.TryFindSystemTimeZoneById(request.TimeZone, out _))
            errors["timeZone"] = [ReportText.Format("'{0}' saat dilimi tanınmıyor.", request.TimeZone)];
        string[] recipients = (request.Recipients ?? string.Empty).Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (recipients.Length == 0 || recipients.Length > options.MaxSubscriptionRecipients || recipients.Any(r => !IsEmail(r)))
            errors["recipients"] = [ReportText.Format("1 ile {0} arasında geçerli e-posta adresi gerekli.", options.MaxSubscriptionRecipients)];
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        if (ParseCulture(request.Culture, out _) is { } invalid)
            return invalid;
        (_, _, IResult? error) = await FindDocumentAsync(scope, http, request.Document).ConfigureAwait(false);
        return error;
    }

    private static bool IsEmail(string text)
    {
        int at = text.IndexOf('@', StringComparison.Ordinal);
        return at > 0 && at == text.LastIndexOf('@') && at < text.Length - 3 && text.IndexOf('.', at) > at + 1 && !text.Any(char.IsWhiteSpace) && text.Length <= 254;
    }

    private static void Apply(ReportSubscription subscription, ReportSubscriptionRequest request, Scope scope)
    {
        subscription.Name = request.Name.Trim();
        subscription.Document = request.Document;
        subscription.Format = request.Format;
        subscription.Schedule = request.Schedule.Trim();
        subscription.TimeZone = string.IsNullOrWhiteSpace(request.TimeZone) ? null : request.TimeZone.Trim();
        subscription.Recipients = request.Recipients.Trim();
        subscription.Subject = string.IsNullOrWhiteSpace(request.Subject) ? null : request.Subject.Trim();
        subscription.Culture = string.IsNullOrWhiteSpace(request.Culture) ? null : request.Culture.Trim();
        subscription.ParametersJson = JsonSerializer.Serialize(request.Parameters ?? new Dictionary<string, JsonElement>());
        subscription.Enabled = request.Enabled;
        subscription.OwnerName = scope.User.UserName;
        subscription.IdentityJson = JsonSerializer.Serialize(ReportJobUser.From(scope.User));
        subscription.LastError = null;
        subscription.Plan(scope.Clock.GetUtcNow());
    }

    private static ReportSubscriptionDto ToDto(ReportSubscription s) => new(
        s.Id,
        s.Name,
        s.Document,
        s.Format,
        s.Schedule,
        s.TimeZone,
        s.Recipients,
        s.Subject,
        s.Culture,
        JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(s.ParametersJson) ?? new Dictionary<string, JsonElement>(),
        s.Enabled,
        s.NextRunAt,
        s.LastRunAt,
        s.LastError);
}
