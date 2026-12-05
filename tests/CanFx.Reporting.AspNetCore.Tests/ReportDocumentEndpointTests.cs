// ReportDocumentEndpointTests.cs: belge raporlarının uçları: liste (yetkiye göre), sayfalar, dışa aktarma, dil.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.AspNetCore.Tests;

public sealed class ReportDocumentEndpointTests
{
    private static ReportDocument Sales() => new()
    {
        Name = "Satislar",
        Title = "Satışlar",
        DataSource = "sales",
        Parameters = [new ReportParameter("country", ReportDataType.String) { Caption = "Ülke", AllowNull = true }],
        FilterExpression = "IsNull(?country) or [country] = ?country",
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[category]}", Width = 50 }, new TextItem { X = 50, Text = "{[amount]}", Width = 30 }] },
        Translations = { ["en"] = new Dictionary<string, string> { ["Satışlar"] = "Sales", ["Ülke"] = "Country" } },
    };

    private static ReportDocument Payroll() => new()
    {
        Name = "Bordro",
        DataSource = "payroll",
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[category]}", Width = 50 }] },
    };

    private static Task<ReportingHost> Start() => ReportingHost.StartAsync(reporting: r => r.AddDocument(Sales()).AddDocument(Payroll()));

    [Fact]
    public async Task List_shows_only_documents_of_allowed_sources()
    {
        await using ReportingHost host = await Start();

        JsonElement list = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/documents", cancellationToken: TestContext.Current.CancellationToken);

        JsonElement only = Assert.Single(list.EnumerateArray());
        Assert.Equal("Satislar", only.GetProperty("name").GetString());
        Assert.Equal("Satışlar", only.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/reporting/documents/Bordro", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/reporting/documents/Yok", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Detail_is_shown_in_the_requested_language()
    {
        await using ReportingHost host = await Start();

        JsonElement document = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/documents/Satislar?culture=en-US", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("Sales", document.GetProperty("title").GetString());
        Assert.Equal("Country", document.GetProperty("parameters")[0].GetProperty("caption").GetString());
        Assert.Contains("en", document.GetProperty("languages").EnumerateArray().Select(l => l.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.GetAsync("/api/reporting/documents/Satislar?culture=xx-NOPE-1", cancellationToken: TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Pages_are_returned_for_the_viewer_with_parameters_applied()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/pages", new { parameters = new { country = "TR" } }, cancellationToken: TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        JsonElement printed = await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(printed.GetProperty("pageWidth").GetDouble() > 500);
        JsonElement elements = printed.GetProperty("pages")[0].GetProperty("elements");
        List<string?> texts = elements.EnumerateArray().Where(e => e.GetProperty("type").GetString() == "text")
            .Select(e => e.GetProperty("lines")[0].GetString()).ToList();
        Assert.Contains("İçecek", texts);
        Assert.Contains("Şekerleme", texts);
        Assert.DoesNotContain("Çeşni", texts); // DE
    }

    [Fact]
    public async Task Stream_reports_progress_then_the_document()
    {
        await using ReportingHost host = await Start();
        CancellationToken token = TestContext.Current.CancellationToken;

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/pages/stream", new { parameters = new { country = "TR" } }, token);
        response.EnsureSuccessStatusCode();
        Assert.Equal("application/x-ndjson", response.Content.Headers.ContentType?.MediaType);
        string[] lines = (await response.Content.ReadAsStringAsync(token)).Split('\n', StringSplitOptions.RemoveEmptyEntries);

        List<JsonElement> messages = lines.Select(l => JsonDocument.Parse(l).RootElement).ToList();
        Assert.Equal("progress", messages[0].GetProperty("type").GetString());
        JsonElement last = messages[^1];
        Assert.Equal("document", last.GetProperty("type").GetString());
        Assert.True(last.GetProperty("document").GetProperty("pages").GetArrayLength() > 0);
        JsonElement finalProgress = messages[^2];
        Assert.Equal(finalProgress.GetProperty("total").GetInt32(), finalProgress.GetProperty("done").GetInt32());
    }

    [Fact]
    public async Task Stream_errors_before_rendering_are_plain_responses()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Yok/pages/stream", new { }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private sealed class FakeImages : IReportImageRenderer
    {
        public byte[] Render(PrintedDocument document, IReadOnlyList<PrintedPage> pages, ReportDocumentFormat format, ImageExportOptions options, ReportFontCollection? fonts) =>
            [0x89, (byte)'P', (byte)'N', (byte)'G'];
    }

    [Fact]
    public async Task Image_formats_need_a_renderer()
    {
        await using ReportingHost host = await Start();

        List<string>? formats = await host.Client.GetFromJsonAsync<List<string>>("/api/reporting/documents/formats", TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Png", formats!);
        Assert.Contains("Docx", formats!);
        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", new { format = "Png" }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Registered_renderer_exports_png()
    {
        await using ReportingHost host = await ReportingHost.StartAsync(reporting: r =>
        {
            r.AddDocument(Sales());
            r.Services.AddSingleton<IReportImageRenderer, FakeImages>();
        });

        List<string>? formats = await host.Client.GetFromJsonAsync<List<string>>("/api/reporting/documents/formats", TestContext.Current.CancellationToken);
        Assert.Contains("Png", formats!);
        Assert.Contains("Jpeg", formats!);
        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", new { format = "Png" }, TestContext.Current.CancellationToken);
        response.EnsureSuccessStatusCode();
        Assert.Equal("image/png", response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(".png", response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Email_without_a_sender_is_not_found()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/email", new { recipients = new[] { "a@b.com" } }, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Theory]
    [InlineData("Pdf", "application/pdf", ".pdf")]
    [InlineData("Html", "text/html", ".html")]
    [InlineData("Xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx")]
    [InlineData("Csv", "text/csv", ".csv")]
    public async Task Export_returns_the_file(string format, string contentType, string extension)
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", new { format }, cancellationToken: TestContext.Current.CancellationToken);

        response.EnsureSuccessStatusCode();
        Assert.Equal(contentType, response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(extension, response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName, StringComparison.Ordinal);
        Assert.True((await response.Content.ReadAsByteArrayAsync(cancellationToken: TestContext.Current.CancellationToken)).Length > 0);
    }

    [Fact]
    public async Task Csv_export_contains_the_rows()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", new { format = "Csv" }, cancellationToken: TestContext.Current.CancellationToken);

        string csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("Çeşni;40", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unsaved_definition_is_exported_for_designers_only()
    {
        await using ReportingHost host = await Start();
        ReportDocument draft = Sales();
        draft.Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[country]}", Width = 50 }, new TextItem { X = 50, Text = "{[amount]}", Width = 30 }] };
        var request = new { format = "Csv", definition = ReportDocumentJson.Serialize(draft) };

        HttpResponseMessage refused = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", request, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);

        host.Identity.As("admin", roles: ["Admin"]);
        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", request, cancellationToken: TestContext.Current.CancellationToken);

        string csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync(cancellationToken: TestContext.Current.CancellationToken));
        Assert.Contains("DE;40", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("Çeşni", csv, StringComparison.Ordinal);
    }
}
