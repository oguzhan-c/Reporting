// Fonts/GoogleFonts.cs: Google Fonts kataloğu ve isteğe bağlı indirme: seçilen aile arka planda iner, raporlara eklenir.
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace CanFx.Reporting.Documents;

/// <summary>Katalogdaki yazı tipi ailesi.</summary>
/// <param name="Family">Aile adı (raporda <c>font</c> / <c>fontFamily</c> olarak yazılır).</param>
/// <param name="Category">Tür: <c>Sans Serif</c>, <c>Serif</c>, <c>Display</c>, <c>Handwriting</c>, <c>Monospace</c>.</param>
public sealed record ReportFontFamilyInfo(string Family, string Category)
{
    /// <summary>Kesimler: kalınlık, eğikse <c>i</c> ekiyle (<c>400</c>, <c>700</c>, <c>400i</c> …).</summary>
    public IReadOnlyList<string> Variants { get; init; } = [];

    /// <summary>Desteklenen alfabeler (<c>latin</c>, <c>latin-ext</c>, <c>cyrillic</c>, <c>arabic</c> …).</summary>
    public IReadOnlyList<string> Subsets { get; init; } = [];

    /// <summary>Popülerlik sırası (1 en popüler).</summary>
    public int Popularity { get; init; }

    /// <summary>İndirilmiş, raporlarda kullanılabilir.</summary>
    public bool Installed { get; init; }
}

/// <summary>
/// Raporların seçebileceği yazı tipleri kataloğu ve indirme (<see cref="GoogleFontLibrary"/>). Seçilen aile arka planda
/// iner, önbellek klasörüne yazılır ve <see cref="ReportFontCollection"/>'a eklenir; uygulama yeniden başlayınca önbellekten
/// okunur. Rapor kaydedilince ya da basılırken kullandığı aileler kendiliğinden indirilir.
/// </summary>
public interface IReportFontLibrary
{
    /// <summary>Bütün katalog (önbellekte tutulur).</summary>
    Task<IReadOnlyList<ReportFontFamilyInfo>> CatalogAsync(CancellationToken cancellationToken = default);

    /// <summary>İndirilmiş aileler.</summary>
    IReadOnlyList<string> Installed { get; }

    /// <summary>Aileyi indirir (zaten varsa hemen döner). Katalogda yoksa ya da indirilemezse <see langword="false"/>.</summary>
    Task<bool> InstallAsync(string family, CancellationToken cancellationToken = default);

    /// <summary>Aileyi arka planda indirir (beklemez).</summary>
    void InstallInBackground(string family);

    /// <summary>Raporların kullandığı aileleri indirir; süre dolarsa (<see cref="GoogleFontsOptions.RenderTimeout"/>) beklemeyi bırakır, indirme sürer.</summary>
    Task EnsureAsync(IEnumerable<ReportDocument> documents, CancellationToken cancellationToken = default);

    /// <summary>Raporun kullandığı aileleri arka planda indirir (rapor kaydedilince).</summary>
    void EnsureInBackground(ReportDocument document);
}

/// <summary>Google Fonts seçenekleri.</summary>
public sealed class GoogleFontsOptions
{
    /// <summary>İndirilen yazı tiplerinin klasörü (varsayılan: kullanıcının yerel uygulama verisi altında <c>CanFx/google-fonts</c>).</summary>
    public string CacheDirectory { get; set; } = DefaultCacheDirectory();

    /// <summary>
    /// Google Fonts Developer API anahtarı (isteğe bağlı; user-secrets / ortam değişkeni). Verilirse katalog ve dosya
    /// adresleri resmi API'den alınır; verilmezse herkese açık katalog ve CSS adresleri kullanılır.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>Katalog bu süre önbellekte tutulur (varsayılan 24 saat).</summary>
    public TimeSpan CatalogLifetime { get; set; } = TimeSpan.FromHours(24);

    /// <summary>Basarken eksik yazı tipini en çok bu kadar bekler (varsayılan 20 sn); sonra Helvetica ile basar, indirme sürer.</summary>
    public TimeSpan RenderTimeout { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Basarken raporun kullandığı eksik aileler indirilir (varsayılan: evet).</summary>
    public bool DownloadOnRender { get; set; } = true;

    /// <summary>Tek dosyanın en büyük boyutu (varsayılan 32 MB).</summary>
    public long MaxFileBytes { get; set; } = 32 * 1024 * 1024;

    /// <summary>HTTP işleyicisi (vekil sunucu, test); boşsa varsayılan.</summary>
    public HttpMessageHandler? Handler { get; set; }

    private static string DefaultCacheDirectory()
    {
        string root = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        return Path.Combine(string.IsNullOrEmpty(root) ? Path.GetTempPath() : root, "CanFx", "google-fonts");
    }
}

/// <summary>
/// <see cref="IReportFontLibrary"/>'nin Google Fonts uygulaması (dış paket yok). Yalnızca Google'ın adreslerine gidilir
/// (fonts.google.com, fonts.googleapis.com, fonts.gstatic.com, www.googleapis.com; lisans dosyası için
/// raw.githubusercontent.com/google/fonts); aile katalogda olmalı, dosya TrueType olmalı ve boyut sınırını aşmamalı.
/// Kesimler statik TTF olarak iner: düz (400), kalın (700), eğik ve kalın eğik (varsa; yoksa en yakın kalınlık).
/// </summary>
public sealed partial class GoogleFontLibrary : IReportFontLibrary, IDisposable
{
    private const string ManifestFile = "fonts.json";
    private static readonly TimeSpan RetryAfter = TimeSpan.FromMinutes(10);
    private static readonly HashSet<string> Hosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "fonts.google.com", "fonts.googleapis.com", "fonts.gstatic.com", "www.googleapis.com", "raw.githubusercontent.com",
    };

    private static readonly Action<ILogger, string, Exception?> Downloaded = LoggerMessage.Define<string>(
        LogLevel.Information, new EventId(2111, "FontDownloaded"), "Yazı tipi indirildi: {Family}");

    private static readonly Action<ILogger, string, Exception?> DownloadFailed = LoggerMessage.Define<string>(
        LogLevel.Warning, new EventId(2112, "FontDownloadFailed"), "Yazı tipi indirilemedi: {Family}");

    private static readonly Action<ILogger, Exception?> CatalogFailed = LoggerMessage.Define(
        LogLevel.Warning, new EventId(2113, "FontCatalogFailed"), "Google Fonts kataloğu alınamadı");

    private readonly ReportFontCollection _fonts;
    private readonly GoogleFontsOptions _options;
    private readonly ILogger? _logger;
    private readonly TimeProvider _clock;
    private readonly HttpClient _http;
    private readonly ConcurrentDictionary<string, (Lazy<Task<bool>> Task, DateTimeOffset Started)> _installs = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _installed = new(StringComparer.OrdinalIgnoreCase);
    private readonly SemaphoreSlim _catalogLock = new(1, 1);
    private readonly Lock _manifestLock = new();
    private IReadOnlyList<Entry>? _catalog;
    private DateTimeOffset _catalogLoaded;
    private DateTimeOffset _catalogFailed = DateTimeOffset.MinValue;
    private int _cacheLoaded;

    public GoogleFontLibrary(ReportFontCollection fonts, GoogleFontsOptions? options = null, ILogger<GoogleFontLibrary>? logger = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        _fonts = fonts;
        _options = options ?? new GoogleFontsOptions();
        _logger = logger;
        _clock = timeProvider ?? TimeProvider.System;
        _http = _options.Handler is { } handler ? new HttpClient(handler, disposeHandler: false) : new HttpClient();
        _http.Timeout = TimeSpan.FromSeconds(60);
        // Tarayıcı olmayan istemciye Google CSS'i TrueType adresleriyle döner (woff2 değil).
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("CanFx.Reporting/1.0");
    }

    public IReadOnlyList<string> Installed
    {
        get
        {
            LoadCache();
            return [.. _installed.Keys.Order(StringComparer.OrdinalIgnoreCase)];
        }
    }

    public async Task<IReadOnlyList<ReportFontFamilyInfo>> CatalogAsync(CancellationToken cancellationToken = default)
    {
        LoadCache();
        IReadOnlyList<Entry> catalog = await LoadCatalogAsync(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(ReportText.Get("Google Fonts kataloğu alınamadı."));
        return [.. catalog.Select(e => new ReportFontFamilyInfo(e.Family, e.Category)
        {
            Variants = e.Variants, Subsets = e.Subsets, Popularity = e.Popularity, Installed = _fonts.Contains(e.Family),
        })];
    }

    public async Task<bool> InstallAsync(string family, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(family);
        LoadCache();
        family = family.Trim();
        if (_fonts.Contains(family))
            return true;

        DateTimeOffset now = _clock.GetUtcNow();
        (Lazy<Task<bool>> install, _) = _installs.AddOrUpdate(
            family,
            f => (new Lazy<Task<bool>>(() => DownloadAsync(f)), now),
            // Başarısız indirme bir süre sonra yeniden denenir.
            (f, existing) => existing.Task.IsValueCreated && existing.Task.Value.IsCompleted && !existing.Task.Value.Result && now - existing.Started > RetryAfter
                ? (new Lazy<Task<bool>>(() => DownloadAsync(f)), now)
                : existing);
        return await install.Value.WaitAsync(cancellationToken).ConfigureAwait(false);
    }

    public void InstallInBackground(string family)
    {
        if (!string.IsNullOrWhiteSpace(family))
            _ = Background(InstallAsync(family));
    }

    public async Task EnsureAsync(IEnumerable<ReportDocument> documents, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(documents);
        if (!_options.DownloadOnRender)
            return;
        LoadCache();
        List<string> missing = [.. documents.SelectMany(ReportFontReferences.Families).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !_fonts.Contains(f))];
        if (missing.Count == 0)
            return;

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_options.RenderTimeout);
        try
        {
            await Task.WhenAll(missing.Select(f => InstallAsync(f, timeout.Token))).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // Süre doldu: rapor Helvetica ile basılır, indirme arkada sürer.
        }
    }

    public void EnsureInBackground(ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        LoadCache();
        foreach (string family in ReportFontReferences.Families(document).Distinct(StringComparer.OrdinalIgnoreCase).Where(f => !_fonts.Contains(f)))
            InstallInBackground(family);
    }

    public void Dispose()
    {
        _http.Dispose();
        _catalogLock.Dispose();
    }

    private static async Task Background(Task<bool> task)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception)
        {
            // Arka plan indirmesi: hata günlüğe yazıldı (DownloadAsync), çağırana taşınmaz.
        }
    }

    // ------------------------------------------------------------------ önbellek

    internal sealed record ManifestEntry(string Family, string Regular, string? Bold, string? Italic, string? BoldItalic);

    /// <summary>Daha önce inenler (manifest) bir kez yüklenir.</summary>
    private void LoadCache()
    {
        if (Interlocked.Exchange(ref _cacheLoaded, 1) == 1)
            return;
        string manifest = Path.Combine(_options.CacheDirectory, ManifestFile);
        if (!File.Exists(manifest))
            return;
        try
        {
            foreach (ManifestEntry entry in JsonSerializer.Deserialize<List<ManifestEntry>>(File.ReadAllText(manifest)) ?? [])
            {
                byte[]? Read(string? file) => file is null ? null : File.ReadAllBytes(Path.Combine(_options.CacheDirectory, Path.GetFileName(file)));
                _fonts.Add(entry.Family, Read(entry.Regular)!, Read(entry.Bold), Read(entry.Italic), Read(entry.BoldItalic));
                _installed[entry.Family] = 0;
            }
        }
        catch (Exception e) when (e is IOException or JsonException or ReportDefinitionException or UnauthorizedAccessException)
        {
            if (_logger is not null)
                DownloadFailed(_logger, manifest, e);
        }
    }

    private void SaveManifest(ManifestEntry added)
    {
        lock (_manifestLock)
        {
            string path = Path.Combine(_options.CacheDirectory, ManifestFile);
            List<ManifestEntry> entries = File.Exists(path) ? JsonSerializer.Deserialize<List<ManifestEntry>>(File.ReadAllText(path)) ?? [] : [];
            entries.RemoveAll(e => string.Equals(e.Family, added.Family, StringComparison.OrdinalIgnoreCase));
            entries.Add(added);
            WriteAtomic(path, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(entries.OrderBy(e => e.Family, StringComparer.OrdinalIgnoreCase))));
        }
    }

    private static void WriteAtomic(string path, byte[] content)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        File.WriteAllBytes(temp, content);
        File.Move(temp, path, overwrite: true);
    }

    // ------------------------------------------------------------------ indirme

    private async Task<bool> DownloadAsync(string family)
    {
        // Çağıranın iptali indirmeyi durdurmaz (arka planda sürer); HttpClient zaman aşımı sınırlar.
        try
        {
            IReadOnlyList<Entry>? catalog = await LoadCatalogAsync(CancellationToken.None).ConfigureAwait(false);
            if (catalog?.FirstOrDefault(e => string.Equals(e.Family, family, StringComparison.OrdinalIgnoreCase)) is not { } entry)
                return false;

            (string Regular, string? Bold, string? Italic, string? BoldItalic) picks = Pick(entry.Variants);
            Directory.CreateDirectory(_options.CacheDirectory);
            string slug = Slug(entry.Family);

            async Task<(byte[] Data, string File)?> Get(string? variant)
            {
                if (variant is null)
                    return null;
                byte[] data = await DownloadVariantAsync(entry, variant).ConfigureAwait(false);
                _ = new TrueTypeFont(data); // bozuksa ReportDefinitionException
                string file = $"{slug}-{variant}.ttf";
                WriteAtomic(Path.Combine(_options.CacheDirectory, file), data);
                return (data, file);
            }

            (byte[] Data, string File) regular = (await Get(picks.Regular).ConfigureAwait(false))!.Value;
            (byte[] Data, string File)? bold = await Get(picks.Bold).ConfigureAwait(false);
            (byte[] Data, string File)? italic = await Get(picks.Italic).ConfigureAwait(false);
            (byte[] Data, string File)? boldItalic = await Get(picks.BoldItalic).ConfigureAwait(false);
            await SaveLicenseAsync(entry.Family, slug).ConfigureAwait(false);

            _fonts.Add(entry.Family, regular.Data, bold?.Data, italic?.Data, boldItalic?.Data);
            _installed[entry.Family] = 0;
            SaveManifest(new ManifestEntry(entry.Family, regular.File, bold?.File, italic?.File, boldItalic?.File));
            if (_logger is not null)
                Downloaded(_logger, entry.Family, null);
            return true;
        }
        catch (Exception e)
        {
            // İndirilemeyen yazı tipi raporu bozmaz: Helvetica ile basılır, bir süre sonra yeniden denenir.
            if (_logger is not null)
                DownloadFailed(_logger, family, e);
            return false;
        }
    }

    /// <summary>Düz (400'e en yakın), kalın (700'e en yakın, en az 600), eğik ve kalın eğik (aynı kalınlıkta varsa).</summary>
    internal static (string Regular, string? Bold, string? Italic, string? BoldItalic) Pick(IReadOnlyList<string> variants)
    {
        static int Weight(string v) => int.Parse(v.TrimEnd('i'), CultureInfo.InvariantCulture);
        List<string> upright = [.. variants.Where(v => !v.EndsWith('i'))];
        HashSet<string> all = new(variants, StringComparer.Ordinal);
        List<string> pool = upright.Count > 0 ? upright : [.. variants];
        string regular = pool.OrderBy(v => Math.Abs(Weight(v) - 400)).ThenBy(Weight).First();
        string? bold = pool.Where(v => Weight(v) >= 600 && v != regular).OrderBy(v => Math.Abs(Weight(v) - 700)).FirstOrDefault();
        string? italic = upright.Count > 0 && all.Contains(Weight(regular).ToString(CultureInfo.InvariantCulture) + "i") ? Weight(regular).ToString(CultureInfo.InvariantCulture) + "i" : null;
        string? boldItalic = bold is not null && all.Contains(bold + "i") ? bold + "i" : null;
        return (regular, bold, italic, boldItalic);
    }

    private async Task<byte[]> DownloadVariantAsync(Entry entry, string variant)
    {
        if (entry.Files.TryGetValue(variant, out string? direct))
            return await GetBytesAsync(new Uri(direct.Replace("http://", "https://", StringComparison.OrdinalIgnoreCase)), _options.MaxFileBytes, font: true).ConfigureAwait(false);

        bool italic = variant.EndsWith('i');
        string weight = variant.TrimEnd('i');
        var css = new Uri(string.Create(CultureInfo.InvariantCulture,
            $"https://fonts.googleapis.com/css2?family={Uri.EscapeDataString(entry.Family).Replace("%20", "+", StringComparison.Ordinal)}:ital,wght@{(italic ? 1 : 0)},{weight}"));
        string stylesheet = Encoding.UTF8.GetString(await GetBytesAsync(css, 1024 * 1024, font: false).ConfigureAwait(false));
        Match match = TrueTypeUrl().Match(stylesheet);
        if (!match.Success)
            throw new InvalidDataException(ReportText.Format("'{0}' için TrueType dosyası bulunamadı.", entry.Family));
        return await GetBytesAsync(new Uri(match.Groups[1].Value), _options.MaxFileBytes, font: true).ConfigureAwait(false);
    }

    /// <summary>Lisans dosyası (OFL / Apache / UFL) yazı tipinin yanına; bulunamazsa atlanır.</summary>
    private async Task SaveLicenseAsync(string family, string slug)
    {
        string folder = string.Concat(family.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit));
        foreach ((string directory, string file) in new[] { ("ofl", "OFL.txt"), ("apache", "LICENSE.txt"), ("ufl", "UFL.txt") })
        {
            try
            {
                byte[] license = await GetBytesAsync(new Uri($"https://raw.githubusercontent.com/google/fonts/main/{directory}/{folder}/{file}"), 1024 * 1024, font: false).ConfigureAwait(false);
                WriteAtomic(Path.Combine(_options.CacheDirectory, $"{slug}-LICENSE.txt"), license);
                return;
            }
            catch (HttpRequestException)
            {
                // Bu lisans klasöründe değil: sonrakini dene.
            }
        }
    }

    private async Task<byte[]> GetBytesAsync(Uri uri, long limit, bool font)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || !Hosts.Contains(uri.Host))
            throw new InvalidDataException(ReportText.Format("İzin verilmeyen adres: {0}", uri.Host));
        using HttpResponseMessage response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead).ConfigureAwait(false);
        if (response.RequestMessage?.RequestUri is { } final && !Hosts.Contains(final.Host))
            throw new InvalidDataException(ReportText.Format("İzin verilmeyen adres: {0}", final.Host));
        if (response.StatusCode != HttpStatusCode.OK)
            throw new HttpRequestException(string.Create(CultureInfo.InvariantCulture, $"{uri.Host}: {(int)response.StatusCode}"), null, response.StatusCode);
        if (response.Content.Headers.ContentLength > limit)
            throw new InvalidDataException(ReportText.Get("Dosya boyut sınırını aşıyor."));

        await using Stream stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk).ConfigureAwait(false)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > limit)
                throw new InvalidDataException(ReportText.Get("Dosya boyut sınırını aşıyor."));
        }

        byte[] data = buffer.ToArray();
        // TrueType (0x00010000 ya da "true"); CFF (OTTO) ve WOFF desteklenmez.
        if (font && !(data.Length > 4 && ((data[0] == 0 && data[1] == 1 && data[2] == 0 && data[3] == 0) || (data[0] == 't' && data[1] == 'r' && data[2] == 'u' && data[3] == 'e'))))
            throw new InvalidDataException(ReportText.Get("Dosya TrueType yazı tipi değil."));
        return data;
    }

    // ------------------------------------------------------------------ katalog

    internal sealed record Entry(string Family, string Category, IReadOnlyList<string> Variants, IReadOnlyList<string> Subsets, int Popularity)
    {
        public IReadOnlyDictionary<string, string> Files { get; init; } = new Dictionary<string, string>();
    }

    private async Task<IReadOnlyList<Entry>?> LoadCatalogAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        if (_catalog is { } cached && now - _catalogLoaded < _options.CatalogLifetime)
            return cached;
        await _catalogLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_catalog is { } again && now - _catalogLoaded < _options.CatalogLifetime)
                return again;
            if (now - _catalogFailed < RetryAfter)
                return _catalog; // yakında başarısız oldu: eskisi (varsa) kullanılır
            try
            {
                IReadOnlyList<Entry> catalog = _options.ApiKey is { Length: > 0 } key
                    ? ParseApi(await GetBytesAsync(new Uri($"https://www.googleapis.com/webfonts/v1/webfonts?sort=popularity&key={Uri.EscapeDataString(key)}"), 64 * 1024 * 1024, font: false).ConfigureAwait(false))
                    : ParseMetadata(await GetBytesAsync(new Uri("https://fonts.google.com/metadata/fonts"), 64 * 1024 * 1024, font: false).ConfigureAwait(false));
                _catalog = catalog;
                _catalogLoaded = now;
                return catalog;
            }
            catch (Exception e) when (e is HttpRequestException or InvalidDataException or JsonException or TaskCanceledException or KeyNotFoundException or FormatException)
            {
                _catalogFailed = now;
                if (_logger is not null)
                    CatalogFailed(_logger, e);
                return _catalog;
            }
        }
        finally
        {
            _catalogLock.Release();
        }
    }

    /// <summary>fonts.google.com/metadata/fonts: <c>familyMetadataList</c> (kesimler <c>fonts</c> anahtarlarında).</summary>
    internal static IReadOnlyList<Entry> ParseMetadata(byte[] json)
    {
        using JsonDocument document = JsonDocument.Parse(StripPrefix(json));
        var list = new List<Entry>();
        foreach (JsonElement family in document.RootElement.GetProperty("familyMetadataList").EnumerateArray())
        {
            string name = family.GetProperty("family").GetString()!;
            List<string> variants = family.TryGetProperty("fonts", out JsonElement fonts) && fonts.ValueKind == JsonValueKind.Object
                ? [.. fonts.EnumerateObject().Select(p => p.Name).Where(IsVariant)]
                : [];
            if (variants.Count == 0)
                continue;
            list.Add(new Entry(
                name,
                family.TryGetProperty("category", out JsonElement category) ? category.GetString() ?? string.Empty : string.Empty,
                variants,
                Strings(family, "subsets"),
                family.TryGetProperty("popularity", out JsonElement popularity) && popularity.TryGetInt32(out int rank) ? rank : int.MaxValue));
        }

        return list;
    }

    /// <summary>Developer API (webfonts/v1): <c>items</c>, kesimler <c>regular</c> / <c>700italic</c>, dosyalar TTF adresi.</summary>
    internal static IReadOnlyList<Entry> ParseApi(byte[] json)
    {
        using JsonDocument document = JsonDocument.Parse(json);
        var list = new List<Entry>();
        int rank = 0;
        foreach (JsonElement item in document.RootElement.GetProperty("items").EnumerateArray())
        {
            rank++;
            var files = new Dictionary<string, string>(StringComparer.Ordinal);
            if (item.TryGetProperty("files", out JsonElement map))
            {
                foreach (JsonProperty file in map.EnumerateObject())
                {
                    if (Variant(file.Name) is { } variant && file.Value.GetString() is { } url)
                        files[variant] = url;
                }
            }

            List<string> variants = [.. Strings(item, "variants").Select(Variant).OfType<string>()];
            if (variants.Count == 0)
                continue;
            list.Add(new Entry(item.GetProperty("family").GetString()!, Category(item.TryGetProperty("category", out JsonElement c) ? c.GetString() : null), variants, Strings(item, "subsets"), rank)
            {
                Files = files,
            });
        }

        return list;
    }

    private static string Category(string? api) => api switch
    {
        "sans-serif" => "Sans Serif",
        "serif" => "Serif",
        "display" => "Display",
        "handwriting" => "Handwriting",
        "monospace" => "Monospace",
        _ => api ?? string.Empty,
    };

    /// <summary>API kesim adı → <c>400</c> / <c>700i</c>.</summary>
    private static string? Variant(string name)
    {
        string normalized = name switch
        {
            "regular" => "400",
            "italic" => "400i",
            _ => name.Replace("italic", "i", StringComparison.Ordinal),
        };
        return IsVariant(normalized) ? normalized : null;
    }

    private static bool IsVariant(string name) => VariantPattern().IsMatch(name);

    private static List<string> Strings(JsonElement element, string property) =>
        element.TryGetProperty(property, out JsonElement array) && array.ValueKind == JsonValueKind.Array
            ? [.. array.EnumerateArray().Select(e => e.GetString()).OfType<string>()]
            : [];

    /// <summary>JSON'un başındaki koruma öneki (<c>)]}'</c>) atılır.</summary>
    private static ReadOnlyMemory<byte> StripPrefix(byte[] json)
    {
        int start = Array.IndexOf(json, (byte)'{');
        return start <= 0 ? json : json.AsMemory(start);
    }

    /// <summary>Dosya adı için: küçük harf, harf / rakam, boşluk yerine tire.</summary>
    internal static string Slug(string family) =>
        string.Concat(family.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-'));

    [GeneratedRegex(@"^[1-9]00i?$")]
    private static partial Regex VariantPattern();

    [GeneratedRegex(@"url\((https://fonts\.gstatic\.com/[^)\s]+)\)\s*format\(['""]truetype['""]\)")]
    private static partial Regex TrueTypeUrl();
}

/// <summary>Raporda geçen yazı tipi aileleri (<c>font</c>, <c>fontFamily</c>; biçimler, öğeler, iç içe raporlar).</summary>
internal static class ReportFontReferences
{
    public static IEnumerable<string> Families(ReportDocument document)
    {
        using JsonDocument json = JsonDocument.Parse(ReportDocumentJson.Serialize(document));
        var found = new List<string>();
        Walk(json.RootElement, found);
        return found;
    }

    private static void Walk(JsonElement element, List<string> found)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String
                        && (property.NameEquals("font") || property.NameEquals("fontFamily"))
                        && property.Value.GetString() is { Length: > 0 and <= 100 } family)
                    {
                        found.Add(family.Trim());
                    }
                    else
                    {
                        Walk(property.Value, found);
                    }
                }

                break;
            case JsonValueKind.Array:
                foreach (JsonElement item in element.EnumerateArray())
                    Walk(item, found);
                break;
        }
    }
}
