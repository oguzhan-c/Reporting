// ReportDocumentEndpoints.cs: belge raporlarının (.cfxreport) HTTP uçları: liste, sayfalar (görüntüleyici), dışa aktarma, parametre seçenekleri.
using System.Globalization;
using System.Text.Json;
using CanFx.Reporting.Documents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore;

/// <summary>Belge raporu (görüntüleyicinin listesi ve parametre formu).</summary>
/// <param name="Name">Rapor adı (anahtar).</param>
/// <param name="Title">Başlık (istenen dilde).</param>
/// <param name="DataSource">Veri kaynağı.</param>
/// <param name="Parameters">Parametreler (adları ve seçenekleri istenen dilde; gizliler hariç).</param>
/// <param name="Languages">Raporun basılabildiği diller (kendi dili + çeviriler).</param>
public sealed record ReportDocumentDto(string Name, string? Title, string? DataSource, IReadOnlyList<ReportParameter> Parameters, IReadOnlyList<string> Languages);

/// <summary>Belge raporunu çalıştırma.</summary>
public sealed record ReportDocumentRunRequest
{
    /// <summary>Parametre değerleri (ad → değer; çok değerlide dizi).</summary>
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    /// <summary>Basılacak dil (<c>en-US</c>); boşsa raporun dili.</summary>
    public string? Culture { get; init; }
}

/// <summary>Belge raporunu dışa aktarma.</summary>
public sealed record ReportDocumentExportRequest
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }

    public ReportDocumentFormat Format { get; init; } = ReportDocumentFormat.Pdf;

    /// <summary>
    /// Bu aktarmanın seçenekleri (sayfa aralığı, PDF parolası / izinleri, CSV ayırıcısı…): raporun seçeneklerinin üstüne
    /// yazılır. Parola yalnızca bu istekte kullanılır, saklanmaz.
    /// </summary>
    public ReportExportOptions? Options { get; init; }
}

public static partial class ReportingEndpoints
{
    private static void MapDocuments(RouteGroupBuilder documents, CanReportingEndpointOptions options)
    {
        MapDocumentDesign(documents, options);

        documents.MapGet("/", async (string? culture, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting)
                return Forbidden();
            if (DocumentService(http) is not { } service)
                return TypedResults.Ok(Array.Empty<ReportDocumentDto>());
            if (ParseCulture(culture, out CultureInfo? target) is { } invalid)
                return invalid;

            IReadOnlyList<ReportDocument> list = await service.ListAsync(Context(scope), http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(list
                .Where(d => d.Name is { Length: > 0 } && scope.Reports.Find(d.DataSource ?? string.Empty) is { } source && scope.Access.CanUse(source))
                .Select(d => ToDto(d, target))
                .ToArray());
        });

        documents.MapGet("/{name}", async (string name, string? culture, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportDocument? document, _, IResult? error) = await FindDocumentAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return error;
            if (ParseCulture(culture, out CultureInfo? target) is { } invalid)
                return invalid;
            return TypedResults.Ok(ToDto(document!, target));
        });

        documents.MapPost("/{name}/pages", async (string name, ReportDocumentRunRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (PrintedDocument? printed, _, IResult? error) = await RenderDocumentAsync(scope, http, name, request?.Parameters, request?.Culture).ConfigureAwait(false);
            return error ?? TypedResults.Ok(printed);
        });

        documents.MapPost("/{name}/export", async (string name, ReportDocumentExportRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            ReportDocumentFormat format = request?.Format ?? ReportDocumentFormat.Pdf;
            (PrintedDocument? printed, IReportDocumentService? service, IResult? error) =
                await RenderDocumentAsync(scope, http, name, request?.Parameters, request?.Culture).ConfigureAwait(false);
            if (error is not null)
                return error;

            byte[] file = ReportDocumentExporter.Export(printed!, format, service!.Fonts, scope.Clock.GetUtcNow(), request?.Options);
            string title = FirstText(printed!.Title, name) ?? name;
            return TypedResults.File(file, ReportDocumentExporter.ContentType(format), FileName(title) + ReportDocumentExporter.FileExtension(format));
        });

        documents.MapPost("/{name}/parameters/{parameter}/options", async (string name, string parameter, ReportDocumentRunRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportDocument? document, _, IResult? error) = await FindDocumentAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return error;
            ReportDefinition definition = document!.ToDefinition();
            if (LookupSources(scope, definition) is { } lookupError)
                return lookupError;

            try
            {
                IReadOnlyList<ReportParameterOption> list = await scope.Reports
                    .GetParameterOptionsAsync(definition, parameter, Values(request?.Parameters), http.RequestAborted)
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
    }

    /// <summary>
    /// Raporun kendisi (.cfxreport JSON'u) ve kaydetme / silme: web tasarımcısı, tenant'a özel düzen. Kaydedilen rapor
    /// aynı adlı gömülü raporun yerine geçer; silinince gömülü geri gelir.
    /// </summary>
    private static void MapDocumentDesign(RouteGroupBuilder documents, CanReportingEndpointOptions options)
    {
        documents.MapGet("/{name}/definition", async (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            (ReportDocument? document, _, IResult? error) = await FindDocumentAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return error;
            return TypedResults.Text(ReportDocumentJson.Serialize(document!), "application/json; charset=utf-8");
        });

        documents.MapPut("/{name}", async (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign || scope.User.Id is null)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            if (DocumentService(http) is not { Store: { } store })
                return NotFound(ReportText.Get("Rapor deposu kayıtlı değil."));
            if (string.IsNullOrWhiteSpace(name) || name.Length > StoredReportDocument.NameMaxLength)
                return Invalid(ReportText.Format("Rapor adı en fazla {0} karakter olabilir.", StoredReportDocument.NameMaxLength));

            ReportDocument document;
            try
            {
                using var reader = new StreamReader(http.Request.Body);
                document = ReportDocumentJson.Deserialize(await reader.ReadToEndAsync(http.RequestAborted).ConfigureAwait(false));
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }

            document.Name = name;
            if (Source(scope, document.DataSource, out IReportDataSource? source) is { } sourceError)
                return sourceError;
            IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, source!.Fields, scope.ReportingOptions.ExpressionLimits, scope.ReportingOptions.Functions);
            if (errors.Count > 0)
                return Invalid(ReportText.Get("Rapor geçersiz."), errors);

            StoredReportDocument stored = (await store.FindAsync(scope.TenantId, name, http.RequestAborted).ConfigureAwait(false)) is { } existing && existing.TenantId == scope.TenantId
                ? existing
                : new StoredReportDocument { TenantId = scope.TenantId, Name = name };
            stored.Write(document);
            stored.Version++;
            stored.UpdatedAt = scope.Clock.GetUtcNow();
            stored.UpdatedBy = scope.User.UserName ?? scope.User.Id;
            await store.SaveAsync(stored, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(ToDto(document, null));
        });

        documents.MapDelete("/{name}", async (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            if (DocumentService(http) is not { Store: { } store }
                || await store.FindAsync(scope.TenantId, name, http.RequestAborted).ConfigureAwait(false) is not { } stored
                || stored.TenantId != scope.TenantId)
            {
                return NotFound(ReportText.Get("Rapor bulunamadı."));
            }

            await store.DeleteAsync(stored, http.RequestAborted).ConfigureAwait(false);
            return TypedResults.NoContent();
        });
    }

    private static IReportDocumentService? DocumentService(HttpContext http) => http.RequestServices.GetService<IReportDocumentService>();

    private static ReportRenderContext Context(Scope scope) => new(scope.TenantId, scope.User.Id);

    /// <summary>Rapor yoksa ya da veri kaynağına erişim yoksa 404 / 403.</summary>
    private static async Task<(ReportDocument? Document, IReportDocumentService? Service, IResult? Error)> FindDocumentAsync(Scope scope, HttpContext http, string name)
    {
        IReportDocumentService? service = DocumentService(http);
        if (!scope.Access.CanUseReporting)
            return (null, null, Forbidden());
        if (string.IsNullOrWhiteSpace(name))
            return (null, null, NotFound(ReportText.Get("Rapor bulunamadı.")));
        ReportDocument? found;
        try
        {
            found = service is null ? null : await service.FindAsync(name, Context(scope), http.RequestAborted).ConfigureAwait(false);
        }
        catch (ReportDefinitionException e)
        {
            return (null, null, Invalid(e.Message, e.Errors));
        }

        if (found is null)
            return (null, null, NotFound(ReportText.Get("Rapor bulunamadı.")));
        if (Source(scope, found.DataSource, out _) is { } error)
            return (null, null, error is IStatusCodeHttpResult { StatusCode: StatusCodes.Status404NotFound } ? NotFound(ReportText.Get("Rapor bulunamadı.")) : error);
        return (found, service, null);
    }

    private static async Task<(PrintedDocument? Printed, IReportDocumentService? Service, IResult? Error)> RenderDocumentAsync(
        Scope scope, HttpContext http, string name, Dictionary<string, JsonElement>? parameters, string? culture)
    {
        (ReportDocument? document, IReportDocumentService? service, IResult? error) = await FindDocumentAsync(scope, http, name).ConfigureAwait(false);
        if (error is not null)
            return (null, null, error);
        if (ParseCulture(culture, out CultureInfo? target) is { } invalid)
            return (null, null, invalid);
        if (LookupSources(scope, document!.ToDefinition()) is { } lookupError)
            return (null, null, lookupError);

        try
        {
            PrintedDocument printed = await service!.RenderAsync(document!, Values(parameters), target, Context(scope), http.RequestAborted).ConfigureAwait(false);
            return (printed, service, null);
        }
        catch (ReportDefinitionException e)
        {
            return (null, null, Invalid(e.Message, e.Errors));
        }
        catch (ReportAccessDeniedException e)
        {
            return (null, null, Forbidden(e.Message));
        }
    }

    private static IResult? ParseCulture(string? name, out CultureInfo? culture)
    {
        culture = null;
        if (string.IsNullOrWhiteSpace(name))
            return null;
        // Bazı sistemler (macOS ICU) her adı "özel kültür" olarak kabul eder: yalnızca bilinen kültürler.
        if (!KnownCultures.Contains(name.Trim()))
            return Invalid(ReportText.Format("'{0}' dili tanınmıyor.", name));
        culture = CultureInfo.GetCultureInfo(name.Trim());
        return null;
    }

    private static readonly HashSet<string> KnownCultures = new(
        CultureInfo.GetCultures(CultureTypes.AllCultures).Select(c => c.Name).Where(n => n.Length > 0),
        StringComparer.OrdinalIgnoreCase);

    private static ReportDocumentDto ToDto(ReportDocument document, CultureInfo? culture)
    {
        ReportDocument shown = culture is null ? document : document.Localize(culture);
        var languages = new List<string>();
        if (!string.IsNullOrWhiteSpace(document.Culture))
            languages.Add(document.Culture);
        languages.AddRange(document.Translations.Keys.Where(k => !languages.Contains(k, StringComparer.OrdinalIgnoreCase)));
        return new ReportDocumentDto(document.Name!, shown.Title, document.DataSource, shown.Parameters.Where(p => !p.Hidden).ToArray(), languages);
    }
}
