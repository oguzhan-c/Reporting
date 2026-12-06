// DrillDownTests.cs: pivot hücresinin ayrıntı satırları; her hücrede ayrıntı satırlarının toplamı hücre değerine eşit olmalı.
namespace CanFx.Reporting.Tests;

public class DrillDownTests
{
    private static ReportDrillDownResult Drill(ReportDefinition definition, IReadOnlyList<object?> rowKeys, IReadOnlyList<object?> columnKeys, ReportDrillDownOptions? options = null) =>
        SalesData.Engine().DrillDown(definition, SalesData.DataSet, new ReportDrillDownRequest
        {
            RowKeys = rowKeys,
            ColumnKeys = columnKeys,
            Options = options ?? new ReportDrillDownOptions { Limit = 10_000 },
        });

    private static int IndexOf(ReportDrillDownResult result, string field) =>
        result.Fields.Select((f, i) => (f.Name, i)).Single(x => string.Equals(x.Name, field, StringComparison.OrdinalIgnoreCase)).i;

    private static decimal Number(object? value) => Convert.ToDecimal(value, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Her hücre (ara ve genel toplamlar dahil) için ayrıntı satırlarının cirosu hücredeki ciroya eşit.</summary>
    private static void AssertEveryCellMatches(ReportDefinition definition)
    {
        ReportResult result = SalesData.Run(definition);
        Assert.NotEmpty(result.Rows);
        for (int r = 0; r < result.Rows.Count; r++)
        {
            for (int c = 0; c < result.Columns.Count; c++)
            {
                ReportDrillDownResult detail = Drill(definition, result.Rows[r].Keys, result.Columns[c].Keys);
                int revenue = IndexOf(detail, "lineTotal");
                decimal sum = detail.Rows.Sum(row => Number(row[revenue]));
                decimal expected = (decimal?)result.Value(r, c, 0) ?? 0m;
                Assert.True(expected == sum, $"Satır '{result.Rows[r].Label}', sütun '{result.Columns[c].Label}': hücre {expected}, ayrıntı {sum}");
                Assert.Equal((long)detail.Rows.Count, detail.TotalCount);
            }
        }
    }

    [Fact]
    public void Plain_dimensions_match_every_cell()
    {
        AssertEveryCellMatches(SalesData.WithLineTotal(d =>
        {
            d.Rows.Add(new ReportDimension("category"));
            d.Rows.Add(new ReportDimension("product"));
            d.Columns.Add(new ReportDimension("country"));
        }));
    }

    [Theory]
    [InlineData(DateGrouping.Year)]
    [InlineData(DateGrouping.YearQuarter)]
    [InlineData(DateGrouping.YearMonth)]
    [InlineData(DateGrouping.YearWeek)]
    [InlineData(DateGrouping.Quarter)]
    [InlineData(DateGrouping.Month)]
    [InlineData(DateGrouping.DayOfWeek)]
    [InlineData(DateGrouping.DayOfMonth)]
    [InlineData(DateGrouping.Date)]
    public void Date_groupings_match_every_cell(DateGrouping grouping)
    {
        AssertEveryCellMatches(SalesData.WithLineTotal(d =>
        {
            d.Rows.Add(new ReportDimension("category"));
            d.Columns.Add(new ReportDimension("orderDate") { DateGrouping = grouping });
        }));
    }

    [Fact]
    public void Ranges_first_letters_and_empty_values_match_every_cell()
    {
        AssertEveryCellMatches(SalesData.WithLineTotal(d =>
        {
            d.Rows.Add(new ReportDimension("unitPrice") { RangeSize = 10m });
            d.Rows.Add(new ReportDimension("customer"));
            d.Columns.Add(new ReportDimension("product") { FirstLetter = true });
        }));
    }

    [Fact]
    public void Keys_arriving_as_json_are_understood()
    {
        ReportDefinition definition = SalesData.WithLineTotal(d =>
        {
            d.Rows.Add(new ReportDimension("category"));
            d.Columns.Add(new ReportDimension("orderDate") { DateGrouping = DateGrouping.Year });
        });
        using var json = System.Text.Json.JsonDocument.Parse("""{ "rows": ["İçecek"], "columns": [2024] }""");
        object?[] rows = [.. json.RootElement.GetProperty("rows").EnumerateArray().Select(e => (object?)e)];
        object?[] columns = [.. json.RootElement.GetProperty("columns").EnumerateArray().Select(e => (object?)e)];

        ReportDrillDownResult detail = Drill(definition, rows, columns);

        Assert.Equal(3, detail.TotalCount);
        Assert.Equal(186m, detail.Rows.Sum(r => Number(r[IndexOf(detail, "lineTotal")])));
    }

    [Fact]
    public void Definition_filters_apply_and_rows_are_sorted_paged_and_projected()
    {
        ReportDefinition definition = SalesData.WithLineTotal(d =>
        {
            d.Rows.Add(new ReportDimension("category"));
            d.FilterExpression = "[country] = 'TR'";
        });

        ReportDrillDownResult all = Drill(definition, [], []);
        Assert.Equal(4, all.TotalCount);

        ReportDrillDownResult page = Drill(definition, [], [], new ReportDrillDownOptions
        {
            SortField = "lineTotal",
            SortDescending = true,
            Offset = 1,
            Limit = 2,
            Fields = ["product", "lineTotal"],
        });

        Assert.Equal(4, page.TotalCount);
        Assert.Equal(["product", "lineTotal"], page.Fields.Select(f => f.Name));
        Assert.Equal([50m, 45m], page.Rows.Select(r => Number(r[1])));
        Assert.Equal((1, 2), (page.Offset, page.Limit));
    }

    [Fact]
    public void More_keys_than_dimensions_is_rejected()
    {
        ReportDefinition definition = SalesData.WithLineTotal(d => d.Rows.Add(new ReportDimension("category")));

        Assert.Throws<ReportDefinitionException>(() => Drill(definition, ["İçecek", "Çay"], []));
    }
}
