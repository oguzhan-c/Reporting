// ChartAxisTests.cs: basamaklı çizgi, logaritmik eksen, dönüşümlü şerit, sabit çizgi, etiket yeri ve gösterge başlığı.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ChartAxisTests
{
    private sealed record Point(string Name, decimal Value);

    private static readonly Point[] Points = [new("A", 1m), new("B", 30m), new("C", 700m), new("D", 50m)];

    private static List<PrintedElement> Elements(ChartItem chart) =>
        Assert.Single(new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { ReportFooter = new ReportBand { Height = 70, Items = [chart with { Width = 140, Height = 60 }] } }, ReportDataSet.From(Points)).Pages)
            .Elements.ToList();

    private static ChartItem Chart(ChartKind kind) => new() { Kind = kind, Category = "[name]", Series = [new ChartSeries { Value = "Sum([value])" }], ShowLegend = false };

    private static List<string> Texts(List<PrintedElement> elements) => elements.OfType<PrintedText>().Select(t => string.Join(" ", t.Lines)).ToList();

    [Fact]
    public void Step_line_has_horizontal_then_vertical_segments()
    {
        PrintedPath step = Elements(Chart(ChartKind.StepLine)).OfType<PrintedPath>().Single(p => !p.Closed);

        Assert.Equal(7, step.Points.Count); // 4 nokta + 3 köşe
        Assert.Equal(step.Points[0].Y, step.Points[1].Y, 3);
        Assert.Equal(step.Points[1].X, step.Points[2].X, 3);
    }

    [Fact]
    public void Logarithmic_axis_uses_powers_of_ten()
    {
        List<string> texts = Texts(Elements(Chart(ChartKind.Line) with { ValueLogarithmic = true }));

        Assert.Contains("1", texts);
        Assert.Contains("10", texts);
        Assert.Contains("100", texts);
        Assert.Contains("1.000", texts);
        Assert.DoesNotContain("200", texts);
    }

    [Fact]
    public void Interlaced_constant_lines_label_position_and_legend_title()
    {
        var chart = Chart(ChartKind.Column) with
        {
            Interlaced = true,
            ConstantLines = [new ChartConstantLine(400) { Label = "Hedef" }],
            ShowValues = true,
            LabelPosition = ChartLabelPosition.Inside,
            ShowLegend = true,
            LegendTitle = "Seriler",
            Series = [new ChartSeries { Value = "Sum([value])", Caption = "Toplam" }, new ChartSeries { Value = "Max([value])", Caption = "En çok" }],
        };

        List<PrintedElement> elements = Elements(chart);

        Assert.Contains(elements.OfType<PrintedRectangle>(), r => r.Fill == "#F4F5F7");
        PrintedLine target = Assert.Single(elements.OfType<PrintedLine>(), l => l.Dash == LineDash.Dash);
        Assert.Equal("#E15759", target.Color);
        Assert.Contains("Hedef", Texts(elements));
        Assert.Contains("Seriler", Texts(elements));

        // İçeride: değer etiketi sütunun üst kenarının altında.
        PrintedRectangle tallest = elements.OfType<PrintedRectangle>().Where(r => r.Fill != "#F4F5F7" && r.Width > 3).MinBy(r => r.Y)!;
        Assert.Contains(elements.OfType<PrintedText>(), t => t.Lines[0] == "700" && t.Y >= tallest.Y - 0.01 && t.Y < tallest.Y + 5);
    }
}
