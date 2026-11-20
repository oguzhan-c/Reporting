// Service/ReportSemantics.cs: anlam katmanı: veri kaynağında adıyla tanımlı ölçüler (metrikler: "ciro", "kâr marjı").
using System.Text.RegularExpressions;

namespace CanFx.Reporting;

/// <summary>
/// Metrik: veri kaynağında bir kez tanımlanan, raporlarda adıyla kullanılan ölçü (anlam katmanı; Power BI'daki "measure",
/// dbt'deki "metric" gibi). Tanımda değerin alanı metriğin adıysa (<c>{ "field": "revenue" }</c>) ifadesi hesaplanmış alan
/// olarak eklenir, özet fonksiyonu, biçimi ve başlığı metrikten gelir; filtre ve ifadelerde <c>[revenue]</c> diye kullanılır.
/// İfade veritabanına çevrilebiliyorsa (<c>[unitPrice] * [quantity]</c>) gruplama veritabanında kalır.
/// </summary>
/// <param name="Name">Raporlarda kullanılan ad.</param>
/// <param name="Expression">Satır başına ifade.</param>
/// <param name="Aggregate">Özet fonksiyonu (raporda başka fonksiyon seçilse de bu kullanılır).</param>
public sealed record ReportMetric(string Name, string Expression, ReportAggregate Aggregate = ReportAggregate.Sum)
{
    public string? Caption { get; init; }

    public string? Format { get; init; }

    public string? Description { get; init; }

    /// <summary>Satır değerinin tipi (filtre ve ifade denetimi).</summary>
    public ReportDataType Type { get; init; } = ReportDataType.Number;
}

public static partial class ReportSemantics
{
    /// <summary>Metinde <c>[ad]</c> olarak geçen ya da değer alanı olan metrikler.</summary>
    public static IReadOnlyList<ReportMetric> Referenced(IReportDataSource source, string text)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(text);
        if (source.Metrics.Count == 0)
            return [];
        var names = new HashSet<string>(FieldReference().Matches(text).Select(m => m.Groups[1].Value.Trim()), StringComparer.OrdinalIgnoreCase);
        return source.Metrics.Where(m => names.Contains(m.Name)).ToArray();
    }

    /// <summary>
    /// Tanımın kullandığı metrikleri hesaplanmış alan olarak ekler (alanlardan önce: diğer ifadeler kullanabilsin); değeri
    /// metrik olanların özet fonksiyonu, biçimi ve başlığı metrikten. Tanımın kendisi değişmez.
    /// </summary>
    internal static ReportDefinition Expand(ReportDefinition definition, IReportDataSource source)
    {
        if (source.Metrics.Count == 0)
            return definition;

        var defined = new HashSet<string>(source.Fields.Select(f => f.Name).Concat(definition.CalculatedFields.Select(c => c.Name)), StringComparer.OrdinalIgnoreCase);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string? field in definition.Measures.Select(m => m.Field)
            .Concat(definition.Rows.Concat(definition.Columns).Select(d => d.Field))
            .Concat(definition.Filters.Select(f => f.Field)))
        {
            if (field is not null)
                used.Add(field);
        }

        string expressions = string.Join("\n", definition.CalculatedFields.Select(c => c.Expression).Append(definition.FilterExpression ?? string.Empty));
        foreach (Match match in FieldReference().Matches(expressions))
            used.Add(match.Groups[1].Value.Trim());

        List<ReportMetric> metrics = source.Metrics.Where(m => used.Contains(m.Name) && !defined.Contains(m.Name)).ToList();
        if (metrics.Count == 0)
            return definition;

        ReportDefinition expanded = definition.Copy();
        expanded.CalculatedFields = [.. metrics.Select(m => new ReportCalculatedField(m.Name, m.Expression) { Caption = m.Caption }), .. definition.CalculatedFields];
        expanded.Measures = definition.Measures.Select(measure =>
        {
            if (measure.Field is null || metrics.FirstOrDefault(m => string.Equals(m.Name, measure.Field, StringComparison.OrdinalIgnoreCase)) is not { } metric)
                return measure;
            return measure with
            {
                Name = measure.Name ?? measure.EffectiveName, // sıralama / having bu adla başvurur
                Aggregate = metric.Aggregate,
                Caption = measure.Caption ?? metric.Caption,
                Format = measure.Format ?? metric.Format,
            };
        }).ToList();
        return expanded;
    }

    [GeneratedRegex(@"\[([^\[\]]+)\]")]
    private static partial Regex FieldReference();
}
