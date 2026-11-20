using System.Text.Json;
using System.Text.Json.Nodes;

namespace CanFx.Reporting;

/// <summary>
/// Rapor tanımının JSON biçimi ve sürümleri. Tanım kaydedilirken güncel sürümle yazılır; okunurken
/// <c>schemaVersion</c>'a bakılır ve eski tanım sırayla her sürümün taşıma adımından geçirilir (Grafana'nın
/// <c>schemaVersion</c>'ı gibi). Yeni sürümle kaydedilmiş tanım eski sürümde reddedilir.
/// </summary>
/// <remarks>
/// Sürümler: 1 (0.5 ve öncesi: <c>schemaVersion</c> yok), 2 (parametreler; <c>schemaVersion</c>). Yeni bir sürüm
/// eklerken: <see cref="CurrentVersion"/>'u artır ve <see cref="Migrations"/>'a önceki sürümden taşıma adımını ekle.
/// </remarks>
public static class ReportDefinitionJson
{
    public const int CurrentVersion = 2;

    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web);

    /// <summary>Sürüm n'den n+1'e taşıma adımları (JSON üzerinde; sınıflar değişse de eski kayıt okunur).</summary>
    private static readonly SortedDictionary<int, Action<JsonObject>> Migrations = new()
    {
        // 1 → 2: yapı aynı; parametreler eklendi, sürüm alanı yazılır.
        [1] = _ => { },
    };

    public static string Serialize(ReportDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        definition.SchemaVersion = CurrentVersion;
        return JsonSerializer.Serialize(definition, Options);
    }

    /// <summary>JSON'u okur; eski sürümse güncel sürüme taşır.</summary>
    /// <exception cref="ReportDefinitionException">JSON bozuk ya da bu CanFx sürümünden yeni.</exception>
    public static ReportDefinition Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        JsonNode? node;
        try
        {
            node = JsonNode.Parse(json);
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException($"Rapor tanımı okunamadı (JSON hatalı): {ex.Message}", ex);
        }

        if (node is not JsonObject root)
            return new ReportDefinition();

        Migrate(root);
        try
        {
            return root.Deserialize<ReportDefinition>(Options) ?? new ReportDefinition();
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException($"Rapor tanımı okunamadı: {ex.Message}", ex);
        }
    }

    /// <summary>Tanımın JSON'unu güncel sürüme taşır (yerinde).</summary>
    /// <exception cref="ReportDefinitionException">Tanım bu CanFx sürümünden yeni.</exception>
    public static void Migrate(JsonObject definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        int version = VersionOf(definition);
        if (version > CurrentVersion)
            throw TooNew(version);

        for (; version < CurrentVersion; version++)
        {
            if (!Migrations.TryGetValue(version, out Action<JsonObject>? migrate))
                throw new InvalidOperationException($"Rapor tanımı {version} → {version + 1} taşıma adımı yok.");
            migrate(definition);
        }

        RemoveVersionProperties(definition);
        definition["schemaVersion"] = CurrentVersion;
    }

    internal static ReportDefinitionException TooNew(int version) =>
        new($"Rapor tanımı daha yeni bir CanFx sürümüyle kaydedilmiş (şema {version}; bu sürüm en çok {CurrentVersion} okur). CanFx.Reporting'i güncelle.");

    private static int VersionOf(JsonObject definition)
    {
        foreach ((string key, JsonNode? value) in definition)
        {
            if (string.Equals(key, "schemaVersion", StringComparison.OrdinalIgnoreCase) && value is JsonValue v && v.TryGetValue(out int version))
                return version;
        }

        return 1;
    }

    private static void RemoveVersionProperties(JsonObject definition)
    {
        foreach (string key in definition.Select(p => p.Key).Where(k => string.Equals(k, "schemaVersion", StringComparison.OrdinalIgnoreCase)).ToArray())
            definition.Remove(key);
    }
}

/// <summary>Özet fonksiyonunun türü: ara ve genel toplamların parçalardan nasıl bulunabileceği.</summary>
public enum ReportAggregateKind
{
    /// <summary>Parçaların sonucu birleşir (Sum, Count, Min, Max): veritabanında gruplanıp birleştirilebilir.</summary>
    Distributive,

    /// <summary>Sabit boyutlu ara durumdan hesaplanır (Average = Σ/n, varyans = n, Σx, Σx²): veritabanında hesaplanabilir.</summary>
    Algebraic,

    /// <summary>Tüm değerler gerekir (ortanca, yüzdelik, farklı sayısı, ilk/son): satırlar okunup bellekte hesaplanır.</summary>
    Holistic,
}

public static class ReportAggregates
{
    public static ReportAggregateKind KindOf(ReportAggregate aggregate) => aggregate switch
    {
        ReportAggregate.Sum or ReportAggregate.Count or ReportAggregate.Min or ReportAggregate.Max => ReportAggregateKind.Distributive,
        ReportAggregate.Average or ReportAggregate.StdDev or ReportAggregate.StdDevP or ReportAggregate.Var or ReportAggregate.VarP => ReportAggregateKind.Algebraic,
        _ => ReportAggregateKind.Holistic,
    };
}
