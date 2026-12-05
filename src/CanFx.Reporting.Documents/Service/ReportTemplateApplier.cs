// Service/ReportTemplateApplier.cs: şablonu bir veri kaynağına uygulama: otomatik eşleme ve yuva belirteçlerini alanlarla değiştirme.
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CanFx.Reporting.Documents;

/// <summary>Otomatik eşleme önerisi: yuva → alan ve eşlenemeyen yuvalar (DevExpress'teki "bindings updater" ekranı).</summary>
public sealed record ReportTemplateSuggestion(IReadOnlyDictionary<string, string> Mapping, IReadOnlyList<string> Unmapped);

public static partial class ReportTemplateApplier
{
    // [$yuva] ve [$yuva.caption]
    [GeneratedRegex(@"\[\$(?<slot>[A-Za-z0-9_]+)(?<caption>\.caption)?\]")]
    private static partial Regex TokenPattern();

    [GeneratedRegex("^[A-Za-z0-9_]+$")]
    private static partial Regex SlotNamePattern();

    /// <summary>Düzende rapor başlığı yerine geçen belirteç (yuva değildir): <c>[$$title]</c>.</summary>
    public const string TitleToken = "[$$title]";

    public static bool IsValidSlotName(string? name) => name is { Length: > 0 } && SlotNamePattern().IsMatch(name);

    /// <summary>Düzende geçen yuva adları (tanımlı olup olmadığına bakılmaz).</summary>
    public static IReadOnlyList<string> UsedSlots(ReportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var used = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        Walk(ToNode(template.Document), text =>
        {
            foreach (Match match in TokenPattern().Matches(text))
                used.Add(match.Groups["slot"].Value);
            return text;
        });
        return used.ToArray();
    }

    /// <summary>
    /// Alanları yuvalara eşler: önce ad ya da başlık ipucuyla (tam eşleşme, sonra içerme), ipucu olmayan yuva tipine uyan
    /// ilk boş alana. Bir alan en çok bir yuvaya düşer.
    /// </summary>
    public static ReportTemplateSuggestion Suggest(ReportTemplate template, IReadOnlyList<ReportField> fields)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(fields);
        var mapping = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unmapped = new List<string>();

        // İpuçlu yuvalar önce: ipucu olmayanlar kalan alanları sırayla alsın.
        foreach (ReportTemplateSlot slot in template.Slots.OrderBy(s => s.Hints.Count == 0))
        {
            ReportField? best = null;
            int bestScore = 0;
            foreach (ReportField field in fields.Where(f => !taken.Contains(f.Name) && Fits(slot, f)))
            {
                int score = slot.Hints.Count == 0 ? 1 : Score(slot, field);
                if (score > bestScore)
                {
                    best = field;
                    bestScore = score;
                }
            }

            if (best is null || (slot.Hints.Count > 0 && bestScore < 50))
            {
                unmapped.Add(slot.Name);
                continue;
            }

            mapping[slot.Name] = best.Name;
            taken.Add(best.Name);
        }

        // Yanıt şablondaki yuva sırasıyla.
        var ordered = template.Slots.Where(s => mapping.ContainsKey(s.Name)).ToDictionary(s => s.Name, s => mapping[s.Name], StringComparer.OrdinalIgnoreCase);
        return new ReportTemplateSuggestion(ordered, template.Slots.Where(s => unmapped.Contains(s.Name)).Select(s => s.Name).ToArray());
    }

    /// <summary>
    /// Şablonu veri kaynağına uygular: yuva belirteçleri eşlenen alanlarla değişir, rapor <paramref name="dataSource"/>'a
    /// bağlanır. Eşlenmemiş yuva, kaynakta olmayan alan ya da tipi uymayan alan hata verir (hepsi birlikte).
    /// </summary>
    /// <param name="template">Şablon.</param>
    /// <param name="dataSource">Veri kaynağının adı.</param>
    /// <param name="fields">Kaynağın alanları.</param>
    /// <param name="mapping">Yuva adı → alan adı.</param>
    /// <param name="name">Yeni raporun adı.</param>
    /// <param name="title">Yeni raporun başlığı; boşsa şablonunki.</param>
    /// <exception cref="ReportDefinitionException">Eşleme eksik ya da geçersiz.</exception>
    public static ReportDocument Apply(
        ReportTemplate template, string dataSource, IReadOnlyList<ReportField> fields, IReadOnlyDictionary<string, string> mapping, string name, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentException.ThrowIfNullOrWhiteSpace(dataSource);
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(mapping);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        Dictionary<string, ReportField> resolved = Resolve(template, fields, mapping);
        string? finalTitle = string.IsNullOrWhiteSpace(title) ? template.Title ?? template.Document.Title : title;

        JsonNode node = ToNode(template.Document);
        Walk(node, text => TokenPattern().Replace(text.Replace(TitleToken, finalTitle ?? name, StringComparison.Ordinal), match =>
        {
            ReportField field = resolved[match.Groups["slot"].Value];
            return match.Groups["caption"].Success ? field.Caption ?? field.Name : "[" + field.Name + "]";
        }));

        ReportDocument document = ReportDocumentJson.Deserialize(node.ToJsonString());
        document.Name = name;
        document.Title = finalTitle;
        document.DataSource = dataSource;
        document.BaseReport = null;
        return document;
    }

    private static Dictionary<string, ReportField> Resolve(ReportTemplate template, IReadOnlyList<ReportField> fields, IReadOnlyDictionary<string, string> mapping)
    {
        var errors = new List<string>();
        var resolved = new Dictionary<string, ReportField>(StringComparer.OrdinalIgnoreCase);
        var slots = template.Slots.ToDictionary(s => s.Name, StringComparer.OrdinalIgnoreCase);

        foreach (string unknown in mapping.Keys.Where(k => !slots.ContainsKey(k)))
            errors.Add(ReportText.Format("Şablonda '{0}' yuvası yok.", unknown));

        foreach (ReportTemplateSlot slot in template.Slots)
        {
            if (!mapping.TryGetValue(slot.Name, out string? fieldName) || string.IsNullOrWhiteSpace(fieldName))
            {
                errors.Add(ReportText.Format("'{0}' yuvası için alan seçilmedi.", slot.Caption ?? slot.Name));
                continue;
            }

            ReportField? field = fields.FirstOrDefault(f => string.Equals(f.Name, fieldName, StringComparison.OrdinalIgnoreCase));
            if (field is null)
                errors.Add(ReportText.Format("'{0}' yuvası için seçilen '{1}' alanı veri kaynağında yok.", slot.Caption ?? slot.Name, fieldName));
            else if (!Fits(slot, field))
                errors.Add(ReportText.Format("'{0}' yuvası {1} tipinde alan ister; '{2}' alanı {3}.", slot.Caption ?? slot.Name, slot.Type, field.Name, field.Type));
            else
                resolved[slot.Name] = field;
        }

        if (errors.Count > 0)
            throw new ReportDefinitionException(string.Join(Environment.NewLine, errors)) { Errors = errors };
        return resolved;
    }

    private static bool Fits(ReportTemplateSlot slot, ReportField field) =>
        slot.Type is not { Length: > 0 } type || (Enum.TryParse(type, true, out ReportDataType wanted) && wanted == field.Type);

    /// <summary>
    /// Alanın yuvaya uygunluğu: en iyi ipucunun puanı (ad tam 100, başlık tam 90, içerme 50) artı eşleşen her ek ipucu için 1
    /// (iki ipucuyla eşleşen "productName", yalnızca "name" içeren "categoryName"in önüne geçer).
    /// </summary>
    private static int Score(ReportTemplateSlot slot, ReportField field)
    {
        string name = Normalize(field.Name);
        string caption = Normalize(field.Caption);
        int best = 0;
        int matches = 0;
        foreach (string hint in slot.Hints.Select(Normalize).Where(h => h.Length > 0))
        {
            int score = 0;
            if (name == hint)
                score = 100;
            else if (caption == hint)
                score = 90;
            else if (hint.Length >= 3 && (name.Contains(hint, StringComparison.Ordinal) || caption.Contains(hint, StringComparison.Ordinal)))
                score = 50;
            if (score > 0)
                matches++;
            best = Math.Max(best, score);
        }

        return best == 0 ? 0 : best + matches - 1;
    }

    /// <summary>Küçük harf, harf-rakam dışı karakterler atılmış ("Order Date" ve "orderDate" aynı olur).</summary>
    private static string Normalize(string? text) =>
        text is null ? string.Empty : new string(text.Where(char.IsLetterOrDigit).ToArray()).ToLower(CultureInfo.InvariantCulture);

    private static JsonNode ToNode(ReportDocument document) =>
        JsonNode.Parse(ReportDocumentJson.Serialize(document)) ?? throw new ReportDefinitionException(ReportText.Get("Rapor dosyası boş."));

    /// <summary>Ağaçtaki her metin değerini <paramref name="transform"/>'dan geçirir (anahtarlar değişmez).</summary>
    private static void Walk(JsonNode? node, Func<string, string> transform)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (KeyValuePair<string, JsonNode?> property in obj.ToArray())
                {
                    if (property.Value is JsonValue value && value.TryGetValue(out string? text))
                        obj[property.Key] = transform(text);
                    else
                        Walk(property.Value, transform);
                }

                break;
            case JsonArray array:
                for (int i = 0; i < array.Count; i++)
                {
                    if (array[i] is JsonValue value && value.TryGetValue(out string? text))
                        array[i] = transform(text);
                    else
                        Walk(array[i], transform);
                }

                break;
        }
    }
}
