// GroupSortTests.cs: grupları toplamlarına göre sıralama, ilk N grup, parametreye bağlı sıralama yönü.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class GroupSortTests
{
    private static readonly Sale[] Sales =
    [
        new("A", "a1", 10m, new DateTime(2024, 1, 1)),
        new("B", "b1", 50m, new DateTime(2024, 1, 2)),
        new("B", "b2", 40m, new DateTime(2024, 1, 3)),
        new("C", "c1", 30m, new DateTime(2024, 1, 4)),
    ];

    private static List<string> Texts(ReportDocument document, Dictionary<string, object?>? parameters = null) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(document, ReportDataSet.From(Sales), parameters).Pages.SelectMany(p => p.Elements).OfType<PrintedText>()
            .Select(t => string.Join(" ", t.Lines)).ToList();

    private static ReportBand Line(string text) => new() { Height = 6, Items = [new TextItem { Text = text, Width = 60 }] };

    [Fact]
    public void Groups_are_sorted_by_their_summary()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { SortExpression = "Sum([amount])", SortDescending = true, Header = Line("{[category]} {Sum([amount])}") } },
        };

        Assert.Equal(["B 90", "C 30", "A 10"], Texts(document));
    }

    [Fact]
    public void Top_keeps_the_first_groups_and_report_totals_follow()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { SortExpression = "Sum([amount])", SortDescending = true, Top = 2, Header = Line("{[category]}") } },
            ReportFooter = Line("Toplam {Sum([amount])}"),
        };

        Assert.Equal(["B", "C", "Toplam 120"], Texts(document));
    }

    [Fact]
    public void Direction_follows_a_parameter()
    {
        var document = new ReportDocument
        {
            Parameters = { new ReportParameter("yon", ReportDataType.String) { DefaultValue = "Artan" } },
            Sort = { new ReportSortKey("[amount]") { DescendingExpression = "?yon = 'Azalan'" } },
            Detail = Line("{[product]}"),
        };

        Assert.Equal(["a1", "c1", "b2", "b1"], Texts(document));
        Assert.Equal(["b1", "b2", "c1", "a1"], Texts(document, new Dictionary<string, object?> { ["yon"] = "Azalan" }));
    }

    [Fact]
    public void Running_report_total_follows_the_arranged_order()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { SortExpression = "Sum([amount])", SortDescending = true } },
            Detail = Line("{RunningSum([amount], 'Report')}"),
        };

        Assert.Equal(["50", "90", "120", "130"], Texts(document));
    }

    [Fact]
    public void Validate_checks_new_expressions()
    {
        var document = new ReportDocument
        {
            Groups = { new ReportGroup("[category]") { SortExpression = "Sum([missing])", Top = -1 } },
            Sort = { new ReportSortKey("[amount]") { DescendingExpression = "?nope" } },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(Sales).Fields);

        Assert.Contains(errors, e => e.StartsWith("Groups[0].SortExpression", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Groups[0]: Top", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.StartsWith("Sort[0].DescendingExpression", StringComparison.Ordinal));
    }
}
