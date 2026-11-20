// ReportDocumentEndpointTests.cs: belge raporlarının uçları: liste (yetkiye göre), sayfalar, dışa aktarma, dil.
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using CanFx.Reporting.Documents;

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

        JsonElement list = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/documents");

        JsonElement only = Assert.Single(list.EnumerateArray());
        Assert.Equal("Satislar", only.GetProperty("name").GetString());
        Assert.Equal("Satışlar", only.GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await host.Client.GetAsync("/api/reporting/documents/Bordro")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await host.Client.GetAsync("/api/reporting/documents/Yok")).StatusCode);
    }

    [Fact]
    public async Task Detail_is_shown_in_the_requested_language()
    {
        await using ReportingHost host = await Start();

        JsonElement document = await host.Client.GetFromJsonAsync<JsonElement>("/api/reporting/documents/Satislar?culture=en-US");

        Assert.Equal("Sales", document.GetProperty("title").GetString());
        Assert.Equal("Country", document.GetProperty("parameters")[0].GetProperty("caption").GetString());
        Assert.Contains("en", document.GetProperty("languages").EnumerateArray().Select(l => l.GetString()));
        Assert.Equal(HttpStatusCode.BadRequest, (await host.Client.GetAsync("/api/reporting/documents/Satislar?culture=xx-NOPE-1")).StatusCode);
    }

    [Fact]
    public async Task Pages_are_returned_for_the_viewer_with_parameters_applied()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/pages", new { parameters = new { country = "TR" } });
        response.EnsureSuccessStatusCode();
        JsonElement printed = await response.Content.ReadFromJsonAsync<JsonElement>();

        Assert.True(printed.GetProperty("pageWidth").GetDouble() > 500);
        JsonElement elements = printed.GetProperty("pages")[0].GetProperty("elements");
        List<string?> texts = elements.EnumerateArray().Where(e => e.GetProperty("type").GetString() == "text")
            .Select(e => e.GetProperty("lines")[0].GetString()).ToList();
        Assert.Contains("İçecek", texts);
        Assert.Contains("Şekerleme", texts);
        Assert.DoesNotContain("Çeşni", texts); // DE
    }

    [Theory]
    [InlineData("Pdf", "application/pdf", ".pdf")]
    [InlineData("Html", "text/html", ".html")]
    [InlineData("Xlsx", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", ".xlsx")]
    [InlineData("Csv", "text/csv", ".csv")]
    public async Task Export_returns_the_file(string format, string contentType, string extension)
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", new { format });

        response.EnsureSuccessStatusCode();
        Assert.Equal(contentType, response.Content.Headers.ContentType!.MediaType);
        Assert.EndsWith(extension, response.Content.Headers.ContentDisposition!.FileNameStar ?? response.Content.Headers.ContentDisposition.FileName, StringComparison.Ordinal);
        Assert.True((await response.Content.ReadAsByteArrayAsync()).Length > 0);
    }

    [Fact]
    public async Task Csv_export_contains_the_rows()
    {
        await using ReportingHost host = await Start();

        HttpResponseMessage response = await host.Client.PostAsJsonAsync("/api/reporting/documents/Satislar/export", new { format = "Csv" });

        string csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains("Çeşni;40", csv, StringComparison.Ordinal);
    }
}
