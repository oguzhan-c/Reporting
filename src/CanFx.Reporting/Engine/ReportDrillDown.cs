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
    /// Pivot hücresinin detay satırları: tanımdaki filtreler uygulanır, sonra her satırın gruplama anahtarı pivotun
    /// kullandığı kuralla hesaplanıp istenen hücre anahtarlarıyla karşılaştırılır (tarih, aralık ve ilk harf gruplamaları dahil).
    /// Ham satırlar sayfalı ve sıralı döner. Bellek modu.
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
        return new DrillDownExecution(bound, data, request, _options, applyFilters: true).Execute();
    }

    /// <summary>Filtreleri kaynakta uygulanmış veriyle ayrıntıya inme (servis yolu): yalnızca hücre anahtarları eşleştirilir.</summary>
    internal ReportDrillDownResult DrillDownFiltered(ReportDefinition bound, ReportDataSet data, ReportDrillDownRequest request) =>
        new DrillDownExecution(bound, data, request, _options, applyFilters: false).Execute();

    /// <summary>
    /// Hücre anahtarlarından kaynağa gönderilebilecek kaba ön filtreler: veritabanı yalnızca ilgili satırları okusun diye.
    /// Kesin eşleşmeyi yine bellekteki anahtar karşılaştırması yapar; bu yüzden tarih aralıkları birer gün geniş tutulur
    /// ve çevrilemeyen gruplamalar (hafta, ay adı, aralık, ilk harf) ön filtre üretmez.
    /// </summary>
    internal static List<ReportFilter> DrillDownPrefilters(ReportDefinition definition, ReportDrillDownRequest request)
    {
        var filters = new List<ReportFilter>();
        Add(definition.Rows, request.RowKeys);
        Add(definition.Columns, request.ColumnKeys);
        return filters;

        void Add(IReadOnlyList<ReportDimension> dimensions, IReadOnlyList<object?>? keys)
        {
            if (keys is null)
                return;
            for (int i = 0; i < Math.Min(keys.Count, dimensions.Count); i++)
            {
                ReportDimension dimension = dimensions[i];
                if (dimension.RangeSize is not null || dimension.FirstLetter)
                    continue;
                if (definition.CalculatedFields.Any(c => string.Equals(c.Name, dimension.Field, StringComparison.OrdinalIgnoreCase)))
                    continue;

                object? key = ReportValue.Normalize(keys[i]);
                if (key is null)
                {
                    if (dimension.DateGrouping == DateGrouping.None)
                        filters.Add(new ReportFilter(dimension.Field, FilterOperator.IsNull, []));
                    continue;
                }

                if (dimension.DateGrouping == DateGrouping.None)
                {
                    filters.Add(new ReportFilter(dimension.Field, FilterOperator.Equal, [key]));
                    continue;
                }

                (DateTime Start, DateTime End)? range = DateRange(dimension.DateGrouping, key);
                if (range is { } r)
                    filters.Add(ReportFilter.Between(dimension.Field, r.Start.AddDays(-1), r.End.AddDays(1)));
            }
        }
    }

    private static (DateTime Start, DateTime End)? DateRange(DateGrouping grouping, object key)
    {
        try
        {
            if (grouping == DateGrouping.Date)
                return ReportValue.ToDate(key) is { Year: > 1 and < 9999 } day ? (day.Date, day.Date.AddDays(1)) : null;
            if (ReportValue.ToDecimal(key) is not { } number || number != Math.Floor(number) || number < 1 || number > 999_912)
                return null;

            int code = (int)number;
            switch (grouping)
            {
                case DateGrouping.Year when code is > 1 and < 9999:
                    return (new DateTime(code, 1, 1), new DateTime(code, 1, 1).AddYears(1));
                case DateGrouping.YearQuarter when code % 10 is >= 1 and <= 4 && code / 10 is > 1 and < 9999:
                    var quarter = new DateTime(code / 10, (((code % 10) - 1) * 3) + 1, 1);
                    return (quarter, quarter.AddMonths(3));
                case DateGrouping.YearMonth when code % 100 is >= 1 and <= 12 && code / 100 is > 1 and < 9999:
                    var month = new DateTime(code / 100, code % 100, 1);
                    return (month, month.AddMonths(1));
                default:
                    return null;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return null;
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

        public DrillDownExecution(ReportDefinition definition, ReportDataSet data, ReportDrillDownRequest request, ReportEngineOptions options, bool applyFilters)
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

            if (applyFilters)
            {
                foreach (ReportFilter filter in definition.Filters)
                    _filters.Add(CompileFilter(filter));

                if (!string.IsNullOrWhiteSpace(definition.FilterExpression))
                {
                    ReportExpression expression = ReportExpression.Parse(definition.FilterExpression, options.Scope(definition, _fields, types));
                    _filters.Add(row => ReportValue.IsTrue(expression.Evaluate(row, options.TimeProvider)));
                }
            }

            AddKeyFilters(definition.Rows, request.RowKeys, ReportText.Get("satır"));
            AddKeyFilters(definition.Columns, request.ColumnKeys, ReportText.Get("sütun"));
        }

        /// <summary>Hücre anahtarları: her düzeyde satırın gruplama anahtarı istenen anahtara eşit olmalı.</summary>
        private void AddKeyFilters(IReadOnlyList<ReportDimension> dimensions, IReadOnlyList<object?>? keys, string axis)
        {
            if (keys is null || keys.Count == 0)
                return;
            if (keys.Count > dimensions.Count)
                throw new ReportDefinitionException(ReportText.Format("Ayrıntı isteğinde {0} anahtarı sayısı ({1}) boyut sayısından ({2}) fazla.", axis, keys.Count, dimensions.Count));

            System.Globalization.CultureInfo culture = _options.Culture;
            for (int i = 0; i < keys.Count; i++)
            {
                ReportDimension dimension = dimensions[i];
                if (!_fieldIndex.TryGetValue(dimension.Field, out int index))
                    throw new ReportDefinitionException(ReportText.Format("'{0}' alanı yok.", dimension.Field));

                object? wanted = ReportValue.Normalize(keys[i]);
                if (wanted is null)
                    _filters.Add(row => Execution.GroupKey(dimension, row[index], culture) is null);
                else
                    _filters.Add(row => Execution.GroupKey(dimension, row[index], culture) is { } key && ReportValue.AreEqual(key, wanted));
            }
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
