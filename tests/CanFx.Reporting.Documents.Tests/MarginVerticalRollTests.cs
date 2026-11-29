// MarginVerticalRollTests.cs: kenar boşluğu bantları, dikey bantlar (şerit, başlık tekrarı, toplam), rulo kağıt, ölçü birimi.
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed class MarginVerticalRollTests
{
    private sealed record Row(string Name, decimal Amount);

    private static Row[] Rows(int count) => [.. Enumerable.Range(1, count).Select(i => new Row($"S{i}", i))];

    private static PrintedDocument Render(ReportDocument document, Row[] rows) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }).Render(document, ReportDataSet.From(rows));

    private static IEnumerable<PrintedText> Texts(PrintedPage page) => page.Elements.OfType<PrintedText>();

    [Fact]
    public void Margin_bands_print_inside_the_margins_on_every_page()
    {
        var document = new ReportDocument
        {
            TopMargin = new ReportBand { Height = 8, Items = [new TextItem { Text = "Üst {PageNumber()}", Width = 40 }] },
            BottomMargin = new ReportBand { Height = 8, Items = [new TextItem { Text = "Alt", Width = 40 }] },
            Detail = new ReportBand { Height = 20, Items = [new TextItem { Text = "{[name]}", Width = 40 }] },
        };

        PrintedDocument printed = Render(document, Rows(30));

        Assert.True(printed.Pages.Count > 1);
        double margin = TextLayout.Millimeters(15);
        foreach (PrintedPage page in printed.Pages)
        {
            PrintedText top = Assert.Single(Texts(page), t => t.Lines[0].StartsWith("Üst", StringComparison.Ordinal));
            Assert.Equal($"Üst {page.Number}", top.Lines[0]);
            Assert.True(top.Y < margin);
            PrintedText bottom = Assert.Single(Texts(page), t => t.Lines[0] == "Alt");
            Assert.True(bottom.Y >= printed.PageHeight - margin - 0.01);
            Assert.All(Texts(page).Where(t => t.Lines[0].StartsWith('S')), t => Assert.True(t.Y >= margin - 0.01 && t.Y + t.Height <= printed.PageHeight - margin + 0.01));
        }
    }

    [Fact]
    public void Margin_bands_taller_than_the_margin_are_reported()
    {
        var document = new ReportDocument { TopMargin = new ReportBand { Height = 20 }, Detail = new ReportBand { Height = 5 } };

        Assert.Contains(ReportDocumentJson.Validate(document, ReportDataSet.From(Rows(1)).Fields), e => e.StartsWith("TopMargin", StringComparison.Ordinal));
    }

    [Fact]
    public void Vertical_bands_lay_rows_out_as_columns_and_wrap_with_the_header()
    {
        var document = new ReportDocument
        {
            VerticalBands = new ReportVerticalBands
            {
                HeaderWidth = 40,
                DetailWidth = 30,
                TotalWidth = 30,
                Header = new ReportBand { Height = 10, Items = [new TextItem { Text = "Ürün", Width = 38 }] },
                Detail = new ReportBand { Height = 10, Items = [new TextItem { Text = "{[name]}", Width = 28 }] },
                Total = new ReportBand { Height = 10, Items = [new TextItem { Text = "Toplam {Count()}", Width = 28 }] },
            },
        };

        PrintedDocument printed = Render(document, Rows(5));

        List<PrintedText> texts = [.. Texts(printed.Pages[0])];
        double left = TextLayout.Millimeters(15);
        List<PrintedText> headers = [.. texts.Where(t => t.Lines[0] == "Ürün")];
        Assert.Equal(2, headers.Count); // 40 + 4 × 30 = 160 mm sığar; 5. satır ikinci şeritte
        PrintedText s1 = texts.Single(t => t.Lines[0] == "S1"), s4 = texts.Single(t => t.Lines[0] == "S4"), s5 = texts.Single(t => t.Lines[0] == "S5");
        Assert.Equal(left + TextLayout.Millimeters(40), s1.X, 3);
        Assert.Equal(left + TextLayout.Millimeters(130), s4.X, 3);
        Assert.Equal(s1.X, s5.X, 3);
        Assert.True(s5.Y > s1.Y);
        PrintedText total = texts.Single(t => t.Lines[0] == "Toplam 5");
        Assert.Equal(s5.Y, total.Y, 3);
        Assert.Equal(left + TextLayout.Millimeters(70), total.X, 3);
    }

    [Fact]
    public void Vertical_bands_replace_the_detail_band()
    {
        var document = new ReportDocument { Detail = new ReportBand { Height = 5 }, VerticalBands = new ReportVerticalBands { Detail = new ReportBand { Height = 5 } } };

        Assert.Contains(ReportDocumentJson.Validate(document, ReportDataSet.From(Rows(1)).Fields), e => e.StartsWith("VerticalBands", StringComparison.Ordinal));
    }

    [Fact]
    public void Roll_paper_grows_to_the_content()
    {
        var document = new ReportDocument
        {
            Page = new ReportPage { Size = PaperSize.Custom, Width = 80, Height = 100, MarginLeft = 5, MarginRight = 5, MarginTop = 5, MarginBottom = 5, RollPaper = true },
            Detail = new ReportBand { Height = 10, Items = [new TextItem { Text = "{[name]}", Width = 40 }] },
            BottomMargin = new ReportBand { Height = 4, Items = [new TextItem { Text = "Teşekkürler", Width = 40 }] },
        };

        PrintedDocument printed = Render(document, Rows(25)); // 250 mm: 100 mm'lik sayfaya sığmazdı

        PrintedPage page = Assert.Single(printed.Pages);
        Assert.Equal(TextLayout.Millimeters(5 + 250 + 5), printed.PageHeight, 1);
        PrintedText thanks = Texts(page).Single(t => t.Lines[0] == "Teşekkürler");
        Assert.Equal(TextLayout.Millimeters(255), thanks.Y, 1);
    }

    [Fact]
    public void Units_convert_to_and_from_millimeters()
    {
        Assert.Equal(25.4, ReportUnits.ToMillimeters(1, ReportUnit.Inch), 6);
        Assert.Equal(100, ReportUnits.FromMillimeters(25.4, ReportUnit.HundredthsOfAnInch), 6);
        Assert.Equal(96, ReportUnits.FromMillimeters(25.4, ReportUnit.Pixel), 6);
        Assert.Equal(ReportUnit.Inch, ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(new ReportDocument { Unit = ReportUnit.Inch })).Unit);
    }
}
