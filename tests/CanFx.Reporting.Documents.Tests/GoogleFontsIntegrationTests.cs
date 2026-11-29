// GoogleFontsIntegrationTests.cs: gerçek Google Fonts'a karşı (CAN_GOOGLE_FONTS=1): katalog, statik TTF indirme, PDF'e gömme.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class GoogleFontsIntegrationTests
{
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("CAN_GOOGLE_FONTS") == "1";

    private sealed record Row(string Name);

    [Fact]
    public async Task Downloads_a_family_from_google_and_embeds_it()
    {
        Assert.SkipWhen(!Enabled, "CAN_GOOGLE_FONTS verilmedi.");
        string cache = Path.Combine(Path.GetTempPath(), "canfx-google-live-" + Guid.NewGuid().ToString("N"));
        try
        {
            var fonts = new ReportFontCollection();
            using var library = new GoogleFontLibrary(fonts, new GoogleFontsOptions { CacheDirectory = cache });

            IReadOnlyList<ReportFontFamilyInfo> catalog = await library.CatalogAsync(TestContext.Current.CancellationToken);
            Assert.True(catalog.Count > 1000, catalog.Count.ToString(CultureInfo.InvariantCulture));
            Assert.Contains(catalog, f => f.Family == "Noto Sans" && f.Subsets.Contains("cyrillic"));

            Assert.True(await library.InstallAsync("Noto Sans", TestContext.Current.CancellationToken));
            Assert.True(fonts.Face("Noto Sans", bold: true, italic: false)!.IsBold);
            Assert.False(fonts.Face("Noto Sans", bold: false, italic: false)!.IsBold);
            Assert.True(File.Exists(Path.Combine(cache, "noto-sans-LICENSE.txt")));

            var document = new ReportDocument
            {
                Font = "Noto Sans",
                Detail = new ReportBand { Height = 8, Items = [new TextItem { Text = "{[name]}", Width = 80 }] },
            };
            PrintedDocument printed = new ReportDocumentEngine(new ReportEngineOptions { Culture = CultureInfo.GetCultureInfo("tr-TR") }, fonts)
                .Render(document, ReportDataSet.From(new[] { new Row("Привет, dünya") }));
            string pdf = Encoding.Latin1.GetString(ReportDocumentExporter.ToPdf(printed, fonts: fonts));
            Assert.Contains("/FontFile2", pdf, StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(cache))
                Directory.Delete(cache, recursive: true);
        }
    }
}
