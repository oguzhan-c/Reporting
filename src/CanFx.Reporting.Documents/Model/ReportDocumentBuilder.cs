// Model/ReportDocumentBuilder.cs: Akıcı kod API'si: raporu JSON yazmadan kodla kurmak (bantlar, gruplar, metinler, parametreler).
namespace CanFx.Reporting.Documents;

/// <summary>
/// Belge raporunu kodla kurar (DevExpress'teki XtraReport sınıfı yerine). Bantlara eklenen metinler verilmeyen konumda
/// soldan sağa dizilir; sonuç sıradan bir <see cref="ReportDocument"/>'tir (kaydedilebilir, tasarımcıda açılabilir).
/// </summary>
/// <example>
/// <code>
/// ReportDocument rapor = ReportDocumentBuilder.Create("Satislar")
///     .Title("Satış raporu").Source("orders").Landscape()
///     .Parameter("yil", ReportDataType.Number, p =&gt; p with { DefaultValue = "2026" })
///     .Filter("[year] = ?yil")
///     .ReportHeader(b =&gt; b.Text("Satışlar {?yil}", 120, t =&gt; t with { FontSize = 16, Bold = true }))
///     .Group("[country]", g =&gt; g
///         .Header(b =&gt; b.Text("{[country]}", 80))
///         .Footer(b =&gt; b.Text("Toplam", 60).Text("{Sum([amount])}", 30, t =&gt; t with { Format = "N2", Align = TextAlign.Right })))
///     .Detail(b =&gt; b.Text("{[product]}", 60).Text("{[amount]}", 30, t =&gt; t with { Format = "N2" }))
///     .Sort("[amount]", descending: true)
///     .PageFooter(b =&gt; b.PageInfo(60))
///     .Build();
/// </code>
/// </example>
public sealed class ReportDocumentBuilder
{
    private readonly ReportDocument _document;

    private ReportDocumentBuilder(string name) => _document = new ReportDocument { Name = name };

    /// <summary>Yeni rapor (ad: kayıt ve URL'deki adı).</summary>
    public static ReportDocumentBuilder Create(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        return new ReportDocumentBuilder(name);
    }

    public ReportDocumentBuilder Title(string title)
    {
        _document.Title = title;
        return this;
    }

    /// <summary>Veri kaynağı (kayıtlı kaynağın adı).</summary>
    public ReportDocumentBuilder Source(string dataSource)
    {
        _document.DataSource = dataSource;
        return this;
    }

    public ReportDocumentBuilder Culture(string culture)
    {
        _document.Culture = culture;
        return this;
    }

    /// <summary>Kağıt: boyut, yön ve kenar boşlukları (mm).</summary>
    public ReportDocumentBuilder Page(Func<ReportPage, ReportPage> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        _document.Page = configure(_document.Page);
        return this;
    }

    public ReportDocumentBuilder Landscape() => Page(p => p with { Orientation = PageOrientation.Landscape });

    public ReportDocumentBuilder Parameter(string name, ReportDataType type, Func<ReportParameter, ReportParameter>? configure = null)
    {
        var parameter = new ReportParameter(name, type);
        _document.Parameters.Add(configure is null ? parameter : configure(parameter));
        return this;
    }

    public ReportDocumentBuilder Calculated(string name, string expression, string? caption = null)
    {
        _document.CalculatedFields.Add(new ReportCalculatedField(name, expression) { Caption = caption });
        return this;
    }

    /// <summary>Satır süzgeci (ifade; birden çok çağrı "ve" ile birleşir).</summary>
    public ReportDocumentBuilder Filter(string expression)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        _document.FilterExpression = string.IsNullOrWhiteSpace(_document.FilterExpression) ? expression : $"({_document.FilterExpression}) and ({expression})";
        return this;
    }

    public ReportDocumentBuilder Sort(string expression, bool descending = false)
    {
        _document.Sort.Add(new ReportSortKey(expression) { Descending = descending });
        return this;
    }

    public ReportDocumentBuilder Style(string name, ReportStyle style)
    {
        _document.Styles[name] = style;
        return this;
    }

    public ReportDocumentBuilder StyleSheet(string name)
    {
        _document.StyleSheet = name;
        return this;
    }

    public ReportDocumentBuilder Watermark(ReportWatermark watermark)
    {
        _document.Watermark = watermark;
        return this;
    }

    public ReportDocumentBuilder ReportHeader(Action<ReportBandBuilder> configure) => Band(b => _document.ReportHeader = b, configure);

    public ReportDocumentBuilder PageHeader(Action<ReportBandBuilder> configure) => Band(b => _document.PageHeader = b, configure);

    public ReportDocumentBuilder Detail(Action<ReportBandBuilder> configure) => Band(b => _document.Detail = b, configure);

    public ReportDocumentBuilder ReportFooter(Action<ReportBandBuilder> configure) => Band(b => _document.ReportFooter = b, configure);

    public ReportDocumentBuilder PageFooter(Action<ReportBandBuilder> configure) => Band(b => _document.PageFooter = b, configure);

    public ReportDocumentBuilder NoData(Action<ReportBandBuilder> configure) => Band(b => _document.NoData = b, configure);

    /// <summary>Üst kenar boşluğu bandı (her sayfada, üst kenar boşluğunun içinde).</summary>
    public ReportDocumentBuilder TopMargin(Action<ReportBandBuilder> configure) => Band(b => _document.TopMargin = b, configure);

    /// <summary>Alt kenar boşluğu bandı (her sayfada, alt kenar boşluğunun içinde).</summary>
    public ReportDocumentBuilder BottomMargin(Action<ReportBandBuilder> configure) => Band(b => _document.BottomMargin = b, configure);

    /// <summary>Grup (dıştan içe eklenir): başlık ve altlık bantları.</summary>
    public ReportDocumentBuilder Group(string expression, Action<ReportGroupBuilder>? configure = null, bool descending = false)
    {
        var group = new ReportGroupBuilder(new ReportGroup(expression) { Descending = descending }, _document.Page.ContentWidth);
        configure?.Invoke(group);
        _document.Groups.Add(group.Build());
        return this;
    }

    /// <summary>İç içe koleksiyondan detay raporu (<see cref="DetailReportBand.DataMember"/>).</summary>
    public ReportDocumentBuilder DetailReport(string dataMember, Action<ReportBandBuilder> detail, Action<ReportBandBuilder>? header = null, Action<ReportBandBuilder>? footer = null)
    {
        var child = new ReportDocument();
        child.Detail = BuildBand(detail);
        if (header is not null)
            child.ReportHeader = BuildBand(header);
        if (footer is not null)
            child.ReportFooter = BuildBand(footer);
        _document.DetailReports.Add(new DetailReportBand { DataMember = dataMember, Report = child });
        return this;
    }

    /// <summary>Raporu verir; <paramref name="validate"/> ile alanlara göre denetler (hata varsa <see cref="ReportDefinitionException"/>).</summary>
    public ReportDocument Build(IReadOnlyList<ReportField>? validate = null)
    {
        if (validate is not null)
            ReportDocumentJson.EnsureValid(_document, validate);
        return _document;
    }

    private ReportDocumentBuilder Band(Action<ReportBand> set, Action<ReportBandBuilder> configure)
    {
        set(BuildBand(configure));
        return this;
    }

    private ReportBand BuildBand(Action<ReportBandBuilder> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var band = new ReportBandBuilder(_document.Page.ContentWidth);
        configure(band);
        return band.Build();
    }
}

/// <summary>Grubun başlık ve altlığı.</summary>
public sealed class ReportGroupBuilder
{
    private ReportGroup _group;
    private readonly double _width;

    internal ReportGroupBuilder(ReportGroup group, double width)
    {
        _group = group;
        _width = width;
    }

    public ReportGroupBuilder Header(Action<ReportBandBuilder> configure)
    {
        var band = new ReportBandBuilder(_width);
        configure(band);
        _group = _group with { Header = band.Build() };
        return this;
    }

    public ReportGroupBuilder Footer(Action<ReportBandBuilder> configure)
    {
        var band = new ReportBandBuilder(_width);
        configure(band);
        _group = _group with { Footer = band.Build() };
        return this;
    }

    /// <summary>Diğer ayarlar (yeni sayfada başla, ilk N, özet sıralaması …).</summary>
    public ReportGroupBuilder With(Func<ReportGroup, ReportGroup> configure)
    {
        _group = configure(_group);
        return this;
    }

    internal ReportGroup Build() => _group;
}

/// <summary>Bandın öğeleri: konumu verilmeyen öğe öncekinin sağına (aralarında <see cref="Gap"/>) yerleşir.</summary>
public sealed class ReportBandBuilder
{
    private readonly List<ReportItem> _items = [];
    private readonly double _width;
    private double _height = 6;
    private double _cursor;
    private Func<ReportBand, ReportBand>? _configure;

    internal ReportBandBuilder(double width) => _width = width;

    /// <summary>Öğeler arası boşluk (mm).</summary>
    public double Gap { get; set; } = 2;

    /// <summary>Bandın yüksekliği (mm; öğelerden kısa olamaz).</summary>
    public ReportBandBuilder Height(double millimeters)
    {
        _height = millimeters;
        return this;
    }

    /// <summary>Metin: genişlik verilmezse kalan genişlik.</summary>
    public ReportBandBuilder Text(string text, double? width = null, Func<TextItem, TextItem>? configure = null)
    {
        var item = new TextItem { Text = text };
        return Add(configure is null ? item : configure(item), width);
    }

    /// <summary>Sayfa bilgisi (varsayılan "Sayfa {0} / {1}").</summary>
    public ReportBandBuilder PageInfo(double? width = null, string format = "Sayfa {0} / {1}") => Add(new PageInfoItem { Format = format }, width);

    /// <summary>Yatay çizgi (bandın altında, tam genişlik).</summary>
    public ReportBandBuilder Line(string color = "#000000", double thickness = 0.5)
    {
        _items.Add(new LineItem { X = 0, Y = _height - 0.5, Width = _width, Height = 0, Color = color, Thickness = thickness });
        return this;
    }

    /// <summary>Hazır öğe: X verilmemişse (0) imlecin yerine konur.</summary>
    public ReportBandBuilder Item(ReportItem item, double? width = null) => Add(item, width);

    /// <summary>Bandın diğer ayarları (arka plan, kurallar, sayfa sonu, çok sütun …).</summary>
    public ReportBandBuilder With(Func<ReportBand, ReportBand> configure)
    {
        Func<ReportBand, ReportBand>? previous = _configure;
        _configure = previous is null ? configure : band => configure(previous(band));
        return this;
    }

    private ReportBandBuilder Add(ReportItem item, double? width)
    {
        double w = width ?? Math.Max(1, _width - _cursor);
        ReportItem placed = item.X == 0 ? item with { X = _cursor, Width = w } : item with { Width = width ?? item.Width };
        _items.Add(placed);
        _cursor = Math.Max(_cursor, placed.X + placed.Width + Gap);
        return this;
    }

    internal ReportBand Build()
    {
        double height = Math.Max(_height, _items.Select(i => i.Y + i.Height).DefaultIfEmpty(0).Max());
        var band = new ReportBand { Height = height, Items = [.. _items] };
        return _configure is null ? band : _configure(band);
    }
}
