// Model/ReportDocument.cs: Belge raporu tanımı: sayfa, bantlar, gruplar, öğeler (metin, çizgi, dikdörtgen), biçimler.
using System.Text.Json.Serialization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Sayfalı belge raporu (fatura, sipariş listesi, ekstre): FastReport / DevExpress'teki bantlı model. Bantlar sırayla
/// basılır: rapor başlığı (bir kez), her sayfada sayfa başlığı, her grup değeri için grup başlığı, her satır için detay,
/// grup altlığı, rapor altlığı (bir kez), her sayfada sayfa altlığı. Ölçüler milimetre. JSON olarak saklanır
/// (<c>.cfxreport</c>, <see cref="ReportDocumentJson"/>).
/// </summary>
public sealed class ReportDocument
{
    /// <summary>Şema sürümü (<see cref="ReportDocumentJson.CurrentVersion"/>).</summary>
    public int SchemaVersion { get; set; } = ReportDocumentJson.CurrentVersion;

    /// <summary>Raporun adı (kayıtlı raporlarda anahtar: <c>Fatura</c>).</summary>
    public string? Name { get; set; }

    /// <summary>Veritabanında saklanan raporun sürümü (gömülüde 0); önbellek anahtarında.</summary>
    internal int StoredVersion { get; set; }

    public string? Title { get; set; }

    /// <summary>
    /// Varsayılan yazı tipi ailesi (<see cref="ReportFontCollection"/>'a eklenmiş ad, ör. <c>Noto Sans</c>); boşsa ya da
    /// eklenmemişse standart Helvetica. Biçim ve öğe kendi ailesini seçebilir.
    /// </summary>
    public string? Font { get; set; }

    /// <summary>
    /// Raporun yazı biçimi (DevExpress'teki raporun Font / ForeColor): yazı boyutu, kalın, italik, renk, aile bantlara ve
    /// öğelere miras kalır (öğenin ya da bandın kendi biçimi önce gelir). Arka plan ve kenarlık miras kalmaz.
    /// </summary>
    public ReportStyle? DefaultStyle { get; set; }

    /// <summary>
    /// Kural sayfası (DevExpress'teki FormattingRuleSheet): adlı kurallar; öğeler <see cref="ReportItem.RuleNames"/> ile kullanır
    /// (aynı kural birçok öğede tek yerden değişir).
    /// </summary>
    public Dictionary<string, FormattingRule> RuleSheet { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Raporun dili ve biçim kültürü (<c>tr-TR</c>, <c>en-US</c>): sayı/tarih biçimleri, ay adları, hazır etiketler.
    /// Basarken başka kültür verilebilir; boşsa uygulamanın kültürü. Metinler bu dilde yazılır, çevirileri <see cref="Translations"/>'ta.
    /// </summary>
    public string? Culture { get; set; }

    /// <summary>
    /// Sağdan sola düzen (DevExpress'teki RightToLeft + RightToLeftLayout): öğelerin konumu sayfada yatay aynalanır, sola
    /// hizalı metin sağa (ve tersi), sol / sağ kenarlıklar yer değiştirir. Boşsa kültürden (<c>ar-SA</c>, <c>he-IL</c> evet).
    /// PDF'te sağdan sola yazı görsel sıraya çevrilir; Arapça harf birleştirme yapılmaz.
    /// </summary>
    public bool? RightToLeft { get; set; }

    /// <summary>
    /// Çeviriler: dil (<c>en</c>, <c>de-DE</c>) → (rapordaki metin → çeviri). Bkz. <see cref="ReportDocumentLocalization"/>.
    /// </summary>
    public Dictionary<string, Dictionary<string, string>> Translations { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Veri kaynağı (<c>AddSource</c> ile kayıtlı).</summary>
    public string? DataSource { get; set; }

    /// <summary>
    /// Temel rapor (DevExpress'teki Inherited Report): bu rapor temel raporun kopyasıdır, yalnızca burada değiştirilenler üstüne
    /// yazılır (ortak antet / altlık tek yerde). Bkz. <see cref="ReportDocumentInheritance"/>.
    /// </summary>
    public string? BaseReport { get; set; }

    public List<ReportParameter> Parameters { get; set; } = [];

    public List<ReportCalculatedField> CalculatedFields { get; set; } = [];

    public List<ReportFilter> Filters { get; set; } = [];

    public string? FilterExpression { get; set; }

    /// <summary>Detay satırlarının sırası (gruplar kendi ifadelerine göre ayrıca sıralanır).</summary>
    public List<ReportSortKey> Sort { get; set; } = [];

    public ReportPage Page { get; set; } = new();

    /// <summary>Adlı biçimler (öğeler <see cref="ReportItem.Style"/> ile kullanır).</summary>
    public Dictionary<string, ReportStyle> Styles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Raporun gömülü görüntüleri (ad → base64 ya da <c>data:image/png;base64,...</c>): logo gibi birden çok yerde
    /// kullanılanlar. <see cref="ImageItem.Source"/> ifadesi bir adı döndürebilir (<c>'Logo'</c>).
    /// </summary>
    public Dictionary<string, string> Images { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>İlk sayfanın başında bir kez.</summary>
    public ReportBand? ReportHeader { get; set; }

    /// <summary>Her sayfanın başında.</summary>
    public ReportBand? PageHeader { get; set; }

    /// <summary>Gruplar (dıştan içe).</summary>
    public List<ReportGroup> Groups { get; set; } = [];

    /// <summary>Her satır için.</summary>
    public ReportBand? Detail { get; set; }

    /// <summary>Son satırdan sonra bir kez (genel toplamlar).</summary>
    public ReportBand? ReportFooter { get; set; }

    /// <summary>Her sayfanın altında.</summary>
    public ReportBand? PageFooter { get; set; }

    /// <summary>Hiç satır yoksa detay yerine.</summary>
    public ReportBand? NoData { get; set; }

    /// <summary>
    /// Üst kenar boşluğu bandı (DevExpress'teki TopMargin): her sayfada kağıdın üstünden başlayıp üst kenar boşluğunun içinde
    /// basılır (gövdeyi itmez); tarih, logo, sayfa bilgisi için. Yüksekliği üst kenar boşluğunu aşmamalı.
    /// </summary>
    public ReportBand? TopMargin { get; set; }

    /// <summary>Alt kenar boşluğu bandı (DevExpress'teki BottomMargin): her sayfada alt kenar boşluğunun içinde.</summary>
    public ReportBand? BottomMargin { get; set; }

    /// <summary>
    /// Dikey bantlar (DevExpress'teki VerticalHeader / VerticalDetail / VerticalTotal): satırlar sütun olur, soldan sağa
    /// dizilir; sayfa genişliği dolunca başlık sütunu tekrarlanarak alta geçilir. Detay bandının yerine kullanılır.
    /// </summary>
    public ReportVerticalBands? VerticalBands { get; set; }

    /// <summary>
    /// Tasarımcıda gösterilen ölçü birimi (DevExpress'teki ReportUnit). Tanımdaki bütün ölçüler milimetre olarak saklanır;
    /// tasarımcı değerleri bu birime çevirip gösterir.
    /// </summary>
    public ReportUnit Unit { get; set; }

    /// <summary>
    /// Detay raporları (DevExpress'teki DetailReport bandı, master-detail): her detay satırından sonra ilişkili alt
    /// satırlar kendi bantlarıyla basılır ve ana raporla birlikte sayfalanır (alt raporun grup başlıkları yeni sayfada
    /// tekrar basılır). Sırayla basılır.
    /// </summary>
    public List<DetailReportBand> DetailReports { get; set; } = [];

    /// <summary>Filigran (DevExpress'teki Watermark): her sayfada (ya da <see cref="ReportWatermark.Pages"/>) metin ve / veya görüntü.</summary>
    public ReportWatermark? Watermark { get; set; }

    /// <summary>
    /// Dışa aktarma seçenekleri (DevExpress'teki ExportOptions): sayfa aralığı, PDF bilgileri / izinleri, CSV ayırıcısı, Excel
    /// sayfa adı. Çalışırken verilen seçenekler bunların üstüne yazılır. Parolayı rapor tanımına yazmayın, dışa aktarırken verin.
    /// </summary>
    public ReportExportOptions? ExportOptions { get; set; }

    /// <summary>
    /// Çapraz bant öğeleri (DevExpress'teki XRCrossBandLine / XRCrossBandBox): bir bandın başından başka bandın sonuna
    /// uzanan dikey çizgi ya da kutu; sayfa değişirse her sayfada gövdenin üstüne / altına kadar bölünür.
    /// </summary>
    public List<CrossBandItem> CrossBandItems { get; set; } = [];

    /// <summary>
    /// Stil sayfası (DevExpress'teki StyleSheet): kayıtlı ortak biçimler (<c>AddStyleSheet</c>, gömülü <c>.cfxstyles</c>).
    /// Raporun kendi <see cref="Styles"/>'ındaki aynı adlı biçim sayfadakinin önüne geçer.
    /// </summary>
    public string? StyleSheet { get; set; }

    /// <summary>Stil sayfasının biçimleri eklenmiş kopya (raporun aynı adlıları kalır); sayfa yoksa kendisi.</summary>
    public ReportDocument WithStyleSheet(Func<string, ReportStyleSheet?>? sheets)
    {
        if (string.IsNullOrWhiteSpace(StyleSheet) || sheets is null)
            return this;
        ReportStyleSheet sheet = sheets(StyleSheet) ?? throw new ReportDefinitionException(ReportText.Format("'{0}' stil sayfası yok.", StyleSheet));
        ReportDocument copy = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(this));
        copy.StoredVersion = StoredVersion;
        copy.StyleSheet = null; // birleştirildi: denetim bütün biçimleri görür
        foreach ((string name, ReportStyle style) in sheet.Styles)
            copy.Styles.TryAdd(name, style);
        return copy;
    }

    /// <summary>Satırları okuyan tanım (kaynak, parametreler, hesaplanmış alanlar, filtreler).</summary>
    public ReportDefinition ToDefinition() => new()
    {
        DataSource = DataSource,
        Title = Title,
        Parameters = Parameters,
        CalculatedFields = CalculatedFields,
        Filters = Filters,
        FilterExpression = FilterExpression,
    };

    /// <summary>Bütün bantlar (basılış sırasıyla değil; denetim için).</summary>
    [JsonIgnore]
    public IEnumerable<(string Name, ReportBand Band)> Bands => TopBands().SelectMany(b => WithSubBands(b.Name, b.Band));

    /// <summary>Bant ve alt bantları (<c>Detail.SubBands[0]</c> …), iç içe.</summary>
    private static IEnumerable<(string Name, ReportBand Band)> WithSubBands(string name, ReportBand band) =>
        new[] { (name, band) }.Concat(band.SubBands.SelectMany((sub, i) => WithSubBands($"{name}.SubBands[{i}]", sub)));

    private IEnumerable<(string Name, ReportBand Band)> TopBands()
    {
        if (ReportHeader is not null)
            yield return ("ReportHeader", ReportHeader);
        if (PageHeader is not null)
            yield return ("PageHeader", PageHeader);
        for (int i = 0; i < Groups.Count; i++)
        {
            if (Groups[i].Header is { } header)
                yield return ($"Groups[{i}].Header", header);
            if (Groups[i].Footer is { } footer)
                yield return ($"Groups[{i}].Footer", footer);
        }

        if (Detail is not null)
            yield return ("Detail", Detail);
        if (ReportFooter is not null)
            yield return ("ReportFooter", ReportFooter);
        if (PageFooter is not null)
            yield return ("PageFooter", PageFooter);
        if (NoData is not null)
            yield return ("NoData", NoData);
        if (TopMargin is not null)
            yield return ("TopMargin", TopMargin);
        if (BottomMargin is not null)
            yield return ("BottomMargin", BottomMargin);
        if (VerticalBands?.Header is { } verticalHeader)
            yield return ("VerticalBands.Header", verticalHeader);
        if (VerticalBands?.Detail is { } verticalDetail)
            yield return ("VerticalBands.Detail", verticalDetail);
        if (VerticalBands?.Total is { } verticalTotal)
            yield return ("VerticalBands.Total", verticalTotal);
    }
}

/// <summary>
/// Detay raporu: <see cref="Report"/> ilişkili satırların raporudur (kendi veri kaynağı, filtreleri, hesaplanmış alanları,
/// sıralaması, grupları, ReportHeader / Detail / ReportFooter / NoData bantları). Satırlar ana satıra
/// <see cref="ParentKey"/> = <see cref="ChildKey"/> ilişkisiyle bağlanır, ör. <c>[id]</c> = <c>[orderId]</c>.
/// Ana raporun parametreleri, biçimleri ve görüntüleri kullanılır; sayfa başlığı ve altlığı kullanılmaz.
/// </summary>
/// <remarks>Alt kaynak bir kez okunur ve anahtara göre dizinlenir (her ana satır için sorgu yok).</remarks>
public sealed record DetailReportBand
{
    public string? Name { get; init; }

    /// <summary>Ana satırdaki anahtar ifadesi (ör. <c>[id]</c>).</summary>
    public string? ParentKey { get; init; }

    /// <summary>Alt satırdaki anahtar ifadesi (ör. <c>[orderId]</c>).</summary>
    public string? ChildKey { get; init; }

    /// <summary>
    /// İç içe koleksiyon (DevExpress'teki DataMember): alt satırlar ana satırın bu alanından (ör. siparişin
    /// <c>lines</c> listesi; <see cref="ReportField.Items"/>). Verilirse anahtarlar ve detay raporunun veri kaynağı gerekmez.
    /// </summary>
    public string? DataMember { get; init; }

    /// <summary>Alt satır yokken de bantları basılsın mı (NoData bandı dahil).</summary>
    public bool PrintWhenEmpty { get; init; }

    /// <summary>Alt satırların raporu (<see cref="DataMember"/> yoksa <see cref="ReportDocument.DataSource"/> zorunlu).</summary>
    public ReportDocument Report { get; init; } = new();

    /// <summary>Çalışacak kopya: ana raporun parametreleri, (eksikse) biçimleri ve görüntüleri, sayfa ayarları eklenir.</summary>
    internal ReportDocument Prepare(ReportDocument master)
    {
        ReportDocument child = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(Report));
        child.Parameters = master.Parameters;
        child.Page = master.Page;
        foreach ((string name, ReportStyle style) in master.Styles)
            child.Styles.TryAdd(name, style);
        foreach ((string name, string image) in master.Images)
            child.Images.TryAdd(name, image);
        return child;
    }
}

/// <summary>
/// Filigran: sayfanın ortasında, döndürülmüş açık renkli metin (<c>TASLAK</c>, <c>{?durum}</c> şablonu) ve / veya görüntü.
/// Varsayılan içeriğin arkasında; Excel / CSV'ye alınmaz.
/// </summary>
public sealed record ReportWatermark
{
    /// <summary>Metin (şablon; sayfa bilgisi ve parametreler kullanılabilir).</summary>
    public string? Text { get; init; }

    public string Color { get; init; } = "#D9D9D9";

    /// <summary>Yazı boyutu (pt).</summary>
    public double FontSize { get; init; } = 64;

    public bool Bold { get; init; } = true;

    /// <summary>Açı (derece, saat yönünün tersine); 45 soldan sağa yükselen çapraz.</summary>
    public int Angle { get; init; } = 45;

    /// <summary>Görüntü: base64, <c>data:</c> metni ya da raporun görüntüsünün adı.</summary>
    public string? Image { get; init; }

    public ImageSizing ImageSizing { get; init; } = ImageSizing.Zoom;

    /// <summary>İçeriğin arkasında mı (kapalıysa üstünde).</summary>
    public bool ShowBehind { get; init; } = true;

    /// <summary>Basılacağı sayfalar: <c>1,3-5</c>; boşsa hepsi.</summary>
    public string? Pages { get; init; }

    /// <summary>Sayfa filigranda mı (<see cref="Pages"/>).</summary>
    internal bool OnPage(int number) => PageRanges.Contains(Pages, number);

    /// <summary>Sayfa listesi geçerli mi.</summary>
    internal bool PagesValid() => PageRanges.IsValid(Pages);
}

/// <summary>Sıralama anahtarı.</summary>
/// <param name="Expression">İfade (ör. <c>[orderDate]</c>).</param>
public sealed record ReportSortKey(string Expression)
{
    public bool Descending { get; init; }

    /// <summary>
    /// Yönü çalışırken belirleyen ifade (parametreyle sıralama): doğruysa azalan, ör. <c>?yon = 'Azalan'</c>. Verilirse
    /// <see cref="Descending"/> yerine geçer. Alanı parametreye bağlamak için ifade: <c>Iif(?sira = 'Ad', [name], [code])</c>.
    /// </summary>
    public string? DescendingExpression { get; init; }
}

[JsonConverter(typeof(JsonStringEnumConverter<PaperSize>))]
public enum PaperSize
{
    A4,
    A3,
    A5,
    Letter,
    Legal,

    /// <summary><see cref="ReportPage.Width"/> ve <see cref="ReportPage.Height"/> ile.</summary>
    Custom,
}

[JsonConverter(typeof(JsonStringEnumConverter<PageOrientation>))]
public enum PageOrientation
{
    Portrait,
    Landscape,
}

/// <summary>Önizlemede düzenleme seçenekleri.</summary>
public sealed record ReportEditOptions
{
    public bool Enabled { get; init; } = true;

    /// <summary>Alan kimliği (PDF alan adı; boşsa öğenin adı); her basılışta sıra numarası eklenir.</summary>
    public string? Id { get; init; }

    /// <summary>Onay kutularında grup: gruptan yalnızca biri işaretli olur (seçenek düğmesi).</summary>
    public string? GroupId { get; init; }

    /// <summary>Salt okunur (görünür ama değiştirilemez).</summary>
    public bool ReadOnly { get; init; }
}

/// <summary>Tasarımcıda gösterilen ölçü birimi (tanım her zaman milimetre).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ReportUnit>))]
public enum ReportUnit
{
    Millimeter,
    Centimeter,
    Inch,
    /// <summary>İnç'in yüzde biri (DevExpress'in varsayılanı).</summary>
    HundredthsOfAnInch,
    /// <summary>Milimetrenin onda biri.</summary>
    TenthsOfAMillimeter,
    Point,
    /// <summary>96 nokta / inç.</summary>
    Pixel,
}

/// <summary>Birim dönüşümleri (tasarımcı için): tanımdaki milimetre ↔ gösterilen birim.</summary>
public static class ReportUnits
{
    /// <summary>Bir birimin milimetre karşılığı.</summary>
    public static double Millimeters(ReportUnit unit) => unit switch
    {
        ReportUnit.Centimeter => 10,
        ReportUnit.Inch => 25.4,
        ReportUnit.HundredthsOfAnInch => 0.254,
        ReportUnit.TenthsOfAMillimeter => 0.1,
        ReportUnit.Point => 25.4 / 72,
        ReportUnit.Pixel => 25.4 / 96,
        _ => 1,
    };

    /// <summary>Milimetreyi birime çevirir.</summary>
    public static double FromMillimeters(double millimeters, ReportUnit unit) => millimeters / Millimeters(unit);

    /// <summary>Birimdeki değeri milimetreye çevirir.</summary>
    public static double ToMillimeters(double value, ReportUnit unit) => value * Millimeters(unit);
}

/// <summary>
/// Dikey bantlar: başlık sütunu (alan adları), her satır için bir sütun, toplam sütunu; genişlikler milimetre.
/// Öğeler bantların içinde alt alta konur (ör. her alan bir satır).
/// </summary>
public sealed record ReportVerticalBands
{
    /// <summary>Başlık sütunu (her şeridin solunda tekrarlanır).</summary>
    public ReportBand? Header { get; init; }

    /// <summary>Satır başına bir sütun.</summary>
    public ReportBand? Detail { get; init; }

    /// <summary>Son satırdan sonra toplam sütunu (bütün satırların toplamları).</summary>
    public ReportBand? Total { get; init; }

    public double HeaderWidth { get; init; } = 40;

    public double DetailWidth { get; init; } = 30;

    public double TotalWidth { get; init; } = 30;

    /// <summary>Bandın sütun genişliği (mm); dikey bant değilse <see langword="null"/>.</summary>
    internal double? WidthOf(ReportBand band) =>
        ReferenceEquals(band, Header) ? HeaderWidth : ReferenceEquals(band, Detail) ? DetailWidth : ReferenceEquals(band, Total) ? TotalWidth : null;
}

/// <summary>Sayfa ayarları (milimetre).</summary>
public sealed record ReportPage
{
    /// <summary>Sayfa rengi (#RRGGBB); boşsa beyaz.</summary>
    public string? Color { get; init; }

    public PaperSize Size { get; init; } = PaperSize.A4;

    public PageOrientation Orientation { get; init; } = PageOrientation.Portrait;

    /// <summary><see cref="PaperSize.Custom"/> için genişlik (mm).</summary>
    public double Width { get; init; }

    /// <summary><see cref="PaperSize.Custom"/> için yükseklik (mm).</summary>
    public double Height { get; init; }

    public double MarginLeft { get; init; } = 15;

    public double MarginTop { get; init; } = 15;

    public double MarginRight { get; init; } = 15;

    public double MarginBottom { get; init; } = 15;

    /// <summary>
    /// Rulo kağıt (DevExpress'teki RollPaper; fiş, termal yazıcı): sayfa yüksekliği içeriğe göre uzar, tek uzun sayfa basılır
    /// (en çok <see cref="RollPaperMaxLength"/>; aşarsa yeni sayfa). Yükseklik ayarı yok sayılır.
    /// </summary>
    public bool RollPaper { get; init; }

    /// <summary>Rulo kağıtta bir sayfanın en büyük uzunluğu (mm; varsayılan 5000).</summary>
    public double RollPaperMaxLength { get; init; } = 5000;

    /// <summary>Kağıdın boyutu (mm), yönlendirme uygulanmış.</summary>
    [JsonIgnore]
    public (double Width, double Height) PaperMillimeters
    {
        get
        {
            (double w, double h) = Size switch
            {
                PaperSize.A3 => (297d, 420d),
                PaperSize.A5 => (148d, 210d),
                PaperSize.Letter => (215.9, 279.4),
                PaperSize.Legal => (215.9, 355.6),
                PaperSize.Custom => (Width, Height),
                _ => (210d, 297d),
            };
            return Orientation == PageOrientation.Landscape ? (Math.Max(w, h), Math.Min(w, h)) : (Math.Min(w, h), Math.Max(w, h));
        }
    }

    /// <summary>Kenar boşlukları içindeki genişlik (mm).</summary>
    [JsonIgnore]
    public double ContentWidth => PaperMillimeters.Width - MarginLeft - MarginRight;
}

/// <summary>Grup: ifadenin değeri değişince başlık ve altlık basılır.</summary>
/// <param name="Expression">Gruplama ifadesi (ör. <c>[customer]</c>, <c>Year([orderDate])</c>).</param>
public sealed record ReportGroup(string Expression)
{
    /// <summary>
    /// Sıralamadan grupla (DevExpress'teki SortOrder None): satırların sırası korunur, art arda gelen eşit değerler bir
    /// grup olur (aynı değer ileride yeniden gelirse yeni grup).
    /// </summary>
    public bool Unsorted { get; init; }

    public bool Descending { get; init; }

    /// <summary>Yönü çalışırken belirleyen ifade (doğruysa azalan); bkz. <see cref="ReportSortKey.DescendingExpression"/>.</summary>
    public string? DescendingExpression { get; init; }

    /// <summary>
    /// Grupların sırası grubun toplamına göre (DevExpress'teki Sort Groups by summary), ör. <c>Sum([amount])</c>; boşsa
    /// grup ifadesine göre. Yön <see cref="SortDescending"/>; eşitlikte grup ifadesinin sırası korunur.
    /// </summary>
    public string? SortExpression { get; init; }

    public bool SortDescending { get; init; }

    /// <summary>İlk N grup basılır (sıralamadan sonra; ör. en çok satan 10 müşteri). Kalan gruplar rapor toplamlarına da girmez.</summary>
    public int? Top { get; init; }

    public ReportBand? Header { get; init; }

    public ReportBand? Footer { get; init; }

    /// <summary>Grubu bölmemeye çalış: sığmıyorsa yeni sayfada başlat (sayfadan büyükse bölünür).</summary>
    public bool KeepTogether { get; init; }

    /// <summary>Her grup yeni sayfada başlar (ilk grup hariç).</summary>
    public bool PageBreakBefore { get; init; }

    /// <summary>Grup sayfaya taşarsa başlık yeni sayfada tekrar basılır.</summary>
    public bool RepeatHeader { get; init; } = true;

    /// <summary>
    /// Altlık son detay satırıyla aynı sayfada (DevExpress'teki GroupFooter GroupUnion = WithLastDetail): altlık sığmıyorsa son
    /// satır da yeni sayfaya geçer, altlık sayfada yalnız kalmaz. Başlık zaten ilk satırla birlikte basılır.
    /// </summary>
    public bool FooterWithLastDetail { get; init; }
}

/// <summary>Bant: öğeleri içeren yatay şerit.</summary>
public sealed record ReportBand
{
    /// <summary>Tasarım yüksekliği (mm).</summary>
    public double Height { get; init; } = 10;

    /// <summary>Öğeler büyüyünce bant da büyür.</summary>
    public bool CanGrow { get; init; } = true;

    /// <summary>Öğeler küçülünce (boş metin) bant da küçülür.</summary>
    public bool CanShrink { get; init; }

    /// <summary>
    /// Açıksa (varsayılan) bant bölünmez: sığmıyorsa sonraki sayfaya geçer. Kapalıysa sayfa sonunda bölünür (FastReport'taki
    /// CanBreak): metin satırlardan, arka plan ve çerçeve ikiye kesilir. Sayfadan uzun bant her durumda bölünür.
    /// </summary>
    public bool KeepTogether { get; init; } = true;

    public bool PageBreakBefore { get; init; }

    public bool PageBreakAfter { get; init; }

    /// <summary>Görünürlük ifadesi (ör. <c>[discount] &gt; 0</c>); boşsa her zaman.</summary>
    public string? Visible { get; init; }

    /// <summary>Sayfa başlığı / altlığı ilk sayfada basılsın mı.</summary>
    public bool PrintOnFirstPage { get; init; } = true;

    /// <summary>Sayfa başlığı / altlığı son sayfada basılsın mı.</summary>
    public bool PrintOnLastPage { get; init; } = true;

    /// <summary>Arka plan rengi (#RRGGBB).</summary>
    public string? Background { get; init; }

    /// <summary>Bandın adlı biçimi: yazı özellikleri (boyut, kalın, italik, renk, aile) öğelerine miras kalır.</summary>
    public string? Style { get; init; }

    /// <summary>Bandın çevresinde kenarlık (pt); 0 yok.</summary>
    public double BorderWidth { get; init; }

    public string? BorderColor { get; init; }

    public LineDash BorderDash { get; init; }

    /// <summary>
    /// Alt bantlar (DevExpress'teki SubBand): bandın hemen altında, aynı satırla basılır; her birinin görünürlüğü ve
    /// yüksekliği kendinin. Bantla birlikte tek parça yerleşir.
    /// </summary>
    public List<ReportBand> SubBands { get; init; } = [];

    /// <summary>
    /// Özellik ifadeleri (DevExpress'teki Expression Bindings): biçim özelliği → satıra göre hesaplanan ifade, ör.
    /// <c>"Color": "Iif([amount] &lt; 0, 'Red', 'Black')"</c>. Anahtarlar: FontSize, Bold, Italic, Color, Background (Fill),
    /// Align, VerticalAlign, BorderWidth, BorderColor, BorderSides, Padding, FontFamily, Style (adlı biçim seçer).
    /// Renkler #RRGGBB, #RGB, rgb(r, g, b) ya da CSS adı olabilir. İfade kurallardan ve sabit değerlerden önce gelir;
    /// boş (null) sonuç o özelliği değiştirmez.
    /// Bantta yalnızca Background (Fill) kullanılır.
    /// </summary>
    public Dictionary<string, string> Bindings { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Tek satırların adlı biçimi (DevExpress'teki OddStyle; detay bandında <c>RowNumber()</c> tekse). Bandın arka planına
    /// ve metin öğelerine uygulanır: öğenin kendi değeri ve kuralları önce gelir, öğenin adlı biçimi sonra.
    /// </summary>
    public string? OddStyle { get; init; }

    /// <summary>Çift satırların adlı biçimi (DevExpress'teki EvenStyle); bkz. <see cref="OddStyle"/>.</summary>
    public string? EvenStyle { get; init; }

    /// <summary>Bandın biçimlendirme kuralları: koşul tutarsa biçimin arka planı bandın arka planı olur.</summary>
    public List<FormattingRule> Rules { get; init; } = [];

    /// <summary>
    /// Çok sütunlu detay (DevExpress'teki MultiColumn; etiket, kartvizit): detay bandı bu kadar sütuna dizilir. Yalnızca
    /// detay bandında; öğeler sütun genişliğine göre yerleştirilir. Alt raporda (sayfa yok) her zaman soldan sağa dizilir;
    /// detay raporunda ana raporla birlikte sayfalanır. 1: tek sütun.
    /// </summary>
    public int ColumnCount { get; init; } = 1;

    /// <summary>Sütun genişliği (mm); boşsa sayfa genişliği sütunlara bölünür (aradaki boşluklar çıkarılarak).</summary>
    public double? ColumnWidth { get; init; }

    /// <summary>Sütunlar arası boşluk (mm).</summary>
    public double ColumnSpacing { get; init; }

    /// <summary>
    /// Boş alanı doldur (DevExpress'teki FillEmptySpace; yalnızca detay bandında): raporun son detay satırından sonra,
    /// rapor altlığına (ya da sayfa sonuna) kadar kalan yer boş detay bantlarıyla doldurulur (fatura çizelgesi).
    /// </summary>
    public bool FillEmptySpace { get; init; }

    /// <summary>
    /// Açılır / kapanır (DevExpress'teki DrillDownControl): bir grup başlığındaki öğenin adı. Görüntüleyicide o öğeye
    /// tıklanınca bu bant (detay ya da daha içteki grubun başlığı / altlığı) o grup için açılır ya da kapanır.
    /// </summary>
    public string? DrillDownControl { get; init; }

    /// <summary>Açılır bant başta açık mı (varsayılan kapalı).</summary>
    public bool DrillDownExpanded { get; init; }

    /// <summary>Diziliş: soldan sağa sonra aşağı (etiket) ya da yukarıdan aşağı sonra sağa (sayfa dolunca sonraki sütun).</summary>
    public ColumnDirection ColumnDirection { get; init; }

    public List<ReportItem> Items { get; init; } = [];
}

[JsonConverter(typeof(JsonStringEnumConverter<ColumnDirection>))]
public enum ColumnDirection
{
    /// <summary>Satır satır: sütunlar soldan sağa dolar, sonra alt satıra geçilir.</summary>
    AcrossThenDown,

    /// <summary>Sütun sütun: sütun sayfanın sonuna kadar dolar, sonra sonraki sütunun başına geçilir.</summary>
    DownThenAcross,
}

[JsonConverter(typeof(JsonStringEnumConverter<TextAlign>))]
public enum TextAlign
{
    Left,
    Center,
    Right,
}

[JsonConverter(typeof(JsonStringEnumConverter<VerticalAlign>))]
public enum VerticalAlign
{
    Top,
    Middle,
    Bottom,
}

/// <summary>Biçim. Öğedeki değer biçimdekini, biçimdeki varsayılanı geçer.</summary>
public sealed record ReportStyle
{
    /// <summary>Yazı boyutu (pt).</summary>
    public double? FontSize { get; init; }

    public bool? Bold { get; init; }

    public bool? Italic { get; init; }

    /// <summary>Yazı rengi (#RRGGBB).</summary>
    public string? Color { get; init; }

    /// <summary>Arka plan (#RRGGBB).</summary>
    public string? Background { get; init; }

    public TextAlign? Align { get; init; }

    public VerticalAlign? VerticalAlign { get; init; }

    /// <summary>Kenarlık kalınlığı (pt); 0 yok.</summary>
    public double? BorderWidth { get; init; }

    public string? BorderColor { get; init; }

    /// <summary>Kenarlık hangi kenarlarda: <c>All</c>, ya da <c>Top,Bottom</c> gibi.</summary>
    public string? BorderSides { get; init; }

    /// <summary>İç boşluk (mm).</summary>
    public double? Padding { get; init; }

    /// <summary>Yazı tipi ailesi (<see cref="ReportFontCollection"/>).</summary>
    public string? FontFamily { get; init; }

    /// <summary>Görünürlük: kuralla uygulanınca <c>false</c> öğeyi ya da bandı gizler.</summary>
    public bool? Visible { get; init; }
}

/// <summary>Bant öğesi (konum bandın sol üst köşesine göre, mm).</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(TextItem), "text")]
[JsonDerivedType(typeof(LineItem), "line")]
[JsonDerivedType(typeof(RectangleItem), "rectangle")]
[JsonDerivedType(typeof(MatrixItem), "matrix")]
[JsonDerivedType(typeof(TableItem), "table")]
[JsonDerivedType(typeof(SubreportItem), "subreport")]
[JsonDerivedType(typeof(ChartItem), "chart")]
[JsonDerivedType(typeof(ImageItem), "image")]
[JsonDerivedType(typeof(CheckBoxItem), "checkbox")]
[JsonDerivedType(typeof(PageInfoItem), "pageinfo")]
[JsonDerivedType(typeof(PageBreakItem), "pagebreak")]
[JsonDerivedType(typeof(BarcodeItem), "barcode")]
[JsonDerivedType(typeof(PanelItem), "panel")]
[JsonDerivedType(typeof(SparklineItem), "sparkline")]
[JsonDerivedType(typeof(GaugeItem), "gauge")]
[JsonDerivedType(typeof(ShapeItem), "shape")]
[JsonDerivedType(typeof(CharacterCombItem), "comb")]
[JsonDerivedType(typeof(TableOfContentsItem), "toc")]
[JsonDerivedType(typeof(RichTextItem), "richtext")]
[JsonDerivedType(typeof(PdfContentItem), "pdf")]
public abstract record ReportItem
{
    public string? Name { get; init; }

    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; } = 30;

    public double Height { get; init; } = 6;

    /// <summary>Görünürlük ifadesi; boşsa her zaman.</summary>
    public string? Visible { get; init; }

    /// <summary>
    /// Dikey çapa (DevExpress'teki AnchorVertical): bant büyüyünce <see cref="VerticalAnchor.Bottom"/> öğeyi aşağı kaydırır
    /// (bandın altına yapışık kalır), <see cref="VerticalAnchor.Both"/> öğeyi uzatır (ör. yan çizgi, çerçeve).
    /// </summary>
    public VerticalAnchor AnchorVertical { get; init; }

    /// <summary>
    /// Dışa aktarılır mı (DevExpress'teki CanPublish): false ise öğe görüntüleyicide görünür, PDF / Excel / Word / CSV / HTML'e
    /// yazılmaz (ör. "Ayrıntı" bağlantısı, ekran notu).
    /// </summary>
    public bool CanPublish { get; init; } = true;

    /// <summary>Adlı biçim (<see cref="ReportDocument.Styles"/>).</summary>
    public string? Style { get; init; }

    /// <summary>
    /// Biçim önceliği (DevExpress'teki StylePriority): true ise adlı biçimin (ve tek / çift satır biçiminin) değerleri öğenin
    /// kendi değerlerinin önüne geçer; varsayılan öğenin değeri önce. Kurallar ve ifadeler her zaman en önde.
    /// </summary>
    public bool StyleFirst { get; init; }

    /// <summary>
    /// Erişilebilir açıklama (DevExpress'teki AccessibleDescription): resmin alt metni, ekran okuyucunun okuyacağı ad. HTML'de
    /// <c>alt</c> / <c>aria-label</c>, etiketli PDF'te yapı öğesinin alternatif metni.
    /// </summary>
    public string? AccessibleDescription { get; init; }

    /// <summary>Kural sayfasından adıyla kurallar (<see cref="ReportDocument.RuleSheet"/>); öğenin kendi kurallarından sonra uygulanır.</summary>
    public List<string> RuleNames { get; init; } = [];

    /// <summary>
    /// Biçimlendirme kuralları (DevExpress'teki Formatting Rules): koşulu doğru olan kuralın biçimi öğenin kendi
    /// değerlerinin önüne geçer; birden çok kural tutarsa sonraki öncekini ezer. Metin öğelerinde uygulanır; tablo satırı ve
    /// hücresinin kendi kuralları vardır (<see cref="TableRow.Rules"/>, <see cref="TableCell.Rules"/>).
    /// Tek/çift satır: <c>RowNumber() % 2 = 0</c>.
    /// </summary>
    public List<FormattingRule> Rules { get; init; } = [];

    /// <summary>
    /// Özellik ifadeleri (DevExpress'teki Expression Bindings): biçim özelliği → satıra göre hesaplanan ifade, ör.
    /// <c>"Color": "Iif([amount] &lt; 0, 'Red', 'Black')"</c>. Anahtarlar: FontSize, Bold, Italic, Color, Background (Fill),
    /// Align, VerticalAlign, BorderWidth, BorderColor, BorderSides, Padding, FontFamily, Style (adlı biçim seçer).
    /// Renkler #RRGGBB, #RGB, rgb(r, g, b) ya da CSS adı olabilir. İfade kurallardan ve sabit değerlerden önce gelir;
    /// boş (null) sonuç o özelliği değiştirmez.
    /// Çizgide Color ve BorderWidth (kalınlık), dikdörtgende Background (Fill), BorderColor ve BorderWidth kullanılır.
    /// </summary>
    public Dictionary<string, string> Bindings { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Yer imi (DevExpress'teki Bookmark) şablonu, ör. <c>{[customer]}</c>: belge haritasında görünen metin. PDF'te anahat
    /// (outline), HTML'de içindekiler, görüntüleyicide atlama olur. Boş sonuç yer imi üretmez.
    /// </summary>
    public string? Bookmark { get; init; }

    /// <summary>
    /// Yer iminin düzeyi (0 en dış). Boşsa bandından: grup başlığı / altlığı grubun düzeyi, detay bandı grup sayısı, diğer
    /// bantlar 0. Bir yer imi kendinden önceki daha düşük düzeyli yer iminin altına girer.
    /// </summary>
    public int? BookmarkLevel { get; init; }

    /// <summary>
    /// Bağlantı (DevExpress'teki NavigateUrl) şablonu: <c>https://…</c>, <c>mailto:…</c>, <c>tel:…</c>, göreli adres ya da
    /// <c>#ad</c> (<see cref="Anchor"/> ile adlandırılmış öğeye atlar). Başka şemalar (javascript: gibi) yok sayılır.
    /// </summary>
    public string? Url { get; init; }

    /// <summary>Çapa adı şablonu: <c>#ad</c> bağlantılarının hedefi (ör. <c>musteri-{[id]}</c>).</summary>
    public string? Anchor { get; init; }

    /// <summary>
    /// Ayrıntı raporu (drill-through): tıklanınca başka rapor, satırdan hesaplanan parametrelerle açılır. Görüntüleyicide ve
    /// HTML'de (<c>data-report</c>) çalışır; PDF'te bağlantı yoktur. <see cref="Url"/> ile birlikte verilirse bu kazanır.
    /// </summary>
    public ReportDrillThrough? DrillThrough { get; init; }
}

/// <summary>Ayrıntı raporuna geçiş: açılacak rapor ve parametreleri.</summary>
public sealed record ReportDrillThrough
{
    /// <summary>Açılacak raporun adı.</summary>
    public string Report { get; init; } = string.Empty;

    /// <summary>Parametre adı → ifade (ana raporun satırından; ör. <c>"customerId": "[id]"</c>).</summary>
    public Dictionary<string, string> Parameters { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Biçimlendirme kuralı: <see cref="Condition"/> doğruysa <see cref="Style"/> uygulanır.</summary>
public sealed record FormattingRule
{
    /// <summary>Koşul (ifade; toplama fonksiyonları ve <c>RowNumber()</c> kullanılabilir): <c>[amount] &gt; 1000</c>.</summary>
    public string Condition { get; init; } = string.Empty;

    /// <summary>Uygulanacak adlı biçim (<see cref="ReportDocument.Styles"/>); <see cref="Visible"/> verilmişse boş olabilir.</summary>
    public string Style { get; init; } = string.Empty;

    /// <summary>
    /// Koşul doğruysa görünürlük (DevExpress'teki Formatting.Visible): <c>false</c> öğeyi (bantta bandı) gizler, <c>true</c>
    /// gizleyen önceki kuralı geri alır. Biçimin <see cref="ReportStyle.Visible"/>'ının önüne geçer.
    /// </summary>
    public bool? Visible { get; init; }
}

/// <summary>
/// Metin. <see cref="Text"/> sabit metin ve süslü parantez içinde ifadeler içerir:
/// <c>Müşteri: {[customer]}</c>, <c>{Sum([amount])}</c>, <c>Sayfa {PageNumber()} / {TotalPages()}</c> (<c>{{</c> = <c>{</c>).
/// </summary>
public sealed record TextItem : ReportItem
{
    public string Text { get; init; } = string.Empty;

    /// <summary>
    /// Önizlemede düzenleme (DevExpress'teki EditOptions): görüntüleyicide değiştirilebilir, PDF'te form alanı (AcroForms) olur;
    /// dışa aktarırken düzenlenen değer basılır.
    /// </summary>
    public ReportEditOptions? EditOptions { get; init; }

    /// <summary>
    /// Excel hücre sayı biçimi (DevExpress'teki XlsxFormatString), ör. <c>#,##0.00 "₺"</c>, <c>dd.mm.yyyy</c>; sayı ya da tarih
    /// olan hücrede kullanılır. Boşsa metnin biçiminden çıkarılır.
    /// </summary>
    public string? XlsxFormat { get; init; }

    /// <summary>Altı çizili.</summary>
    public bool Underline { get; init; }

    /// <summary>Üstü çizili.</summary>
    public bool Strikeout { get; init; }

    /// <summary>Kenarlık çizgisinin biçimi.</summary>
    public LineDash BorderDash { get; init; }

    /// <summary>
    /// Etkileşimli sıralama (DevExpress'teki InteractiveSorting): görüntüleyicide başlığa tıklanınca detay bu ifadeyle
    /// (yeniden tıklanınca azalan) sıralanır, ör. <c>[amount]</c>.
    /// </summary>
    public string? SortField { get; init; }

    /// <summary>İfade değerlerinin biçimi (.NET biçim dizesi: <c>N2</c>, <c>C2</c>, <c>d</c>).</summary>
    public string? Format { get; init; }

    /// <summary>Metin sığmazsa öğe (ve bant) aşağı doğru büyür.</summary>
    public bool CanGrow { get; init; } = true;

    /// <summary>Boşsa öğe küçülür (bant <see cref="ReportBand.CanShrink"/> ise).</summary>
    public bool CanShrink { get; init; }

    /// <summary>Satır kaydırma; kapalıysa tek satır, taşan kısım kesilir.</summary>
    public bool WordWrap { get; init; } = true;

    /// <summary>İfadenin değeri boşsa (null) yerine yazılacak metin (DevExpress'teki NullValueText), ör. <c>-</c>.</summary>
    public string? NullValueText { get; init; }

    /// <summary>Döndürme (derece, saat yönünün tersine): 0, 90 (aşağıdan yukarı), 180, 270 (yukarıdan aşağı). 90 ve 270'te öğe büyümez.</summary>
    public int Angle { get; init; }

    /// <summary>Sığmayan metnin sonu: <see cref="TextTrimming.Ellipsis"/> son görünen satırı "…" ile bitirir (büyümeyen öğede).</summary>
    public TextTrimming Trimming { get; init; }

    /// <summary>Detayda art arda aynı değerler (DevExpress'teki ProcessDuplicatesMode); karşılaştırma basılan metinle, grup içinde.</summary>
    public DuplicateMode ProcessDuplicates { get; init; }

    /// <summary>Yazı tipi ailesi; boşsa biçimin, o da boşsa raporun (<see cref="ReportDocument.Font"/>).</summary>
    public string? FontFamily { get; init; }

    public double? FontSize { get; init; }

    public bool? Bold { get; init; }

    public bool? Italic { get; init; }

    public string? Color { get; init; }

    public string? Background { get; init; }

    public TextAlign? Align { get; init; }

    public VerticalAlign? VerticalAlign { get; init; }

    public double? BorderWidth { get; init; }

    public string? BorderColor { get; init; }

    public string? BorderSides { get; init; }

    public double? Padding { get; init; }
}

/// <summary>Çizgi: (X, Y) noktasından (X + Width, Y + Height) noktasına (yatay çizgi için Height = 0).</summary>
public sealed record LineItem : ReportItem
{
    public string Color { get; init; } = "#000000";

    /// <summary>Kalınlık (pt).</summary>
    public double Thickness { get; init; } = 0.5;

    /// <summary>Çizgi biçimi (DevExpress'teki LineStyle / BorderDashStyle).</summary>
    public LineDash Dash { get; init; }
}

/// <summary>Çapraz bant öğesinin türü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<CrossBandKind>))]
public enum CrossBandKind
{
    Line,
    Box,
}

/// <summary>
/// Çapraz bant çizgisi / kutusu: <see cref="StartBand"/>'ın her örneğinden sonraki <see cref="EndBand"/> örneğine kadar.
/// Bant adları <see cref="ReportDocument.Bands"/>'teki gibi: <c>ReportHeader</c>, <c>Groups[0].Header</c>, <c>Detail</c>,
/// <c>Groups[0].Footer</c>, <c>ReportFooter</c>.
/// </summary>
public sealed record CrossBandItem
{
    public CrossBandKind Kind { get; init; } = CrossBandKind.Line;

    public string StartBand { get; init; } = "ReportHeader";

    public string EndBand { get; init; } = "ReportFooter";

    /// <summary>Soldan konum (mm).</summary>
    public double X { get; init; }

    /// <summary>Kutunun genişliği (mm; çizgide kullanılmaz).</summary>
    public double Width { get; init; } = 20;

    /// <summary>Başlangıç bandının üstünden uzaklık (mm).</summary>
    public double StartOffset { get; init; }

    /// <summary>Bitiş bandının üstünden uzaklık (mm); boşsa bandın altı.</summary>
    public double? EndOffset { get; init; }

    public string Color { get; init; } = "#000000";

    /// <summary>Kalınlık (pt).</summary>
    public double Thickness { get; init; } = 0.5;

    public LineDash Dash { get; init; }
}

/// <summary>Dikey çapa.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<VerticalAnchor>))]
public enum VerticalAnchor
{
    None,
    Top,
    Bottom,
    Both,
}

/// <summary>Çizgi ve kenarlık biçimi.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LineDash>))]
public enum LineDash
{
    Solid,
    Dash,
    Dot,
    DashDot,
}

/// <summary>Şeklin türü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ShapeKind>))]
public enum ShapeKind
{
    Ellipse,
    RoundedRectangle,
    Triangle,
    Diamond,

    /// <summary>Düzgün çokgen (<see cref="ShapeItem.Sides"/> kenar).</summary>
    Polygon,

    /// <summary>Yıldız (<see cref="ShapeItem.Sides"/> köşe).</summary>
    Star,

    /// <summary>Sağa ok (<see cref="ShapeItem.Angle"/> ile döndürülür).</summary>
    Arrow,
    Cross,
}

/// <summary>
/// Şekil (DevExpress'teki XRShape): elips, yuvarlak köşeli dikdörtgen, üçgen, eşkenar dörtgen, çokgen, yıldız, ok, artı.
/// Kutuya sığdırılır; <see cref="Angle"/> derece (saat yönünün tersine) döndürür.
/// </summary>
public sealed record ShapeItem : ReportItem
{
    public ShapeKind Kind { get; init; } = ShapeKind.Ellipse;

    public string? Fill { get; init; }

    public string? BorderColor { get; init; } = "#000000";

    /// <summary>Kenarlık kalınlığı (pt); 0 yok.</summary>
    public double BorderWidth { get; init; } = 0.5;

    public LineDash Dash { get; init; }

    /// <summary>Çokgenin kenar, yıldızın köşe sayısı (3-24).</summary>
    public int Sides { get; init; } = 5;

    /// <summary>Yuvarlak köşe yarıçapı (mm).</summary>
    public double Radius { get; init; } = 3;

    /// <summary>Döndürme (derece, saat yönünün tersine).</summary>
    public int Angle { get; init; }
}

/// <summary>
/// Zengin metin (DevExpress'teki XRRichText / AllowMarkupText): <see cref="Text"/> şablondur (<c>{[notlar]}</c> gibi ifadeler
/// çalıştırılır); sonuç <c>{\rtf</c> ile başlıyorsa RTF, değilse işaretleme (<c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c>,
/// <c>&lt;s&gt;</c>, <c>&lt;color=#RRGGBB&gt;</c>, <c>&lt;size=10&gt;</c>, <c>&lt;br&gt;</c>). Kelimeler genişliğe sarılır; öğe
/// içerik kadar uzar.
/// </summary>
public sealed record RichTextItem : ReportItem
{
    public string Text { get; init; } = string.Empty;

    public double? FontSize { get; init; }

    public string? Color { get; init; }

    public string? FontFamily { get; init; }

    public TextAlign? Align { get; init; }

    /// <summary>Metnin kendisi RTF (<c>{\rtf</c> ile başlar): şablon olarak çalıştırılmaz (RTF'nin süslü parantezleri ifade değildir).</summary>
    [JsonIgnore]
    public bool IsLiteralRtf => Text.TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal);
}

/// <summary>
/// İçindekiler (DevExpress'teki XRTableOfContents): raporun yer imleri (<see cref="ReportItem.Bookmark"/>) sayfa
/// numaralarıyla, düzeye göre girintili, aralarında doldurma karakteriyle. Genellikle rapor başlığına konur; öğe
/// içerik kadar uzar (sayfalara bölünebilir). Rapor yer imleri sayfalara göre üç geçişte hesaplanır.
/// </summary>
public sealed record TableOfContentsItem : ReportItem
{
    /// <summary>Başlık (boşsa yok).</summary>
    public string? Title { get; init; }

    public double TitleFontSize { get; init; } = 14;

    public double FontSize { get; init; } = 9;

    /// <summary>Düzey başına girinti (mm).</summary>
    public double LevelIndent { get; init; } = 5;

    /// <summary>Metinle sayfa numarası arasındaki doldurma karakteri (boşsa yok).</summary>
    public string? Leader { get; init; } = ".";

    /// <summary>Gösterilecek en derin düzey (0 en dış).</summary>
    public int MaxLevel { get; init; } = 9;

    /// <summary>En dış düzey kalın.</summary>
    public bool BoldTopLevel { get; init; } = true;

    public string? Color { get; init; }

    public string? FontFamily { get; init; }
}

/// <summary>
/// Karakter tarağı (DevExpress'teki XRCharacterComb): her karakter ayrı kutuda (form alanları: T.C. no, IBAN, posta
/// kodu). Kutular soldan sağa, sığmazsa alt satıra; sığmayan karakterler atılır.
/// </summary>
public sealed record CharacterCombItem : ReportItem
{
    /// <summary>Metin şablonu (ör. <c>{[taxNumber]}</c>).</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Kutu genişliği (mm).</summary>
    public double CellWidth { get; init; } = 5;

    /// <summary>Kutu yüksekliği (mm).</summary>
    public double CellHeight { get; init; } = 6;

    /// <summary>Kutular arası boşluk (mm).</summary>
    public double Spacing { get; init; }

    public double? FontSize { get; init; }

    public bool? Bold { get; init; }

    public string? Color { get; init; }

    public string? BorderColor { get; init; } = "#000000";

    /// <summary>Kutu kenarlığı (pt); 0 yok.</summary>
    public double BorderWidth { get; init; } = 0.5;

    public string? FontFamily { get; init; }
}

/// <summary>Dikdörtgen (dolgu ve kenarlık).</summary>
public sealed record RectangleItem : ReportItem
{
    public string? Fill { get; init; }

    public string? BorderColor { get; init; } = "#000000";

    /// <summary>Kenarlık kalınlığı (pt); 0 yok.</summary>
    public double BorderWidth { get; init; } = 0.5;

    public LineDash Dash { get; init; }
}

/// <summary>
/// Çapraz tablo (FastReport'taki Matrix): bandın satırları satır ve sütun gruplarına göre özetlenir; ara ve genel
/// toplamlar dahil. Hesabı pivot motoru yapar (<see cref="ReportEngine"/>), yani tanım <see cref="ReportDefinition"/>'daki
/// gruplar ve değerlerle aynıdır. Bandın satırları: grup altlığında grubun satırları, rapor başlığı/altlığında hepsi.
/// </summary>
/// <remarks>
/// Tablo aşağı doğru büyür (bant <see cref="ReportBand.CanGrow"/>); sayfaya sığmazsa satır aralarından bölünür
/// (<see cref="ReportBand.KeepTogether"/> kapalıysa ya da tablo sayfadan uzunsa). Sütunlar öğenin genişliğine sığmazsa
/// genişlikler orantılı daraltılır.
/// </remarks>
public sealed record MatrixItem : ReportItem
{
    /// <summary>Satır grupları (dıştan içe).</summary>
    public List<ReportDimension> Rows { get; init; } = [];

    /// <summary>Sütun grupları (dıştan içe).</summary>
    public List<ReportDimension> Columns { get; init; } = [];

    /// <summary>Değerler (boşsa satır sayısı).</summary>
    public List<ReportMeasure> Measures { get; init; } = [];

    public bool ShowSubtotals { get; init; } = true;

    public bool ShowRowGrandTotal { get; init; } = true;

    public bool ShowColumnGrandTotal { get; init; } = true;

    /// <summary>Satır başlığı sütunlarının genişliği (mm, her satır grubu için bir sütun).</summary>
    public double RowHeaderWidth { get; init; } = 35;

    /// <summary>Değer sütunlarının genişliği (mm).</summary>
    public double ColumnWidth { get; init; } = 22;

    /// <summary>Yazı boyutu (pt).</summary>
    public double FontSize { get; init; } = 8;

    /// <summary>Başlık hücrelerinin arka planı.</summary>
    public string? HeaderBackground { get; init; } = "#F2F2F2";

    /// <summary>Genel toplam satırının arka planı.</summary>
    public string? TotalBackground { get; init; } = "#E7E6E6";

    public string BorderColor { get; init; } = "#BFBFBF";

    /// <summary>Hücre kenarlığı (pt); 0 yok.</summary>
    public double BorderWidth { get; init; } = 0.5;

    /// <summary>Pivot motorunun tanımı (gruplar, değerler, toplamlar).</summary>
    public ReportDefinition ToDefinition() => new()
    {
        Rows = Rows,
        Columns = Columns,
        Measures = Measures,
        ShowSubtotals = ShowSubtotals,
        ShowRowGrandTotal = ShowRowGrandTotal,
        ShowColumnGrandTotal = ShowColumnGrandTotal,
    };
}

/// <summary>
/// Tablo (FastReport'taki Table): sabit sütunlar ve satırlar, hücrelerde metin şablonu (<see cref="TextItem.Text"/> gibi).
/// Satırlar hücrelerin metnine göre büyür. <see cref="TableRow.Repeat"/> satırı bandın her satırı için tekrarlanır
/// (ör. grup altlığında grubun kalemleri); <see cref="TableRow.Header"/> satırları tablo sayfalara bölününce her
/// sayfada tekrar basılır.
/// </summary>
public sealed record TableItem : ReportItem
{
    /// <summary>Sütun genişlikleri (mm). Toplamı öğeden genişse orantılı daraltılır; boşsa sütunlar eşit bölünür.</summary>
    public List<double> Columns { get; init; } = [];

    public List<TableRow> Rows { get; init; } = [];

    /// <summary>Yazı boyutu (pt).</summary>
    public double FontSize { get; init; } = 9;

    /// <summary>Yazı tipi ailesi; boşsa raporun (<see cref="ReportDocument.Font"/>).</summary>
    public string? FontFamily { get; init; }

    public string BorderColor { get; init; } = "#000000";

    /// <summary>Hücre kenarlığı (pt); 0 yok.</summary>
    public double BorderWidth { get; init; } = 0.5;

    /// <summary>Hücre iç boşluğu (mm).</summary>
    public double Padding { get; init; } = 1;
}

/// <summary>Tablo satırı.</summary>
public sealed record TableRow
{
    /// <summary>En az yükseklik (mm); hücrelerin metni sığmazsa satır büyür.</summary>
    public double Height { get; init; } = 6;

    /// <summary>Başlık satırı: tablo bölününce yeni sayfada tekrar basılır (tablonun başındaki satırlar).</summary>
    public bool Header { get; init; }

    /// <summary>Bandın her satırı için bir kez basılır (toplama fonksiyonları yine bandın bütün satırları üzerinde).</summary>
    public bool Repeat { get; init; }

    public string? Background { get; init; }

    public bool? Bold { get; init; }

    /// <summary>Tekrarlanan satırda tek satırların adlı biçimi (Background, Bold, Italic, Color, Align kullanılır).</summary>
    public string? OddStyle { get; init; }

    /// <summary>Tekrarlanan satırda çift satırların adlı biçimi.</summary>
    public string? EvenStyle { get; init; }

    /// <summary>
    /// Satırın biçimlendirme kuralları (koşul satırın verisiyle; tekrarlanan satırda <c>RowNumber()</c> tablodaki sırası).
    /// Satırın sabit değerlerini ve tek/çift biçimini ezer.
    /// </summary>
    public List<FormattingRule> Rules { get; init; } = [];

    /// <summary>Satırın özellik ifadeleri (Background, Bold, Italic, Color, Align); hücreninkiler bunları ezer.</summary>
    public Dictionary<string, string> Bindings { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public List<TableCell> Cells { get; init; } = [];
}

/// <summary>Tablo hücresi.</summary>
public sealed record TableCell
{
    /// <summary>Metin şablonu: <c>{[product]}</c>, <c>Toplam: {Sum([amount])}</c>.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>İfade değerlerinin biçimi (.NET biçim dizesi).</summary>
    public string? Format { get; init; }

    /// <summary>Kaç sütun kaplar.</summary>
    public int ColSpan { get; init; } = 1;

    public TextAlign? Align { get; init; }

    public bool? Bold { get; init; }

    public string? Color { get; init; }

    public string? Background { get; init; }

    public bool WordWrap { get; init; } = true;

    /// <summary>
    /// Kaç satır kaplar: hücre alttaki satırlarda da aynı sütunları tutar (o satırların hücreleri yanındaki sütunlardan
    /// başlar); yüksekliği kapladığı satırların toplamıdır.
    /// </summary>
    public int RowSpan { get; init; } = 1;

    /// <summary>Hücrenin biçimlendirme kuralları: hücrenin sabit değerlerini ve satırın bütün biçimlerini ezer.</summary>
    public List<FormattingRule> Rules { get; init; } = [];

    /// <summary>Hücrenin özellik ifadeleri (Background, Bold, Italic, Color, Align), ör. <c>"Background": "Iif([stock] = 0, 'MistyRose', null)"</c>.</summary>
    public Dictionary<string, string> Bindings { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>
/// Alt rapor (FastReport'taki Subreport): ana raporun bandında başka bir rapor basılır; ör. siparişin altında kalemleri.
/// Alt raporun kendi veri kaynağı, filtreleri, grupları ve bantları vardır; sayfa ayarları, sayfa başlığı ve altlığı
/// kullanılmaz (öğenin genişliğinde akar). Ana satırla bağ parametrelerle kurulur: alt raporun parametresi ana raporun
/// ifadesinden doldurulur (<c>"siparisId": "[id]"</c>) ve alt rapordaki parametreli filtre satırları süzer.
/// </summary>
/// <remarks>
/// Alt rapor sayfa sonunda bandın parçası olarak bölünür. İçinde sayfa bilgisi (<c>PageNumber()</c>) kullanılamaz.
/// Alt raporun veri kaynağı bir kez okunur, ana satırlara göre bellekte süzülür (kaynağın satır sınırı geçerlidir).
/// </remarks>
public sealed record SubreportItem : ReportItem
{
    /// <summary>Alt raporun tanımı (dosyanın içinde). <see cref="ReportName"/> ile birlikte verilmez.</summary>
    public ReportDocument? Report { get; init; }

    /// <summary>Kayıtlı başka bir rapor (<c>Reports/SiparisKalemleri.cfxreport</c> → <c>SiparisKalemleri</c>).</summary>
    public string? ReportName { get; init; }

    /// <summary>Alt raporun parametreleri ← ana raporun ifadeleri (ana satırda hesaplanır; toplama fonksiyonları kullanılabilir).</summary>
    public Dictionary<string, string> Parameters { get; init; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Sığmayan metnin kesilmesi.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TextTrimming>))]
public enum TextTrimming
{
    /// <summary>Sığmayan satırlar kesilir.</summary>
    None,

    /// <summary>Son görünen satır (ya da kaydırılmayan uzun satır) "…" ile biter.</summary>
    Ellipsis,
}

/// <summary>Art arda aynı değerlerin basılışı.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DuplicateMode>))]
public enum DuplicateMode
{
    /// <summary>Her satırda basılır.</summary>
    Leave,

    /// <summary>Tekrarlanan değer basılmaz, kutular birleşir (aradaki yatay kenarlıklar çizilmez).</summary>
    Merge,

    /// <summary>Tekrarlanan değer basılmaz, kutu yerinde kalır.</summary>
    Suppress,

    /// <summary>Tekrarlanan değer basılmaz, kutu küçülür (bant <see cref="ReportBand.CanShrink"/> ise bant da).</summary>
    SuppressAndShrink,
}

/// <summary>
/// Onay kutusu (DevExpress'teki XRCheckBox): <see cref="Checked"/> ifadesi doğruysa işaretli, boşsa (null) belirsiz
/// (içi dolu kare), yanlışsa boş. Yanında isteğe bağlı metin (<see cref="Text"/> şablonu).
/// </summary>
public sealed record CheckBoxItem : ReportItem
{
    /// <summary>Önizlemede işaretlenebilir; PDF'te onay kutusu alanı. Aynı <see cref="ReportEditOptions.GroupId"/> seçenek düğmesi gibi.</summary>
    public ReportEditOptions? EditOptions { get; init; }

    /// <summary>İşaret ifadesi, ör. <c>[discontinued]</c>, <c>[stock] = 0</c>.</summary>
    public string Checked { get; init; } = "false";

    /// <summary>Kutunun yanındaki metin (şablon: <c>Stokta yok</c>, <c>{[product]}</c>); boşsa yalnızca kutu.</summary>
    public string? Text { get; init; }

    /// <summary>Kutunun yeri: Left (metnin solunda), Right (sağında) ya da Center (yalnız kutu, ortada).</summary>
    public TextAlign GlyphAlign { get; init; } = TextAlign.Left;

    /// <summary>Kutunun kenarı (mm).</summary>
    public double GlyphSize { get; init; } = 3.5;

    public double? FontSize { get; init; }

    public string? Color { get; init; }
}

/// <summary>
/// Panel (DevExpress'teki XRPanel): öğeleri bir arada tutan kutu; içindeki öğelerin konumu panelin sol üst köşesine
/// göre. Arka plan ve kenarlık çizilir; <see cref="CanGrow"/> açıksa içerik büyüdükçe panel de uzar.
/// </summary>
public sealed record PanelItem : ReportItem
{
    public List<ReportItem> Items { get; init; } = [];

    public string? Background { get; init; }

    public string? BorderColor { get; init; }

    /// <summary>Kenarlık (pt); 0 yok.</summary>
    public double BorderWidth { get; init; }

    public bool CanGrow { get; init; } = true;
}

/// <summary>Sparkline görünümü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SparklineView>))]
public enum SparklineView
{
    Line,
    Area,
    Bar,

    /// <summary>Kazanç / kayıp: artı değerler yukarı, eksiler aşağı eşit çubuk.</summary>
    WinLoss,
}

/// <summary>
/// Sparkline (DevExpress'teki XRSparkline): küçük çizgi / alan / çubuk grafik. <see cref="Value"/> satırda bir sayı
/// dizisi veriyorsa (alan: <c>decimal[]</c>) o dizi; vermiyorsa bandın kapsamındaki her satır için hesaplanan değerler
/// (grup altlığında grubun satırları).
/// </summary>
public sealed record SparklineItem : ReportItem
{
    /// <summary>Değer ifadesi: <c>[amount]</c> ya da dizi alanı <c>[monthlySales]</c>.</summary>
    public string Value { get; init; } = string.Empty;

    public SparklineView View { get; init; } = SparklineView.Line;

    public string? Color { get; init; }

    public string? NegativeColor { get; init; }

    /// <summary>Çizgi kalınlığı (pt).</summary>
    public double LineWidth { get; init; } = 1;

    public bool HighlightMax { get; init; }

    public bool HighlightMin { get; init; }

    public bool HighlightStart { get; init; }

    public bool HighlightEnd { get; init; } = true;

    public bool HighlightNegative { get; init; } = true;
}

/// <summary>Gauge türü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GaugeKind>))]
public enum GaugeKind
{
    /// <summary>Yarım daire, ibreli.</summary>
    Circular,

    /// <summary>Yatay çubuk.</summary>
    Linear,
}

/// <summary>Gauge renk aralığı (ör. 0-50 kırmızı, 50-80 sarı, 80-100 yeşil).</summary>
public sealed record GaugeRange(double From, double To, string Color);

/// <summary>Gauge (DevExpress'teki XRGauge): değer en az / en çok arasında; renk aralıkları, hedef işareti, değer yazısı.</summary>
public sealed record GaugeItem : ReportItem
{
    /// <summary>Değer ifadesi (toplama kullanılabilir): <c>Sum([amount]) / ?hedef * 100</c>.</summary>
    public string Value { get; init; } = "0";

    /// <summary>Hedef ifadesi (isteğe bağlı): ince çizgiyle işaretlenir.</summary>
    public string? Target { get; init; }

    public GaugeKind Kind { get; init; } = GaugeKind.Circular;

    public double Minimum { get; init; }

    public double Maximum { get; init; } = 100;

    public List<GaugeRange> Ranges { get; init; } = [];

    public string? Color { get; init; }

    public string? TextColor { get; init; }

    public bool ShowValue { get; init; } = true;

    /// <summary>Değer yazısının biçimi (varsayılan <c>N0</c>).</summary>
    public string? Format { get; init; }

    public double? FontSize { get; init; }
}

/// <summary>Öğe ağacı yardımcıları.</summary>
public static class ReportItems
{
    /// <summary>Öğeler ve panellerin içindekiler (derinlik öncelikli), yollarıyla: <c>Items[2]</c>, <c>Items[2].Items[0]</c>.</summary>
    public static IEnumerable<(string Path, ReportItem Item)> Flatten(IReadOnlyList<ReportItem> items, string prefix = "Items")
    {
        for (int i = 0; i < items.Count; i++)
        {
            string path = $"{prefix}[{i}]";
            yield return (path, items[i]);
            if (items[i] is PanelItem panel)
            {
                foreach ((string, ReportItem) inner in Flatten(panel.Items, path + ".Items"))
                    yield return inner;
            }
        }
    }
}

/// <summary>Barkod türü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<BarcodeSymbology>))]
public enum BarcodeSymbology
{
    /// <summary>Code 128 (ASCII; yalnız rakamlar çift uzunluktaysa sıkışık C kümesi).</summary>
    Code128,

    /// <summary>Code 39 (büyük harf, rakam, <c>- . boşluk $ / + %</c>).</summary>
    Code39,

    /// <summary>EAN-13 (12 rakam: sağlama eklenir; 13 rakam: denetlenir).</summary>
    Ean13,

    /// <summary>QR kodu (UTF-8, sürüm 1-40).</summary>
    QRCode,

    /// <summary>EAN-8 (7 rakam: sağlama eklenir; 8 rakam: denetlenir).</summary>
    Ean8,

    /// <summary>UPC-A (11 rakam: sağlama eklenir; 12 rakam: denetlenir).</summary>
    UpcA,

    /// <summary>UPC-E (6 rakam: sıkıştırılmış UPC-A).</summary>
    UpcE,

    /// <summary>Interleaved 2 of 5 (çift sayıda rakam).</summary>
    Interleaved2of5,

    /// <summary>Codabar (rakam, <c>- $ : / . +</c>; başlangıç/bitiş: A, B, C, D).</summary>
    Codabar,

    /// <summary>Code 93 (ASCII; Code 39'un yoğun versiyonu).</summary>
    Code93,

    /// <summary>MSI (Plessey) barkodu (rakamlar; sağlama: Mod 10).</summary>
    Msi,

    /// <summary>PDF417 (iki boyutlu; büyük veri kapasitesi).</summary>
    Pdf417,

    /// <summary>Data Matrix (iki boyutlu; küçük alanlara çok veri).</summary>
    DataMatrix,

    /// <summary>GS1-128 (eski adıyla EAN/UCC-128; uygulama tanımlayıcılı).</summary>
    Gs1_128,

    /// <summary>Aztec (iki boyutlu; hata düzeltmeli).</summary>
    Aztec,

    /// <summary>MaxiCode (posta ve ulaşım; sabit boyut).</summary>
    MaxiCode,

    /// <summary>ITF-14 (Interleaved 2 of 5 varyantı; 14 rakam; koli barkodu).</summary>
    Itf14,

    /// <summary>GS1 DataBar (eski adıyla RSS; meyve/sebze barkodu).</summary>
    Gs1DataBar,

    /// <summary>Posta kodu: Intelligent Mail Barcode (USPS; 65 çubuklu).</summary>
    IntelligentMail,

    /// <summary>Posta kodu: Royal Mail 4-State (Birleşik Krallık).</summary>
    RoyalMail4State,

    /// <summary>Pharmacode (ilaç endüstrisi; 3–131072 arası tamsayı).</summary>
    Pharmacode,
}

/// <summary>QR hata düzeltme düzeyi (kurtarılabilen oran: L %7, M %15, Q %25, H %30).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<QrErrorCorrection>))]
public enum QrErrorCorrection
{
    L,
    M,
    Q,
    H,
}

/// <summary>
/// Barkod (DevExpress'teki XRBarCode): <see cref="Text"/> şablonunun değeri kodlanır (<c>{[sku]}</c>). Modül genişliği
/// verilmezse barkod kutuya sığdırılır (sessiz bölge dahil). Geçersiz değerde kutuda uyarı metni basılır.
/// </summary>
public sealed record BarcodeItem : ReportItem
{
    public BarcodeSymbology Symbology { get; init; } = BarcodeSymbology.Code128;

    /// <summary>Kodlanacak değer (şablon): <c>{[sku]}</c>, <c>https://ornek.com/f/{[id]}</c>.</summary>
    public string Text { get; init; } = string.Empty;

    /// <summary>Çizgi barkodun altında değer yazılsın mı (QR'de yazılmaz).</summary>
    public bool ShowText { get; init; } = true;

    /// <summary>Modül (en ince çubuk ya da QR karesi) genişliği (mm); boşsa kutuya sığdırılır.</summary>
    public double? Module { get; init; }

    public QrErrorCorrection ErrorCorrection { get; init; } = QrErrorCorrection.M;

    /// <summary>Barkodun kutudaki yatay yeri.</summary>
    public TextAlign Align { get; init; } = TextAlign.Center;

    public string? Color { get; init; }

    public string? Background { get; init; }

    /// <summary>Alttaki yazının boyutu (pt).</summary>
    public double? FontSize { get; init; }
}

/// <summary>Sayfa bilgisinin türü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PageInfoKind>))]
public enum PageInfoKind
{
    /// <summary>Sayfa numarası (<c>{0}</c>).</summary>
    PageNumber,

    /// <summary>Sayfa numarası ve sayısı (<c>{0} / {1}</c>).</summary>
    NumberOfTotal,

    /// <summary>Sayfa sayısı (<c>{1}</c>).</summary>
    TotalPages,

    /// <summary>Basıldığı an (<see cref="PageInfoItem.Format"/> .NET tarih biçimi; varsayılan <c>g</c>).</summary>
    DateTime,

    /// <summary>Detay satırının sırası (<c>{0}</c>).</summary>
    RowNumber,
}

/// <summary>
/// Sayfa bilgisi (DevExpress'teki XRPageInfo): sayfa numarası, sayısı, tarih ya da satır sırası. Biçim
/// <see cref="Format"/> ile: <c>Sayfa {0} / {1}</c> ({0} numara, {1} sayı). <see cref="StartPageNumber"/> ilk sayfanın
/// numarası; <see cref="RunningGroup"/> verilirse numara o grup düzeyinde her grupta 1'den başlar (1 = en dış grup).
/// </summary>
public sealed record PageInfoItem : ReportItem
{
    public PageInfoKind Kind { get; init; } = PageInfoKind.NumberOfTotal;

    /// <summary>Kalıp (<c>{0}</c>, <c>{1}</c>) ya da tarih biçimi; boşsa türün varsayılanı.</summary>
    public string? Format { get; init; }

    public int StartPageNumber { get; init; } = 1;

    /// <summary>Numaranın sıfırlandığı grup düzeyi (1'den); boşsa raporun sayfaları.</summary>
    public int? RunningGroup { get; init; }

    public double? FontSize { get; init; }

    public bool? Bold { get; init; }

    public bool? Italic { get; init; }

    public string? Color { get; init; }

    public TextAlign? Align { get; init; }

    public VerticalAlign? VerticalAlign { get; init; }

    public string? FontFamily { get; init; }

    /// <summary>Eşdeğer metin öğesi: kalıptaki {0} / {1} sayfa ifadelerine çevrilir.</summary>
    internal TextItem ToText()
    {
        int offset = StartPageNumber - 1;
        string Number() => RunningGroup is { } level ? $"GroupPageNumber({level})" : offset == 0 ? "PageNumber()" : $"PageNumber() + {offset}";
        string Total() => RunningGroup is { } level ? $"GroupTotalPages({level})" : offset == 0 ? "TotalPages()" : $"TotalPages() + {offset}";
        string text = Kind switch
        {
            PageInfoKind.DateTime => "{Now():" + (string.IsNullOrWhiteSpace(Format) ? "g" : Format) + "}",
            PageInfoKind.RowNumber => Pattern(string.IsNullOrWhiteSpace(Format) ? "{0}" : Format, "RowNumber()", "RowNumber()"),
            PageInfoKind.PageNumber => Pattern(string.IsNullOrWhiteSpace(Format) ? "{0}" : Format, Number(), Total()),
            PageInfoKind.TotalPages => Pattern(string.IsNullOrWhiteSpace(Format) ? "{1}" : Format, Number(), Total()),
            _ => Pattern(string.IsNullOrWhiteSpace(Format) ? "{0} / {1}" : Format, Number(), Total()),
        };
        return new TextItem
        {
            Name = Name, X = X, Y = Y, Width = Width, Height = Height, Visible = Visible, Style = Style, Rules = Rules, Bindings = Bindings,
            Text = text, FontSize = FontSize, Bold = Bold, Italic = Italic, Color = Color, Align = Align, VerticalAlign = VerticalAlign,
            FontFamily = FontFamily, CanGrow = false, WordWrap = false,
        };
    }

    /// <summary>{0} / {1} yer tutucuları ifadeye, diğer süslü parantezler sabit metne (<c>{{</c> ve <c>}}</c> tek parantez).</summary>
    private static string Pattern(string format, string number, string total)
    {
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < format.Length; i++)
        {
            if (format.AsSpan(i).StartsWith("{0}"))
            {
                text.Append('{').Append(number).Append('}');
                i += 2;
            }
            else if (format.AsSpan(i).StartsWith("{1}"))
            {
                text.Append('{').Append(total).Append('}');
                i += 2;
            }
            else if (format[i] is '{' or '}')
            {
                // .NET kalıbı gibi: {{ ve }} tek parantez; tek başına parantez de sabit metin.
                text.Append(format[i], 2);
                if (i + 1 < format.Length && format[i + 1] == format[i])
                    i++;
            }
            else
            {
                text.Append(format[i]);
            }
        }

        return text.ToString();
    }
}

/// <summary>
/// Sayfa sonu (DevExpress'teki XRPageBreak): bandın bu yüksekliğinde (<see cref="ReportItem.Y"/>) yeni sayfaya geçilir.
/// Alt raporda yok sayılır.
/// </summary>
public sealed record PageBreakItem : ReportItem;

/// <summary>Görüntünün kutuya yerleşimi.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ImageSizing>))]
public enum ImageSizing
{
    /// <summary>Doğal boyut (96 dpi), hizaya göre konumlu; taşan kısım kesilir.</summary>
    Normal,

    /// <summary>Kutuyu doldurur (en-boy oranı bozulabilir).</summary>
    Stretch,

    /// <summary>Oranı korunarak kutuya sığdırılır (büyütülür ya da küçültülür).</summary>
    Zoom,

    /// <summary>Kutuya sığıyorsa doğal boyut, sığmıyorsa oranı korunarak küçültülür.</summary>
    Squeeze,
}

/// <summary>
/// Görüntü (DevExpress'teki Picture Box): sabit görüntü (<see cref="Data"/>) ya da satıra göre ifade (<see cref="Source"/>).
/// PNG ve JPEG her çıktıda; GIF ve BMP yalnızca HTML'de (PDF'te boş kutu). Excel / CSV'ye alınmaz.
/// </summary>
public sealed record ImageItem : ReportItem
{
    /// <summary>
    /// Görüntü ifadesi: <c>byte[]</c> alanı (<c>[photo]</c>), base64 ya da <c>data:</c> metni, ya da raporun adlı görüntüsü
    /// (<c>Iif([vip], 'Gold', 'Logo')</c>, <see cref="ReportDocument.Images"/>). Verilirse <see cref="Data"/> yerine geçer.
    /// </summary>
    public string? Source { get; init; }

    /// <summary>Sabit görüntü: base64, <c>data:</c> metni ya da raporun adlı görüntüsü.</summary>
    public string? Data { get; init; }

    public ImageSizing Sizing { get; init; } = ImageSizing.Zoom;

    public TextAlign Align { get; init; } = TextAlign.Center;

    public VerticalAlign VerticalAlign { get; init; } = VerticalAlign.Middle;
}

/// <summary>
/// PDF içeriği (DevExpress'teki XRPdfContent): başka bir PDF'in sayfaları rapora eklenir (sözleşme ekleri, faturalar).
/// PDF çıktısında sayfalar vektörel (form nesnesi olarak) basılır; diğer çıktılarda yer tutucu kutu. Şifreli PDF desteklenmez.
/// </summary>
public sealed record PdfContentItem : ReportItem
{
    /// <summary>İfade: <c>byte[]</c> alanı (<c>[ek]</c>), base64 / <c>data:</c> metni ya da raporun adlı kaynağı (<see cref="ReportDocument.Images"/>).</summary>
    public string? Source { get; init; }

    /// <summary>Sabit PDF: base64, <c>data:application/pdf;base64,…</c> ya da raporun adlı kaynağı.</summary>
    public string? Data { get; init; }

    /// <summary>Alınacak sayfalar (<c>1,3-5</c>); boşsa hepsi.</summary>
    public string? PageRange { get; init; }

    /// <summary>
    /// Her kaynak sayfası ayrı rapor sayfasında, öğenin kutusunda (varsayılan: evet; kutuyu gövde boyunda çizin).
    /// Kapalıysa yalnızca ilk sayfa öğenin kutusuna sığdırılır.
    /// </summary>
    public bool GenerateOwnPages { get; init; } = true;
}

/// <summary>Grafik türü.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChartKind>))]
public enum ChartKind
{
    /// <summary>Dikey sütunlar.</summary>
    Column,

    /// <summary>Yatay çubuklar.</summary>
    Bar,

    Line,

    Area,

    Pie,

    Doughnut,

    /// <summary>Yığılmış sütun (seriler üst üste).</summary>
    StackedColumn,

    /// <summary>%100 yığılmış sütun (her kategori toplamın yüzdesi).</summary>
    FullStackedColumn,

    /// <summary>Yığılmış yatay çubuk.</summary>
    StackedBar,

    /// <summary>%100 yığılmış yatay çubuk.</summary>
    FullStackedBar,

    /// <summary>Yığılmış alan.</summary>
    StackedArea,

    /// <summary>Yumuşak çizgi.</summary>
    Spline,

    /// <summary>Yalnızca noktalar.</summary>
    Point,

    /// <summary>Basamaklı çizgi (değer bir sonraki kategoriye kadar sabit).</summary>
    StepLine,

    /// <summary>Saçılım: kategori sayısal X ekseni (değeri sayıya çevrilir), değer Y; noktalar birleştirilmez.</summary>
    Scatter,

    /// <summary>Kabarcık: saçılım gibi, nokta büyüklüğü serinin <see cref="ChartSeries.Weight"/> toplamıyla orantılı.</summary>
    Bubble,

    /// <summary>Huni grafiği: yukarıdan aşağıya daralan dilimler (satış hunisi, dönüşüm oranı).</summary>
    Funnel,

    /// <summary>Piramit grafiği: aşağıdan yukarıya daralan dilimler (huni tersi).</summary>
    Pyramid,

    /// <summary>Radar (örümcek) grafiği: kategoriler çokgenin köşelerinde, değerler merkezden dışa.</summary>
    Radar,

    /// <summary>Kutupsal grafik: radar gibi ama dolgulu alanlarla.</summary>
    Polar,

    /// <summary>Şelale grafiği: ardışık artış ve azalışları gösteren kayan sütunlar (finansal analiz).</summary>
    Waterfall,

    /// <summary>Ağaç haritası: kategorilerin alanları değere orantılı iç içe dikdörtgenler.</summary>
    Treemap,

    /// <summary>Aralık çubuğu: her kategorinin alt ve üst değerleri arasında kayan çubuk (Gantt, sıcaklık aralığı).</summary>
    RangeBar,

    /// <summary>Kutu grafiği (box-and-whisker): min, Q1, medyan, Q3, max değerlerini gösterir (istatistik dağılım).</summary>
    BoxPlot,

    /// <summary>Mum grafiği (OHLC): açılış, en yüksek, en düşük, kapanış değerleri (finansal grafik).</summary>
    Candlestick,
}

/// <summary>Sabit çizgi (DevExpress'teki ConstantLine).</summary>
/// <param name="Value">Değer ekseninde konumu.</param>
public sealed record ChartConstantLine(double Value)
{
    public string Color { get; init; } = "#E15759";

    /// <summary>Etiket (boşsa değer).</summary>
    public string? Label { get; init; }
}

/// <summary>Sütun değer etiketinin yeri.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChartLabelPosition>))]
public enum ChartLabelPosition
{
    /// <summary>Sütunun üstünde (dışında).</summary>
    Outside,

    /// <summary>Sütunun içinde, üst kenarda.</summary>
    Inside,

    /// <summary>Sütunun ortasında.</summary>
    Center,
}

/// <summary>Grafik kategorilerinin sırası.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChartSort>))]
public enum ChartSort
{
    /// <summary>Satırların sırası (raporun sıralaması).</summary>
    None,

    /// <summary>Kategori adına göre.</summary>
    Argument,

    /// <summary>Serilerin toplam değerine göre.</summary>
    Value,
}

/// <summary>Göstergenin yeri.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<LegendPosition>))]
public enum LegendPosition
{
    Bottom,
    Top,
    Right,
}

/// <summary>Grafik paleti.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChartPalette>))]
public enum ChartPalette
{
    /// <summary>Tableau 10 (renk körlüğünde ayırt edilir).</summary>
    Default,

    Office,
    Pastel,
    Bright,
    Grayscale,
}

/// <summary>
/// Grafik (vektör: HTML'de SVG, PDF'te yol çizimi). Bandın satırları (grup altlığında grubun, rapor altlığında hepsi)
/// <see cref="Category"/> değerine göre gruplanır; her serinin <see cref="ChartSeries.Value"/> ifadesi grubun satırları
/// üzerinde toplanır (<c>Sum([tutar])</c>). Kategoriler satırların sırasıyla gelir (raporun sıralaması).
/// </summary>
public sealed record ChartItem : ReportItem
{
    public ChartKind Kind { get; init; } = ChartKind.Column;

    /// <summary>Kategori ifadesi (satır başına): <c>[category]</c>, <c>Year([orderDate])</c>.</summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>Kategorinin biçimi (.NET biçim dizesi).</summary>
    public string? CategoryFormat { get; init; }

    /// <summary>Seriler; boşsa tek seri: <c>Count()</c>. Pasta ve halkada yalnızca ilk seri.</summary>
    public List<ChartSeries> Series { get; init; } = [];

    public string? Title { get; init; }

    /// <summary>Gösterge (birden çok seride ya da pastada).</summary>
    public bool ShowLegend { get; init; } = true;

    /// <summary>Değerler grafiğin üstünde (pastada yüzde).</summary>
    public bool ShowValues { get; init; }

    /// <summary>Değer biçimi (eksen ve etiketler); boşsa ölçeğe göre.</summary>
    public string? Format { get; init; }

    /// <summary>
    /// Değer etiketinin deseni (DevExpress'teki TextPattern; <see cref="ShowValues"/> açıkken): <c>{A}</c> kategori,
    /// <c>{S}</c> seri adı, <c>{V}</c> değer (<see cref="Format"/> ya da <c>{V:N0}</c>), <c>{VP}</c> serinin toplamına oranı
    /// (varsayılan <c>P0</c>, <c>{VP:0.0%}</c>). Ör. <c>{A}: {V} ({VP})</c>. Boşsa yalnızca değer (pastada oran).
    /// </summary>
    public string? LabelPattern { get; init; }

    /// <summary>En çok kategori (fazlası atılır ya da <see cref="ShowOthers"/> ile "Diğer"de toplanır; sıralamayla "ilk N").</summary>
    public int MaxCategories { get; init; } = 30;

    /// <summary>Sınırı aşan kategoriler "Diğer" adlı tek kategoride toplanır (seri ifadesi kalan satırlar üzerinde).</summary>
    public bool ShowOthers { get; init; }

    /// <summary>"Diğer" kategorisinin adı; boşsa raporun dilinde "Diğer".</summary>
    public string? OthersLabel { get; init; }

    /// <summary>Kategorilerin sırası (sınır ve "Diğer" sıralamadan sonra uygulanır).</summary>
    public ChartSort SortBy { get; init; }

    public bool SortDescending { get; init; }

    /// <summary>
    /// Serileri bir alandan üretir (DevExpress'teki SeriesDataMember): ifadenin her farklı değeri bir seri olur, değerleri
    /// ilk serinin ifadesiyle hesaplanır; ör. kategori ay, seriler <c>[region]</c>.
    /// </summary>
    public string? SeriesField { get; init; }

    /// <summary>Değer ekseninin en küçüğü / en büyüğü; boşsa verilerden.</summary>
    public double? ValueMin { get; init; }

    public double? ValueMax { get; init; }

    public string? ValueAxisTitle { get; init; }

    public string? CategoryAxisTitle { get; init; }

    public bool ShowGridLines { get; init; } = true;

    public LegendPosition LegendPosition { get; init; }

    public ChartPalette Palette { get; init; }

    /// <summary>Veri yokken basılan metin; boşsa raporun dilinde "Veri yok".</summary>
    public string? EmptyText { get; init; }

    /// <summary>Değer ekseni logaritmik (10 tabanı; yalnızca pozitif değerler, yığılmamış sütun / çizgi / alan / nokta).</summary>
    public bool ValueLogarithmic { get; init; }

    /// <summary>Değer ekseninde dönüşümlü gölgeli şeritler (DevExpress'teki Interlaced).</summary>
    public bool Interlaced { get; init; }

    /// <summary>Sabit çizgiler (hedef, ortalama, sınır): değer ekseninde yatay kesik çizgi ve etiketi.</summary>
    public List<ChartConstantLine> ConstantLines { get; init; } = [];

    /// <summary>Sütun değer etiketinin yeri (yığılmamış sütunda).</summary>
    public ChartLabelPosition LabelPosition { get; init; }

    /// <summary>Göstergenin başlığı.</summary>
    public string? LegendTitle { get; init; }

    /// <summary>Değer ekseni ters: büyük değerler aşağıda (yatay çubukta solda).</summary>
    public bool ValueReversed { get; init; }

    /// <summary>Kategoriler ters sırada (saçılımda X ekseni sağdan sola).</summary>
    public bool CategoryReversed { get; init; }

    /// <summary>
    /// Tarih ekseni (DevExpress'teki DateTimeScaleOptions.AggregateUnit): kategori tarihse güne / haftaya / aya / çeyreğe / yıla
    /// göre toplanır, kategoriler tarih sırasıyla; etiket biçimi boşsa birime göre.
    /// </summary>
    public ChartDateGroup CategoryDateGroup { get; init; }

    /// <summary>Pasta / halka başlangıç açısı (derece; 0 saat 12, saat yönünde artar).</summary>
    public double PieRotation { get; init; }

    /// <summary>Dilimler saat yönünde (false: tersine).</summary>
    public bool PieClockwise { get; init; } = true;

    /// <summary>Not etiketleri (DevExpress'teki Annotations): kategori (ve seri) noktasının üstünde kutulu metin.</summary>
    public List<ChartAnnotation> Annotations { get; init; } = [];

    /// <summary>Paneller arası boşluk (pt; <see cref="ChartSeries.Pane"/>).</summary>
    public double PaneDistance { get; init; } = 6;

    /// <summary>
    /// Değer ekseni kırılmaları (DevExpress'teki ScaleBreaks): her aralık eksende dar bir boşluğa iner, iki yanı kendi
    /// tikleriyle; çok küçük ve çok büyük değerler aynı grafikte okunur. Sütun, çizgi, alan ve nokta türlerinde birincil,
    /// logaritmik olmayan eksende.
    /// </summary>
    public List<ChartScaleBreak> ScaleBreaks { get; init; } = [];

    /// <summary>
    /// Otomatik kırılma (DevExpress'teki AutoScaleBreaks): değerler arasındaki en büyük boşluk eksenin yarısından büyükse
    /// orası kırılır (<see cref="ScaleBreaks"/> verilmişse onlar kullanılır).
    /// </summary>
    public bool AutoScaleBreaks { get; init; }

    /// <summary>Yazı boyutu (pt).</summary>
    public double FontSize { get; init; } = 7;
}

/// <summary>Değer ekseni kırılması: <paramref name="From"/> ile <paramref name="To"/> arası eksende gösterilmez.</summary>
/// <param name="From">Kırılmanın başı (alt değer).</param>
/// <param name="To">Kırılmanın sonu (üst değer).</param>
public sealed record ChartScaleBreak(double From, double To);

/// <summary>Grafik serisi.</summary>
public sealed record ChartSeries
{
    /// <summary>Toplama ifadesi: <c>Sum([amount])</c>, <c>Count()</c>, <c>Avg([price])</c>.</summary>
    public string Value { get; init; } = "Count()";

    /// <summary>Göstergedeki adı; boşsa ifade.</summary>
    public string? Caption { get; init; }

    /// <summary>Renk (#RRGGBB); boşsa paletten.</summary>
    public string? Color { get; init; }

    /// <summary>Kabarcık grafiğinde büyüklük (toplama ifadesi); boşsa <c>Count()</c>.</summary>
    public string? Weight { get; init; }

    /// <summary>Seri süzgeci (satır ifadesi; DevExpress'teki Series.FilterString): yalnızca doğru olan satırlar toplanır.</summary>
    public string? Filter { get; init; }

    /// <summary>İkincil (sağ) değer ekseni: farklı ölçekli seri (ör. adet ve tutar) aynı grafikte.</summary>
    public bool SecondaryAxis { get; init; }

    /// <summary>
    /// Panel (DevExpress'teki Pane): 0 ana panel; farklı numaralı seriler alt alta ayrı panellerde, ortak kategori ekseniyle
    /// (her panelin kendi değer ölçeği). Sütun, çizgi, eğri, basamak, nokta ve alan türlerinde.
    /// </summary>
    public int Pane { get; init; }

    /// <summary>Nokta işareti (çizgi, eğri, basamak, nokta, alan): varsayılan kare.</summary>
    public ChartMarker Marker { get; init; }

    /// <summary>İşaret boyutu (pt); boşsa 3 (nokta grafiğinde 4).</summary>
    public double? MarkerSize { get; init; }

    /// <summary>Çizgi stili (düz, kesik, noktalı …).</summary>
    public LineDash LineStyle { get; init; }

    /// <summary>Çizgi kalınlığı (pt); boşsa 1.5.</summary>
    public double? LineWidth { get; init; }
}

/// <summary>Seri noktalarının işareti.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChartMarker>))]
public enum ChartMarker
{
    /// <summary>Kare (varsayılan).</summary>
    Default,
    None,
    Circle,
    Square,
    Diamond,
    Triangle,
}

/// <summary>Grafik not etiketi: <see cref="Category"/> etiketi (ve varsa <see cref="Series"/> adı) eşleşen noktada.</summary>
public sealed record ChartAnnotation(string Category)
{
    /// <summary>Serinin göstergedeki adı; boşsa ilk seri.</summary>
    public string? Series { get; init; }

    public string Text { get; init; } = string.Empty;

    public string Color { get; init; } = "#333333";
}

/// <summary>Tarih ekseni toplama birimi.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<ChartDateGroup>))]
public enum ChartDateGroup
{
    None,
    Day,
    Week,
    Month,
    Quarter,
    Year,
}
