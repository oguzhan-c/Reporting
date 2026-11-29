// RightToLeftTests.cs: sağdan sola düzen: konumların aynalanması, hizalama / kenarlık değişimi, kültürden açılma, görsel sıra.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class RightToLeftTests
{
    private sealed record Row(string Name);

    private static ReportDocument Document(bool? rightToLeft) => new()
    {
        RightToLeft = rightToLeft,
        Detail = new ReportBand
        {
            Height = 10,
            Items =
            [
                new TextItem { Text = "{[name]}", X = 10, Width = 40, BorderWidth = 1, BorderSides = "Left" },
                new LineItem { X = 60, Width = 20, Height = 5 },
            ],
        },
    };

    private static PrintedDocument Render(ReportDocument document, string culture = "tr-TR") =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo(culture) })
            .Render(document, ReportDataSet.From(new[] { new Row("a") }));

    [Fact]
    public void Layout_is_mirrored_on_the_page()
    {
        PrintedDocument ltr = Render(Document(false));
        PrintedDocument rtl = Render(Document(true));

        PrintedText left = ltr.Pages[0].Elements.OfType<PrintedText>().Single();
        PrintedText right = rtl.Pages[0].Elements.OfType<PrintedText>().Single();
        Assert.True(rtl.RightToLeft);
        Assert.Equal(rtl.PageWidth - left.X - left.Width, right.X, 3);
        Assert.Equal(TextAlign.Right, right.Align);
        Assert.True(right.BorderRight);
        Assert.False(right.BorderLeft);

        PrintedLine line = ltr.Pages[0].Elements.OfType<PrintedLine>().Single();
        PrintedLine mirrored = rtl.Pages[0].Elements.OfType<PrintedLine>().Single();
        Assert.Equal(rtl.PageWidth - line.X, mirrored.X, 3);
        Assert.Equal(-line.Width, mirrored.Width, 3);
    }

    [Fact]
    public void Right_to_left_culture_turns_it_on()
    {
        Assert.True(Render(Document(null), "ar-SA").RightToLeft);
        Assert.False(Render(Document(null)).RightToLeft);
        Assert.False(Render(Document(false), "he-IL").RightToLeft);
    }

    [Fact]
    public void Html_pages_get_rtl_direction()
    {
        Assert.Contains("dir=\"rtl\"", ReportDocumentExporter.ToHtml(Render(Document(true))), StringComparison.Ordinal);
        Assert.DoesNotContain("dir=\"rtl\"", ReportDocumentExporter.ToHtml(Render(Document(false))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("שלום", "םולש")]
    [InlineData("שלום 123", "123 םולש")]
    [InlineData("abc שלום def", "abc םולש def")]
    [InlineData("(שלום)", "(םולש)")]
    public void Visual_order_reverses_right_to_left_runs(string logical, string visual) =>
        Assert.Equal(visual, BidiText.Visual(logical));
}
