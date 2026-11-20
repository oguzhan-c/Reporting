// ReportJobsServiceCollectionExtensions.cs: arka plan işlerinin DI kaydı (AddReportJobs).
using CanFx.BackgroundJobs;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CanFx.Reporting.Jobs;

public static class ReportJobsServiceCollectionExtensions
{
    /// <summary>
    /// Kuyruklu dışa aktarma (<see cref="IReportExportService"/>) ve zamanlanmış gönderim (abonelikler; e-posta için
    /// <c>IEmailSender</c> gerekir). İşler isteyen kullanıcının adına çalışır: uygulamanın <c>ICurrentUser</c> kaydı
    /// sarılır, bu yüzden kimlik kaydından <b>sonra</b> çağrılmalı. Depolar varsayılan bellekte; EF Core için
    /// <c>UseEntityFrameworkStore</c> (Reporting.EntityFrameworkCore) kendi depolarını kaydeder.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddCanReporting()
    ///     .AddSource(...)
    ///     .AddDocuments(typeof(Program).Assembly)
    ///     .UseEntityFrameworkStore&lt;AppDbContext&gt;()
    ///     .AddReportJobs(o =&gt; o.MailFrom = "rapor@example.com");
    /// </code>
    /// </example>
    public static CanReportingBuilder AddReportJobs(this CanReportingBuilder builder, Action<ReportJobOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        IServiceCollection services = builder.Services;
        var options = new ReportJobOptions();
        configure?.Invoke(options);
        services.AddSingleton(options);

        ReportJobCurrentUser.Wrap(services);
        services.TryAddSingleton<IReportExportStore, InMemoryReportExportStore>();
        services.TryAddSingleton<IReportSubscriptionStore, InMemoryReportSubscriptionStore>();
        services.TryAddScoped<IReportExportService, ReportExportService>();
        services.TryAddScoped<ReportExportBackgroundJob>();
        services.AddCanRecurringJob<ReportSchedulerJob>(o => o.Interval = options.SchedulerInterval);
        return builder;
    }
}
