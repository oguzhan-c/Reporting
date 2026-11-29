// RichTextTests.cs: zengin metin: işaretleme ve RTF alt kümesi, biçimli parçalar, satır kaydırma, ifade.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class RichTextTests
{
    private sealed record Row(string Name, string Notes);

    private static List<PrintedText> Render(RichTextItem item, string notes = "")
    {
        PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(
            new ReportDocument { Detail = new ReportBand { Height = 10, Items = [item] } },
            ReportDataSet.From(new[] { new Row("Ayşe", notes) }));
        return printed.Pages[0].Elements.OfType<PrintedText>().ToList();
    }

    [Fact]
    public void Markup_makes_styled_parts_on_one_line()
    {
        List<PrintedText> parts = Render(new RichTextItem { Text = "Merhaba <b>{[name]}</b>, <color=#FF0000>bugün</color> <i><u>güzel</u></i>", Width = 150, Height = 6 });

        Assert.Equal(["Merhaba ", "Ayşe", ", ", "bugün", " ", "güzel"], parts.Select(p => p.Lines[0]));
        Assert.True(parts[1].Bold);
        Assert.Equal("#FF0000", parts[3].Color);
        Assert.True(parts[5].Italic && parts[5].Underline);
        Assert.All(parts, p => Assert.Equal(parts[0].Y, p.Y, 3));
        Assert.True(parts[1].X > parts[0].X && parts[2].X > parts[1].X);
    }

    [Fact]
    public void Long_text_wraps_and_the_item_grows()
    {
        List<PrintedText> parts = Render(new RichTextItem { Text = string.Join(' ', Enumerable.Repeat("kelime", 40)), Width = 40, Height = 5 });

        Assert.True(parts.Select(p => p.Y).Distinct().Count() > 3);
        double left = parts.Min(p => p.X);
        Assert.All(parts, p => Assert.True(p.X - left + p.Width <= TextLayout.Millimeters(40) + 1));
    }

    [Fact]
    public void Rtf_from_a_field_keeps_bold_size_color_and_paragraphs()
    {
        const string rtf = @"{\rtf1\ansi\ansicpg1252{\fonttbl{\f0 Arial;}}{\colortbl ;\red0\green128\blue0;}\f0\fs20 Normal \b kal\'fdn\b0\par\cf1\fs32 Ye\u351?il\cf0\par}";

        List<PrintedText> parts = Render(new RichTextItem { Text = "{[notes]}", Width = 150, Height = 6 }, rtf);

        Assert.Equal(["Normal ", "kalýn", "Yeşil"], parts.Select(p => p.Lines[0]));
        Assert.Equal(10, parts[0].FontSize);
        Assert.True(parts[1].Bold);
        Assert.Equal(16, parts[2].FontSize);
        Assert.Equal("#008000", parts[2].Color);
        Assert.True(parts[2].Y > parts[0].Y);
    }

    [Fact]
    public void Literal_rtf_is_not_a_template()
    {
        List<PrintedText> parts = Render(new RichTextItem { Text = @"{\rtf1 {\b Sabit} metin}", Width = 150, Height = 6 });

        Assert.Equal(["Sabit", " metin"], parts.Select(p => p.Lines[0]));
        IReadOnlyList<string> errors = ReportDocumentJson.Validate(new ReportDocument { Detail = new ReportBand { Items = [new RichTextItem { Text = @"{\rtf1 {\b x}}", Width = 20, Height = 5 }] } }, []);
        Assert.DoesNotContain(errors, e => e.Contains(".Text", StringComparison.Ordinal));
    }
}
