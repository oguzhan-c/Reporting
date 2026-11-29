// RenderProgressTests.cs: sayfalama ilerlemesi ve iptali (aşamalı üretim).
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class RenderProgressTests
{
    private sealed record Row(string Name);

    private static readonly Row[] Rows = Enumerable.Range(1, 500).Select(i => new Row($"r{i}")).ToArray();

    private static ReportDocument Document() => new() { Detail = new ReportBand { Height = 10, Items = [new TextItem { Text = "{[name]}", Width = 60 }] } };

    /// <summary>Senkron ilerleme (Progress&lt;T&gt; olayı başka iş parçacığında çalışır; testte sıralı toplanmalı).</summary>
    private sealed class Collect : IProgress<ReportRenderProgress>
    {
        public List<ReportRenderProgress> Steps { get; } = [];

        public void Report(ReportRenderProgress value) => Steps.Add(value);
    }

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    [Fact]
    public void Progress_grows_and_ends_with_all_bands_placed()
    {
        var progress = new Collect();

        PrintedDocument printed = Engine().Render(Document(), ReportDataSet.From(Rows), sources: new ReportDocumentSources { Progress = progress });

        Assert.True(progress.Steps.Count > 3);
        Assert.Equal(progress.Steps.Select(s => s.Done).Order(), progress.Steps.Select(s => s.Done));
        ReportRenderProgress last = progress.Steps[^1];
        Assert.Equal(last.Total, last.Done);
        Assert.Equal(printed.Pages.Count, last.Pages);
    }

    [Fact]
    public void Cancellation_stops_pagination()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            Engine().Render(Document(), ReportDataSet.From(Rows), sources: new ReportDocumentSources { Cancellation = cancel.Token }));
    }
}
