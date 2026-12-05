// ReportTemplateEndpointTests.cs: şablon uçları: galeri, otomatik eşleme, şablondan rapor üretme, kullanıcı şablonu ve yetkiler.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CanFx.Reporting.Documents;

namespace CanFx.Reporting.AspNetCore.Tests;

public sealed class ReportTemplateEndpointTests
{
    private static readonly Dictionary<string, string> Mapping = new()
    {
        ["aciklama"] = "country",
        ["grup"] = "category",
        ["tarih"] = "orderDate",
        ["tutar"] = "amount",
    };

    private static Task<ReportingHost> Start(bool store = false) =>
        ReportingHost.StartAsync(reporting: r =>
        {
            r.AddDocuments();
            if (store)
                r.AddInMemoryTemplateStore();
        });

    [Fact]
    public async Task Gallery_lists_the_built_in_templates_with_their_slots()
    {
        await using ReportingHost host = await Start();

        JsonElement list = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/templates", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("Belge", list.EnumerateArray().Select(t => t.GetProperty("name").GetString()!).Order(StringComparer.Ordinal).ToArray());
        JsonElement liste = list.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Liste");
        Assert.True(liste.GetProperty("builtIn").GetBoolean());
        Assert.Equal(["aciklama", "grup", "tarih", "tutar"], liste.GetProperty("slots").EnumerateArray().Select(s => s.GetProperty("name").GetString()!).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/reporting/templates/Yok", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Suggest_returns_source_fields_and_the_slots_it_could_not_map()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/templates/Liste/suggest", new { dataSource = "sales" }, cancellationToken: TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        JsonElement suggestion = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("category", suggestion.GetProperty("mapping").GetProperty("grup").GetString());   // "category" ipucuyla birebir eşleşir
        Assert.Equal("amount", suggestion.GetProperty("mapping").GetProperty("tutar").GetString());
        Assert.Equal("orderDate", suggestion.GetProperty("mapping").GetProperty("tarih").GetString());
        Assert.Equal(["aciklama"], suggestion.GetProperty("unmapped").EnumerateArray().Select(u => u.GetString()!).ToArray());
        Assert.Contains("amount", suggestion.GetProperty("fields").EnumerateArray().Select(f => f.GetProperty("name").GetString()));

        // Erişimi olmayan kaynak
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync("/api/reporting/templates/Liste/suggest", new { dataSource = "payroll" }, cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Apply_returns_a_report_definition_bound_to_the_chosen_fields()
    {
        await using ReportingHost host = await Start();
        host.Identity.As("admin", roles: ["Admin"]);

        HttpResponseMessage response = await host.Client.PostAsJsonAsync(
            "/api/reporting/templates/Liste/apply", new { dataSource = "sales", name = "UlkeListesi", title = "Ülke listesi", mapping = Mapping }, cancellationToken: TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        string json = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        ReportDocument document = ReportDocumentJson.Deserialize(json);
        Assert.Equal("sales", document.DataSource);
        Assert.Equal("UlkeListesi", document.Name);
        Assert.DoesNotContain("[$", json, StringComparison.Ordinal);
        Assert.Contains("{[country]}", json, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_without_a_mapping_uses_the_suggestion_and_reports_what_is_missing()
    {
        await using ReportingHost host = await Start();
        host.Identity.As("admin", roles: ["Admin"]);

        HttpResponseMessage response = await host.Client.PostAsJsonAsync(
            "/api/reporting/templates/Liste/apply", new { dataSource = "sales", name = "Eksik" }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        JsonElement problem = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("Açıklama alanı", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_and_saving_templates_need_design_rights()
    {
        await using ReportingHost host = await Start(store: true);   // varsayılan kullanıcı: raporları görür, tasarlayamaz

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync(
            "/api/reporting/templates/Liste/apply", new { dataSource = "sales", name = "X", mapping = Mapping }, cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PutAsync(
            "/api/reporting/templates/Benim", new StringContent("{}", Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.DeleteAsync("/api/reporting/templates/Liste", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task User_template_is_saved_listed_and_deleted_but_built_ins_cannot_be_deleted()
    {
        await using ReportingHost host = await Start(store: true);
        host.Identity.As("admin", roles: ["Admin"]);
        const string template = """
            { "title": "Benim listem", "category": "Özel",
              "slots": [ { "name": "metin", "caption": "Metin alanı", "type": "String", "hints": [ "category" ] } ],
              "document": { "detail": { "height": 6, "items": [ { "type": "text", "text": "{[$metin]}", "width": 100, "height": 6 } ] } } }
            """;

        HttpResponseMessage saved = await host.Client.PutAsync("/api/reporting/templates/Benim", new StringContent(template, Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
        saved.EnsureSuccessStatusCode();
        JsonElement list = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/templates", cancellationToken: TestContext.Current.CancellationToken);
        JsonElement mine = list.EnumerateArray().Single(t => t.GetProperty("name").GetString() == "Benim");
        Assert.False(mine.GetProperty("builtIn").GetBoolean());

        HttpResponseMessage applied = await host.Client.PostAsJsonAsync(
            "/api/reporting/templates/Benim/apply", new { dataSource = "sales", name = "Kategoriler", mapping = new { metin = "category" } }, cancellationToken: TestContext.Current.CancellationToken);
        applied.EnsureSuccessStatusCode();

        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync("/api/reporting/templates/Benim", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.DeleteAsync("/api/reporting/templates/Liste", TestContext.Current.CancellationToken)).StatusCode);

        HttpResponseMessage broken = await host.Client.PutAsync("/api/reporting/templates/Kotu", new StringContent("""{ "slots": [ { "name": "a" } ], "document": { "detail": { "height": 6, "items": [ { "type": "text", "text": "{[$b]}", "width": 10, "height": 6 } ] } } }""", Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, broken.StatusCode);
    }

    [Fact]
    public async Task Saving_needs_a_template_store()
    {
        await using ReportingHost host = await Start();
        host.Identity.As("admin", roles: ["Admin"]);

        HttpResponseMessage response = await host.Client.PutAsync("/api/reporting/templates/Benim", new StringContent("{}", Encoding.UTF8, "application/json"), TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
