// Expressions/ReportExpression.cs: İfade dili: ayrıştırıcı, tip denetimi, bellekte değerlendirme ve LINQ'e çevirme.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting;

/// <summary>
/// Hesaplanmış alan, filtre ve parametre varsayılanı ifadeleri (DevExpress'in "criteria language"ına benzer). Kendi
/// yorumlayıcısı vardır: kod çalıştırmaz, yalnızca aşağıdaki işleç ve fonksiyonlar (ve uygulamanın eklediği
/// <see cref="ReportFunction"/>'lar) kullanılabilir; uzunluk, derinlik ve metin sonucu sınırlıdır
/// (<see cref="ReportExpressionLimits"/>). Ayrıştırırken tipler denetlenir (ör. metin × sayı hatadır).
/// <list type="bullet">
/// <item>Alanlar: <c>[unitPrice]</c>; parametreler: <c>?baslangic</c>; sabitler: <c>12.5</c>, <c>'metin'</c> (<c>''</c> = tek tırnak), <c>true</c>, <c>false</c>, <c>null</c></item>
/// <item>İşleçler: <c>+ - * / %</c>, <c>= != &lt;&gt; &lt; &lt;= &gt; &gt;=</c>, <c>and or not</c> (<c>&amp;&amp; || !</c>); metin + metin birleştirir</item>
/// <item>Liste ve aralık: <c>[ulke] in ('TR', 'DE')</c>, <c>[ulke] not in (?ulkeler)</c>, <c>[tutar] between (100, ?ust)</c></item>
/// <item>Fonksiyonlar: <see cref="BuiltInFunctions"/> (Iif, IsNull, Coalesce, Round, Year, AddMonths, Upper, Format ...)</item>
/// </list>
/// Boş (null) değerle aritmetik boş verir; boşla karşılaştırma (in ve between dahil) yanlıştır (<c>IsNull</c> kullan).
/// </summary>
public sealed class ReportExpression
{
    private readonly Node _root;
    private readonly Settings _settings;

    private ReportExpression(string text, Node root, Settings settings, IReadOnlySet<string> parameters, bool aggregates, bool pageInfo)
    {
        Text = text;
        _root = root;
        _settings = settings;
        Parameters = parameters;
        UsesAggregates = aggregates;
        UsesPageInfo = pageInfo;
    }

    /// <summary>Toplama fonksiyonu içeriyor mu (<see cref="ReportExpressionScope.AllowAggregates"/>).</summary>
    public bool UsesAggregates { get; }

    /// <summary>Sayfa bilgisi içeriyor mu: değeri sayfalama bittikten sonra hesaplanır.</summary>
    public bool UsesPageInfo { get; }

    public string Text { get; }

    /// <summary>Sonucun tipi (bilinmiyorsa <see langword="null"/>: ör. tipi verilmemiş alan, <c>null</c> sabiti).</summary>
    public ReportDataType? ResultType => _root.Type;

    /// <summary>İfadenin kullandığı parametreler (<c>?ad</c>, küçük harfle).</summary>
    public IReadOnlySet<string> Parameters { get; }

    /// <summary>Yerleşik fonksiyonlar (ifade editörü için).</summary>
    public static IReadOnlyList<ReportFunctionInfo> BuiltInFunctions => ReportFunctions.Describe(null);

    /// <summary>Yerleşik ve uygulamanın fonksiyonları (ifade editörü, <c>GET /functions</c>).</summary>
    public static IReadOnlyList<ReportFunctionInfo> DescribeFunctions(IEnumerable<ReportFunction>? custom) => ReportFunctions.Describe(custom);

    /// <summary>İfadeyi ayrıştırır; alan adlarını <paramref name="fieldIndex"/> ile çözer (bilinmeyen alan hata).</summary>
    /// <exception cref="ReportDefinitionException">Söz dizimi hatası ya da bilinmeyen alan/fonksiyon.</exception>
    public static ReportExpression Parse(string text, Func<string, int> fieldIndex)
    {
        ArgumentNullException.ThrowIfNull(fieldIndex);
        return Parse(text, new ReportExpressionScope(fieldIndex));
    }

    /// <summary>İfadeyi verilen ortamda ayrıştırır ve tiplerini denetler.</summary>
    /// <exception cref="ReportDefinitionException">Söz dizimi, tip ya da sınır hatası; bilinmeyen alan/parametre/fonksiyon.</exception>
    public static ReportExpression Parse(string text, ReportExpressionScope scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        ArgumentNullException.ThrowIfNull(scope);
        if (text.Length > scope.Limits.MaxLength)
            throw new ReportDefinitionException(ReportText.Format("İfade çok uzun ({0:N0} karakter, sınır {1:N0}).", text.Length, scope.Limits.MaxLength));

        var settings = new Settings(scope.Culture, scope.Limits);
        var parser = new Parser(text, scope);
        Node root = parser.ParseAll();
        return new ReportExpression(text, root, settings, parser.UsedParameters, parser.UsesAggregates, parser.UsesPageInfo);
    }

    /// <summary>LINQ ifadesine çevirir (veritabanında hesaplanması için); çevrilemiyorsa <see langword="null"/>.</summary>
    internal System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => _root.Translate(translator);

    /// <summary>Satırda değerlendirir (satır değerleri alan sırasında).</summary>
    public object? Evaluate(object?[] row, TimeProvider? timeProvider = null) =>
        _root.Evaluate(new Context(row, timeProvider ?? TimeProvider.System, _settings, null, 0, 0, 0, null, null));

    /// <summary>Toplama kapsamı ve sayfa bilgisiyle değerlendirir (belge raporları).</summary>
    public object? Evaluate(object?[] row, ReportEvaluationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _root.Evaluate(new Context(row, context.TimeProvider ?? TimeProvider.System, _settings, context.Rows, context.PageNumber, context.TotalPages, context.RowNumber, context.AllRows, context.GroupPages, context.Parent));
    }

    // ---------------------------------------------------------------- değerlendirme

    private sealed record Settings(CultureInfo Culture, ReportExpressionLimits Limits);

    private readonly record struct Context(
        object?[] Row, TimeProvider Time, Settings Settings, IReadOnlyList<object?[]>? Rows, int Page, int Pages, int RowNumber, IReadOnlyList<object?[]>? AllRows,
        IReadOnlyList<(int Number, int Total)>? GroupPages, object?[]? Parent = null);

    private abstract class Node
    {
        public ReportDataType? Type { get; init; }

        public abstract object? Evaluate(in Context context);

        /// <summary>LINQ ifadesine çevirir (veritabanında çalışsın diye); çevrilemiyorsa <see langword="null"/>.</summary>
        public abstract System.Linq.Expressions.Expression? Translate(LinqTranslator translator);
    }

    private sealed class Literal(object? value) : Node
    {
        public override object? Evaluate(in Context context) => value;

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => translator.Literal(value);
    }

    private sealed class Field(int index) : Node
    {
        public override object? Evaluate(in Context context) => index < context.Row.Length ? ReportValue.Normalize(context.Row[index]) : null;

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => translator.Field(index);
    }

    /// <summary><c>[alan!biçim]</c>: alanın raporun kültürüyle biçimlenmiş metni (boş alan boş kalır).</summary>
    private sealed class Formatted(Node inner, string format) : Node
    {
        public override object? Evaluate(in Context context) =>
            inner.Evaluate(context) is { } value ? ReportFunctions.FormatValue(value, format, context.Settings.Culture) : null;

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary><c>?ad</c>: değeri çalıştırmadan önce bağlanır; veritabanında sabit olarak gider.</summary>
    private sealed class Parameter(string name, ReportParameterBinding binding) : Node
    {
        public string Name => name;

        public bool IsMulti => binding.MultiValue;

        public IReadOnlyList<object?> Values => binding.Value switch
        {
            null => [],
            IReadOnlyList<object?> list => list,
            var single => [single],
        };

        public override object? Evaluate(in Context context) => binding.MultiValue ? Values : binding.Value;

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) =>
            binding.MultiValue ? null : translator.Literal(binding.Value);
    }

    private sealed class Unary(char op, Node operand) : Node
    {
        public override object? Evaluate(in Context context)
        {
            object? value = operand.Evaluate(context);
            return op switch
            {
                '-' => ReportValue.ToDecimal(value) is { } d ? (object)(-d) : null,
                _ => value is bool b ? (object)!b : null, // not
            };
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) =>
            operand.Translate(translator) is { } inner ? translator.Unary(op, inner) : null;
    }

    private sealed class Binary(string op, Node left, Node right) : Node
    {
        public override object? Evaluate(in Context context)
        {
            if (op == "and")
                return ReportValue.IsTrue(left.Evaluate(context)) && ReportValue.IsTrue(right.Evaluate(context));
            if (op == "or")
                return ReportValue.IsTrue(left.Evaluate(context)) || ReportValue.IsTrue(right.Evaluate(context));

            object? a = left.Evaluate(context);
            object? b = right.Evaluate(context);

            switch (op)
            {
                case "=":
                    return a is not null && b is not null && ReportValue.Compare(a, b) == 0;
                case "!=":
                    return a is not null && b is not null && ReportValue.Compare(a, b) != 0;
                case "<":
                    return a is not null && b is not null && ReportValue.Compare(a, b) < 0;
                case "<=":
                    return a is not null && b is not null && ReportValue.Compare(a, b) <= 0;
                case ">":
                    return a is not null && b is not null && ReportValue.Compare(a, b) > 0;
                case ">=":
                    return a is not null && b is not null && ReportValue.Compare(a, b) >= 0;
            }

            if (op == "+" && (a is string || b is string))
                return a is null || b is null ? null : ReportFunctions.Limit(string.Concat(ReportFunctions.ToText(a), ReportFunctions.ToText(b)), context.Settings.Limits);

            if (ReportValue.ToDecimal(a) is not { } x || ReportValue.ToDecimal(b) is not { } y)
                return null;

            try
            {
                return op switch
                {
                    "+" => x + y,
                    "-" => x - y,
                    "*" => x * y,
                    "/" => y == 0 ? null : x / y,
                    "%" => y == 0 ? null : x % y,
                    _ => throw new InvalidOperationException(op),
                };
            }
            catch (OverflowException)
            {
                return null; // decimal aralığının dışı
            }
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) =>
            left.Translate(translator) is { } a && right.Translate(translator) is { } b ? translator.Binary(op, a, b) : null;
    }

    /// <summary><c>x in (a, b, ?liste)</c> / <c>not in</c>: boş x için yanlış.</summary>
    private sealed class In(Node value, Node[] items, bool negate) : Node
    {
        public override object? Evaluate(in Context context)
        {
            object? x = value.Evaluate(context);
            if (x is null)
                return false;

            bool found = false;
            foreach (Node item in items)
            {
                if (item is Parameter { IsMulti: true } list)
                    found = list.Values.Any(v => v is not null && ReportValue.Compare(x, v) == 0);
                else if (item.Evaluate(context) is { } v)
                    found = ReportValue.Compare(x, v) == 0;
                if (found)
                    break;
            }

            return negate ? !found : found;
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator)
        {
            if (value.Translate(translator) is not { } x)
                return null;

            var candidates = new List<System.Linq.Expressions.Expression>();
            foreach (Node item in items)
            {
                if (item is Parameter { IsMulti: true } list)
                {
                    foreach (object? v in list.Values)
                    {
                        if (v is null)
                            continue;
                        if (translator.Literal(v) is not { } constant)
                            return null;
                        candidates.Add(constant);
                    }
                }
                else if (item.Translate(translator) is { } translated)
                {
                    candidates.Add(translated);
                }
                else
                {
                    return null;
                }
            }

            return translator.In(x, candidates, negate);
        }
    }

    /// <summary><c>x between (a, b)</c>: iki uç dahil; boş x için yanlış.</summary>
    private sealed class Between(Node value, Node low, Node high) : Node
    {
        public override object? Evaluate(in Context context)
        {
            object? x = value.Evaluate(context);
            object? a = low.Evaluate(context);
            object? b = high.Evaluate(context);
            return x is not null && a is not null && b is not null && ReportValue.Compare(x, a) >= 0 && ReportValue.Compare(x, b) <= 0;
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) =>
            value.Translate(translator) is { } x && low.Translate(translator) is { } a && high.Translate(translator) is { } b
            && translator.Binary(">=", x, a) is { } lower && translator.Binary("<=", x, b) is { } upper
                ? translator.Binary("and", lower, upper)
                : null;
    }

    private sealed class Call(string name, Node[] args) : Node
    {
        public override object? Evaluate(in Context context)
        {
            switch (name)
            {
                // Koşullar kısa devre: yalnızca gereken dal değerlendirilir.
                case "iif":
                    for (int i = 0; i + 1 < args.Length; i += 2)
                    {
                        if (ReportValue.IsTrue(args[i].Evaluate(context)))
                            return args[i + 1].Evaluate(context);
                    }

                    return args.Length % 2 == 1 ? args[^1].Evaluate(context) : null;
                case "isnull":
                    object? first = args[0].Evaluate(context);
                    if (args.Length == 1)
                        return first is null || first is IReadOnlyList<object?> { Count: 0 };
                    return first ?? args[1].Evaluate(context);
                case "coalesce":
                    foreach (Node arg in args)
                    {
                        if (arg.Evaluate(context) is { } value)
                            return value;
                    }

                    return null;
                case "today":
                    return context.Time.GetLocalNow().DateTime.Date;
                case "now":
                    return context.Time.GetLocalNow().DateTime;
                case var relative when ReportFunctions.RelativeDates.Contains(relative):
                    return ReportFunctions.Relative(relative, args[0].Evaluate(context), context.Time.GetLocalNow().DateTime, context.Settings.Culture.DateTimeFormat.FirstDayOfWeek);
            }

            var values = new object?[args.Length];
            for (int i = 0; i < args.Length; i++)
                values[i] = args[i].Evaluate(context);

            return ReportFunctions.Invoke(name, values, context.Settings.Culture, context.Settings.Limits);
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator)
        {
            // Çok değerli parametre için IsNull(?p): sabit.
            if (name == "isnull" && args is [Parameter { IsMulti: true } list])
                return System.Linq.Expressions.Expression.Constant(list.Values.Count == 0);

            var translated = new System.Linq.Expressions.Expression[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i].Translate(translator) is not { } arg)
                    return null;
                translated[i] = arg;
            }

            return translator.Call(name, translated);
        }
    }

    /// <summary>
    /// Kapsamın satırları üzerinde toplama (belge raporları): her satırda iç ifade değerlendirilir. Koşullu biçimde
    /// (<c>SumIf</c>, <c>CountIf</c> …) yalnızca koşulu doğru olan satırlar.
    /// </summary>
    private sealed class Aggregate(ReportAggregate kind, Node? inner, Node? condition = null) : Node
    {
        public override object? Evaluate(in Context context)
        {
            IReadOnlyList<object?[]> rows = context.Rows ?? [context.Row];
            var accumulator = new Accumulator(kind, inner is null);
            foreach (object?[] row in rows)
            {
                Context at = context with { Row = row };
                if (condition is not null && !ReportValue.IsTrue(condition.Evaluate(at)))
                    continue;
                accumulator.Add(inner?.Evaluate(at));
            }

            return accumulator.Result(null);
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary>
    /// İç içe koleksiyon üzerinde toplama (<c>[satirlar][[tutar] &gt; 0].Sum([tutar])</c>): satırın alanındaki öğeler;
    /// öğe ifadelerinde <c>[^.alan]</c> bu satır. Satır başına hesaplanır (kapsam gerekmez).
    /// </summary>
    private sealed class NestedAggregate(int field, ReportAggregate kind, Node? inner, Node? condition) : Node
    {
        public override object? Evaluate(in Context context)
        {
            var accumulator = new Accumulator(kind, inner is null);
            if (field < context.Row.Length && context.Row[field] is ReportDataSet items)
            {
                foreach (object?[] item in items.Rows)
                {
                    Context at = context with { Row = item, Rows = null, Parent = context.Row };
                    if (condition is not null && !ReportValue.IsTrue(condition.Evaluate(at)))
                        continue;
                    accumulator.Add(inner?.Evaluate(at));
                }
            }

            return accumulator.Result(null);
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary><c>[^.alan]</c>: üst satırın alanı (iç içe koleksiyon süzgecinde ana satır, detay raporunda ana rapor).</summary>
    private sealed class ParentField(int index) : Node
    {
        public override object? Evaluate(in Context context) =>
            context.Parent is { } parent && index < parent.Length ? ReportValue.Normalize(parent[index]) : null;

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary>
    /// Kapsamın satırları üzerinde önek hesapları (yürüyen toplam, yüzde): satır listesi başına bir kez hesaplanır, satırın
    /// konumu başvurusundan bulunur. Detayda konum o satır; detay dışında (grup altlığı) kapsamın son satırı.
    /// </summary>
    private abstract class ScopedNode(bool report) : Node
    {
        private Prefix? _cache; // son kullanılan satır listesinin hesabı (başvuru değişimi atomik)

        protected sealed record Prefix(IReadOnlyList<object?[]> Rows, Dictionary<object?[], int> Index, object?[] Results, object? Total);

        protected Prefix? For(in Context context)
        {
            IReadOnlyList<object?[]>? rows = report ? context.AllRows ?? context.Rows : context.Rows;
            if (rows is null || rows.Count == 0)
                return null;
            Prefix? cache = _cache;
            if (cache is null || !ReferenceEquals(cache.Rows, rows))
            {
                var index = new Dictionary<object?[], int>(rows.Count, ReferenceEqualityComparer.Instance);
                for (int i = 0; i < rows.Count; i++)
                    index.TryAdd(rows[i], i);
                (object?[] results, object? total) = Compute(rows, context);
                cache = new Prefix(rows, index, results, total);
                _cache = cache;
            }

            return cache;
        }

        /// <summary>Satırın kapsamdaki konumu; bulunamazsa -1.</summary>
        protected static int Position(Prefix prefix, in Context context)
        {
            object?[] anchor = context.RowNumber > 0 || context.Rows is not { Count: > 0 } scope ? context.Row : scope[^1];
            return prefix.Index.TryGetValue(anchor, out int position) ? position : -1;
        }

        protected abstract (object?[] Results, object? Total) Compute(IReadOnlyList<object?[]> rows, in Context context);

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary>Yürüyen toplama: kapsamın başından satıra kadar (DevExpress'teki Running summary).</summary>
    private sealed class Running(ReportAggregate kind, Node? inner, bool report) : ScopedNode(report)
    {
        public override object? Evaluate(in Context context)
        {
            Prefix? prefix = For(context);
            if (prefix is null)
                return null;
            int position = Position(prefix, context);
            return position >= 0 ? prefix.Results[position] : prefix.Total;
        }

        protected override (object?[] Results, object? Total) Compute(IReadOnlyList<object?[]> rows, in Context context)
        {
            var accumulator = new Accumulator(kind, inner is null);
            var results = new object?[rows.Count];
            for (int i = 0; i < rows.Count; i++)
            {
                accumulator.Add(inner is null ? null : inner.Evaluate(context with { Row = rows[i], RowNumber = i + 1 }));
                results[i] = accumulator.Result(null);
            }

            return (results, results[^1]);
        }
    }

    /// <summary>Kapsamın toplamına oranı: <c>x / Sum(x)</c> (toplam 0 ya da boşsa boş).</summary>
    private sealed class PercentOfTotal(Node inner, bool report) : ScopedNode(report)
    {
        public override object? Evaluate(in Context context)
        {
            if (For(context) is not { Total: decimal total } || total == 0 || ReportValue.ToDecimal(inner.Evaluate(context)) is not { } value)
                return null;
            return value / total;
        }

        protected override (object?[] Results, object? Total) Compute(IReadOnlyList<object?[]> rows, in Context context)
        {
            var accumulator = new Accumulator(ReportAggregate.Sum, false);
            foreach (object?[] row in rows)
                accumulator.Add(inner.Evaluate(context with { Row = row }));
            return ([], accumulator.Result(null));
        }
    }

    private sealed class PageInfo(bool total) : Node
    {
        public override object? Evaluate(in Context context) => (decimal)(total ? context.Pages : context.Page);

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary>Grubun içinde sayfa numarası / sayfa sayısı (DevExpress'teki RunningBand); grup düzeyi 1'den (en dış grup).</summary>
    private sealed class GroupPageInfo(bool total, int level) : Node
    {
        public override object? Evaluate(in Context context)
        {
            if (context.GroupPages is not { } pages || level < 1 || level > pages.Count)
                return (decimal)(total ? context.Pages : context.Page); // grup yok: raporun sayfası
            (int number, int count) = pages[level - 1];
            return (decimal)(total ? count : number);
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary>Detay satırının sırası (<see cref="ReportEvaluationContext.RowNumber"/>): tek/çift satır biçimi için.</summary>
    private sealed class RowNumberNode : Node
    {
        public override object? Evaluate(in Context context) => (decimal)context.RowNumber;

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    /// <summary>Uygulamanın fonksiyonu: yalnızca bellekte.</summary>
    private sealed class Custom(ReportFunction function, Node[] args) : Node
    {
        public override object? Evaluate(in Context context)
        {
            var values = new object?[args.Length];
            for (int i = 0; i < args.Length; i++)
                values[i] = args[i].Evaluate(context);
            object? result = ReportValue.Normalize(function.Invoke(values, new ReportFunctionContext(context.Settings.Culture, context.Time)));
            return result is string text ? ReportFunctions.Limit(text, context.Settings.Limits) : result;
        }

        public override System.Linq.Expressions.Expression? Translate(LinqTranslator translator) => null;
    }

    // ---------------------------------------------------------------- ayrıştırma ve tip denetimi

    private sealed class Parser(string text, ReportExpressionScope scope)
    {
        private int _position;
        private int _depth;

        public HashSet<string> UsedParameters { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool UsesAggregates { get; private set; }

        public bool UsesPageInfo { get; private set; }

        public Node ParseAll()
        {
            Node node = ParseOr();
            SkipWhitespace();
            if (_position < text.Length)
                throw Error($"beklenmeyen '{text[_position]}'");
            RequireSingle(node);
            return node;
        }

        private Node ParseOr()
        {
            Enter();
            Node left = ParseAnd();
            while (MatchWord("or") || Match("||"))
                left = Logical("or", left, ParseAnd());
            _depth--;
            return left;
        }

        private Node ParseAnd()
        {
            Node left = ParseNot();
            while (MatchWord("and") || Match("&&"))
                left = Logical("and", left, ParseNot());
            return left;
        }

        private Node Logical(string op, Node left, Node right)
        {
            RequireType(left, ReportDataType.Boolean, ReportText.Format("'{0}' işlecinin sol tarafı", op));
            RequireType(right, ReportDataType.Boolean, ReportText.Format("'{0}' işlecinin sağ tarafı", op));
            return new Binary(op, left, right) { Type = ReportDataType.Boolean };
        }

        private Node ParseNot()
        {
            if (MatchWord("not") || (Peek('!') && !PeekAt(1, '=') && Match("!")))
            {
                Enter();
                Node operand = ParseNot();
                _depth--;
                RequireType(operand, ReportDataType.Boolean, ReportText.Get("'not' işlecinin değeri"));
                return new Unary('!', operand) { Type = ReportDataType.Boolean };
            }

            return ParseComparison();
        }

        private Node ParseComparison()
        {
            Node left = ParseAdditive();
            SkipWhitespace();

            int save = _position;
            bool negate = MatchWord("not");
            if (MatchWord("in"))
                return ParseIn(left, negate);
            if (!negate && MatchWord("between"))
                return ParseBetween(left);
            _position = save;

            string? op = Match("<=") ? "<=" : Match(">=") ? ">=" : Match("<>") || Match("!=") ? "!=" : Match("==") || Match("=") ? "=" : Match("<") ? "<" : Match(">") ? ">" : null;
            if (op is null)
                return left;

            Node right = ParseAdditive();
            RequireSingle(left);
            RequireSingle(right);
            RequireComparable(left, right, op);
            return new Binary(op, left, right) { Type = ReportDataType.Boolean };
        }

        private Node ParseIn(Node value, bool negate)
        {
            RequireSingle(value);
            Expect('(');
            var items = new List<Node>();
            do
            {
                Node item = ParseAdditive();
                if (item is not Parameter { IsMulti: true })
                    RequireSingle(item);
                RequireComparable(value, item, "in");
                items.Add(item);
            }
            while (Match(","));
            Expect(')');
            return new In(value, items.ToArray(), negate) { Type = ReportDataType.Boolean };
        }

        private Node ParseBetween(Node value)
        {
            Expect('(');
            Node low = ParseAdditive();
            Expect(',');
            Node high = ParseAdditive();
            Expect(')');
            foreach (Node node in new[] { value, low, high })
                RequireSingle(node);
            RequireComparable(value, low, "between");
            RequireComparable(value, high, "between");
            return new Between(value, low, high) { Type = ReportDataType.Boolean };
        }

        private Node ParseAdditive()
        {
            Node left = ParseMultiplicative();
            while (true)
            {
                if (Match("+"))
                    left = Arithmetic("+", left, ParseMultiplicative());
                else if (Match("-"))
                    left = Arithmetic("-", left, ParseMultiplicative());
                else
                    return left;
            }
        }

        private Node ParseMultiplicative()
        {
            Node left = ParseUnary();
            while (true)
            {
                if (Match("*"))
                    left = Arithmetic("*", left, ParseUnary());
                else if (Match("/"))
                    left = Arithmetic("/", left, ParseUnary());
                else if (Match("%"))
                    left = Arithmetic("%", left, ParseUnary());
                else
                    return left;
            }
        }

        private Node Arithmetic(string op, Node left, Node right)
        {
            RequireSingle(left);
            RequireSingle(right);
            if (op == "+" && (left.Type == ReportDataType.String || right.Type == ReportDataType.String))
                return new Binary(op, left, right) { Type = ReportDataType.String };

            foreach (Node operand in new[] { left, right })
            {
                if (operand.Type is ReportDataType.Date)
                    throw Error(ReportText.Format("tarihle '{0}' yapılamaz (AddDays, AddMonths, DateDiffDay kullan)", op));
                if (operand.Type is ReportDataType.Boolean)
                    throw Error(ReportText.Format("evet/hayır değeriyle '{0}' yapılamaz", op));
                if (operand.Type is ReportDataType.String)
                    throw Error(ReportText.Format("metinle '{0}' yapılamaz", op));
            }

            return new Binary(op, left, right) { Type = ReportDataType.Number };
        }

        private Node ParseUnary()
        {
            if (Match("-"))
            {
                Enter();
                Node operand = ParseUnary();
                _depth--;
                RequireType(operand, ReportDataType.Number, ReportText.Get("'-' işlecinin değeri"));
                return new Unary('-', operand) { Type = ReportDataType.Number };
            }

            if (Match("+"))
                return ParseUnary();
            return ParsePrimary();
        }

        private Node ParsePrimary()
        {
            SkipWhitespace();
            if (_position >= text.Length)
                throw Error(ReportText.Get("ifade eksik"));

            char c = text[_position];

            if (c == '(')
            {
                _position++;
                Node inner = ParseOr();
                Expect(')');
                return inner;
            }

            if (c == '[')
            {
                int end = text.IndexOf(']', _position + 1);
                if (end < 0)
                    throw Error(ReportText.Get("']' eksik"));
                string name = text[(_position + 1)..end].Trim();
                _position = end + 1;

                // Üst satır: [^.alan]
                if (name.StartsWith("^.", StringComparison.Ordinal))
                {
                    string parentName = name[2..].Trim();
                    int parentIndex = scope.Parent?.FieldIndex(parentName) ?? -1;
                    if (scope.Parent is null)
                        throw Error(ReportText.Format("'[^.{0}]': üst kapsam yok (yalnızca iç içe koleksiyonda ve detay raporunda)", parentName));
                    if (parentIndex < 0)
                        throw Error(ReportText.Format("'{0}' alanı üst kapsamda yok", parentName));
                    return new ParentField(parentIndex) { Type = scope.Parent.FieldType?.Invoke(parentIndex) };
                }

                int index = scope.FieldIndex(name);
                if (index >= 0 && scope.FieldItems?.Invoke(index) is { } itemScope && Peek() is '[' or '.')
                    return ParseNested(name, index, itemScope);

                // Satır içi biçim: [tarih!dd.MM.yyyy] → alanın biçimlenmiş metni (DevExpress yazımı).
                int bang = name.IndexOf('!', StringComparison.Ordinal);
                if (index < 0 && bang > 0)
                {
                    string fieldName = name[..bang].Trim();
                    string format = name[(bang + 1)..];
                    int formatted = scope.FieldIndex(fieldName);
                    if (formatted < 0)
                        throw Error(ReportText.Format("'{0}' alanı yok", fieldName));
                    return new Formatted(new Field(formatted) { Type = scope.FieldType?.Invoke(formatted) }, format) { Type = ReportDataType.String };
                }

                if (index < 0)
                    throw Error(ReportText.Format("'{0}' alanı yok", name));
                return new Field(index) { Type = scope.FieldType?.Invoke(index) };
            }

            if (c == '?')
            {
                _position++;
                string name = ReadWord();
                if (name.Length == 0)
                    throw Error(ReportText.Get("'?' sonrasında parametre adı bekleniyordu"));
                if (scope.Parameters is null || !scope.Parameters.TryGetValue(name, out ReportParameterBinding? binding))
                    throw Error(ReportText.Format("'{0}' parametresi yok", name));
                UsedParameters.Add(name);
                return new Parameter(name, binding) { Type = binding.Type };
            }

            if (c == '\'')
                return new Literal(ReadString()) { Type = ReportDataType.String };

            if (char.IsAsciiDigit(c) || (c == '.' && _position + 1 < text.Length && char.IsAsciiDigit(text[_position + 1])))
                return new Literal(ReadNumber()) { Type = ReportDataType.Number };

            if (char.IsLetter(c) || c == '_')
            {
                string word = ReadWord();
                string lower = word.ToLowerInvariant();
                switch (lower)
                {
                    case "true":
                        return new Literal(true) { Type = ReportDataType.Boolean };
                    case "false":
                        return new Literal(false) { Type = ReportDataType.Boolean };
                    case "null":
                        return new Literal(null);
                }

                if (scope.AllowPageInfo && lower is "pagenumber" or "totalpages")
                {
                    Expect('(');
                    Expect(')');
                    UsesPageInfo = true;
                    return new PageInfo(lower == "totalpages") { Type = ReportDataType.Number };
                }

                if (scope.AllowPageInfo && lower is "grouppagenumber" or "grouptotalpages")
                {
                    Expect('(');
                    int level = 1;
                    SkipWhitespace();
                    if (_position < text.Length && char.IsAsciiDigit(text[_position]))
                        level = (int)ReadNumber();
                    Expect(')');
                    UsesPageInfo = true;
                    return new GroupPageInfo(lower == "grouptotalpages", level) { Type = ReportDataType.Number };
                }

                if (scope.AllowAggregates && lower == "rownumber")
                {
                    Expect('(');
                    Expect(')');
                    return new RowNumberNode { Type = ReportDataType.Number };
                }

                if (scope.AllowAggregates && TryAggregate(word, lower) is { } aggregate)
                    return aggregate;

                if (scope.AllowAggregates && TryRunning(word, lower) is { } running)
                    return running;

                ReportFunctions.BuiltIn? builtIn = ReportFunctions.All.GetValueOrDefault(lower);
                ReportFunction? custom = builtIn is null ? FindCustom(word) : null;
                if (builtIn is null && custom is null)
                    throw Error(ReportText.Format("'{0}' fonksiyonu yok", word));

                Expect('(');
                Enter();
                var args = new List<Node>();
                SkipWhitespace();
                if (!Match(")"))
                {
                    do
                    {
                        args.Add(ParseOr());
                    }
                    while (Match(","));
                    Expect(')');
                }

                _depth--;
                (int min, int max) = builtIn is not null ? (builtIn.Min, builtIn.Max) : (custom!.MinArguments, custom.MaxArguments);
                if (args.Count < min || (max >= 0 && args.Count > max))
                    throw Error(ReportText.Format("'{0}' {1} argüman alır, {2} verildi", word, FormatArity(min, max), args.Count));

                return builtIn is not null ? TypedCall(word, builtIn, args) : new Custom(custom!, Singles(args)) { Type = custom!.ReturnType };
            }

            throw Error($"beklenmeyen '{c}'");
        }

        private static ReportAggregate? AggregateKind(string lower) => lower switch
        {
            "sum" => ReportAggregate.Sum,
            "avg" => ReportAggregate.Average,
            "count" => ReportAggregate.Count,
            "countdistinct" => ReportAggregate.CountDistinct,
            "min" => ReportAggregate.Min,
            "max" => ReportAggregate.Max,
            _ => null,
        };

        private char? Peek()
        {
            SkipWhitespace();
            return _position < text.Length ? text[_position] : null;
        }

        /// <summary>Başka ortamda (öğe ortamı) alt ifade: aynı metin ve konum, parametreler ve bayraklar birleşir.</summary>
        private Node Sub(ReportExpressionScope inner)
        {
            var parser = new Parser(text, inner) { _position = _position, _depth = _depth };
            Node node = parser.ParseOr();
            _position = parser._position;
            UsedParameters.UnionWith(parser.UsedParameters);
            UsesPageInfo |= parser.UsesPageInfo;
            return node;
        }

        /// <summary>
        /// İç içe koleksiyon toplaması: <c>[alan]</c> sonrası isteğe bağlı <c>[koşul]</c>, sonra <c>.Sum(x)</c>, <c>.Avg(x)</c>,
        /// <c>.Min(x)</c>, <c>.Max(x)</c>, <c>.Count()</c>, <c>.CountDistinct(x)</c>, <c>.Exists()</c>. Koşul ve değer öğe ortamında.
        /// </summary>
        private Node ParseNested(string name, int index, ReportExpressionScope items)
        {
            Enter();
            Node? condition = null;
            if (Match("["))
            {
                condition = Sub(items);
                RequireSingle(condition);
                RequireType(condition, ReportDataType.Boolean, ReportText.Format("'[{0}]' koşulu", name));
                Expect(']');
            }

            Expect('.');
            string word = ReadWord();
            string lower = word.ToLowerInvariant();
            bool exists = lower == "exists";
            ReportAggregate kind = exists ? ReportAggregate.Count : AggregateKind(lower)
                ?? throw Error(ReportText.Format("'{0}' koleksiyon toplaması değil (Sum, Avg, Min, Max, Count, CountDistinct, Exists)", word));
            Expect('(');
            Node? inner = null;
            if (!Match(")"))
            {
                inner = Sub(items);
                RequireSingle(inner);
                Expect(')');
            }

            _depth--;
            if (inner is null && kind != ReportAggregate.Count)
                throw Error(ReportText.Format("'{0}' bir değer ister: {0}([alan])", word));
            if (inner is not null && kind is ReportAggregate.Sum or ReportAggregate.Average)
                RequireType(inner, ReportDataType.Number, ReportText.Format("'{0}' değeri", word));
            if (exists && inner is not null)
                throw Error(ReportText.Get("'Exists' değer almaz: Exists()"));

            var aggregate = new NestedAggregate(index, kind, inner, condition)
            {
                Type = kind is ReportAggregate.Min or ReportAggregate.Max ? inner!.Type : ReportDataType.Number,
            };
            return exists ? new Binary(">", aggregate, new Literal(0m) { Type = ReportDataType.Number }) { Type = ReportDataType.Boolean } : aggregate;
        }

        /// <summary>
        /// Belge toplamaları: Sum, Avg, Count, CountDistinct ve tek argümanlı Min / Max; koşullu biçimleri SumIf(x, koşul),
        /// AvgIf, MinIf, MaxIf, CountDistinctIf ve CountIf(koşul).
        /// </summary>
        private Node? TryAggregate(string word, string lower)
        {
            if (lower.EndsWith("if", StringComparison.Ordinal) && AggregateKind(lower[..^2]) is { } conditional)
                return ConditionalAggregate(word, conditional);
            ReportAggregate? kind = AggregateKind(lower);
            if (kind is null)
                return null;

            int save = _position;
            Expect('(');
            Enter();
            Node? inner = null;
            SkipWhitespace();
            if (!Match(")"))
            {
                inner = ParseOr();
                if (Match(","))
                {
                    // Min(a, b) / Max(a, b): iki argümanlı yerleşik fonksiyon.
                    _depth--;
                    _position = save;
                    return null;
                }

                Expect(')');
            }

            _depth--;
            if (inner is null && kind != ReportAggregate.Count)
                throw Error(ReportText.Format("'{0}' bir değer ister: {0}([alan])", word));
            if (inner is not null)
            {
                RequireSingle(inner);
                if (kind is ReportAggregate.Sum or ReportAggregate.Average)
                    RequireType(inner, ReportDataType.Number, ReportText.Format("'{0}' değeri", word));
            }

            UsesAggregates = true;
            ReportDataType? type = kind is ReportAggregate.Min or ReportAggregate.Max ? inner!.Type : ReportDataType.Number;
            return new Aggregate(kind.Value, inner) { Type = type };
        }

        private Node ConditionalAggregate(string word, ReportAggregate kind)
        {
            Expect('(');
            Enter();
            Node? inner = null;
            if (kind != ReportAggregate.Count)
            {
                inner = ParseOr();
                RequireSingle(inner);
                if (kind is ReportAggregate.Sum or ReportAggregate.Average)
                    RequireType(inner, ReportDataType.Number, ReportText.Format("'{0}' değeri", word));
                if (!Match(","))
                    throw Error(ReportText.Format("'{0}' değer ve koşul ister: {0}([alan], koşul)", word));
            }

            Node condition = ParseOr();
            RequireSingle(condition);
            RequireType(condition, ReportDataType.Boolean, ReportText.Format("'{0}' koşulu", word));
            Expect(')');
            _depth--;
            UsesAggregates = true;
            return new Aggregate(kind, inner, condition) { Type = kind is ReportAggregate.Min or ReportAggregate.Max ? inner!.Type : ReportDataType.Number };
        }

        /// <summary>Yürüyen toplamlar ve yüzde: RunningSum / RunningAvg / RunningMin / RunningMax(x[, kapsam]), RunningCount([kapsam]), PercentOfTotal(x[, kapsam]).</summary>
        private Node? TryRunning(string word, string lower)
        {
            ReportAggregate? kind = lower switch
            {
                "runningsum" => ReportAggregate.Sum,
                "runningavg" => ReportAggregate.Average,
                "runningcount" => ReportAggregate.Count,
                "runningmin" => ReportAggregate.Min,
                "runningmax" => ReportAggregate.Max,
                _ => null,
            };
            bool percent = lower == "percentoftotal";
            if (kind is null && !percent)
                return null;

            Expect('(');
            Enter();
            Node? inner = null;
            bool report = false;
            if (!Match(")"))
            {
                if (kind == ReportAggregate.Count)
                {
                    report = ReadScope();
                }
                else
                {
                    inner = ParseOr();
                    if (Match(","))
                        report = ReadScope();
                }

                Expect(')');
            }

            _depth--;
            if (inner is null && kind != ReportAggregate.Count)
                throw Error(ReportText.Format("'{0}' bir değer ister: {0}([alan])", word));
            if (inner is not null)
            {
                RequireSingle(inner);
                if (percent || kind is ReportAggregate.Sum or ReportAggregate.Average)
                    RequireType(inner, ReportDataType.Number, ReportText.Format("'{0}' değeri", word));
            }

            UsesAggregates = true;
            if (percent)
                return new PercentOfTotal(inner!, report) { Type = ReportDataType.Number };
            ReportDataType? type = kind is ReportAggregate.Min or ReportAggregate.Max ? inner!.Type : ReportDataType.Number;
            return new Running(kind!.Value, inner, report) { Type = type };

            bool ReadScope()
            {
                if (!Peek('\''))
                    throw Error(ReportText.Get("kapsam bekleniyordu: 'Group' ya da 'Report'"));
                string name = ReadString();
                return name.ToLowerInvariant() switch
                {
                    "report" => true,
                    "group" => false,
                    _ => throw Error(ReportText.Format("kapsam 'Group' ya da 'Report' olmalı, '{0}' verildi", name)),
                };
            }
        }

        private ReportFunction? FindCustom(string name)
        {
            if (scope.Functions is null)
                return null;
            if (scope.Functions.TryGetValue(name, out ReportFunction? found))
                return found;
            return scope.Functions.Values.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        private Node[] Singles(List<Node> args)
        {
            foreach (Node arg in args)
                RequireSingle(arg);
            return args.ToArray();
        }

        private Node TypedCall(string word, ReportFunctions.BuiltIn function, List<Node> args)
        {
            string name = function.Name;

            // Çok değerli parametre yalnızca IsNull(?p) içinde.
            bool multiAllowed = name == "isnull" && args.Count == 1;
            if (!multiAllowed)
            {
                foreach (Node arg in args)
                    RequireSingle(arg);
            }

            ReportDataType? returns = function.Returns;
            switch (name)
            {
                case "iif":
                    for (int i = 0; i + 1 < args.Count; i += 2)
                        RequireType(args[i], ReportDataType.Boolean, ReportText.Format("Iif'in {0}. argümanı (koşul)", i + 1));
                    returns = Common(args.Where((_, i) => i % 2 == 1 || (i == args.Count - 1 && args.Count % 2 == 1)).Select(a => a.Type));
                    break;
                case "isnull":
                    returns = args.Count == 1 ? ReportDataType.Boolean : Common(args.Select(a => a.Type));
                    break;
                case "coalesce":
                    returns = Common(args.Select(a => a.Type));
                    break;
                default:
                    for (int i = 0; i < args.Count; i++)
                    {
                        ReportDataType? expected = function.Args.Length == 0 ? null : function.Args[Math.Min(i, function.Args.Length - 1)];
                        if (expected is { } type)
                            RequireType(args[i], type, ReportText.Format("'{0}' fonksiyonunun {1}. argümanı", word, i + 1));
                    }

                    break;
            }

            return new Call(name, args.ToArray()) { Type = returns };
        }

        /// <summary>Bilinen tipler aynıysa o tip; farklıysa ya da hepsi bilinmiyorsa bilinmiyor.</summary>
        private static ReportDataType? Common(IEnumerable<ReportDataType?> types)
        {
            ReportDataType? result = null;
            foreach (ReportDataType? type in types)
            {
                if (type is null)
                    continue;
                if (result is null)
                    result = type;
                else if (result != type)
                    return null;
            }

            return result;
        }

        /// <summary>Tipi biliniyorsa beklenenle aynı olmalı (tarih yerine tarih biçiminde metin kabul edilir).</summary>
        private void RequireType(Node node, ReportDataType expected, string what)
        {
            if (node.Type is not { } actual || actual == expected)
                return;
            if (expected == ReportDataType.Date && actual == ReportDataType.String && node is Literal)
                return; // '2024-01-01'
            throw Error(ReportText.Format("{0} {1} olmalı ({2} verildi)", what, TypeName(expected), TypeName(actual)));
        }

        private void RequireComparable(Node left, Node right, string op)
        {
            if (left.Type is not { } a || right.Type is not { } b || a == b)
                return;
            bool dateAndText = (a, b) is (ReportDataType.Date, ReportDataType.String) or (ReportDataType.String, ReportDataType.Date);
            if (!dateAndText)
                throw Error(ReportText.Format("'{0}': {1} ile {2} karşılaştırılamaz", op, TypeName(a), TypeName(b)));
        }

        private void RequireSingle(Node node)
        {
            if (node is Parameter { IsMulti: true } parameter)
                throw Error(ReportText.Format("'?{0}' çok değerli; yalnızca 'in (?{0})' ya da 'IsNull(?{0})' içinde kullanılabilir", parameter.Name));
        }

        private static string TypeName(ReportDataType type) => type switch
        {
            ReportDataType.Number => ReportText.Get("sayı"),
            ReportDataType.Date => ReportText.Get("tarih"),
            ReportDataType.Boolean => ReportText.Get("evet/hayır"),
            _ => ReportText.Get("metin"),
        };

        private void Enter()
        {
            if (++_depth > scope.Limits.MaxDepth)
                throw Error(ReportText.Format("ifade çok derin (sınır {0})", scope.Limits.MaxDepth));
        }

        private static string FormatArity(int min, int max) =>
            max < 0 ? ReportText.Format("en az {0}", min) : min == max ? $"{min}" : $"{min}-{max}";

        private string ReadString()
        {
            var builder = new StringBuilder();
            _position++; // '
            while (_position < text.Length)
            {
                char c = text[_position++];
                if (c == '\'')
                {
                    if (_position < text.Length && text[_position] == '\'')
                    {
                        builder.Append('\'');
                        _position++;
                        continue;
                    }

                    return builder.ToString();
                }

                builder.Append(c);
            }

            throw Error(ReportText.Get("metin kapanmamış (')"));
        }

        private decimal ReadNumber()
        {
            int start = _position;
            while (_position < text.Length && (char.IsAsciiDigit(text[_position]) || text[_position] == '.'))
                _position++;
            string number = text[start.._position];
            return decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal value)
                ? value
                : throw Error(ReportText.Format("geçersiz sayı '{0}'", number));
        }

        private string ReadWord()
        {
            int start = _position;
            while (_position < text.Length && (char.IsLetterOrDigit(text[_position]) || text[_position] == '_'))
                _position++;
            return text[start.._position];
        }

        private bool MatchWord(string word)
        {
            SkipWhitespace();
            if (_position + word.Length > text.Length
                || !text.AsSpan(_position, word.Length).Equals(word, StringComparison.OrdinalIgnoreCase))
                return false;
            int after = _position + word.Length;
            if (after < text.Length && (char.IsLetterOrDigit(text[after]) || text[after] == '_'))
                return false; // "order" "or" değildir
            _position = after;
            return true;
        }

        private bool Match(string token)
        {
            SkipWhitespace();
            if (!text.AsSpan(_position).StartsWith(token, StringComparison.Ordinal))
                return false;
            _position += token.Length;
            return true;
        }

        private bool Peek(char c)
        {
            SkipWhitespace();
            return _position < text.Length && text[_position] == c;
        }

        private bool PeekAt(int offset, char c) => _position + offset < text.Length && text[_position + offset] == c;

        private void Expect(char c)
        {
            if (!Match(c.ToString()))
                throw Error(ReportText.Format("'{0}' bekleniyordu", c));
        }

        private void SkipWhitespace()
        {
            while (_position < text.Length && char.IsWhiteSpace(text[_position]))
                _position++;
        }

        private ReportDefinitionException Error(string message) =>
            new(ReportText.Format("İfade hatalı ({0}, konum {1}): {2}", message, _position + 1, text));
    }
}

/// <summary>Rapor tanımı geçersiz (bilinmeyen alan, hatalı ifade, desteklenmeyen birleşim ...).</summary>
public sealed class ReportDefinitionException : Exception
{
    public ReportDefinitionException() { }

    public ReportDefinitionException(string message)
        : base(message) { }

    public ReportDefinitionException(string message, Exception innerException)
        : base(message, innerException) { }

    /// <summary>Tanım denetiminde bulunan tüm hatalar (<see cref="ReportDefinition.EnsureValid"/>); diğer durumlarda boş.</summary>
    public IReadOnlyList<string> Errors { get; init; } = [];
}
