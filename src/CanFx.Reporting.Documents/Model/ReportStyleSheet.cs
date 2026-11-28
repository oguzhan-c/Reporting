// Model/ReportStyleSheet.cs: Stil sayfası: raporlar arasında paylaşılan adlı biçimler (.cfxstyles dosyası).
using System.Text.Json;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Stil sayfası (DevExpress'teki StyleSheet): adlı biçimler, raporlarda <see cref="ReportDocument.StyleSheet"/> ile
/// kullanılır. Dosyası JSON: <c>{ "name": "Kurumsal", "styles": { "Baslik": { "fontSize": 14, "bold": true } } }</c>.
/// </summary>
public sealed record ReportStyleSheet
{
    /// <summary>Dosya uzantısı.</summary>
    public const string Extension = ".cfxstyles";

    public string Name { get; init; } = string.Empty;

    public Dictionary<string, ReportStyle> Styles { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public static string Serialize(ReportStyleSheet sheet) => JsonSerializer.Serialize(sheet, ReportDocumentJson.Options);

    /// <exception cref="ReportDefinitionException">JSON hatalı.</exception>
    public static ReportStyleSheet Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            ReportStyleSheet sheet = JsonSerializer.Deserialize<ReportStyleSheet>(json, new JsonSerializerOptions(ReportDocumentJson.Options) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true })
                ?? throw new ReportDefinitionException(ReportText.Get("Stil sayfası boş."));
            return sheet with { Styles = new Dictionary<string, ReportStyle>(sheet.Styles, StringComparer.OrdinalIgnoreCase) };
        }
        catch (JsonException ex)
        {
            throw new ReportDefinitionException(ReportText.Format("Stil sayfası okunamadı (JSON hatalı): {0}", ex.Message), ex);
        }
    }
}
