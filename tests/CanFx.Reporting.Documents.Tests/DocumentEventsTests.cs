// DocumentEventsTests.cs: üretim olayları (IReportDocumentEvents): önce / sonra, BeforePrint ile parça değiştirme ve atma, hata.
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Documents.Tests;

public sealed class DocumentEventsTests
{
    public sealed class Row
    {
        public string Name { get; set; } = "";

        public decimal Amount { get; set; }
    }

    private static readonly Row[] Rows = [new() { Name = "a", Amount = 5 }, new() { Name = "b", Amount = 500 }, new() { Name = "gizli", Amount = 1 }];

    private sealed class Recorder : IReportDocumentEvents
    {
        public List<string> Calls { get; } = [];

        public ValueTask BeforeRenderAsync(ReportRenderingEvent e, CancellationToken cancellationToken)
        {
            Calls.Add("before:" + e.Document.Name);
            return default;
        }

        public void BeforePrint(ReportPrintEvent e)
        {
            if (e.Element is PrintedText text && e.Field("amount") is decimal amount && amount > 100)
                e.Element = text with { Color = "#FF0000" };
            if (e.Field("name") is "gizli")
                e.Cancel = true;
        }

        public ValueTask AfterRenderAsync(ReportRenderedEvent e, CancellationToken cancellationToken)
        {
            Calls.Add($"after:{e.Printed.Pages.Count}");
            return default;
        }

        public ValueTask OnErrorAsync(ReportRenderErrorEvent e, CancellationToken cancellationToken)
        {
            Calls.Add("error:" + e.Error.GetType().Name);
            return default;
        }
    }

    private static ReportDocument Document(string text = "{[name]}") => new()
    {
        Name = "Liste",
        DataSource = "rows",
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Name = "Ad", Text = text, Width = 40 }] },
    };

    private static ServiceProvider Services(Recorder recorder)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IReportDocumentEvents>(recorder);
        services.AddCanReporting().AddSource("rows", _ => Rows.AsQueryable()).AddDocument(Document());
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Events_run_around_rendering_and_can_change_parts()
    {
        var recorder = new Recorder();
        await using ServiceProvider provider = Services(recorder);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService documents = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();

        PrintedDocument printed = await documents.RenderAsync(Document(), cancellationToken: TestContext.Current.CancellationToken);

        List<PrintedText> texts = printed.Pages[0].Elements.OfType<PrintedText>().ToList();
        Assert.Equal(["a", "b"], texts.Select(t => t.Lines[0]));
        Assert.Equal("#FF0000", texts[1].Color);
        Assert.Equal(["before:Liste", "after:1"], recorder.Calls);
    }

    [Fact]
    public async Task Errors_are_reported_and_rethrown()
    {
        var recorder = new Recorder();
        await using ServiceProvider provider = Services(recorder);
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        IReportDocumentService documents = scope.ServiceProvider.GetRequiredService<IReportDocumentService>();

        await Assert.ThrowsAsync<ReportDefinitionException>(() => documents.RenderAsync(Document("{[yok]}"), cancellationToken: TestContext.Current.CancellationToken));

        Assert.Contains("error:ReportDefinitionException", recorder.Calls);
    }
}
