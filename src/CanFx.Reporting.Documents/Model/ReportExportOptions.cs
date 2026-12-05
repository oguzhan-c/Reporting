// Model/ReportExportOptions.cs: Dışa aktarma seçenekleri (sayfa aralığı, PDF bilgi / parola / izin, HTML, CSV, Excel).
using System.Globalization;
using System.Text.RegularExpressions;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Dışa aktarma seçenekleri. Boş (null) değerler varsayılanı kullanır; <see cref="Merge"/> ile çalışırken verilenler raporun
/// seçeneklerinin üstüne yazılır.
/// </summary>
public sealed record ReportExportOptions
{
    /// <summary>Aktarılacak sayfalar: <c>1,3-5</c>, <c>2-</c> (2'den sona); boşsa hepsi. PDF, HTML, Excel ve CSV'de geçerli.</summary>
    public string? PageRange { get; init; }

    public PdfExportOptions? Pdf { get; init; }

    public HtmlExportOptions? Html { get; init; }

    public CsvExportOptions? Csv { get; init; }

    public XlsxExportOptions? Xlsx { get; init; }

    /// <summary>PNG / JPEG seçenekleri.</summary>
    public ImageExportOptions? Image { get; init; }

    /// <summary><paramref name="over"/>'daki dolu değerler bunun üstüne yazılır.</summary>
    public ReportExportOptions Merge(ReportExportOptions? over) => over is null ? this : new()
    {
        PageRange = over.PageRange ?? PageRange,
        Pdf = PdfExportOptions.Merge(Pdf, over.Pdf),
        Html = over.Html is null ? Html : new HtmlExportOptions
        {
            ShowDocumentMap = over.Html.ShowDocumentMap ?? Html?.ShowDocumentMap,
            EmbedFonts = over.Html.EmbedFonts ?? Html?.EmbedFonts,
        },
        Csv = over.Csv is null ? Csv : new CsvExportOptions
        {
            Separator = over.Csv.Separator ?? Csv?.Separator,
            IncludeBom = over.Csv.IncludeBom ?? Csv?.IncludeBom,
        },
        Xlsx = over.Xlsx is null ? Xlsx : new XlsxExportOptions
        {
            SheetName = over.Xlsx.SheetName ?? Xlsx?.SheetName,
            SheetPerPage = over.Xlsx.SheetPerPage ?? Xlsx?.SheetPerPage,
            ExportHyperlinks = over.Xlsx.ExportHyperlinks ?? Xlsx?.ExportHyperlinks,
            ShowGridLines = over.Xlsx.ShowGridLines ?? Xlsx?.ShowGridLines,
        },
        Image = over.Image is null ? Image : new ImageExportOptions
        {
            Resolution = over.Image.Resolution ?? Image?.Resolution,
            Quality = over.Image.Quality ?? Image?.Quality,
            SingleFile = over.Image.SingleFile ?? Image?.SingleFile,
            Transparent = over.Image.Transparent ?? Image?.Transparent,
        },
    };

    /// <summary>Hatalar (doğrulama için).</summary>
    internal IEnumerable<string> Errors()
    {
        if (!PageRanges.IsValid(PageRange))
            yield return ReportText.Format("ExportOptions.PageRange: '{0}' sayfa listesi değil (ör. 1,3-5).", PageRange);
        if (Csv?.Separator is { Length: not 1 } separator && separator != "\\t")
            yield return ReportText.Format("ExportOptions.Csv.Separator: '{0}' tek karakter olmalı.", separator);
        if (Xlsx?.SheetName is { } sheet && (sheet.Length is 0 or > 31 || sheet.IndexOfAny(['\\', '/', '?', '*', '[', ']', ':']) >= 0))
            yield return ReportText.Format("ExportOptions.Xlsx.SheetName: '{0}' Excel sayfa adı olamaz (1-31 karakter, \\ / ? * [ ] : yok).", sheet);
        if (Image?.Resolution is { } dpi && dpi is < ImageExportOptions.MinResolution or > ImageExportOptions.MaxResolution)
            yield return ReportText.Format("ExportOptions.Image.Resolution: {0} geçersiz (36-600).", dpi);
        if (Image?.Quality is { } quality && quality is < 1 or > 100)
            yield return ReportText.Format("ExportOptions.Image.Quality: {0} geçersiz (1-100).", quality);
    }
}

/// <summary>
/// PDF seçenekleri: belge bilgileri, parola (AES-128) ve izinler, belge haritasıyla açılma.
/// Kullanıcı parolası belgeyi açmak için sorulur; sahip parolası izinleri korur (verilmezse rastgele üretilir).
/// İzinlerden biri kapalıysa ya da parola verilmişse belge şifrelenir.
/// </summary>
public sealed record PdfExportOptions
{
    /// <summary>Başlık (boşsa raporun başlığı).</summary>
    public string? Title { get; init; }

    public string? Author { get; init; }

    public string? Subject { get; init; }

    public string? Keywords { get; init; }

    /// <summary>Oluşturan uygulama (boşsa CanFx.Reporting).</summary>
    public string? Creator { get; init; }

    /// <summary>Açma parolası.</summary>
    public string? UserPassword { get; init; }

    /// <summary>İzin (sahip) parolası.</summary>
    public string? OwnerPassword { get; init; }

    public bool? AllowPrint { get; init; }

    /// <summary>Metin ve görüntü kopyalama.</summary>
    public bool? AllowCopy { get; init; }

    public bool? AllowModify { get; init; }

    /// <summary>Not ve form alanı ekleme.</summary>
    public bool? AllowAnnotations { get; init; }

    /// <summary>Yer imi varsa belge haritası (anahat) açık başlar (varsayılan: evet).</summary>
    public bool? ShowDocumentMap { get; init; }

    /// <summary>
    /// PDF/A-2b (arşiv): sRGB çıktı amacı ve XMP üst verisi eklenir. Bütün yazı tiplerinin gömülü olması gerekir (rapora
    /// TrueType yazı tipi verilmeli; Helvetica gömülmez) ve şifrelemeyle birlikte kullanılamaz.
    /// </summary>
    public bool? PdfA { get; init; }

    /// <summary>
    /// PDF/A uyumluluk seviyesi: <see cref="PdfALevel.None"/> dışında bir değer verilirse PDF/A çıktısı üretilir.
    /// <see cref="PdfA"/> = true geriye uyumlu olarak <see cref="Documents.PdfALevel.PdfA2b"/> anlamına gelir;
    /// bu özellik daha hassas kontrol sağlar (1b, 2b, 3b).
    /// </summary>
    public PdfALevel PdfALevel { get; init; }

    /// <summary>
    /// Etiketli PDF / PDF/UA-1 (erişilebilirlik): metinler paragraf, resimler alternatif metinli şekil (<see cref="ReportItem.AccessibleDescription"/>),
    /// çizgi ve kutular süs olarak işaretlenir; belge dili ve başlığı gösterilir. Bütün yazı tipleri gömülü olmalı.
    /// </summary>
    public bool? Tagged { get; init; }

    /// <summary>Dijital imza (koddan; rapor JSON'una yazılmaz). Şifrelemeyle birlikte kullanılamaz.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public PdfSignatureOptions? Signature { get; init; }

    internal bool Encrypted =>
        !string.IsNullOrEmpty(UserPassword) || !string.IsNullOrEmpty(OwnerPassword)
        || AllowPrint == false || AllowCopy == false || AllowModify == false || AllowAnnotations == false;

    internal static PdfExportOptions? Merge(PdfExportOptions? baseline, PdfExportOptions? over) =>
        over is null ? baseline : baseline is null ? over : new()
        {
            Title = over.Title ?? baseline.Title,
            Author = over.Author ?? baseline.Author,
            Subject = over.Subject ?? baseline.Subject,
            Keywords = over.Keywords ?? baseline.Keywords,
            Creator = over.Creator ?? baseline.Creator,
            UserPassword = over.UserPassword ?? baseline.UserPassword,
            OwnerPassword = over.OwnerPassword ?? baseline.OwnerPassword,
            AllowPrint = over.AllowPrint ?? baseline.AllowPrint,
            AllowCopy = over.AllowCopy ?? baseline.AllowCopy,
            AllowModify = over.AllowModify ?? baseline.AllowModify,
            AllowAnnotations = over.AllowAnnotations ?? baseline.AllowAnnotations,
            ShowDocumentMap = over.ShowDocumentMap ?? baseline.ShowDocumentMap,
            PdfA = over.PdfA ?? baseline.PdfA,
            PdfALevel = over.PdfALevel != PdfALevel.None ? over.PdfALevel : baseline.PdfALevel,
            Signature = over.Signature ?? baseline.Signature,
            Tagged = over.Tagged ?? baseline.Tagged,
        };
}

/// <summary>HTML seçenekleri.</summary>
public sealed record HtmlExportOptions
{
    /// <summary>Yer imi varsa sayfanın başında içindekiler (varsayılan: evet).</summary>
    public bool? ShowDocumentMap { get; init; }

    /// <summary>Kullanılan yazı tipleri sayfaya gömülür (varsayılan: evet).</summary>
    public bool? EmbedFonts { get; init; }
}

/// <summary>CSV seçenekleri.</summary>
public sealed record CsvExportOptions
{
    /// <summary>Ayırıcı: tek karakter ya da <c>\t</c> (sekme); boşsa kültürün liste ayırıcısı.</summary>
    public string? Separator { get; init; }

    /// <summary>UTF-8 BOM yazılır (Excel Türkçe harfleri doğru açar; varsayılan: evet).</summary>
    public bool? IncludeBom { get; init; }
}

/// <summary>Excel seçenekleri.</summary>
public sealed record XlsxExportOptions
{
    /// <summary>Sayfa adı (boşsa raporun başlığı; 31 karakter).</summary>
    public string? SheetName { get; init; }

    /// <summary>Her belge sayfası ayrı çalışma sayfası ("Ad 1", "Ad 2" …); boş/false tek sayfa.</summary>
    public bool? SheetPerPage { get; init; }

    /// <summary>Dış bağlantılar (http, mailto …) hücre köprüsü olur; boş varsayılan açık.</summary>
    public bool? ExportHyperlinks { get; init; }

    /// <summary>Excel ızgara çizgileri görünür; boş varsayılan açık, false gizler.</summary>
    public bool? ShowGridLines { get; init; }
}

/// <summary>
/// PNG / JPEG seçenekleri. Tek sayfa ya da <see cref="SingleFile"/> bir görüntü verir; birden çok sayfa varsayılan olarak ZIP
/// içinde sayfa başına bir dosyadır (<c>001.png</c>, <c>002.png</c> …).
/// </summary>
public sealed record ImageExportOptions
{
    internal const int MinResolution = 36;
    internal const int MaxResolution = 600;

    /// <summary>Çözünürlük (nokta / inç, 36-600; varsayılan 96).</summary>
    public int? Resolution { get; init; }

    /// <summary>JPEG kalitesi (1-100; varsayılan 90).</summary>
    public int? Quality { get; init; }

    /// <summary>Bütün sayfalar alt alta tek görüntüde (varsayılan: hayır, ZIP).</summary>
    public bool? SingleFile { get; init; }

    /// <summary>PNG'de arka plan saydam (varsayılan beyaz; JPEG her zaman beyaz).</summary>
    public bool? Transparent { get; init; }

    /// <summary>Boş değerler varsayılanla, aralık dışı değerler sınırla doldurulmuş kopya (çiziciye verilir).</summary>
    internal ImageExportOptions Resolved() => new()
    {
        Resolution = Math.Clamp(Resolution ?? 96, MinResolution, MaxResolution),
        Quality = Math.Clamp(Quality ?? 90, 1, 100),
        SingleFile = SingleFile ?? false,
        Transparent = Transparent ?? false,
    };
}

/// <summary>Sayfa listesi: <c>1,3-5</c>, <c>4-</c> (4'ten sona).</summary>
internal static partial class PageRanges
{
    [GeneratedRegex(@"^\d+(\s*-\s*\d*)?$")]
    private static partial Regex Part();

    public static bool IsValid(string? pages) =>
        string.IsNullOrWhiteSpace(pages)
        || pages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).All(p => Part().IsMatch(p));

    public static bool Contains(string? pages, int number)
    {
        if (string.IsNullOrWhiteSpace(pages))
            return true;
        foreach (string part in pages.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] ends = part.Split('-', StringSplitOptions.TrimEntries);
            if (!int.TryParse(ends[0], NumberStyles.None, CultureInfo.InvariantCulture, out int from))
                continue;
            if (ends.Length == 1 && from == number)
                return true;
            if (ends.Length == 2 && number >= from
                && (ends[1].Length == 0 || (int.TryParse(ends[1], NumberStyles.None, CultureInfo.InvariantCulture, out int to) && number <= to)))
                return true;
        }

        return false;
    }
}
