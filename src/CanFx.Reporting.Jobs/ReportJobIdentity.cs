// ReportJobIdentity.cs: arka plan işinin kimin adına çalıştığı (kuyruğa atan kullanıcı, aboneliğin sahibi).
using CanFx.Application;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Jobs;

/// <summary>İşi isteyen kullanıcı: kimlik, rol ve yetkiler (iş kuyruğa atılırken ya da abonelik kaydedilirken alınır).</summary>
/// <param name="UserId">Kullanıcı.</param>
/// <param name="UserName">Görünen ad.</param>
/// <param name="Roles">Roller.</param>
/// <param name="Permissions">Yetkiler.</param>
public sealed record ReportJobUser(string? UserId, string? UserName, IReadOnlyCollection<string> Roles, IReadOnlyCollection<string> Permissions)
{
    public static ReportJobUser From(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new ReportJobUser(user.Id, user.UserName, user.Roles.ToArray(), user.Permissions.ToArray());
    }
}

/// <summary>
/// İşin scope'unda geçerli kullanıcı (scoped). Ayarlanınca <see cref="ICurrentUser"/> bu kullanıcıyı döner: veri kaynağı
/// yetkileri ve satır düzeyi güvenlik süzgeçleri (<c>AddRowFilter</c>) işte de isteyen kullanıcıya göre çalışır.
/// </summary>
public sealed class ReportJobIdentity
{
    public ReportJobUser? User { get; private set; }

    public void Set(ReportJobUser user) => User = user ?? throw new ArgumentNullException(nameof(user));
}

/// <summary><see cref="ReportJobIdentity"/> ayarlıysa onu, değilse uygulamanın kendi kullanıcısını döner.</summary>
internal sealed class ReportJobCurrentUser(ICurrentUser? inner, ReportJobIdentity identity) : ICurrentUser
{
    public string? Id => identity.User is { } user ? user.UserId : inner?.Id;

    public string? UserName => identity.User is { } user ? user.UserName : inner?.UserName;

    public string? Email => identity.User is not null ? null : inner?.Email;

    public IReadOnlyCollection<string> Roles => identity.User is { } user ? user.Roles : inner?.Roles ?? [];

    public IReadOnlyCollection<string> Permissions => identity.User is { } user ? user.Permissions : inner?.Permissions ?? [];

    public bool IsAuthenticated => Id is not null;

    public bool IsInRole(string role) =>
        identity.User is { } user ? user.Roles.Contains(role, StringComparer.OrdinalIgnoreCase) : inner?.IsInRole(role) ?? false;

    public bool HasPermission(string permission) =>
        identity.User is { } user ? PermissionMatcher.IsGranted(user.Permissions, permission) : inner?.HasPermission(permission) ?? false;

    /// <summary>
    /// Uygulamanın <see cref="ICurrentUser"/> kaydını sarar (scoped): kayıt yoksa iş kimliği ya da anonim. Uygulamanın
    /// kaydından sonra çağrılmalı (<c>AddReportJobs</c> en sonda).
    /// </summary>
    public static void Wrap(IServiceCollection services)
    {
        if (services.Any(d => d.ServiceType == typeof(ReportJobIdentity)))
            return; // zaten sarılmış
        services.AddScoped<ReportJobIdentity>();
        ServiceDescriptor? original = services.LastOrDefault(d => d.ServiceType == typeof(ICurrentUser) && !d.IsKeyedService);
        if (original is not null)
            services.Remove(original);

        services.AddScoped<ICurrentUser>(sp => new ReportJobCurrentUser(original is null ? null : Create(original, sp), sp.GetRequiredService<ReportJobIdentity>()));
    }

    private static ICurrentUser Create(ServiceDescriptor descriptor, IServiceProvider services) =>
        (ICurrentUser)(descriptor.ImplementationInstance
            ?? descriptor.ImplementationFactory?.Invoke(services)
            ?? ActivatorUtilities.CreateInstance(services, descriptor.ImplementationType!));
}
