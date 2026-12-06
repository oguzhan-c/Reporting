using System.Globalization;
using System.Text.Json;
using CanFx.Application;
using CanFx.Reporting.Export;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore;

/// <summary>Raporlama uçlarının ayarları.</summary>
public sealed class CanReportingEndpointOptions
{
    /// <summary>Her şeye erişen rol (kaynak yetkilerini geçer, paylaşılan raporları silebilir). Boşsa yok.</summary>
    public string? AdminRole { get; set; } = "Admin";

    /// <summary>Raporlamayı kullanmak için genel yetki (ör. <c>"reports.view"</c>); boşsa giriş yapmış herkes.</summary>
    public string? Permission { get; set; }

    /// <summary>Raporu tenant'taki herkesle paylaşmak için gereken yetki; boşsa herkes paylaşabilir.</summary>
    public string? SharePermission { get; set; }

    /// <summary>Kullanıcı başına en fazla kayıtlı rapor.</summary>
    public int MaxSavedReportsPerUser { get; set; } = 200;

    /// <summary>
    /// Belge raporlarını veritabanına kaydetmek / silmek (web tasarımcısı, tenant'a özel rapor) için yetki; boşsa yalnızca
    /// <see cref="AdminRole"/>.
    /// </summary>
    public string? DesignPermission { get; set; }

    /// <summary>Zamanlanmış gönderim (abonelik) oluşturmak için yetki; boşsa raporlamayı kullanan herkes.</summary>
    public string? SubscribePermission { get; set; }

    /// <summary>Bir abonelikte en fazla alıcı.</summary>
    public int MaxSubscriptionRecipients { get; set; } = 20;
}

public sealed record ReportSourceDto(string Name, string Caption);

public sealed record ReportSourceDetailDto(string Name, string Caption, IReadOnlyList<ReportField> Fields)
{
    /// <summary>Adıyla kullanılan ölçüler (anlam katmanı): tasarımcıda değer olarak seçilir.</summary>
    public IReadOnlyList<ReportMetric> Metrics { get; init; } = [];
}

/// <param name="Definition">Rapor.</param>
public sealed record ReportRunRequest(ReportDefinition Definition)
{
    /// <summary>Parametre değerleri (ad → değer; çok değerlide dizi). Verilmeyenlere varsayılan uygulanır.</summary>
    public Dictionary<string, JsonElement>? Parameters { get; init; }
}

/// <summary>Pivot hücresinin ayrıntı satırları: tanım, parametreler, hücrenin satır / sütun anahtarları ve sayfalama.</summary>
/// <param name="Definition">Rapor tanımı (çalıştırılanla aynı).</param>
public sealed record ReportDrillDownRunRequest(ReportDefinition Definition)
{
    /// <summary>Parametre değerleri.</summary>
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    /// <summary>Hücrenin satır başlığındaki anahtarlar (<see cref="ReportHeader.Keys"/>); boşsa genel toplam satırı.</summary>
    public List<JsonElement>? RowKeys { get; init; }

    /// <summary>Hücrenin sütun başlığındaki anahtarlar; boşsa genel toplam sütunu.</summary>
    public List<JsonElement>? ColumnKeys { get; init; }

    /// <summary>Atlanacak satır sayısı.</summary>
    public int Offset { get; init; }

    /// <summary>Sayfa boyutu (varsayılan 100, en fazla 10 000).</summary>
    public int Limit { get; init; } = 100;

    /// <summary>Sıralama alanı.</summary>
    public string? SortField { get; init; }

    /// <summary>Azalan sıralama.</summary>
    public bool SortDescending { get; init; }

    /// <summary>Yalnızca bu alanlar (boşsa tümü).</summary>
    public List<string>? Fields { get; init; }
}

/// <summary>Kayıtlı raporu çalıştırma.</summary>
public sealed record SavedReportRunRequest
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }
}

/// <summary>Kayıtlı raporu dışa aktarma.</summary>
public sealed record SavedReportExportRequest(ReportExportFormat Format = ReportExportFormat.Xlsx)
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Title { get; init; }

    public string? Subtitle { get; init; }

    public PdfPageSize PdfPageSize { get; init; } = PdfPageSize.A4Landscape;
}

/// <summary>Tanım denetiminin sonucu (<c>POST /validate</c>).</summary>
/// <param name="Valid">Hata yok.</param>
/// <param name="Errors">Bütün hatalar.</param>
public sealed record ReportValidationDto(bool Valid, IReadOnlyList<string> Errors);

/// <param name="Definition">Rapor.</param>
/// <param name="Format">Dosya biçimi.</param>
public sealed record ReportExportRequest(ReportDefinition Definition, ReportExportFormat Format = ReportExportFormat.Xlsx)
{
    /// <summary>Parametre değerleri.</summary>
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Title { get; init; }

    /// <summary>Başlık altı satırı (ör. filtre özeti).</summary>
    public string? Subtitle { get; init; }

    public PdfPageSize PdfPageSize { get; init; } = PdfPageSize.A4Landscape;
}

public sealed record SaveReportRequest(string Name, ReportDefinition Definition)
{
    public string? Description { get; init; }

    public bool IsShared { get; init; }
}

public sealed record SavedReportSummaryDto(
    Guid Id,
    string Name,
    string? Description,
    string DataSource,
    bool IsShared,
    bool IsOwner,
    bool CanEdit,
    string? OwnerName,
    DateTimeOffset UpdatedAt);

public sealed record SavedReportDto(
    Guid Id,
    string Name,
    string? Description,
    string DataSource,
    bool IsShared,
    bool IsOwner,
    bool CanEdit,
    string? OwnerName,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    ReportDefinition Definition);

public static partial class ReportingEndpoints
{
    /// <summary>
    /// Raporlama uçları (hepsi giriş ister):
    /// <list type="bullet">
    /// <item><c>GET  /sources</c>, <c>GET /sources/{name}</c>: kullanıcının erişebildiği veri kaynakları ve alanları.</item>
    /// <item><c>POST /run</c>: <see cref="ReportRunRequest"/> (tanım + parametreler), <see cref="ReportResult"/> döner.</item>
    /// <item><c>POST /drilldown</c>: pivot hücresini oluşturan ham satırlar (<see cref="ReportDrillDownRunRequest"/>), sayfalı ve sıralı.</item>
    /// <item><c>POST /export</c>: tanımı çalıştırıp CSV, Excel ya da PDF dosyası döner (alt başlık verilmezse parametre değerleri).</item>
    /// <item><c>POST /validate</c>: tanımı denetler, tüm hataları döner (tasarımcı).</item>
    /// <item><c>POST /parameters/{name}/options</c>: parametrenin seçenekleri (kademeli: diğer parametrelerin değerleriyle).</item>
    /// <item><c>GET /functions</c>: ifade fonksiyonları (ifade editörü).</item>
    /// <item><c>GET /documents</c>, <c>/documents/{name}</c>: belge raporları (<c>.cfxreport</c>); <c>POST /documents/{name}/pages</c>
    /// sayfalar (görüntüleyici), <c>POST /documents/{name}/export</c> PDF / HTML / Excel / CSV; <c>PUT/DELETE /documents/{name}</c>
    /// veritabanına kaydetme (tasarım yetkisiyle).</item>
    /// <item><c>POST /exports</c>: kuyruklu dışa aktarma (büyük raporlar), <c>GET /exports/{id}</c> durum, <c>/file</c> dosya.</item>
    /// <item><c>GET/POST /subscriptions</c>, <c>PUT/DELETE /subscriptions/{id}</c>: zamanlanmış e-posta gönderimi.</item>
    /// <item><c>GET /dashboards</c>, <c>/dashboards/{name}</c>, <c>POST /dashboards/{name}/run</c>: gösterge panelleri.</item>
    /// <item><c>GET/POST /saved</c>, <c>GET/PUT/DELETE /saved/{id}</c>: kaydedilmiş raporlar (kendi + paylaşılan);
    /// <c>POST /saved/{id}/run</c>, <c>POST /saved/{id}/export</c>: parametrelerle çalıştırma.</item>
    /// </list>
    /// Kaynak yetkisi (<see cref="IReportDataSource.Permission"/>) her çalıştırmada denetlenir; kayıtlı raporlar tenant'a
    /// göre ayrılır. Hatalar ProblemDetails (400 geçersiz tanım, 403 yetki yok, 404 yok).
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddCanReporting()
    ///     .AddSource("sales", sp =&gt; sp.GetRequiredService&lt;AppDbContext&gt;().SalesRows, o =&gt; o.Permission = "reports.sales")
    ///     .UseEntityFrameworkStore&lt;AppDbContext&gt;();
    /// app.MapCanReporting("/api/reporting");
    /// </code>
    /// </example>
    public static RouteGroupBuilder MapCanReporting(this IEndpointRouteBuilder endpoints, string basePath = "/api/reporting", Action<CanReportingEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var options = new CanReportingEndpointOptions();
        configure?.Invoke(options);

        RouteGroupBuilder group = endpoints.MapGroup(basePath).WithTags("Reporting").RequireAuthorization();

        group.MapGet("/sources", (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting)
                return Forbidden();
            return TypedResults.Ok(scope.Reports.DataSources.Where(scope.Access.CanUse).Select(s => new ReportSourceDto(s.Name, s.Caption)).ToArray());
        });

        group.MapGet("/sources/{name}", (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (Source(scope, name, out IReportDataSource? source) is { } error)
                return error;
            return TypedResults.Ok(new ReportSourceDetailDto(source!.Name, source.Caption, source.Fields) { Metrics = source.Metrics });
        });

        group.MapPost("/run", async (ReportRunRequest request, HttpContext http) =>
        {
            (ReportResult? result, IResult? error) = await RunAsync(request?.Definition, request?.Parameters, new Scope(http, options), http.RequestAborted).ConfigureAwait(false);
            return error ?? TypedResults.Ok(result);
        });

        group.MapPost("/drilldown", async (ReportDrillDownRunRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (request?.Definition is null)
                return Invalid(ReportText.Get("Rapor tanımı boş."));
            if (Source(scope, request.Definition.DataSource, out _) is { } error)
                return error;
            if (LookupSources(scope, request.Definition) is { } lookupError)
                return lookupError;

            var drill = new ReportDrillDownRequest
            {
                RowKeys = request.RowKeys?.Select(k => (object?)k).ToList() ?? [],
                ColumnKeys = request.ColumnKeys?.Select(k => (object?)k).ToList() ?? [],
                Options = new ReportDrillDownOptions
                {
                    Offset = request.Offset,
                    Limit = request.Limit,
                    SortField = request.SortField,
                    SortDescending = request.SortDescending,
                    Fields = request.Fields,
                },
            };

            try
            {
                ReportDrillDownResult result = await scope.Reports
                    .DrillDownAsync(request.Definition, drill, Values(request.Parameters), http.RequestAborted)
                    .ConfigureAwait(false);
                return TypedResults.Ok(result);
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

        group.MapPost("/export", async (ReportExportRequest request, HttpContext http) =>
        {
            if (request?.Definition is null)
                return Invalid(ReportText.Get("Rapor tanımı boş."));

            var scope = new Scope(http, options);
            return await ExportAsync(request.Definition, request.Parameters, request.Format, request.Title, request.Subtitle, request.PdfPageSize, scope, http.RequestAborted).ConfigureAwait(false);
        });

        group.MapPost("/validate", (ReportDefinition definition, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (definition is null)
                return Invalid(ReportText.Get("Rapor tanımı boş."));
            if (Source(scope, definition.DataSource, out IReportDataSource? source) is { } error)
                return error;
            IReadOnlyList<string> errors = definition.Validate(source!.Fields, scope.ReportingOptions.ExpressionLimits, scope.ReportingOptions.Functions);
            return TypedResults.Ok(new ReportValidationDto(errors.Count == 0, errors));
        });

        group.MapPost("/parameters/{name}/options", async (string name, ReportRunRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (request?.Definition is null)
                return Invalid(ReportText.Get("Rapor tanımı boş."));
            if (Source(scope, request.Definition.DataSource, out _) is { } error)
                return error;
            if (LookupSources(scope, request.Definition) is { } lookupError)
                return lookupError;

            try
            {
                IReadOnlyList<ReportParameterOption> list = await scope.Reports
                    .GetParameterOptionsAsync(request.Definition, name, Values(request.Parameters), http.RequestAborted)
                    .ConfigureAwait(false);
                return TypedResults.Ok(list);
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

        group.MapGet("/functions", (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting)
                return Forbidden();
            return TypedResults.Ok(ReportExpression.DescribeFunctions(scope.ReportingOptions.Functions.Values));
        });

        MapSaved(group.MapGroup("/saved"), options);
        MapDocuments(group.MapGroup("/documents"), options);
        MapTemplates(group.MapGroup("/templates"), options);
        MapJobs(group, options);
        MapDashboards(group.MapGroup("/dashboards"), options);
        MapFonts(group.MapGroup("/fonts"), options);
        return group;
    }

    // ------------------------------------------------------------------ kaydedilmiş raporlar

    private static void MapSaved(RouteGroupBuilder saved, CanReportingEndpointOptions options)
    {
        saved.MapGet("/", async (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting || scope.User.Id is null)
                return Forbidden();

            IReadOnlyList<SavedReport> list = await scope.Store.ListAsync(scope.TenantId, scope.User.Id, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(list
                .Where(r => scope.Reports.Find(r.DataSource) is { } source && scope.Access.CanUse(source))
                .Select(r => new SavedReportSummaryDto(r.Id, r.Name, r.Description, r.DataSource, r.IsShared, r.OwnerId == scope.User.Id, scope.Access.CanEdit(r), r.OwnerName, r.UpdatedAt))
                .ToArray());
        });

        saved.MapGet("/{id:guid}", async (Guid id, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            SavedReport? report = await scope.Store.FindAsync(id, http.RequestAborted).ConfigureAwait(false);
            if (Visible(report, scope) is { } error)
                return error;
            return TypedResults.Ok(ToDto(report!, scope.Access));
        });

        saved.MapPost("/", async (SaveReportRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (Validate(request, scope) is { } error)
                return error;

            IReadOnlyList<SavedReport> existing = await scope.Store.ListAsync(scope.TenantId, scope.User.Id!, http.RequestAborted).ConfigureAwait(false);
            if (existing.Count(r => r.OwnerId == scope.User.Id) >= options.MaxSavedReportsPerUser)
                return Invalid(ReportText.Format("En fazla {0} rapor kaydedilebilir.", options.MaxSavedReportsPerUser));

            DateTimeOffset now = scope.Clock.GetUtcNow();
            var report = new SavedReport
            {
                TenantId = scope.TenantId,
                OwnerId = scope.User.Id!,
                OwnerName = scope.User.UserName ?? scope.User.Email,
                CreatedAt = now,
            };
            Apply(report, request, now);
            await scope.Store.AddAsync(report, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Created($"{http.Request.PathBase}{http.Request.Path.Value?.TrimEnd('/')}/{report.Id}", ToDto(report, scope.Access));
        });

        saved.MapPut("/{id:guid}", async (Guid id, SaveReportRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            SavedReport? report = await scope.Store.FindAsync(id, http.RequestAborted).ConfigureAwait(false);
            if (Visible(report, scope) is { } notFound)
                return notFound;
            if (!scope.Access.CanEdit(report!))
                return Forbidden(ReportText.Get("Raporu yalnızca sahibi değiştirebilir."));
            if (Validate(request, scope) is { } error)
                return error;

            Apply(report!, request, scope.Clock.GetUtcNow());
            await scope.Store.UpdateAsync(report!, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(ToDto(report!, scope.Access));
        });

        saved.MapPost("/{id:guid}/run", async (Guid id, SavedReportRunRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            SavedReport? report = await scope.Store.FindAsync(id, http.RequestAborted).ConfigureAwait(false);
            if (Visible(report, scope) is { } notFound)
                return notFound;
            if (ReadDefinition(report!, out ReportDefinition? definition) is { } invalid)
                return invalid;

            (ReportResult? result, IResult? error) = await RunAsync(definition, request?.Parameters, scope, http.RequestAborted).ConfigureAwait(false);
            return error ?? TypedResults.Ok(result! with { Title = result!.Title ?? report!.Name });
        });

        saved.MapPost("/{id:guid}/export", async (Guid id, SavedReportExportRequest request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            SavedReport? report = await scope.Store.FindAsync(id, http.RequestAborted).ConfigureAwait(false);
            if (Visible(report, scope) is { } notFound)
                return notFound;
            if (ReadDefinition(report!, out ReportDefinition? definition) is { } invalid)
                return invalid;

            return await ExportAsync(definition!, request?.Parameters, request?.Format ?? ReportExportFormat.Xlsx, FirstText(request?.Title, report!.Name),
                request?.Subtitle, request?.PdfPageSize ?? PdfPageSize.A4Landscape, scope, http.RequestAborted).ConfigureAwait(false);
        });

        saved.MapDelete("/{id:guid}", async (Guid id, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            SavedReport? report = await scope.Store.FindAsync(id, http.RequestAborted).ConfigureAwait(false);
            if (Visible(report, scope) is { } notFound)
                return notFound;
            if (!scope.Access.CanEdit(report!))
                return Forbidden(ReportText.Get("Raporu yalnızca sahibi silebilir."));

            await scope.Store.DeleteAsync(report!, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.NoContent();
        });
    }

    private static IResult? Validate(SaveReportRequest? request, Scope scope)
    {
        Access access = scope.Access;
        if (!access.CanUseReporting || access.User.Id is null)
            return Forbidden();
        if (request?.Definition is null)
            return Invalid(ReportText.Get("Rapor tanımı boş."));

        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name))
            errors["name"] = [ReportText.Get("Rapor adı zorunlu.")];
        else if (request.Name.Trim().Length > SavedReport.NameMaxLength)
            errors["name"] = [ReportText.Format("Rapor adı en fazla {0} karakter olabilir.", SavedReport.NameMaxLength)];
        if (request.Description?.Length > SavedReport.DescriptionMaxLength)
            errors["description"] = [ReportText.Format("Açıklama en fazla {0} karakter olabilir.", SavedReport.DescriptionMaxLength)];
        if (errors.Count > 0)
            return TypedResults.ValidationProblem(errors);

        if (Source(scope, request.Definition.DataSource, out _) is { } error)
            return error;
        if (request.IsShared && !access.CanShare)
            return Forbidden(ReportText.Get("Rapor paylaşma yetkin yok."));
        return null;
    }

    private static void Apply(SavedReport report, SaveReportRequest request, DateTimeOffset now)
    {
        report.Name = request.Name.Trim();
        report.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        report.IsShared = request.IsShared;
        report.WriteDefinition(request.Definition);
        report.UpdatedAt = now;
    }

    /// <summary>Rapor yoksa, başka tenant'taysa, başkasınınsa ve paylaşılmamışsa ya da kaynağına erişim yoksa 404.</summary>
    private static IResult? Visible(SavedReport? report, Scope scope)
    {
        Access access = scope.Access;
        if (!access.CanUseReporting || access.User.Id is null)
            return Forbidden();
        if (report is null
            || report.TenantId != scope.TenantId
            || (report.OwnerId != access.User.Id && !report.IsShared)
            || scope.Reports.Find(report.DataSource) is not { } source
            || !access.CanUse(source))
        {
            return NotFound(ReportText.Get("Rapor bulunamadı."));
        }

        return null;
    }

    private static IResult? ReadDefinition(SavedReport report, out ReportDefinition? definition)
    {
        try
        {
            definition = report.ReadDefinition();
            return null;
        }
        catch (ReportDefinitionException e)
        {
            definition = null;
            return Invalid(e.Message);
        }
    }

    private static SavedReportDto ToDto(SavedReport r, Access access) =>
        new(r.Id, r.Name, r.Description, r.DataSource, r.IsShared, r.OwnerId == access.User.Id, access.CanEdit(r), r.OwnerName, r.CreatedAt, r.UpdatedAt, r.ReadDefinition());

    // ------------------------------------------------------------------ ortak

    private static async Task<(ReportResult? Result, IResult? Error)> RunAsync(
        ReportDefinition? definition, Dictionary<string, JsonElement>? parameters, Scope scope, CancellationToken ct)
    {
        if (definition is null)
            return (null, Invalid(ReportText.Get("Rapor tanımı boş.")));
        if (Source(scope, definition.DataSource, out _) is { } error)
            return (null, error);
        if (LookupSources(scope, definition) is { } lookupError)
            return (null, lookupError);

        try
        {
            return (await scope.Reports.RunAsync(definition, Values(parameters), ct).ConfigureAwait(false), null);
        }
        catch (ReportDefinitionException e)
        {
            return (null, Invalid(e.Message, e.Errors));
        }
        catch (ReportAccessDeniedException e)
        {
            return (null, Forbidden(e.Message));
        }
    }

    private static async Task<IResult> ExportAsync(
        ReportDefinition definition,
        Dictionary<string, JsonElement>? parameters,
        ReportExportFormat format,
        string? title,
        string? subtitle,
        PdfPageSize pageSize,
        Scope scope,
        CancellationToken ct)
    {
        (ReportResult? result, IResult? error) = await RunAsync(definition, parameters, scope, ct).ConfigureAwait(false);
        if (error is not null)
            return error;

        CultureInfo culture = CultureInfo.CurrentCulture;
        string name = FirstText(title, definition.Title, scope.Reports.Find(definition.DataSource!)?.Caption) ?? ReportText.Get("Rapor", culture);
        byte[] file = ReportExporter.Export(result!, format, new ReportExportOptions
        {
            Culture = culture,
            Title = name,
            Subtitle = subtitle ?? ParameterSummary(definition, result!.Parameters, culture),
            PdfPageSize = pageSize,
            GeneratedAt = scope.Clock.GetLocalNow(),
        });
        return TypedResults.File(file, ReportExporter.ContentType(format), FileName(name) + ReportExporter.FileExtension(format));
    }

    /// <summary>Dışa aktarmada alt başlık: "Başlangıç: 01.01.2026 · Ülkeler: TR, DE" (gizli ve boş parametreler hariç).</summary>
    internal static string? ParameterSummary(ReportDefinition definition, IReadOnlyDictionary<string, object?>? values, CultureInfo culture)
    {
        if (values is null || values.Count == 0)
            return null;

        var parts = new List<string>();
        foreach (ReportParameter parameter in definition.Parameters.Where(p => !p.Hidden))
        {
            if (!values.TryGetValue(parameter.Name, out object? value) || value is null)
                continue;
            IEnumerable<object?> items = value is IReadOnlyList<object?> list ? list : [value];
            string text = string.Join(", ", items.Select(v => Display(parameter, v, culture)));
            if (text.Length > 0)
                parts.Add($"{parameter.DisplayName}: {text}");
        }

        return parts.Count == 0 ? null : string.Join(" · ", parts);
    }

    private static string Display(ReportParameter parameter, object? value, CultureInfo culture)
    {
        if (parameter.Options.FirstOrDefault(o => Equals(Normalize(o.Value), value) && o.Label is not null) is { } option)
            return option.Label!;
        return value switch
        {
            DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("d", culture) : d.ToString("g", culture),
            IFormattable f => f.ToString(null, culture),
            _ => value?.ToString() ?? string.Empty,
        };

        static object? Normalize(object? v) => v switch
        {
            JsonElement { ValueKind: JsonValueKind.String } e => e.GetString(),
            JsonElement { ValueKind: JsonValueKind.Number } e => e.GetDecimal(),
            _ => v,
        };
    }

    /// <summary>Parametrelerin seçenek kaynakları da kullanıcının erişebildiği kaynaklar olmalı.</summary>
    private static IResult? LookupSources(Scope scope, ReportDefinition definition)
    {
        foreach (ReportParameter parameter in definition.Parameters)
        {
            if (parameter.Lookup?.DataSource is { Length: > 0 } name && Source(scope, name, out _) is { } error)
                return error;
        }

        return null;
    }

    private static IReadOnlyDictionary<string, object?>? Values(Dictionary<string, JsonElement>? parameters) =>
        parameters?.ToDictionary(p => p.Key, p => (object?)p.Value, StringComparer.OrdinalIgnoreCase);

    private static IResult? Source(Scope scope, string? name, out IReportDataSource? source)
    {
        Access access = scope.Access;
        IReportService reports = scope.Reports;
        source = null;
        if (!access.CanUseReporting)
            return Forbidden();
        if (string.IsNullOrWhiteSpace(name) || reports.Find(name) is not { } found)
            return NotFound(ReportText.Format("'{0}' veri kaynağı yok.", name));
        if (!access.CanUse(found))
            return Forbidden(ReportText.Get("Bu veri kaynağına erişim yetkin yok."));
        source = found;
        return null;
    }

    private static string? FirstText(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));

    /// <summary>Dosya adı: geçersiz karakterler <c>_</c>, en çok 80 karakter.</summary>
    internal static string FileName(string title)
    {
        char[] invalid = [.. Path.GetInvalidFileNameChars(), '"', '\\', '/', ':', '*', '?', '<', '>', '|'];
        string name = new(title.Trim().Select(c => invalid.Contains(c) || char.IsControl(c) ? '_' : c).ToArray());
        name = name.Length > 80 ? name[..80] : name;
        return string.IsNullOrWhiteSpace(name) ? ReportText.Get("rapor") : name;
    }

    private static IResult Invalid(string detail, IReadOnlyList<string>? errors = null)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = "report.invalid" };
        if (errors is { Count: > 0 })
            extensions["errors"] = errors;
        return TypedResults.Problem(detail: detail, statusCode: StatusCodes.Status400BadRequest, title: ReportText.Get("Geçersiz rapor"), extensions: extensions);
    }

    // Varsayılan parametre sabit olmalı; çeviri çağrı anında yapılır.
    private static IResult Forbidden(string? detail = null) =>
        TypedResults.Problem(detail: detail ?? ReportText.Get("Raporlama yetkin yok."), statusCode: StatusCodes.Status403Forbidden, title: ReportText.Get("Yetki yok"), extensions: new Dictionary<string, object?> { ["code"] = "report.forbidden" });

    private static IResult NotFound(string detail) =>
        TypedResults.Problem(detail: detail, statusCode: StatusCodes.Status404NotFound, title: ReportText.Get("Bulunamadı"), extensions: new Dictionary<string, object?> { ["code"] = "report.not_found" });

    /// <summary>İsteğin servisleri (kayıtlı değilse varsayılanlar: anonim kullanıcı, tenant yok, sistem saati).</summary>
    private sealed class Scope
    {
        public Scope(HttpContext http, CanReportingEndpointOptions options)
        {
            IServiceProvider services = http.RequestServices;
            Reports = services.GetRequiredService<IReportService>();
            Store = services.GetService<ISavedReportStore>() ?? throw new InvalidOperationException(ReportText.Get("ISavedReportStore kayıtlı değil: AddCanReporting() çağrılmalı."));
            User = services.GetService<ICurrentUser>() ?? NullCurrentUser.Instance;
            TenantId = (services.GetService<ICurrentTenant>() ?? NullCurrentTenant.Instance).Id?.ToString();
            Clock = services.GetService<TimeProvider>() ?? TimeProvider.System;
            ReportingOptions = services.GetService<CanReportingOptions>() ?? new CanReportingOptions();
            Jobs = services.GetService<CanFx.Reporting.Jobs.ReportJobOptions>();
            Access = new Access(User, options);
        }

        /// <summary>Arka plan işlerinin ayarları (AddReportJobs çağrılmadıysa boş).</summary>
        public CanFx.Reporting.Jobs.ReportJobOptions? Jobs { get; }

        public CanReportingOptions ReportingOptions { get; }

        public IReportService Reports { get; }

        public ISavedReportStore Store { get; }

        public ICurrentUser User { get; }

        public string? TenantId { get; }

        public TimeProvider Clock { get; }

        public Access Access { get; }
    }

    private sealed class Access(ICurrentUser user, CanReportingEndpointOptions options)
    {
        public ICurrentUser User => user;

        public bool IsAdmin => options.AdminRole is { Length: > 0 } role && user.IsInRole(role);

        public bool CanUseReporting => user.IsAuthenticated && (IsAdmin || options.Permission is null || user.HasPermission(options.Permission));

        public bool CanShare => IsAdmin || options.SharePermission is null || user.HasPermission(options.SharePermission);

        public bool CanSubscribe => CanUseReporting && (IsAdmin || options.SubscribePermission is null || user.HasPermission(options.SubscribePermission));

        public bool CanDesign => CanUseReporting && (IsAdmin || (options.DesignPermission is { Length: > 0 } permission && user.HasPermission(permission)));

        public bool CanUse(IReportDataSource source) =>
            CanUseReporting && (IsAdmin || string.IsNullOrEmpty(source.Permission) || user.HasPermission(source.Permission));

        /// <summary>Sahip her zaman; yönetici paylaşılanları.</summary>
        public bool CanEdit(SavedReport report) => report.OwnerId == user.Id || (IsAdmin && report.IsShared);
    }
}
