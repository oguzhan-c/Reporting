// Localization/ReportDocumentLocalization.cs: Raporun içerik çevirisi: aynı .cfxreport'u başka dilde basmak (FastReport'taki "Localization" gibi).
using System.Globalization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Raporun içindeki metinlerin çevirisi. Çeviriler rapor dosyasında durur (<see cref="ReportDocument.Translations"/>):
/// dil → (rapordaki metin → çeviri). Anahtar metnin kendisidir; metin öğelerinde şablonun tamamı
/// (<c>"Toplam: {Sum([tutar])}"</c> → <c>"Total: {Sum([tutar])}"</c>), böylece çeviride ifadelerin yeri değişebilir.
/// </summary>
/// <remarks>
/// Çevrilenler: başlık, metin öğeleri, tablo hücreleri, Matrix başlıkları (grup ve değer adları), parametrelerin adı (Caption), açıklaması ve
/// sabit seçeneklerinin adları.
/// Sayı ve tarih biçimleri, ay/gün adları ve hazır etiketler (<c>(Boş)</c>, <c>Evet</c>) basılan dilin kültürüyle gelir.
/// </remarks>
public static class ReportDocumentLocalization
{
    /// <summary>
    /// Raporun basılacağı kültür: verilen kültür, yoksa raporun kültürü (<see cref="ReportDocument.Culture"/>), yoksa
    /// <paramref name="fallback"/>.
    /// </summary>
    public static CultureInfo CultureOf(ReportDocument document, CultureInfo? culture, CultureInfo fallback)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(fallback);
        if (culture is not null)
            return culture;
        return string.IsNullOrWhiteSpace(document.Culture) ? fallback : CultureInfo.GetCultureInfo(document.Culture);
    }

    /// <summary>Metnin <paramref name="culture"/> dilindeki karşılığı (<c>en-GB</c> → <c>en</c>); çeviri yoksa metnin kendisi.</summary>
    public static string Translate(this ReportDocument document, string text, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(culture);
        if (document.Translations.Count == 0)
            return text;

        for (CultureInfo current = culture; !string.IsNullOrEmpty(current.Name); current = current.Parent)
        {
            if (Language(document, current.Name) is { } texts && texts.TryGetValue(text, out string? translated))
                return translated;
        }

        return text;
    }

    // JSON'dan okunan sözlük büyük/küçük harf duyarlı olabilir ("EN" / "en").
    private static Dictionary<string, string>? Language(ReportDocument document, string culture)
    {
        if (document.Translations.TryGetValue(culture, out Dictionary<string, string>? texts))
            return texts;
        foreach ((string key, Dictionary<string, string> value) in document.Translations)
        {
            if (string.Equals(key, culture, StringComparison.OrdinalIgnoreCase))
                return value;
        }

        return null;
    }

    /// <summary>
    /// Raporun <paramref name="culture"/> dilindeki kopyası: çevrilebilir metinler değiştirilmiş, <see cref="ReportDocument.Culture"/>
    /// bu kültür. Çeviri yoksa raporun kendisi döner. Parametre formu (Rider önizlemesi, web) bu kopyanın parametrelerini gösterir.
    /// </summary>
    public static ReportDocument Localize(this ReportDocument document, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(culture);
        if (document.Translations.Count == 0)
            return document;

        string T(string text) => document.Translate(text, culture);
        string? Tn(string? text) => text is null ? null : T(text);
        ReportBand? Band(ReportBand? band) => band is null
            ? null
            : band with { Items = band.Items.Select(Item).ToList() };
        ReportItem Item(ReportItem item) => item switch
        {
            TextItem t => t with { Text = T(t.Text) },
            RichTextItem r => r with { Text = T(r.Text) },
            TableItem t => t with
            {
                Rows = t.Rows.Select(r => r with { Cells = r.Cells.Select(c => c with { Text = T(c.Text) }).ToList() }).ToList(),
            },
            MatrixItem m => m with
            {
                Rows = m.Rows.Select(d => d with { Caption = Tn(d.Caption) }).ToList(),
                Columns = m.Columns.Select(d => d with { Caption = Tn(d.Caption) }).ToList(),
                Measures = m.Measures.Select(v => v with { Caption = Tn(v.Caption) }).ToList(),
            },
            ChartItem c => c with
            {
                Title = Tn(c.Title),
                Series = c.Series.Select(s => s with { Caption = Tn(s.Caption) }).ToList(),
            },
            CheckBoxItem b when b.Text is not null => b with { Text = T(b.Text) },
            PanelItem p => p with { Items = p.Items.Select(Item).ToList() },
            _ => item,
        };

        return new ReportDocument
        {
            SchemaVersion = document.SchemaVersion,
            Name = document.Name,
            Title = Tn(document.Title),
            Font = document.Font,
            Culture = culture.Name,
            DataSource = document.DataSource,
            Parameters = document.Parameters.Select(p => p with
            {
                Caption = Tn(p.Caption),
                Description = Tn(p.Description),
                Options = p.Options.Select(o => o.Label is null ? o : o with { Label = T(o.Label) }).ToList(),
            }).ToList(),
            CalculatedFields = document.CalculatedFields,
            Filters = document.Filters,
            FilterExpression = document.FilterExpression,
            Sort = document.Sort,
            Page = document.Page,
            Styles = document.Styles,
            Images = document.Images,
            DetailReports = document.DetailReports,
            ReportHeader = Band(document.ReportHeader),
            PageHeader = Band(document.PageHeader),
            Groups = document.Groups.Select(g => g with { Header = Band(g.Header), Footer = Band(g.Footer) }).ToList(),
            Detail = Band(document.Detail),
            ReportFooter = Band(document.ReportFooter),
            PageFooter = Band(document.PageFooter),
            NoData = Band(document.NoData),
            Translations = document.Translations,
        };
    }

    /// <summary>
    /// Çevrilebilir metinler (tasarımcının çeviri tablosu ve <c>canfxgen report translations</c> için): başlık, metin öğeleri,
    /// parametre adları, açıklamaları ve seçenek adları; tekrarsız, rapordaki sırayla.
    /// </summary>
    public static IReadOnlyList<string> TranslatableTexts(this ReportDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var texts = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        void Add(string? text)
        {
            if (!string.IsNullOrWhiteSpace(text) && seen.Add(text))
                texts.Add(text);
        }

        Add(document.Title);
        foreach (ReportParameter parameter in document.Parameters)
        {
            Add(parameter.Caption);
            Add(parameter.Description);
            foreach (ReportParameterOption option in parameter.Options)
                Add(option.Label);
        }

        foreach ((_, ReportBand band) in document.Bands)
        {
            foreach ((_, ReportItem item) in ReportItems.Flatten(band.Items))
            {
                if (item is CheckBoxItem { Text: { } label } && TextTemplate.HasLiteralText(label))
                    Add(label);
                if (item is TextItem text && TextTemplate.HasLiteralText(text.Text))
                    Add(text.Text);
                if (item is RichTextItem { IsLiteralRtf: false } rich && TextTemplate.HasLiteralText(rich.Text))
                    Add(rich.Text);
                if (item is TableItem table)
                {
                    foreach (TableCell cell in table.Rows.SelectMany(r => r.Cells).Where(c => TextTemplate.HasLiteralText(c.Text)))
                        Add(cell.Text);
                }
                if (item is MatrixItem matrix)
                {
                    foreach (string? caption in matrix.Rows.Select(d => d.Caption).Concat(matrix.Columns.Select(d => d.Caption)).Concat(matrix.Measures.Select(v => v.Caption)))
                        Add(caption);
                }

                if (item is ChartItem chart)
                {
                    Add(chart.Title);
                    foreach (ChartSeries series in chart.Series)
                        Add(series.Caption);
                }
            }
        }

        return texts;
    }
}
