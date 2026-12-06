// ReportingUi.cs: pakete gömülü web arayüzünü (tasarımcı, görüntüleyici, pivot) hazır sayfalar olarak sunar.
using System.Collections.Frozen;
using System.Globalization;
using System.Net;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Net.Http.Headers;

namespace CanFx.Reporting.AspNetCore;

/// <summary><c>MapCanReportingUi</c> ayarları.</summary>
public sealed class CanReportingUiOptions
{
    /// <summary>Raporlama uçlarının yolu (<c>MapCanReporting</c>'e verilen).</summary>
    public string ApiPath { get; set; } = "/api/reporting";

    /// <summary>Sayfalar giriş ister (varsayılan). Kapalıyken sayfalar herkese açılır; veriyi yine uçların yetkisi korur.</summary>
    public bool RequireAuthorization { get; set; } = true;

    /// <summary>Arayüz dili (<c>tr</c>, <c>en</c>); boşsa isteğin dili (<c>UseRequestLocalization</c>). Adreste <c>?lang=</c> ile değişir.</summary>
    public string? Locale { get; set; }

    /// <summary>Pivot raporlardaki para birimi (ör. <c>TRY</c>).</summary>
    public string? Currency { get; set; }

    /// <summary>Tasarımcı sayfası sunulsun mu (yalnızca görüntüleme isteyen uygulamalar kapatır).</summary>
    public bool Designer { get; set; } = true;

    /// <summary>Pivot ve gösterge paneli sayfaları sunulsun mu.</summary>
    public bool Pivot { get; set; } = true;

    /// <summary>Sekme başlığı.</summary>
    public string Title { get; set; } = "CanFx Reporting";
}

public static class ReportingUiExtensions
{
    private const string Prefix = "CanFx.Reporting.Ui/";
    private static readonly Assembly Owner = typeof(ReportingUiExtensions).Assembly;
    private static readonly FrozenSet<string> Assets = Owner.GetManifestResourceNames()
        .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(n => n[Prefix.Length..])
        .ToFrozenSet(StringComparer.Ordinal);
    private static readonly string Version = Owner.ManifestModule.ModuleVersionId.ToString("N");

    private static readonly FrozenDictionary<string, (string[] Styles, string[] Scripts)> Pages = new Dictionary<string, (string[] Styles, string[] Scripts)>(StringComparer.Ordinal)
    {
        ["home"] = (new[] { "canfx.css" }, Array.Empty<string>()),
        ["viewer"] = (new[] { "canfx.css", "viewer.css" }, new[] { "icons.js", "client.js", "i18n.js", "viewer.js" }),
        ["designer"] = (new[] { "canfx.css", "designer.css" }, new[] { "icons.js", "client.js", "i18n.js", "templates.js", "designer.js" }),
        ["pivot"] = (new[] { "canfx.css", "pivot.css" }, new[] { "icons.js", "client.js", "pivot.js" }),
        ["dashboard"] = (new[] { "canfx.css", "pivot.css" }, new[] { "icons.js", "client.js", "pivot.js" }),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>
    /// Raporlamanın web arayüzünü hazır sayfalar olarak sunar; dosyalar pakete gömülüdür, kopyalamak gerekmez:
    /// <code>
    /// {base}             giriş sayfası (bağlantılar)
    /// {base}/viewer      görüntüleyici      ?report=Fatura
    /// {base}/designer    belge tasarımcısı  ?report=Fatura
    /// {base}/pivot       pivot tasarımcı    ?source=sales  ya da  ?report={kayıtlı raporun kimliği}
    /// {base}/dashboard   gösterge paneli    ?name=ozet
    /// {base}/assets/...  betik ve stil dosyaları (ETag ile önbelleklenir)
    /// </code>
    /// Sayfalarda satır içi betik ya da stil yoktur (sıkı Content-Security-Policy ile çalışır). Arayüz dili isteğin dilidir
    /// (<c>?lang=tr</c> ile değişir). Sayfalar veri taşımaz: veriyi <c>MapCanReporting</c> uçları verir ve yetkiyi onlar denetler.
    /// </summary>
    /// <example><code>app.MapCanReporting("/api/reporting"); app.MapCanReportingUi("/reporting");</code></example>
    public static RouteGroupBuilder MapCanReportingUi(this IEndpointRouteBuilder endpoints, string basePath = "/reporting", Action<CanReportingUiOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        ArgumentException.ThrowIfNullOrWhiteSpace(basePath);
        var options = new CanReportingUiOptions();
        configure?.Invoke(options);
        string root = "/" + basePath.Trim('/');

        RouteGroupBuilder group = endpoints.MapGroup(root);
        if (options.RequireAuthorization)
            group.RequireAuthorization();
        group.ExcludeFromDescription();

        group.MapGet("/", (HttpContext http) => Page(http, "home", root, options));
        group.MapGet("/viewer", (HttpContext http) => Page(http, "viewer", root, options));
        if (options.Designer)
            group.MapGet("/designer", (HttpContext http) => Page(http, "designer", root, options));
        if (options.Pivot)
        {
            group.MapGet("/pivot", (HttpContext http) => Page(http, "pivot", root, options));
            group.MapGet("/dashboard", (HttpContext http) => Page(http, "dashboard", root, options));
        }

        group.MapGet("/assets/{file}", (string file, HttpContext http) =>
        {
            if (!Assets.Contains(file) || Owner.GetManifestResourceStream(Prefix + file) is not { } stream)
                return Results.NotFound();

            string type = file.EndsWith(".css", StringComparison.Ordinal) ? "text/css; charset=utf-8" : "text/javascript; charset=utf-8";
            http.Response.Headers.CacheControl = "public, max-age=86400";
            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.Stream(stream, type, entityTag: new EntityTagHeaderValue("\"" + Version + "\""));
        });

        return group;
    }

    private static IResult Page(HttpContext http, string page, string root, CanReportingUiOptions options)
    {
        (string[] styles, string[] scripts) = Pages[page];
        string locale = options.Locale is { Length: > 0 } fixedLocale ? fixedLocale : CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        string culture = CultureInfo.CurrentCulture.Name;
        string basePath = http.Request.PathBase + root;
        string pages = "viewer" + (options.Designer ? " designer" : "") + (options.Pivot ? " pivot" : "");

        static string E(string? value) => WebUtility.HtmlEncode(value ?? "");
        var html = new StringBuilder();
        html.Append("<!doctype html>\n<html lang=\"").Append(E(locale)).Append("\">\n<head>\n<meta charset=\"utf-8\">\n")
            .Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">\n")
            .Append("<title>").Append(E(options.Title)).Append("</title>\n");
        foreach (string style in styles.Append("ui.css"))
            html.Append("<link rel=\"stylesheet\" href=\"").Append(E(basePath)).Append("/assets/").Append(style).Append("?v=").Append(Version).Append("\">\n");
        html.Append("</head>\n<body>\n<div id=\"canfx-reporting\"")
            .Append(" data-page=\"").Append(page).Append('"')
            .Append(" data-pages=\"").Append(pages).Append('"')
            .Append(" data-api=\"").Append(E(http.Request.PathBase + "/" + options.ApiPath.Trim('/'))).Append('"')
            .Append(" data-home=\"").Append(E(basePath)).Append('"')
            .Append(" data-locale=\"").Append(E(locale)).Append('"')
            .Append(" data-culture=\"").Append(E(culture)).Append('"');
        if (options.Currency is { Length: > 0 } currency)
            html.Append(" data-currency=\"").Append(E(currency)).Append('"');
        html.Append("></div>\n");
        foreach (string script in scripts.Append("boot.js"))
            html.Append("<script src=\"").Append(E(basePath)).Append("/assets/").Append(script).Append("?v=").Append(Version).Append("\"></script>\n");
        html.Append("</body>\n</html>\n");

        http.Response.Headers.CacheControl = "no-cache";
        return Results.Content(html.ToString(), "text/html; charset=utf-8");
    }
}
