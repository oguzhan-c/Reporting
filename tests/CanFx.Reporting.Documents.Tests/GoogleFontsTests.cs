// GoogleFontsTests.cs: Google Fonts kataloğu ve indirme (sahte HTTP): kesim seçimi, CSS → TTF, lisans, önbellekten yükleme, güvenlik.
using System.Net;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

public sealed class GoogleFontsTests : IDisposable
{
    private readonly string _cache = Path.Combine(Path.GetTempPath(), "canfx-google-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_cache))
            Directory.Delete(_cache, recursive: true);
    }

    private const string Metadata = """
        )]}'
        {"axisRegistry":[],"familyMetadataList":[
          {"family":"Test Sans","category":"Sans Serif","subsets":["menu","latin","latin-ext"],"popularity":3,"fonts":{"400":{},"700":{},"400i":{},"900":{}}},
          {"family":"Kötü Font","category":"Display","subsets":["latin"],"popularity":9,"fonts":{"400":{}}},
          {"family":"İnce","category":"Serif","subsets":["latin"],"popularity":5,"fonts":{"300":{},"500":{}}}
        ]}
        """;

    /// <summary>Google'ın adreslerini taklit eder; istekleri kaydeder.</summary>
    private sealed class FakeGoogle : HttpMessageHandler
    {
        public List<Uri> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Uri uri = request.RequestUri!;
            Requests.Add(uri);
            string url = uri.ToString();
            HttpResponseMessage Ok(byte[] body) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(body), RequestMessage = request };

            if (url == "https://fonts.google.com/metadata/fonts")
                return Task.FromResult(Ok(Encoding.UTF8.GetBytes(Metadata)));
            if (uri.Host == "fonts.googleapis.com")
            {
                string query = Uri.UnescapeDataString(uri.Query);
                string file = query.Contains("Kötü", StringComparison.Ordinal) ? "https://evil.example/x.ttf" : "https://fonts.gstatic.com/s/test/" + query[(query.IndexOf('@') + 1)..].Replace(',', '-') + ".ttf";
                return Task.FromResult(Ok(Encoding.UTF8.GetBytes($"@font-face {{ font-family: 'X'; src: url({file}) format('truetype'); }}")));
            }

            if (uri.Host == "fonts.gstatic.com")
            {
                bool bold = url.Contains("-700", StringComparison.Ordinal) || url.Contains("-900", StringComparison.Ordinal);
                return Task.FromResult(Ok(TestFont.Build(bold ? "TestSans-Bold" : "TestSans-Regular", bold)));
            }

            if (url == "https://raw.githubusercontent.com/google/fonts/main/ofl/testsans/OFL.txt")
                return Task.FromResult(Ok(Encoding.UTF8.GetBytes("SIL Open Font License")));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request });
        }
    }

    private GoogleFontLibrary Library(FakeGoogle handler, ReportFontCollection? fonts = null) =>
        new(fonts ?? new ReportFontCollection(), new GoogleFontsOptions { CacheDirectory = _cache, Handler = handler });

    [Fact]
    public async Task Catalog_lists_every_family_with_variants()
    {
        using GoogleFontLibrary library = Library(new FakeGoogle());

        IReadOnlyList<ReportFontFamilyInfo> catalog = await library.CatalogAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["Test Sans", "Kötü Font", "İnce"], catalog.Select(f => f.Family));
        ReportFontFamilyInfo test = catalog[0];
        Assert.Equal("Sans Serif", test.Category);
        Assert.Equal(["400", "700", "400i", "900"], test.Variants);
        Assert.Contains("latin-ext", test.Subsets);
        Assert.False(test.Installed);
    }

    [Fact]
    public void Picks_regular_bold_and_italics()
    {
        Assert.Equal(("400", "700", "400i", (string?)null), GoogleFontLibrary.Pick(["400", "700", "400i", "900"]));
        Assert.Equal(("300", (string?)null, (string?)null, (string?)null), GoogleFontLibrary.Pick(["300", "500"])); // 600 altı kalın sayılmaz
        Assert.Equal(("400i", "700i", (string?)null, (string?)null), GoogleFontLibrary.Pick(["400i", "700i"]));
        Assert.Equal("test-sans", GoogleFontLibrary.Slug("Test Sans"));
    }

    [Fact]
    public async Task Install_downloads_static_ttfs_and_license_then_reloads_from_cache()
    {
        var handler = new FakeGoogle();
        var fonts = new ReportFontCollection();
        using (GoogleFontLibrary library = Library(handler, fonts))
        {
            Assert.True(await library.InstallAsync("test sans", TestContext.Current.CancellationToken));
            Assert.True(await library.InstallAsync("Test Sans", TestContext.Current.CancellationToken)); // ikinci kez inmez
        }

        Assert.True(fonts.Contains("Test Sans"));
        Assert.Equal("TestSans-Bold", fonts.Face("Test Sans", bold: true, italic: false)!.PostScriptName);
        Assert.Equal(3, handler.Requests.Count(r => r.Host == "fonts.gstatic.com")); // 400, 700, 400i (900 değil)
        Assert.True(File.Exists(Path.Combine(_cache, "test-sans-400.ttf")));
        Assert.Equal("SIL Open Font License", File.ReadAllText(Path.Combine(_cache, "test-sans-LICENSE.txt")));

        // Yeniden başlama: indirmeden önbellekten.
        var restarted = new FakeGoogle();
        var again = new ReportFontCollection();
        using GoogleFontLibrary reloaded = Library(restarted, again);
        Assert.Equal(["Test Sans"], reloaded.Installed);
        Assert.True(again.Contains("Test Sans"));
        Assert.Empty(restarted.Requests);
    }

    [Fact]
    public async Task Unknown_families_and_foreign_addresses_are_refused()
    {
        var handler = new FakeGoogle();
        using GoogleFontLibrary library = Library(handler);

        Assert.False(await library.InstallAsync("Yok Böyle Font", TestContext.Current.CancellationToken));
        Assert.False(await library.InstallAsync("Kötü Font", TestContext.Current.CancellationToken)); // CSS gstatic dışını gösteriyor
        Assert.DoesNotContain(handler.Requests, r => r.Host == "evil.example");
    }

    [Fact]
    public async Task Rendering_downloads_the_fonts_a_report_uses()
    {
        var fonts = new ReportFontCollection();
        using GoogleFontLibrary library = Library(new FakeGoogle(), fonts);
        var document = new ReportDocument
        {
            Font = "Times Benzeri", // katalogda yok: atlanır
            Styles = new(StringComparer.OrdinalIgnoreCase) { ["Başlık"] = new ReportStyle { FontFamily = "Test Sans" } },
            Detail = new ReportBand { Height = 5 },
        };

        await library.EnsureAsync([document], TestContext.Current.CancellationToken);

        Assert.True(fonts.Contains("Test Sans"));
        Assert.False(fonts.Contains("Times Benzeri"));
    }

    [Fact]
    public void Api_catalog_maps_variants_and_files()
    {
        byte[] json = Encoding.UTF8.GetBytes("""
            {"items":[{"family":"Api Sans","category":"sans-serif","variants":["regular","italic","700","700italic"],"subsets":["latin"],
              "files":{"regular":"http://fonts.gstatic.com/a.ttf","700italic":"http://fonts.gstatic.com/b.ttf"}}]}
            """);

        GoogleFontLibrary.Entry entry = Assert.Single(GoogleFontLibrary.ParseApi(json));
        Assert.Equal("Sans Serif", entry.Category);
        Assert.Equal(["400", "400i", "700", "700i"], entry.Variants);
        Assert.Equal("http://fonts.gstatic.com/b.ttf", entry.Files["700i"]);
    }
}
