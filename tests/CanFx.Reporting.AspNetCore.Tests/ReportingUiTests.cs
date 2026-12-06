// ReportingUiTests.cs: pakete gömülü web arayüzü (MapCanReportingUi): sayfalar, dosyalar, önbellek ve yetki.
using System.Net;
using System.Net.Http.Headers;

namespace CanFx.Reporting.AspNetCore.Tests;

public class ReportingUiTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("viewer", "viewer.js")]
    [InlineData("designer", "designer.js")]
    [InlineData("pivot", "pivot.js")]
    [InlineData("dashboard", "pivot.js")]
    public async Task Pages_load_their_scripts_without_inline_code(string page, string script)
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage response = await host.Client.GetAsync("/reporting/" + page, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Contains($"data-page=\"{page}\"", html, StringComparison.Ordinal);
        Assert.Contains("data-api=\"/api/reporting\"", html, StringComparison.Ordinal);
        Assert.Contains("data-locale=\"tr\"", html, StringComparison.Ordinal);       // isteğin dili (UseRequestLocalization)
        Assert.Contains("data-culture=\"tr-TR\"", html, StringComparison.Ordinal);
        Assert.Contains("data-currency=\"TRY\"", html, StringComparison.Ordinal);
        Assert.Contains("/reporting/assets/" + script + "?v=", html, StringComparison.Ordinal);
        Assert.Contains("/reporting/assets/boot.js?v=", html, StringComparison.Ordinal);
        // Sıkı Content-Security-Policy ile çalışsın: satır içi betik ve stil yok.
        Assert.DoesNotContain("<script>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("style=", html, StringComparison.Ordinal);

        // Sayfanın istediği her dosya pakette var.
        foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(html, "(?:src|href)=\"([^\"]+)\""))
            Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync(match.Groups[1].Value, Ct)).StatusCode);
    }

    [Fact]
    public async Task Assets_are_served_with_type_and_etag_and_only_known_files()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage script = await host.Client.GetAsync("/reporting/assets/designer.js", Ct);
        Assert.Equal(HttpStatusCode.OK, script.StatusCode);
        Assert.Equal("text/javascript", script.Content.Headers.ContentType?.MediaType);
        Assert.Contains("CanFxDesigner", await script.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        EntityTagHeaderValue tag = Assert.IsType<EntityTagHeaderValue>(script.Headers.ETag);

        Assert.Equal("text/css", (await host.Client.GetAsync("/reporting/assets/canfx.css", Ct)).Content.Headers.ContentType?.MediaType);

        using var again = new HttpRequestMessage(HttpMethod.Get, "/reporting/assets/designer.js");
        again.Headers.IfNoneMatch.Add(tag);
        Assert.Equal(HttpStatusCode.NotModified, (await host.Client.SendAsync(again, Ct)).StatusCode);

        // Deneme dosyaları ve bilinmeyen adlar sunulmaz.
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/reporting/assets/sample.js", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/reporting/assets/pivot-sample.js", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/reporting/assets/yok.js", Ct)).StatusCode);
    }

    [Fact]
    public async Task Home_lists_the_pages_and_everything_needs_sign_in()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        string home = await host.Client.GetStringAsync("/reporting", Ct);
        Assert.Contains("data-page=\"home\"", home, StringComparison.Ordinal);
        Assert.Contains("data-pages=\"viewer designer pivot\"", home, StringComparison.Ordinal);

        host.Identity.Id = null;
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/reporting/viewer", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/reporting/assets/viewer.js", Ct)).StatusCode);
    }
}
