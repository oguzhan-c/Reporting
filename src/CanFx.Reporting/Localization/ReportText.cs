// Localization/ReportText.cs: Raporlamanın kendi metinleri (hata mesajları, etiketler, fonksiyon açıklamaları) için çeviri kataloğu.
using System.Collections.Concurrent;
using System.Collections.Frozen;
using System.Globalization;
using System.Reflection;
using System.Text.Json;

namespace CanFx.Reporting;

/// <summary>
/// Raporlama paketlerinin metinleri. gettext usulü: anahtar, Türkçe kaynak metnin kendisidir
/// (<c>"'{0}' alanı yok"</c> → <c>"Field '{0}' not found"</c>); çevirisi olmayan metin Türkçe kalır.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>Gömülü diller: <c>tr</c> (kaynak) ve <c>en</c> (<c>Localization/en.json</c>).</item>
/// <item>Dil zinciri: <c>en-GB</c> → <c>en</c>; zincirde çeviri yoksa kaynak metin (CanFx.Localization'daki varsayılan <c>tr</c> ile aynı davranış).</item>
/// <item>Hata mesajları <see cref="CultureInfo.CurrentUICulture"/> dilindedir: Rider eklentisi IDE'nin dilini, web isteğin dilini
/// (<c>UseRequestLocalization</c>) verir.</item>
/// <item>Rapor içindeki etiketler (<c>(Boş)</c>, <c>Genel toplam</c>, <c>Evet</c>, <c>Sayfa 1 / 3</c>) raporun kültürüyle çevrilir
/// (<see cref="ReportEngineOptions.Culture"/>): kullanıcı İngilizce arayüzde Türkçe rapor basabilir.</item>
/// </list>
/// Uygulama yeni dil ekleyebilir ya da gömülü çevirileri ezebilir: <see cref="AddLanguage(string, IReadOnlyDictionary{string, string})"/>.
/// Dosya biçimi düz bir JSON nesnesidir (<c>{ "kaynak metin": "çeviri" }</c>); anahtarlarda nokta olabildiği için
/// CanFx.Localization'ın iç içe anahtar biçimi kullanılmaz.
/// </remarks>
public static class ReportText
{
    /// <summary>Kaynak metinlerin dili.</summary>
    public const string SourceLanguage = "tr";

    private const string ResourcePrefix = "CanFx.Reporting.Localization.";

    private static readonly ConcurrentDictionary<string, FrozenDictionary<string, string>> Languages = Load();

    /// <summary>Metni olan diller (kaynak dil dahil).</summary>
    public static IReadOnlyCollection<string> Cultures => [SourceLanguage, .. Languages.Keys.Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Metnin <paramref name="culture"/> (boşsa arayüz dili) karşılığı; çeviri yoksa kaynak metnin kendisi.</summary>
    public static string Get(string source, CultureInfo? culture = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        for (CultureInfo current = culture ?? CultureInfo.CurrentUICulture; !string.IsNullOrEmpty(current.Name); current = current.Parent)
        {
            if (string.Equals(current.Name, SourceLanguage, StringComparison.OrdinalIgnoreCase))
                return source;
            if (Languages.TryGetValue(current.Name, out FrozenDictionary<string, string>? texts) && texts.TryGetValue(source, out string? text))
                return text;
        }

        return source;
    }

    /// <summary>Çevrilmiş biçim dizesini arayüz diliyle doldurur (<c>{0}</c>, <c>{1:N0}</c> ...).</summary>
    public static string Format(string source, params object?[] args) => Format(CultureInfo.CurrentUICulture, source, args);

    /// <summary>Çevrilmiş biçim dizesini verilen kültürle doldurur. Çeviri bozuksa (yer tutucu hatası) kaynak metin kullanılır.</summary>
    public static string Format(CultureInfo culture, string source, params object?[] args)
    {
        ArgumentNullException.ThrowIfNull(culture);
        string format = Get(source, culture);
        try
        {
            return string.Format(culture, format, args);
        }
        catch (FormatException) when (!ReferenceEquals(format, source))
        {
            return string.Format(culture, source, args);
        }
    }

    /// <summary>
    /// Dil ekler ya da var olan dilin metinlerini ezer (aynı anahtar: son eklenen geçerli). Uygulama açılırken çağrılır.
    /// </summary>
    /// <param name="culture">Dil (<c>en</c>, <c>de</c>, <c>en-GB</c>).</param>
    /// <param name="texts">Kaynak metin → çeviri.</param>
    public static void AddLanguage(string culture, IReadOnlyDictionary<string, string> texts)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(culture);
        ArgumentNullException.ThrowIfNull(texts);
        string name = CultureInfo.GetCultureInfo(culture).Name;
        Languages.AddOrUpdate(
            name,
            _ => texts.ToFrozenDictionary(StringComparer.Ordinal),
            (_, existing) =>
            {
                var merged = new Dictionary<string, string>(existing, StringComparer.Ordinal);
                foreach ((string key, string value) in texts)
                    merged[key] = value;
                return merged.ToFrozenDictionary(StringComparer.Ordinal);
            });
    }

    /// <summary>Dil ekler: düz JSON nesnesi (<c>{ "kaynak metin": "çeviri" }</c>).</summary>
    /// <exception cref="JsonException">Dosya düz bir metin nesnesi değil.</exception>
    public static void AddLanguage(string culture, Stream json)
    {
        ArgumentNullException.ThrowIfNull(json);
        AddLanguage(culture, Read(json));
    }

    /// <summary>Bir dilin bütün çevirileri (testler ve eksik çeviri denetimi için).</summary>
    internal static IReadOnlyDictionary<string, string> Catalog(string culture) =>
        Languages.TryGetValue(culture, out FrozenDictionary<string, string>? texts) ? texts : FrozenDictionary<string, string>.Empty;

    private static ConcurrentDictionary<string, FrozenDictionary<string, string>> Load()
    {
        var languages = new ConcurrentDictionary<string, FrozenDictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        Assembly assembly = typeof(ReportText).Assembly;
        foreach (string resource in assembly.GetManifestResourceNames())
        {
            if (!resource.StartsWith(ResourcePrefix, StringComparison.Ordinal) || !resource.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                continue;

            string culture = resource[ResourcePrefix.Length..^".json".Length];
            using Stream stream = assembly.GetManifestResourceStream(resource)!;
            languages[CultureInfo.GetCultureInfo(culture).Name] = Read(stream).ToFrozenDictionary(StringComparer.Ordinal);
        }

        return languages;
    }

    // Düz nesne: { "kaynak": "çeviri" }. JsonDocument ile okunur (yansıma yok, AOT/trim güvenli).
    private static Dictionary<string, string> Read(Stream json)
    {
        using JsonDocument document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new JsonException("Çeviri dosyası düz bir JSON nesnesi olmalı: { \"kaynak metin\": \"çeviri\" }.");

        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.String)
                throw new JsonException($"Çeviri dosyasında '{property.Name}' metin değil.");
            texts[property.Name] = property.Value.GetString()!;
        }

        return texts;
    }
}
