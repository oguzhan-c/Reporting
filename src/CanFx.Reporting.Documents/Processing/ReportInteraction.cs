// Processing/ReportInteraction.cs: Görüntüleyicinin durumu: etkileşimli sıralama ($sort) ve açılan / kapanan gruplar ($expand).
using System.Text.Json;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Görüntüleyiciden gelen etkileşim durumu: parametrelerle birlikte özel adlarla taşınır (raporun parametresi sayılmaz).
/// <c>$sort</c>: <see cref="TextItem.SortField"/> ifadelerinden biri (başında <c>-</c> azalan); <c>$expand</c>: durumu
/// varsayılanın tersine çevrilmiş grupların anahtarları (<see cref="ReportBand.DrillDownControl"/>).
/// </summary>
internal sealed record ReportInteraction(string? Sort, bool Descending, IReadOnlySet<string> Toggled)
{
    public const string SortKey = "$sort";
    public const string ExpandKey = "$expand";
    public const string PageKey = "$page";

    /// <summary>Görüntüleyicinin sayfa yapısı (<c>$page</c>).</summary>
    public ReportPageSetup? Page { get; init; }

    public static readonly ReportInteraction None = new(null, false, new HashSet<string>());

    /// <summary>Parametrelerden etkileşim anahtarlarını ayırır.</summary>
    public static (IReadOnlyDictionary<string, object?>? Parameters, ReportInteraction Interaction) Split(IReadOnlyDictionary<string, object?>? parameters)
    {
        if (parameters is null || !parameters.Keys.Any(k => k.StartsWith('$')))
            return (parameters, None);
        var rest = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        string? sort = null;
        var toggled = new HashSet<string>(StringComparer.Ordinal);
        ReportPageSetup? page = null;
        foreach ((string key, object? value) in parameters)
        {
            if (string.Equals(key, PageKey, StringComparison.OrdinalIgnoreCase))
                page = ReportPageSetup.From(value);
            else if (string.Equals(key, SortKey, StringComparison.OrdinalIgnoreCase))
                sort = Texts(value).FirstOrDefault();
            else if (string.Equals(key, ExpandKey, StringComparison.OrdinalIgnoreCase))
                toggled.UnionWith(Texts(value));
            else if (!key.StartsWith('$'))
                rest[key] = value;
        }

        bool descending = sort is { Length: > 1 } && sort[0] == '-';
        return (rest, new ReportInteraction(descending ? sort![1..] : string.IsNullOrWhiteSpace(sort) ? null : sort, descending, toggled) { Page = page });
    }

    private static IEnumerable<string> Texts(object? value) => value switch
    {
        null => [],
        string text => [text],
        JsonElement { ValueKind: JsonValueKind.String } element => [element.GetString()!],
        JsonElement { ValueKind: JsonValueKind.Array } array => array.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!),
        IEnumerable<object?> list => list.OfType<string>(), // string[] / List<string> de buraya düşer (kovaryans)
        _ => [],
    };

    /// <summary>
    /// Sıralama: istenen ifade raporda bir <see cref="TextItem.SortField"/> ise detay sıralaması onunla değiştirilmiş kopya
    /// (başka ifadeler yok sayılır).
    /// </summary>
    public ReportDocument ApplySort(ReportDocument document)
    {
        document = ApplyPage(document);
        if (Sort is null)
            return document;
        string? allowed = SortFields(document).FirstOrDefault(f => string.Equals(f.Trim(), Sort.Trim(), StringComparison.OrdinalIgnoreCase));
        if (allowed is null)
            return document;
        ReportDocument copy = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));
        copy.StoredVersion = document.StoredVersion;
        copy.Sort = [new ReportSortKey(allowed) { Descending = Descending }];
        return copy;
    }

    /// <summary>Sayfa yapısı varsa sayfası değiştirilmiş kopya.</summary>
    private ReportDocument ApplyPage(ReportDocument document)
    {
        if (Page is null)
            return document;
        ReportDocument copy = ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));
        copy.StoredVersion = document.StoredVersion;
        copy.Page = Page.Apply(document.Page);
        return copy;
    }

    /// <summary>Raporun etkileşimli sıralama ifadeleri.</summary>
    public static IEnumerable<string> SortFields(ReportDocument document) =>
        document.Bands.SelectMany(b => ReportItems.Flatten(b.Band.Items)).Select(e => e.Item).OfType<TextItem>()
            .Select(t => t.SortField).OfType<string>().Where(f => f.Length > 0);

    /// <summary>Başlığın bağlantısı: tıklanınca bu ifadeyle (etkinse ters yönde) sıralanır.</summary>
    public string SortLink(string field)
    {
        bool active = Sort is not null && string.Equals(Sort.Trim(), field.Trim(), StringComparison.OrdinalIgnoreCase);
        return "sort:" + Uri.EscapeDataString(active && !Descending ? "-" + field : field);
    }

    /// <summary>Grup açık mı: varsayılan (<paramref name="expandedByDefault"/>) anahtar listedeyse tersine döner.</summary>
    public bool Expanded(string key, bool expandedByDefault) => Toggled.Contains(key) ? !expandedByDefault : expandedByDefault;
}
