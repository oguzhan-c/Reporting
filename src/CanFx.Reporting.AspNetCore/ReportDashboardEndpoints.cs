// ReportDashboardEndpoints.cs: gösterge panellerinin uçları: liste, panel, çalıştırma (gösterge başına yetki).
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore;

/// <summary>Panel (görüntüleyicinin listesi ve parametre formu).</summary>
public sealed record ReportDashboardDto(string Name, string? Title, string? Description, IReadOnlyList<ReportParameter> Parameters, IReadOnlyList<ReportDashboardWidgetDto> Widgets);

public sealed record ReportDashboardWidgetDto(string Name, string? Title, ReportWidgetKind Kind, ReportWidgetChart Chart, int Width, int Height, bool Allowed);

public sealed record ReportDashboardRunRequest
{
    public Dictionary<string, JsonElement>? Parameters { get; init; }
}

public static partial class ReportingEndpoints
{
    private static void MapDashboards(RouteGroupBuilder dashboards, CanReportingEndpointOptions options)
    {
        dashboards.MapGet("/", (HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (!scope.Access.CanUseReporting)
                return Forbidden();
            if (http.RequestServices.GetService<IReportDashboardService>() is not { } service)
                return TypedResults.Ok(Array.Empty<ReportDashboardDto>());
            return TypedResults.Ok(service.Dashboards.Select(d => ToDto(d, scope)).Where(d => d.Widgets.Any(w => w.Allowed)).ToArray());
        });

        dashboards.MapGet("/{name}", (string name, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (FindDashboard(scope, http, name, out ReportDashboard? dashboard, out _) is { } error)
                return error;
            return TypedResults.Ok(ToDto(dashboard!, scope));
        });

        dashboards.MapPost("/{name}/run", async (string name, ReportDashboardRunRequest? request, HttpContext http) =>
        {
            var scope = new Scope(http, options);
            if (FindDashboard(scope, http, name, out ReportDashboard? dashboard, out IReportDashboardService? service) is { } error)
                return error;

            // Yetkisi olmayan göstergeler çalıştırılmaz: yerlerinde hata metni.
            var allowed = new ReportDashboard
            {
                Name = dashboard!.Name,
                Title = dashboard.Title,
                Parameters = dashboard.Parameters,
                Widgets = dashboard.Widgets.Where(w => CanUse(scope, w)).ToList(),
            };
            ReportDashboardResult result = await service!.RunAsync(allowed, Values(request?.Parameters), http.RequestAborted).ConfigureAwait(false);
            string denied = ReportText.Get("Bu veri kaynağına erişim yetkin yok.");
            var widgets = dashboard.Widgets
                .Select(w => result.Widgets.FirstOrDefault(r => r.Name == w.Name)
                    ?? new ReportWidgetResult(w.Name, w.Title ?? w.Definition.Title, w.Kind, w.Chart, w.Width, w.Height, 0, null, denied))
                .ToArray();
            return TypedResults.Ok(result with { Widgets = widgets });
        });
    }

    private static bool CanUse(Scope scope, ReportDashboardWidget widget) =>
        scope.Reports.Find(widget.Definition.DataSource ?? string.Empty) is { } source && scope.Access.CanUse(source);

    private static IResult? FindDashboard(Scope scope, HttpContext http, string name, out ReportDashboard? dashboard, out IReportDashboardService? service)
    {
        dashboard = null;
        service = http.RequestServices.GetService<IReportDashboardService>();
        if (!scope.Access.CanUseReporting)
            return Forbidden();
        if (service?.Find(name) is not { } found || !found.Widgets.Any(w => CanUse(scope, w)))
            return NotFound(ReportText.Get("Panel bulunamadı."));
        dashboard = found;
        return null;
    }

    private static ReportDashboardDto ToDto(ReportDashboard dashboard, Scope scope) => new(
        dashboard.Name,
        dashboard.Title,
        dashboard.Description,
        dashboard.Parameters.Where(p => !p.Hidden).ToArray(),
        dashboard.Widgets.Select(w => new ReportDashboardWidgetDto(w.Name, w.Title ?? w.Definition.Title, w.Kind, w.Chart, w.Width, w.Height, CanUse(scope, w))).ToArray());
}
