// Model/ReportPageSetup.cs: görüntüleyiciden sayfa yapısı (kağıt, yön, kenar boşlukları): raporun sayfasının üstüne yazılır.
using System.Text.Json;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Sayfa yapısı (DevExpress görüntüleyicisindeki Page Setup): dolu alanlar raporun <see cref="ReportPage"/>'inin üstüne yazılır
/// (mm). Görüntüleyici parametrelerle <c>$page</c> adıyla gönderir; önbellek anahtarına ve dışa aktarmaya da girer.
/// </summary>
public sealed record ReportPageSetup
{
    public PaperSize? Size { get; init; }

    public PageOrientation? Orientation { get; init; }

    /// <summary>Özel kağıt genişliği (mm; <see cref="PaperSize.Custom"/>).</summary>
    public double? Width { get; init; }

    /// <summary>Özel kağıt yüksekliği (mm).</summary>
    public double? Height { get; init; }

    public double? MarginLeft { get; init; }

    public double? MarginTop { get; init; }

    public double? MarginRight { get; init; }

    public double? MarginBottom { get; init; }

    /// <summary>Raporun sayfası bu ayarlarla; sınır dışı değerler kırpılır (kenar 0–100 mm, kağıt 50–2000 mm).</summary>
    public ReportPage Apply(ReportPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        static double? Clamp(double? value, double min, double max) => value is { } v && double.IsFinite(v) ? Math.Clamp(v, min, max) : null;
        return page with
        {
            Size = Size ?? page.Size,
            Orientation = Orientation ?? page.Orientation,
            Width = Clamp(Width, 50, 2000) ?? page.Width,
            Height = Clamp(Height, 50, 2000) ?? page.Height,
            MarginLeft = Clamp(MarginLeft, 0, 100) ?? page.MarginLeft,
            MarginTop = Clamp(MarginTop, 0, 100) ?? page.MarginTop,
            MarginRight = Clamp(MarginRight, 0, 100) ?? page.MarginRight,
            MarginBottom = Clamp(MarginBottom, 0, 100) ?? page.MarginBottom,
        };
    }

    /// <summary>Parametre değerinden (JSON nesnesi ya da sözlük); okunamazsa <see langword="null"/>.</summary>
    internal static ReportPageSetup? From(object? value)
    {
        try
        {
            return value switch
            {
                null => null,
                ReportPageSetup setup => setup,
                JsonElement { ValueKind: JsonValueKind.Object } element => element.Deserialize<ReportPageSetup>(ReportDocumentJson.Options),
                JsonElement { ValueKind: JsonValueKind.String } text => JsonSerializer.Deserialize<ReportPageSetup>(text.GetString()!, ReportDocumentJson.Options),
                string text => JsonSerializer.Deserialize<ReportPageSetup>(text, ReportDocumentJson.Options),
                _ => null,
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
