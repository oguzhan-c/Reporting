// ReportJobTests.cs: kuyruklu dışa aktarma ve abonelikler isteyen kullanıcının adına çalışır (satır süzgeci dahil).
using System.Globalization;
using System.Text;
using System.Text.Json;
using CanFx.Application;
using CanFx.Mailing;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Jobs.Tests;

public sealed record OwnedRow(string Owner, decimal Amount);

/// <summary>İsteğin kullanıcısı (testte değiştirilir; arka planda boş).</summary>
public sealed class RequestUser
{
    public string? Id { get; set; }
}

public sealed class SimpleUser(string? id) : ICurrentUser
{
    public string? Id => id;

    public string? UserName => id;

    public string? Email => null;

    public IReadOnlyCollection<string> Roles => [];
}

public sealed class ReportJobTests
{
    private static readonly OwnedRow[] Rows = [new("ayse", 10m), new("ayse", 20m), new("mehmet", 5m)];

    private static ServiceProvider Services(RequestUser request, Action<ReportJobOptions>? configure = null)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(request);
        services.AddScoped<ICurrentUser>(sp => new SimpleUser(sp.GetRequiredService<RequestUser>().Id));
        services.AddCanInMemoryEmail();
        services.AddCanReporting(o => o.Culture = CultureInfo.GetCultureInfo("tr-TR"))
            .AddSource("owned", _ => Rows.AsQueryable(), o => o.DatabaseMode = false)
            .AddRowFilter<OwnedRow>(sp =>
            {
                string? id = sp.GetRequiredService<ICurrentUser>().Id;
                return row => row.Owner == id;
            })
            .AddDocument(new ReportDocument
            {
                Name = "Liste",
                Title = "Liste",
                DataSource = "owned",
                Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[owner]}", Width = 40 }, new TextItem { X = 40, Text = "{[amount]}", Width = 30 }] },
            })
            .AddReportJobs(configure);
        return services.BuildServiceProvider();
    }

    private static async Task<Guid> EnqueueAsync(ServiceProvider provider, ReportDocumentFormat format = ReportDocumentFormat.Csv)
    {
        using IServiceScope scope = provider.CreateScope();
        ReportExportJob job = await scope.ServiceProvider.GetRequiredService<IReportExportService>()
            .EnqueueAsync(new ReportExportRequest("Liste", format), TestContext.Current.CancellationToken);
        return job.Id;
    }

    [Fact]
    public async Task Export_runs_as_the_requesting_user()
    {
        var request = new RequestUser { Id = "ayse" };
        using ServiceProvider provider = Services(request);
        Guid id = await EnqueueAsync(provider);

        request.Id = null; // arka plan: isteğin kullanıcısı yok
        using (IServiceScope scope = provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ReportExportBackgroundJob>().ExecuteAsync(id, TestContext.Current.CancellationToken);

        ReportExportJob job = (await provider.GetRequiredService<IReportExportStore>().FindAsync(id, TestContext.Current.CancellationToken))!;
        Assert.Equal(ReportExportStatus.Completed, job.Status);
        Assert.Equal("Liste.csv", job.FileName);
        string csv = Encoding.UTF8.GetString(job.Content!);
        Assert.Contains("ayse", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("mehmet", csv, StringComparison.Ordinal);
        Assert.Equal("ayse", job.UserId);
    }

    [Fact]
    public async Task Pending_exports_per_user_are_limited()
    {
        using ServiceProvider provider = Services(new RequestUser { Id = "ayse" }, o => o.MaxPendingExportsPerUser = 1);

        await EnqueueAsync(provider);

        await Assert.ThrowsAsync<ReportDefinitionException>(() => EnqueueAsync(provider));
    }

    [Fact]
    public async Task Anonymous_and_unknown_reports_are_rejected()
    {
        using ServiceProvider provider = Services(new RequestUser { Id = null });
        await Assert.ThrowsAsync<ReportAccessDeniedException>(() => EnqueueAsync(provider));

        using ServiceProvider other = Services(new RequestUser { Id = "ayse" });
        using IServiceScope scope = other.CreateScope();
        await Assert.ThrowsAsync<ReportDefinitionException>(() => scope.ServiceProvider.GetRequiredService<IReportExportService>()
            .EnqueueAsync(new ReportExportRequest("Yok", ReportDocumentFormat.Pdf), TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Due_subscription_is_sent_as_its_owner_and_rescheduled()
    {
        var request = new RequestUser();
        using ServiceProvider provider = Services(request);
        IReportSubscriptionStore store = provider.GetRequiredService<IReportSubscriptionStore>();
        DateTimeOffset now = DateTimeOffset.UtcNow;
        var subscription = new ReportSubscription
        {
            OwnerId = "mehmet",
            IdentityJson = JsonSerializer.Serialize(new ReportJobUser("mehmet", "Mehmet", [], [])),
            Name = "Günlük",
            Document = "Liste",
            Format = ReportDocumentFormat.Csv,
            Schedule = "0 8 * * *",
            Recipients = "mehmet@example.com; patron@example.com",
            NextRunAt = now.AddMinutes(-1),
        };
        await store.AddAsync(subscription, TestContext.Current.CancellationToken);

        using (IServiceScope scope = provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ReportSchedulerJob>().ExecuteAsync(TestContext.Current.CancellationToken);

        EmailMessage mail = Assert.Single(provider.GetRequiredService<InMemoryEmailSender>().Sent);
        Assert.Equal(2, mail.To.Count);
        EmailAttachment attachment = Assert.Single(mail.Attachments);
        string csv = Encoding.UTF8.GetString(attachment.Content);
        Assert.Contains("mehmet", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("ayse", csv, StringComparison.Ordinal);

        ReportSubscription saved = (await store.FindAsync(subscription.Id, TestContext.Current.CancellationToken))!;
        Assert.Null(saved.LastError);
        Assert.True(saved.NextRunAt > now);
        Assert.NotNull(saved.LastRunAt);
    }

    [Fact]
    public async Task Subscription_with_bad_schedule_is_disabled()
    {
        using ServiceProvider provider = Services(new RequestUser());
        IReportSubscriptionStore store = provider.GetRequiredService<IReportSubscriptionStore>();
        var subscription = new ReportSubscription { OwnerId = "x", Name = "Bozuk", Document = "Liste", Schedule = "bozuk", Recipients = "a@b.com", NextRunAt = DateTimeOffset.UtcNow.AddMinutes(-1) };
        await store.AddAsync(subscription, TestContext.Current.CancellationToken);

        using (IServiceScope scope = provider.CreateScope())
            await scope.ServiceProvider.GetRequiredService<ReportSchedulerJob>().ExecuteAsync(TestContext.Current.CancellationToken);

        Assert.False(subscription.Enabled);
        Assert.NotNull(subscription.LastError);
        Assert.Empty(provider.GetRequiredService<InMemoryEmailSender>().Sent);
    }

    [Fact]
    public void Current_user_falls_back_to_the_application_user()
    {
        using ServiceProvider provider = Services(new RequestUser { Id = "ayse" });
        using IServiceScope scope = provider.CreateScope();

        Assert.Equal("ayse", scope.ServiceProvider.GetRequiredService<ICurrentUser>().Id);
        scope.ServiceProvider.GetRequiredService<ReportJobIdentity>().Set(new ReportJobUser("bot", null, ["Admin"], ["reports.*"]));
        ICurrentUser user = scope.ServiceProvider.GetRequiredService<ICurrentUser>();
        Assert.Equal("bot", user.Id);
        Assert.True(user.IsInRole("admin"));
        Assert.True(user.HasPermission("reports.sales"));
    }
}
