using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace CanFx.Reporting.AspNetCore.Tests;

public class ReportingEndpointTests
{
    private static object Definition(string source = "sales", string? filterExpression = null) => new
    {
        dataSource = source,
        filterExpression,
        rows = new[] { new { field = "category" } },
        measures = new[] { new { field = "amount", aggregate = "Sum", name = "total" } },
    };

    private static object Run(object definition, object? parameters = null) => new { definition, parameters };

    /// <summary>Ülke parametreli (çok değerli, kaynaktan seçenekli) ve tarih parametreli rapor.</summary>
    private static object ParameterizedDefinition() => new
    {
        dataSource = "sales",
        parameters = new object[]
        {
            new { name = "from", type = "Date", caption = "Başlangıç", defaultValue = "2024-01-01" },
            new { name = "countries", type = "String", caption = "Ülkeler", multiValue = true, allowNull = true, lookup = new { valueField = "country" } },
        },
        filterExpression = "[orderDate] >= ?from",
        filters = new[] { new { field = "country", @operator = "In", values = Array.Empty<object>(), parameter = "countries" } },
        rows = new[] { new { field = "category" } },
        measures = new[] { new { field = "amount", aggregate = "Sum", name = "total" } },
    };

    private static object Save(string name, bool shared = false, string source = "sales") => new
    {
        name,
        description = "açıklama",
        isShared = shared,
        definition = Definition(source),
    };

    private static async Task<JsonElement> Json(HttpResponseMessage response) => await response.Content.ReadFromJsonAsync<JsonElement>();

    private static object DrillDefinition(string source = "sales") => new
    {
        dataSource = source,
        rows = new[] { new { field = "category" } },
        columns = new[] { new { field = "orderDate", dateGrouping = "Year" } },
        measures = new[] { new { field = "amount", aggregate = "Sum", name = "total" } },
    };

    [Fact]
    public async Task Drill_down_returns_the_rows_behind_a_cell()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync(
            "/api/reporting/drilldown",
            new { definition = DrillDefinition(), rowKeys = new object[] { "İçecek" }, columnKeys = new object[] { 2024 }, sortField = "amount", sortDescending = true },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement detail = await Json(response);

        Assert.Equal(2, detail.GetProperty("totalCount").GetInt64());
        int amount = detail.GetProperty("fields").EnumerateArray().Select((f, i) => (Name: f.GetProperty("name").GetString(), i)).Single(f => f.Name == "amount").i;
        Assert.Equal([50m, 36m], detail.GetProperty("rows").EnumerateArray().Select(r => r[amount].GetDecimal()));

        // Genel toplam hücresi (anahtar yok) ve sayfalama.
        response = await host.Client.PostAsJsonAsync(
            "/api/reporting/drilldown", new { definition = DrillDefinition(), limit = 3 }, cancellationToken: TestContext.Current.CancellationToken);
        detail = await Json(response);
        Assert.Equal(4, detail.GetProperty("totalCount").GetInt64());
        Assert.Equal(3, detail.GetProperty("rows").GetArrayLength());
    }

    [Fact]
    public async Task Drill_down_checks_permission_and_keys()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage forbidden = await host.Client.PostAsJsonAsync(
            "/api/reporting/drilldown", new { definition = DrillDefinition("payroll") }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);

        HttpResponseMessage invalid = await host.Client.PostAsJsonAsync(
            "/api/reporting/drilldown",
            new { definition = DrillDefinition(), rowKeys = new object[] { "İçecek", "fazla" } },
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal("report.invalid", (await Json(invalid)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Sources_are_filtered_by_permission_and_admin_sees_all()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        JsonElement sources = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/sources", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["sales"], sources.EnumerateArray().Select(s => s.GetProperty("name").GetString()));
        Assert.Equal("Satışlar", sources[0].GetProperty("caption").GetString());

        host.Identity.As("boss", permissions: [], roles: ["Admin"]);
        sources = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/sources", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, sources.GetArrayLength());
    }

    [Fact]
    public async Task Source_detail_lists_fields_with_captions()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        JsonElement source = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/sources/sales", cancellationToken: TestContext.Current.CancellationToken);
        JsonElement amount = source.GetProperty("fields").EnumerateArray().Single(f => f.GetProperty("name").GetString() == "amount");
        Assert.Equal("Tutar", amount.GetProperty("caption").GetString());
        Assert.Equal("Number", amount.GetProperty("type").GetString());
        Assert.Equal("N2", amount.GetProperty("format").GetString());

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/reporting/sources/payroll", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/reporting/sources/yok", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();
        host.Identity.Id = null;

        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Client.GetAsync("/api/reporting/sources", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Run_returns_pivot_result()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/run", Run(Definition()), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement result = await Json(response);

        Assert.Equal(["Çeşni", "İçecek", "Şekerleme", "Genel toplam"], result.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("label").GetString()));
        Assert.Equal(186m, result.GetProperty("values")[3][0].GetDecimal());
        Assert.Equal("GrandTotal", result.GetProperty("rows")[3].GetProperty("kind").GetString());
        Assert.Equal("memory", result.GetProperty("mode").GetString());
    }

    [Fact]
    public async Task Run_maps_errors_to_problem_details()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage forbidden = await host.Client.PostAsJsonAsync("/api/reporting/run", Run(Definition("payroll")), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal("report.forbidden", (await Json(forbidden)).GetProperty("code").GetString());

        HttpResponseMessage missing = await host.Client.PostAsJsonAsync("/api/reporting/run", Run(Definition("yok")), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        HttpResponseMessage invalid = await host.Client.PostAsJsonAsync("/api/reporting/run", Run(Definition(filterExpression: "[amount] >")), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        JsonElement problem = await Json(invalid);
        Assert.Equal("report.invalid", problem.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("detail").GetString()));
    }

    [Fact]
    public async Task Run_applies_parameters_and_returns_their_values()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        // Varsayılanlar: 2024'ten itibaren, tüm ülkeler.
        JsonElement all = await Json(await host.Client.PostAsJsonAsync("/api/reporting/run", Run(ParameterizedDefinition()), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(186m, all.GetProperty("values")[3][0].GetDecimal());
        Assert.Equal(JsonValueKind.Null, all.GetProperty("parameters").GetProperty("countries").ValueKind);

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/run",
            Run(ParameterizedDefinition(), new { from = "2024-02-01", countries = new[] { "DE" } }), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        JsonElement filtered = await Json(response);
        Assert.Equal(["Çeşni", "İçecek", "Genel toplam"], filtered.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("label").GetString()));
        Assert.Equal(76m, filtered.GetProperty("values")[2][0].GetDecimal());
        Assert.Equal("DE", filtered.GetProperty("parameters").GetProperty("countries")[0].GetString());
    }

    [Fact]
    public async Task Invalid_parameter_values_are_rejected_with_all_errors()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/run",
            Run(ParameterizedDefinition(), new { from = "dün", countries = new[] { "FR" }, unknown = 1 }), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        string[] errors = (await Json(response)).GetProperty("errors").EnumerateArray().Select(e => e.GetString()!).ToArray();
        Assert.Contains(errors, e => e.Contains("'unknown' parametresi raporda yok", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("Başlangıç", StringComparison.Ordinal) && e.Contains("tarih", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("'FR' geçerli seçeneklerden değil", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Parameter_options_come_from_the_source()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/parameters/countries/options", Run(ParameterizedDefinition()), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["DE", "TR"], (await Json(response)).EnumerateArray().Select(o => o.GetProperty("value").GetString()));
        Assert.Equal(HttpStatusCode.BadRequest,
            (await host.Client.PostAsJsonAsync("/api/reporting/parameters/yok/options", Run(ParameterizedDefinition()), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Validate_returns_every_error_and_functions_are_listed()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        JsonElement ok = await Json(await host.Client.PostAsJsonAsync("/api/reporting/validate", ParameterizedDefinition(), cancellationToken: TestContext.Current.CancellationToken));
        Assert.True(ok.GetProperty("valid").GetBoolean());

        JsonElement bad = await Json(await host.Client.PostAsJsonAsync("/api/reporting/validate", new
        {
            dataSource = "sales",
            filterExpression = "[amount] * 'x' > 1",
            rows = new[] { new { field = "nope" } },
        }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.False(bad.GetProperty("valid").GetBoolean());
        Assert.Equal(2, bad.GetProperty("errors").GetArrayLength());

        JsonElement functions = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/functions", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains(functions.EnumerateArray(), f => f.GetProperty("name").GetString() == "Iif" && f.GetProperty("database").GetBoolean());
    }

    [Fact]
    public async Task Saved_report_runs_with_parameters()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();
        HttpResponseMessage created = await host.Client.PostAsJsonAsync("/api/reporting/saved", new { name = "Ülkeye göre", definition = ParameterizedDefinition() }, cancellationToken: TestContext.Current.CancellationToken);
        Guid id = (await Json(created)).GetProperty("id").GetGuid();

        JsonElement result = await Json(await host.Client.PostAsJsonAsync($"/api/reporting/saved/{id}/run", new { parameters = new { countries = new[] { "TR" } } }, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(110m, result.GetProperty("values")[2][0].GetDecimal());
        Assert.Equal("Ülkeye göre", result.GetProperty("title").GetString());

        // Alt başlık verilmezse parametre değerleri yazılır.
        HttpResponseMessage file = await host.Client.PostAsJsonAsync($"/api/reporting/saved/{id}/export", new { format = "Xlsx", parameters = new { countries = new[] { "TR" } } }, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, file.StatusCode);
        using var zip = new System.IO.Compression.ZipArchive(await file.Content.ReadAsStreamAsync(cancellationToken: TestContext.Current.CancellationToken));
        string xml = string.Concat(zip.Entries.Where(e => e.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(e =>
        {
            using var reader = new StreamReader(e.Open());
            return reader.ReadToEnd();
        }));
        Assert.Contains("Ülkeler: TR", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Global_permission_option_is_enforced()
    {
        await using ReportingHost host = await ReportingHost.StartAsync(o => o.Permission = "reports.view");

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/reporting/sources", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);

        host.Identity.As("u1", permissions: ["reports.view", "reports.sales"]);
        Assert.Equal(HttpStatusCode.OK, (await host.Client.GetAsync("/api/reporting/sources", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Theory]
    [InlineData("Xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx")]
    [InlineData("Pdf", "application/pdf", ".pdf")]
    [InlineData("Csv", "text/csv", ".csv")]
    public async Task Export_returns_file(string format, string contentType, string extension)
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/export", new { definition = Definition(), format, title = "Kategori: satış/ay" }, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(contentType, response.Content.Headers.ContentType!.MediaType);
        string? fileName = response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName;
        Assert.Equal("Kategori_ satış_ay" + extension, fileName);
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(bytes.Length > 50);
        if (format == "Csv")
            Assert.Matches("İçecek[;,]86", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Saved_reports_are_private_until_shared_and_scoped_to_tenant()
    {
        await using ReportingHost host = await ReportingHost.StartAsync();

        HttpResponseMessage created = await host.Client.PostAsJsonAsync("/api/reporting/saved", Save("Benim raporum"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        JsonElement report = await Json(created);
        string id = report.GetProperty("id").GetString()!;
        Assert.True(report.GetProperty("isOwner").GetBoolean());
        Assert.Equal("sales", report.GetProperty("dataSource").GetString());
        Assert.Equal("category", report.GetProperty("definition").GetProperty("rows")[0].GetProperty("field").GetString());
        Assert.EndsWith($"/api/reporting/saved/{id}", created.Headers.Location!.ToString(), StringComparison.Ordinal);

        await host.Client.PostAsJsonAsync("/api/reporting/saved", Save("Ortak rapor", shared: true), cancellationToken: TestContext.Current.CancellationToken);

        // aynı tenant'ta başka kullanıcı: yalnızca paylaşılanı görür, özel raporu açamaz
        host.Identity.As("u2");
        JsonElement list = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/saved", cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(["Ortak rapor"], list.EnumerateArray().Select(r => r.GetProperty("name").GetString()));
        Assert.False(list[0].GetProperty("canEdit").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync($"/api/reporting/saved/{id}", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);

        string sharedId = list[0].GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PutAsJsonAsync($"/api/reporting/saved/{sharedId}", Save("Değişti", shared: true), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.DeleteAsync($"/api/reporting/saved/{sharedId}", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);

        // başka tenant: paylaşılan da görünmez
        host.Identity.As("u3", tenant: "t2");
        Assert.Empty((await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/saved", cancellationToken: TestContext.Current.CancellationToken)).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync($"/api/reporting/saved/{sharedId}", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);

        // yönetici paylaşılanı silebilir
        host.Identity.As("boss", roles: ["Admin"]);
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/reporting/saved/{sharedId}", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);

        // sahip günceller ve siler
        host.Identity.As("u1");
        HttpResponseMessage updated = await host.Client.PutAsJsonAsync($"/api/reporting/saved/{id}", Save("Yeni ad"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Yeni ad", (await Json(updated)).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await host.Client.DeleteAsync($"/api/reporting/saved/{id}", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Empty((await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/saved", cancellationToken: TestContext.Current.CancellationToken)).EnumerateArray());
    }

    [Fact]
    public async Task Saving_validates_name_source_and_share_permission()
    {
        await using ReportingHost host = await ReportingHost.StartAsync(o => o.SharePermission = "reports.share");

        HttpResponseMessage empty = await host.Client.PostAsJsonAsync("/api/reporting/saved", Save("  "), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.True((await Json(empty)).GetProperty("errors").TryGetProperty("name", out _));

        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync("/api/reporting/saved", Save("Bordro", source: "payroll"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.PostAsJsonAsync("/api/reporting/saved", Save("Ortak", shared: true), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await host.Client.PostAsJsonAsync("/api/reporting/saved", Save("Özel"), cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public void File_names_are_sanitized()
    {
        Assert.Equal("a_b_c", ReportingEndpoints.FileName("a/b:c"));
        Assert.Equal("rapor", ReportingEndpoints.FileName("   "));
        Assert.Equal(80, ReportingEndpoints.FileName(new string('x', 200)).Length);
    }
}
