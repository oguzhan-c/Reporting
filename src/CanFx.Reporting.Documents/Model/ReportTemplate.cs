// Model/ReportTemplate.cs: rapor şablonu (DevExpress'teki Report Gallery): veri kaynağından bağımsız düzen + adlı veri yuvaları.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Şablonun adlı bir veri yuvası: düzen alan adı yerine <c>[$yuva]</c> yazar, şablon bir veri kaynağına uygulanırken
/// yuva o kaynağın bir alanına eşlenir. <c>[$yuva.caption]</c> eşlenen alanın başlığını verir (sütun başlıkları için).
/// </summary>
/// <param name="Name">Yuvanın adı (harf, rakam, alt çizgi): düzende <c>[$ad]</c>.</param>
public sealed record ReportTemplateSlot(string Name)
{
    /// <summary>Kullanıcıya gösterilen ad ("Tutar alanı").</summary>
    public string? Caption { get; init; }

    public string? Description { get; init; }

    /// <summary>İstenen veri tipi: <c>String</c>, <c>Number</c>, <c>Date</c>, <c>Boolean</c>; boşsa her tip olur.</summary>
    public string? Type { get; init; }

    /// <summary>
    /// Otomatik eşlemede aranacak alan adı ya da başlık ipuçları ("amount", "tutar"). İpucu olmayan yuva, tipine uyan
    /// ilk boş alana eşlenir (liste sütunları gibi).
    /// </summary>
    public List<string> Hints { get; init; } = [];
}

/// <summary>
/// Rapor şablonu: <see cref="Document"/> normal bir rapor tanımıdır, yalnızca alanlar yerine yuva belirteçleri
/// (<c>[$tutar]</c>) taşır ve <see cref="ReportDocument.DataSource"/> boştur. <see cref="ReportTemplateApplier.Apply"/>
/// şablondan bağımsız, normal bir rapor üretir (kalıtımdan farkı: kopya, şablonu sonradan izlemez).
/// </summary>
public sealed class ReportTemplate
{
    public string Name { get; set; } = string.Empty;

    public string? Title { get; set; }

    public string? Description { get; set; }

    /// <summary>Galeri grubu ("Liste", "Belge").</summary>
    public string? Category { get; set; }

    public List<ReportTemplateSlot> Slots { get; set; } = [];

    public ReportDocument Document { get; set; } = new();

    /// <summary>Kitaplıkla gelen (gömülü) şablon: kullanıcı değiştiremez ve silemez, yalnızca aynı adlı kendi şablonuyla örtebilir.</summary>
    [JsonIgnore]
    public bool BuiltIn { get; set; }
}

/// <summary><c>.cfxtemplate</c> dosya biçimi.</summary>
public static class ReportTemplateJson
{
    public const string Extension = ".cfxtemplate";

    public static string Serialize(ReportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return JsonSerializer.Serialize(template, ReportDocumentJson.Options);
    }

    /// <exception cref="ReportDefinitionException">JSON okunamadı ya da şablon tutarsız.</exception>
    public static ReportTemplate Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        ReportTemplate template;
        try
        {
            JsonNode? node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            template = node?.Deserialize<ReportTemplate>(ReportDocumentJson.Options) ?? throw new ReportDefinitionException(ReportText.Get("Şablon dosyası boş."));
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException(ReportText.Format("Şablon dosyası okunamadı: {0}", ex.Message), ex);
        }

        EnsureConsistent(template);
        return template;
    }

    /// <summary>Yuva adları geçerli ve tekil mi; düzende tanımsız yuva belirteci var mı.</summary>
    public static void EnsureConsistent(ReportTemplate template)
    {
        ArgumentNullException.ThrowIfNull(template);
        var errors = new List<string>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (ReportTemplateSlot slot in template.Slots)
        {
            if (!ReportTemplateApplier.IsValidSlotName(slot.Name))
                errors.Add(ReportText.Format("Yuva adı geçersiz: '{0}' (harf, rakam ve alt çizgi).", slot.Name));
            else if (!names.Add(slot.Name))
                errors.Add(ReportText.Format("'{0}' yuvası iki kez tanımlı.", slot.Name));
            if (slot.Type is { Length: > 0 } type && !Enum.TryParse<ReportDataType>(type, true, out _))
                errors.Add(ReportText.Format("'{0}' yuvasının tipi geçersiz: '{1}' (String, Number, Date, Boolean).", slot.Name, type));
        }

        foreach (string used in ReportTemplateApplier.UsedSlots(template))
        {
            if (!names.Contains(used))
                errors.Add(ReportText.Format("Düzende tanımsız yuva kullanılmış: '{0}'.", used));
        }

        if (errors.Count > 0)
            throw new ReportDefinitionException(string.Join(Environment.NewLine, errors)) { Errors = errors };
    }
}
