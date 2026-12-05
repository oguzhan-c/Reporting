// Engine/ReportDrillDown.cs: Pivot hücresinin detay satırları (drill-down): kullanıcı bir özetlenmiş hücreye tıklayınca
// o hücreyi oluşturan ham satırları sayfalı ve sıralı döner.
namespace CanFx.Reporting;

/// <summary>Hangi hücrenin detayının istendiği: satır ve sütun boyut değerleri.</summary>
public sealed class ReportDrillDownRequest
{
    /// <summary>
    /// Satır boyut anahtarları (en dıştan içe; <see cref="ReportHeader.Keys"/> ile aynı yapı).
    /// Boş liste genel toplam satırını (tüm satırlar) ifade eder.
    /// </summary>
    public IReadOnlyList<object?> RowKeys { get; set; } = [];

    /// <summary>
    /// Sütun boyut anahtarları. Boş liste genel toplam sütununu ifade eder.
    /// </summary>
    public IReadOnlyList<object?> ColumnKeys { get; set; } = [];

    /// <summary>Sayfalama ve sıralama ayarları.</summary>
    public ReportDrillDownOptions Options { get; set; } = new();
}

/// <summary>Sayfalama, sıralama ve alan seçimi.</summary>
public sealed class ReportDrillDownOptions
{
    /// <summary>Atlanacak satır sayısı.</summary>
    public int Offset { get; set; }

    /// <summary>Döndürülecek en fazla satır (varsayılan 100, en fazla 10 000).</summary>
    public int Limit { get; set; } = 100;

    /// <summary>Sıralama alanı (boşsa sıralama yok / kaynak sırası).</summary>
    public string? SortField { get; set; }

    /// <summary>Azalan sıralama.</summary>
    public bool SortDescending { get; set; }

    /// <summary>
    /// Yalnızca bu alanlar döner (boşsa tümü). Hesaplanmış alanlar da belirtilebilir.
    /// </summary>
    public IReadOnlyList<string>? Fields { get; set; }

    internal int EffectiveLimit => Math.Clamp(Limit, 1, 10_000);
    internal int EffectiveOffset => Math.Max(0, Offset);
}

/// <summary>Drill-down sonucu: alan bilgileri, ham satırlar, toplam sayı ve sayfalama.</summary>
/// <param name="Fields">Döndürülen alanlar (sırası satır dizisiyle aynı).</param>
/// <param name="Rows">Detay satırları (her satır alan sırasında değerler).</param>
/// <param name="TotalCount">Hücreye uyan toplam satır sayısı (sayfalama öncesi).</param>
/// <param name="Offset">Atlanan satır sayısı.</param>
/// <param name="Limit">Sayfa boyutu.</param>
public sealed record ReportDrillDownResult(
    IReadOnlyList<ReportField> Fields,
    IReadOnlyList<IReadOnlyList<object?>> Rows,
    long TotalCount,
    int Offset,
    int Limit);

public sealed partial class ReportEngine
{
    /// <summary>
    /// Pivot hücresinin detay satırları: tanımdaki filtreler + boyut anahtarlarından oluşturulan ek filtreler uygulanır,
    /// ham satırlar sayfalı ve sıralı döner. Bellek modu.
    /// </summary>
    /// <param name="definition">Rapor tanımı (parametreleri bağlanmış).</param>
    /// <param name="data">Veri.</param>
    /// <param name="request">Hangi hücre ve sayfalama.</param>
    /// <param name="parameters">Parametre değerleri (tanım zaten bağlıysa boş bırak).</param>
    /// <exception cref="ReportDefinitionException">Tanım geçersiz ya da boyut anahtarları uyumsuz.</exception>
    public ReportDrillDownResult DrillDown(ReportDefinition definition, ReportDataSet data, ReportDrillDownRequest request, IReadOnlyDictionary<string, object?>? parameters = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);

        ReportDefinition bound = Bound(definition, parameters);
        return new DrillDownExecution(bound, data, request, _options).Execute();
    }

    /// <summary>
    /// Boyut anahtarlarından ek filtreler oluşturur: her boyut değeri bir Equal filtresi olur. Bu filtreler tanımın
    /// mevcut filtrelerine eklenerek yalnızca o hücreye katkı sağlayan satırlar seçilir.
    /// </summary>
    internal static List<ReportFilter> BuildDimensionFilters(
        IReadOnlyList<ReportDimension> dimensions, IReadOnlyList<object?> keys)
    {
        var filters = new List<ReportFilter>();
        int count = Math.Min(dimensions.Count, keys.Count);
        for (int i = 0; i < count; i++)
        {
            object? key = keys[i];
            ReportDimension dim = dimensions[i];

            // Boş anahtar (null): IsNull filtresi
            if (key is null)
            {
                filters.Add(new ReportFilter(dim.Field, FilterOperator.IsNull, []));
                continue;
            }

            // Tarih gruplama varsa aralık filtresine çevrilir
            if (dim.DateGrouping != DateGrouping.None)
            {
                ReportFilter? dateFilter = BuildDateGroupFilter(dim, key);
                if (dateFilter is not null)
                    filters.Add(dateFilter);
                continue;
            }

            // Sayı aralığı gruplama
            if (dim.RangeSize is { } rangeSize)
            {
                if (key is IConvertible convertible)
                {
                    decimal rangeStart = System.Convert.ToDecimal(convertible, System.Globalization.CultureInfo.InvariantCulture);
                    filters.Add(ReportFilter.Between(dim.Field, rangeStart, rangeStart + rangeSize));
                    continue;
                }
            }

            // İlk harf gruplama
            if (dim.FirstLetter)
            {
                string letter = key.ToString() ?? string.Empty;
                if (letter.Length > 0)
                {
                    filters.Add(new ReportFilter(dim.Field, FilterOperator.StartsWith, [letter]));
                    continue;
                }
            }

            // Normal eşitlik filtresi
            filters.Add(new ReportFilter(dim.Field, FilterOperator.Equal, [key]));
        }

        return filters;
    }

    /// <summary>Tarih gruplama anahtarından (yıl, çeyrek, ay vb.) aralık filtresi üretir.</summary>
    private static ReportFilter? BuildDateGroupFilter(ReportDimension dimension, object? key)
    {
        if (key is null)
            return new ReportFilter(dimension.Field, FilterOperator.IsNull, []);

        switch (dimension.DateGrouping)
        {
            case DateGrouping.Date:
            {
                if (key is DateTime dt)
                    return ReportFilter.Between(dimension.Field, dt, dt.AddDays(1).AddTicks(-1));
                return new ReportFilter(dimension.Field, FilterOperator.Equal, [key]);
            }

            case DateGrouping.Year:
            {
                int year = System.Convert.ToInt32(key, System.Globalization.CultureInfo.InvariantCulture);
                return ReportFilter.Between(dimension.Field, new DateTime(year, 1, 1), new DateTime(year, 12, 31, 23, 59, 59, 999));
            }

            case DateGrouping.YearQuarter:
            {
                // Anahtar kodlaması: yıl * 10 + çeyrek (ör. 20241)
                int encoded = System.Convert.ToInt32(key, System.Globalization.CultureInfo.InvariantCulture);
                int year = encoded / 10;
                int quarter = encoded % 10;
                int startMonth = (quarter - 1) * 3 + 1;
                var start = new DateTime(year, startMonth, 1);
                var end = start.AddMonths(3).AddTicks(-1);
                return ReportFilter.Between(dimension.Field, start, end);
            }

            case DateGrouping.YearMonth:
            {
                // Anahtar kodlaması: yıl * 100 + ay (ör. 202403)
                int encoded = System.Convert.ToInt32(key, System.Globalization.CultureInfo.InvariantCulture);
                int year = encoded / 100;
                int month = encoded % 100;
                var start = new DateTime(year, month, 1);
                var end = start.AddMonths(1).AddTicks(-1);
                return ReportFilter.Between(dimension.Field, start, end);
            }

            case DateGrouping.YearWeek:
            {
                // Hafta → aralık dönüşümü karmaşık; eşitlik filtresi kullan (bellekte zaten çalışır)
                return new ReportFilter(dimension.Field, FilterOperator.Equal, [key]);
            }

            case DateGrouping.Quarter:
            case DateGrouping.Month:
            case DateGrouping.DayOfWeek:
            case DateGrouping.Hour:
            {
                // Yıldan bağımsız periyodik gruplamalar: eşitlik filtresi
                return new ReportFilter(dimension.Field, FilterOperator.Equal, [key]);
            }

            default:
                return new ReportFilter(dimension.Field, FilterOperator.Equal, [key]);
        }
    }

    // ================================================================ drill-down çalıştırma

    /// <summary>
    /// Bellek modunda drill-down: tanımdaki filtreler + boyut filtreleri uygulanır, hesaplanmış alanlar hesaplanır,
    /// satırlar sıralanır ve sayfalanır.
    /// </summary>
    private sealed class DrillDownExecution
    {
        private readonly ReportDefinition _definition;
        private readonly ReportDataSet _data;
        private readonly ReportDrillDownRequest _request;
        private readonly ReportEngineOptions _options;
        private readonly List<ReportField> _fields;
        private readonly Dictionary<string, int> _fieldIndex = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(int Index, ReportExpression Expression)> _calculated = [];
        private readonly List<Func<object?[], bool>> _filters = [];

        public DrillDownExecution(ReportDefinition definition, ReportDataSet data, ReportDrillDownRequest request, ReportEngineOptions options)
        {
            _definition = definition;
            _data = data;
            _request = request;
            _options = options;
            _fields = [.. data.Fields];
            for (int i = 0; i < _fields.Count; i++)
                _fieldIndex[_fields[i].Name] = i;

            // Hesaplanmış alanlar
            var types = _fields.Select(f => (ReportDataType?)f.Type).ToList();
            foreach (ReportCalculatedField calculated in definition.CalculatedFields)
            {
                if (string.IsNullOrWhiteSpace(calculated.Name) || _fieldIndex.ContainsKey(calculated.Name))
                    continue;
                ReportExpression expression = ReportExpression.Parse(calculated.Expression, options.Scope(definition, _fields, types));
                _fieldIndex[calculated.Name] = _fields.Count;
                _calculated.Add((_fields.Count, expression));
                _fields.Add(new ReportField(calculated.Name, expression.ResultType ?? ReportDataType.Number) { Caption = calculated.Caption, IsCalculated = true });
                types.Add(expression.ResultType);
            }

            // Mevcut filtreler (tanımdaki)
            foreach (ReportFilter filter in definition.Filters)
                _filters.Add(CompileFilter(filter));

            if (!string.IsNullOrWhiteSpace(definition.FilterExpression))
            {
                ReportExpression expression = ReportExpression.Parse(definition.FilterExpression, options.Scope(definition, _fields, types));
                _filters.Add(row => ReportValue.IsTrue(expression.Evaluate(row, options.TimeProvider)));
            }

            // Boyut anahtarlarından ek filtreler
            List<ReportFilter> dimensionFilters = BuildDimensionFilters(definition.Rows, request.RowKeys);
            dimensionFilters.AddRange(BuildDimensionFilters(definition.Columns, request.ColumnKeys));
            foreach (ReportFilter filter in dimensionFilters)
                _filters.Add(CompileFilter(filter));
        }

        public ReportDrillDownResult Execute()
        {
            int totalFields = _fields.Count;
            var matched = new List<object?[]>();

            // Filtrelere uyan satırları topla
            foreach (object?[] source in _data.Rows)
            {
                object?[] row = source;
                if (_calculated.Count > 0)
                {
                    row = new object?[totalFields];
                    Array.Copy(source, row, Math.Min(source.Length, totalFields));
                    foreach ((int index, ReportExpression expression) in _calculated)
                        row[index] = expression.Evaluate(row, _options.TimeProvider);
                }

                if (!Passes(row))
                    continue;
                matched.Add(row);
            }

            long totalCount = matched.Count;

            // Sıralama
            ReportDrillDownOptions opts = _request.Options;
            if (!string.IsNullOrWhiteSpace(opts.SortField) && _fieldIndex.TryGetValue(opts.SortField, out int sortIndex))
            {
                var comparer = Comparer<object?>.Default;
                if (opts.SortDescending)
                    matched.Sort((a, b) => SafeCompare(comparer, b[sortIndex], a[sortIndex]));
                else
                    matched.Sort((a, b) => SafeCompare(comparer, a[sortIndex], b[sortIndex]));
            }

            // Döndürülecek alanları belirle
            int[] fieldMap;
            IReadOnlyList<ReportField> resultFields;
            if (opts.Fields is { Count: > 0 } requestedFields)
            {
                var map = new List<int>();
                var fields = new List<ReportField>();
                foreach (string name in requestedFields)
                {
                    if (_fieldIndex.TryGetValue(name, out int idx))
                    {
                        map.Add(idx);
                        fields.Add(_fields[idx]);
                    }
                }

                fieldMap = map.ToArray();
                resultFields = fields;
            }
            else
            {
                fieldMap = Enumerable.Range(0, _fields.Count).ToArray();
                resultFields = _fields;
            }

            // Sayfalama
            int offset = opts.EffectiveOffset;
            int limit = opts.EffectiveLimit;
            var rows = new List<IReadOnlyList<object?>>();
            foreach (object?[] row in matched.Skip(offset).Take(limit))
            {
                var projected = new object?[fieldMap.Length];
                for (int i = 0; i < fieldMap.Length; i++)
                    projected[i] = fieldMap[i] < row.Length ? row[fieldMap[i]] : null;
                rows.Add(projected);
            }

            return new ReportDrillDownResult(resultFields, rows, totalCount, offset, limit);
        }

        private bool Passes(object?[] row)
        {
            foreach (Func<object?[], bool> filter in _filters)
            {
                if (!filter(row))
                    return false;
            }

            return true;
        }

        /// <summary>Filtre derler: alan indeksi üzerinden değer karşılaştırması.</summary>
        private Func<object?[], bool> CompileFilter(ReportFilter filter)
        {
            if (!_fieldIndex.TryGetValue(filter.Field, out int index))
                return _ => true;

            return filter.Operator switch
            {
                FilterOperator.Equal => row => ReportValue.AreEqual(row[index], filter.Values.Count > 0 ? filter.Values[0] : null),
                FilterOperator.NotEqual => row => !ReportValue.AreEqual(row[index], filter.Values.Count > 0 ? filter.Values[0] : null),
                FilterOperator.GreaterThan => row => ReportValue.Compare(row[index], filter.Values.Count > 0 ? filter.Values[0] : null) > 0,
                FilterOperator.GreaterThanOrEqual => row => ReportValue.Compare(row[index], filter.Values.Count > 0 ? filter.Values[0] : null) >= 0,
                FilterOperator.LessThan => row => ReportValue.Compare(row[index], filter.Values.Count > 0 ? filter.Values[0] : null) < 0,
                FilterOperator.LessThanOrEqual => row => ReportValue.Compare(row[index], filter.Values.Count > 0 ? filter.Values[0] : null) <= 0,
                FilterOperator.Between => row => ReportValue.Compare(row[index], filter.Values.Count > 0 ? filter.Values[0] : null) >= 0
                    && ReportValue.Compare(row[index], filter.Values.Count > 1 ? filter.Values[1] : null) <= 0,
                FilterOperator.In => row => filter.Values.Any(v => ReportValue.AreEqual(row[index], v)),
                FilterOperator.NotIn => row => !filter.Values.Any(v => ReportValue.AreEqual(row[index], v)),
                FilterOperator.Contains => row => ReportValue.ToText(row[index], System.Globalization.CultureInfo.InvariantCulture)
                    ?.Contains(filter.Values.Count > 0 ? filter.Values[0]?.ToString() ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase) ?? false,
                FilterOperator.StartsWith => row => ReportValue.ToText(row[index], System.Globalization.CultureInfo.InvariantCulture)
                    ?.StartsWith(filter.Values.Count > 0 ? filter.Values[0]?.ToString() ?? string.Empty : string.Empty, StringComparison.OrdinalIgnoreCase) ?? false,
                FilterOperator.IsNull => row => row[index] is null,
                FilterOperator.IsNotNull => row => row[index] is not null,
                _ => _ => true,
            };
        }

        private static int SafeCompare(Comparer<object?> comparer, object? a, object? b)
        {
            if (a is null && b is null) return 0;
            if (a is null) return -1;
            if (b is null) return 1;
            try { return comparer.Compare(a, b); }
            catch { return string.Compare(a.ToString(), b.ToString(), StringComparison.Ordinal); }
        }
    }
}
