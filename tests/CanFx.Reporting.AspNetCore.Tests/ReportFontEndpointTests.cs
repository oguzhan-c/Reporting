// ReportFontEndpointTests.cs: yazı tipi kataloğu uçları: kayıt yoksa 404, tasarım yetkisi, arama / sayfalama, arka planda indirme.
using System.Net;
using System.Net.Http.Json;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore.Tests;

public sealed class ReportFontEndpointTests
{
    private sealed class FakeFonts : IReportFontLibrary
    {
        public List<string> Requested { get; } = [];

        public Task<IReadOnlyList<ReportFontFamilyInfo>> CatalogAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<ReportFontFamilyInfo>>(
            [
                new("Roboto", "Sans Serif") { Popularity = 1, Subsets = ["latin", "cyrillic"] },
                new("Noto Sans", "Sans Serif") { Popularity = 2, Installed = true },
                new("Lora", "Serif") { Popularity = 3 },
            ]);

        public IReadOnlyList<string> Installed => ["Noto Sans"];

        public Task<bool> InstallAsync(string family, CancellationToken cancellationToken = default) => Task.FromResult(true);

        public void InstallInBackground(string family) => Requested.Add(family);

        public Task EnsureAsync(IEnumerable<ReportDocument> documents, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public void EnsureInBackground(ReportDocument document)
        {
        }
    }

    [Fact]
    public async Task Without_a_catalog_fonts_are_not_found()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();
        host.Identity.As("boss", roles: ["Admin"]);

        HttpResponseMessage response = await host.Client.GetAsync("/api/reporting/fonts", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Catalog_is_searchable_and_installs_in_the_background()
    {
        var fonts = new FakeFonts();
        await using ReportingHost host = await ReportingHost.StartAsync(reporting: r => r.Services.AddSingleton<IReportFontLibrary>(fonts));

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/reporting/fonts", TestContext.Current.CancellationToken)).StatusCode);
        host.Identity.As("boss", roles: ["Admin"]);

        ReportFontCatalogDto? all = await host.Client.GetFromJsonAsync<ReportFontCatalogDto>("/api/reporting/fonts?take=2", TestContext.Current.CancellationToken);
        Assert.Equal(3, all!.Total);
        Assert.Equal(["Noto Sans", "Roboto"], all.Items.Select(f => f.Family)); // inmiş olan önce
        ReportFontCatalogDto? cyrillic = await host.Client.GetFromJsonAsync<ReportFontCatalogDto>("/api/reporting/fonts?subset=cyrillic", TestContext.Current.CancellationToken);
        Assert.Equal("Roboto", Assert.Single(cyrillic!.Items).Family);
        ReportFontCatalogDto? serif = await host.Client.GetFromJsonAsync<ReportFontCatalogDto>("/api/reporting/fonts?category=serif&search=lo", TestContext.Current.CancellationToken);
        Assert.Equal("Lora", Assert.Single(serif!.Items).Family);

        HttpResponseMessage install = await host.Client.PostAsync("/api/reporting/fonts/lora", null, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Accepted, install.StatusCode);
        Assert.Equal(["Lora"], fonts.Requested);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.PostAsync("/api/reporting/fonts/Noto%20Sans", null, TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.PostAsync("/api/reporting/fonts/Yok", null, TestContext.Current.CancellationToken)).StatusCode);

        List<string>? installed = await host.Client.GetFromJsonAsync<List<string>>("/api/reporting/fonts/installed", TestContext.Current.CancellationToken);
        Assert.Contains("Noto Sans", installed!);
    }
}
