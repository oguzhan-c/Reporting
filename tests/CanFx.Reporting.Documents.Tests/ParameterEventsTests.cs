// ParameterEventsTests.cs: parametre olayları (IReportParameterEvents): form öncesi varsayılan, bağımlı değer, gönderimde değiştirme / hata.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ParameterEventsTests
{
    public sealed class Row
    {
        public string Name { get; set; } = "";
    }

    private static readonly Row[] Rows = [new() { Name = "a" }];

    private sealed class Events : IReportParameterEvents
    {
        public ValueTask BeforeShowAsync(ReportParametersShowingEvent e, CancellationToken cancellationToken)
        {
            int index = e.Parameters.FindIndex(p => p.Name == "baslik");
            e.Parameters[index] = e.Parameters[index] with { DefaultValue = "Kullanıcının şubesi" };
            return default;
        }

        public ValueTask ValueChangedAsync(ReportParameterChangedEvent e, CancellationToken cancellationToken)
        {
            if (e.Parameter == "baslik")
                e.Values["altBaslik"] = $"{e.Values["baslik"]} / detay";
            return default;
        }

        public ValueTask SubmitAsync(ReportParametersSubmittingEvent e, CancellationToken cancellationToken)
        {
            if (e.Values.TryGetValue("baslik", out object? value) && value is "yasak")
                e.Errors.Add("Bu başlık kullanılamaz.");
            else
                e.Values["baslik"] = ((value as string) ?? "Varsayılan").ToUpperInvariant();
            return default;
        }
    }

    private static ReportDocument Document() => new()
    {
        Name = "Liste",
        DataSource = "rows",
        Parameters = [new ReportParameter("baslik", ReportDataType.String) { AllowNull = true }, new ReportParameter("altBaslik", ReportDataType.String) { AllowNull = true }],
        ReportHeader = new ReportBand { Height = 6, Items = [new TextItem { Text = "{?baslik}", Width = 60 }] },
    };

    private static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IReportParameterEvents, Events>();
        services.AddCanReporting().AddSource("rows", _ => Rows.AsQueryable()).AddDocument(Document());
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Events_shape_the_form_and_the_submitted_values()
    {
        await using ServiceProvider provider = Services();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService documents = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();
        CancellationToken cancellationToken = TestContext.Current.CancellationToken;

        Assert.True(documents.HasParameterEvents);
        IReadOnlyList<ReportParameter> shown = await documents.ShowParametersAsync(Document(), cancellationToken: cancellationToken);
        Assert.Equal("Kullanıcının şubesi", shown[0].DefaultValue);
        Assert.Null(Document().Parameters[0].DefaultValue); // raporun kendisi değişmez

        ReportParameterChange change = await documents.ParameterChangedAsync(Document(), "baslik", new Dictionary<string, object?> { ["baslik"] = "Ege" }, cancellationToken: cancellationToken);
        Assert.Equal("Ege / detay", change.Values["altBaslik"]);

        PrintedDocument printed = await documents.RenderAsync(Document(), new Dictionary<string, object?> { ["baslik"] = "ege" }, cancellationToken: cancellationToken);
        Assert.Equal("EGE", printed.Pages[0].Elements.OfType<PrintedText>().First().Lines[0]);

        var error = await Assert.ThrowsAsync<ReportDefinitionException>(() =>
            documents.RenderAsync(Document(), new Dictionary<string, object?> { ["baslik"] = "yasak" }, cancellationToken: cancellationToken));
        Assert.Equal(["Bu başlık kullanılamaz."], error.Errors);
    }
}
