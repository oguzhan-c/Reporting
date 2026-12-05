// DataSources/MdxBuilder.cs: MDX sorgu üretici: ReportDefinition'dan MDX SELECT ifadesi oluşturur.
using System.Text;

namespace CanFx.Reporting;

/// <summary>
/// MDX (Multidimensional Expressions) sorgu üretici: <see cref="ReportDefinition"/>'dan OLAP küpüne karşı
/// çalıştırılacak MDX SELECT ifadesi oluşturur. Boyutları satır/sütun eksenlerine, ölçüleri değerler eksenine yerleştirir;
/// filtreleri WHERE (slicer) olarak ekler. <c>NON EMPTY</c>, <c>CrossJoin</c>, <c>Filter</c>, <c>Order</c>,
/// <c>TopCount</c> ve hesaplanmış üyeler (<c>WITH MEMBER</c>) desteklenir.
/// </summary>
public sealed class MdxBuilder
{
    private readonly string _cubeName;
    private readonly OlapCubeSchema _schema;
    private readonly List<MdxWithMember> _withMembers = [];
    private readonly List<string> _slicerMembers = [];

    /// <param name="cubeName">Küp adı (MDX FROM yan tümcesinde kullanılır).</param>
    /// <param name="schema">Küp şeması (boyut ve ölçü eşlemeleri için).</param>
    public MdxBuilder(string cubeName, OlapCubeSchema schema)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cubeName);
        ArgumentNullException.ThrowIfNull(schema);
        _cubeName = cubeName;
        _schema = schema;
    }

    /// <summary>
    /// <see cref="ReportDefinition"/>'dan tam MDX SELECT ifadesi üretir. Boyutlar satır/sütun eksenlerine,
    /// ölçüler sütun eksenine (boyutlarla birlikte CrossJoin ile) yerleştirilir.
    /// </summary>
    public string Build(ReportDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        _withMembers.Clear();
        _slicerMembers.Clear();

        // Ölçüleri topla
        List<MdxMeasureRef> measures = ResolveMeasures(definition);
        if (measures.Count == 0)
            measures.Add(new MdxMeasureRef("[Measures].[Count]", "Count"));

        // Satır ve sütun eksenlerini oluştur
        string? columnsExpression = BuildColumnsAxis(definition, measures);
        string? rowsExpression = BuildRowsAxis(definition);

        // WHERE (slicer) filtrelerini oluştur
        BuildSlicerFilters(definition);

        var sb = new StringBuilder();

        // WITH MEMBER yan tümceleri
        foreach (MdxWithMember with in _withMembers)
        {
            sb.Append("WITH MEMBER ");
            sb.Append(with.Name);
            sb.Append(" AS ");
            sb.AppendLine(with.Expression);
        }

        sb.Append("SELECT");

        // Sütun ekseni (eksen 0): ölçüler (ve varsa sütun boyutlarıyla CrossJoin)
        if (columnsExpression is not null)
        {
            sb.AppendLine();
            sb.Append("  NON EMPTY ");
            sb.Append(columnsExpression);
            sb.Append(" ON COLUMNS");
        }

        // Satır ekseni (eksen 1): satır boyutları
        if (rowsExpression is not null)
        {
            if (columnsExpression is not null)
                sb.Append(',');
            sb.AppendLine();
            sb.Append("  NON EMPTY ");
            sb.Append(rowsExpression);
            sb.Append(" ON ROWS");
        }

        sb.AppendLine();
        sb.Append("FROM ");
        sb.Append(BracketName(_cubeName));

        // WHERE (slicer)
        if (_slicerMembers.Count > 0)
        {
            sb.AppendLine();
            sb.Append("WHERE (");
            sb.Append(string.Join(", ", _slicerMembers));
            sb.Append(')');
        }

        return sb.ToString();
    }

    /// <summary>Boyut adından MDX hiyerarşi yolunu çözer (alan adı -> <c>[Boyut].[Hiyerarşi]</c>).</summary>
    public string? ResolveDimensionHierarchy(string fieldName)
    {
        if (_schema.DimensionMappings.TryGetValue(fieldName, out OlapDimensionMapping? mapping))
            return mapping.Hierarchy;

        // Alan adı zaten MDX biçimindeyse ([Dim].[Hier]) doğrudan kullan
        if (fieldName.StartsWith('['))
            return fieldName;

        return null;
    }

    /// <summary>Ölçü adından MDX ölçü yolunu çözer (<c>amount</c> -> <c>[Measures].[Amount]</c>).</summary>
    public string? ResolveMeasure(string fieldName)
    {
        if (_schema.MeasureMappings.TryGetValue(fieldName, out string? mdxMeasure))
            return mdxMeasure;

        if (fieldName.StartsWith("[Measures]", StringComparison.OrdinalIgnoreCase))
            return fieldName;

        // Varsayılan eşleme: alan adının ilk harfi büyük -> [Measures].[FieldName]
        return $"[Measures].[{Capitalize(fieldName)}]";
    }

    // ================================================================ ölçüler

    private List<MdxMeasureRef> ResolveMeasures(ReportDefinition definition)
    {
        var result = new List<MdxMeasureRef>();

        foreach (ReportMeasure measure in definition.Measures)
        {
            string? mdxName = measure.Field is not null ? ResolveMeasure(measure.Field) : null;

            switch (measure.Aggregate)
            {
                case ReportAggregate.Sum or ReportAggregate.Count or ReportAggregate.Min or ReportAggregate.Max or ReportAggregate.Average:
                    if (mdxName is not null)
                    {
                        result.Add(new MdxMeasureRef(mdxName, measure.EffectiveName));
                    }
                    else
                    {
                        // Alan belirtilmemişse Count: hesaplanmış üye olarak ekle
                        string calcName = $"[Measures].[_calc_{measure.EffectiveName}]";
                        _withMembers.Add(new MdxWithMember(calcName, "Count(Descendants([Time].CurrentMember, [Time].CurrentMember.Level))"));
                        result.Add(new MdxMeasureRef(calcName, measure.EffectiveName));
                    }
                    break;

                case ReportAggregate.CountDistinct or ReportAggregate.ApproxCountDistinct:
                    if (mdxName is not null)
                    {
                        // DistinctCount: hesaplanmış üye olarak ekle
                        string calcName = $"[Measures].[_distinctCount_{measure.EffectiveName}]";
                        _withMembers.Add(new MdxWithMember(calcName, $"DistinctCount({mdxName})"));
                        result.Add(new MdxMeasureRef(calcName, measure.EffectiveName));
                    }
                    break;

                default:
                    // Diğer özetler (Median, StdDev vb.) OLAP'ta doğrudan desteklenmez; varsa ölçüyü olduğu gibi ekle
                    if (mdxName is not null)
                        result.Add(new MdxMeasureRef(mdxName, measure.EffectiveName));
                    break;
            }
        }

        return result;
    }

    // ================================================================ sütun ekseni (ölçüler + sütun boyutları)

    private string? BuildColumnsAxis(ReportDefinition definition, List<MdxMeasureRef> measures)
    {
        // Ölçü kümesi
        string measuresSet = measures.Count == 1
            ? measures[0].MdxName
            : $"{{ {string.Join(", ", measures.Select(m => m.MdxName))} }}";

        if (definition.Columns.Count == 0)
            return measuresSet;

        // Sütun boyutlarıyla CrossJoin
        string columnDims = BuildDimensionSet(definition.Columns);
        return $"CrossJoin({measuresSet}, {columnDims})";
    }

    // ================================================================ satır ekseni

    private string? BuildRowsAxis(ReportDefinition definition)
    {
        if (definition.Rows.Count == 0)
            return null;

        if (definition.Rows.Count == 1)
            return BuildSingleDimension(definition.Rows[0]);

        // Birden fazla satır boyutu: CrossJoin
        return BuildDimensionSet(definition.Rows);
    }

    // ================================================================ boyut kümesi (CrossJoin zinciri)

    private string BuildDimensionSet(IReadOnlyList<ReportDimension> dimensions)
    {
        if (dimensions.Count == 1)
            return BuildSingleDimension(dimensions[0]);

        // İki boyuttan fazlaysa iç içe CrossJoin: CrossJoin(A, CrossJoin(B, C))
        string result = BuildSingleDimension(dimensions[^1]);
        for (int i = dimensions.Count - 2; i >= 0; i--)
            result = $"CrossJoin({BuildSingleDimension(dimensions[i])}, {result})";

        return result;
    }

    /// <summary>
    /// Tek bir boyut için MDX küme ifadesi: hiyerarşi üyeleri, Top N, sıralama. Tarih gruplamasında
    /// uygun düzey üyeleri seçilir (Year, Quarter, Month vb.).
    /// </summary>
    private string BuildSingleDimension(ReportDimension dimension)
    {
        string? hierarchy = ResolveDimensionHierarchy(dimension.Field);
        if (hierarchy is null)
            throw new ReportDefinitionException(ReportText.Format("'{0}' alanı OLAP boyutuna eşlenemiyor.", dimension.Field));

        // Tarih gruplamasına göre düzey seç
        string membersExpression = dimension.DateGrouping switch
        {
            DateGrouping.Year => $"{hierarchy}.[Year].Members",
            DateGrouping.YearQuarter => $"{hierarchy}.[Quarter].Members",
            DateGrouping.YearMonth => $"{hierarchy}.[Month].Members",
            DateGrouping.Quarter => $"{hierarchy}.[Quarter].Members",
            DateGrouping.Month => $"{hierarchy}.[Month].Members",
            DateGrouping.Date => $"{hierarchy}.[Date].Members",
            _ => $"{hierarchy}.Members"
        };

        string set = membersExpression;

        // Top N
        if (dimension.Top is > 0 and var topN)
        {
            string sortMeasure = dimension.SortByMeasure is not null
                ? (ResolveMeasure(dimension.SortByMeasure) ?? "[Measures].[Count]")
                : "[Measures].[Count]";

            set = $"TopCount({set}, {topN}, {sortMeasure})";
        }
        else
        {
            // Sıralama
            set = dimension.Sort switch
            {
                DimensionSort.KeyAscending => set, // varsayılan OLAP sırası
                DimensionSort.KeyDescending => $"Order({set}, {hierarchy}.CurrentMember.Name, BDESC)",
                DimensionSort.MeasureAscending => FormatMeasureOrder(set, dimension, "ASC"),
                DimensionSort.MeasureDescending => FormatMeasureOrder(set, dimension, "DESC"),
                _ => set
            };
        }

        return set;
    }

    private string FormatMeasureOrder(string set, ReportDimension dimension, string direction)
    {
        string sortMeasure = dimension.SortByMeasure is not null
            ? (ResolveMeasure(dimension.SortByMeasure) ?? "[Measures].[Count]")
            : "[Measures].[Count]";
        return $"Order({set}, {sortMeasure}, {direction})";
    }

    // ================================================================ filtreler -> WHERE (slicer)

    private void BuildSlicerFilters(ReportDefinition definition)
    {
        foreach (ReportFilter filter in definition.Filters)
        {
            string? hierarchy = ResolveDimensionHierarchy(filter.Field);
            if (hierarchy is null)
                continue; // ölçü filtresi bellekte uygulanır

            switch (filter.Operator)
            {
                case FilterOperator.Equal when filter.Values is [{ } value]:
                    _slicerMembers.Add($"{hierarchy}.&[{EscapeMdxValue(value)}]");
                    break;

                case FilterOperator.In when filter.Values is { Count: > 0 }:
                    string members = string.Join(", ", filter.Values.Where(v => v is not null).Select(v => $"{hierarchy}.&[{EscapeMdxValue(v!)}]"));
                    _slicerMembers.Add($"{{ {members} }}");
                    break;

                case FilterOperator.Between when filter.Values is [{ } from, { } to]:
                    _slicerMembers.Add($"{hierarchy}.&[{EscapeMdxValue(from)}] : {hierarchy}.&[{EscapeMdxValue(to)}]");
                    break;

                // Diğer operatörler (Contains, IsNull vb.) OLAP slicer'da doğrudan desteklenmez; sonuç bellekte filtrelenir.
            }
        }
    }

    // ================================================================ yardımcılar

    /// <summary>MDX değer kaçışı: köşeli parantez içinde <c>]</c> ikiye katlanır.</summary>
    private static string EscapeMdxValue(object value) =>
        (value?.ToString() ?? string.Empty).Replace("]", "]]");

    /// <summary>Ad köşeli parantez içine alınır: <c>Sales</c> -> <c>[Sales]</c>.</summary>
    internal static string BracketName(string name) =>
        name.StartsWith('[') ? name : $"[{name}]";

    private static string Capitalize(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToUpperInvariant(name[0]) + name[1..];

    // ================================================================ iç tipler

    private sealed record MdxWithMember(string Name, string Expression);

    private sealed record MdxMeasureRef(string MdxName, string ReportName);
}

/// <summary>
/// OLAP küp şeması: alan adlarından MDX boyut/hiyerarşi/ölçü yollarına eşleme. <see cref="OlapMetadata"/> ile
/// sunucudan keşfedilebilir ya da elle yapılandırılabilir.
/// </summary>
public sealed class OlapCubeSchema
{
    /// <summary>Alan adı -> boyut eşlemesi (ör. <c>"category"</c> -> <c>[Product].[Category]</c>).</summary>
    public Dictionary<string, OlapDimensionMapping> DimensionMappings { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Alan adı -> ölçü eşlemesi (ör. <c>"amount"</c> -> <c>[Measures].[Amount]</c>).</summary>
    public Dictionary<string, string> MeasureMappings { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Boyut eşlemesi ekler.</summary>
    public OlapCubeSchema MapDimension(string fieldName, string hierarchy, string? level = null, string? caption = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        ArgumentException.ThrowIfNullOrWhiteSpace(hierarchy);
        DimensionMappings[fieldName] = new OlapDimensionMapping(hierarchy, level, caption);
        return this;
    }

    /// <summary>Ölçü eşlemesi ekler.</summary>
    public OlapCubeSchema MapMeasure(string fieldName, string mdxMeasure, string? caption = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fieldName);
        ArgumentException.ThrowIfNullOrWhiteSpace(mdxMeasure);
        MeasureMappings[fieldName] = mdxMeasure;
        return this;
    }
}

/// <summary>Bir raporlama alanının OLAP boyut/hiyerarşisine eşlemesi.</summary>
/// <param name="Hierarchy">MDX hiyerarşi yolu: <c>[Product].[Category]</c>.</param>
/// <param name="Level">Belirli bir düzey (boşsa hiyerarşinin tüm üyeleri): <c>[Product].[Category].[Category]</c>.</param>
/// <param name="Caption">Görünen ad (boşsa alan adı).</param>
public sealed record OlapDimensionMapping(string Hierarchy, string? Level, string? Caption);
