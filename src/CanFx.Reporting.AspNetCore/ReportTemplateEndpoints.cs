// ReportTemplateEndpoints.cs: rapor şablonlarının (.cfxtemplate) HTTP uçları: galeri, otomatik eşleme, şablondan rapor üretme, kullanıcı şablonu.
using CanFx.Reporting.Documents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore;

/// <summary>Galerideki şablon.</summary>
/// <param name="Name">Şablon adı (anahtar).</param>
/// <param name="Title">Varsayılan rapor başlığı.</param>
/// <param name="Description">Galeride görünen açıklama.</param>
/// <param name="Category">Galeri kategorisi.</param>
/// <param name="Slots">Veri yuvaları: şablon uygulanırken her biri bir alana eşlenir.</param>
/// <param name="BuiltIn">Kitaplıkla gelen; kullanıcı silemez.</param>
public sealed record ReportTemplateDto(string Name, string? Title, string? Description, string? Category, IReadOnlyList<ReportTemplateSlot> Slots, bool BuiltIn);

/// <summary>Şablonun bir veri kaynağına otomatik eşlenmesi için istek.</summary>
public sealed record ReportTemplateSuggestRequest
{
    public string DataSource { get; init; } = string.Empty;
}

/// <summary>Kaynağın alanları ve önerilen eşleme (yuva → alan); eşlenemeyen yuvalar kullanıcıdan istenir.</summary>
public sealed record ReportTemplateSuggestionDto(IReadOnlyList<ReportField> Fields, IReadOnlyDictionary<string, string> Mapping, IReadOnlyList<string> Unmapped);

/// <summary>Şablondan rapor üretme isteği.</summary>
public sealed record ReportTemplateApplyRequest
{
    public string DataSource { get; init; } = string.Empty;

    /// <summary>Yeni raporun adı.</summary>
    public string Name { get; init; } = string.Empty;

    public string? Title { get; init; }

    /// <summary>Yuva → alan. Boşsa otomatik eşleme kullanılır; eşlenemeyen yuva olursa hata verir.</summary>
    public Dictionary<string, string>? Mapping { get; init; }
}

public static partial class ReportingEndpoints
{
    private static void MapTemplates(RouteGroupBuilder templates, CanReportingEndpointOptions options)
    {
        templates.MapGet("/", async (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting)
                return Forbidden();
            if (TemplateService(http) is not { } service)
                return TypedResults.Ok(Array.Empty<ReportTemplateDto>());
            IReadOnlyList<ReportTemplate> list = await service.ListAsync(Context(scope), http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(list.Select(t => ToDto(t)).ToArray());
        });

        templates.MapGet("/{name}", async (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportTemplate? template, IResult? error) = await FindTemplateAsync(scope, http, name).ConfigureAwait(false);
            return error ?? TypedResults.Ok(ToDto(template!));
        });

        // Şablonu bir veri kaynağına otomatik eşler: kaynağın alanları ve önerilen yuva → alan eşlemesi.
        templates.MapPost("/{name}/suggest", async (string name, ReportTemplateSuggestRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportTemplate? template, IResult? error) = await FindTemplateAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return error;
            if (Source(scope, request?.DataSource, out IReportDataSource? source) is { } sourceError)
                return sourceError;
            ReportTemplateSuggestion suggestion = ReportTemplateApplier.Suggest(template!, source!.Fields);
            return TypedResults.Ok(new ReportTemplateSuggestionDto(source.Fields, suggestion.Mapping, suggestion.Unmapped));
        });

        // Şablondan rapor tanımı üretir (kaydetmez): istemci tanımı gösterir, onaylanınca PUT /documents/{ad} ile saklar.
        templates.MapPost("/{name}/apply", async (string name, ReportTemplateApplyRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            (ReportTemplate? template, IResult? error) = await FindTemplateAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return error;
            if (string.IsNullOrWhiteSpace(request?.Name) || request.Name.Length > StoredReportDocument.NameMaxLength)
                return Invalid(ReportText.Format("Rapor adı en fazla {0} karakter olabilir.", StoredReportDocument.NameMaxLength));
            if (Source(scope, request.DataSource, out IReportDataSource? source) is { } sourceError)
                return sourceError;

            try
            {
                IReadOnlyDictionary<string, string> mapping = request.Mapping ?? ReportTemplateApplier.Suggest(template!, source!.Fields).Mapping;
                ReportDocument document = ReportTemplateApplier.Apply(template!, request.DataSource, source!.Fields, mapping, request.Name, request.Title);
                IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, source.Fields, scope.ReportingOptions.ExpressionLimits, scope.ReportingOptions.Functions);
                if (errors.Count > 0)
                    return Invalid(ReportText.Get("Rapor geçersiz."), errors);
                return TypedResults.Text(ReportDocumentJson.Serialize(document), "application/json; charset=utf-8");
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }
        });

        // Kullanıcı şablonu: gövde .cfxtemplate JSON'udur; aynı adlı gömülü şablonu örter.
        templates.MapPut("/{name}", async (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign || scope.User.Id is null)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            if (TemplateService(http) is not { CanSave: true } service)
                return NotFound(ReportText.Get("Şablon deposu kayıtlı değil."));

            try
            {
                using var reader = new StreamReader(http.Request.Body);
                ReportTemplate template = ReportTemplateJson.Deserialize(await reader.ReadToEndAsync(http.RequestAborted).ConfigureAwait(false));
                template.Name = name;
                await service.SaveAsync(template, Context(scope), scope.User.UserName ?? scope.User.Id, scope.Clock, http.RequestAborted).ConfigureAwait(false);
                return TypedResults.Ok(ToDto(template));
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }
        });

        templates.MapDelete("/{name}", async (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            if (TemplateService(http) is not { } service || !await service.DeleteAsync(name, Context(scope), http.RequestAborted).ConfigureAwait(false))
                return NotFound(ReportText.Get("Şablon bulunamadı."));
            return TypedResults.NoContent();
        });
    }

    private static IReportTemplateService? TemplateService(HttpContext http) => http.RequestServices.GetService<IReportTemplateService>();

    private static ReportTemplateDto ToDto(ReportTemplate template) =>
        new(template.Name, template.Title, template.Description, template.Category, template.Slots, template.BuiltIn);

    private static async Task<(ReportTemplate? Template, IResult? Error)> FindTemplateAsync(Scope scope, HttpContext http, string name)
    {
        if (!scope.Access.CanUseReporting)
            return (null, Forbidden());
        ReportTemplate? template = TemplateService(http) is { } service && !string.IsNullOrWhiteSpace(name)
            ? await service.FindAsync(name, Context(scope), http.RequestAborted).ConfigureAwait(false)
            : null;
        return template is null ? (null, NotFound(ReportText.Get("Şablon bulunamadı."))) : (template, null);
    }
}
