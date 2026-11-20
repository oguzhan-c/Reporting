// BandBreakTests.cs: Sayfaya sığmayan bantların bölünmesi (KeepTogether kapalı ya da sayfadan uzun bant).
using System.Globalization;

namespace CanFx.Reporting.Documents.Tests;

public sealed record Note(string Name, string Body);

public sealed class BandBreakTests
{
    // 100 × 100 mm kağıt, 10 mm kenar: gövde 80 mm ≈ 226,8 pt; 9 pt yazıda satır 10,8 pt (bir sayfaya ~20 satır).
    private static readonly ReportPage SmallPage = new() { Size = PaperSize.Custom, Width = 100, Height = 100, MarginLeft = 10, MarginTop = 10, MarginRight = 10, MarginBottom = 10 };

    private static readonly double BodyBottom = TextLayout.Millimeters(90);

    private static string Lines(string prefix, int count) => string.Join("\n", Enumerable.Range(1, count).Select(i => $"{prefix}{i}"));

    private static ReportDocumentEngine Engine() => new(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") });

    private static ReportDocument Notes(bool keepTogether, string? background = null) => new()
    {
        Page = SmallPage,
        Detail = new ReportBand
        {
            Height = 6,
            KeepTogether = keepTogether,
            Background = background,
            Items = [new TextItem { Width = 80, Height = 6, Text = "{[body]}" }],
        },
    };

    private static List<string> AllLines(PrintedDocument document) =>
        document.Pages.SelectMany(p => p.Elements.OfType<PrintedText>()).SelectMany(t => t.Lines).ToList();

    private static List<string> PageLines(PrintedPage page) => page.Elements.OfType<PrintedText>().SelectMany(t => t.Lines).ToList();

    [Fact]
    public void Breakable_band_continues_on_next_pages_line_by_line()
    {
        PrintedDocument printed = Engine().Render(Notes(keepTogether: false), ReportDataSet.From([new Note("a", Lines("s", 60))]));

        Assert.True(printed.Pages.Count >= 3);
        Assert.Equal(Enumerable.Range(1, 60).Select(i => $"s{i}"), AllLines(printed)); // her satır bir kez, sırayla
        Assert.All(printed.Pages.SelectMany(p => p.Elements), e => Assert.True(e.Y + e.Height <= BodyBottom + 0.01, $"taşma: {e}"));
    }

    [Fact]
    public void Kept_together_band_moves_to_next_page_but_breakable_one_starts_on_this_page()
    {
        Note[] rows = [new("a", Lines("a", 15)), new("b", Lines("b", 10))];

        PrintedDocument kept = Engine().Render(Notes(keepTogether: true), ReportDataSet.From(rows));
        Assert.Equal(2, kept.Pages.Count);
        Assert.DoesNotContain(PageLines(kept.Pages[0]), l => l.StartsWith('b'));
        Assert.Equal(10, PageLines(kept.Pages[1]).Count);

        PrintedDocument broken = Engine().Render(Notes(keepTogether: false), ReportDataSet.From(rows));
        Assert.Equal(2, broken.Pages.Count);
        Assert.Contains("b1", PageLines(broken.Pages[0]));
        Assert.Equal(Enumerable.Range(1, 15).Select(i => $"a{i}").Concat(Enumerable.Range(1, 10).Select(i => $"b{i}")), AllLines(broken));
    }

    [Fact]
    public void Band_taller_than_a_page_is_split_even_when_kept_together()
    {
        PrintedDocument printed = Engine().Render(Notes(keepTogether: true), ReportDataSet.From([new Note("a", Lines("s", 50))]));

        Assert.Equal(Enumerable.Range(1, 50).Select(i => $"s{i}"), AllLines(printed));
        Assert.All(printed.Pages.SelectMany(p => p.Elements), e => Assert.True(e.Y + e.Height <= BodyBottom + 0.01, $"taşma: {e}"));
    }

    [Fact]
    public void Background_is_cut_with_the_band()
    {
        PrintedDocument printed = Engine().Render(Notes(keepTogether: false, background: "#EEEEEE"), ReportDataSet.From([new Note("a", Lines("s", 30))]));

        Assert.Equal(2, printed.Pages.Count);
        Assert.All(printed.Pages, p => Assert.Contains(p.Elements, e => e is PrintedRectangle { Fill: "#EEEEEE" }));
    }

    [Fact]
    public void Split_row_counts_once_in_page_totals()
    {
        ReportDocument document = Notes(keepTogether: false);
        document.PageFooter = new ReportBand { Height = 6, Items = [new TextItem { Width = 80, Height = 6, Text = "n={Count()}" }] };
        Note[] rows = [new("a", Lines("a", 12)), new("b", Lines("b", 12)), new("c", Lines("c", 12))];

        PrintedDocument printed = Engine().Render(document, ReportDataSet.From(rows));

        int total = printed.Pages.Sum(p => int.Parse(PageLines(p).Single(l => l.StartsWith("n=", StringComparison.Ordinal))[2..], CultureInfo.InvariantCulture));
        Assert.Equal(3, total);
    }

    [Fact]
    public void Splitter_moves_the_cut_above_unbreakable_items()
    {
        // Çizgi 100-102 pt arası, kesim 101'de: çizgi bölünemez, kesim 100'e çekilir.
        PrintedElement[] elements = [new PrintedText(0, 0, 50, 90, ["x"]) { LineHeight = 10 }, new PrintedLine(0, 100, 50, 2)];
        BandSplitter.Split split = BandSplitter.At(elements, 110, 101);

        Assert.Equal(100, split.FirstHeight, 3);
        Assert.Single(split.First);
        PrintedLine moved = Assert.IsType<PrintedLine>(Assert.Single(split.Rest));
        Assert.Equal(0, moved.Y, 3);
        Assert.False(split.Forced);
    }
}
