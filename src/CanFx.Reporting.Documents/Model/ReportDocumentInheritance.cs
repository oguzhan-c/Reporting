// Model/ReportDocumentInheritance.cs: rapor kalıtımı (DevExpress'teki Inherited Report): temel raporun üstüne türeyenin değişiklikleri.
using System.Collections;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Rapor kalıtımı: <see cref="ReportDocument.BaseReport"/> verilmiş rapor temel raporun kopyasıdır, yalnızca kendisinde
/// değiştirilen değerler üstüne yazılır. Varsayılandan farklı her özellik türeyenden gelir; bantlar birleştirilir (öğeler
/// <see cref="ReportItem.Name"/>'e göre: aynı adlı öğe türeyendekiyle değişir, yeniler eklenir), adlı listeler
/// (parametreler, hesaplanmış alanlar) ada göre, sözlükler (biçimler, görüntüler, çeviriler, kural sayfası) anahtara göre
/// birleşir. Temel rapor da başka rapordan türeyebilir (en çok 10 düzey, döngü hata verir). Kalıtılan öğe silinemez,
/// gizlenebilir (<c>visible: "false"</c>).
/// </summary>
public static class ReportDocumentInheritance
{
    /// <summary>Zincirin en çok derinliği.</summary>
    public const int MaxDepth = 10;

    private static readonly ReportDocument EmptyDocument = new();
    private static readonly ReportBand EmptyBand = new();

    /// <summary>Raporun temel raporlarla birleştirilmiş hali (temel yoksa kendisi).</summary>
    /// <param name="document">Türeyen rapor.</param>
    /// <param name="find">Adıyla rapor (temel raporlar).</param>
    /// <exception cref="ReportDefinitionException">Temel rapor yok ya da zincir döngülü / çok derin.</exception>
    public static ReportDocument Resolve(ReportDocument document, Func<string, ReportDocument?> find)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(find);
        if (string.IsNullOrWhiteSpace(document.BaseReport))
            return document;

        // Zincir: türeyen → temel → temelin temeli ...
        var chain = new List<ReportDocument> { document };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (document.Name is { Length: > 0 } own)
            seen.Add(own);
        ReportDocument current = document;
        while (current.BaseReport is { Length: > 0 } baseName)
        {
            if (!seen.Add(baseName))
                throw new ReportDefinitionException(ReportText.Format("'{0}' raporu kendinden türüyor (kalıtım döngüsü).", baseName));
            if (chain.Count > MaxDepth)
                throw new ReportDefinitionException(ReportText.Format("Rapor kalıtımı çok derin (sınır {0}).", MaxDepth));
            current = find(baseName) ?? throw new ReportDefinitionException(ReportText.Format("'{0}' temel raporu yok.", baseName));
            chain.Add(current);
        }

        ReportDocument merged = Clone(chain[^1]);
        for (int i = chain.Count - 2; i >= 0; i--)
            merged = Merge(merged, chain[i]);
        merged.Name = document.Name;
        merged.BaseReport = null;
        merged.StoredVersion = document.StoredVersion;
        return merged;
    }

    /// <summary>Temel raporun kopyasına türeyenin değişiklikleri.</summary>
    public static ReportDocument Merge(ReportDocument baseDocument, ReportDocument derived)
    {
        ArgumentNullException.ThrowIfNull(baseDocument);
        ArgumentNullException.ThrowIfNull(derived);
        ReportDocument result = Clone(baseDocument);
        MergeInto(result, baseDocument, derived, EmptyDocument);
        return result;
    }

    private static ReportDocument Clone(ReportDocument document) => ReportDocumentJson.Deserialize(ReportDocumentJson.Serialize(document));

    /// <summary>Nesnenin yazılabilir özellikleri: türeyendeki değer varsayılandan farklıysa birleştirilir.</summary>
    private static void MergeInto(object result, object baseObject, object derived, object defaults)
    {
        foreach (PropertyInfo property in result.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!property.CanWrite || property.GetIndexParameters().Length > 0 || property.IsDefined(typeof(JsonIgnoreAttribute))
                || property.Name is nameof(ReportDocument.Name) or nameof(ReportDocument.BaseReport) or nameof(ReportDocument.SchemaVersion))
                continue;
            object? derivedValue = property.GetValue(derived);
            if (Same(property.PropertyType, derivedValue, property.GetValue(defaults)))
                continue; // türeyen değiştirmemiş: temelinki kalır
            property.SetValue(result, MergeValue(property.PropertyType, property.GetValue(result), property.GetValue(baseObject), derivedValue));
        }
    }

    private static object? MergeValue(Type type, object? current, object? baseValue, object? derived)
    {
        if (derived is null || current is null)
            return derived;
        if (derived is ReportBand derivedBand && current is ReportBand currentBand && baseValue is ReportBand)
            return MergeBand(currentBand, derivedBand);
        if (derived is IDictionary derivedMap && current is IDictionary currentMap)
        {
            foreach (DictionaryEntry entry in derivedMap)
                currentMap[entry.Key] = entry.Value;
            return currentMap;
        }

        if (derived is IList derivedList && current is IList currentList && Named(type) is { } name)
        {
            foreach (object? item in derivedList)
            {
                string? key = name.GetValue(item) as string;
                int index = -1;
                for (int i = 0; key is { Length: > 0 } && i < currentList.Count; i++)
                {
                    if (string.Equals(name.GetValue(currentList[i]) as string, key, StringComparison.OrdinalIgnoreCase))
                    {
                        index = i;
                        break;
                    }
                }

                if (index >= 0)
                    currentList[index] = item;
                else
                    currentList.Add(item);
            }

            return currentList;
        }

        return derived;
    }

    /// <summary>Bant: özellikler varsayılandan farklıysa türeyenden, öğeler ada göre birleşir.</summary>
    private static ReportBand MergeBand(ReportBand current, ReportBand derived)
    {
        // Kayıt (record) kopyası: init özellikleri yansımayla yazılır.
        ReportBand result = current with { };
        MergeInto(result, current, derived, EmptyBand);
        return result;
    }

    /// <summary>Liste öğesinin <c>Name</c> özelliği (adlı listeler ada göre birleşir); yoksa <see langword="null"/>.</summary>
    private static PropertyInfo? Named(Type listType)
    {
        Type? element = listType.IsGenericType ? listType.GetGenericArguments()[0] : null;
        return element?.GetProperty("Name", BindingFlags.Public | BindingFlags.Instance) is { PropertyType: var t } property && t == typeof(string) ? property : null;
    }

    private static bool Same(Type type, object? a, object? b) =>
        JsonSerializer.Serialize(a, type, ReportDocumentJson.Options) == JsonSerializer.Serialize(b, type, ReportDocumentJson.Options);
}
