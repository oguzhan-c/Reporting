// ReportDocumentEndpoints.cs: belge raporlarının (.cfxreport) HTTP uçları: liste, sayfalar (görüntüleyici), dışa aktarma, parametre seçenekleri.
using System.Globalization;
using System.Diagnostics;
using System.Text.Json;
using System.Threading.Channels;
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
public sealed record ReportDocumentDto(string Name, string? Title, string? DataSource, IReadOnlyList<ReportParameter> Parameters, IReadOnlyList<string> Languages)
{
    /// <summary>Sunucuda parametre olayları var: form bir değer değişince <c>POST /documents/{ad}/parameters/changed</c> çağırır.</summary>
    public bool ParameterEvents { get; init; }
}

/// <summary>Formda bir parametre değişti.</summary>
public sealed record ReportParameterChangedRequest
{
    /// <summary>Değişen parametre.</summary>
    public string Parameter { get; init; } = string.Empty;

    /// <summary>Formdaki bütün değerler.</summary>
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }
}

/// <summary>Formun yeni değerleri ve parametre tanımları (gizliler hariç).</summary>
public sealed record ReportParameterChangedDto(IReadOnlyDictionary<string, object?> Values, IReadOnlyList<ReportParameter> Parameters);

/// <summary>Belge raporunu çalıştırma.</summary>
public sealed record ReportDocumentRunRequest
{
    /// <summary>Parametre değerleri (ad → değer; çok değerlide dizi).</summary>
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    /// <summary>Basılacak dil (<c>en-US</c>); boşsa raporun dili.</summary>
    public string? Culture { get; init; }

    /// <summary>
    /// Tasarımcının kaydedilmemiş tanımı (<c>.cfxreport</c> metni): verilirse saklı rapor yerine bu basılır (önizleme);
    /// tasarım yetkisi ister.
    /// </summary>
    public string? Definition { get; init; }
}

/// <summary>Belge raporunu dışa aktarma.</summary>
public sealed record ReportDocumentExportRequest
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }

    public string? Culture { get; init; }

    public ReportDocumentFormat Format { get; init; } = ReportDocumentFormat.Pdf;

    /// <summary>Tasarımcının kaydedilmemiş tanımı; bkz. <see cref="ReportDocumentRunRequest.Definition"/>.</summary>
    public string? Definition { get; init; }

    /// <summary>
    /// Bu aktarmanın seçenekleri (sayfa aralığı, PDF parolası / izinleri, CSV ayırıcısı…): raporun seçeneklerinin üstüne
    /// yazılır. Parola yalnızca bu istekte kullanılır, saklanmaz.
    /// </summary>
    public ReportExportOptions? Options { get; init; }

    /// <summary>Görüntüleyicide düzenlenen alanlar (alan adı → metin ya da true / false): dosyaya bu değerler basılır.</summary>
    public Dictionary<string, JsonElement>? Fields { get; init; }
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

            IReadOnlyList<ReportDocument> raw = await service.ListAsync(Context(scope), http.RequestAborted).ConfigureAwait(false);
            var list = new List<ReportDocument>(raw.Count);
            foreach (ReportDocument item in raw)
            {
                try
                {
                    list.Add(await service.InheritAsync(item, Context(scope), http.RequestAborted).ConfigureAwait(false));
                }
                catch (ReportDefinitionException)
                {
                    // Temeli bulunamayan rapor listede görünmez (açılınca hatası gösterilir).
                }
            }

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
            IReportDocumentService service = DocumentService(http)!;
            ReportDocument inherited = await service.InheritAsync(document!, Context(scope), http.RequestAborted).ConfigureAwait(false);
            ReportDocument shown = target is null ? inherited : inherited.Localize(target);
            IReadOnlyList<ReportParameter> parameters = await service.ShowParametersAsync(shown, Context(scope), http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(ToDto(inherited, target, parameters) with { ParameterEvents = service.HasParameterEvents });
        });

        // Parametre olayları (IReportParameterEvents.ValueChangedAsync): bağımlı değerler ve seçenekler.
        documents.MapPost("/{name}/parameters/changed", async (string name, ReportParameterChangedRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (ReportDocument? document, _, IResult? error) = await FindDocumentAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return error;
            if (ParseCulture(request?.Culture, out CultureInfo? target) is { } invalid)
                return invalid;
            if (string.IsNullOrWhiteSpace(request?.Parameter))
                return Invalid(ReportText.Get("Değişen parametre verilmedi."));
            IReportDocumentService service = DocumentService(http)!;
            ReportDocument shown = target is null ? document! : document!.Localize(target);
            ReportParameterChange change = await service.ParameterChangedAsync(
                shown, request.Parameter, Values(request.Parameters) ?? new Dictionary<string, object?>(), Context(scope), http.RequestAborted).ConfigureAwait(false);
            return TypedResults.Ok(new ReportParameterChangedDto(change.Values, change.Parameters.Where(p => !p.Hidden).ToArray()));
        });

        documents.MapPost("/{name}/pages", async (string name, ReportDocumentRunRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            (PrintedDocument? printed, _, IResult? error) = await RenderDocumentAsync(scope, http, name, request?.Parameters, request?.Culture, definition: request?.Definition).ConfigureAwait(false);
            return error ?? TypedResults.Ok(printed);
        });

        // Aşamalı üretim: NDJSON satırları; {"type":"progress",...} ara sıra, sonda {"type":"document","document":{...}}. Akış başlamadan
        // oluşan hata normal yanıt (400 / 403 / 404), sonra oluşan hata {"type":"error",...} satırıdır. İstemci bağlantıyı keserse iptal.
        documents.MapPost("/{name}/pages/stream", async (string name, ReportDocumentRunRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            var channel = Channel.CreateUnbounded<ReportRenderProgress>(new UnboundedChannelOptions { SingleReader = true });
            var progress = new ChannelProgress(channel.Writer, TimeSpan.FromMilliseconds(200));
            Task<(PrintedDocument? Printed, IReportDocumentService? Service, IResult? Error)> render = Task.Run(
                () => RenderDocumentAsync(scope, http, name, request?.Parameters, request?.Culture, progress, request?.Definition), http.RequestAborted);
            _ = render.ContinueWith(_ => channel.Writer.TryComplete(), TaskScheduler.Default);

            JsonSerializerOptions json = http.RequestServices.GetService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>()?.Value.SerializerOptions
                ?? new JsonSerializerOptions(JsonSerializerDefaults.Web);
            bool started = false;
            async Task Line(object value)
            {
                if (!started)
                {
                    http.Response.ContentType = "application/x-ndjson; charset=utf-8";
                    http.Response.Headers.CacheControl = "no-store";
                    started = true;
                }

                await JsonSerializer.SerializeAsync(http.Response.Body, value, json, http.RequestAborted).ConfigureAwait(false);
                await http.Response.Body.WriteAsync("\n"u8.ToArray(), http.RequestAborted).ConfigureAwait(false);
                await http.Response.Body.FlushAsync(http.RequestAborted).ConfigureAwait(false);
            }

            await foreach (ReportRenderProgress step in channel.Reader.ReadAllAsync(http.RequestAborted).ConfigureAwait(false))
                await Line(new { type = "progress", pages = step.Pages, done = step.Done, total = step.Total, pass = step.Pass }).ConfigureAwait(false);

            (PrintedDocument? printed, _, IResult? error) = await render.ConfigureAwait(false);
            if (error is not null)
            {
                if (!started)
                    return error;
                await Line(new
                {
                    type = "error",
                    status = (error as IStatusCodeHttpResult)?.StatusCode ?? StatusCodes.Status500InternalServerError,
                    problem = (error as IValueHttpResult)?.Value,
                }).ConfigureAwait(false);
                return Results.Empty;
            }

            await Line(new { type = "document", document = printed }).ConfigureAwait(false);
            return Results.Empty;
        });

        documents.MapPost("/{name}/export", async (string name, ReportDocumentExportRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            ReportDocumentFormat format = request?.Format ?? ReportDocumentFormat.Pdf;
            IReportImageRenderer? images = http.RequestServices.GetService<IReportImageRenderer>();
            if (ReportDocumentExporter.IsImage(format) && images is null)
                return NotFound(ReportText.Get("Görüntü dışa aktarma kayıtlı değil (AddSkiaImageExport)."));
            (PrintedDocument? printed, IReportDocumentService? service, IResult? error) =
                await RenderDocumentAsync(scope, http, name, request?.Parameters, request?.Culture, definition: request?.Definition).ConfigureAwait(false);
            if (error is not null)
                return error;

            // Kayıtlı imzalayıcı (IReportPdfSigner) PDF'i imzalar.
            ReportExportOptions? exportOptions = request?.Options;
            if (format == ReportDocumentFormat.Pdf && http.RequestServices.GetService<IReportPdfSigner>() is { } signer
                && await signer.SignatureAsync(printed!, http.RequestAborted).ConfigureAwait(false) is { } signature)
            {
                exportOptions = (exportOptions ?? new ReportExportOptions()) with { Pdf = (exportOptions?.Pdf ?? new PdfExportOptions()) with { Signature = signature } };
            }

            if (request?.Fields is { Count: > 0 } edited)
            {
                printed = printed!.WithFieldValues(edited.ToDictionary(
                    f => f.Key,
                    f => f.Value.ValueKind switch
                    {
                        JsonValueKind.True => true,
                        JsonValueKind.False => false,
                        JsonValueKind.String => (object?)f.Value.GetString(),
                        JsonValueKind.Null => null,
                        _ => f.Value.ToString(),
                    },
                    StringComparer.Ordinal));
            }

            byte[] file;
            try
            {
                file = ReportDocumentExporter.Export(printed!, format, service!.Fonts, scope.Clock.GetUtcNow(), exportOptions, images);
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }

            string title = FirstText(printed!.Title, name) ?? name;
            return TypedResults.File(file, ReportDocumentExporter.ContentType(format, file), FileName(title) + ReportDocumentExporter.FileExtension(format, file));
        });

        // Sunucunun dışa aktarabildiği biçimler (görüntüleyicinin listesi): PNG / JPEG yalnızca görüntü çizici kayıtlıysa.
        documents.MapGet("/formats", (HttpContext http) =>
        {
            bool images = http.RequestServices.GetService<IReportImageRenderer>() is not null;
            return TypedResults.Ok(Enum.GetValues<ReportDocumentFormat>().Where(f => images || !ReportDocumentExporter.IsImage(f)).ToList());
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
            ReportDocument checkedDocument; // kalıtılan rapor temeliyle birlikte denetlenir, kendisi saklanır
            try
            {
                checkedDocument = await DocumentService(http)!.InheritAsync(document, Context(scope), http.RequestAborted).ConfigureAwait(false);
            }
            catch (ReportDefinitionException e)
            {
                return Invalid(e.Message, e.Errors);
            }

            if (Source(scope, checkedDocument.DataSource, out IReportDataSource? source) is { } sourceError)
                return sourceError;
            IReadOnlyList<string> errors = ReportDocumentJson.Validate(checkedDocument, source!.Fields, scope.ReportingOptions.ExpressionLimits, scope.ReportingOptions.Functions);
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
            // Raporun seçtiği yazı tipleri (Google Fonts) arka planda iner: basılırken hazır olur.
            http.RequestServices.GetService<IReportFontLibrary>()?.EnsureInBackground(document);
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
        // Kalıtılan rapor: veri kaynağı (yetki) temel rapordan gelebilir.
        ReportDocument effective;
        try
        {
            effective = await service!.InheritAsync(found, Context(scope), http.RequestAborted).ConfigureAwait(false);
        }
        catch (ReportDefinitionException e)
        {
            return (null, null, Invalid(e.Message, e.Errors));
        }

        if (Source(scope, effective.DataSource, out _) is { } error)
            return (null, null, error is IStatusCodeHttpResult { StatusCode: StatusCodes.Status404NotFound } ? NotFound(ReportText.Get("Rapor bulunamadı.")) : error);
        return (found, service, null);
    }

    private static async Task<(PrintedDocument? Printed, IReportDocumentService? Service, IResult? Error)> RenderDocumentAsync(
        Scope scope, HttpContext http, string name, Dictionary<string, JsonElement>? parameters, string? culture, IProgress<ReportRenderProgress>? progress = null,
        string? definition = null)
    {
        ReportDocument? document;
        IReportDocumentService? service;
        if (string.IsNullOrWhiteSpace(definition))
        {
            (document, service, IResult? error) = await FindDocumentAsync(scope, http, name).ConfigureAwait(false);
            if (error is not null)
                return (null, null, error);
        }
        else
        {
            // Tasarımcının kaydedilmemiş tanımı: saklı rapor aranmaz; tasarım yetkisi ve veri kaynağına erişim denetlenir.
            if (!scope.Access.CanDesign)
                return (null, null, Forbidden(ReportText.Get("Rapor tasarlama yetkin yok.")));
            service = DocumentService(http);
            if (service is null)
                return (null, null, NotFound(ReportText.Get("Rapor bulunamadı.")));
            try
            {
                document = ReportDocumentJson.Deserialize(definition);
                if (string.IsNullOrWhiteSpace(document.Name))
                    document.Name = name;
                ReportDocument effective = await service.InheritAsync(document, Context(scope), http.RequestAborted).ConfigureAwait(false);
                if (Source(scope, effective.DataSource, out _) is { } sourceError)
                    return (null, null, sourceError);
            }
            catch (ReportDefinitionException e)
            {
                return (null, null, Invalid(e.Message, e.Errors));
            }
        }

        if (ParseCulture(culture, out CultureInfo? target) is { } invalid)
            return (null, null, invalid);
        if (LookupSources(scope, document!.ToDefinition()) is { } lookupError)
            return (null, null, lookupError);

        try
        {
            PrintedDocument printed = await service!.RenderAsync(document!, Values(parameters), target, Context(scope), progress, http.RequestAborted).ConfigureAwait(false);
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

    /// <summary>İlerlemeyi kanala yazar: en sık <c>interval</c>'da bir (son adım her zaman).</summary>
    private sealed class ChannelProgress(ChannelWriter<ReportRenderProgress> writer, TimeSpan interval) : IProgress<ReportRenderProgress>
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private TimeSpan? _last;

        public void Report(ReportRenderProgress value)
        {
            TimeSpan now = _clock.Elapsed;
            if (value.Done < value.Total && _last is { } last && now - last < interval)
                return;
            _last = now;
            writer.TryWrite(value);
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

    private static ReportDocumentDto ToDto(ReportDocument document, CultureInfo? culture, IReadOnlyList<ReportParameter>? parameters = null)
    {
        ReportDocument shown = culture is null ? document : document.Localize(culture);
        var languages = new List<string>();
        if (!string.IsNullOrWhiteSpace(document.Culture))
            languages.Add(document.Culture);
        languages.AddRange(document.Translations.Keys.Where(k => !languages.Contains(k, StringComparer.OrdinalIgnoreCase)));
        return new ReportDocumentDto(document.Name!, shown.Title, document.DataSource, (parameters ?? shown.Parameters).Where(p => !p.Hidden).ToArray(), languages);
    }
}
