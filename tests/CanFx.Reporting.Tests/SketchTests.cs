// SketchTests.cs: yaklaşık özetler: HyperLogLog (farklı sayısı) ve t-digest (yüzdelik); birleştirme ve doğruluk.
namespace CanFx.Reporting.Tests;

public sealed class SketchTests
{
    [Fact]
    public void HyperLogLog_is_close_on_large_sets_and_exact_on_small_ones()
    {
        var large = new HyperLogLog();
        for (int i = 0; i < 200_000; i++)
            large.Add($"müşteri-{i}");
        double error = Math.Abs(large.Estimate() - 200_000) / 200_000.0;
        Assert.True(error < 0.03, $"hata {error:P2}");

        var small = new HyperLogLog();
        foreach (string name in new[] { "a", "b", "c", "a", "b" })
            small.Add(name);
        Assert.Equal(3, small.Estimate());
    }

    [Fact]
    public void HyperLogLog_merge_equals_union_and_equal_numbers_collide()
    {
        var first = new HyperLogLog();
        var second = new HyperLogLog();
        for (int i = 0; i < 1000; i++)
            first.Add(i);
        for (int i = 500; i < 1500; i++)
            second.Add(i);
        first.Merge(second);
        Assert.InRange(first.Estimate(), 1450, 1550);

        Assert.Equal(HyperLogLog.Hash(1.0m), HyperLogLog.Hash(1.00m));
        Assert.NotEqual(HyperLogLog.Hash("1"), HyperLogLog.Hash("2"));
    }

    [Fact]
    public void TDigest_matches_exact_percentiles_on_small_data()
    {
        var digest = new TDigest();
        foreach (double value in new double[] { 10, 20, 30, 40, 50 })
            digest.Add(value);

        Assert.Equal(30, digest.Quantile(0.5)!.Value, 6);
        Assert.Equal(10, digest.Quantile(0)!.Value, 6);
        Assert.Equal(50, digest.Quantile(1)!.Value, 6);
        Assert.Equal(46, digest.Quantile(0.9)!.Value, 6); // PERCENTILE.INC: 40 + 0,6 × 10
    }

    [Fact]
    public void TDigest_is_accurate_on_large_data_and_merges()
    {
        var left = new TDigest();
        var right = new TDigest();
        var random = new Random(42);
        for (int i = 0; i < 50_000; i++)
            (i % 2 == 0 ? left : right).Add(random.NextDouble() * 1000);
        left.Merge(right);

        Assert.InRange(left.Quantile(0.5)!.Value, 490, 510);
        Assert.InRange(left.Quantile(0.99)!.Value, 985, 995);
        Assert.Null(new TDigest().Quantile(0.5));
    }

    [Fact]
    public void Approximate_aggregates_in_a_report()
    {
        ReportDataSet data = ReportDataSet.From(Enumerable.Range(1, 1001).Select(i => new { Group = i % 2 == 0 ? "çift" : "tek", Value = (decimal)i, Key = $"k{i % 100}" }));
        var definition = new ReportDefinition
        {
            Rows = { new ReportDimension("group") },
            Measures =
            {
                new ReportMeasure("value", ReportAggregate.ApproxMedian) { Name = "median" },
                new ReportMeasure("value", ReportAggregate.ApproxPercentile) { Name = "p90", Percentile = 0.9 },
                new ReportMeasure("key", ReportAggregate.ApproxCountDistinct) { Name = "keys" },
            },
        };

        ReportResult result = SalesData.Engine().Run(definition, data);

        Assert.InRange((decimal)result.Value(result.GrandTotalRow, result.GrandTotalColumn, "median")!, 495m, 507m);
        Assert.InRange((decimal)result.Value(result.GrandTotalRow, result.GrandTotalColumn, "p90")!, 895m, 906m);
        Assert.InRange((decimal)result.Value(result.GrandTotalRow, result.GrandTotalColumn, "keys")!, 98m, 102m);
    }

    [Fact]
    public void Approximate_percentile_needs_a_value()
    {
        var definition = new ReportDefinition { Measures = { new ReportMeasure("value", ReportAggregate.ApproxPercentile) } };

        Assert.Contains(definition.Validate([new ReportField("value", ReportDataType.Number)]), e => e.Contains("Percentile", StringComparison.Ordinal));
    }
}

public sealed class ColumnDictionaryTests
{
    [Fact]
    public void Equal_values_share_one_object_but_decimals_keep_their_scale()
    {
        var dictionary = new ColumnDictionary(3);
        object?[] first = dictionary.Encode([new string('a', 3), 1.0m, new DateTime(2025, 1, 1)]);
        object?[] second = dictionary.Encode([new string('a', 3), 1.00m, new DateTime(2025, 1, 1)]);

        Assert.Same(first[0], second[0]);
        Assert.Same(first[2], second[2]);
        Assert.Equal("1.00", ((decimal)second[1]!).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Sharing_stops_when_a_column_has_too_many_values()
    {
        var dictionary = new ColumnDictionary(1, maxDistinct: 2);
        dictionary.Encode(["a"]);
        dictionary.Encode(["b"]);
        dictionary.Encode(["c"]); // sınır: sütun bırakılır
        string fresh = new('a', 1);
        object?[] row = dictionary.Encode([fresh]);

        Assert.Same(fresh, row[0]); // paylaşılmadı: ilk "a" yerine geçmedi
    }
}
