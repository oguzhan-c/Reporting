// Processing/DocumentScope.cs: Belgenin ifade ortamları (gruplama, görünürlük, metin).
namespace CanFx.Reporting.Documents;

/// <summary>Belgenin ifade ortamları: alanlar (hesaplanmışlar dahil), parametreler; toplama ve sayfa bilgisi açık/kapalı.</summary>
internal sealed class DocumentScope
{
    private DocumentScope(ReportExpressionScope plain, ReportExpressionScope aggregates, ReportExpressionScope full)
    {
        Plain = plain;
        Aggregates = aggregates;
        Full = full;
    }

    /// <summary>Gruplama ve sıralama: satır başına, toplama yok.</summary>
    public ReportExpressionScope Plain { get; }

    /// <summary>Bant görünürlüğü: toplama var, sayfa bilgisi yok.</summary>
    public ReportExpressionScope Aggregates { get; }

    /// <summary>Metinler: toplama ve sayfa bilgisi.</summary>
    public ReportExpressionScope Full { get; }

    /// <param name="document">Rapor.</param>
    /// <param name="fields">Alanlar: kaynak alanları (hesaplanmış alanlar burada eklenir) ya da süzülmüş verinin alanları.</param>
    /// <param name="parameters">Parametre bağlamı.</param>
    /// <param name="culture">Kültür.</param>
    /// <param name="limits">Sınırlar.</param>
    /// <param name="functions">Fonksiyonlar.</param>
    /// <param name="parent">Üst ortam (<c>[^.alan]</c>; detay raporunda ana raporunki).</param>
    public static DocumentScope Create(
        ReportDocument document,
        IReadOnlyList<ReportField> fields,
        IReadOnlyDictionary<string, ReportParameterBinding> parameters,
        System.Globalization.CultureInfo culture,
        ReportExpressionLimits limits,
        IReadOnlyDictionary<string, ReportFunction>? functions,
        ReportExpressionScope? parent = null)
    {
        var names = fields.Select(f => f.Name).ToList();
        var types = fields.Select(f => (ReportDataType?)f.Type).ToList();

        // Hesaplanmış alanlar süzülmüş veride zaten varsa tekrar eklenmez.
        foreach (ReportCalculatedField calculated in document.CalculatedFields)
        {
            if (string.IsNullOrWhiteSpace(calculated.Name) || names.Contains(calculated.Name, StringComparer.OrdinalIgnoreCase))
                continue;
            ReportDataType? type = null;
            try
            {
                type = ReportExpression.Parse(calculated.Expression, Make(false, false)).ResultType;
            }
            catch (ReportDefinitionException)
            {
                // tanım denetimi bildirir
            }

            names.Add(calculated.Name);
            types.Add(type);
        }

        return new DocumentScope(Make(false, false), Make(true, false), Make(true, true));

        ReportExpressionScope Make(bool aggregates, bool pageInfo)
        {
            ReportExpressionScope? self = null;
            self = new(name => names.FindIndex(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
            {
                FieldType = index => index >= 0 && index < types.Count ? types[index] : null,
                Parameters = parameters,
                Culture = culture,
                Limits = limits,
                Functions = functions,
                AllowAggregates = aggregates,
                AllowPageInfo = pageInfo,
                FieldItems = ReportExpressionScope.ItemsOf(fields, () => self!), // hesaplanmış alanlar koleksiyon değil
                Parent = parent,
            };
            return self;
        }
    }
}
