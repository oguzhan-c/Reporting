// InteractionTests.cs: etkileşimli sıralama ($sort, SortField) ve açılır gruplar ($expand, DrillDownControl).
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class InteractionTests
{
    private sealed record Row(string Group, string Name, decimal Amount);

    private static readonly Row[] Rows = [new("A", "a1", 30m), new("A", "a2", 10m), new("B", "b1", 20m)];

    private static PrintedDocument Render(ReportDocument document, Dictionary<string, object?>? parameters = null) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(Rows), parameters);

    private static List<string> Texts(PrintedDocument printed) =>
        printed.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).Select(t => string.Join(" ", t.Lines)).ToList();

    private static ReportDocument Sortable() => new()
    {
        PageHeader = new ReportBand { Height = 6, Items = [new TextItem { Text = "Tutar", Width = 30, SortField = "[amount]" }] },
        Detail = new ReportBand { Height = 6, Items = [new TextItem { Text = "{[name]}", Width = 30 }] },
    };

    [Fact]
    public void Sort_parameter_reorders_detail_and_header_links_to_next_state()
    {
        PrintedDocument plain = Render(Sortable());
        Assert.Equal(["Tutar", "a1", "a2", "b1"], Texts(plain));
        Assert.Equal("sort:%5Bamount%5D", plain.Pages[0].Elements.OfType<PrintedText>().First().Link);

        PrintedDocument ascending = Render(Sortable(), new() { ["$sort"] = "[amount]" });
        Assert.Equal(["Tutar", "a2", "b1", "a1"], Texts(ascending));
        Assert.Equal("sort:-%5Bamount%5D", ascending.Pages[0].Elements.OfType<PrintedText>().First().Link);

        PrintedDocument descending = Render(Sortable(), new() { ["$sort"] = "-[amount]" });
        Assert.Equal(["Tutar", "a1", "b1", "a2"], Texts(descending));
    }

    [Fact]
    public void Unknown_sort_expression_is_ignored()
    {
        Assert.Equal(["Tutar", "a1", "a2", "b1"], Texts(Render(Sortable(), new() { ["$sort"] = "[name] + 'x'" })));
    }

    private static ReportDocument Drillable(bool expanded = false) => new()
    {
        Groups =
        [
            new ReportGroup("[group]") { Header = new ReportBand { Height = 6, Items = [new TextItem { Name = "ac", Text = "Grup {[group]} ({Sum([amount])})", Width = 60 }] } },
        ],
        Detail = new ReportBand { Height = 6, DrillDownControl = "ac", DrillDownExpanded = expanded, Items = [new TextItem { Text = "{[name]}", Width = 30 }] },
    };

    [Fact]
    public void Drill_down_band_is_collapsed_until_toggled()
    {
        PrintedDocument collapsed = Render(Drillable());
        Assert.Equal(["Grup A (40)", "Grup B (20)"], Texts(collapsed));
        Assert.Equal(["drill:0%3AA", "drill:0%3AB"], collapsed.Pages[0].Elements.OfType<PrintedText>().Select(t => t.Link));

        Assert.Equal(["Grup A (40)", "a1", "a2", "Grup B (20)"], Texts(Render(Drillable(), new() { ["$expand"] = new List<object?> { "0:A" } })));
        Assert.Equal(["Grup A (40)", "Grup B (20)", "b1"], Texts(Render(Drillable(expanded: true), new() { ["$expand"] = new List<object?> { "0:A" } })));
    }

    [Fact]
    public void Viewer_only_links_are_left_out_of_exports()
    {
        PrintedDocument printed = Render(Drillable());

        Assert.DoesNotContain("drill:", Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(printed)), StringComparison.Ordinal);
        Assert.DoesNotContain("drill:", ReportDocumentExporter.ToHtml(printed), StringComparison.Ordinal);
    }

    [Fact]
    public void Validate_checks_drill_control_and_sort_field()
    {
        var document = Drillable();
        document.Detail = document.Detail! with { DrillDownControl = "yok" };
        document.PageHeader = new ReportBand { Height = 6, Items = [new TextItem { Text = "x", SortField = "[yok]" }] };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Rows).Fields);

        Assert.Contains(errors, e => e.StartsWith("Detail.DrillDownControl", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("SortField", StringComparison.Ordinal));
    }
}
