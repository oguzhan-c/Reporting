// Expressions/ReportFunctions.cs: Yerleşik fonksiyonlar: imzalar (tip denetimi, tasarımcı) ve hesaplama.
using System.Globalization;

namespace CanFx.Reporting;

/// <summary>İfade dilinin yerleşik fonksiyonları: imza (tip denetimi ve tasarımcı için) ve bellekte hesaplama.</summary>
internal static class ReportFunctions
{
    private const ReportDataType N = ReportDataType.Number;
    private const ReportDataType T = ReportDataType.String;
    private const ReportDataType D = ReportDataType.Date;
    private const ReportDataType B = ReportDataType.Boolean;

    /// <param name="Name">Küçük harfli ad.</param>
    /// <param name="Min">En az argüman.</param>
    /// <param name="Max">En çok argüman (-1 sınırsız).</param>
    /// <param name="Args">Argüman tipleri (son tip kalanlar için tekrar eder; null: herhangi).</param>
    /// <param name="Returns">Dönüş tipi (null: argümanlardan).</param>
    /// <param name="Signature">Yazım.</param>
    /// <param name="Description">Açıklama.</param>
    /// <param name="Database">LinqTranslator çevirebiliyor mu.</param>
    internal sealed record BuiltIn(string Name, int Min, int Max, ReportDataType?[] Args, ReportDataType? Returns, string Signature, string Description, bool Database);

    public static readonly IReadOnlyDictionary<string, BuiltIn> All = new BuiltIn[]
    {
        new("iif", 3, -1, [], null, "Iif(koşul, değer, [koşul2, değer2, ...] değilse)", "Koşula göre değer; koşullar sırayla denenir", true),
        new("isnull", 1, 2, [null], null, "IsNull(x[, yerine])", "Tek argümanla: boş mu; iki argümanla: boşsa yerine", true),
        new("coalesce", 1, -1, [null], null, "Coalesce(a, b, ...)", "İlk boş olmayan değer", true),
        new("today", 0, 0, [], D, "Today()", "Bugün (saatsiz)", false),
        new("now", 0, 0, [], D, "Now()", "Şimdi", false),

        new("abs", 1, 1, [N], N, "Abs(sayı)", "Mutlak değer", true),
        new("round", 1, 2, [N, N], N, "Round(sayı[, basamak])", "Yuvarlama (0,5 yukarı)", true),
        new("floor", 1, 1, [N], N, "Floor(sayı)", "Aşağı yuvarlama", true),
        new("ceiling", 1, 1, [N], N, "Ceiling(sayı)", "Yukarı yuvarlama", true),
        new("power", 2, 2, [N, N], N, "Power(taban, üs)", "Üs alma", false),
        new("sqrt", 1, 1, [N], N, "Sqrt(sayı)", "Karekök (negatifte boş)", false),
        new("min", 2, 2, [N, N], N, "Min(a, b)", "Küçük olan", false),
        new("max", 2, 2, [N, N], N, "Max(a, b)", "Büyük olan", false),

        new("year", 1, 1, [D], N, "Year(tarih)", "Yıl", true),
        new("quarter", 1, 1, [D], N, "Quarter(tarih)", "Çeyrek (1-4)", true),
        new("month", 1, 1, [D], N, "Month(tarih)", "Ay (1-12)", true),
        new("day", 1, 1, [D], N, "Day(tarih)", "Ayın günü", true),
        new("hour", 1, 1, [D], N, "Hour(tarih)", "Saat (0-23)", true),
        new("dayofweek", 1, 1, [D], N, "DayOfWeek(tarih)", "Haftanın günü (Pazartesi = 1)", true),
        new("week", 1, 1, [D], N, "Week(tarih)", "ISO hafta numarası", false),
        new("date", 1, 1, [D], D, "Date(tarih)", "Saati atar", true),
        new("startofmonth", 1, 1, [D], D, "StartOfMonth(tarih)", "Ayın ilk günü", false),
        new("startofyear", 1, 1, [D], D, "StartOfYear(tarih)", "Yılın ilk günü", false),
        new("adddays", 2, 2, [D, N], D, "AddDays(tarih, gün)", "Gün ekler", false),
        new("addmonths", 2, 2, [D, N], D, "AddMonths(tarih, ay)", "Ay ekler", false),
        new("addyears", 2, 2, [D, N], D, "AddYears(tarih, yıl)", "Yıl ekler", false),
        new("datediffday", 2, 2, [D, D], N, "DateDiffDay(başlangıç, bitiş)", "Gün farkı", false),
        new("datediffmonth", 2, 2, [D, D], N, "DateDiffMonth(başlangıç, bitiş)", "Ay farkı", false),
        new("datediffyear", 2, 2, [D, D], N, "DateDiffYear(başlangıç, bitiş)", "Yıl farkı (takvim yılı)", false),

        new("len", 1, 1, [null], N, "Len(metin)", "Uzunluk", true),
        new("upper", 1, 1, [T], T, "Upper(metin)", "Büyük harf (raporun kültürüyle: i → İ)", true),
        new("lower", 1, 1, [T], T, "Lower(metin)", "Küçük harf (raporun kültürüyle: I → ı)", true),
        new("trim", 1, 1, [T], T, "Trim(metin)", "Baştaki ve sondaki boşluklar", true),
        new("substring", 2, 3, [T, N, N], T, "Substring(metin, başlangıç[, uzunluk])", "Parça (başlangıç 0'dan)", false),
        new("left", 2, 2, [T, N], T, "Left(metin, uzunluk)", "Baştan parça", false),
        new("right", 2, 2, [T, N], T, "Right(metin, uzunluk)", "Sondan parça", false),
        new("replace", 3, 3, [T, T, T], T, "Replace(metin, aranan, yeni)", "Değiştirme", false),
        new("concat", 1, -1, [null], T, "Concat(a, b, ...)", "Birleştirme", false),
        new("contains", 2, 2, [T, T], B, "Contains(metin, aranan)", "İçeriyor mu (büyük/küçük harf duyarsız)", true),
        new("startswith", 2, 2, [T, T], B, "StartsWith(metin, aranan)", "İle başlıyor mu", true),
        new("endswith", 2, 2, [T, T], B, "EndsWith(metin, aranan)", "İle bitiyor mu", true),
        new("tostr", 1, 1, [null], T, "ToStr(x)", "Metne çevirir (kültürden bağımsız)", false),
        new("format", 2, 2, [null, T], T, "Format(x, 'N2')", "Raporun kültürüyle biçimler (.NET biçim dizesi)", false),
        new("formatstring", 1, -1, [T, null], T, "FormatString('{0}, {1:N2}', a, b, ...)", "Değerleri kalıba yerleştirir (raporun kültürüyle; {0}, {1:N2} ...)", false),
    }.ToDictionary(f => f.Name, StringComparer.Ordinal);

    /// <summary>
    /// Tasarımcı için: yerleşik + uygulamanın fonksiyonları. Yazım ve açıklama arayüz dilindedir
    /// (<see cref="ReportText"/>; uygulamanın fonksiyonları da kendi çevirilerini <see cref="ReportText.AddLanguage(string, IReadOnlyDictionary{string, string})"/> ile ekleyebilir).
    /// </summary>
    public static IReadOnlyList<ReportFunctionInfo> Describe(IEnumerable<ReportFunction>? custom) =>
        All.Values
            .Select(f => new ReportFunctionInfo(Display(f.Name), ReportText.Get(f.Signature), f.Returns, ReportText.Get(f.Description), f.Database))
            .Concat((custom ?? []).Select(f => new ReportFunctionInfo(
                f.Name,
                f.Signature is null ? f.Name + "(...)" : ReportText.Get(f.Signature),
                f.ReturnType,
                f.Description is null ? string.Empty : ReportText.Get(f.Description),
                false)))
            .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string Display(string name) => All[name].Signature[..All[name].Signature.IndexOf('(', StringComparison.Ordinal)];

    // ---------------------------------------------------------------- bellekte hesaplama

    public static object? Invoke(string name, object?[] a, CultureInfo culture, ReportExpressionLimits limits)
    {
        switch (name)
        {
            case "concat":
                return Limit(string.Concat(a.Select(ToText)), limits);
            case "tostr":
                return a[0] is null ? null : ToText(a[0]);
            case "format":
                return a[0] is { } formatted ? Format(formatted, a[1] as string, culture) : null;
            case "formatstring":
                return a[0] is string pattern ? Limit(FormatPattern(pattern, a.Skip(1).ToArray(), culture), limits) : null;
            case "len":
                return a[0] is null ? null : (decimal)ToText(a[0]).Length;
            case "upper":
                return a[0] is string up ? culture.TextInfo.ToUpper(up) : null;
            case "lower":
                return a[0] is string low ? culture.TextInfo.ToLower(low) : null;
            case "trim":
                return (a[0] as string)?.Trim();
            case "substring":
                return Substring(a);
            case "left" or "right":
                if (a[0] is not string text || ReportValue.ToDecimal(a[1]) is not { } n)
                    return null;
                int length = Math.Clamp((int)n, 0, text.Length);
                return name == "left" ? text[..length] : text[^length..];
            case "replace":
                if (a[0] is not string source || a[1] is not string { Length: > 0 } find)
                    return a[0] as string;
                return Limit(source.Replace(find, a[2] as string ?? string.Empty, StringComparison.Ordinal), limits);
            case "contains":
                return a[0] is string s1 && a[1] is string p1 && culture.CompareInfo.IndexOf(s1, p1, CompareOptions.IgnoreCase) >= 0;
            case "startswith":
                return a[0] is string s2 && a[1] is string p2 && culture.CompareInfo.IsPrefix(s2, p2, CompareOptions.IgnoreCase);
            case "endswith":
                return a[0] is string s3 && a[1] is string p3 && culture.CompareInfo.IsSuffix(s3, p3, CompareOptions.IgnoreCase);
        }

        if (name is "year" or "quarter" or "month" or "day" or "hour" or "dayofweek" or "week" or "date" or "startofmonth" or "startofyear")
        {
            if (ReportValue.ToDate(a[0]) is not { } d)
                return null;
            return name switch
            {
                "year" => (decimal)d.Year,
                "quarter" => (decimal)((d.Month + 2) / 3),
                "month" => (decimal)d.Month,
                "day" => (decimal)d.Day,
                "hour" => (decimal)d.Hour,
                "dayofweek" => d.DayOfWeek == DayOfWeek.Sunday ? 7m : (decimal)(int)d.DayOfWeek,
                "week" => (decimal)ISOWeek.GetWeekOfYear(d),
                "startofmonth" => new DateTime(d.Year, d.Month, 1, 0, 0, 0, d.Kind),
                "startofyear" => new DateTime(d.Year, 1, 1, 0, 0, 0, d.Kind),
                _ => d.Date,
            };
        }

        if (name is "adddays" or "addmonths" or "addyears")
        {
            if (ReportValue.ToDate(a[0]) is not { } d || ReportValue.ToDecimal(a[1]) is not { } n)
                return null;
            try
            {
                return name switch
                {
                    "adddays" => d.AddDays((double)n),
                    "addmonths" => d.AddMonths((int)n),
                    _ => d.AddYears((int)n),
                };
            }
            catch (ArgumentOutOfRangeException)
            {
                return null; // tarih aralığının dışı
            }
        }

        if (name is "datediffday" or "datediffmonth" or "datediffyear")
        {
            if (ReportValue.ToDate(a[0]) is not { } from || ReportValue.ToDate(a[1]) is not { } to)
                return null;
            return name switch
            {
                "datediffday" => (decimal)(to.Date - from.Date).TotalDays,
                "datediffmonth" => (decimal)(((to.Year - from.Year) * 12) + to.Month - from.Month),
                _ => (decimal)(to.Year - from.Year),
            };
        }

        // sayısal
        decimal?[] n2 = a.Select(ReportValue.ToDecimal).ToArray();
        if (n2.Any(x => x is null))
            return null;

        return name switch
        {
            "abs" => Math.Abs(n2[0]!.Value),
            "round" => Math.Round(n2[0]!.Value, a.Length > 1 ? Math.Clamp((int)n2[1]!.Value, 0, 28) : 0, MidpointRounding.AwayFromZero),
            "floor" => Math.Floor(n2[0]!.Value),
            "ceiling" => Math.Ceiling(n2[0]!.Value),
            "power" => ReportValue.ToDecimal(Math.Pow((double)n2[0]!.Value, (double)n2[1]!.Value)),
            "sqrt" => n2[0] < 0 ? null : ReportValue.ToDecimal(Math.Sqrt((double)n2[0]!.Value)),
            "min" => Math.Min(n2[0]!.Value, n2[1]!.Value),
            "max" => Math.Max(n2[0]!.Value, n2[1]!.Value),
            _ => throw new InvalidOperationException(name),
        };
    }

    public static string ToText(object? value) => ReportValue.ToText(value, CultureInfo.InvariantCulture) ?? string.Empty;

    /// <summary>Metin sonucu sınırı (<see cref="ReportExpressionLimits.MaxTextLength"/>).</summary>
    public static string Limit(string text, ReportExpressionLimits limits) =>
        text.Length <= limits.MaxTextLength
            ? text
            : throw new ReportDefinitionException(ReportText.Format("İfadenin metin sonucu çok uzun ({0:N0} karakter, sınır {1:N0}).", text.Length, limits.MaxTextLength));

    /// <summary>Değeri biçimler (<c>[alan!biçim]</c>): geçersiz biçim tanım hatasıdır.</summary>
    public static string? FormatValue(object value, string? format, CultureInfo culture) => Format(ReportValue.Normalize(value)!, format, culture);

    private static string FormatPattern(string pattern, object?[] values, CultureInfo culture)
    {
        try
        {
            return string.Format(culture, pattern, values.Select(v => ReportValue.Normalize(v)).ToArray());
        }
        catch (FormatException)
        {
            throw new ReportDefinitionException(ReportText.Format("FormatString: '{0}' geçerli bir kalıp değil ya da argüman eksik.", pattern));
        }
    }

    private static string? Format(object value, string? format, CultureInfo culture)
    {
        try
        {
            return value is IFormattable formattable ? formattable.ToString(format, culture) : ToText(value);
        }
        catch (FormatException)
        {
            throw new ReportDefinitionException(ReportText.Format("Format: '{0}' geçerli bir biçim değil.", format));
        }
    }

    private static object? Substring(object?[] a)
    {
        if (a[0] is not string s || ReportValue.ToDecimal(a[1]) is not { } start)
            return null;
        int from = Math.Clamp((int)start, 0, s.Length);
        int length = a.Length > 2 && ReportValue.ToDecimal(a[2]) is { } l ? Math.Clamp((int)l, 0, s.Length - from) : s.Length - from;
        return s.Substring(from, length);
    }
}
