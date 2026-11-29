// ReportFontEndpoints.cs: yazı tipi kataloğu (Google Fonts) ve indirme: tasarımcı seçer, sunucu arka planda indirir.
using CanFx.Reporting.Documents;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore;

/// <summary>Katalog sayfası.</summary>
/// <param name="Total">Süzgece uyan aile sayısı.</param>
/// <param name="Items">Bu sayfadaki aileler (popülerlik sırasıyla).</param>
public sealed record ReportFontCatalogDto(int Total, IReadOnlyList<ReportFontFamilyInfo> Items);

/// <summary>İndirme isteğinin durumu.</summary>
/// <param name="Family">Aile.</param>
/// <param name="Installed">Zaten indirilmiş; değilse arka planda iniyor.</param>
public sealed record ReportFontInstallDto(string Family, bool Installed);

public static partial class ReportingEndpoints
{
    private static void MapFonts(RouteGroupBuilder fonts, CanReportingEndpointOptions options)
    {
        // Katalog: arama (ad), tür (Sans Serif, Serif, Display, Handwriting, Monospace), alfabe (latin-ext, cyrillic …).
        fonts.MapGet("/", async (string? search, string? category, string? subset, int? skip, int? take, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            if (http.RequestServices.GetService<IReportFontLibrary>() is not { } library)
                return NotFound(ReportText.Get("Yazı tipi kataloğu kayıtlı değil (AddGoogleFonts)."));

            IReadOnlyList<ReportFontFamilyInfo> catalog;
            try
            {
                catalog = await library.CatalogAsync(http.RequestAborted).ConfigureAwait(false);
            }
            catch (InvalidOperationException e)
            {
                return TypedResults.Problem(detail: e.Message, statusCode: StatusCodes.Status503ServiceUnavailable, title: ReportText.Get("Katalog alınamadı"));
            }

            IEnumerable<ReportFontFamilyInfo> query = catalog;
            if (!string.IsNullOrWhiteSpace(search))
                query = query.Where(f => f.Family.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(category))
                query = query.Where(f => string.Equals(f.Category, category.Trim(), StringComparison.OrdinalIgnoreCase));
            if (!string.IsNullOrWhiteSpace(subset))
                query = query.Where(f => f.Subsets.Contains(subset.Trim(), StringComparer.OrdinalIgnoreCase));
            List<ReportFontFamilyInfo> matches = [.. query.OrderByDescending(f => f.Installed).ThenBy(f => f.Popularity).ThenBy(f => f.Family, StringComparer.OrdinalIgnoreCase)];
            int size = Math.Clamp(take ?? 50, 1, 500);
            return TypedResults.Ok(new ReportFontCatalogDto(matches.Count, [.. matches.Skip(Math.Max(0, skip ?? 0)).Take(size)]));
        });

        fonts.MapGet("/installed", (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting)
                return Forbidden();
            IReportFontLibrary? library = http.RequestServices.GetService<IReportFontLibrary>();
            ReportFontCollection? collection = http.RequestServices.GetService<ReportFontCollection>();
            IEnumerable<string> names = (library?.Installed ?? []).Concat(collection?.Families ?? []);
            return TypedResults.Ok(names.Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList());
        });

        // Seçilen aile arka planda iner (202); bittiğinde /fonts/installed listesinde görünür.
        fonts.MapPost("/{family}", async (string family, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanDesign)
                return Forbidden(ReportText.Get("Rapor tasarlama yetkin yok."));
            if (http.RequestServices.GetService<IReportFontLibrary>() is not { } library)
                return NotFound(ReportText.Get("Yazı tipi kataloğu kayıtlı değil (AddGoogleFonts)."));

            IReadOnlyList<ReportFontFamilyInfo> catalog;
            try
            {
                catalog = await library.CatalogAsync(http.RequestAborted).ConfigureAwait(false);
            }
            catch (InvalidOperationException e)
            {
                return TypedResults.Problem(detail: e.Message, statusCode: StatusCodes.Status503ServiceUnavailable, title: ReportText.Get("Katalog alınamadı"));
            }

            if (catalog.FirstOrDefault(f => string.Equals(f.Family, family.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } found)
                return NotFound(ReportText.Format("'{0}' yazı tipi katalogda yok.", family));
            if (found.Installed)
                return TypedResults.Ok(new ReportFontInstallDto(found.Family, Installed: true));
            library.InstallInBackground(found.Family);
            return TypedResults.Accepted((string?)null, new ReportFontInstallDto(found.Family, Installed: false));
        });
    }
}
