// ShapeAndDecorationTests.cs: şekil öğesi, kesik çizgi / kenarlık, altı / üstü çizili yazı ve karakter tarağı.
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class ShapeAndDecorationTests
{
    private sealed record Row(string Tax);

    private static PrintedDocument Render(params ReportItem[] items) =>
        new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") })
            .Render(new ReportDocument { Detail = new ReportBand { Height = 40, Items = [.. items] } }, ReportDataSet.From(new[] { new Row("1234 5") }));

    private static IEnumerable<PrintedElement> Elements(PrintedDocument printed) => printed.Pages.SelectMany(p => p.Elements);

    [Fact]
    public void Shapes_are_closed_paths_inside_their_box()
    {
        PrintedDocument printed = Render(
            new ShapeItem { Kind = ShapeKind.Ellipse, Width = 20, Height = 10 },
            new ShapeItem { Kind = ShapeKind.Star, Sides = 5, X = 25, Width = 10, Height = 10, Fill = "#FFCC00" },
            new ShapeItem { Kind = ShapeKind.Arrow, Angle = 90, X = 40, Width = 10, Height = 20 },
            new ShapeItem { Kind = ShapeKind.RoundedRectangle, Radius = 2, X = 60, Width = 20, Height = 10 });

        PrintedPath[] paths = Elements(printed).OfType<PrintedPath>().ToArray();
        Assert.Equal(4, paths.Length);
        Assert.All(paths, p => Assert.True(p.Closed));
        Assert.Equal(64, paths[0].Points.Count);
        Assert.Equal(10, paths[1].Points.Count);
        Assert.Equal("#FFCC00", paths[1].Fill);
        Assert.All(paths, p => Assert.All(p.Points, pt =>
        {
            Assert.InRange(pt.X, -0.01, p.Width + 0.01);
            Assert.InRange(pt.Y, -0.01, p.Height + 0.01);
        }));
        // 90° döndürülmüş ok yukarıyı gösterir: en üst nokta ortada.
        PrintedPoint top = paths[2].Points.MinBy(pt => pt.Y);
        Assert.Equal(paths[2].Width / 2, top.X, 3);
    }

    [Fact]
    public void Dashes_and_decorations_reach_every_export()
    {
        PrintedDocument printed = Render(
            new LineItem { Width = 50, Height = 0, Dash = LineDash.Dash },
            new RectangleItem { Y = 2, Width = 20, Height = 5, Dash = LineDash.Dot },
            new TextItem { Y = 10, Width = 60, Text = "Altı çizili", Underline = true, Strikeout = true, BorderWidth = 1, BorderDash = LineDash.DashDot });

        Assert.Equal(LineDash.Dash, Elements(printed).OfType<PrintedLine>().Single().Dash);
        PrintedText text = Elements(printed).OfType<PrintedText>().Single();
        Assert.True(text.Underline && text.Strikeout);

        Assert.StartsWith("%PDF-", Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(printed)), StringComparison.Ordinal); // içerik akışları sıkıştırılmış

        string html = ReportDocumentExporter.ToHtml(printed);
        Assert.Contains("dashed", html, StringComparison.Ordinal);
        Assert.Contains("dotted", html, StringComparison.Ordinal);
        Assert.Contains("text-decoration:underline line-through", html, StringComparison.Ordinal);

        using var zip = new ZipArchive(new MemoryStream(ReportDocumentExporter.Export(printed, ReportDocumentFormat.Docx)));
        using var reader = new StreamReader(zip.GetEntry("word/document.xml")!.Open());
        string docx = reader.ReadToEnd();
        Assert.Contains("<w:u w:val=\"single\"/>", docx, StringComparison.Ordinal);
        Assert.Contains("<w:strike/>", docx, StringComparison.Ordinal);
        Assert.Contains("prstDash val=\"dash\"", docx, StringComparison.Ordinal);
    }

    [Fact]
    public void Character_comb_puts_each_character_in_a_cell()
    {
        PrintedDocument printed = Render(new CharacterCombItem { Text = "{[tax]}", CellWidth = 5, CellHeight = 6, Width = 15, Height = 12 });

        Assert.Equal(6, Elements(printed).OfType<PrintedRectangle>().Count()); // 3 sütun × 2 satır
        Assert.Equal(["1", "2", "3", "4", "5"], Elements(printed).OfType<PrintedText>().Select(t => t.Lines[0])); // boşluk kutusu boş
        PrintedText second = Elements(printed).OfType<PrintedText>().ElementAt(1);
        Assert.Equal(TextAlign.Center, second.Align);
    }

    [Fact]
    public void Validate_checks_shape_and_comb()
    {
        var document = new ReportDocument
        {
            Detail = new ReportBand { Items = [new ShapeItem { Kind = ShapeKind.Polygon, Sides = 2 }, new CharacterCombItem { Text = "{[yok]}", CellWidth = 0 }] },
        };

        IReadOnlyList<string> errors = ReportDocumentJson.Validate(document, ReportDataSet.From(new[] { new Row("x") }).Fields);

        Assert.Contains(errors, e => e.Contains("Sides", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains("kutu ölçüleri", StringComparison.Ordinal));
        Assert.Contains(errors, e => e.Contains(".Text", StringComparison.Ordinal));
    }

    [Fact]
    public void Shape_round_trips_through_json()
    {
        var document = new ReportDocument { Detail = new ReportBand { Items = [new ShapeItem { Kind = ShapeKind.Star, Sides = 6 }, new CharacterCombItem { Text = "x" }] } };

        ReportDocument copy = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));

        Assert.Equal(ShapeKind.Star, Assert.IsType<ShapeItem>(copy.Detail!.Items[0]).Kind);
        Assert.IsType<CharacterCombItem>(copy.Detail.Items[1]);
    }
}
