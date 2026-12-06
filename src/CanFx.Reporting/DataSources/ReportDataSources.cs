// DataSources/ReportDataSources.cs: Veri kaynakları: IReportDataSource, IReportRowSource ve IQueryable kaynağı (veritabanı planı).
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting;

/// <summary>Raporların çalıştığı veri kaynağı (siparişler, satış satırları ...).</summary>
public interface IReportDataSource
{
    /// <summary>Tanımlarda kullanılan ad (<c>ReportDefinition.DataSource</c>).</summary>
    string Name { get; }

    string Caption { get; }

    /// <summary>Kullanılabilir alanlar (tasarımcı listeler).</summary>
    IReadOnlyList<ReportField> Fields { get; }

    /// <summary>
    /// Gerekli yetki (operation claim); boşsa giriş yapmış herkes. Uç nokta katmanı denetler; <see cref="IReportService"/>
    /// doğrudan kullanılıyorsa <see cref="IReportAccessPolicy"/> kaydedilerek servis katmanında da denetlenir.
    /// </summary>
    string? Permission { get; }

    Task<ReportResult> RunAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default);

    /// <summary>Adıyla kullanılan ölçüler (anlam katmanı, <see cref="ReportMetric"/>).</summary>
    IReadOnlyList<ReportMetric> Metrics => [];
}

/// <summary>
/// Satırları okunabilen veri kaynağı (belge raporlarının detay satırları). Çevrilebilen filtreler veritabanında
/// uygulanır; hesaplanmış alanlar ve kalan filtreler bellekte.
/// </summary>
public interface IReportRowSource
{
    /// <summary>Tanımın (parametreleri bağlanmış) filtrelerine uyan satırlar; alanlar kaynağın alanları + hesaplanmış alanlar.</summary>
    Task<ReportDataSet> ReadRowsAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default);
}

/// <summary>Veri kaynağı ayarları.</summary>
public sealed class ReportSourceOptions
{
    private readonly Dictionary<string, (string? Caption, string? Format)> _fields = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _hidden = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ReportMetric> _metrics = [];

    public string? Caption { get; set; }

    public string? Permission { get; set; }

    /// <summary>
    /// Mümkünse veritabanında grupla (GROUP BY; yalnızca özetler çekilir). Çevrilemeyen tanımlar (ortanca, farklı sayısı,
    /// ISO hafta ...) kendiliğinden bellekte hesaplanır. Varsayılan açık.
    /// </summary>
    public bool DatabaseMode { get; set; } = true;

    /// <summary>
    /// Bellek modunda okunacak en fazla satır (aşılırsa rapor reddedilir: filtreyi daralt). Satırlar bellekte tutulur:
    /// 1 milyon satır × alan sayısı kadar nesne demektir, büyük kaynaklarda düşür.
    /// </summary>
    public int MaxRows { get; set; } = 1_000_000;

    /// <summary>Alanın başlığı ve biçimi.</summary>
    public ReportSourceOptions Field(string name, string? caption, string? format = null)
    {
        _fields[name] = (caption, format);
        return this;
    }

    /// <summary>
    /// Metrik ekler (anlam katmanı): raporlarda adıyla kullanılan ölçü. Örn.
    /// <c>.Metric("revenue", "[unitPrice] * [quantity]", ReportAggregate.Sum, "Ciro", "C2")</c>.
    /// </summary>
    public ReportSourceOptions Metric(string name, string expression, ReportAggregate aggregate = ReportAggregate.Sum, string? caption = null, string? format = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(expression);
        if (_metrics.Any(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException(ReportText.Format("'{0}' metriği zaten var.", name), nameof(name));
        _metrics.Add(new ReportMetric(name, expression, aggregate) { Caption = caption, Format = format });
        return this;
    }

    /// <summary>Metrik ekler (başlık, açıklama ve tip dahil).</summary>
    public ReportSourceOptions Metric(ReportMetric metric)
    {
        ArgumentNullException.ThrowIfNull(metric);
        if (_metrics.Any(m => string.Equals(m.Name, metric.Name, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException(ReportText.Format("'{0}' metriği zaten var.", metric.Name), nameof(metric));
        _metrics.Add(metric);
        return this;
    }

    internal IReadOnlyList<ReportMetric> Metrics => _metrics;

    /// <summary>Alanı raporlarda kullanılamaz yapar (ör. Id, TenantId, şifre hash'i).</summary>
    public ReportSourceOptions Hide(params string[] names)
    {
        foreach (string name in names)
            _hidden.Add(name);
        return this;
    }

    internal bool IsHidden(string name) => _hidden.Contains(name);

    internal ReportField Describe(ReportField field) =>
        _fields.TryGetValue(field.Name, out (string? Caption, string? Format) info) ? field with { Caption = info.Caption ?? field.Caption, Format = info.Format ?? field.Format } : field;
}

/// <summary>
/// <see cref="IQueryable{T}"/> (EF Core sorgusu) üzerinde rapor. Önce veritabanında gruplamayı dener: filtreler WHERE,
/// gruplar GROUP BY, özetler SUM/COUNT/MIN/MAX olur ve yalnızca grup başına bir satır gelir. Olmazsa satırlar (filtreler
/// yine veritabanında uygulanarak) okunup bellekte hesaplanır. Sonuç iki yolda da aynıdır.
/// </summary>
public sealed class QueryableReportSource<T> : IReportDataSource, IReportRowSource
    where T : class
{
    private static readonly PropertyInfo[] Properties = typeof(T)
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
        .ToArray();

    private readonly Func<IServiceProvider, IQueryable<T>> _query;
    private readonly ReportSourceOptions _options;
    private readonly PropertyInfo[] _visible;

    /// <summary>İç içe koleksiyonlar (detay raporunun <c>DataMember</c>'ı) varsa satırların veritabanı izdüşümü; yoksa boş.</summary>
    private readonly NestedShape? _nested;

    public QueryableReportSource(string name, Func<IServiceProvider, IQueryable<T>> query, ReportSourceOptions? options = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(query);
        Name = name;
        _query = query;
        _options = options ?? new ReportSourceOptions();
        // Önce satır tipindeki işaretler ([ReportField]), sonra koddaki ayarlar (Field, Hide) geçerli.
        _visible = Properties
            .Where(p => p.GetCustomAttribute<ReportFieldAttribute>()?.Hidden != true)
            .Where(p => !_options.IsHidden(p.Name) && !_options.IsHidden(ReportDataSet.CamelCase(p.Name)))
            .ToArray();
        _nested = NestedShape.Build(_visible, typeof(T), 0);
        Fields = _visible
            .Select((p, i) =>
            {
                ReportField field = _options.Describe(ReportDataSet.Describe(p));
                return _nested?.Children[i] is { } child ? field with { Items = child.Fields } : field;
            })
            .ToArray();
        Caption = _options.Caption ?? typeof(T).GetCustomAttribute<ReportSourceAttribute>()?.Caption ?? name;
        if (_options.Metrics.FirstOrDefault(m => Fields.Any(f => string.Equals(f.Name, m.Name, StringComparison.OrdinalIgnoreCase))) is { } clash)
            throw new ArgumentException(ReportText.Format("'{0}' metriğinin adı kaynağın bir alanıyla aynı.", clash.Name), nameof(options));
    }

    public IReadOnlyList<ReportMetric> Metrics => _options.Metrics;

    public string Name { get; }

    public string Caption { get; }

    public IReadOnlyList<ReportField> Fields { get; }

    public string? Permission => _options.Permission;

    /// <summary>Sorgu + satır düzeyi güvenlik süzgeçleri (<c>AddRowFilter</c>).</summary>
    private IQueryable<T> Secured(IServiceProvider services)
    {
        IQueryable<T> query = _query(services);
        foreach (ReportRowFilter<T> filter in services.GetServices<ReportRowFilter<T>>())
        {
            if (filter.Source is { } source && !string.Equals(source, Name, StringComparison.OrdinalIgnoreCase))
                continue;
            if (filter.Predicate(services) is { } predicate)
                query = query.Where(predicate);
        }

        return query;
    }

    public async Task<ReportResult> RunAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(engine);

        IQueryable<T> query = Secured(services);
        var schema = new ReportDataSet(Fields, []);
        ReportModeReason? reason;

        if (!_options.DatabaseMode)
        {
            reason = ReportModeReason.DatabaseModeOff;
        }
        else
        {
            try
            {
                if (DatabasePlan.TryCreate(definition, _visible, Fields, engine.Options, out reason) is { } plan)
                {
                    (List<AggregatedGroup> groups, long rows) = await plan.ExecuteAsync(query, cancellationToken).ConfigureAwait(false);
                    return engine.RunAggregated(definition, schema, groups, rows);
                }
            }
            catch (Exception ex) when (IsTranslationFailure(ex))
            {
                // Sağlayıcı çeviremedi (ör. SQLite'ta decimal toplamı): bellekte hesapla.
                reason = new ReportModeReason(ReportModeReason.Translation, ReportText.Format("Veritabanı sağlayıcısı sorguyu çeviremedi: {0}", ex.Message));
            }
        }

        IQueryable<T> filtered = query;
        try
        {
            filtered = DatabasePlan.ApplyFilters(query, definition, _visible, Fields, engine.Options);
        }
        catch (Exception ex) when (IsTranslationFailure(ex))
        {
            // filtreler bellekte uygulanır
        }
        List<object?[]> rows2 = await ReadFilteredAsync(query, filtered, cancellationToken).ConfigureAwait(false);
        return engine.Run(definition, new ReportDataSet(Fields, rows2)) with { ModeReason = reason };
    }

    public async Task<ReportDataSet> ReadRowsAsync(ReportDefinition definition, ReportEngine engine, IServiceProvider services, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(engine);

        IQueryable<T> source = Secured(services);
        IQueryable<T> query = source;
        try
        {
            query = DatabasePlan.ApplyFilters(query, definition, _visible, Fields, engine.Options);
        }
        catch (Exception ex) when (IsTranslationFailure(ex))
        {
            // filtreler bellekte uygulanır
        }

        List<object?[]> rows = await ReadFilteredAsync(source, query, cancellationToken).ConfigureAwait(false);

        // Filtreler bellekte yeniden uygulanır (veritabanında uygulananlar için zararsız), hesaplanmış alanlar eklenir.
        return engine.Filter(definition, new ReportDataSet(Fields, rows));
    }

    /// <summary>
    /// Süzgeçli sorguyu okur. Sağlayıcı sorguyu çalıştıramazsa sırayla: (1) türü belirsiz tarih sabitleri UTC sayılarak
    /// yeniden denenir (ör. Npgsql: <c>timestamp with time zone</c> sütunu yalnızca UTC tarihle karşılaştırılır; yalnızca
    /// tarih girilen parametre türü belirsiz gelir), (2) satırlar süzgeçsiz okunur ve süzme bellekte yapılır. İki yolda da
    /// sonuç aynıdır: bellekteki karşılaştırma tarihin türüne bakmaz.
    /// </summary>
    private async Task<List<object?[]>> ReadFilteredAsync(IQueryable<T> source, IQueryable<T> filtered, CancellationToken cancellationToken)
    {
        if (ReferenceEquals(source, filtered))
            return await ReadAsync(source, cancellationToken).ConfigureAwait(false);

        try
        {
            return await ReadAsync(filtered, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (IsProviderFailure(ex))
        {
            var utc = new UtcDateConstants();
            Expression rewritten = utc.Visit(filtered.Expression);
            if (utc.Changed)
            {
                try
                {
                    return await ReadAsync(filtered.Provider.CreateQuery<T>(rewritten), cancellationToken).ConfigureAwait(false);
                }
                catch (Exception retry) when (IsProviderFailure(retry))
                {
                    // sorun tarih türü değil: bellekte süz
                }
            }

            return await ReadAsync(source, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>Sağlayıcının sorguyu çalıştıramaması: iptal ve raporun kendi sınırları (ör. satır sınırı) bunlardan değildir.</summary>
    private static bool IsProviderFailure(Exception ex) => ex is not (OperationCanceledException or ReportDefinitionException);

    /// <summary>Türü belirsiz (<see cref="DateTimeKind.Unspecified"/>) tarih sabitlerini UTC yapar.</summary>
    /// <summary>Sorgu parametresi olarak gönderilecek tarih (yakalanmış değişken taklidi).</summary>
    private sealed class DateBox(DateTime value)
    {
        public DateTime Value { get; } = value;
    }

    private sealed class UtcDateConstants : ExpressionVisitor
    {
        public bool Changed { get; private set; }

        protected override Expression VisitConstant(ConstantExpression node)
        {
            if (node.Value is DateTime { Kind: DateTimeKind.Unspecified } date)
            {
                Changed = true;
                // Sabit yerine, elle yazılmış LINQ'teki yakalanmış değişken gibi bir üye erişimi konur: EF Core bunu sorgu
                // parametresine çevirir. Böylece (1) değer SQL'e sabit olarak gömülmez, (2) ağaç ilk denemeninkinden farklı olur:
                // EF derlenmiş sorguyu ağaca göre önbelleğe alır ve tarihleri türüne bakmadan eşit saydığından, yalnızca türü
                // değişen bir sabit ilk (başarısız) sorguyu yeniden bulurdu.
                Expression value = Expression.Property(Expression.Constant(new DateBox(DateTime.SpecifyKind(date, DateTimeKind.Utc))), nameof(DateBox.Value));
                return node.Type == typeof(DateTime) ? value : Expression.Convert(value, node.Type);
            }

            return base.VisitConstant(node);
        }
    }

    /// <summary>
    /// Satırları okur. İç içe koleksiyon varsa tek sorguda izdüşüm (<c>Select(x =&gt; new object[] { x.A, x.Lines.Select(l =&gt; ...).ToList() })</c>):
    /// EF Core alt koleksiyonları birleştirmeyle getirir (<c>Include</c> gerekmez); satırda <see cref="ReportDataSet"/> olur.
    /// </summary>
    private async Task<List<object?[]>> ReadAsync(IQueryable<T> query, CancellationToken cancellationToken)
    {
        var rows = new List<object?[]>();
        var dictionary = new ColumnDictionary(_visible.Length);
        void Add(object?[] row)
        {
            if (rows.Count >= _options.MaxRows)
                throw new ReportDefinitionException(ReportText.Format("Rapor {0:N0} satırdan fazlasını okuyor: filtreyi daralt.", _options.MaxRows));
            rows.Add(dictionary.Encode(row));
        }

        if (_nested is { } shape)
        {
            await foreach (object?[] projected in Enumerate(query.Select(shape.Projection<T>(guardNulls: query is EnumerableQuery)), cancellationToken).ConfigureAwait(false))
                Add(shape.Materialize(projected));
            return rows;
        }

        Func<T, object?[]> read = Reader();
        await foreach (T item in Enumerate(query, cancellationToken).ConfigureAwait(false))
            Add(read(item));
        return rows;
    }

    private static bool IsTranslationFailure(Exception ex) =>
        ex is InvalidOperationException or NotSupportedException or ArgumentException && ex is not ReportDefinitionException;

    private Func<T, object?[]> Reader()
    {
        ParameterExpression item = Expression.Parameter(typeof(T), "item");
        NewArrayExpression values = Expression.NewArrayInit(
            typeof(object),
            _visible.Select(p => Expression.Convert(Expression.Property(item, p), typeof(object))));
        return Expression.Lambda<Func<T, object?[]>>(values, item).Compile();
    }

    internal static async IAsyncEnumerable<TItem> Enumerate<TItem>(IQueryable<TItem> query, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (query is IAsyncEnumerable<TItem> asyncQuery)
        {
            await foreach (TItem item in asyncQuery.WithCancellation(cancellationToken).ConfigureAwait(false))
                yield return item;
        }
        else
        {
            foreach (TItem item in query)
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return item;
            }
        }
    }

    // ================================================================ iç içe koleksiyonlar

    /// <summary>
    /// Satır tipinin izdüşüm şekli: özellikler ve iç içe koleksiyonların öğe şekilleri (en çok 3 düzey). Koleksiyonu olmayan
    /// tipte <see cref="Build"/> boş döner (varlık doğrudan okunur).
    /// </summary>
    private sealed class NestedShape
    {
        private NestedShape(Type type, PropertyInfo[] properties, NestedShape?[] children)
        {
            Type = type;
            Properties = properties;
            Children = children;
            Fields = properties.Select((p, i) => children[i] is { } child ? ReportDataSet.Describe(p) with { Items = child.Fields } : ReportDataSet.Describe(p)).ToArray();
        }

        public Type Type { get; }

        public PropertyInfo[] Properties { get; }

        public NestedShape?[] Children { get; }

        public ReportField[] Fields { get; }

        /// <summary>Kökte koleksiyon yoksa boş; iç düzeylerde her zaman şekil.</summary>
        public static NestedShape? Build(PropertyInfo[] properties, Type type, int depth)
        {
            NestedShape?[] children = properties.Select(p => depth < 3 && ElementType(p.PropertyType, type) is { } element ? Of(element, depth + 1) : null).ToArray();
            return depth == 0 && children.All(c => c is null) ? null : new NestedShape(type, properties, children);
        }

        private static NestedShape Of(Type type, int depth) => Build(
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.CanRead && p.GetIndexParameters().Length == 0 && p.GetCustomAttribute<ReportFieldAttribute>()?.Hidden != true)
                .ToArray(),
            type,
            depth)!;

        /// <summary>Nesne koleksiyonunun öğe tipi (metin, bayt dizisi ve aynı tip değil); değilse boş.</summary>
        private static Type? ElementType(Type type, Type owner)
        {
            if (type == typeof(string) || type == typeof(byte[]))
                return null;
            Type? element = type.IsArray
                ? type.GetElementType()
                : type.GetInterfaces().Append(type).FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))?.GetGenericArguments()[0];
            return element is { IsClass: true } && element != typeof(string) && element != owner ? element : null;
        }

        /// <param name="guardNulls">Bellekteki sorguda boş koleksiyon denetimi (EF Core'da koleksiyon null olmaz; denetim çevrilmez).</param>
        public Expression<Func<TRow, object?[]>> Projection<TRow>(bool guardNulls)
        {
            ParameterExpression row = Expression.Parameter(typeof(TRow), "row");
            return Expression.Lambda<Func<TRow, object?[]>>(Body(row, guardNulls), row);
        }

        /// <summary><c>new object[] { (object)x.A, x.Lines == null ? null : x.Lines.Select(l =&gt; new object[] {...}).ToList() }</c></summary>
        private NewArrayExpression Body(Expression instance, bool guardNulls) => Expression.NewArrayInit(
            typeof(object),
            Properties.Select((p, i) =>
            {
                Expression value = Expression.Property(instance, p);
                if (Children[i] is not { } child)
                    return Expression.Convert(value, typeof(object));
                ParameterExpression item = Expression.Parameter(child.Type, "item");
                Expression select = Expression.Call(typeof(Enumerable), nameof(Enumerable.Select), [child.Type, typeof(object[])],
                    Expression.Convert(value, typeof(IEnumerable<>).MakeGenericType(child.Type)), Expression.Lambda(child.Body(item, guardNulls), item));
                Expression list = Expression.Convert(Expression.Call(typeof(Enumerable), nameof(Enumerable.ToList), [typeof(object[])], select), typeof(object));
                return guardNulls ? Expression.Condition(Expression.Equal(value, Expression.Constant(null, p.PropertyType)), Expression.Constant(null), list) : list;
            }));

        /// <summary>İzdüşüm satırı: koleksiyon değerleri <see cref="ReportDataSet"/> (boşsa satırsız).</summary>
        public object?[] Materialize(object?[] row)
        {
            for (int i = 0; i < Children.Length && i < row.Length; i++)
            {
                if (Children[i] is not { } child)
                    continue;
                object?[][] items = row[i] is IEnumerable<object?[]> list ? list.Select(child.Materialize).ToArray() : [];
                row[i] = new ReportDataSet(child.Fields, items);
            }

            return row;
        }
    }

    // ================================================================ veritabanı planı

    /// <summary>Tanımı tek bir GROUP BY sorgusuna çevirir.</summary>
    private sealed class DatabasePlan
    {
        private readonly Expression<Func<T, bool>>? _where;
        private readonly LambdaExpression _keySelector;
        private readonly LambdaExpression _resultSelector;
        private readonly Type _keyType;
        private readonly Type _resultType;
        private readonly int _dimensionCount;
        private readonly int _rowDims;
        private readonly bool[] _intKeys;
        private readonly int _rowsSlot;
        private readonly MeasureSlots[] _measures;

        private DatabasePlan(
            Expression<Func<T, bool>>? where,
            LambdaExpression keySelector,
            LambdaExpression resultSelector,
            int keyCount,
            int dimensionCount,
            int rowDims,
            bool[] intKeys,
            int rowsSlot,
            MeasureSlots[] measures)
        {
            _where = where;
            _keySelector = keySelector;
            _resultSelector = resultSelector;
            _keyType = keySelector.ReturnType;
            _resultType = resultSelector.ReturnType;
            _dimensionCount = dimensionCount;
            _rowDims = rowDims;
            _intKeys = intKeys;
            _rowsSlot = rowsSlot;
            _measures = measures;
        }

        // Distinct: farklı sayısında değerin anahtar yeri (-1: yok).
        private sealed record MeasureSlots(int Count, int Sum, int SumOfSquares, int Min, int Max, int Distinct = -1);

        /// <summary>Alan ve hesaplanmış alan ifadeleri (çevrilemeyen hesaplanmış alan: null).</summary>
        private static (ParameterExpression Item, List<Expression?> Fields, List<ReportField> Schema)? Compile(
            ReportDefinition definition,
            PropertyInfo[] properties,
            IReadOnlyList<ReportField> fields,
            ReportEngineOptions options)
        {
            ParameterExpression item = Expression.Parameter(typeof(T), "x");
            var expressions = properties.Select(p => (Expression?)Expression.Property(item, p)).ToList();
            var schema = fields.ToList();
            var types = schema.Select(f => (ReportDataType?)f.Type).ToList();
            var translator = new LinqTranslator(i => i < expressions.Count ? expressions[i] : null);

            foreach (ReportCalculatedField calculated in definition.CalculatedFields)
            {
                ReportExpression expression;
                try
                {
                    expression = ReportExpression.Parse(calculated.Expression, options.Scope(definition, schema, types));
                }
                catch (ReportDefinitionException)
                {
                    return null; // hatayı bellek modu bildirecek
                }

                expressions.Add(expression.Translate(translator));
                schema.Add(new ReportField(calculated.Name, expression.ResultType ?? ReportDataType.Number) { IsCalculated = true });
                types.Add(expression.ResultType);
            }

            return (item, expressions, schema);
        }

        private static Expression? FieldOf(string name, List<Expression?> expressions, List<ReportField> schema)
        {
            int index = schema.FindIndex(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase));
            return index < 0 ? null : expressions[index];
        }

        private static Expression? Where(ReportDefinition definition, List<Expression?> expressions, List<ReportField> schema, ReportEngineOptions options, bool requireAll)
        {
            var translator = new LinqTranslator(i => i < expressions.Count ? expressions[i] : null);
            Expression? where = null;

            foreach (ReportFilter filter in definition.Filters)
            {
                Expression? condition = FieldOf(filter.Field, expressions, schema) is { } field
                    ? translator.Filter(field, filter.Operator, filter.Values ?? [])
                    : null;
                if (condition is null)
                {
                    if (requireAll)
                        return Fail;
                    continue;
                }

                where = where is null ? condition : Expression.AndAlso(where, condition);
            }

            if (!string.IsNullOrWhiteSpace(definition.FilterExpression))
            {
                Expression? condition = null;
                try
                {
                    ReportExpression expression = ReportExpression.Parse(definition.FilterExpression, options.Scope(definition, schema));
                    condition = expression.Translate(translator) is { } e && e.Type == typeof(bool) ? e : null;
                }
                catch (ReportDefinitionException)
                {
                    condition = null;
                }

                if (condition is null)
                {
                    if (requireAll)
                        return Fail;
                }
                else
                {
                    where = where is null ? condition : Expression.AndAlso(where, condition);
                }
            }

            return where;
        }

        private static readonly Expression Fail = Expression.Constant("fail");

        private static DatabasePlan? Fallback(out ReportModeReason? reason, string code, string message)
        {
            reason = new ReportModeReason(code, message);
            return null;
        }

        /// <summary>Bellek modu için: çevrilebilen filtreler yine veritabanında uygulanır (okunan satır azalır).</summary>
        public static IQueryable<T> ApplyFilters(IQueryable<T> query, ReportDefinition definition, PropertyInfo[] properties, IReadOnlyList<ReportField> fields, ReportEngineOptions options)
        {
            var compiled = Compile(definition, properties, fields, options);
            if (compiled is null)
                return query;
            (ParameterExpression item, List<Expression?> expressions, List<ReportField> schema) = compiled.Value;
            Expression? where = Where(definition, expressions, schema, options, requireAll: false);
            return where is null ? query : query.Where(Expression.Lambda<Func<T, bool>>(where, item));
        }

        public static DatabasePlan? TryCreate(ReportDefinition definition, PropertyInfo[] properties, IReadOnlyList<ReportField> fields, ReportEngineOptions options, out ReportModeReason? reason)
        {
            reason = null;
            var compiled = Compile(definition, properties, fields, options);
            if (compiled is null)
                return Fallback(out reason, ReportModeReason.Expression, ReportText.Get("Hesaplanmış alan ifadesi ayrıştırılamadı."));
            (ParameterExpression item, List<Expression?> expressions, List<ReportField> schema) = compiled.Value;

            ReportMeasure[] measures = definition.Measures.Count > 0 ? [.. definition.Measures] : [new ReportMeasure(null, ReportAggregate.Count)];
            if (measures.FirstOrDefault(m => !ReportEngine.IsDecomposable(m.Aggregate) && !ReportEngine.IsDistinctCount(m.Aggregate)) is { } holistic)
                return Fallback(out reason, ReportModeReason.Aggregate, ReportText.Format("{0} veritabanında özetlenemez (yalnızca Sum, Count, Average, Min, Max, StdDev, Var).", holistic.Aggregate));

            Expression? where = Where(definition, expressions, schema, options, requireAll: true);
            if (where == Fail)
                return Fallback(out reason, ReportModeReason.Filter, ReportText.Get("Filtrelerden biri veritabanına çevrilemiyor."));

            var translator = new LinqTranslator(i => i < expressions.Count ? expressions[i] : null);
            var keys = new List<Expression>();
            var intKeys = new List<bool>();
            foreach (ReportDimension dimension in definition.Rows.Concat(definition.Columns))
            {
                if (FieldOf(dimension.Field, expressions, schema) is not { } field)
                    return Fallback(out reason, ReportModeReason.Dimension, ReportText.Format("'{0}' gruplama alanı veritabanına çevrilemiyor.", dimension.Field));

                Expression? key = dimension.DateGrouping != DateGrouping.None ? translator.DateKey(field, dimension.DateGrouping)
                    : dimension.RangeSize is { } size ? translator.RangeKey(field, size)
                    : dimension.FirstLetter ? LinqTranslator.FirstLetter(field)
                    : field;
                if (key is null)
                    return Fallback(out reason, ReportModeReason.Dimension, ReportText.Format("'{0}' alanındaki gruplama veritabanına çevrilemiyor.", dimension.Field));
                keys.Add(key);
                intKeys.Add(dimension.DateGrouping is not (DateGrouping.None or DateGrouping.Date));
            }

            // Farklı sayısı: değer de anahtara eklenir (GROUP BY boyutlar + değer); aynı alan bir kez.
            int dimensionCount = keys.Count;
            var distinctSlots = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (ReportMeasure measure in measures.Where(m => ReportEngine.IsDistinctCount(m.Aggregate)))
            {
                if (measure.Field is null || FieldOf(measure.Field, expressions, schema) is not { } distinctField)
                    return Fallback(out reason, ReportModeReason.Measure, ReportText.Format("'{0}' değer alanı veritabanına çevrilemiyor.", measure.Field));
                if (distinctSlots.ContainsKey(measure.Field))
                    continue;
                distinctSlots[measure.Field] = keys.Count;
                keys.Add(distinctField);
                intKeys.Add(false);
            }

            // Özet ifadeleri: g => g.Count(), g.Sum(x => v) ...
            var aggregates = new List<Func<ParameterExpression, Expression>>();
            var slots = new List<MeasureSlots>();
            int next = keys.Count + 1; // keys, sonra satır sayısı

            foreach (ReportMeasure measure in measures)
            {
                Expression? value = measure.Field is null ? null : FieldOf(measure.Field, expressions, schema);
                if (measure.Field is not null && value is null)
                    return Fallback(out reason, ReportModeReason.Measure, ReportText.Format("'{0}' değer alanı veritabanına çevrilemiyor.", measure.Field));

                int count = -1, sum = -1, squares = -1, min = -1, max = -1;
                switch (measure.Aggregate)
                {
                    case ReportAggregate.CountDistinct or ReportAggregate.ApproxCountDistinct:
                        slots.Add(new MeasureSlots(-1, -1, -1, -1, -1, distinctSlots[measure.Field!]));
                        continue;
                    case ReportAggregate.Count:
                        if (value is not null)
                        {
                            count = next++;
                            aggregates.Add(g => CountNotNull(g, item, value));
                        }

                        break;
                    case ReportAggregate.Sum or ReportAggregate.Average:
                        if (value is null || !LinqTranslator.IsNumber(value))
                            return Fallback(out reason, ReportModeReason.Measure, ReportText.Format("'{0}': {1} bu alan tipinde veritabanında hesaplanamaz.", measure.EffectiveName, measure.Aggregate));
                        count = next++;
                        aggregates.Add(g => CountNotNull(g, item, value));
                        sum = next++;
                        aggregates.Add(g => Sum(g, item, value));
                        break;
                    case ReportAggregate.Min or ReportAggregate.Max:
                        if (value is null)
                            return Fallback(out reason, ReportModeReason.Measure, ReportText.Format("'{0}': {1} bu alan tipinde veritabanında hesaplanamaz.", measure.EffectiveName, measure.Aggregate));
                        int slot = next++;
                        if (measure.Aggregate == ReportAggregate.Min)
                            min = slot;
                        else
                            max = slot;
                        string method = measure.Aggregate == ReportAggregate.Min ? nameof(Enumerable.Min) : nameof(Enumerable.Max);
                        aggregates.Add(g => MinMax(g, item, value, method));
                        break;
                    default: // varyans ailesi: n, Σx, Σx²
                        if (value is null || !LinqTranslator.IsNumber(value))
                            return Fallback(out reason, ReportModeReason.Measure, ReportText.Format("'{0}': {1} bu alan tipinde veritabanında hesaplanamaz.", measure.EffectiveName, measure.Aggregate));
                        count = next++;
                        aggregates.Add(g => CountNotNull(g, item, value));
                        sum = next++;
                        aggregates.Add(g => Sum(g, item, Expression.Convert(value, typeof(double?))));
                        squares = next++;
                        aggregates.Add(g => Sum(g, item, Expression.Multiply(Expression.Convert(value, typeof(double?)), Expression.Convert(value, typeof(double?)))));
                        break;
                }

                slots.Add(new MeasureSlots(count, sum, squares, min, max));
            }

            if (next > ReportSlots.Capacity)
                return Fallback(out reason, ReportModeReason.Slots, ReportText.Format("Gruplama ve özet sayısı ({0}) veritabanı sınırını ({1}) aşıyor.", next, ReportSlots.Capacity));

            // Anahtar tipi: ReportSlots<k1, k2, ..., int, int ...>
            Type[] keyTypes = Enumerable.Range(0, ReportSlots.Capacity).Select(i => i < keys.Count ? keys[i].Type : typeof(int)).ToArray();
            Type keyType = typeof(ReportSlots<,,,,,,,,,,,,,,,>).MakeGenericType(keyTypes);
            LambdaExpression keySelector = Expression.Lambda(
                Expression.MemberInit(Expression.New(keyType), keys.Select((k, i) => Expression.Bind(keyType.GetProperty($"S{i}")!, k))),
                item);

            ParameterExpression g = Expression.Parameter(typeof(IGrouping<,>).MakeGenericType(keyType, typeof(T)), "g");
            var resultValues = new List<Expression>();
            for (int i = 0; i < keys.Count; i++)
                resultValues.Add(Expression.Property(Expression.Property(g, "Key"), $"S{i}"));
            resultValues.Add(Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [typeof(T)], g));
            resultValues.AddRange(aggregates.Select(a => a(g)));

            Type[] resultTypes = Enumerable.Range(0, ReportSlots.Capacity).Select(i => i < resultValues.Count ? resultValues[i].Type : typeof(int)).ToArray();
            Type resultType = typeof(ReportSlots<,,,,,,,,,,,,,,,>).MakeGenericType(resultTypes);
            LambdaExpression resultSelector = Expression.Lambda(
                Expression.MemberInit(Expression.New(resultType), resultValues.Select((v, i) => Expression.Bind(resultType.GetProperty($"S{i}")!, v))),
                g);

            return new DatabasePlan(
                where is null ? null : Expression.Lambda<Func<T, bool>>(where, item),
                keySelector,
                resultSelector,
                keys.Count,
                dimensionCount,
                definition.Rows.Count,
                intKeys.ToArray(),
                keys.Count,
                slots.ToArray());
        }

        private static Expression CountNotNull(ParameterExpression g, ParameterExpression item, Expression value)
        {
            if (value.Type.IsValueType && Nullable.GetUnderlyingType(value.Type) is null)
                return Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [typeof(T)], g);

            LambdaExpression predicate = Expression.Lambda(Expression.NotEqual(value, Expression.Constant(null, value.Type)), item);
            return Expression.Call(typeof(Enumerable), nameof(Enumerable.Count), [typeof(T)], g, predicate);
        }

        private static Expression Sum(ParameterExpression g, ParameterExpression item, Expression value)
        {
            Type underlying = Nullable.GetUnderlyingType(value.Type) ?? value.Type;
            Type target = underlying == typeof(decimal) ? typeof(decimal?)
                : underlying == typeof(double) || underlying == typeof(float) ? typeof(double?)
                : typeof(long?);
            Expression converted = value.Type == target ? value : Expression.Convert(value, target);
            LambdaExpression selector = Expression.Lambda(converted, item);
            return Expression.Call(typeof(Enumerable), nameof(Enumerable.Sum), [typeof(T)], g, selector);
        }

        private static Expression MinMax(ParameterExpression g, ParameterExpression item, Expression value, string method)
        {
            Expression nullable = LinqTranslator.Nullable(value);
            LambdaExpression selector = Expression.Lambda(nullable, item);
            return Expression.Call(typeof(Enumerable), method, [typeof(T), nullable.Type], g, selector);
        }

        public async Task<(List<AggregatedGroup> Groups, long Rows)> ExecuteAsync(IQueryable<T> query, CancellationToken cancellationToken)
        {
            IQueryable<T> source = _where is null ? query : query.Where(_where);

            Expression grouped = Expression.Call(typeof(Queryable), nameof(Queryable.GroupBy), [typeof(T), _keyType], source.Expression, Expression.Quote(_keySelector));
            Expression selected = Expression.Call(
                typeof(Queryable),
                nameof(Queryable.Select),
                [typeof(IGrouping<,>).MakeGenericType(_keyType, typeof(T)), _resultType],
                grouped,
                Expression.Quote(_resultSelector));

            Task<List<ReportSlots>> Read(Expression expression) => (Task<List<ReportSlots>>)typeof(DatabasePlan)
                .GetMethod(nameof(ReadAsync), BindingFlags.NonPublic | BindingFlags.Static)!
                .MakeGenericMethod(_resultType)
                .Invoke(null, [source.Provider.CreateQuery(expression), cancellationToken])!;

            List<ReportSlots> rows;
            try
            {
                rows = await Read(selected).ConfigureAwait(false);
            }
            catch (Exception ex) when (_where is not null && IsProviderFailure(ex))
            {
                // Sağlayıcı süzgeçteki türü belirsiz tarihi kabul etmeyebilir (Npgsql, timestamptz): tarih sabitleri UTC sayılarak
                // bir kez daha denenir; böylece gruplama veritabanında kalır. Sorun bu değilse ilk hata olduğu gibi yükselir.
                var utc = new UtcDateConstants();
                Expression rewritten = utc.Visit(selected);
                if (!utc.Changed)
                    throw;
                try
                {
                    rows = await Read(rewritten).ConfigureAwait(false);
                }
                catch (Exception retry) when (IsProviderFailure(retry))
                {
                    // İki denemenin hatası birlikte bildirilir: neden belleğe düşüldüğü rapor sonucundaki ModeReason'da okunur.
                    throw new InvalidOperationException(ReportText.Format("{0} (UTC tarihle yeniden deneme: {1})", ex.Message, retry.Message), ex);
                }
            }

            var groups = new List<AggregatedGroup>(rows.Count);
            long total = 0;
            foreach (ReportSlots row in rows)
            {
                var rowKeys = new object?[_rowDims];
                var columnKeys = new object?[_dimensionCount - _rowDims];
                for (int i = 0; i < _dimensionCount; i++)
                {
                    object? raw = row.Get(i);
                    object? key = raw is null ? null : _intKeys[i] ? Convert.ToInt32(raw, System.Globalization.CultureInfo.InvariantCulture) : ReportValue.Normalize(raw);
                    if (i < _rowDims)
                        rowKeys[i] = key;
                    else
                        columnKeys[i - _rowDims] = key;
                }

                long count = Convert.ToInt64(row.Get(_rowsSlot), System.Globalization.CultureInfo.InvariantCulture);
                total += count;

                var partials = new MeasurePartial[_measures.Length];
                for (int m = 0; m < _measures.Length; m++)
                {
                    MeasureSlots s = _measures[m];
                    partials[m] = new MeasurePartial(
                        s.Count < 0 ? count : Convert.ToInt64(row.Get(s.Count), System.Globalization.CultureInfo.InvariantCulture),
                        s.Sum < 0 ? null : ReportValue.ToDecimal(row.Get(s.Sum)),
                        s.SumOfSquares < 0 ? null : ReportValue.ToDecimal(row.Get(s.SumOfSquares)),
                        s.Min < 0 ? null : ReportValue.Normalize(row.Get(s.Min)),
                        s.Max < 0 ? null : ReportValue.Normalize(row.Get(s.Max)),
                        s.Distinct < 0 ? null : ReportValue.Normalize(row.Get(s.Distinct)));
                }

                groups.Add(new AggregatedGroup(rowKeys, columnKeys, count, partials));
            }

            return (groups, total);
        }

        private static async Task<List<ReportSlots>> ReadAsync<TRow>(IQueryable<TRow> query, CancellationToken cancellationToken)
            where TRow : ReportSlots
        {
            var list = new List<ReportSlots>();
            await foreach (TRow row in Enumerate(query, cancellationToken).ConfigureAwait(false))
                list.Add(row);
            return list;
        }
    }
}

/// <summary>
/// Satır düzeyi güvenlik (RLS): <typeparamref name="T"/> satırlarının kullanıcıya göre süzgeci. Sorguya
/// <c>Where</c> olarak eklenir (veritabanında; gizli alanlar da kullanılabilir) ve bütün çalıştırma yollarında geçerlidir:
/// pivot raporları, belge raporları, alt raporlar, parametre seçenekleri, dışa aktarma, arka plan işleri. Süzgeç
/// <see langword="null"/> dönerse kısıt yoktur (ör. yönetici).
/// </summary>
/// <param name="Source">Yalnızca bu kaynak; boşsa bu satır tipini kullanan bütün kaynaklar.</param>
/// <param name="Predicate">İsteğin servislerinden süzgeç.</param>
public sealed record ReportRowFilter<T>(string? Source, Func<IServiceProvider, Expression<Func<T, bool>>?> Predicate)
    where T : class;

