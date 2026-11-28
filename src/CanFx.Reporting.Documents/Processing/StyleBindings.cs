// Processing/StyleBindings.cs: Özellik ifadeleri (Bindings): biçim özelliklerinin satıra göre hesaplanması ve renk adları.
using System.Globalization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Öğenin, bandın, tablo satırının ya da hücresinin <c>Bindings</c> sözlüğü derlenmiş hâli (DevExpress'teki Expression
/// Bindings): her anahtar bir biçim özelliği, değeri satıra göre hesaplanan ifade. Sonuç bir <see cref="ReportStyle"/>
/// olarak döner; boş (null) sonuç o özelliği ezmez. Öncelik: ifade &gt; kural &gt; öğenin değeri &gt; adlı biçim.
/// </summary>
internal sealed class StyleBindings
{
    /// <summary>Bilinen anahtarlar (büyük/küçük harf duyarsız). <c>Fill</c> <c>Background</c> ile aynıdır.</summary>
    public static readonly string[] Keys =
    [
        "FontSize", "Bold", "Italic", "Color", "Background", "Fill", "Align", "VerticalAlign",
        "BorderWidth", "BorderColor", "BorderSides", "Padding", "FontFamily", "Style",
    ];

    private readonly (string Key, ReportExpression Expression)[] _bindings;
    private readonly IReadOnlyDictionary<string, ReportStyle> _styles;

    private StyleBindings((string, ReportExpression)[] bindings, IReadOnlyDictionary<string, ReportStyle> styles)
    {
        _bindings = bindings;
        _styles = styles;
        UsesPageInfo = bindings.Any(b => b.Item2.UsesPageInfo);
    }

    public bool UsesPageInfo { get; }

    /// <summary>Bilinen anahtarın yazımı (<c>fontsize</c> → <c>FontSize</c>); bilinmiyorsa null.</summary>
    public static string? KnownKey(string key) => Keys.FirstOrDefault(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase));

    /// <summary>İfadeleri derler; sözlük boşsa null. Bilinmeyen anahtarlar atlanır (denetim bildirir).</summary>
    public static StyleBindings? Compile(IReadOnlyDictionary<string, string>? bindings, ReportExpressionScope scope, IReadOnlyDictionary<string, ReportStyle> styles)
    {
        if (bindings is null || bindings.Count == 0)
            return null;
        var compiled = new List<(string, ReportExpression)>();
        foreach ((string key, string expression) in bindings)
        {
            if (KnownKey(key) is not { } known || string.IsNullOrWhiteSpace(expression))
                continue;
            compiled.Add((known == "Fill" ? "Background" : known, ReportExpression.Parse(expression, scope)));
        }

        return compiled.Count == 0 ? null : new StyleBindings(compiled.ToArray(), styles);
    }

    /// <summary>İfadeleri satır için hesaplar; <c>Style</c> ile seçilen adlı biçim diğer ifadelerin altında kalır.</summary>
    public ReportStyle Evaluate(object?[] row, ReportEvaluationContext context)
    {
        ReportStyle result = Empty;
        ReportStyle? named = null;
        foreach ((string key, ReportExpression expression) in _bindings)
        {
            object? value = ReportValue.Normalize(expression.Evaluate(row, context));
            if (value is null)
                continue;
            switch (key)
            {
                case "FontSize" when Number(value) is { } size && size > 0:
                    result = result with { FontSize = size };
                    break;
                case "Bold":
                    result = result with { Bold = ReportValue.IsTrue(value) };
                    break;
                case "Italic":
                    result = result with { Italic = ReportValue.IsTrue(value) };
                    break;
                case "Color" when ReportColor.Normalize(value as string) is { } color:
                    result = result with { Color = color };
                    break;
                case "Background" when ReportColor.Normalize(value as string) is { } background:
                    result = result with { Background = background };
                    break;
                case "BorderColor" when ReportColor.Normalize(value as string) is { } border:
                    result = result with { BorderColor = border };
                    break;
                case "Align" when value is string text && Enum.TryParse(text.Trim(), ignoreCase: true, out TextAlign align) && Enum.IsDefined(align):
                    result = result with { Align = align };
                    break;
                case "VerticalAlign" when value is string text && Enum.TryParse(text.Trim(), ignoreCase: true, out VerticalAlign vertical) && Enum.IsDefined(vertical):
                    result = result with { VerticalAlign = vertical };
                    break;
                case "BorderWidth" when Number(value) is { } width && width >= 0:
                    result = result with { BorderWidth = width };
                    break;
                case "Padding" when Number(value) is { } padding && padding >= 0:
                    result = result with { Padding = padding };
                    break;
                case "BorderSides" when value is string sides && sides.Length > 0:
                    result = result with { BorderSides = sides };
                    break;
                case "FontFamily" when value is string family && family.Length > 0:
                    result = result with { FontFamily = family };
                    break;
                case "Style" when value is string name && _styles.TryGetValue(name, out ReportStyle? style):
                    named = style;
                    break;
            }
        }

        return named is null ? result : Overlay(result, named);
    }

    /// <summary>Üstteki biçimin dolu değerleri alttakinin önüne geçer.</summary>
    public static ReportStyle Overlay(ReportStyle top, ReportStyle bottom) => new()
    {
        FontSize = top.FontSize ?? bottom.FontSize,
        Bold = top.Bold ?? bottom.Bold,
        Italic = top.Italic ?? bottom.Italic,
        Color = top.Color ?? bottom.Color,
        Background = top.Background ?? bottom.Background,
        Align = top.Align ?? bottom.Align,
        VerticalAlign = top.VerticalAlign ?? bottom.VerticalAlign,
        BorderWidth = top.BorderWidth ?? bottom.BorderWidth,
        BorderColor = top.BorderColor ?? bottom.BorderColor,
        BorderSides = top.BorderSides ?? bottom.BorderSides,
        Padding = top.Padding ?? bottom.Padding,
        FontFamily = top.FontFamily ?? bottom.FontFamily,
        Visible = top.Visible ?? bottom.Visible,
    };

    public static readonly ReportStyle Empty = new();

    private static double? Number(object value) => ReportValue.ToDecimal(value) is { } d ? (double)d : null;
}

/// <summary>Biçimlendirme kuralları ve tek/çift satır biçimleri.</summary>
internal static class StyleRules
{
    /// <summary>
    /// Kuralları derler; koşulu boş ya da biçimi (ve görünürlüğü) olmayan kural atlanır (denetim bildirir). Kuralın
    /// <see cref="FormattingRule.Visible"/>'ı biçimin görünürlüğünün önüne geçer.
    /// </summary>
    public static (ReportExpression Condition, ReportStyle Style)[] Compile(
        IEnumerable<FormattingRule>? rules, ReportExpressionScope scope, IReadOnlyDictionary<string, ReportStyle> styles) =>
        (rules ?? [])
            .Where(r => !string.IsNullOrWhiteSpace(r.Condition) && (styles.ContainsKey(r.Style) || (string.IsNullOrEmpty(r.Style) && r.Visible is not null)))
            .Select(r =>
            {
                ReportStyle style = styles.GetValueOrDefault(r.Style) ?? StyleBindings.Empty;
                return (ReportExpression.Parse(r.Condition, scope), r.Visible is { } visible ? style with { Visible = visible } : style);
            })
            .ToArray();

    /// <summary>Koşulu tutan kuralların biçimleri birleşik (sonraki kural öncekini ezer); kural yoksa boş biçim.</summary>
    public static ReportStyle Match((ReportExpression Condition, ReportStyle Style)[] rules, object?[] row, ReportEvaluationContext context)
    {
        ReportStyle merged = StyleBindings.Empty;
        foreach ((ReportExpression condition, ReportStyle style) in rules)
        {
            if (ReportValue.IsTrue(condition.Evaluate(row, context)))
                merged = StyleBindings.Overlay(style, merged);
        }

        return merged;
    }

    public static bool UsesPageInfo((ReportExpression Condition, ReportStyle Style)[] rules) => rules.Any(r => r.Condition.UsesPageInfo);

    /// <summary>Adlı biçim; ad boşsa ya da yoksa null.</summary>
    public static ReportStyle? Named(string? name, IReadOnlyDictionary<string, ReportStyle> styles) =>
        name is { Length: > 0 } && styles.TryGetValue(name, out ReportStyle? style) ? style : null;

    /// <summary>Satır sırasına (1'den) göre tek ya da çift biçim; sıra yoksa (0) null.</summary>
    public static ReportStyle? Parity(ReportStyle? odd, ReportStyle? even, int rowNumber) =>
        rowNumber <= 0 ? null : rowNumber % 2 == 1 ? odd : even;
}

/// <summary>Renk değerleri: <c>#RRGGBB</c>, <c>#RGB</c>, <c>rgb(r, g, b)</c> ve CSS renk adları (<c>Red</c>, <c>LightGray</c>).</summary>
public static class ReportColor
{
    /// <summary>Rengi <c>#RRGGBB</c> biçimine çevirir; tanınmıyorsa null.</summary>
    public static string? Normalize(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        string text = value.Trim();
        if (text[0] == '#')
        {
            string hex = text[1..];
            if (hex.Length == 3)
                hex = string.Concat(hex.Select(c => new string(c, 2)));
            return hex.Length == 6 && int.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _) ? "#" + hex.ToUpperInvariant() : null;
        }

        if (text.StartsWith("rgb(", StringComparison.OrdinalIgnoreCase) && text.EndsWith(')'))
        {
            string[] parts = text[4..^1].Split(',', StringSplitOptions.TrimEntries);
            if (parts.Length != 3)
                return null;
            var channels = new int[3];
            for (int i = 0; i < 3; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out channels[i]) || channels[i] is < 0 or > 255)
                    return null;
            }

            return $"#{channels[0]:X2}{channels[1]:X2}{channels[2]:X2}";
        }

        return Named.TryGetValue(text, out string? hexName) ? hexName : null;
    }

    private static readonly Dictionary<string, string> Named = new(StringComparer.OrdinalIgnoreCase)
    {
        ["AliceBlue"] = "#F0F8FF", ["AntiqueWhite"] = "#FAEBD7", ["Aqua"] = "#00FFFF", ["Aquamarine"] = "#7FFFD4",
        ["Azure"] = "#F0FFFF", ["Beige"] = "#F5F5DC", ["Bisque"] = "#FFE4C4", ["Black"] = "#000000",
        ["BlanchedAlmond"] = "#FFEBCD", ["Blue"] = "#0000FF", ["BlueViolet"] = "#8A2BE2", ["Brown"] = "#A52A2A",
        ["BurlyWood"] = "#DEB887", ["CadetBlue"] = "#5F9EA0", ["Chartreuse"] = "#7FFF00", ["Chocolate"] = "#D2691E",
        ["Coral"] = "#FF7F50", ["CornflowerBlue"] = "#6495ED", ["Cornsilk"] = "#FFF8DC", ["Crimson"] = "#DC143C",
        ["Cyan"] = "#00FFFF", ["DarkBlue"] = "#00008B", ["DarkCyan"] = "#008B8B", ["DarkGoldenrod"] = "#B8860B",
        ["DarkGray"] = "#A9A9A9", ["DarkGrey"] = "#A9A9A9", ["DarkGreen"] = "#006400", ["DarkKhaki"] = "#BDB76B",
        ["DarkMagenta"] = "#8B008B", ["DarkOliveGreen"] = "#556B2F", ["DarkOrange"] = "#FF8C00", ["DarkOrchid"] = "#9932CC",
        ["DarkRed"] = "#8B0000", ["DarkSalmon"] = "#E9967A", ["DarkSeaGreen"] = "#8FBC8F", ["DarkSlateBlue"] = "#483D8B",
        ["DarkSlateGray"] = "#2F4F4F", ["DarkTurquoise"] = "#00CED1", ["DarkViolet"] = "#9400D3", ["DeepPink"] = "#FF1493",
        ["DeepSkyBlue"] = "#00BFFF", ["DimGray"] = "#696969", ["DodgerBlue"] = "#1E90FF", ["Firebrick"] = "#B22222",
        ["FloralWhite"] = "#FFFAF0", ["ForestGreen"] = "#228B22", ["Fuchsia"] = "#FF00FF", ["Gainsboro"] = "#DCDCDC",
        ["GhostWhite"] = "#F8F8FF", ["Gold"] = "#FFD700", ["Goldenrod"] = "#DAA520", ["Gray"] = "#808080",
        ["Grey"] = "#808080", ["Green"] = "#008000", ["GreenYellow"] = "#ADFF2F", ["Honeydew"] = "#F0FFF0",
        ["HotPink"] = "#FF69B4", ["IndianRed"] = "#CD5C5C", ["Indigo"] = "#4B0082", ["Ivory"] = "#FFFFF0",
        ["Khaki"] = "#F0E68C", ["Lavender"] = "#E6E6FA", ["LavenderBlush"] = "#FFF0F5", ["LawnGreen"] = "#7CFC00",
        ["LemonChiffon"] = "#FFFACD", ["LightBlue"] = "#ADD8E6", ["LightCoral"] = "#F08080", ["LightCyan"] = "#E0FFFF",
        ["LightGoldenrodYellow"] = "#FAFAD2", ["LightGray"] = "#D3D3D3", ["LightGrey"] = "#D3D3D3", ["LightGreen"] = "#90EE90",
        ["LightPink"] = "#FFB6C1", ["LightSalmon"] = "#FFA07A", ["LightSeaGreen"] = "#20B2AA", ["LightSkyBlue"] = "#87CEFA",
        ["LightSlateGray"] = "#778899", ["LightSteelBlue"] = "#B0C4DE", ["LightYellow"] = "#FFFFE0", ["Lime"] = "#00FF00",
        ["LimeGreen"] = "#32CD32", ["Linen"] = "#FAF0E6", ["Magenta"] = "#FF00FF", ["Maroon"] = "#800000",
        ["MediumAquamarine"] = "#66CDAA", ["MediumBlue"] = "#0000CD", ["MediumOrchid"] = "#BA55D3", ["MediumPurple"] = "#9370DB",
        ["MediumSeaGreen"] = "#3CB371", ["MediumSlateBlue"] = "#7B68EE", ["MediumSpringGreen"] = "#00FA9A", ["MediumTurquoise"] = "#48D1CC",
        ["MediumVioletRed"] = "#C71585", ["MidnightBlue"] = "#191970", ["MintCream"] = "#F5FFFA", ["MistyRose"] = "#FFE4E1",
        ["Moccasin"] = "#FFE4B5", ["NavajoWhite"] = "#FFDEAD", ["Navy"] = "#000080", ["OldLace"] = "#FDF5E6",
        ["Olive"] = "#808000", ["OliveDrab"] = "#6B8E23", ["Orange"] = "#FFA500", ["OrangeRed"] = "#FF4500",
        ["Orchid"] = "#DA70D6", ["PaleGoldenrod"] = "#EEE8AA", ["PaleGreen"] = "#98FB98", ["PaleTurquoise"] = "#AFEEEE",
        ["PaleVioletRed"] = "#DB7093", ["PapayaWhip"] = "#FFEFD5", ["PeachPuff"] = "#FFDAB9", ["Peru"] = "#CD853F",
        ["Pink"] = "#FFC0CB", ["Plum"] = "#DDA0DD", ["PowderBlue"] = "#B0E0E6", ["Purple"] = "#800080",
        ["RebeccaPurple"] = "#663399", ["Red"] = "#FF0000", ["RosyBrown"] = "#BC8F8F", ["RoyalBlue"] = "#4169E1",
        ["SaddleBrown"] = "#8B4513", ["Salmon"] = "#FA8072", ["SandyBrown"] = "#F4A460", ["SeaGreen"] = "#2E8B57",
        ["SeaShell"] = "#FFF5EE", ["Sienna"] = "#A0522D", ["Silver"] = "#C0C0C0", ["SkyBlue"] = "#87CEEB",
        ["SlateBlue"] = "#6A5ACD", ["SlateGray"] = "#708090", ["Snow"] = "#FFFAFA", ["SpringGreen"] = "#00FF7F",
        ["SteelBlue"] = "#4682B4", ["Tan"] = "#D2B48C", ["Teal"] = "#008080", ["Thistle"] = "#D8BFD8",
        ["Tomato"] = "#FF6347", ["Turquoise"] = "#40E0D0", ["Violet"] = "#EE82EE", ["Wheat"] = "#F5DEB3",
        ["White"] = "#FFFFFF", ["WhiteSmoke"] = "#F5F5F5", ["Yellow"] = "#FFFF00", ["YellowGreen"] = "#9ACD32",
    };
}
