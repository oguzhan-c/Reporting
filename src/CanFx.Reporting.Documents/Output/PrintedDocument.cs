// Output/PrintedDocument.cs: Sayfalanmış belge (ara biçim): sayfalar ve konumlu öğeler (pt).
using System.Text.Json.Serialization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Sayfalanmış belge (ara biçim): her sayfada konumlu öğeler. Ölçüler punto (1/72 inç), başlangıç sol üst köşe. HTML ve
/// PDF çıktıları bundan üretilir; JSON olarak saklanabilir (önizleme, önbellek).
/// </summary>
/// <param name="PageWidth">Sayfa genişliği (pt).</param>
/// <param name="PageHeight">Sayfa yüksekliği (pt).</param>
/// <param name="Pages">Sayfalar.</param>
public sealed record PrintedDocument(double PageWidth, double PageHeight, IReadOnlyList<PrintedPage> Pages)
{
    public string? Title { get; init; }

    /// <summary>Basıldığı kültür (<c>tr-TR</c>; boş: değişmez kültür).</summary>
    public string? Culture { get; init; }

    /// <summary>Çalıştığı parametre değerleri.</summary>
    public IReadOnlyDictionary<string, object?>? Parameters { get; init; }

    /// <summary>Veriden kaç satır basıldı.</summary>
    public int RowCount { get; init; }

    /// <summary>Sayfa kenar boşlukları (pt; görüntüleyicinin kenar çizgileri için).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PrintedMargins? Margins { get; init; }

    /// <summary>Sağdan sola düzen (<see cref="ReportDocument.RightToLeft"/>): konumlar aynalanmış; HTML'de <c>dir="rtl"</c>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RightToLeft { get; init; }

    /// <summary>Belge haritası: yer imleri (<see cref="ReportItem.Bookmark"/>), iç içe.</summary>
    public IReadOnlyList<PrintedBookmark> Bookmarks { get; init; } = [];

    /// <summary>Raporun dışa aktarma seçenekleri (<see cref="ReportDocument.ExportOptions"/>); JSON'a yazılmaz (parola içerebilir).</summary>
    internal ReportExportOptions? ExportOptions { get; init; }

    /// <summary>Dışa aktarılmayan öğeler (<see cref="ReportItem.CanPublish"/>) çıkarılmış kopya; yoksa kendisi.</summary>
    internal PrintedDocument Published()
    {
        if (!Pages.Any(p => p.Elements.Any(e => e.IsUnpublished)))
            return this;
        return this with { Pages = Pages.Select(p => p with { Elements = p.Elements.Where(e => !e.IsUnpublished).ToList() }).ToList() };
    }

    /// <summary>
    /// Düzenlenen alan değerleri uygulanmış kopya (görüntüleyiciden dışa aktarma): metin alanının satırları değere (satır
    /// sonlarıyla), onay kutusunun işareti değere göre. Bilinmeyen ad ve salt okunur alan yok sayılır.
    /// </summary>
    /// <param name="values">Alan adı → metin ya da <see langword="true"/> / <see langword="false"/>.</param>
    public PrintedDocument WithFieldValues(IReadOnlyDictionary<string, object?>? values)
    {
        if (values is not { Count: > 0 })
            return this;

        // Seçenek düğmesi grupları (aynı GroupId): işaretlenen kutu grubun diğer kutularını boşaltır.
        var groups = Pages.SelectMany(p => p.Elements).Select(e => e.Field)
            .Where(f => f is { Kind: PrintedFieldKind.CheckBox, ReadOnly: false, GroupId.Length: > 0 }).Select(f => f!).ToList();
        if (groups.Count > 0)
        {
            var merged = new Dictionary<string, object?>(values, StringComparer.Ordinal);
            foreach (PrintedField chosen in groups.Where(f => values.TryGetValue(f.Name, out object? v) && IsTrue(v)))
            {
                foreach (PrintedField other in groups.Where(f => f.GroupId == chosen.GroupId && f.Name != chosen.Name))
                    merged[other.Name] = false;
            }

            foreach (PrintedField chosen in groups.Where(f => values.TryGetValue(f.Name, out object? v) && IsTrue(v)))
                merged[chosen.Name] = true; // aynı grupta birden çok kutu işaretli verildiyse verilenler işaretli kalır
            values = merged;
        }

        var pages = new List<PrintedPage>(Pages.Count);
        foreach (PrintedPage page in Pages)
        {
            // Değeri verilen onay kutularının eski işaretleri atılır, değere göre yeniden çizilir.
            var boxes = page.Elements.Where(e => e.Field is { Kind: PrintedFieldKind.CheckBox, ReadOnly: false } f && values.ContainsKey(f.Name))
                .Select(e => e.Field!.Name).ToHashSet(StringComparer.Ordinal);
            var elements = new List<PrintedElement>(page.Elements.Count);
            foreach (PrintedElement element in page.Elements)
            {
                if (element.FieldPart is { } part && boxes.Contains(part))
                    continue;
                if (element.Field is not { ReadOnly: false } field || !values.TryGetValue(field.Name, out object? value))
                {
                    elements.Add(element);
                    continue;
                }

                if (field.Kind == PrintedFieldKind.Text && element is PrintedText text)
                {
                    string content = value?.ToString() ?? string.Empty;
                    elements.Add(text with { Lines = content.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'), Field = field with { Value = content } });
                }
                else if (field.Kind == PrintedFieldKind.CheckBox)
                {
                    bool isChecked = IsTrue(value);
                    elements.Add(element with { Field = field with { Checked = isChecked } });
                    if (isChecked && element is PrintedRectangle box)
                        elements.Add(CheckMark(box, field.Name));
                }
                else
                {
                    elements.Add(element);
                }
            }

            pages.Add(page with { Elements = elements });
        }

        return this with { Pages = pages };
    }

    private static bool IsTrue(object? value) => value is true || (value is string s && bool.TryParse(s, out bool parsed) && parsed);

    /// <summary>Onay işareti (motordaki çizimle aynı oranlar).</summary>
    internal static PrintedPath CheckMark(PrintedRectangle box, string? field)
    {
        double glyph = box.Width;
        return new PrintedPath(box.X, box.Y, glyph, box.Height)
        {
            Points = [new PrintedPoint(glyph * 0.2, glyph * 0.52), new PrintedPoint(glyph * 0.42, glyph * 0.76), new PrintedPoint(glyph * 0.8, glyph * 0.24)],
            Stroke = box.BorderColor ?? "#000000",
            StrokeWidth = Math.Max(0.8, glyph / 8),
            IsDecoration = true,
            FieldPart = field,
        };
    }

    /// <summary>Yalnızca listedeki sayfalar (<c>1,3-5</c>); yer imleri kalan sayfalarınkiler (silinen üst öğenin altı yukarı çıkar).</summary>
    public PrintedDocument WithPages(string? pageRange)
    {
        if (string.IsNullOrWhiteSpace(pageRange))
            return this;
        var kept = Pages.Where(p => PageRanges.Contains(pageRange, p.Number)).ToList();
        var numbers = kept.Select(p => p.Number).ToHashSet();

        List<PrintedBookmark> Prune(IReadOnlyList<PrintedBookmark> marks) =>
            marks.SelectMany(m => numbers.Contains(m.Page) ? [m with { Children = Prune(m.Children) }] : Prune(m.Children)).ToList();

        return this with { Pages = kept, Bookmarks = Prune(Bookmarks) };
    }
}

/// <summary>Belge haritasındaki yer imi.</summary>
/// <param name="Text">Görünen metin.</param>
/// <param name="Page">Sayfa numarası (1'den).</param>
/// <param name="Y">Sayfadaki üst konum (pt).</param>
public sealed record PrintedBookmark(string Text, int Page, double Y)
{
    public IReadOnlyList<PrintedBookmark> Children { get; init; } = [];
}

/// <param name="Number">Sayfa numarası (1'den).</param>
/// <param name="Elements">Öğeler (çizim sırasıyla).</param>
public sealed record PrintedPage(int Number, IReadOnlyList<PrintedElement> Elements);

/// <summary>Düzenlenebilir alan.</summary>
/// <param name="Name">Belgede tek ad (PDF alan adı).</param>
/// <param name="Kind">Metin ya da onay kutusu.</param>
public sealed record PrintedField(string Name, PrintedFieldKind Kind)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? GroupId { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ReadOnly { get; init; }

    /// <summary>Metin alanının değeri.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value { get; init; }

    /// <summary>Onay kutusu işaretli.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Checked { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<PrintedFieldKind>))]
public enum PrintedFieldKind
{
    Text,
    CheckBox,
}

/// <summary>Kenar boşlukları (pt).</summary>
public sealed record PrintedMargins(double Left, double Top, double Right, double Bottom);

/// <summary>Sayfadaki öğe (pt).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(PrintedText), "text")]
[JsonDerivedType(typeof(PrintedLine), "line")]
[JsonDerivedType(typeof(PrintedRectangle), "rectangle")]
[JsonDerivedType(typeof(PrintedPath), "path")]
[JsonDerivedType(typeof(PrintedImage), "image")]
[JsonDerivedType(typeof(PrintedPdfPage), "pdf")]
public abstract record PrintedElement(double X, double Y, double Width, double Height)
{
    /// <summary>
    /// Tablonun kimliği (bant içinde öğe sırası): sayfa sonunda bölünen tablo (Table, Matrix) yeni sayfada başlık
    /// satırlarını tekrar basar. Yalnızca motorun içinde kullanılır, JSON'a yazılmaz.
    /// </summary>
    internal int? RepeatGroup { get; init; }

    /// <summary>Tablonun tekrar basılan başlık hücresi.</summary>
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal bool IsRepeatHeader { get; init; }

    /// <summary>Sayfa başlığı ya da altlığından (Excel / CSV'de her sayfada tekrarlanmaz).</summary>
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal bool IsPageBand { get; init; }

    /// <summary>Erişilebilir açıklama (<see cref="ReportItem.AccessibleDescription"/>); resimde alt metin.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Alt { get; init; }

    /// <summary>Dışa aktarılmaz (<see cref="ReportItem.CanPublish"/> false): yalnızca görüntüleyicide.</summary>
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal bool IsUnpublished { get; init; }

    /// <summary>Grafiğin parçası (eksen etiketi, gösterge): Excel / CSV'ye alınmaz.</summary>
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    internal bool IsDecoration { get; init; }

    /// <summary>Bağlantı: <c>https://…</c>, <c>mailto:…</c>, <c>#çapa</c> ya da <c>report:Ad?p=değer</c> (ayrıntı raporu).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Link { get; init; }

    /// <summary>Çapa adı (<c>#ad</c> bağlantılarının hedefi).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Anchor { get; init; }

    /// <summary>Düzenlenebilir alan (<see cref="TextItem.EditOptions"/>): görüntüleyicide girdi, PDF'te form alanı.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PrintedField? Field { get; init; }

    /// <summary>Düzenlenebilir onay kutusunun işareti (alanın adı): PDF form alanında ve değer değişince çizilmez.</summary>
    [JsonInclude]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    internal string? FieldPart { get; init; }

    /// <summary>Yer imi metni (belge haritası <see cref="PrintedDocument.Bookmarks"/> bundan kurulur).</summary>
    internal string? Bookmark { get; init; }

    internal int BookmarkLevel { get; init; }
}

/// <summary>Metin kutusu: satırlar kaydırılmış olarak gelir.</summary>
public sealed record PrintedText(double X, double Y, double Width, double Height, IReadOnlyList<string> Lines) : PrintedElement(X, Y, Width, Height)
{
    /// <summary>Yazı tipi ailesi (<see cref="ReportFontCollection"/>); boşsa Helvetica. Satırlar bu ailenin ölçüleriyle kaydırıldı.</summary>
    public string? FontFamily { get; init; }

    public double FontSize { get; init; } = 9;

    public bool Bold { get; init; }

    public bool Italic { get; init; }

    public string Color { get; init; } = "#000000";

    public string? Background { get; init; }

    public TextAlign Align { get; init; }

    public VerticalAlign VerticalAlign { get; init; }

    /// <summary>Döndürme (derece, saat yönünün tersine: 0, 90, 180, 270). Satırlar döndürülmüş kutuya göre kaydırıldı.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Angle { get; init; }

    /// <summary>Satır yüksekliği (pt).</summary>
    public double LineHeight { get; init; }

    /// <summary>İç boşluk (pt).</summary>
    public double Padding { get; init; }

    public double BorderWidth { get; init; }

    public string BorderColor { get; init; } = "#000000";

    public bool BorderTop { get; init; }

    public bool BorderRight { get; init; }

    public bool BorderBottom { get; init; }

    public bool BorderLeft { get; init; }

    public LineDash BorderDash { get; init; }

    public bool Underline { get; init; }

    public bool Strikeout { get; init; }

    /// <summary>Excel hücre biçimi (<see cref="TextItem.XlsxFormat"/>); JSON'a yazılmaz.</summary>
    [JsonIgnore]
    internal string? XlsxFormat { get; init; }
}

/// <summary>Çizgi: (X, Y) → (X + Width, Y + Height).</summary>
public sealed record PrintedLine(double X, double Y, double Width, double Height) : PrintedElement(X, Y, Width, Height)
{
    public string Color { get; init; } = "#000000";

    public double Thickness { get; init; } = 0.5;

    public LineDash Dash { get; init; }
}

public sealed record PrintedRectangle(double X, double Y, double Width, double Height) : PrintedElement(X, Y, Width, Height)
{
    public string? Fill { get; init; }

    public string? BorderColor { get; init; }

    public double BorderWidth { get; init; }

    public LineDash Dash { get; init; }
}

/// <summary>Noktası (pt), yolun kutusuna göre.</summary>
public readonly record struct PrintedPoint(double X, double Y);

/// <summary>Çoklu çizgi ya da çokgen (grafikler): noktalar kutunun sol üst köşesine göre.</summary>
public sealed record PrintedPath(double X, double Y, double Width, double Height) : PrintedElement(X, Y, Width, Height)
{
    public IReadOnlyList<PrintedPoint> Points { get; init; } = [];

    /// <summary>Son nokta ilkine bağlanır (çokgen).</summary>
    public bool Closed { get; init; }

    public string? Fill { get; init; }

    public string? Stroke { get; init; }

    public double StrokeWidth { get; init; } = 1;

    public LineDash Dash { get; init; }
}

/// <summary>
/// Başka bir PDF'in sayfası (<see cref="PdfContentItem"/>): kutuya oranı korunarak sığdırılır. PDF'te form nesnesi,
/// PNG / JPEG'de (CanFx.Reporting.Skia) çizilir, diğer çıktılarda yer tutucu.
/// </summary>
public sealed record PrintedPdfPage(double X, double Y, double Width, double Height) : PrintedElement(X, Y, Width, Height)
{
    /// <summary>Kaynak PDF (JSON'da base64).</summary>
    public byte[] Data { get; init; } = [];

    /// <summary>Kaynak sayfanın sırası (0'dan).</summary>
    public int PageIndex { get; init; }

    /// <summary>Kaynak sayfanın ölçüsü (pt).</summary>
    public double PageWidth { get; init; }

    public double PageHeight { get; init; }
}

/// <summary>Sayfa sonu işareti (<see cref="PageBreakItem"/>): yalnızca motorun içinde; çıktıya yazılmaz.</summary>
internal sealed record PrintedPageBreak(double X, double Y, double Width, double Height) : PrintedElement(X, Y, Width, Height);

/// <summary>
/// Görüntü: kutu (X, Y, Width, Height) içine çizilir, taşan kısım kesilir. Çizim dikdörtgeni kutuya göre
/// (<see cref="ImageX"/>, <see cref="ImageY"/>, <see cref="ImageWidth"/>, <see cref="ImageHeight"/>; pt).
/// </summary>
public sealed record PrintedImage(double X, double Y, double Width, double Height) : PrintedElement(X, Y, Width, Height)
{
    /// <summary>Dosyanın baytları (JSON'da base64).</summary>
    public byte[] Data { get; init; } = [];

    /// <summary>MIME tipi (<c>image/png</c>, <c>image/jpeg</c> ...).</summary>
    public string ContentType { get; init; } = "image/png";

    public int PixelWidth { get; init; }

    public int PixelHeight { get; init; }

    public double ImageX { get; init; }

    public double ImageY { get; init; }

    public double ImageWidth { get; init; }

    public double ImageHeight { get; init; }
}
