// Engine/ReportEngine.Axes.cs: Pivot motoru: satır/sütun eksenleri ve gruplama anahtarları.
using System.Globalization;

namespace CanFx.Reporting;

public sealed partial class ReportEngine
{
    private sealed partial class Execution
    {
        /// <summary>Bir satır değerinin boyuttaki gruplama anahtarı (pivot ve ayrıntıya inme aynı kuralı kullanır).</summary>
        internal static object? GroupKey(ReportDimension dimension, object? raw, CultureInfo culture)
        {
            object? value = ReportValue.Normalize(raw);
            if (value is null)
                return null;

            if (dimension.DateGrouping == DateGrouping.Date)
                return ReportValue.ToDate(value)?.Date;
            if (dimension.DateGrouping != DateGrouping.None)
                return ReportValue.ToDate(value) is { } date ? DimensionPlan.DateKey(date, dimension.DateGrouping) : null;

            if (dimension.RangeSize is { } size)
                return ReportValue.ToDecimal(value) is { } number ? Math.Floor(number / size) * size : null;

            if (dimension.FirstLetter)
                return value is string { Length: > 0 } text ? text[..1].ToUpper(culture) : null;

            return value;
        }

        // ------------------------------------------------------------ gruplama düzeyi

        private sealed class DimensionPlan
        {
            private readonly Execution _owner;
            private readonly int _index;

            public DimensionPlan(ReportDimension definition, Execution owner)
            {
                Definition = definition;
                _owner = owner;
                _index = owner.RequireField(definition.Field);
                ReportField field = owner.FieldAt(_index);

                if (definition.DateGrouping != DateGrouping.None && field.Type != ReportDataType.Date && !field.IsCalculated)
                    throw new ReportDefinitionException(ReportText.Format("'{0}' tarih değil; tarih aralığı kullanılamaz.", field.Name));
                if (definition.RangeSize is { } size && (size <= 0 || (field.Type != ReportDataType.Number && !field.IsCalculated)))
                    throw new ReportDefinitionException(ReportText.Format("'{0}' için aralık genişliği pozitif bir sayı alanında kullanılabilir.", field.Name));

                SortMeasureIndex = definition.SortByMeasure is null
                    ? 0
                    : Array.FindIndex(owner._measures, m => m.EffectiveName == definition.SortByMeasure) is var found and >= 0
                        ? found
                        : throw new ReportDefinitionException(ReportText.Format("Sıralama değeri '{0}' yok.", definition.SortByMeasure));
                Caption = definition.Caption ?? field.Caption ?? field.Name;
            }

            public ReportDimension Definition { get; }

            public int SortMeasureIndex { get; }

            public string Caption { get; }

            public ReportResultDimension Describe() => new(Definition.Field, Caption, Definition.DateGrouping);

            public object? KeyOf(object?[] row) => GroupKey(Definition, row[_index], _owner._options.Culture);

            public string Label(object? key)
            {
                ReportEngineOptions options = _owner._options;
                CultureInfo culture = options.Culture;
                if (key is null)
                    return options.NullLabel;

                // Çeyrek ve hafta kısaltmaları raporun dilinde (tr: Ç1, H05; en: Q1, W05).
                string quarter = ReportText.Get("Ç", culture);
                string week = ReportText.Get("H", culture);

                switch (Definition.DateGrouping)
                {
                    case DateGrouping.Year or DateGrouping.DayOfMonth:
                        return Convert.ToString(key, culture)!;
                    case DateGrouping.YearQuarter when key is int yq:
                        return $"{yq / 10} {quarter}{yq % 10}";
                    case DateGrouping.YearMonth when key is int ym:
                        return new DateTime(ym / 100, ym % 100, 1).ToString("MMMM yyyy", culture);
                    case DateGrouping.YearWeek when key is int yw:
                        return $"{yw / 100} {week}{yw % 100:00}";
                    case DateGrouping.Quarter when key is int q:
                        return $"{quarter}{q}";
                    case DateGrouping.Month when key is int m:
                        return culture.DateTimeFormat.GetMonthName(m);
                    case DateGrouping.DayOfWeek when key is int dow:
                        return culture.DateTimeFormat.GetDayName((DayOfWeek)(dow % 7));
                    case DateGrouping.Hour when key is int h:
                        return $"{h:00}:00";
                    case DateGrouping.Date when key is DateTime d:
                        return d.ToString("d", culture);
                }

                if (Definition.RangeSize is { } size && key is decimal lower)
                    return $"{lower.ToString("#,0.##", culture)} - {(lower + size).ToString("#,0.##", culture)}";

                return key switch
                {
                    bool b => b ? options.TrueLabel : options.FalseLabel,
                    _ => ReportValue.ToText(key, culture) ?? options.NullLabel,
                };
            }

            internal static int? DateKey(DateTime date, DateGrouping grouping) => grouping switch
            {
                DateGrouping.Year => date.Year,
                DateGrouping.YearQuarter => (date.Year * 10) + ((date.Month + 2) / 3),
                DateGrouping.YearMonth => (date.Year * 100) + date.Month,
                DateGrouping.YearWeek => (ISOWeek.GetYear(date) * 100) + ISOWeek.GetWeekOfYear(date),
                DateGrouping.Quarter => (date.Month + 2) / 3,
                DateGrouping.Month => date.Month,
                DateGrouping.DayOfWeek => date.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)date.DayOfWeek,
                DateGrouping.DayOfMonth => date.Day,
                DateGrouping.Hour => date.Hour,
                _ => null,
            };
        }

        // ------------------------------------------------------------ eksen ağacı

        private sealed class AxisNode(int id, AxisNode? parent, object? key)
        {
            public int Id { get; } = id;

            public AxisNode? Parent { get; } = parent;

            public object? Key { get; } = key;

            public int Level { get; } = parent is null ? 0 : parent.Level + 1;

            public List<AxisNode> Children { get; set; } = [];

            public Dictionary<object, AxisNode>? Index { get; set; }

            public bool IsOthers { get; set; }

            public bool Excluded { get; set; }
        }

        private sealed class Axis
        {
            private readonly HashSet<AxisNode> _members = [];

            public Axis()
            {
                Root = new AxisNode(0, null, null);
                All.Add(Root);
                _members.Add(Root);
            }

            public AxisNode Root { get; }

            public List<AxisNode> All { get; } = [];

            public bool Contains(AxisNode node) => _members.Contains(node);

            public AxisNode Child(AxisNode parent, object? key)
            {
                parent.Index ??= [];
                object lookup = key ?? NullKey;
                if (!parent.Index.TryGetValue(lookup, out AxisNode? child))
                {
                    child = Create(parent, key);
                    parent.Index[lookup] = child;
                    parent.Children.Add(child);
                }

                return child;
            }

            public AxisNode Create(AxisNode parent, object? key)
            {
                var node = new AxisNode(All.Count, parent, key);
                All.Add(node);
                _members.Add(node);
                return node;
            }
        }
    }
}
