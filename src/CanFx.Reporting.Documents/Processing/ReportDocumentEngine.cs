// Processing/ReportDocumentEngine.cs: Belge motoru: sıralama, bant örnekleri, ölçme, sayfalama, sayfa bilgisi.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Belge motoru. İşleme hattı (Telerik / FastReport'taki gibi):
/// <list type="number">
/// <item>Satırlar: parametreler çözülür, filtreler ve hesaplanmış alanlar uygulanır.</item>
/// <item>Sıralama: grup ifadeleri (dıştan içe), sonra detay sıralaması.</item>
/// <item>İşleme: bant örnekleri basılış sırasıyla üretilir; her örneğin satırı (alanlar) ve kapsamı (toplamaların
/// satırları: grup, rapor) vardır.</item>
/// <item>Ölçme: metinler hesaplanır ve kaydırılır; büyüyen öğe altındakileri iter, bant büyür.</item>
/// <item>Sayfalama: bantlar sayfalara yerleşir (sığmayan yeni sayfaya; grup başlığı tekrarı, bir arada tutma, sayfa
/// sonları); sayfa başlığı ve altlığı en sonda basılır, böylece <c>PageNumber()</c> / <c>TotalPages()</c> ve sayfa
/// toplamları (sayfa altlığında <c>Sum</c> o sayfanın satırları) bilinir.</item>
/// </list>
/// </summary>
public sealed class ReportDocumentEngine
{
    private readonly ReportEngineOptions _options;
    private readonly ReportFontCollection _fonts;

    /// <param name="options">Kültür, sınırlar, fonksiyonlar.</param>
    /// <param name="fonts">TrueType yazı tipleri (<see cref="ReportDocument.Font"/>); yoksa yalnızca Helvetica.</param>
    public ReportDocumentEngine(ReportEngineOptions? options = null, ReportFontCollection? fonts = null)
    {
        _options = options ?? new ReportEngineOptions();
        _fonts = fonts ?? ReportFontCollection.None;
    }

    /// <summary>Ham veriden belge üretir (parametreler çözülür, filtreler ve hesaplanmış alanlar burada uygulanır).</summary>
    /// <param name="document">Rapor.</param>
    /// <param name="data">Ham satırlar.</param>
    /// <param name="parameters">Parametre değerleri.</param>
    /// <param name="culture">
    /// Basılacak dil ve kültür; boşsa raporun kültürü (<see cref="ReportDocument.Culture"/>), o da boşsa motorun kültürü.
    /// Metinler raporun çevirilerinden (<see cref="ReportDocument.Translations"/>), biçimler bu kültürden.
    /// </param>
    /// <param name="sources">Alt raporların veri kaynakları ve adıyla verilen raporlar (alt rapor yoksa gerekmez).</param>
    /// <exception cref="ReportDefinitionException">Rapor ya da parametre değeri geçersiz.</exception>
    public PrintedDocument Render(
        ReportDocument document,
        ReportDataSet data,
        IReadOnlyDictionary<string, object?>? parameters = null,
        CultureInfo? culture = null,
        ReportDocumentSources? sources = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(data);
        sources ??= new ReportDocumentSources();
        (parameters, ReportInteraction interaction) = ReportInteraction.Split(parameters);
        sources.Interaction = interaction;
        document = interaction.ApplySort(document.WithStyleSheet(sources.StyleSheets));
        ReportDocumentJson.EnsureValid(document, data.Fields, _options.ExpressionLimits, _options.Functions, sources.Data.ToDictionary(p => p.Key, p => p.Value.Fields, StringComparer.OrdinalIgnoreCase), sources.Reports);

        ReportEngineOptions options = OptionsFor(document, culture);
        ReportDocument localized = document.Localize(options.Culture);
        ReportDefinition definition = localized.ToDefinition();
        Dictionary<string, object?> values = ReportParameterResolver
            .ResolveAsync(definition, parameters, options, lookupMatches: null, lenient: false, CancellationToken.None)
            .GetAwaiter().GetResult();
        ReportDataSet filtered = new ReportEngine(options).Filter(definition.Bind(values), data);
        return new Run(localized, filtered, values, options, sources, _fonts).Execute();
    }

    /// <summary>Süzülmüş satırlardan (hesaplanmış alanlar dahil) belge üretir; <see cref="IReportDocumentService"/> kullanır.</summary>
    internal PrintedDocument RenderFiltered(
        ReportDocument document, ReportDataSet data, IReadOnlyDictionary<string, object?> values, CultureInfo? culture = null, ReportDocumentSources? sources = null)
    {
        ReportEngineOptions options = OptionsFor(document, culture);
        sources ??= new ReportDocumentSources();
        return new Run(document.WithStyleSheet(sources.StyleSheets).Localize(options.Culture), data, values, options, sources, _fonts).Execute();
    }

    private ReportEngineOptions OptionsFor(ReportDocument document, CultureInfo? culture)
    {
        CultureInfo target = ReportDocumentLocalization.CultureOf(document, culture, _options.Culture);
        return target.Equals(_options.Culture) ? _options : _options.WithCulture(target);
    }

    /// <summary>Bağlantı güvenli mi (doğrulama için): güvenliyse kendisi, değilse boş.</summary>
    internal static string? SafeUrlOf(string? url) => Run.SafeUrl(url);

    // ================================================================ çalıştırma

    private sealed class Run
    {
        private readonly ReportDocument _document;
        private readonly ReportDataSet _data;
        private readonly IReadOnlyDictionary<string, object?> _values;
        private readonly ReportEngineOptions _options;
        private readonly CultureInfo _culture;
        private readonly DocumentScope _scope;
        private readonly Dictionary<ReportBand, CompiledBand> _bands = new(ReferenceEqualityComparer.Instance);
        private readonly object?[] _emptyRow;
        private readonly ReportDocumentSources _sources;
        private readonly ReportFontCollection _fonts;
        private readonly int _depth; // alt rapor derinliği (ana rapor 0)
        private readonly double? _contentWidth; // alt raporda öğenin genişliği

        // sayfa (pt)
        private readonly double _pageWidth;
        private double _pageHeight; // rulo kağıtta sayfalama bitince içeriğe göre kısalır
        private readonly double _left;
        private readonly double _top;
        private double _bottom;
        private readonly double _fullPageHeight; // rulo kağıtta her geçiş bu yükseklikle başlar
        private readonly Run _root; // ana rapor (alt raporlar alan adlarını onunla sıralar)
        private int _fieldSequence; // düzenlenebilir alanların sırası (ana raporda; basılırken baştan)
        private readonly double _fullBottom;

        /// <summary>Rulo kağıt: sayfa içeriğe göre uzar (yalnızca ana rapor).</summary>
        private bool RollPaper => _depth == 0 && _document.Page.RollPaper;

        public Run(
            ReportDocument document, ReportDataSet data, IReadOnlyDictionary<string, object?> values, ReportEngineOptions options,
            ReportDocumentSources sources, ReportFontCollection fonts, int depth = 0, double? contentWidth = null, Run? parent = null)
        {
            _fonts = fonts;
            _root = parent?._root ?? this;
            if (depth > ReportDocumentSources.MaxDepth)
                throw new ReportDefinitionException(ReportText.Format("Alt raporlar çok derin iç içe (sınır {0}): rapor kendini çağırıyor olabilir.", ReportDocumentSources.MaxDepth));
            _sources = sources;
            _depth = depth;
            _contentWidth = contentWidth;
            _document = document;
            _data = data;
            _values = values;
            _options = options;
            _culture = options.Culture;
            _scope = DocumentScope.Create(document, data.Fields, ReportParameterResolver.Bindings(document.Parameters, values), _culture, options.ExpressionLimits, options.Functions, parent?._scope.Plain);
            _emptyRow = new object?[data.Fields.Count];

            (double width, double height) = document.Page.PaperMillimeters;
            _pageWidth = TextLayout.Millimeters(width);
            _pageHeight = TextLayout.Millimeters(depth == 0 && document.Page.RollPaper ? Math.Max(50, document.Page.RollPaperMaxLength) : height);
            _left = TextLayout.Millimeters(document.Page.MarginLeft);
            _top = TextLayout.Millimeters(document.Page.MarginTop);
            _bottom = _pageHeight - TextLayout.Millimeters(document.Page.MarginBottom);
            _fullPageHeight = _pageHeight;
            _fullBottom = _bottom;
        }

        /// <summary>
        /// Metin ölçüsü: ailenin (yoksa raporun varsayılanı) TrueType ölçüleri; aile eklenmemişse Helvetica. İkinci değer
        /// basılan aile (Helvetica için boş).
        /// </summary>
        internal (Func<string, double> Measure, string? Family) Measurer(string? family, bool bold, bool italic, double size)
        {
            string? name = string.IsNullOrWhiteSpace(family) ? _document.Font : family;
            if (_fonts.Face(name, bold, italic) is { } face)
                return (text => face.Width(text, size), name!.Trim());
            return (text => TextLayout.Width(text, bold, size), null);
        }

        /// <summary>Sayfalama geçişi (ilerleme bildirimi için).</summary>
        internal int Pass { get; private set; } = 1;

        /// <summary>İçindekiler öğesinin girdileri (metin, düzey, sayfa); ilk geçişte boş.</summary>
        internal IReadOnlyList<(string Text, int Level, int Page)> TocEntries { get; private set; } = [];

        public PrintedDocument Execute()
        {
            if (_depth > 0 || !_document.Bands.Any(b => ReportItems.Flatten(b.Band.Items).Any(e => e.Item is TableOfContentsItem)))
                return ExecuteOnce();

            // İçindekiler: 1. geçiş girdileri (sayısı) verir, 2. geçiş öğenin yüksekliğiyle doğru sayfaları, 3. geçiş numaraları basar.
            PrintedDocument document = ExecuteOnce();
            for (int pass = 0; pass < 2; pass++)
            {
                TocEntries = Flatten(document.Bookmarks, 0).ToList();
                Pass = pass + 2;
                document = ExecuteOnce();
            }

            return document;

            static IEnumerable<(string, int, int)> Flatten(IReadOnlyList<PrintedBookmark> marks, int level) =>
                marks.SelectMany(m => new[] { (m.Text, level, m.Page) }.Concat(Flatten(m.Children, level + 1)));
        }

        /// <summary>PDF alan adına uygun kimlik: harf, rakam, alt çizgi.</summary>
        private static string FieldId(string? id)
        {
            string clean = string.Concat((id ?? "alan").Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_'));
            return clean.Length == 0 ? "alan" : clean;
        }

        private PrintedDocument ExecuteOnce()
        {
            (_pageHeight, _bottom) = (_fullPageHeight, _fullBottom); // rulo kağıt önceki geçişte kısalmış olabilir
            List<object?[]> rows = Sorted();
            _allRows = rows;
            List<Instance> instances = Instances(rows);

            Paginator paginator = new(this);
            foreach (Instance instance in instances)
                paginator.Add(instance);
            List<PrintedPage> pages = paginator.Finish(rows);
            bool rightToLeft = _depth == 0 && (_document.RightToLeft ?? _culture.TextInfo.IsRightToLeft);
            if (rightToLeft)
                pages = pages.ConvertAll(p => p with { Elements = p.Elements.Select(e => Mirrored(e, _pageWidth)).ToList() });

            ReportPage setup = _document.Page;
            double marginLeft = TextLayout.Millimeters(setup.MarginLeft), marginRight = TextLayout.Millimeters(setup.MarginRight);
            return new PrintedDocument(_pageWidth, _pageHeight, pages)
            {
                Margins = new PrintedMargins(
                    rightToLeft ? marginRight : marginLeft, TextLayout.Millimeters(setup.MarginTop), rightToLeft ? marginLeft : marginRight, TextLayout.Millimeters(setup.MarginBottom)),
                RightToLeft = rightToLeft,
                Title = _document.Title,
                Culture = _culture.Name,
                Parameters = _values,
                RowCount = rows.Count,
                Bookmarks = BookmarkTree(pages),
                ExportOptions = _document.ExportOptions,
            };
        }

        /// <summary>Sağdan sola düzen: öğe sayfa genişliğinde yatay aynalanır (metin ve görüntü içeriği çevrilmez).</summary>
        private static PrintedElement Mirrored(PrintedElement element, double pageWidth)
        {
            double x = pageWidth - element.X - element.Width;
            return element switch
            {
                PrintedText text => text with
                {
                    X = x,
                    Align = text.Align switch { TextAlign.Left => TextAlign.Right, TextAlign.Right => TextAlign.Left, _ => text.Align },
                    BorderLeft = text.BorderRight,
                    BorderRight = text.BorderLeft,
                },
                PrintedLine line => line with { X = pageWidth - line.X, Width = -line.Width },
                PrintedPath path => path with { X = x, Points = path.Points.Select(p => new PrintedPoint(path.Width - p.X, p.Y)).ToList() },
                PrintedImage image => image with { X = x, ImageX = image.Width - image.ImageX - image.ImageWidth },
                _ => element with { X = x },
            };
        }

        /// <summary>Yer imli öğelerden belge haritası: sayfa sırasıyla, düzeyi düşük olanın altına (bölünen öğe bir kez).</summary>
        private static List<PrintedBookmark> BookmarkTree(List<PrintedPage> pages)
        {
            var roots = new List<BookmarkNode>();
            var open = new List<BookmarkNode>();
            (string Text, int Level)? previous = null;
            foreach (PrintedPage page in pages)
            {
                foreach (PrintedElement element in page.Elements)
                {
                    if (element.Bookmark is not { Length: > 0 } text || element.IsPageBand)
                        continue;
                    if (previous == (text, element.BookmarkLevel))
                        continue; // sayfa sonunda bölünen öğenin ikinci parçası
                    previous = (text, element.BookmarkLevel);
                    var node = new BookmarkNode(text, page.Number, element.Y, element.BookmarkLevel);
                    while (open.Count > 0 && open[^1].Level >= node.Level)
                        open.RemoveAt(open.Count - 1);
                    (open.Count > 0 ? open[^1].Children : roots).Add(node);
                    open.Add(node);
                }
            }

            return roots.Select(n => n.ToPrinted()).ToList();
        }

        private sealed record BookmarkNode(string Text, int Page, double Y, int Level)
        {
            public List<BookmarkNode> Children { get; } = [];

            public PrintedBookmark ToPrinted() => new(Text, Page, Y) { Children = Children.Select(c => c.ToPrinted()).ToList() };
        }

        /// <summary>
        /// Alt rapor olarak basar: bantlar sayfalanmadan alt alta (sayfa başlığı ve altlığı yok). Koordinatlar öğenin içinde.
        /// Tabloların kimlikleri yeniden verilir (aynı bantta birden çok tablo olabilir).
        /// </summary>
        public (List<PrintedElement> Elements, double Height) Flow()
        {
            List<object?[]> rows = Sorted();
            _allRows = rows;
            var parts = new List<PrintedElement>();
            double y = 0;
            int groups = 0;

            // Çok sütunlu detay: alt raporda sayfa yok, satır satır (soldan sağa) dizilir; satırın en yüksek bandı kadar inilir.
            Instance? columnRun = null;
            int column = 0;
            double rowHeight = 0;
            double verticalX = 0, verticalHeight = 0; // dikey bantlar: şeritte soldan sağa
            foreach (Instance instance in Instances(rows))
            {
                if (instance.Kind is BandKind.VerticalHeader or BandKind.VerticalDetail or BandKind.VerticalTotal or BandKind.VerticalEnd)
                {
                    if (instance.Kind == BandKind.VerticalEnd)
                    {
                        y += verticalHeight;
                        (verticalX, verticalHeight) = (0, 0);
                        continue;
                    }

                    Measured strip = Measure(instance, new ReportEvaluationContext { TimeProvider = _options.TimeProvider, Rows = instance.Rows });
                    if (strip.IsHidden)
                        continue;
                    double width = instance.Band!.Width ?? ContentWidth;
                    if (verticalX > 0 && verticalX + width > ContentWidth + 0.01)
                    {
                        y += verticalHeight; // alt rapor: yeni şerit (başlık tekrarlanmaz)
                        (verticalX, verticalHeight) = (0, 0);
                    }

                    foreach (PrintedElement element in strip.Elements)
                    {
                        if (element is not PrintedPageBreak)
                            parts.Add(element with { X = element.X + verticalX, Y = element.Y + y });
                    }

                    verticalX += width;
                    verticalHeight = Math.Max(verticalHeight, strip.Height);
                    continue;
                }

                bool columned = instance is { IsDetailRow: true, Band.Columns: > 1 };
                if (columnRun is not null && (!columned || !ReferenceEquals(columnRun.Band, instance.Band) || !ReferenceEquals(columnRun.Rows, instance.Rows)))
                {
                    y += column > 0 ? rowHeight : 0;
                    (columnRun, column, rowHeight) = (null, 0, 0);
                }

                if (instance.Band is null)
                    continue;
                Measured measured = Measure(instance, new ReportEvaluationContext { TimeProvider = _options.TimeProvider, Rows = instance.Rows });
                if (measured.IsHidden)
                    continue;
                double x = columned ? column * instance.Band.ColumnStep : 0;

                var ids = new Dictionary<int, int>();
                foreach (PrintedElement element in measured.Elements)
                {
                    int? group = null;
                    if (element.RepeatGroup is { } original)
                    {
                        if (!ids.TryGetValue(original, out int id))
                            ids[original] = id = ++groups;
                        group = id;
                    }

                    if (element is PrintedPageBreak)
                        continue; // alt raporda sayfa yok
                    parts.Add(element with { X = element.X + x, Y = element.Y + y, RepeatGroup = group });
                }

                if (columned)
                {
                    columnRun = instance;
                    rowHeight = Math.Max(rowHeight, measured.Height);
                    if (++column == instance.Band.Columns)
                    {
                        y += rowHeight;
                        (column, rowHeight) = (0, 0);
                    }

                    continue;
                }

                y += measured.Height;
            }

            if (column > 0)
                y += rowHeight;
            return (parts, y);
        }

        // ------------------------------------------------------------ sıralama ve bant örnekleri

        private List<object?[]> Sorted()
        {
            var rows = _data.Rows.ToList();
            object?[] sample = rows.Count > 0 ? rows[0] : _emptyRow;
            var keys = _document.Groups.Select(g => (Expression: ReportExpression.Parse(g.Expression, _scope.Plain), Descending: Direction(g.Descending, g.DescendingExpression, sample)))
                .Concat(_document.Sort.Select(s => (Expression: ReportExpression.Parse(s.Expression, _scope.Plain), Descending: Direction(s.Descending, s.DescendingExpression, sample))))
                .ToArray();
            if (keys.Length == 0)
                return rows;

            var evaluated = rows.Select((row, index) => (Row: row, Index: index, Keys: keys.Select(k => k.Expression.Evaluate(row, _options.TimeProvider)).ToArray())).ToList();

            // Sıralamasız grup: değer yerine "kaçıncı art arda dizi" (veri sırasında değer değiştikçe artar).
            for (int g = 0; g < _document.Groups.Count; g++)
            {
                if (!_document.Groups[g].Unsorted)
                    continue;
                decimal run = 0;
                object? previous = null;
                for (int i = 0; i < evaluated.Count; i++)
                {
                    object? value = evaluated[i].Keys[g];
                    if (i > 0 && !ReportValue.AreEqual(value, previous))
                        run++;
                    previous = value;
                    evaluated[i].Keys[g] = run;
                }
            }

            CompareInfo compare = _culture.CompareInfo;
            evaluated.Sort((a, b) =>
            {
                for (int k = 0; k < keys.Length; k++)
                {
                    int result = ReportValue.Compare(a.Keys[k], b.Keys[k], compare);
                    if (result != 0)
                        return keys[k].Descending ? -result : result;
                }

                return a.Index.CompareTo(b.Index); // kararlı
            });
            List<object?[]> sorted = evaluated.Select(e => e.Row).ToList();
            return _document.Groups.Any(g => !string.IsNullOrWhiteSpace(g.SortExpression) || g.Top is not null)
                ? Arrange(sorted, 0, keys.Take(_document.Groups.Count).Select(k => k.Expression).ToArray())
                : sorted;
        }

        // ------------------------------------------------------------ detay raporları

        private List<DetailRun>? _details;

        private List<DetailRun> Details => _details ??= _document.DetailReports.Select(CreateDetail).ToList();

        /// <summary>
        /// Ana satırın detay raporları: ilişkili alt satırların bant örnekleri ana listeye eklenir. Alt raporun rapor başlığı
        /// ve altlığı sıradan bant olarak, detay satırları sayfa toplamlarına girmeden yerleşir.
        /// </summary>
        private void AddDetailReports(List<Instance> list, object?[] row)
        {
            foreach (DetailRun detail in Details)
            {
                object? key = detail.Key(row);
                List<object?[]> children = key is not null && detail.Index.TryGetValue(key, out List<object?[]>? found) ? found : [];
                if (children.Count == 0 && !detail.Definition.PrintWhenEmpty)
                    continue;
                foreach (Instance child in detail.Child.Instances(children))
                {
                    list.Add(child switch
                    {
                        { IsDetailRow: true } => child with { CountsOnPage = false, Parent = row },
                        { Kind: BandKind.ReportHeader or BandKind.ReportFooter } => child with { Kind = BandKind.Detail, Parent = row },
                        _ => child with { Parent = row },
                    });
                }
            }
        }

        /// <summary>Detay raporunun çalıştırması: alt kaynak bir kez süzülür, sıralanır ve alt anahtara göre dizinlenir.</summary>
        private DetailRun CreateDetail(DetailReportBand definition)
        {
            ReportDocument child = definition.Prepare(_document).Localize(_culture);
            if (!string.IsNullOrWhiteSpace(definition.DataMember))
                return CreateMemberDetail(definition, child);
            if (string.IsNullOrWhiteSpace(child.DataSource) || !_sources.Data.TryGetValue(child.DataSource, out ReportDataSet? data))
                throw new ReportDefinitionException(ReportText.Format("Detay raporunun veri kaynağı verilmedi: '{0}'.", child.DataSource));
            ReportDataSet filtered = new ReportEngine(_options).Filter(child.ToDefinition().Bind(_values), data);
            var run = new Run(child, filtered, _values, _options, _sources, _fonts, _depth + 1, ContentWidth, this);
            List<object?[]> sorted = run.Sorted();
            run._allRows = sorted;

            ReportExpression childKey = ReportExpression.Parse(definition.ChildKey!, run._scope.Plain);
            var index = new Dictionary<object, List<object?[]>>();
            foreach (object?[] source in sorted)
            {
                if (ReportValue.Normalize(childKey.Evaluate(source, _options.TimeProvider)) is not { } key)
                    continue;
                if (!index.TryGetValue(key, out List<object?[]>? bucket))
                    index[key] = bucket = [];
                bucket.Add(source);
            }

            ReportExpression parentKey = ReportExpression.Parse(definition.ParentKey!, _scope.Plain);
            return new DetailRun(definition, run, row => ReportValue.Normalize(parentKey.Evaluate(row, _options.TimeProvider)), index);
        }

        /// <summary>
        /// İç içe koleksiyondan detay: bütün ana satırların öğeleri tek veride (sonda ana satırın sırası), bir kez süzülür ve
        /// sıralanır, ana satıra göre dizinlenir.
        /// </summary>
        private DetailRun CreateMemberDetail(DetailReportBand definition, ReportDocument child)
        {
            int column = _data.IndexOf(definition.DataMember!);
            if (column < 0 || _data.Fields[column].Items is not { } itemFields)
                throw new ReportDefinitionException(ReportText.Format("{0}: '{1}' alanı iç içe koleksiyon değil.", "DetailReports", definition.DataMember));

            var masters = new Dictionary<object?[], decimal>(ReferenceEqualityComparer.Instance);
            var items = new List<object?[]>();
            for (int i = 0; i < _data.Rows.Count; i++)
            {
                object?[] master = _data.Rows[i];
                masters[master] = i;
                if (master[column] is not ReportDataSet nested)
                    continue;
                foreach (object?[] item in nested.Rows)
                {
                    var row = new object?[itemFields.Count + 1];
                    Array.Copy(item, row, Math.Min(item.Length, itemFields.Count));
                    row[^1] = (decimal)i;
                    items.Add(row);
                }
            }

            var data = new ReportDataSet([.. itemFields, new ReportField(MasterField, ReportDataType.Number)], items);
            ReportDataSet filtered = new ReportEngine(_options).Filter(child.ToDefinition().Bind(_values), data);
            var run = new Run(child, filtered, _values, _options, _sources, _fonts, _depth + 1, ContentWidth, this);
            List<object?[]> sorted = run.Sorted();
            run._allRows = sorted;

            int key = itemFields.Count;
            var index = new Dictionary<object, List<object?[]>>();
            foreach (object?[] source in sorted)
            {
                if (source[key] is not { } owner)
                    continue;
                if (!index.TryGetValue(owner, out List<object?[]>? bucket))
                    index[owner] = bucket = [];
                bucket.Add(source);
            }

            return new DetailRun(definition, run, row => masters.TryGetValue(row, out decimal i) ? (object?)i : null, index);
        }

        /// <summary>İç içe koleksiyon detayında öğe satırının ana satır sırası (gizli alan).</summary>
        private const string MasterField = "__master";

        private sealed record DetailRun(DetailReportBand Definition, Run Child, Func<object?[], object?> Key, Dictionary<object, List<object?[]>> Index);

        /// <summary>Yön ifadesi verilmişse parametrelerle bir kez hesaplanır (doğruysa azalan).</summary>
        private bool Direction(bool descending, string? expression, object?[] sample) =>
            string.IsNullOrWhiteSpace(expression) ? descending : ReportValue.IsTrue(ReportExpression.Parse(expression, _scope.Plain).Evaluate(sample, _options.TimeProvider));

        /// <summary>
        /// Grupları toplamlarına göre sıralar ve ilk N'i bırakır (düzey düzey, iç gruplar kendi içinde): sıralı satırlar
        /// gruplara bölünür, gruplar <see cref="ReportGroup.SortExpression"/> ile sıralanır (kararlı), satırlar yeniden dizilir.
        /// </summary>
        private List<object?[]> Arrange(List<object?[]> rows, int level, ReportExpression[] groupKeys)
        {
            if (level == groupKeys.Length || rows.Count == 0)
                return rows;
            ReportGroup group = _document.Groups[level];
            var parts = new List<List<object?[]>>();
            int start = 0;
            while (start < rows.Count)
            {
                object? key = groupKeys[level].Evaluate(rows[start], _options.TimeProvider);
                int end = start + 1;
                while (end < rows.Count && ReportValue.AreEqual(groupKeys[level].Evaluate(rows[end], _options.TimeProvider), key))
                    end++;
                parts.Add(Arrange(rows.GetRange(start, end - start), level + 1, groupKeys));
                start = end;
            }

            if (!string.IsNullOrWhiteSpace(group.SortExpression))
            {
                ReportExpression summary = ReportExpression.Parse(group.SortExpression, _scope.Aggregates);
                CompareInfo compare = _culture.CompareInfo;
                var ranked = parts
                    .Select((part, index) => (Part: part, Index: index, Value: summary.Evaluate(part[0], new ReportEvaluationContext { TimeProvider = _options.TimeProvider, Rows = part })))
                    .ToList();
                ranked.Sort((a, b) =>
                {
                    int result = ReportValue.Compare(a.Value, b.Value, compare);
                    return result != 0 ? (group.SortDescending ? -result : result) : a.Index.CompareTo(b.Index);
                });
                parts = ranked.Select(r => r.Part).ToList();
            }

            if (group.Top is int top)
                parts = parts.Take(Math.Max(0, top)).ToList();
            return parts.SelectMany(p => p).ToList();
        }

        /// <summary>Basılış sırasıyla bant örnekleri ve grup sınırları.</summary>
        private List<Instance> Instances(List<object?[]> rows)
        {
            var list = new List<Instance>();
            object?[] first = rows.Count > 0 ? rows[0] : _emptyRow;
            if (_document.ReportHeader is { } reportHeader)
                list.Add(Instance.ForBand(Compiled(reportHeader), BandKind.ReportHeader, first, rows));

            if (rows.Count == 0)
            {
                if (_document.NoData is { } noData)
                    list.Add(Instance.ForBand(Compiled(noData), BandKind.NoData, _emptyRow, rows));
            }
            else
            {
                ReportExpression[] groupKeys = _document.Groups.Select(g => ReportExpression.Parse(g.Expression, _scope.Plain)).ToArray();
                Emit(list, rows, 0, groupKeys, string.Empty);
            }

            if (_document.ReportFooter is { } reportFooter)
                list.Add(Instance.ForBand(Compiled(reportFooter), BandKind.ReportFooter, rows.Count > 0 ? rows[^1] : _emptyRow, rows));
            return list;
        }

        private void Emit(List<Instance> list, List<object?[]> rows, int level, ReportExpression[] groupKeys, string path)
        {
            if (level == groupKeys.Length && _document.VerticalBands is { Detail: { } verticalDetail } vertical)
            {
                // Dikey bantlar: başlık sütunu, satır başına sütun, toplam sütunu (sayfalayıcı soldan sağa dizer).
                if (vertical.Header is { } verticalHeader)
                    list.Add(Instance.ForBand(Compiled(verticalHeader), BandKind.VerticalHeader, rows[0], rows));
                for (int i = 0; i < rows.Count; i++)
                    list.Add(Instance.ForBand(Compiled(verticalDetail), BandKind.VerticalDetail, rows[i], rows) with { IsDetailRow = true, RowNumber = i + 1 });
                if (vertical.Total is { } verticalTotal)
                    list.Add(Instance.ForBand(Compiled(verticalTotal), BandKind.VerticalTotal, rows[^1], rows));
                list.Add(Instance.ForBand(Compiled(verticalDetail), BandKind.VerticalEnd, rows[^1], rows) with { CountsOnPage = false });
                return;
            }

            if (level == groupKeys.Length)
            {
                CompiledBand? band = _document.Detail is { } detail && !Collapsed(detail, level) ? Compiled(detail) : null;
                if (band is null && _document.DetailReports.Count == 0)
                    return;
                for (int i = 0; i < rows.Count; i++)
                {
                    if (band is not null)
                        list.Add(Instance.ForBand(band, BandKind.Detail, rows[i], rows) with { IsDetailRow = true, RowNumber = i + 1 });
                    AddDetailReports(list, rows[i]);
                }

                return;
            }

            ReportGroup group = _document.Groups[level];
            int start = 0;
            int ordinal = 0;
            while (start < rows.Count)
            {
                object? key = groupKeys[level].Evaluate(rows[start], _options.TimeProvider);
                int end = start + 1;
                while (end < rows.Count && ReportValue.AreEqual(groupKeys[level].Evaluate(rows[end], _options.TimeProvider), key))
                    end++;
                List<object?[]> part = rows.GetRange(start, end - start);

                // Grup yolu: dıştan içe anahtarlar (açılır bantların durumu bununla tutulur).
                string groupPath = (path.Length == 0 ? string.Empty : path + "/") + (ReportValue.ToText(ReportValue.Normalize(key), CultureInfo.InvariantCulture) ?? "∅");
                GroupPaths[level] = $"{level}:{groupPath}";

                list.Add(Instance.Start(group, level, ordinal++));
                if (group.Header is { } header && !Collapsed(header, level))
                    list.Add(Instance.ForBand(Compiled(header), BandKind.GroupHeader, part[0], part) with { Level = level, DrillKey = GroupPaths[level] });
                Emit(list, part, level + 1, groupKeys, groupPath);
                if (group.Footer is { } footer && !Collapsed(footer, level))
                    list.Add(Instance.ForBand(Compiled(footer), BandKind.GroupFooter, part[^1], part) with { Level = level, KeepWithPrevious = group.FooterWithLastDetail });
                list.Add(Instance.End(group, level));
                start = end;
            }
        }

        /// <summary>Raporun sıralı satırları (rapor kapsamlı yürüyen toplamlar için).</summary>
        private IReadOnlyList<object?[]>? _allRows;

        // ------------------------------------------------------------ açılır bantlar

        private string?[]? _pathsStore;

        /// <summary>Düzey başına o anki grubun anahtarı (<c>düzey:dış/iç</c>).</summary>
        private string?[] GroupPaths => _pathsStore ??= new string?[_document.Groups.Count];

        private Dictionary<string, int>? _drillControls;

        /// <summary>Açılır bantların denetim öğeleri: öğe adı → bulunduğu grup başlığının düzeyi.</summary>
        internal Dictionary<string, int> DrillControls => _drillControls ??= BuildDrillControls();

        private Dictionary<string, int> BuildDrillControls()
        {
            var controls = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var wanted = _document.Bands.Select(b => b.Band.DrillDownControl).OfType<string>().Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (int g = 0; g < _document.Groups.Count; g++)
            {
                foreach ((_, ReportItem item) in ReportItems.Flatten(_document.Groups[g].Header?.Items ?? []))
                {
                    if (item.Name is { Length: > 0 } name && wanted.Contains(name))
                        controls.TryAdd(name, g);
                }
            }

            return controls;
        }

        /// <summary>Bant bu grup için kapalı mı: denetleyen grup dışta ve durumu (varsayılan ya da tersi) kapalı.</summary>
        private bool Collapsed(ReportBand band, int level)
        {
            if (band.DrillDownControl is not { Length: > 0 } control || !DrillControls.TryGetValue(control, out int owner) || owner >= level)
                return false;
            return GroupPaths[owner] is { } key && !_sources.Interaction.Expanded(key, band.DrillDownExpanded);
        }

        private CompiledBand Compiled(ReportBand band)
        {
            if (!_bands.TryGetValue(band, out CompiledBand? compiled))
            {
                compiled = new CompiledBand(band, this);
                _bands[band] = compiled;
            }

            return compiled;
        }

        // ------------------------------------------------------------ ölçme

        /// <summary>Bandı ölçer: öğeleri hesaplar, metinleri kaydırır, büyüyenlere göre aşağıdakileri iter.</summary>
        /// <summary>Bant ve alt bantları (<see cref="ReportBand.SubBands"/>) alt alta: tek parça.</summary>
        private Measured Measure(Instance instance, ReportEvaluationContext context)
        {
            Measured main = MeasureBand(instance, context);
            CompiledBand[] subs = instance.Band!.SubBands;
            if (subs.Length == 0)
                return main;

            double height = main.Height;
            var elements = new List<PrintedElement>(main.Elements);
            bool any = !main.IsHidden;
            foreach (CompiledBand sub in subs)
            {
                Measured part = Measure(instance with { Band = sub }, context);
                if (part.IsHidden)
                    continue;
                any = true;
                elements.AddRange(part.Elements.Select(e => e with { Y = e.Y + height }));
                height += part.Height;
            }

            return any ? new Measured(height, elements) : Measured.Hidden;
        }

        private Measured MeasureBand(Instance instance, ReportEvaluationContext context)
        {
            CompiledBand band = instance.Band!;
            context = context with { RowNumber = instance.RowNumber, AllRows = band.Owner._allRows, Parent = instance.Parent ?? context.Parent };
            if (band.Visible is { } visible && !ReportValue.IsTrue(visible.Evaluate(instance.Row, context)))
                return Measured.Hidden;
            if (band.Rules.Length > 0 && StyleRules.Match(band.Rules, instance.Row, context).Visible == false)
                return Measured.Hidden;

            int autoLevel = instance.Kind switch
            {
                BandKind.GroupHeader or BandKind.GroupFooter => instance.Level,
                BandKind.Detail => _document.Groups.Count,
                _ => 0,
            };
            var layouts = new List<(CompiledItem Item, double Y, double Height, double DesignBottom, double Delta, ItemLayout Layout)>();
            foreach (CompiledItem item in band.Items)
            {
                if (item.Visible is { } itemVisible && !ReportValue.IsTrue(itemVisible.Evaluate(instance.Row, context)))
                    continue;
                if (item.HiddenByRules(instance.Row, context))
                    continue;
                ItemLayout layout = item.Layout(instance.Row, context);
                layouts.Add((item, item.Y, layout.Height, item.Y + item.DesignHeight, layout.Height - item.DesignHeight, layout));
            }

            // İtme: bir öğe, üstünde kalan ve yatayda çakışan öğelerin büyümesi kadar aşağı kayar (zincirleme).
            layouts.Sort((a, b) => a.Y.CompareTo(b.Y));
            var shifts = new double[layouts.Count];
            for (int j = 0; j < layouts.Count; j++)
            {
                double shift = 0;
                bool any = false;
                for (int i = 0; i < j; i++)
                {
                    if (layouts[i].DesignBottom <= layouts[j].Y + 0.01 && Overlaps(layouts[i].Item, layouts[j].Item))
                    {
                        double candidate = shifts[i] + layouts[i].Delta;
                        shift = any ? Math.Max(shift, candidate) : candidate;
                        any = true;
                    }
                }

                shifts[j] = any && band.Band.CanGrow ? (band.Band.CanShrink ? shift : Math.Max(0, shift)) : 0;
            }

            double contentBottom = 0;
            var elements = new List<PrintedElement>(layouts.Count);
            var anchored = new List<(int Start, int End, VerticalAnchor Anchor)>();
            for (int j = 0; j < layouts.Count; j++)
            {
                int first = elements.Count;
                double y = layouts[j].Y + shifts[j];
                double height = band.Band.CanGrow ? layouts[j].Height : Math.Min(layouts[j].Height, layouts[j].Item.DesignHeight);
                contentBottom = Math.Max(contentBottom, y + height);
                Navigation? navigation = layouts[j].Item.Navigate(instance.Row, context, autoLevel);
                if (layouts[j].Item.Interactive(instance, this) is { } interactive)
                    navigation = navigation is null ? new Navigation(interactive, null, null, 0) : navigation with { Link = interactive };
                if (layouts[j].Layout.Parts is { } parts)
                {
                    // Çok parçalı öğe (Matrix): parçalar öğenin içinde konumlu; bant büyümüyorsa taşan parçalar atılır.
                    bool firstPart = true;
                    foreach (PrintedElement part in parts)
                    {
                        if (part.Y + part.Height <= height + 0.01)
                        {
                            PrintedElement placed = part with { X = part.X + layouts[j].Item.X, Y = part.Y + y, RepeatGroup = part.RepeatGroup is null ? null : (j * 1000) + part.RepeatGroup.Value };
                            elements.Add(Leveled(navigation is null ? placed : navigation.Apply(placed, firstPart), autoLevel));
                            firstPart = false;
                        }
                    }

                    if (layouts[j].Item.Anchor is VerticalAnchor.Bottom or VerticalAnchor.Both)
                        anchored.Add((first, elements.Count, layouts[j].Item.Anchor));
                    Unpublish(elements, first, layouts[j].Item);
                    BeforePrint(elements, first, layouts[j].Item, instance);
                    continue;
                }

                PrintedElement element = layouts[j].Layout.Element! with { Y = y, Height = height };
                if (element is PrintedText text && height < layouts[j].Height)
                    element = Clip(text);
                elements.Add(Leveled(navigation is null ? element : navigation.Apply(element, true), autoLevel));
                if (layouts[j].Item.Anchor is VerticalAnchor.Bottom or VerticalAnchor.Both)
                    anchored.Add((first, elements.Count, layouts[j].Item.Anchor));
                Unpublish(elements, first, layouts[j].Item);
                BeforePrint(elements, first, layouts[j].Item, instance);
            }

            double bandHeight = band.Height;
            if (band.Band.CanGrow)
                bandHeight = Math.Max(bandHeight, contentBottom);
            if (band.Band.CanShrink)
                bandHeight = Math.Min(bandHeight, contentBottom);

            // Çapa: bant tasarımdan uzunsa alta yapışanlar kayar, iki uca yapışanlar uzar (bandı aşmadan).
            double growth = bandHeight - band.Height;
            if (growth > 0.01)
            {
                foreach ((int start, int end, VerticalAnchor anchor) in anchored)
                {
                    for (int e = start; e < end; e++)
                    {
                        PrintedElement element = elements[e];
                        if (element.Y + element.Height + growth > bandHeight + 0.01)
                            continue; // kendisi büyüyerek bandı uzatan öğe
                        elements[e] = anchor == VerticalAnchor.Bottom || end - start > 1
                            ? element with { Y = element.Y + growth }
                            : element with { Height = element.Height + growth };
                    }
                }
            }

            // Arka plan en altta.
            // Öncelik: ifade > kural > tek/çift satır biçimi > bandın değeri.
            string? background = band.Bindings?.Evaluate(instance.Row, context).Background
                ?? StyleRules.Match(band.Rules, instance.Row, context).Background
                ?? StyleRules.Parity(band.Odd, band.Even, context.RowNumber)?.Background
                ?? band.Background;
            if (band.Band.BorderWidth > 0)
                elements.Insert(0, new PrintedRectangle(0, 0, band.Width ?? ContentWidth, bandHeight) { BorderColor = band.Band.BorderColor ?? "#000000", BorderWidth = band.Band.BorderWidth, Dash = band.Band.BorderDash });
            if (background is not null)
                elements.Insert(0, new PrintedRectangle(0, 0, band.Width ?? ContentWidth, bandHeight) { Fill = background });

            return new Measured(bandHeight, elements);
        }

        /// <summary>Büyümeyen kutuya sığmayan satırlar atılır.</summary>
        private static PrintedText Clip(PrintedText text)
        {
            int fit = Math.Max(1, (int)Math.Floor((text.Height - (2 * text.Padding) + 0.01) / text.LineHeight));
            return fit >= text.Lines.Count ? text : text with { Lines = text.Lines.Take(fit).ToArray() };
        }

        /// <summary>Panel içindeki yer imlerinin düzeyi (bandından) burada belli olur.</summary>
        private static PrintedElement Leveled(PrintedElement element, int autoLevel) =>
            element.Bookmark is not null && element.BookmarkLevel < 0 ? element with { BookmarkLevel = autoLevel } : element;

        /// <summary>
        /// Dışa aktarılmayan öğenin parçaları işaretlenir; erişilebilir açıklama ilk parçaya. Düzenlenebilir öğenin ilk parçası
        /// (metin ya da onay kutusunun kutusu) alan olur, onay işareti alanın parçası.
        /// </summary>
        private void Unpublish(List<PrintedElement> elements, int first, CompiledItem item)
        {
            if (item.Alt is { Length: > 0 } alt && first < elements.Count)
                elements[first] = elements[first] with { Alt = alt };
            if (item.EditOptions is { Enabled: true } edit && first < elements.Count)
            {
                string name = string.Create(CultureInfo.InvariantCulture, $"{FieldId(edit.Id ?? item.Name)}_{++_root._fieldSequence}");
                PrintedElement head = elements[first];
                if (item.IsCheckBox)
                {
                    bool isChecked = elements.Skip(first + 1).Any(e => e is PrintedPath);
                    elements[first] = head with { Field = new PrintedField(name, PrintedFieldKind.CheckBox) { GroupId = edit.GroupId, ReadOnly = edit.ReadOnly, Checked = isChecked } };
                    for (int k = first + 1; k < elements.Count; k++)
                    {
                        if (elements[k] is not PrintedText)
                            elements[k] = elements[k] with { FieldPart = name };
                    }
                }
                else if (head is PrintedText text)
                {
                    elements[first] = text with { Field = new PrintedField(name, PrintedFieldKind.Text) { ReadOnly = edit.ReadOnly, Value = string.Join('\n', text.Lines) } };
                }
            }

            if (item.CanPublish)
                return;
            for (int k = first; k < elements.Count; k++)
                elements[k] = elements[k] with { IsUnpublished = true };
        }

        /// <summary>Kod kancası (<see cref="ReportDocumentSources.BeforePrint"/>): parça değiştirilir ya da atılır.</summary>
        private void BeforePrint(List<PrintedElement> elements, int first, CompiledItem item, Instance instance)
        {
            if (_sources.BeforePrint is not { } hook)
                return;
            object?[] row = instance.Row;
            object? Field(string name)
            {
                int index = _data.IndexOf(name);
                return index >= 0 && index < row.Length ? row[index] : null;
            }

            for (int k = first; k < elements.Count; k++)
            {
                var e = new ReportPrintEvent(item.Name, instance.Kind.ToString(), instance.RowNumber, elements[k], Field);
                hook(e);
                // Atılan parça boş kutu olur (çapa aralıklarının sırası bozulmasın; çizilecek bir şeyi yok).
                elements[k] = e.Cancel ? new PrintedRectangle(elements[k].X, elements[k].Y, 0, 0) { IsDecoration = true } : e.Element;
            }
        }

        /// <summary>Öğenin bağlantısı, çapası ve yer imi (satıra göre hesaplanmış).</summary>
        private sealed record Navigation(string? Link, string? Anchor, string? Bookmark, int Level)
        {
            /// <summary>Yer imi ve çapa yalnızca ilk parçaya, bağlantı her parçaya.</summary>
            public PrintedElement Apply(PrintedElement element, bool first) => element with
            {
                Link = Link ?? element.Link,
                Anchor = first ? Anchor ?? element.Anchor : element.Anchor,
                Bookmark = first ? Bookmark ?? element.Bookmark : element.Bookmark,
                BookmarkLevel = first && Bookmark is not null ? Level : element.BookmarkLevel,
            };
        }

        /// <summary>
        /// Güvenli bağlantı: http(s), mailto, tel, ftp, göreli adres ya da #çapa; başka şemalar (javascript:, data:) atılır.
        /// </summary>
        internal static string? SafeUrl(string? url)
        {
            url = url?.Trim();
            if (string.IsNullOrEmpty(url))
                return null;
            if (url[0] == '#')
                return url.Length > 1 ? url : null;
            int colon = url.IndexOf(':', StringComparison.Ordinal);
            int slash = url.IndexOfAny(['/', '?', '#']);
            if (colon < 0 || (slash >= 0 && slash < colon))
                return url; // göreli
            string scheme = url[..colon].ToLowerInvariant();
            return scheme is "http" or "https" or "mailto" or "tel" or "ftp" ? url : null;
        }

        /// <summary>Ayrıntı raporu bağlantısı: <c>report:Ad?p=değer&amp;…</c> (değerler değişmez kültürde, URL kodlu).</summary>
        internal static string DrillLink(string report, IEnumerable<(string Name, object? Value)> parameters)
        {
            var link = new StringBuilder("report:").Append(Uri.EscapeDataString(report));
            char separator = '?';
            foreach ((string name, object? value) in parameters)
            {
                string text = ReportValue.Normalize(value) switch
                {
                    null => string.Empty,
                    DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("s", CultureInfo.InvariantCulture),
                    DateTimeOffset d => d.ToString("o", CultureInfo.InvariantCulture),
                    DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    bool b => b ? "true" : "false",
                    IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                    object other => other.ToString() ?? string.Empty,
                };
                link.Append(separator).Append(Uri.EscapeDataString(name)).Append('=').Append(Uri.EscapeDataString(text));
                separator = '&';
            }

            return link.ToString();
        }

        private static bool Overlaps(CompiledItem a, CompiledItem b) => a.X < b.X + b.Width && b.X < a.X + a.Width;

        private double ContentWidth => _contentWidth ?? (_pageWidth - _left - TextLayout.Millimeters(_document.Page.MarginRight));

        internal string Format(object? value, string? format)
        {
            value = ReportValue.Normalize(value);
            return value switch
            {
                null => string.Empty,
                bool b => b ? _options.TrueLabel : _options.FalseLabel,
                IFormattable formattable when format is { Length: > 0 } => SafeFormat(formattable, format),
                _ => ReportValue.ToText(value, _culture) ?? string.Empty,
            };
        }

        private string SafeFormat(IFormattable value, string format)
        {
            try
            {
                return value.ToString(format, _culture);
            }
            catch (FormatException)
            {
                return value.ToString(null, _culture);
            }
        }

        // ------------------------------------------------------------ derlenmiş bant ve öğeler

        private sealed class CompiledBand
        {
            public CompiledBand(ReportBand band, Run run)
            {
                Band = band;
                Owner = run;
                Height = TextLayout.Millimeters(band.Height);
                Background = band.Background;
                bool pageBand = ReferenceEquals(band, run._document.PageHeader) || ReferenceEquals(band, run._document.PageFooter)
                    || ReferenceEquals(band, run._document.TopMargin) || ReferenceEquals(band, run._document.BottomMargin);
                if (!string.IsNullOrWhiteSpace(band.Visible))
                    Visible = ReportExpression.Parse(band.Visible, pageBand ? run._scope.Full : run._scope.Aggregates);
                if (band.ColumnCount > 1 && ReferenceEquals(band, run._document.Detail))
                {
                    double spacing = TextLayout.Millimeters(Math.Max(0, band.ColumnSpacing));
                    double width = band.ColumnWidth is { } fixedWidth && fixedWidth > 0
                        ? TextLayout.Millimeters(fixedWidth)
                        : (run.ContentWidth - (spacing * (band.ColumnCount - 1))) / band.ColumnCount;
                    Columns = band.ColumnCount;
                    Width = width;
                    ColumnStep = width + spacing;
                }
                else if (run._document.VerticalBands?.WidthOf(band) is { } verticalWidth)
                {
                    Width = TextLayout.Millimeters(verticalWidth); // dikey bandın sütunu: arka plan ve kenarlık bu genişlikte
                }

                Odd = StyleRules.Named(band.OddStyle, run._document.Styles);
                Even = StyleRules.Named(band.EvenStyle, run._document.Styles);
                // Yazı biçimi mirası: bandın adlı biçimi, sonra raporun biçimi.
                ReportStyle? bandStyle = StyleRules.Named(band.Style, run._document.Styles);
                ReportStyle? inherited = Inherited(bandStyle, run._document.DefaultStyle);
                Items = band.Items.Select(i => new CompiledItem(i is PageInfoItem info ? info.ToText() : i, run, Odd, Even, inherited)).ToArray();
                SubBands = band.SubBands.Select(b => new CompiledBand(b, run)).ToArray();
                Bindings = StyleBindings.Compile(band.Bindings, run._scope.Full, run._document.Styles);
                Rules = StyleRules.Compile(band.Rules, run._scope.Full, run._document.Styles);
                UsesPageInfo = Items.Any(i => i.UsesPageInfo) || Visible?.UsesPageInfo == true || Bindings?.UsesPageInfo == true || StyleRules.UsesPageInfo(Rules);
            }

            public ReportBand Band { get; }

            /// <summary>Bandı derleyen çalıştırma (detay raporunun bantları kendi çalıştırmasına aittir).</summary>
            public Run Owner { get; }

            public double Height { get; }

            public string? Background { get; }

            public ReportExpression? Visible { get; }

            /// <summary>Bandın özellik ifadeleri (Background).</summary>
            public StyleBindings? Bindings { get; }

            /// <summary>Bandın kuralları (arka plan).</summary>
            public (ReportExpression Condition, ReportStyle Style)[] Rules { get; }

            /// <summary>Çok sütunlu detayda sütun sayısı (yoksa 1), sütun genişliği ve bir sütundan ötekine uzaklık (pt).</summary>
            public int Columns { get; } = 1;

            public double? Width { get; }

            public double ColumnStep { get; }

            /// <summary>Tek / çift satır biçimleri.</summary>
            public ReportStyle? Odd { get; }

            public ReportStyle? Even { get; }

            public CompiledItem[] Items { get; }

            public CompiledBand[] SubBands { get; } = [];

            /// <summary>Miras kalan yazı özellikleri (arka plan, kenarlık, hizalama değil); ikisi de boşsa boş.</summary>
            private static ReportStyle? Inherited(ReportStyle? band, ReportStyle? report)
            {
                if (band is null && report is null)
                    return null;
                ReportStyle merged = StyleBindings.Overlay(band ?? StyleBindings.Empty, report ?? StyleBindings.Empty);
                return new ReportStyle { FontSize = merged.FontSize, Bold = merged.Bold, Italic = merged.Italic, Color = merged.Color, FontFamily = merged.FontFamily };
            }

            public bool UsesPageInfo { get; }
        }

        private sealed class CompiledItem
        {
            private readonly ReportItem _item;
            private readonly Run _run;
            private readonly TextTemplate? _template;
            private readonly ReportStyle _style;
            private readonly (ReportExpression Condition, ReportStyle Style)[] _rules;
            private readonly StyleBindings? _bindings;
            private readonly StyleBindings?[]? _rowBindings; // Table: satırların özellik ifadeleri
            private readonly StyleBindings?[][]? _cellBindings; // Table: satır → hücrelerin özellik ifadeleri
            private readonly (ReportExpression Condition, ReportStyle Style)[][]? _rowRules; // Table: satırların kuralları
            private readonly (ReportExpression Condition, ReportStyle Style)[][][]? _cellRules; // Table: satır → hücrelerin kuralları
            private readonly ReportExpression? _checked; // CheckBox: işaret ifadesi
            private readonly CompiledItem[]? _children; // Panel: içindeki öğeler
            private readonly ReportExpression? _indicator; // Sparkline / Gauge: değer
            private readonly ReportExpression? _target; // Gauge: hedef
            private readonly ReportExpression? _imageSource; // Image: satıra göre görüntü
            private readonly ReportExpression? _pdfSource; // PdfContent: satıra göre PDF
            private readonly ReportImageData? _image; // Image: sabit görüntü
            private readonly ReportStyle? _odd; // bandın tek / çift satır biçimleri
            private readonly ReportStyle? _even;
            private readonly ReportDefinition? _matrix;
            private readonly TextTemplate[][]? _cells; // Table: satır → hücre şablonları
            private readonly ReportDocument? _subreport;
            private readonly ReportExpression? _chartCategory;
            private readonly ReportExpression[]? _chartValues;
            private readonly ReportExpression[]? _chartWeights; // kabarcık büyüklükleri
            private readonly ReportExpression?[]? _chartFilters; // seri süzgeçleri
            private readonly ReportExpression? _chartSeriesField;
            private readonly Dictionary<string, ReportExpression>? _links; // alt rapor parametresi ← ana raporun ifadesi
            private readonly Dictionary<object?[], ItemLayout> _subreports = new(ReferenceEqualityComparer.Instance);
            private readonly TextTemplate? _bookmark;
            private readonly TextTemplate? _url;
            private readonly TextTemplate? _anchor;
            private readonly (string Name, ReportExpression Value)[]? _drill; // ayrıntı raporu parametreleri

            // Matrix bir bant örneği için birkaç kez ölçülür (yerleştirme, grup yüksekliği, basma): sonuç satır kümesine göre saklanır.
            private readonly Dictionary<IReadOnlyList<object?[]>, ItemLayout> _matrices = new(ReferenceEqualityComparer.Instance);

            public CompiledItem(ReportItem item, Run run, ReportStyle? odd = null, ReportStyle? even = null, ReportStyle? inherited = null)
            {
                _item = item;
                _run = run;
                _odd = odd;
                _even = even;
                X = TextLayout.Millimeters(item.X);
                Y = TextLayout.Millimeters(item.Y);
                Width = TextLayout.Millimeters(item.Width);
                DesignHeight = TextLayout.Millimeters(item.Height);
                _style = item.Style is { Length: > 0 } name && run._document.Styles.TryGetValue(name, out ReportStyle? style) ? style : new ReportStyle();
                if (inherited is not null)
                    _style = StyleBindings.Overlay(_style, inherited);
                if (!string.IsNullOrWhiteSpace(item.Visible))
                    Visible = ReportExpression.Parse(item.Visible, run._scope.Aggregates);
                List<FormattingRule> rules = item.RuleNames.Count == 0
                    ? item.Rules
                    : [.. item.Rules, .. item.RuleNames.Select(n => run._document.RuleSheet.GetValueOrDefault(n)).OfType<FormattingRule>()];
                _rules = StyleRules.Compile(rules, run._scope.Full, run._document.Styles);
                _bindings = StyleBindings.Compile(item.Bindings, run._scope.Full, run._document.Styles);
                if (!string.IsNullOrWhiteSpace(item.Bookmark))
                    _bookmark = TextTemplate.Parse(item.Bookmark, run._scope.Full);
                if (!string.IsNullOrWhiteSpace(item.Url))
                    _url = TextTemplate.Parse(item.Url, run._scope.Full);
                if (!string.IsNullOrWhiteSpace(item.Anchor))
                    _anchor = TextTemplate.Parse(item.Anchor, run._scope.Full);
                if (item.DrillThrough is { Report.Length: > 0 } drill)
                    _drill = drill.Parameters.Select(p => (p.Key, ReportExpression.Parse(p.Value, run._scope.Full))).ToArray();
                if (item is TextItem text)
                    _template = TextTemplate.Parse(text.Text, run._scope.Full);
                if (item is RichTextItem rich && !rich.IsLiteralRtf)
                    _template = TextTemplate.Parse(rich.Text, run._scope.Full);
                if (item is MatrixItem matrix)
                    _matrix = matrix.ToDefinition();
                if (item is SparklineItem spark)
                    _indicator = ReportExpression.Parse(string.IsNullOrWhiteSpace(spark.Value) ? "0" : spark.Value, run._scope.Full);
                if (item is GaugeItem gauge)
                {
                    _indicator = ReportExpression.Parse(string.IsNullOrWhiteSpace(gauge.Value) ? "0" : gauge.Value, run._scope.Full);
                    if (!string.IsNullOrWhiteSpace(gauge.Target))
                        _target = ReportExpression.Parse(gauge.Target, run._scope.Full);
                }

                if (item is PanelItem panel)
                    _children = panel.Items.Select(i => new CompiledItem(i is PageInfoItem info ? info.ToText() : i, run, odd, even, inherited)).ToArray();
                if (item is CharacterCombItem comb)
                    _template = TextTemplate.Parse(comb.Text, run._scope.Full);
                if (item is BarcodeItem code)
                    _template = TextTemplate.Parse(code.Text, run._scope.Full);
                if (item is CheckBoxItem box)
                {
                    _checked = ReportExpression.Parse(string.IsNullOrWhiteSpace(box.Checked) ? "false" : box.Checked, run._scope.Full);
                    if (!string.IsNullOrEmpty(box.Text))
                        _template = TextTemplate.Parse(box.Text, run._scope.Full);
                }

                if (item is ImageItem picture)
                {
                    if (!string.IsNullOrWhiteSpace(picture.Source))
                        _imageSource = ReportExpression.Parse(picture.Source, run._scope.Full);
                    else
                        _image = ReportImage.Load(picture.Data, run._document.Images);
                }

                if (item is PdfContentItem { Source: { Length: > 0 } pdfSource })
                    _pdfSource = ReportExpression.Parse(pdfSource, run._scope.Full);
                if (item is TableItem table)
                {
                    _cells = table.Rows.Select(r => r.Cells.Select(c => TextTemplate.Parse(c.Text, run._scope.Full)).ToArray()).ToArray();
                    _rowBindings = table.Rows.Select(r => StyleBindings.Compile(r.Bindings, run._scope.Full, run._document.Styles)).ToArray();
                    _cellBindings = table.Rows.Select(r => r.Cells.Select(c => StyleBindings.Compile(c.Bindings, run._scope.Full, run._document.Styles)).ToArray()).ToArray();
                    _rowRules = table.Rows.Select(r => StyleRules.Compile(r.Rules, run._scope.Full, run._document.Styles)).ToArray();
                    _cellRules = table.Rows.Select(r => r.Cells.Select(c => StyleRules.Compile(c.Rules, run._scope.Full, run._document.Styles)).ToArray()).ToArray();
                }
                if (item is ChartItem chart)
                {
                    if (!string.IsNullOrWhiteSpace(chart.Category))
                        _chartCategory = ReportExpression.Parse(chart.Category, run._scope.Plain);
                    if (!string.IsNullOrWhiteSpace(chart.SeriesField))
                        _chartSeriesField = ReportExpression.Parse(chart.SeriesField, run._scope.Plain);
                    List<ChartSeries> series = chart.Series.Count == 0 ? [new ChartSeries()] : chart.Series;
                    _chartValues = series
                        .Select(s => ReportExpression.Parse(string.IsNullOrWhiteSpace(s.Value) ? "Count()" : s.Value, run._scope.Aggregates))
                        .ToArray();
                    if (series.Any(s => !string.IsNullOrWhiteSpace(s.Filter)))
                        _chartFilters = series.Select(s => string.IsNullOrWhiteSpace(s.Filter) ? null : ReportExpression.Parse(s.Filter, run._scope.Plain)).ToArray();
                    if (chart.Kind == ChartKind.Bubble)
                    {
                        _chartWeights = series
                            .Select(s => ReportExpression.Parse(string.IsNullOrWhiteSpace(s.Weight) ? "Count()" : s.Weight, run._scope.Aggregates))
                            .ToArray();
                    }
                }

                if (item is SubreportItem subreport)
                {
                    _subreport = run._sources.Resolve(subreport).Localize(run._culture);
                    _links = subreport.Parameters.ToDictionary(p => p.Key, p => ReportExpression.Parse(p.Value, run._scope.Aggregates), StringComparer.OrdinalIgnoreCase);
                }
            }

            public double X { get; }

            public double Y { get; }

            public double Width { get; }

            public double DesignHeight { get; }

            public ReportExpression? Visible { get; }

            public bool UsesPageInfo =>
                _template?.UsesPageInfo == true
                || _cells?.Any(r => r.Any(t => t.UsesPageInfo)) == true
                || _bindings?.UsesPageInfo == true
                || _imageSource?.UsesPageInfo == true
                || _checked?.UsesPageInfo == true
                || _indicator?.UsesPageInfo == true
                || _target?.UsesPageInfo == true
                || _bookmark?.UsesPageInfo == true
                || _url?.UsesPageInfo == true
                || _anchor?.UsesPageInfo == true
                || _drill?.Any(d => d.Value.UsesPageInfo) == true
                || _children?.Any(c => c.UsesPageInfo || c.Visible?.UsesPageInfo == true) == true
                || StyleRules.UsesPageInfo(_rules)
                || _rowRules?.Any(StyleRules.UsesPageInfo) == true
                || _cellRules?.Any(r => r.Any(StyleRules.UsesPageInfo)) == true
                || _rowBindings?.Any(b => b?.UsesPageInfo == true) == true
                || _cellBindings?.Any(r => r.Any(b => b?.UsesPageInfo == true)) == true;

            /// <summary>
            /// Görüntüleyici bağlantısı: sıralanabilir başlık (<c>sort:</c>) ya da grup başlığındaki açılır bant denetimi
            /// (<c>drill:</c>); ikisi de değilse boş.
            /// </summary>
            public string? Interactive(Instance instance, Run run)
            {
                if (_item is TextItem { SortField.Length: > 0 } sortable)
                    return run._sources.Interaction.SortLink(sortable.SortField);
                if (instance.DrillKey is { } key && _item.Name is { Length: > 0 } name
                    && run.DrillControls.TryGetValue(name, out int level) && level == instance.Level && instance.Kind == BandKind.GroupHeader)
                    return "drill:" + Uri.EscapeDataString(key);
                return null;
            }

            public VerticalAnchor Anchor => _item.AnchorVertical;

            public bool CanPublish => _item.CanPublish;

            public string? Alt => _item.AccessibleDescription;

            public ReportEditOptions? EditOptions => (_item as TextItem)?.EditOptions ?? (_item as CheckBoxItem)?.EditOptions;

            public bool IsCheckBox => _item is CheckBoxItem;

            public string? Name => _item.Name;

            /// <summary>Kurallardan (ya da öğenin adlı biçiminden) gizli mi: birleşik biçimin <see cref="ReportStyle.Visible"/>'ı false.</summary>
            public bool HiddenByRules(object?[] row, ReportEvaluationContext context) =>
                (_rules.Length > 0 && StyleRules.Match(_rules, row, context).Visible is { } visible ? !visible : _style.Visible == false);

            /// <summary>Kural ve ifade biçimi birleşik (ifade üstte).</summary>
            private ReportStyle Ruled(object?[] row, ReportEvaluationContext context) => StyleBindings.Overlay(Bound(row, context), StyleRules.Match(_rules, row, context));

            /// <summary>Bağlantı, çapa ve yer imi; hiçbiri tanımlı değilse boş.</summary>
            public Navigation? Navigate(object?[] row, ReportEvaluationContext context, int autoLevel)
            {
                if (_bookmark is null && _url is null && _anchor is null && _drill is null)
                    return null;
                string? Text(TextTemplate? template) =>
                    template?.Evaluate(row, context, (v, f) => _run.Format(v, f)) is { Length: > 0 } value ? value.Trim() : null;

                string? link = _drill is not null
                    ? DrillLink(_item.DrillThrough!.Report, _drill.Select(d => (d.Name, d.Value.Evaluate(row, context))))
                    : SafeUrl(Text(_url));
                return new Navigation(link, Text(_anchor), Text(_bookmark), _item.BookmarkLevel ?? autoLevel);
            }

            public ItemLayout Layout(object?[] row, ReportEvaluationContext context)
            {
                switch (_item)
                {
                    case LineItem line:
                    {
                        ReportStyle bound = Ruled(row, context);
                        return new ItemLayout(new PrintedLine(X, Y, Width, DesignHeight) { Color = bound.Color ?? line.Color, Thickness = bound.BorderWidth ?? line.Thickness, Dash = line.Dash }, null, DesignHeight);
                    }

                    case RectangleItem rectangle:
                    {
                        ReportStyle bound = Ruled(row, context);
                        return new ItemLayout(
                            new PrintedRectangle(X, Y, Width, DesignHeight)
                            {
                                Fill = bound.Background ?? rectangle.Fill,
                                BorderColor = bound.BorderColor ?? rectangle.BorderColor,
                                BorderWidth = bound.BorderWidth ?? rectangle.BorderWidth,
                                Dash = rectangle.Dash,
                            },
                            null,
                            DesignHeight);
                    }

                    case MatrixItem matrix:
                        return Matrix(matrix, context.Rows ?? _run._data.Rows);
                    case TableItem table:
                        return Table(table, row, context);
                    case SubreportItem:
                        return Subreport(row, context);
                    case ChartItem chart:
                        return Chart(chart, context.Rows ?? _run._data.Rows, context);
                    case ImageItem picture:
                        return Image(picture, row, context);
                    case PdfContentItem pdf:
                        return PdfContent(pdf, row, context);
                    case CheckBoxItem box:
                        return CheckBox(box, row, context);
                    case BarcodeItem code:
                        return Barcode(code, row, context);
                    case PanelItem panel:
                        return Panel(panel, row, context);
                    case SparklineItem spark:
                    {
                        // Satırda dizi varsa o; yoksa kapsamın satırları.
                        object? own = _indicator!.Evaluate(row, context);
                        List<double> sparkValues = IndicatorLayout.Sequence(own)
                            ?? (context.Rows ?? _run._data.Rows).Select(r => IndicatorLayout.Number(_indicator.Evaluate(r, context))).OfType<double>().ToList();
                        return new ItemLayout(null, IndicatorLayout.Sparkline(spark, sparkValues, Width, DesignHeight), DesignHeight);
                    }

                    case GaugeItem gauge:
                    {
                        double? gaugeValue = IndicatorLayout.Number(_indicator!.Evaluate(row, context));
                        double? gaugeTarget = _target is null ? null : IndicatorLayout.Number(_target.Evaluate(row, context));
                        double gaugeSize = Bound(row, context).FontSize ?? gauge.FontSize ?? _style.FontSize ?? 9;
                        string gaugeText = IndicatorLayout.Text(gaugeValue, gauge.Format, _run._culture);
                        return new ItemLayout(null, IndicatorLayout.Gauge(gauge, gaugeValue, gaugeTarget, gaugeText, Width, DesignHeight, gaugeSize), DesignHeight);
                    }

                    case ShapeItem shape:
                    {
                        ReportStyle bound = Ruled(row, context);
                        double shapeBorder = bound.BorderWidth ?? shape.BorderWidth;
                        string? stroke = shapeBorder > 0 ? bound.BorderColor ?? shape.BorderColor : null;
                        return new ItemLayout(null, [new PrintedPath(0, 0, Width, DesignHeight)
                        {
                            Points = ShapeLayout.Points(shape, Width, DesignHeight),
                            Closed = true,
                            Fill = bound.Background ?? shape.Fill,
                            Stroke = stroke,
                            StrokeWidth = stroke is null ? 0 : shapeBorder,
                            Dash = shape.Dash,
                        }], DesignHeight);
                    }

                    case CharacterCombItem comb:
                        return Comb(comb, row, context);
                    case TableOfContentsItem toc:
                        return Contents(toc);
                    case RichTextItem rich:
                        return Rich(rich, row, context);
                    case PageBreakItem:
                        return new ItemLayout(new PrintedPageBreak(X, Y, 0, 0), null, 0);
                }

                var text = (TextItem)_item;
                ReportStyle rule = StyleBindings.Overlay(Bound(row, context), StyleRules.Match(_rules, row, context)); // ifade > kural
                // öğenin değeri > bandın tek / çift satır biçimi > öğenin adlı biçimi
                ReportStyle style = StyleRules.Parity(_odd, _even, context.RowNumber) is { } parity ? StyleBindings.Overlay(parity, _style) : _style;
                if (text.StyleFirst)
                    rule = StyleBindings.Overlay(rule, style); // biçim öncelikli: biçimin değerleri öğeninkilerin önünde
                double size = rule.FontSize ?? text.FontSize ?? style.FontSize ?? 9;
                bool bold = rule.Bold ?? text.Bold ?? style.Bold ?? false;
                bool italic = rule.Italic ?? text.Italic ?? style.Italic ?? false;
                double padding = TextLayout.Millimeters(rule.Padding ?? text.Padding ?? style.Padding ?? 0.5);
                double borderWidth = rule.BorderWidth ?? text.BorderWidth ?? style.BorderWidth ?? 0;
                (Func<string, double> measure, string? family) = _run.Measurer(rule.FontFamily ?? text.FontFamily ?? style.FontFamily, bold, italic, size);
                string sides = rule.BorderSides ?? text.BorderSides ?? style.BorderSides ?? "All";
                bool Side(string name) => sides.Contains("All", StringComparison.OrdinalIgnoreCase) || sides.Contains(name, StringComparison.OrdinalIgnoreCase);

                string Value(object?[] source, ReportEvaluationContext at) =>
                    _template!.Evaluate(source, at, (v, f) => v is null && text.NullValueText is { } empty ? empty : _run.Format(v, f ?? text.Format));
                string value = Value(row, context);

                // Art arda aynı değer: detayda önceki (ve birleştirmede sonraki) satırın metniyle karşılaştırılır.
                bool duplicate = false, continues = false;
                if (text.ProcessDuplicates != DuplicateMode.Leave && context.RowNumber > 0 && context.Rows is { } scope && context.RowNumber <= scope.Count)
                {
                    int index = context.RowNumber - 1;
                    duplicate = index > 0 && Value(scope[index - 1], context with { RowNumber = index }) == value;
                    continues = text.ProcessDuplicates == DuplicateMode.Merge && index + 1 < scope.Count && Value(scope[index + 1], context with { RowNumber = index + 2 }) == value;
                }

                int angle = ((text.Angle % 360) + 360) % 360;
                bool sideways = angle is 90 or 270;
                double lineWidth = (sideways ? DesignHeight : Width) - (2 * padding); // döndürülmüş kutunun genişliği
                List<string> lines = duplicate ? [] : TextLayout.Wrap(value, lineWidth, measure, text.WordWrap);
                double lineHeight = size * TextLayout.LineFactor;
                double needed = (lines.Count * lineHeight) + (2 * padding);
                bool grows = text.CanGrow && !sideways;
                double height = grows ? Math.Max(DesignHeight, needed) : DesignHeight;
                if ((text.CanShrink && value.Length == 0) || (duplicate && text.ProcessDuplicates == DuplicateMode.SuppressAndShrink))
                    height = 0;
                if (text.Trimming == TextTrimming.Ellipsis && lines.Count > 0)
                {
                    int fit = grows ? lines.Count : Math.Max(1, (int)Math.Floor(((sideways ? Width : DesignHeight) - (2 * padding) + 0.01) / lineHeight));
                    lines = TextLayout.Ellipsis(lines, fit, lineWidth, measure);
                }

                var element = new PrintedText(X, Y, Width, height, lines)
                {
                    FontFamily = family,
                    FontSize = size,
                    Bold = bold,
                    Italic = italic,
                    Color = rule.Color ?? text.Color ?? style.Color ?? "#000000",
                    Background = rule.Background ?? text.Background ?? style.Background,
                    Align = rule.Align ?? text.Align ?? style.Align ?? TextAlign.Left,
                    VerticalAlign = rule.VerticalAlign ?? text.VerticalAlign ?? style.VerticalAlign ?? VerticalAlign.Top,
                    LineHeight = lineHeight,
                    Padding = padding,
                    BorderWidth = borderWidth,
                    BorderColor = rule.BorderColor ?? text.BorderColor ?? style.BorderColor ?? "#000000",
                    BorderTop = borderWidth > 0 && Side("Top") && !(duplicate && text.ProcessDuplicates == DuplicateMode.Merge),
                    BorderRight = borderWidth > 0 && Side("Right"),
                    BorderBottom = borderWidth > 0 && Side("Bottom") && !continues,
                    BorderLeft = borderWidth > 0 && Side("Left"),
                    BorderDash = text.BorderDash,
                    Underline = text.Underline,
                    Strikeout = text.Strikeout,
                    XlsxFormat = text.XlsxFormat,
                    Angle = angle,
                };
                return new ItemLayout(element, null, height);
            }

            /// <summary>
            /// Panel: içindeki öğeler panelin köşesine göre basılır (görünürlükleri ayrı ayrı); panel en alttaki öğeye kadar
            /// uzar (<see cref="PanelItem.CanGrow"/>). Önce arka plan ve kenarlık.
            /// </summary>
            /// <summary>İçindekiler: başlık, sonra her yer imi bir satırda (girinti, metin, doldurma, sağda sayfa numarası).</summary>
            private ItemLayout Contents(TableOfContentsItem toc)
            {
                var parts = new List<PrintedElement>();
                string color = toc.Color ?? _style.Color ?? "#000000";
                string? fontFamily = toc.FontFamily ?? _style.FontFamily;
                double y = 0;
                if (!string.IsNullOrWhiteSpace(toc.Title))
                {
                    (_, string? titleFamily) = _run.Measurer(fontFamily, true, false, toc.TitleFontSize);
                    double titleLine = toc.TitleFontSize * TextLayout.LineFactor;
                    parts.Add(new PrintedText(0, 0, Width, titleLine, [toc.Title]) { FontFamily = titleFamily, FontSize = toc.TitleFontSize, Bold = true, Color = color, LineHeight = titleLine, Padding = 0 });
                    y = titleLine + 2;
                }

                double line = toc.FontSize * TextLayout.LineFactor;
                foreach ((string text, int level, int page) in _run.TocEntries.Where(e => e.Level <= toc.MaxLevel))
                {
                    bool bold = toc.BoldTopLevel && level == 0;
                    (Func<string, double> measure, string? family) = _run.Measurer(fontFamily, bold, false, toc.FontSize);
                    double indent = TextLayout.Millimeters(Math.Max(0, toc.LevelIndent)) * level;
                    string number = page.ToString(_run._culture);
                    double numberWidth = measure(number);
                    double available = Width - indent - numberWidth - 4;
                    string caption = text;
                    while (caption.Length > 1 && measure(caption) > available)
                        caption = caption[..^2] + "…";
                    double textWidth = Math.Min(available, measure(caption));

                    PrintedText Piece(double x, double width, string value, TextAlign align) =>
                        new(x, y, Math.Max(1, width), line, [value]) { FontFamily = family, FontSize = toc.FontSize, Bold = bold, Color = color, Align = align, LineHeight = line, Padding = 0 };

                    parts.Add(Piece(indent, textWidth + 1, caption, TextAlign.Left));
                    if (toc.Leader is { Length: > 0 } leader)
                    {
                        double from = indent + textWidth + 2, to = Width - numberWidth - 2;
                        double unit = measure(leader);
                        int count = unit > 0 ? (int)Math.Floor((to - from) / unit) : 0;
                        if (count > 0)
                            parts.Add(Piece(to - (count * unit), (count * unit) + 0.5, string.Concat(Enumerable.Repeat(leader, count)), TextAlign.Right));
                    }

                    parts.Add(Piece(Width - numberWidth - 1, numberWidth + 1, number, TextAlign.Right));
                    y += line;
                }

                return new ItemLayout(null, parts, Math.Max(DesignHeight, y));
            }

            /// <summary>Zengin metin: biçimli parçalar genişliğe sarılır, her biçim parçası ayrı metin kutusu.</summary>
            private ItemLayout Rich(RichTextItem rich, object?[] row, ReportEvaluationContext context)
            {
                ReportStyle rule = StyleBindings.Overlay(Bound(row, context), StyleRules.Match(_rules, row, context));
                string value = _template?.Evaluate(row, context, (v, f) => _run.Format(v, f)) ?? rich.Text;
                string? family = rule.FontFamily ?? rich.FontFamily ?? _style.FontFamily;
                (List<PrintedText> parts, double height) = RichTextLayout.Layout(
                    RichTextLayout.Parse(value),
                    Width,
                    rule.FontSize ?? rich.FontSize ?? _style.FontSize ?? 9,
                    rule.Color ?? rich.Color ?? _style.Color ?? "#000000",
                    rule.Bold ?? _style.Bold ?? false,
                    rule.Italic ?? _style.Italic ?? false,
                    rule.Align ?? rich.Align ?? _style.Align ?? TextAlign.Left,
                    (bold, italic, size) => _run.Measurer(family, bold, italic, size));
                return new ItemLayout(null, parts, Math.Max(DesignHeight, height));
            }

            /// <summary>Karakter tarağı: kutular soldan sağa, satır satır; her karakter kendi kutusunun ortasında.</summary>
            private ItemLayout Comb(CharacterCombItem comb, object?[] row, ReportEvaluationContext context)
            {
                ReportStyle rule = StyleBindings.Overlay(Bound(row, context), StyleRules.Match(_rules, row, context));
                string value = _template!.Evaluate(row, context, (v, f) => _run.Format(v, f));
                double cellWidth = TextLayout.Millimeters(Math.Max(1, comb.CellWidth)), cellHeight = TextLayout.Millimeters(Math.Max(1, comb.CellHeight));
                double spacing = TextLayout.Millimeters(Math.Max(0, comb.Spacing));
                int columns = Math.Max(1, (int)Math.Floor((Width + spacing + 0.01) / (cellWidth + spacing)));
                int rows = Math.Max(1, (int)Math.Floor((DesignHeight + spacing + 0.01) / (cellHeight + spacing)));
                double size = rule.FontSize ?? comb.FontSize ?? _style.FontSize ?? 10;
                bool bold = rule.Bold ?? comb.Bold ?? _style.Bold ?? false;
                (_, string? family) = _run.Measurer(rule.FontFamily ?? comb.FontFamily ?? _style.FontFamily, bold, false, size);
                string color = rule.Color ?? comb.Color ?? _style.Color ?? "#000000";
                double borderWidth = rule.BorderWidth ?? comb.BorderWidth;
                string? border = borderWidth > 0 ? rule.BorderColor ?? comb.BorderColor : null;

                // Metin öğeleri (grafem): birleşik karakterler (ör. İ + nokta) tek kutuda.
                var characters = new List<string>();
                System.Globalization.TextElementEnumerator elements = System.Globalization.StringInfo.GetTextElementEnumerator(value);
                while (elements.MoveNext())
                    characters.Add(elements.GetTextElement());

                var parts = new List<PrintedElement>();
                for (int r = 0; r < rows; r++)
                {
                    for (int c = 0; c < columns; c++)
                    {
                        int index = (r * columns) + c;
                        double x = c * (cellWidth + spacing), y = r * (cellHeight + spacing);
                        if (border is not null)
                            parts.Add(new PrintedRectangle(x, y, cellWidth, cellHeight) { BorderColor = border, BorderWidth = borderWidth, Fill = rule.Background });
                        if (index < characters.Count && characters[index] != " ")
                        {
                            parts.Add(new PrintedText(x, y, cellWidth, cellHeight, [characters[index]])
                            {
                                FontFamily = family,
                                FontSize = size,
                                Bold = bold,
                                Color = color,
                                Align = TextAlign.Center,
                                VerticalAlign = VerticalAlign.Middle,
                                LineHeight = size * TextLayout.LineFactor,
                                Padding = 0,
                            });
                        }
                    }
                }

                return new ItemLayout(null, parts, DesignHeight);
            }

            private ItemLayout Panel(PanelItem panel, object?[] row, ReportEvaluationContext context)
            {
                var inner = new List<PrintedElement>();
                double bottom = DesignHeight;
                foreach (CompiledItem child in _children!)
                {
                    if (child.Visible is { } visible && !ReportValue.IsTrue(visible.Evaluate(row, context)))
                        continue;
                    if (child.HiddenByRules(row, context))
                        continue;
                    ItemLayout layout = child.Layout(row, context);
                    Navigation? navigation = child.Navigate(row, context, -1); // düzey bandda belirlenir
                    if (layout.Parts is { } childParts)
                    {
                        bool firstPart = true;
                        foreach (PrintedElement part in childParts)
                        {
                            PrintedElement placed = part with { X = part.X + child.X, Y = part.Y + child.Y };
                            inner.Add(navigation is null ? placed : navigation.Apply(placed, firstPart));
                            firstPart = false;
                        }
                    }
                    else
                    {
                        PrintedElement placed = layout.Element! with { Height = layout.Height };
                        inner.Add(navigation is null ? placed : navigation.Apply(placed, true));
                    }

                    bottom = Math.Max(bottom, child.Y + layout.Height);
                }

                double height = panel.CanGrow ? bottom : DesignHeight;
                ReportStyle bound = Ruled(row, context);
                var parts = new List<PrintedElement>(inner.Count + 1)
                {
                    new PrintedRectangle(0, 0, Width, height)
                    {
                        Fill = bound.Background ?? panel.Background ?? _style.Background,
                        BorderColor = bound.BorderColor ?? panel.BorderColor ?? _style.BorderColor ?? "#000000",
                        BorderWidth = bound.BorderWidth ?? (panel.BorderWidth > 0 ? panel.BorderWidth : _style.BorderWidth ?? 0),
                    },
                };
                parts.AddRange(height < bottom ? inner.Where(e => e.Y + e.Height <= height + 0.01) : inner);
                return new ItemLayout(null, parts, height);
            }

            /// <summary>
            /// Barkod: değer kodlanır, koyu modüller dikdörtgen olarak (QR'de satır satır birleşik) basılır. Modül
            /// verilmezse kutuya sığar; sessiz bölge çizgi barkodda 10, EAN'da 11, QR'de 4 modül.
            /// </summary>
            private ItemLayout Barcode(BarcodeItem code, object?[] row, ReportEvaluationContext context)
            {
                ReportStyle rule = StyleBindings.Overlay(Bound(row, context), StyleRules.Match(_rules, row, context));
                string color = rule.Color ?? code.Color ?? _style.Color ?? "#000000";
                string? background = rule.Background ?? code.Background ?? _style.Background;
                double size = rule.FontSize ?? code.FontSize ?? _style.FontSize ?? 8;
                string value = _template!.Evaluate(row, context, (v, f) => _run.Format(v, f));
                var parts = new List<PrintedElement>();
                if (background is not null)
                    parts.Add(new PrintedRectangle(0, 0, Width, DesignHeight) { Fill = background, IsDecoration = true });

                PrintedText Caption(string text, double top, double height, string ink) =>
                    new(0, top, Width, height, [text])
                    {
                        FontSize = size,
                        Color = ink,
                        Align = TextAlign.Center,
                        VerticalAlign = VerticalAlign.Middle,
                        LineHeight = size * TextLayout.LineFactor,
                        Padding = 0,
                    };

                try
                {
                    if (code.Symbology is BarcodeSymbology.QRCode or BarcodeSymbology.DataMatrix)
                    {
                        bool[,] matrix = code.Symbology == BarcodeSymbology.DataMatrix
                            ? Barcodes.DataMatrix(value)
                            : Barcodes.QrCode(System.Text.Encoding.UTF8.GetBytes(value), (int)code.ErrorCorrection);
                        int n = matrix.GetLength(0);
                        double module = code.Module is { } fixedModule && fixedModule > 0
                            ? TextLayout.Millimeters(fixedModule)
                            : Math.Min(Width, DesignHeight) / (n + 8);
                        double side = module * (n + 8);
                        double left = code.Align switch { TextAlign.Left => 0, TextAlign.Right => Width - side, _ => (Width - side) / 2 } + (4 * module);
                        double top = ((DesignHeight - side) / 2) + (4 * module);
                        for (int y = 0; y < n; y++)
                        {
                            for (int x = 0; x < n; x++)
                            {
                                if (!matrix[y, x])
                                    continue;
                                int start = x;
                                while (x + 1 < n && matrix[y, x + 1])
                                    x++;
                                parts.Add(new PrintedRectangle(left + (start * module), top + (y * module), (x - start + 1) * module, module) { Fill = color, IsDecoration = true });
                            }
                        }

                        return new ItemLayout(null, parts, DesignHeight);
                    }

                    (bool[] bars, string shown, int quiet) = code.Symbology switch
                    {
                        BarcodeSymbology.Code39 => (Barcodes.Code39(value), value.ToUpperInvariant(), 10),
                        BarcodeSymbology.Ean13 => Ean(value),
                        BarcodeSymbology.Ean8 => (Barcodes.Ean8(value), value, 10),
                        BarcodeSymbology.UpcA => (Barcodes.UpcA(value), value, 10),
                        BarcodeSymbology.Interleaved2of5 => (Barcodes.Interleaved2of5(value), value, 10),
                        BarcodeSymbology.Codabar => (Barcodes.Codabar(value), value, 10),
                        BarcodeSymbology.Code93 => (Barcodes.Code93(value), value, 10),
                        _ => (Barcodes.Code128(value), value, 10),
                    };
                    double textHeight = code.ShowText ? size * TextLayout.LineFactor : 0;
                    double barWidth = code.Module is { } m && m > 0 ? TextLayout.Millimeters(m) : Width / (bars.Length + (2 * quiet));
                    double total = barWidth * (bars.Length + (2 * quiet));
                    double x0 = code.Align switch { TextAlign.Left => 0, TextAlign.Right => Width - total, _ => (Width - total) / 2 } + (quiet * barWidth);
                    double barHeight = Math.Max(1, DesignHeight - textHeight);
                    for (int i = 0; i < bars.Length; i++)
                    {
                        if (!bars[i])
                            continue;
                        int start = i;
                        while (i + 1 < bars.Length && bars[i + 1])
                            i++;
                        parts.Add(new PrintedRectangle(x0 + (start * barWidth), 0, (i - start + 1) * barWidth, barHeight) { Fill = color, IsDecoration = true });
                    }

                    if (code.ShowText)
                        parts.Add(Caption(shown, barHeight, textHeight, color));
                }
                catch (Barcodes.InvalidValueException ex)
                {
                    parts.Add(Caption(ex.Message, 0, DesignHeight, "#C00000"));
                }

                return new ItemLayout(null, parts, DesignHeight);

                static (bool[] Bars, string Shown, int Quiet) Ean(string value)
                {
                    (bool[] modules, string digits) = Barcodes.Ean13(value);
                    return (modules, digits, 11);
                }
            }

            /// <summary>Onay kutusu: kutu (işaretli: tik, boş değer: dolu kare) ve yanında metin; parçalar öğenin içinde.</summary>
            private ItemLayout CheckBox(CheckBoxItem box, object?[] row, ReportEvaluationContext context)
            {
                object? value = ReportValue.Normalize(_checked!.Evaluate(row, context));
                ReportStyle rule = StyleBindings.Overlay(Bound(row, context), StyleRules.Match(_rules, row, context));
                string color = rule.Color ?? box.Color ?? _style.Color ?? "#000000";
                double size = rule.FontSize ?? box.FontSize ?? _style.FontSize ?? 9;
                double glyph = Math.Max(1, Math.Min(TextLayout.Millimeters(box.GlyphSize), Math.Min(Width, DesignHeight)));
                string label = _template?.Evaluate(row, context, (v, f) => _run.Format(v, f)) ?? string.Empty;
                bool text = label.Length > 0 && box.GlyphAlign != TextAlign.Center;
                double gap = TextLayout.Millimeters(1.5);
                double gx = box.GlyphAlign switch { TextAlign.Right => Width - glyph, TextAlign.Center => (Width - glyph) / 2, _ => 0 };
                double gy = (DesignHeight - glyph) / 2;

                var parts = new List<PrintedElement>
                {
                    new PrintedRectangle(gx, gy, glyph, glyph) { Fill = rule.Background, BorderColor = color, BorderWidth = 0.75, IsDecoration = true },
                };
                if (value is true)
                {
                    parts.Add(new PrintedPath(gx, gy, glyph, glyph)
                    {
                        Points = [new PrintedPoint(glyph * 0.2, glyph * 0.52), new PrintedPoint(glyph * 0.42, glyph * 0.76), new PrintedPoint(glyph * 0.8, glyph * 0.24)],
                        Stroke = color,
                        StrokeWidth = Math.Max(0.8, glyph / 8),
                        IsDecoration = true,
                    });
                }
                else if (value is null)
                {
                    parts.Add(new PrintedRectangle(gx + (glyph * 0.25), gy + (glyph * 0.25), glyph * 0.5, glyph * 0.5) { Fill = color, IsDecoration = true });
                }

                if (text)
                {
                    double left = box.GlyphAlign == TextAlign.Left ? glyph + gap : 0;
                    double width = Math.Max(0, Width - glyph - gap);
                    (Func<string, double> measure, string? family) = _run.Measurer(rule.FontFamily ?? _style.FontFamily, rule.Bold ?? _style.Bold ?? false, rule.Italic ?? _style.Italic ?? false, size);
                    parts.Add(new PrintedText(left, 0, width, DesignHeight, TextLayout.Wrap(label, width, measure, wordWrap: false))
                    {
                        FontFamily = family,
                        FontSize = size,
                        Bold = rule.Bold ?? _style.Bold ?? false,
                        Italic = rule.Italic ?? _style.Italic ?? false,
                        Color = color,
                        VerticalAlign = VerticalAlign.Middle,
                        LineHeight = size * TextLayout.LineFactor,
                        Padding = 0,
                    });
                }

                return new ItemLayout(null, parts, DesignHeight);
            }

            /// <summary>
            /// Görüntü: kaynağı çözülür, yerleşime (<see cref="ImageSizing"/>) ve hizaya göre çizim dikdörtgeni hesaplanır.
            /// Görüntü yoksa ya da tanınmıyorsa boş kutu.
            /// </summary>
            /// <summary>
            /// PDF içeriği: seçilen her kaynak sayfası öğenin kutusunda, aralarında sayfa sonu (ayrı rapor sayfaları); ya da
            /// yalnızca ilk sayfa kutuda. Okunamayan PDF boş kutu.
            /// </summary>
            private ItemLayout PdfContent(PdfContentItem item, object?[] row, ReportEvaluationContext context)
            {
                byte[]? data = ReportImage.Bytes(_pdfSource is null ? item.Data : _pdfSource.Evaluate(row, context), _run._document.Images);
                List<(int Index, double Width, double Height)> pages = [];
                if (data is not null)
                {
                    try
                    {
                        var reader = new PdfDocumentReader(data);
                        for (int i = 0; i < reader.Pages.Count; i++)
                        {
                            if (string.IsNullOrWhiteSpace(item.PageRange) || PageRanges.Contains(item.PageRange, i + 1))
                            {
                                PdfPageInfo page = reader.Pages[i];
                                pages.Add((i, page.Width, page.Height)); // döndürülmüş sayfada genişlik ↔ yükseklik
                            }
                        }
                    }
                    catch (Exception e) when (e is InvalidDataException or InvalidCastException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException)
                    {
                        pages.Clear(); // okunamadı: boş kutu
                    }
                }

                if (pages.Count == 0)
                    return new ItemLayout(new PrintedRectangle(X, Y, Width, DesignHeight) { BorderColor = "#BBBBBB", BorderWidth = 0.5, IsDecoration = true }, null, DesignHeight);
                if (!item.GenerateOwnPages)
                    pages = [pages[0]];

                var parts = new List<PrintedElement>();
                for (int p = 0; p < pages.Count; p++)
                {
                    if (p > 0)
                        parts.Add(new PrintedPageBreak(0, p * DesignHeight, Width, 0));
                    parts.Add(new PrintedPdfPage(0, p * DesignHeight, Width, DesignHeight)
                    {
                        Data = data!,
                        PageIndex = pages[p].Index,
                        PageWidth = pages[p].Width,
                        PageHeight = pages[p].Height,
                    });
                }

                return new ItemLayout(null, parts, pages.Count * DesignHeight);
            }

            private ItemLayout Image(ImageItem picture, object?[] row, ReportEvaluationContext context)
            {
                ReportImageData? image = _imageSource is null ? _image : ReportImage.Load(_imageSource.Evaluate(row, context), _run._document.Images);
                if (image is null)
                    return new ItemLayout(new PrintedRectangle(X, Y, Width, DesignHeight), null, DesignHeight);

                double naturalWidth = image.PixelWidth * 0.75, naturalHeight = image.PixelHeight * 0.75; // 96 dpi → pt
                double zoom = Math.Min(Width / naturalWidth, DesignHeight / naturalHeight);
                (double width, double height) = picture.Sizing switch
                {
                    ImageSizing.Stretch => (Width, DesignHeight),
                    ImageSizing.Zoom => (naturalWidth * zoom, naturalHeight * zoom),
                    ImageSizing.Squeeze when zoom < 1 => (naturalWidth * zoom, naturalHeight * zoom),
                    _ => (naturalWidth, naturalHeight),
                };
                double x = picture.Align switch { TextAlign.Center => (Width - width) / 2, TextAlign.Right => Width - width, _ => 0 };
                double y = picture.VerticalAlign switch { VerticalAlign.Middle => (DesignHeight - height) / 2, VerticalAlign.Bottom => DesignHeight - height, _ => 0 };
                var element = new PrintedImage(X, Y, Width, DesignHeight)
                {
                    Data = image.Bytes,
                    ContentType = image.ContentType,
                    PixelWidth = image.PixelWidth,
                    PixelHeight = image.PixelHeight,
                    ImageX = x,
                    ImageY = y,
                    ImageWidth = width,
                    ImageHeight = height,
                };
                return new ItemLayout(element, null, DesignHeight);
            }

            /// <summary>
            /// Grafik: satırlar kategoriye göre (ilk görülme sırasıyla) gruplanır, her seri grubun satırları üzerinde toplanır.
            /// Seriler bir alandan da üretilebilir (<see cref="ChartItem.SeriesField"/>). Sonra sıralama, sınır ve "Diğer".
            /// </summary>
            private ItemLayout Chart(ChartItem chart, IReadOnlyList<object?[]> rows, ReportEvaluationContext context)
            {
                const int Safety = 10_000; // bozuk tanıma karşı kategori sınırı
                var groups = new List<(string Label, List<object?[]> Rows, double? Key)>();
                var index = new Dictionary<string, int>(StringComparer.Ordinal);
                foreach (object?[] source in rows)
                {
                    string label = string.Empty;
                    double? numeric = null;
                    if (_chartCategory is not null)
                    {
                        object? key = ReportValue.Normalize(_chartCategory.Evaluate(source, context));
                        if (chart.CategoryDateGroup != ChartDateGroup.None && key is DateTime day)
                            key = DateGroup(day, chart.CategoryDateGroup);
                        label = key is null ? _run._options.NullLabel
                            : chart.CategoryFormat is null && key is DateTime grouped && chart.CategoryDateGroup != ChartDateGroup.None ? DateLabel(grouped, chart.CategoryDateGroup)
                            : _run.Format(key, chart.CategoryFormat);
                        numeric = key is DateTime date ? date.ToOADate() : Number(key); // saçılım: sayısal X (tarih OLE gün sayısı)
                    }

                    if (!index.TryGetValue(label, out int i))
                    {
                        if (groups.Count >= Safety)
                            continue;
                        i = groups.Count;
                        index[label] = i;
                        groups.Add((label, new List<object?[]>(), numeric));
                    }

                    groups[i].Rows.Add(source);
                }

                // Seriler: tanımdakiler ya da alanın her değeri için bir seri (ilk serinin ifadesiyle).
                List<ChartSeries> definitions = chart.Series.Count == 0 ? [new ChartSeries()] : chart.Series;
                var plans = new List<(string Caption, string? Color, ReportExpression Value, string? Key, ReportExpression? Filter, bool Secondary, ChartSeries Definition)>();
                if (_chartSeriesField is not null)
                {
                    var keys = new List<string>();
                    foreach (object?[] source in rows)
                    {
                        object? key = ReportValue.Normalize(_chartSeriesField.Evaluate(source, context));
                        string text = key is null ? _run._options.NullLabel : _run.Format(key, null);
                        if (!keys.Contains(text) && keys.Count < 100)
                            keys.Add(text);
                    }

                    plans.AddRange(keys.Select(k => (k, (string?)null, _chartValues![0], (string?)k, _chartFilters?[0], definitions[0].SecondaryAxis, definitions[0])));
                }
                else
                {
                    plans.AddRange(definitions.Select((d, s) => (d.Caption ?? d.Value, d.Color, _chartValues![s], (string?)null, _chartFilters?[s], d.SecondaryAxis, d)));
                }

                double? Value(int plan, List<object?[]> part, ReportExpression? expression = null)
                {
                    List<object?[]> scope = plans[plan].Key is { } key
                        ? part.Where(r => (ReportValue.Normalize(_chartSeriesField!.Evaluate(r, context)) is { } v ? _run.Format(v, null) : _run._options.NullLabel) == key).ToList()
                        : part;
                    if (plans[plan].Filter is { } filter)
                        scope = scope.Where(r => ReportValue.IsTrue(filter.Evaluate(r, context))).ToList();
                    return scope.Count == 0 ? null : Number((expression ?? plans[plan].Value).Evaluate(scope[0], context with { Rows = scope }));
                }

                var values = groups.Select(g => Enumerable.Range(0, plans.Count).Select(p => Value(p, g.Rows)).ToArray()).ToList();
                // Kabarcık büyüklüğü: serinin ağırlık ifadesi (alanın değerlerine göre serilerde ilk ifade).
                ReportExpression[]? weightExpressions = _chartWeights;
                List<double?[]>? weights = weightExpressions is null
                    ? null
                    : groups.Select(g => Enumerable.Range(0, plans.Count).Select(p => Value(p, g.Rows, weightExpressions[Math.Min(p, weightExpressions.Length - 1)])).ToArray()).ToList();

                // Sıralama, sınır, "Diğer".
                var order = Enumerable.Range(0, groups.Count).ToList();
                if (chart.SortBy == ChartSort.None && chart.CategoryDateGroup != ChartDateGroup.None)
                    order = [.. order.OrderBy(i => groups[i].Key ?? double.MaxValue)]; // tarih ekseni: zaman sırası
                else if (chart.SortBy != ChartSort.None)
                {
                    CompareInfo compare = _run._culture.CompareInfo;
                    Comparison<int> comparison = chart.SortBy == ChartSort.Argument
                        ? (a, b) => compare.Compare(groups[a].Label, groups[b].Label)
                        : (a, b) => values[a].Sum(v => v ?? 0).CompareTo(values[b].Sum(v => v ?? 0));
                    order = chart.SortDescending
                        ? [.. order.OrderByDescending(i => i, Comparer<int>.Create(comparison)).ThenBy(i => i)]
                        : [.. order.OrderBy(i => i, Comparer<int>.Create(comparison)).ThenBy(i => i)];
                }

                int limit = Math.Max(1, chart.MaxCategories);
                var labels = new List<string>();
                var kept = new List<double?[]>();
                var keptWeights = new List<double?[]>();
                var arguments = new List<double?>();
                foreach (int g in order.Take(chart.ShowOthers && order.Count > limit ? limit - 1 : limit))
                {
                    labels.Add(groups[g].Label);
                    kept.Add(values[g]);
                    keptWeights.Add(weights?[g] ?? []);
                    arguments.Add(groups[g].Key);
                }

                if (chart.ShowOthers && order.Count > limit)
                {
                    List<object?[]> rest = order.Skip(limit - 1).SelectMany(g => groups[g].Rows).ToList();
                    labels.Add(chart.OthersLabel ?? _run._options.OthersLabel);
                    kept.Add(Enumerable.Range(0, plans.Count).Select(p => Value(p, rest)).ToArray());
                    keptWeights.Add([]);
                    arguments.Add(null);
                }

                // Ters kategori: saçılımda X ekseni çizimde çevrilir, sıra korunur.
                if (chart.CategoryReversed && chart.Kind is not (ChartKind.Scatter or ChartKind.Bubble))
                {
                    labels.Reverse();
                    kept.Reverse();
                    keptWeights.Reverse();
                    arguments.Reverse();
                }

                string[] palette = ChartPalettes.Of(chart.Palette);
                var series = new List<ChartLayout.Series>(plans.Count);
                for (int p = 0; p < plans.Count; p++)
                {
                    string color = plans[p].Color is { Length: 7 } c && c[0] == '#' ? c : palette[p % palette.Length];
                    int plan = p;
                    series.Add(new ChartLayout.Series(plans[p].Caption, color, kept.Select(k => k[plan]).ToArray())
                    {
                        Secondary = plans[p].Secondary,
                        Pane = Math.Max(0, plans[p].Definition.Pane),
                        Marker = plans[p].Definition.Marker,
                        MarkerSize = plans[p].Definition.MarkerSize,
                        Dash = plans[p].Definition.LineStyle,
                        LineWidth = plans[p].Definition.LineWidth,
                        Weights = weights is null ? null : keptWeights.Select(w => plan < w.Length ? w[plan] : null).ToArray(),
                    });
                }

                List<PrintedElement> parts = ChartLayout.Build(
                    chart, labels, series, Width, DesignHeight, (value, format) => _run.Format(double.IsFinite(value) && Math.Abs(value) < 7.9e27 ? (decimal)value : 0m, format), palette, arguments);
                return new ItemLayout(null, parts, DesignHeight);
            }

            /// <summary>Tarihi birimin başına indirir (hafta pazartesiden).</summary>
            private static DateTime DateGroup(DateTime day, ChartDateGroup unit) => unit switch
            {
                ChartDateGroup.Day => day.Date,
                ChartDateGroup.Week => day.Date.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
                ChartDateGroup.Month => new DateTime(day.Year, day.Month, 1, 0, 0, 0, day.Kind),
                ChartDateGroup.Quarter => new DateTime(day.Year, (((day.Month - 1) / 3) * 3) + 1, 1, 0, 0, 0, day.Kind),
                ChartDateGroup.Year => new DateTime(day.Year, 1, 1, 0, 0, 0, day.Kind),
                _ => day,
            };

            private string DateLabel(DateTime value, ChartDateGroup unit) => unit switch
            {
                ChartDateGroup.Month => value.ToString("MMM yyyy", _run._culture),
                ChartDateGroup.Quarter => ReportText.Format("{0}. çeyrek {1}", ((value.Month - 1) / 3) + 1, value.Year),
                ChartDateGroup.Year => value.ToString("yyyy", _run._culture),
                _ => value.ToString("d", _run._culture),
            };

            private static double? Number(object? value) => ReportValue.Normalize(value) switch
            {
                decimal d => (double)d,
                double d => double.IsFinite(d) ? d : null,
                float f => f,
                int i => i,
                long l => l,
                short s => s,
                byte b => b,
                _ => null,
            };

            /// <summary>Öğenin özellik ifadelerinin satırdaki sonucu; ifade yoksa boş biçim.</summary>
            private ReportStyle Bound(object?[] row, ReportEvaluationContext context) => _bindings?.Evaluate(row, context) ?? StyleBindings.Empty;

            private ItemLayout Matrix(MatrixItem matrix, IReadOnlyList<object?[]> rows)
            {
                if (_matrices.TryGetValue(rows, out ItemLayout? cached))
                    return cached;

                ReportResult result = new ReportEngine(_run._options).Run(_matrix!, new ReportDataSet(_run._data.Fields, rows));
                (List<PrintedElement> cells, double height) = MatrixLayout.Build(matrix, result, _run._culture, Width);
                var layout = new ItemLayout(null, cells, height);
                _matrices[rows] = layout;
                return layout;
            }

            /// <summary>
            /// Alt raporu ana satır için basar: parametreler ana satırdan hesaplanır, alt raporun kaynağı bu değerlerle süzülür.
            /// Bant örneği birkaç kez ölçüldüğü için sonuç satıra göre saklanır.
            /// </summary>
            private ItemLayout Subreport(object?[] row, ReportEvaluationContext context)
            {
                if (_subreports.TryGetValue(row, out ItemLayout? cached))
                    return cached;

                ReportDocument sub = _subreport!;
                var supplied = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                foreach ((string name, ReportExpression expression) in _links!)
                    supplied[name] = expression.Evaluate(row, context);

                ReportDataSet? data;
                if (string.IsNullOrWhiteSpace(sub.DataSource))
                    data = new ReportDataSet([], []); // verisiz alt rapor (ör. ortak başlık)
                else if (!_run._sources.Data.TryGetValue(sub.DataSource, out data))
                    throw new ReportDefinitionException(ReportText.Format("Alt raporun veri kaynağı verilmedi: '{0}'.", sub.DataSource));

                ReportDefinition definition = sub.ToDefinition();
                Dictionary<string, object?> values = ReportParameterResolver
                    .ResolveAsync(definition, supplied, _run._options, lookupMatches: null, lenient: false, CancellationToken.None)
                    .GetAwaiter().GetResult();
                ReportDataSet filtered = new ReportEngine(_run._options).Filter(definition.Bind(values), data);
                (List<PrintedElement> parts, double height) = new Run(sub, filtered, values, _run._options, _run._sources, _run._fonts, _run._depth + 1, Width).Flow();

                var layout = new ItemLayout(null, parts, height);
                _subreports[row] = layout;
                return layout;
            }

            /// <summary>Tabloyu basar: satırlar sırayla, tekrarlanan satır bandın her satırı için; hücreler satırın yüksekliğinde.</summary>
            private ItemLayout Table(TableItem table, object?[] row, ReportEvaluationContext context)
            {
                double[] widths = ColumnWidths(table, Width);
                var lefts = new double[widths.Length];
                for (int c = 1; c < widths.Length; c++)
                    lefts[c] = lefts[c - 1] + widths[c - 1];

                IReadOnlyList<object?[]> scope = context.Rows ?? _run._data.Rows;
                var parts = new List<PrintedElement>();
                var spans = new List<RowSpanState>(); // birden çok satır kaplayan hücreler
                double y = 0;
                for (int r = 0; r < table.Rows.Count; r++)
                {
                    TableRow tableRow = table.Rows[r];
                    if (tableRow.Repeat)
                    {
                        // Tekrarlanan satırda RowNumber() tablodaki sırası (tek / çift biçim ve kurallar için).
                        int number = 0;
                        foreach (object?[] source in scope)
                            y += TableRowCells(table, r, source, context with { RowNumber = ++number }, widths, lefts, y, parts, spans);
                    }
                    else
                    {
                        y += TableRowCells(table, r, row, context, widths, lefts, y, parts, spans);
                    }
                }

                return new ItemLayout(null, parts, y);
            }

            private double TableRowCells(
                TableItem table, int rowIndex, object?[] row, ReportEvaluationContext context,
                double[] widths, double[] lefts, double y, List<PrintedElement> parts, List<RowSpanState> spans)
            {
                TableRow tableRow = table.Rows[rowIndex];
                TextTemplate[] templates = _cells![rowIndex];
                // Satır: ifade > kural > tek / çift biçim (> satırın sabit değeri, aşağıda).
                IReadOnlyDictionary<string, ReportStyle> styles = _run._document.Styles;
                ReportStyle rowStyle = StyleBindings.Overlay(
                    _rowBindings![rowIndex]?.Evaluate(row, context) ?? StyleBindings.Empty,
                    StyleBindings.Overlay(
                        StyleRules.Match(_rowRules![rowIndex], row, context),
                        StyleRules.Parity(StyleRules.Named(tableRow.OddStyle, styles), StyleRules.Named(tableRow.EvenStyle, styles), context.RowNumber) ?? StyleBindings.Empty));
                double size = table.FontSize;
                double padding = TextLayout.Millimeters(table.Padding);
                double lineHeight = size * TextLayout.LineFactor;
                var cells = new List<(TableCell Cell, double X, double Width, List<string> Lines, bool Bold, string? Family, ReportStyle Bound, int First, int Last)>();
                int column = 0;
                for (int i = 0; i < tableRow.Cells.Count && column < widths.Length; i++)
                {
                    TableCell cell = tableRow.Cells[i];
                    while (spans.FirstOrDefault(s => column >= s.First && column <= s.Last) is { } taken)
                        column = taken.Last + 1; // üst satırdan inen hücrenin sütunları atlanır
                    if (column >= widths.Length)
                        break;
                    int last = Math.Min(widths.Length, column + Math.Max(1, cell.ColSpan)) - 1;
                    double width = lefts[last] + widths[last] - lefts[column];
                    // Öncelik: hücrenin ifadesi > kuralı > değeri > satırın ifadesi > kuralı > tek / çift biçimi > değeri.
                    ReportStyle bound = StyleBindings.Overlay(
                        _cellBindings![rowIndex][i]?.Evaluate(row, context) ?? StyleBindings.Empty,
                        StyleRules.Match(_cellRules![rowIndex][i], row, context));
                    bool bold = bound.Bold ?? cell.Bold ?? rowStyle.Bold ?? tableRow.Bold ?? tableRow.Header;
                    bool italic = bound.Italic ?? rowStyle.Italic ?? false;
                    string value = templates[i].Evaluate(row, context, (v, f) => _run.Format(v, f ?? cell.Format));
                    (Func<string, double> measure, string? family) = _run.Measurer(table.FontFamily, bold, italic, size);
                    cells.Add((cell, lefts[column], width, TextLayout.Wrap(value, width - (2 * padding), measure, cell.WordWrap), bold, family, bound with { Italic = italic }, column, last));
                    column = last + 1;
                }

                double height = Math.Max(TextLayout.Millimeters(tableRow.Height), cells.Select(c => (c.Lines.Count * lineHeight) + (2 * padding)).DefaultIfEmpty(0).Max());
                bool border = table.BorderWidth > 0;
                // Üst satırlardan inen hücreler bu satır kadar uzar.
                foreach (RowSpanState span in spans)
                {
                    parts[span.Part] = parts[span.Part] with { Height = parts[span.Part].Height + height };
                    span.Remaining--;
                }

                spans.RemoveAll(s => s.Remaining <= 0);
                foreach ((TableCell cell, double x, double width, List<string> lines, bool bold, string? family, ReportStyle bound, int first, int lastColumn) in cells)
                {
                    if (cell.RowSpan > 1)
                        spans.Add(new RowSpanState { First = first, Last = lastColumn, Part = parts.Count, Remaining = cell.RowSpan - 1 });
                    parts.Add(new PrintedText(x, y, width, height, lines)
                    {
                        FontFamily = family,
                        FontSize = size,
                        Bold = bold,
                        Italic = bound.Italic == true,
                        Color = bound.Color ?? cell.Color ?? rowStyle.Color ?? "#000000",
                        Background = bound.Background ?? cell.Background ?? rowStyle.Background ?? tableRow.Background,
                        Align = bound.Align ?? cell.Align ?? rowStyle.Align ?? TextAlign.Left,
                        LineHeight = lineHeight,
                        Padding = padding,
                        BorderWidth = table.BorderWidth,
                        BorderColor = table.BorderColor,
                        BorderTop = border,
                        BorderRight = border,
                        BorderBottom = border,
                        BorderLeft = border,
                        RepeatGroup = 0,
                        IsRepeatHeader = tableRow.Header,
                    });
                }

                return height;
            }
        }

        // ------------------------------------------------------------ Table

        private static double[] ColumnWidths(TableItem table, double width)
        {
            int count = table.Columns.Count > 0 ? table.Columns.Count : Math.Max(1, table.Rows.Select(r => r.Cells.Sum(c => Math.Max(1, c.ColSpan))).DefaultIfEmpty(1).Max());
            double[] widths = table.Columns.Count > 0
                ? table.Columns.Select(TextLayout.Millimeters).ToArray()
                : Enumerable.Repeat(width / count, count).ToArray();
            double total = widths.Sum();
            if (width > 0 && total > width)
            {
                for (int c = 0; c < widths.Length; c++)
                    widths[c] *= width / total;
            }

            return widths;
        }

        /// <summary>Tabloda birden çok satır kaplayan hücre: sütunları, parçanın yeri ve kalan satır sayısı.</summary>
        private sealed class RowSpanState
        {
            public int First { get; init; }

            public int Last { get; init; }

            public int Part { get; init; }

            public int Remaining { get; set; }
        }

        /// <summary>Öğenin ölçüsü: tek öğe (<see cref="Element"/>) ya da öğenin içinde konumlu parçalar (<see cref="Parts"/>).</summary>
        private sealed record ItemLayout(PrintedElement? Element, IReadOnlyList<PrintedElement>? Parts, double Height);

        // ------------------------------------------------------------ örnekler

        private enum BandKind
        {
            ReportHeader,
            GroupHeader,
            Detail,
            GroupFooter,
            ReportFooter,
            NoData,
            PageHeader,
            PageFooter,
            VerticalHeader,
            VerticalDetail,
            VerticalTotal,
            /// <summary>Dikey diziliş biter (basılmaz).</summary>
            VerticalEnd,
        }

        private sealed record Instance
        {
            public CompiledBand? Band { get; init; }

            public BandKind Kind { get; init; }

            public object?[] Row { get; init; } = [];

            /// <summary>Toplamaların kapsamı.</summary>
            public IReadOnlyList<object?[]> Rows { get; init; } = [];

            public bool IsDetailRow { get; init; }

            /// <summary>Detay satırı sayfa toplamlarına girer mi (detay raporunun satırları girmez: alanları başka).</summary>
            public bool CountsOnPage { get; init; } = true;

            /// <summary>Detay satırının sırası (1'den; <c>RowNumber()</c>).</summary>
            public int RowNumber { get; init; }

            public int Level { get; init; }

            /// <summary>Grup sınırı (bant değil): başlangıç ya da bitiş.</summary>
            public ReportGroup? Group { get; init; }

            public bool IsGroupStart { get; init; }

            /// <summary>Önceki bantla aynı sayfada basılmalı (grup altlığı <see cref="ReportGroup.FooterWithLastDetail"/>).</summary>
            public bool KeepWithPrevious { get; init; }

            public int Ordinal { get; init; }

            /// <summary>Detay raporunda ana satır (<c>[^.alan]</c>).</summary>
            public object?[]? Parent { get; init; }

            /// <summary>Grup başlığında grubun anahtarı (açılır bantların denetimi).</summary>
            public string? DrillKey { get; init; }

            public static Instance ForBand(CompiledBand band, BandKind kind, object?[] row, IReadOnlyList<object?[]> rows) =>
                new() { Band = band, Kind = kind, Row = row, Rows = rows };

            public static Instance Start(ReportGroup group, int level, int ordinal) =>
                new() { Group = group, Level = level, IsGroupStart = true, Ordinal = ordinal };

            public static Instance End(ReportGroup group, int level) => new() { Group = group, Level = level };
        }

        private sealed record Measured(double Height, IReadOnlyList<PrintedElement> Elements)
        {
            public static readonly Measured Hidden = new(0, []);

            public bool IsHidden => ReferenceEquals(this, Hidden);
        }

        // ------------------------------------------------------------ sayfalama

        /// <summary>Bantları sayfalara yerleştirir; sayfa başlığı / altlığı ve sayfa bilgisi en sonda.</summary>
        private sealed class Paginator
        {
            private readonly Run _run;
            private readonly List<PageState> _pages = [];
            private readonly List<(Instance Header, ReportGroup Group)> _openGroups = [];
            private readonly List<int> _openOrdinals = []; // açık grupların sıraları (dıştan içe): sayfanın grup anahtarı
            private IReadOnlyList<(int Number, int Total)>? _printingGroups; // basılan sayfanın grup içi sayfa bilgisi
            /// <summary>Bu yükseklikten (pt) az yer kalmışsa bant bölünmez, yeni sayfada başlar.</summary>
            private const double MinSlice = 10;

            /// <summary>Bir bandın en çok parça sayısı (bozuk tanıma karşı güvenlik).</summary>
            private const int MaxSlices = 10_000;

            private readonly double _headerReserve;
            private readonly double _footerReserve;
            private PageState _page = null!;
            private bool _breakPending;
            private readonly List<Instance> _all = [];
            private int _cursor;
            private ColumnRun? _columns; // çok sütunlu detayın sürmekte olan dizilişi

            public Paginator(Run run)
            {
                _run = run;
                _headerReserve = Reserve(run._document.PageHeader);
                _footerReserve = Reserve(run._document.PageFooter);
                NewPage();
            }

            private double BodyTop => _run._top + _headerReserve;

            private double BodyBottom => _run._bottom - _footerReserve;

            private double BodyHeight => BodyBottom - BodyTop;

            /// <summary>Sayfa başlığı / altlığının ayrılan yüksekliği (sayfa bilgisi örnek değerle ölçülür).</summary>
            private double Reserve(ReportBand? band)
            {
                if (band is null)
                    return 0;
                var instance = Instance.ForBand(_run.Compiled(band), BandKind.PageHeader, _run._data.Rows.Count > 0 ? _run._data.Rows[0] : _run._emptyRow, _run._data.Rows);
                Measured measured = _run.Measure(instance, Context(instance.Rows, 999, 999));
                return Math.Max(_run.Compiled(band).Height, measured.Height);
            }

            private ReportEvaluationContext Context(IReadOnlyList<object?[]> rows, int page, int total) =>
                new() { TimeProvider = _run._options.TimeProvider, Rows = rows, PageNumber = page, TotalPages = total, GroupPages = page == 999 ? null : _printingGroups };

            /// <summary>Sayfanın grup anahtarları (dıştan içe; iç içe sıraların yolu): grup içi sayfa numarası için.</summary>
            private string[] GroupKeys()
            {
                var keys = new string[_openOrdinals.Count];
                for (int d = 0; d < keys.Length; d++)
                    keys[d] = string.Join('.', _openOrdinals.Take(d + 1));
                return keys;
            }

            public void Add(Instance instance) => _all.Add(instance);

            public List<PrintedPage> Finish(List<object?[]> rows)
            {
                // İptal ve ilerleme: ana raporda her 64 bantta bir (alt raporlar kendi sayfalamasını bildirmez).
                bool top = _run._depth == 0;
                IProgress<ReportRenderProgress>? progress = top ? _run._sources.Progress : null;
                for (_cursor = 0; _cursor < _all.Count; _cursor++)
                {
                    if ((_cursor & 63) == 0)
                    {
                        _run._sources.Cancellation.ThrowIfCancellationRequested();
                        progress?.Report(new ReportRenderProgress(_pages.Count, _cursor, _all.Count) { Pass = _run.Pass });
                    }

                    Place(_all[_cursor]);
                }

                EndVertical();
                if (!_run.RollPaper)
                    FillEmptySpace(0); // rapor altlığı yoksa sayfa sonuna kadar

                // Boş son sayfa (ör. son bantta PageBreakAfter) atılır.
                if (_pages.Count > 1 && _pages[^1].Bands.Count == 0)
                    _pages.RemoveAt(_pages.Count - 1);
                progress?.Report(new ReportRenderProgress(_pages.Count, _all.Count, _all.Count) { Pass = _run.Pass });

                // Rulo kağıt: sayfa en uzun içeriğe göre kısalır (altlık ve alt kenar boşluğu bandı içeriğin altına gelir).
                if (_run.RollPaper)
                {
                    double used = _pages.Max(p => p.Y) + _footerReserve;
                    double marginBottom = TextLayout.Millimeters(_run._document.Page.MarginBottom);
                    _run._bottom = Math.Min(_run._bottom, used);
                    _run._pageHeight = _run._bottom + marginBottom;
                }

                int total = _pages.Count;
                _run._root._fieldSequence = 0; // alan adları basılış sırasıyla
                CrossBands();
                int depth = _pages.Max(p => p.GroupKeys?.Length ?? 0);
                var printed = new List<PrintedPage>(total);
                for (int i = 0; i < total; i++)
                {
                    // Grup içi sayfa bilgisi: sayfanın ilk bandının grubunda kaçıncı sayfa, grup kaç sayfa (düzey düzey).
                    var groups = new (int Number, int Total)[depth];
                    for (int d = 0; d < depth; d++)
                    {
                        string? key = _pages[i].GroupKeys is { } keys && d < keys.Length ? keys[d] : null;
                        if (key is null)
                        {
                            groups[d] = (i + 1, total);
                            continue;
                        }

                        bool Same(PageState p) => p.GroupKeys is { } k && d < k.Length && k[d] == key;
                        groups[d] = (_pages.Take(i + 1).Count(Same), _pages.Count(Same));
                    }

                    _printingGroups = groups;
                    printed.Add(Print(_pages[i], i + 1, total, rows));
                }

                _printingGroups = null;
                return printed;
            }

            private void Place(Instance instance)
            {
                if (instance.Kind is BandKind.VerticalHeader or BandKind.VerticalDetail or BandKind.VerticalTotal or BandKind.VerticalEnd)
                {
                    PlaceVertical(instance);
                    return;
                }

                EndVertical();
                bool columned = instance is { IsDetailRow: true, Band.Columns: > 1 };
                if (_columns is not null && (!columned || !ReferenceEquals(_columns.Band, instance.Band) || !ReferenceEquals(_columns.Rows, instance.Rows)))
                    EndColumns();
                if (columned)
                {
                    PlaceColumn(instance);
                    return;
                }

                if (instance.Band is null)
                {
                    PlaceGroupBoundary(instance);
                    return;
                }

                // Sayfa bilgisi kullanan bant örnek değerle ölçülür, değer sayfalama bitince yeniden hesaplanır.
                ReportEvaluationContext context = Context(instance.Rows, 999, 999);
                Measured measured = _run.Measure(instance, context);
                if (measured.IsHidden)
                    return;
                if (instance.Kind == BandKind.ReportFooter)
                    FillEmptySpace(measured.Height); // altlıktan önce: altlığa yer kalacak kadar boş satır

                // Sayfa sonu öğeleri: bandın başında / sonunda ise önce / sonra, arada ise bant oradan bölünür.
                PrintedPageBreak[] marks = measured.Elements.OfType<PrintedPageBreak>().ToArray();
                bool breakBefore = marks.Any(m => m.Y <= 0.01);
                bool breakAfter = marks.Any(m => m.Y >= measured.Height - 0.01);
                List<double> inside = marks.Select(m => m.Y).Where(y => y > 0.01 && y < measured.Height - 0.01).Distinct().Order().ToList();

                // Önceki bandın "sonra sayfa sonu"su her zaman uyulur (rapor başlığı gövde sayılmasa da: kapak / içindekiler sayfası).
                if (_breakPending || ((instance.Band.Band.PageBreakBefore || breakBefore) && _page.HasBody))
                    NewPage();
                _breakPending = false;

                if (inside.Count > 0)
                {
                    PutBreaks(instance, measured.Height, inside);
                    if (instance.Band.Band.PageBreakAfter || breakAfter)
                        _breakPending = true;
                    return;
                }

                double needed = measured.Height;
                // Grup başlığı sayfanın dibinde yalnız kalmasın: ilk alt bantla birlikte sığmalı.
                if (instance.Kind == BandKind.GroupHeader)
                    needed += NextBandHeight();
                needed += NextKeptHeight(); // son satır altlıkla birlikte

                if (_page.Y + needed > BodyBottom + 0.01 && _page.HasBody)
                {
                    // Bölünebilen bant (KeepTogether kapalı) bu sayfada başlar; gerisi sonraki sayfaya.
                    bool breakable = !instance.Band.Band.KeepTogether && instance.Kind != BandKind.GroupHeader;
                    if (!breakable || BodyBottom - _page.Y < MinSlice)
                        NewPage(); // açık grupların başlıkları tekrar basılır (bu grubun kendi başlığı henüz açık değil)
                }

                if (_page.Y + measured.Height > BodyBottom + 0.01)
                    PutSplit(instance, measured); // bölünebilen ya da sayfadan uzun bant
                else
                    Put(instance, measured);
                if (instance.Kind == BandKind.GroupHeader && _openGroups.Count > 0 && _openGroups[^1].Header.Band is null)
                    _openGroups[^1] = (instance, _openGroups[^1].Group);

                if (instance.Band.Band.PageBreakAfter || breakAfter)
                    _breakPending = true;
            }

            /// <summary>Bandı sayfa sonu öğelerinin yerinden böler: her parça yeni sayfada (kesimler basılırken de aynı).</summary>
            private void PutBreaks(Instance instance, double height, List<double> breaks)
            {
                var cuts = new List<double>(breaks.Count);
                double previous = 0;
                foreach (double at in breaks)
                {
                    cuts.Add(at - previous);
                    previous = at;
                }

                if (_page.Y + cuts[0] > BodyBottom + 0.01 && _page.HasBody)
                    NewPage();
                for (int k = 0; k <= cuts.Count; k++)
                {
                    if (k > 0)
                        NewPage();
                    PutPart(instance, k < cuts.Count ? cuts[k] : height - previous, new Slice(cuts, k));
                }
            }

            /// <summary>
            /// Çok sütunlu detay satırı: soldan sağa (satırın en yüksek bandı kadar aşağı inilir) ya da yukarıdan aşağı (sütun
            /// dolunca sonraki sütunun başına; sütunlar bitince yeni sayfa). Bant bölünmez; gruba göre diziliş baştan başlar.
            /// </summary>
            private void PlaceColumn(Instance instance)
            {
                CompiledBand band = instance.Band!;
                Measured measured = _run.Measure(instance, Context(instance.Rows, 999, 999));
                if (measured.IsHidden)
                    return;
                double height = measured.Height;
                if (_columns is null || !ReferenceEquals(_columns.Page, _page))
                    _columns = new ColumnRun(band, instance.Rows, _page, _page.Y);

                ColumnRun run = _columns;
                if (band.Band.ColumnDirection == ColumnDirection.AcrossThenDown)
                {
                    if (run.Index == 0 && run.RowTop + height > BodyBottom + 0.01 && _page.HasBody)
                    {
                        NewPage();
                        run = _columns = new ColumnRun(band, instance.Rows, _page, _page.Y);
                    }

                    PutAt(instance, run.Index * band.ColumnStep, run.RowTop);
                    run.RowHeight = Math.Max(run.RowHeight, height);
                    run.Bottom = Math.Max(run.Bottom, run.RowTop + height);
                    if (++run.Index == band.Columns)
                    {
                        run.Index = 0;
                        run.RowTop += run.RowHeight;
                        run.RowHeight = 0;
                    }
                }
                else
                {
                    // Sığmıyorsa sonraki sütunun başı; sütun kalmadıysa (ya da sütun boşken sığmıyorsa) yeni sayfa.
                    bool fresh = false;
                    while (run.ColumnY + height > BodyBottom + 0.01 && !fresh)
                    {
                        if (run.ColumnY > run.Top + 0.01 && run.Index + 1 < band.Columns)
                        {
                            run.Index++;
                            run.ColumnY = run.Top;
                            continue;
                        }

                        if (!_page.HasBody)
                            break;
                        NewPage();
                        run = _columns = new ColumnRun(band, instance.Rows, _page, _page.Y);
                        fresh = true;
                    }

                    PutAt(instance, run.Index * band.ColumnStep, run.ColumnY);
                    run.ColumnY += height;
                    run.Bottom = Math.Max(run.Bottom, run.ColumnY);
                }

                _page.Y = run.Bottom;
            }

            /// <summary>Sütunlu diziliş biter: sonraki bant en uzun sütunun altından başlar.</summary>
            private void EndColumns()
            {
                if (_columns is { } run && ReferenceEquals(run.Page, _page))
                    _page.Y = Math.Max(_page.Y, run.Bottom);
                _columns = null;
            }

            private VerticalRun? _vertical;

            /// <summary>
            /// Dikey bant sütunu: şeridin sağına eklenir; sığmazsa yeni şerit (başlık sütunu tekrarlanır), şerit sayfaya sığmazsa
            /// yeni sayfa. Sütunlar bölünmez.
            /// </summary>
            private void PlaceVertical(Instance instance)
            {
                if (instance.Kind == BandKind.VerticalEnd)
                {
                    EndVertical();
                    return;
                }

                Measured measured = _run.Measure(instance, Context(instance.Rows, 999, 999));
                if (measured.IsHidden)
                    return;
                double width = instance.Band!.Width ?? _run.ContentWidth;

                if (instance.Kind == BandKind.VerticalHeader)
                {
                    EndVertical();
                    _vertical = new VerticalRun(_page, _page.Y) { Header = (instance, measured.Height, width) };
                    StartStrip(_vertical, measured.Height);
                    return;
                }

                VerticalRun run = _vertical ??= new VerticalRun(_page, _page.Y);
                if (run.X + width > _run.ContentWidth + 0.01 && run.X > run.HeaderWidth + 0.01)
                {
                    run.Top += run.Height; // yeni şerit
                    StartStrip(run, measured.Height);
                }
                else if (run.Top + measured.Height > BodyBottom + 0.01 && _page.HasBody && run.X <= run.HeaderWidth + 0.01)
                {
                    StartStrip(run, measured.Height);
                }

                PutAt(instance, run.X, run.Top);
                run.X += width;
                run.Height = Math.Max(run.Height, measured.Height);
                _page.Y = Math.Max(_page.Y, run.Top + run.Height);
            }

            /// <summary>Yeni şerit: sayfaya sığmıyorsa yeni sayfa; başlık sütunu soluna basılır.</summary>
            private void StartStrip(VerticalRun run, double height)
            {
                double needed = Math.Max(height, run.Header?.Height ?? 0);
                if (run.Top + needed > BodyBottom + 0.01 && _page.HasBody)
                {
                    NewPage();
                    run.Page = _page;
                    run.Top = _page.Y;
                }

                run.X = 0;
                run.Height = 0;
                if (run.Header is { } header)
                {
                    PutAt(header.Instance, 0, run.Top);
                    run.X = header.Width;
                    run.Height = header.Height;
                    _page.Y = Math.Max(_page.Y, run.Top + header.Height);
                }
            }

            /// <summary>Dikey diziliş biter: sonraki bant son şeridin altından başlar.</summary>
            private void EndVertical()
            {
                if (_vertical is { } run && ReferenceEquals(run.Page, _page))
                    _page.Y = Math.Max(_page.Y, run.Top + run.Height);
                _vertical = null;
            }

            /// <summary>Sürmekte olan dikey diziliş.</summary>
            private sealed class VerticalRun(PageState page, double top)
            {
                public PageState Page { get; set; } = page;

                public double Top { get; set; } = top;

                public double X { get; set; }

                public double Height { get; set; }

                public (Instance Instance, double Height, double Width)? Header { get; init; }

                public double HeaderWidth => Header?.Width ?? 0;
            }

            /// <summary>Sürmekte olan sütunlu diziliş (sayfa başına).</summary>
            private sealed class ColumnRun(CompiledBand band, IReadOnlyList<object?[]> rows, PageState page, double top)
            {
                public CompiledBand Band { get; } = band;

                public IReadOnlyList<object?[]> Rows { get; } = rows;

                public PageState Page { get; } = page;

                public double Top { get; } = top;

                public int Index { get; set; }

                public double RowTop { get; set; } = top;

                public double RowHeight { get; set; }

                public double ColumnY { get; set; } = top;

                public double Bottom { get; set; } = top;
            }

            private void PlaceGroupBoundary(Instance boundary)
            {
                if (!boundary.IsGroupStart)
                {
                    if (_openGroups.Count > 0)
                        _openGroups.RemoveAt(_openGroups.Count - 1);
                    if (_openOrdinals.Count > 0)
                        _openOrdinals.RemoveAt(_openOrdinals.Count - 1);
                    return;
                }

                ReportGroup group = boundary.Group!;
                if (group.PageBreakBefore && boundary.Ordinal > 0 && _page.HasBody)
                    NewPage();
                else if (group.KeepTogether && _page.HasBody)
                {
                    double height = GroupHeight();
                    if (height <= BodyHeight && _page.Y + height > BodyBottom + 0.01)
                        NewPage();
                }

                _openGroups.Add((boundary, group)); // başlık basılınca yerine konur
                _openOrdinals.Add(boundary.Ordinal);
            }

            /// <summary>Bu grubun (başlangıçtan bitişe) bantlarının toplam yüksekliği.</summary>
            private double GroupHeight()
            {
                double height = 0;
                int depth = 0;
                for (int i = _cursor + 1; i < _all.Count; i++)
                {
                    Instance next = _all[i];
                    if (next.Band is null)
                    {
                        if (next.IsGroupStart)
                            depth++;
                        else if (depth-- == 0)
                            break;
                        continue;
                    }

                    Measured measured = _run.Measure(next, Context(next.Rows, 999, 999));
                    height += measured.Height;
                    if (height > BodyHeight)
                        break; // zaten sığmaz
                }

                return height;
            }

            private double NextBandHeight()
            {
                for (int i = _cursor + 1; i < _all.Count; i++)
                {
                    if (_all[i].Band is null)
                        continue;
                    return _run.Measure(_all[i], Context(_all[i].Rows, 999, 999)).Height;
                }

                return 0;
            }

            /// <summary>Sonraki bant öncekiyle birlikte basılacaksa (altlık son satırla) yüksekliği; değilse 0.</summary>
            private double NextKeptHeight()
            {
                for (int i = _cursor + 1; i < _all.Count; i++)
                {
                    if (_all[i].Band is null)
                        continue;
                    return _all[i].KeepWithPrevious ? _run.Measure(_all[i], Context(_all[i].Rows, 999, 999)).Height : 0;
                }

                return 0;
            }

            /// <summary>Yeni sayfada açık grupların başlıkları (RepeatHeader) dıştan içe tekrar basılır.</summary>
            private void RepeatHeaders()
            {
                foreach ((Instance header, ReportGroup group) in _openGroups)
                {
                    if (header.Band is null || !group.RepeatHeader)
                        continue;
                    Measured measured = _run.Measure(header, Context(header.Rows, 999, 999));
                    if (!measured.IsHidden)
                        Put(header, measured);
                }
            }

            private void Put(Instance instance, Measured measured) => PutPart(instance, measured.Height, slice: null);

            /// <summary>Bandı verilen konuma koyar (sütunlu detay); sayfanın Y'sini çağıran yönetir.</summary>
            private void PutAt(Instance instance, double x, double y)
            {
                _page.GroupKeys ??= GroupKeys();
                _detailPlaced |= instance.IsDetailRow;
                _page.Bands.Add((instance, y, null, x));
                _page.HasBody = true;
                if (instance.CountsOnPage)
                    _page.Rows.Add(instance.Row);
            }

            private void PutPart(Instance instance, double height, Slice? slice)
            {
                _page.GroupKeys ??= GroupKeys();
                _detailPlaced |= instance.IsDetailRow;
                _page.Bands.Add((instance, _page.Y, slice, 0));
                _page.Y += height;
                if (instance.Kind != BandKind.ReportHeader)
                    _page.HasBody = true;
                if (instance is { IsDetailRow: true, CountsOnPage: true } && (slice is null || slice.Index == 0))
                    _page.Rows.Add(instance.Row); // bölünen satır başladığı sayfanın toplamına girer
            }

            /// <summary>
            /// Bandı sayfa sonlarından bölerek yerleştirir. Kesimler kaydedilir; sayfa basılırken bant sayfa bilgisiyle yeniden
            /// ölçülür ve aynı kesimlerle bölünür.
            /// </summary>
            private void PutSplit(Instance instance, Measured measured)
            {
                var cuts = new List<double>();
                IReadOnlyList<PrintedElement> elements = measured.Elements;
                double height = measured.Height;
                bool fresh = !_page.HasBody;
                for (int guard = 0; _page.Y + height > BodyBottom + 0.01 && guard < MaxSlices; guard++)
                {
                    double available = BodyBottom - _page.Y;
                    BandSplitter.Split split = BandSplitter.At(elements, height, available);
                    if ((split.Forced || available < MinSlice) && !fresh)
                    {
                        NewPage(); // bu sayfada uygun kesim yok: boş sayfada yeniden dene
                        fresh = true;
                        continue;
                    }

                    PutPart(instance, split.FirstHeight, new Slice(cuts, cuts.Count));
                    cuts.Add(available);
                    elements = split.Rest;
                    height = split.RestHeight;
                    NewPage();
                    fresh = true;
                }

                PutPart(instance, height, new Slice(cuts, cuts.Count));
            }

            /// <summary>Yeni sayfa; ilk sayfa dışında açık grupların başlıkları (RepeatHeader) tekrar basılır.</summary>
            private void NewPage()
            {
                _page = new PageState { Y = BodyTop };
                _pages.Add(_page);
                if (_pages.Count > 1)
                    RepeatHeaders();
            }

            /// <summary>Sayfanın son hali: bantlar sayfa bilgisiyle yeniden ölçülür, başlık ve altlık eklenir.</summary>
            private PrintedPage Print(PageState page, int number, int total, List<object?[]> allRows)
            {
                var elements = new List<PrintedElement>();
                bool first = number == 1;
                bool last = number == total;
                object?[] firstRow = page.Rows.Count > 0 ? page.Rows[0] : allRows.Count > 0 ? allRows[0] : _run._emptyRow;

                // Sayfa rengi ve (arkadaki) filigran en altta.
                if (_run._document.Page.Color is { Length: > 0 } pageColor)
                    elements.Add(new PrintedRectangle(0, 0, _run._pageWidth, _run._pageHeight) { Fill = pageColor, IsDecoration = true, IsPageBand = true });
                List<PrintedElement> watermark = Watermark(number, total, firstRow, page.Rows);
                bool behind = _run._document.Watermark?.ShowBehind != false;
                if (behind)
                    elements.AddRange(watermark);

                // İlk sayfada rapor başlığı sayfa başlığının üstündedir (DevExpress'teki sıra): gövdenin başındaki rapor başlığı
                // bantları sayfa başlığına ayrılan yükseklik kadar yukarı alınır, sayfa başlığı onların altına basılır.
                double headerTop = _run._top;
                double leadShift = 0;
                int leadCount = 0;
                if (first && _run._document.PageHeader is { PrintOnFirstPage: true })
                {
                    while (leadCount < page.Bands.Count && page.Bands[leadCount].Item1.Kind == BandKind.ReportHeader)
                        leadCount++;
                    if (leadCount > 0 && leadCount < page.Bands.Count)
                    {
                        leadShift = page.Bands[0].Item2 - _run._top;
                        headerTop = page.Bands[leadCount].Item2 - leadShift;
                    }
                    else
                    {
                        leadCount = 0;
                    }
                }

                if (_run._document.PageHeader is { } header && (!first || header.PrintOnFirstPage) && (!last || header.PrintOnLastPage))
                    AddBand(elements, Instance.ForBand(_run.Compiled(header), BandKind.PageHeader, firstRow, page.Rows), headerTop, number, total);

                for (int i = 0; i < page.Bands.Count; i++)
                {
                    (Instance instance, double y, Slice? slice, double x) = page.Bands[i];
                    AddBand(elements, instance, i < leadCount ? y - leadShift : y, number, total, slice, x);
                }
                if (_crossBands.TryGetValue(page, out List<PrintedElement>? crossing))
                    elements.AddRange(crossing);
                if (!behind)
                    elements.AddRange(watermark);

                if (_run._document.PageFooter is { } footer && (!first || footer.PrintOnFirstPage) && (!last || footer.PrintOnLastPage))
                {
                    var instance = Instance.ForBand(_run.Compiled(footer), BandKind.PageFooter, firstRow, page.Rows);
                    AddBand(elements, instance, _run._bottom - _footerReserve, number, total);
                }

                // Kenar boşluğu bantları: kağıdın üstünden / alt kenar boşluğunun başından, gövdeyi itmeden.
                if (_run._depth == 0 && _run._document.TopMargin is { } topMargin)
                    AddBand(elements, Instance.ForBand(_run.Compiled(topMargin), BandKind.PageHeader, firstRow, page.Rows), 0, number, total);
                if (_run._depth == 0 && _run._document.BottomMargin is { } bottomMargin)
                    AddBand(elements, Instance.ForBand(_run.Compiled(bottomMargin), BandKind.PageFooter, firstRow, page.Rows), _run._bottom, number, total);

                return new PrintedPage(number, elements);
            }

            private readonly Dictionary<PageState, List<PrintedElement>> _crossBands = new(ReferenceEqualityComparer.Instance);

            /// <summary>
            /// Çapraz bant öğelerinin sayfa parçaları: başlangıç bandı görülünce açılır, bitiş bandında kapanır; sayfa açıkken
            /// biterse gövdenin altına kadar çizilir ve sonraki sayfada gövdenin üstünden devam eder.
            /// </summary>
            private void CrossBands()
            {
                if (_run._document.CrossBandItems.Count == 0)
                    return;
                var names = new Dictionary<ReportBand, string>(ReferenceEqualityComparer.Instance);
                foreach ((string bandName, ReportBand band) in _run._document.Bands)
                    names.TryAdd(band, bandName);
                foreach (CrossBandItem item in _run._document.CrossBandItems)
                {
                    double? open = null;
                    foreach (PageState page in _pages)
                    {
                        if (open is not null)
                            open = BodyTop; // önceki sayfadan devam
                        foreach ((Instance instance, double y, Slice? slice, double _) in page.Bands.OrderBy(b => b.Y))
                        {
                            if (instance.Band is null || !names.TryGetValue(instance.Band.Band, out string? name))
                                continue;
                            if (open is null && string.Equals(name, item.StartBand, StringComparison.OrdinalIgnoreCase))
                                open = y + TextLayout.Millimeters(item.StartOffset);
                            if (open is not null && string.Equals(name, item.EndBand, StringComparison.OrdinalIgnoreCase))
                            {
                                double height = item.EndOffset is { } offset
                                    ? TextLayout.Millimeters(offset)
                                    : slice is null ? _run.Measure(instance, Context(instance.Rows, 999, 999)).Height : 0;
                                Segment(page, item, open.Value, y + height);
                                open = null;
                            }
                        }

                        if (open is not null)
                            Segment(page, item, open.Value, BodyBottom);
                    }
                }
            }

            private void Segment(PageState page, CrossBandItem item, double top, double bottom)
            {
                if (bottom - top < 0.01)
                    return;
                if (!_crossBands.TryGetValue(page, out List<PrintedElement>? list))
                    _crossBands[page] = list = [];
                double x = _run._left + TextLayout.Millimeters(item.X);
                list.Add(item.Kind == CrossBandKind.Box
                    ? new PrintedRectangle(x, top, TextLayout.Millimeters(item.Width), bottom - top) { BorderColor = item.Color, BorderWidth = item.Thickness, Dash = item.Dash }
                    : new PrintedLine(x, top, 0, bottom - top) { Color = item.Color, Thickness = item.Thickness, Dash = item.Dash });
            }

            private TextTemplate? _watermarkText;
            private ReportImageData? _watermarkImage;
            private bool _watermarkReady;

            /// <summary>Filigranın parçaları (sayfa ortasında, döndürülmüş metin ve / veya görüntü).</summary>
            private List<PrintedElement> Watermark(int number, int total, object?[] row, IReadOnlyList<object?[]> rows)
            {
                var parts = new List<PrintedElement>();
                if (_run._document.Watermark is not { } mark || !mark.OnPage(number))
                    return parts;
                if (!_watermarkReady)
                {
                    _watermarkReady = true;
                    if (!string.IsNullOrWhiteSpace(mark.Text))
                        _watermarkText = TextTemplate.Parse(mark.Text, _run._scope.Full);
                    if (!string.IsNullOrWhiteSpace(mark.Image))
                        _watermarkImage = ReportImage.Load(mark.Image, _run._document.Images);
                }

                double width = _run._pageWidth, height = _run._pageHeight;
                if (_watermarkImage is { } image)
                {
                    double natural = image.PixelWidth * 0.75, naturalHeight = image.PixelHeight * 0.75;
                    double zoom = Math.Min(width * 0.8 / natural, height * 0.8 / naturalHeight);
                    (double w, double h) = mark.ImageSizing switch
                    {
                        ImageSizing.Stretch => (width, height),
                        ImageSizing.Normal => (natural, naturalHeight),
                        ImageSizing.Squeeze when zoom >= 1 => (natural, naturalHeight),
                        _ => (natural * zoom, naturalHeight * zoom),
                    };
                    parts.Add(new PrintedImage(0, 0, width, height)
                    {
                        Data = image.Bytes,
                        ContentType = image.ContentType,
                        PixelWidth = image.PixelWidth,
                        PixelHeight = image.PixelHeight,
                        ImageX = (width - w) / 2,
                        ImageY = (height - h) / 2,
                        ImageWidth = w,
                        ImageHeight = h,
                        IsDecoration = true,
                        IsPageBand = true,
                    });
                }

                if (_watermarkText is { } template)
                {
                    string text = template.Evaluate(row, Context(rows, number, total), (v, f) => _run.Format(v, f));
                    if (text.Length > 0)
                    {
                        parts.Add(new PrintedText(0, 0, width, height, [text])
                        {
                            FontSize = mark.FontSize,
                            Bold = mark.Bold,
                            Color = mark.Color,
                            Align = TextAlign.Center,
                            VerticalAlign = VerticalAlign.Middle,
                            LineHeight = mark.FontSize * TextLayout.LineFactor,
                            Padding = 0,
                            Angle = ((mark.Angle % 360) + 360) % 360,
                            IsDecoration = true,
                            IsPageBand = true,
                        });
                    }
                }

                return parts;
            }

            private bool _filled;
            private bool _detailPlaced; // en az bir detay satırı yerleşti (boş raporda doldurma yok)

            /// <summary>
            /// Boş alanı doldurur (<see cref="ReportBand.FillEmptySpace"/>): rapor altlığı için <paramref name="reserve"/> kadar
            /// yer bırakılarak sayfanın kalanı boş detay bantlarıyla doldurulur. Bir kez (son detaydan sonra).
            /// </summary>
            private void FillEmptySpace(double reserve)
            {
                if (_filled || !_detailPlaced || _run._document.Detail is not { FillEmptySpace: true } detail)
                    return;
                _filled = true;
                var empty = Instance.ForBand(_run.Compiled(detail), BandKind.Detail, _run._emptyRow, Array.Empty<object?[]>()) with { CountsOnPage = false };
                Measured measured = _run.Measure(empty, Context(empty.Rows, 999, 999));
                if (measured.IsHidden || measured.Height <= 0.5)
                    return;
                for (int guard = 0; guard < 1000 && _page.Y + measured.Height <= BodyBottom - reserve + 0.01; guard++)
                    Put(empty, measured);
            }

            private void AddBand(List<PrintedElement> elements, Instance instance, double y, int number, int total, Slice? slice = null, double x = 0)
            {
                Measured measured = _run.Measure(instance, Context(instance.Rows, number, total));
                IReadOnlyList<PrintedElement> part = slice is null ? measured.Elements : slice.Of(measured);
                bool pageBand = instance.Kind is BandKind.PageHeader or BandKind.PageFooter;
                foreach (PrintedElement element in part)
                {
                    if (element is not PrintedPageBreak)
                        elements.Add(element with { X = element.X + _run._left + x, Y = element.Y + y, IsPageBand = pageBand });
                }
            }

            /// <summary>Bölünmüş bandın bir parçası: <see cref="Index"/> kesimden sonraki kısım (son parçada kesim yok).</summary>
            private sealed record Slice(List<double> Cuts, int Index)
            {
                public IReadOnlyList<PrintedElement> Of(Measured measured)
                {
                    IReadOnlyList<PrintedElement> elements = measured.Elements;
                    double height = measured.Height;
                    for (int i = 0; i < Index; i++)
                    {
                        BandSplitter.Split split = BandSplitter.At(elements, height, Cuts[i]);
                        elements = split.Rest;
                        height = split.RestHeight;
                    }

                    return Index < Cuts.Count ? BandSplitter.At(elements, height, Cuts[Index]).First : elements;
                }
            }

            private sealed class PageState
            {
                public double Y { get; set; }

                public bool HasBody { get; set; }

                /// <summary>Bantlar: üstten konum, bölünmüşse parçası, soldan kayma (sütunlu detay).</summary>
                public List<(Instance Instance, double Y, Slice? Slice, double X)> Bands { get; } = [];

                /// <summary>Sayfanın ilk bandı yerleşirken açık grupların anahtarları (grup içi sayfa numarası).</summary>
                public string[]? GroupKeys { get; set; }

                /// <summary>Bu sayfadaki detay satırları (sayfa toplamları).</summary>
                public List<object?[]> Rows { get; } = [];
            }
        }
    }
}
