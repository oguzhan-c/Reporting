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

        new("minute", 1, 1, [D], N, "Minute(tarih)", "Dakika (0-59)", false),
        new("second", 1, 1, [D], N, "Second(tarih)", "Saniye (0-59)", false),
        new("addhours", 2, 2, [D, N], D, "AddHours(tarih, saat)", "Saat ekler", false),
        new("addminutes", 2, 2, [D, N], D, "AddMinutes(tarih, dakika)", "Dakika ekler", false),
        new("addseconds", 2, 2, [D, N], D, "AddSeconds(tarih, saniye)", "Saniye ekler", false),
        new("addmilliseconds", 2, 2, [D, N], D, "AddMilliseconds(tarih, milisaniye)", "Milisaniye ekler", false),
        new("addticks", 2, 2, [D, N], D, "AddTicks(tarih, tik)", "Tik (100 ns) ekler", false),
        new("datediffhour", 2, 2, [D, D], N, "DateDiffHour(başlangıç, bitiş)", "Saat farkı", false),
        new("datediffminute", 2, 2, [D, D], N, "DateDiffMinute(başlangıç, bitiş)", "Dakika farkı", false),

        new("istoday", 1, 1, [D], B, "IsToday(tarih)", "Bugün mü", false),
        new("isyesterday", 1, 1, [D], B, "IsYesterday(tarih)", "Dün mü", false),
        new("istomorrow", 1, 1, [D], B, "IsTomorrow(tarih)", "Yarın mı", false),
        new("isthisweek", 1, 1, [D], B, "IsThisWeek(tarih)", "Bu hafta mı (hafta kültürün ilk gününden)", false),
        new("islastweek", 1, 1, [D], B, "IsLastWeek(tarih)", "Geçen hafta mı", false),
        new("isnextweek", 1, 1, [D], B, "IsNextWeek(tarih)", "Gelecek hafta mı", false),
        new("isthismonth", 1, 1, [D], B, "IsThisMonth(tarih)", "Bu ay mı", false),
        new("islastmonth", 1, 1, [D], B, "IsLastMonth(tarih)", "Geçen ay mı", false),
        new("isnextmonth", 1, 1, [D], B, "IsNextMonth(tarih)", "Gelecek ay mı", false),
        new("isthisquarter", 1, 1, [D], B, "IsThisQuarter(tarih)", "Bu çeyrek mi", false),
        new("islastquarter", 1, 1, [D], B, "IsLastQuarter(tarih)", "Geçen çeyrek mi", false),
        new("isthisyear", 1, 1, [D], B, "IsThisYear(tarih)", "Bu yıl mı", false),
        new("islastyear", 1, 1, [D], B, "IsLastYear(tarih)", "Geçen yıl mı", false),
        new("isnextyear", 1, 1, [D], B, "IsNextYear(tarih)", "Gelecek yıl mı", false),
        new("isyeartodate", 1, 1, [D], B, "IsYearToDate(tarih)", "Yıl başından bugüne mi", false),
        new("ismonthtodate", 1, 1, [D], B, "IsMonthToDate(tarih)", "Ay başından bugüne mi", false),
        new("isbeyondthisyear", 1, 1, [D], B, "IsBeyondThisYear(tarih)", "Bu yıldan sonra mı", false),
        new("isprioryear", 1, 1, [D], B, "IsPriorYear(tarih)", "Geçen yıldan önce mi", false),

        new("sign", 1, 1, [N], N, "Sign(sayı)", "İşaret (-1, 0, 1)", false),
        new("exp", 1, 1, [N], N, "Exp(sayı)", "e üzeri", false),
        new("log", 1, 2, [N, N], N, "Log(sayı[, taban])", "Logaritma (varsayılan doğal; pozitif olmayan sayıda boş)", false),
        new("log10", 1, 1, [N], N, "Log10(sayı)", "10 tabanında logaritma", false),
        new("sin", 1, 1, [N], N, "Sin(radyan)", "Sinüs", false),
        new("cos", 1, 1, [N], N, "Cos(radyan)", "Kosinüs", false),
        new("tan", 1, 1, [N], N, "Tan(radyan)", "Tanjant", false),
        new("asin", 1, 1, [N], N, "Asin(sayı)", "Ters sinüs (radyan)", false),
        new("acos", 1, 1, [N], N, "Acos(sayı)", "Ters kosinüs (radyan)", false),
        new("atan", 1, 1, [N], N, "Atan(sayı)", "Ters tanjant (radyan)", false),
        new("atan2", 2, 2, [N, N], N, "Atan2(y, x)", "y / x'in ters tanjantı (radyan)", false),
        new("tonumber", 1, 1, [null], N, "ToNumber(x)", "Sayıya çevirir (nokta ya da raporun ondalık ayracı; olmazsa boş)", false),
        new("todate", 1, 1, [null], D, "ToDate(x)", "Tarihe çevirir (2026-01-31 ya da raporun kültürü; olmazsa boş)", false),

        new("isnullorempty", 1, 1, [null], B, "IsNullOrEmpty(metin)", "Boş ya da boş metin mi", false),
        new("charindex", 2, 3, [T, T, N], N, "CharIndex(aranan, metin[, başlangıç])", "Aranan metnin yeri (0'dan; yoksa -1)", false),
        new("insert", 3, 3, [T, N, T], T, "Insert(metin, yer, eklenen)", "Metnin içine ekler", false),
        new("remove", 2, 3, [T, N, N], T, "Remove(metin, başlangıç[, uzunluk])", "Parçayı siler", false),
        new("padleft", 2, 3, [T, N, T], T, "PadLeft(metin, uzunluk[, karakter])", "Soldan doldurur (ör. sıfırla)", false),
        new("padright", 2, 3, [T, N, T], T, "PadRight(metin, uzunluk[, karakter])", "Sağdan doldurur", false),
        new("ascii", 1, 1, [T], N, "Ascii(metin)", "İlk karakterin kodu", false),
        new("char", 1, 1, [N], T, "Char(kod)", "Koddan karakter", false),
        new("argb", 3, 4, [N, N, N, N], T, "Argb([a,] r, g, b)", "Renk (#RRGGBB; saydamlık yok sayılır)", false),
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
            case "isnullorempty":
                return a[0] is null || a[0] is string { Length: 0 };
            case "charindex":
            {
                if (a[0] is not string needle || a[1] is not string haystack)
                    return null;
                int from = a.Length > 2 && ReportValue.ToDecimal(a[2]) is { } st ? Math.Clamp((int)st, 0, haystack.Length) : 0;
                return (decimal)haystack.IndexOf(needle, from, StringComparison.Ordinal);
            }

            case "insert":
                if (a[0] is not string into || ReportValue.ToDecimal(a[1]) is not { } at)
                    return a[0] as string;
                return Limit(into.Insert(Math.Clamp((int)at, 0, into.Length), a[2] as string ?? string.Empty), limits);
            case "remove":
            {
                if (a[0] is not string cut || ReportValue.ToDecimal(a[1]) is not { } begin)
                    return a[0] as string;
                int start = Math.Clamp((int)begin, 0, cut.Length);
                int count = a.Length > 2 && ReportValue.ToDecimal(a[2]) is { } c ? Math.Clamp((int)c, 0, cut.Length - start) : cut.Length - start;
                return cut.Remove(start, count);
            }

            case "padleft" or "padright":
            {
                if (a[0] is not string pad || ReportValue.ToDecimal(a[1]) is not { } width)
                    return a[0] as string;
                char fill = a.Length > 2 && a[2] is string { Length: > 0 } f ? f[0] : ' ';
                int total = Math.Clamp((int)width, 0, limits.MaxTextLength);
                return name == "padleft" ? pad.PadLeft(total, fill) : pad.PadRight(total, fill);
            }

            case "ascii":
                return a[0] is string { Length: > 0 } code ? (decimal)code[0] : null;
            case "char":
                return ReportValue.ToDecimal(a[0]) is { } ch && ch is >= 0 and <= char.MaxValue ? ((char)(int)ch).ToString() : null;
            case "argb":
            {
                decimal?[] parts = a.Skip(a.Length == 4 ? 1 : 0).Select(ReportValue.ToDecimal).ToArray();
                if (parts.Any(x => x is null))
                    return null;
                return string.Create(CultureInfo.InvariantCulture, $"#{Math.Clamp((int)parts[0]!.Value, 0, 255):X2}{Math.Clamp((int)parts[1]!.Value, 0, 255):X2}{Math.Clamp((int)parts[2]!.Value, 0, 255):X2}");
            }

            case "tonumber":
                return a[0] switch
                {
                    null => null,
                    string t when decimal.TryParse(t, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal inv) => inv,
                    string t when decimal.TryParse(t, NumberStyles.Number, culture, out decimal local) => local,
                    string => null,
                    var other => ReportValue.ToDecimal(other),
                };
            case "todate":
                return a[0] switch
                {
                    null => null,
                    string t when DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime inv) => inv,
                    string t when DateTime.TryParse(t, culture, DateTimeStyles.None, out DateTime local) => local,
                    string => null,
                    var other => ReportValue.ToDate(other),
                };
        }

        if (name is "year" or "quarter" or "month" or "day" or "hour" or "minute" or "second" or "dayofweek" or "week" or "date" or "startofmonth" or "startofyear")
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
                "minute" => (decimal)d.Minute,
                "second" => (decimal)d.Second,
                "dayofweek" => d.DayOfWeek == DayOfWeek.Sunday ? 7m : (decimal)(int)d.DayOfWeek,
                "week" => (decimal)ISOWeek.GetWeekOfYear(d),
                "startofmonth" => new DateTime(d.Year, d.Month, 1, 0, 0, 0, d.Kind),
                "startofyear" => new DateTime(d.Year, 1, 1, 0, 0, 0, d.Kind),
                _ => d.Date,
            };
        }

        if (name is "adddays" or "addmonths" or "addyears" or "addhours" or "addminutes" or "addseconds" or "addmilliseconds" or "addticks")
        {
            if (ReportValue.ToDate(a[0]) is not { } d || ReportValue.ToDecimal(a[1]) is not { } n)
                return null;
            try
            {
                return name switch
                {
                    "adddays" => d.AddDays((double)n),
                    "addhours" => d.AddHours((double)n),
                    "addminutes" => d.AddMinutes((double)n),
                    "addseconds" => d.AddSeconds((double)n),
                    "addmilliseconds" => d.AddMilliseconds((double)n),
                    "addticks" => d.AddTicks((long)n),
                    "addmonths" => d.AddMonths((int)n),
                    _ => d.AddYears((int)n),
                };
            }
            catch (ArgumentOutOfRangeException)
            {
                return null; // tarih aralığının dışı
            }
        }

        if (name is "datediffday" or "datediffmonth" or "datediffyear" or "datediffhour" or "datediffminute")
        {
            if (ReportValue.ToDate(a[0]) is not { } from || ReportValue.ToDate(a[1]) is not { } to)
                return null;
            return name switch
            {
                "datediffday" => (decimal)(to.Date - from.Date).TotalDays,
                "datediffhour" => (decimal)Math.Floor((to - from).TotalHours),
                "datediffminute" => (decimal)Math.Floor((to - from).TotalMinutes),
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
            "sign" => (decimal)Math.Sign(n2[0]!.Value),
            "exp" => Real(Math.Exp((double)n2[0]!.Value)),
            "log" when n2[0] <= 0 || (a.Length > 1 && (n2[1] <= 0 || n2[1] == 1)) => null,
            "log" => Real(a.Length > 1 ? Math.Log((double)n2[0]!.Value, (double)n2[1]!.Value) : Math.Log((double)n2[0]!.Value)),
            "log10" => n2[0] <= 0 ? null : Real(Math.Log10((double)n2[0]!.Value)),
            "sin" => Real(Math.Sin((double)n2[0]!.Value)),
            "cos" => Real(Math.Cos((double)n2[0]!.Value)),
            "tan" => Real(Math.Tan((double)n2[0]!.Value)),
            "asin" => Real(Math.Asin((double)n2[0]!.Value)),
            "acos" => Real(Math.Acos((double)n2[0]!.Value)),
            "atan" => Real(Math.Atan((double)n2[0]!.Value)),
            "atan2" => Real(Math.Atan2((double)n2[0]!.Value, (double)n2[1]!.Value)),
            _ => throw new InvalidOperationException(name),
        };
    }

    /// <summary>double sonucu decimal'e (NaN, sonsuz ya da aralık dışı: boş); 15 anlamlı basamağa yuvarlanır.</summary>
    private static decimal? Real(double value) =>
        double.IsFinite(value) && Math.Abs(value) < 7.9e27
            ? Math.Round((decimal)value, Math.Clamp(15 - (int)Math.Floor(Math.Log10(Math.Max(1, Math.Abs(value)))), 0, 28), MidpointRounding.AwayFromZero)
            : null;

    /// <summary>Göreli tarih fonksiyonları (bugüne göre; <c>IsThisMonth([orderDate])</c>).</summary>
    public static readonly HashSet<string> RelativeDates = new(StringComparer.Ordinal)
    {
        "istoday", "isyesterday", "istomorrow", "isthisweek", "islastweek", "isnextweek", "isthismonth", "islastmonth", "isnextmonth",
        "isthisquarter", "islastquarter", "isthisyear", "islastyear", "isnextyear", "isyeartodate", "ismonthtodate", "isbeyondthisyear", "isprioryear",
    };

    /// <summary>Tarih göreli aralıkta mı (gün olarak, iki uç dahil); tarih boşsa boş.</summary>
    public static object? Relative(string name, object? value, DateTime today, DayOfWeek firstDay)
    {
        if (ReportValue.ToDate(value) is not { } date)
            return null;
        DateTime day = date.Date;
        today = today.Date;
        switch (name)
        {
            case "isbeyondthisyear":
                return day.Year > today.Year;
            case "isprioryear":
                return day.Year < today.Year - 1;
        }

        (string preset, DateTime at) = name switch
        {
            "istoday" => ("Today", today),
            "isyesterday" => ("Yesterday", today),
            "istomorrow" => ("Today", today.AddDays(1)),
            "isthisweek" => ("ThisWeek", today),
            "islastweek" => ("LastWeek", today),
            "isnextweek" => ("ThisWeek", today.AddDays(7)),
            "isthismonth" => ("ThisMonth", today),
            "islastmonth" => ("LastMonth", today),
            "isnextmonth" => ("ThisMonth", today.AddMonths(1)),
            "isthisquarter" => ("ThisQuarter", today),
            "islastquarter" => ("LastQuarter", today),
            "isthisyear" => ("ThisYear", today),
            "islastyear" => ("LastYear", today),
            "isnextyear" => ("ThisYear", today.AddYears(1)),
            "isyeartodate" => ("YearToDate", today),
            _ => ("MonthToDate", today),
        };
        return ReportDateRange.TryResolve(preset, at, firstDay, out DateTime start, out DateTime end) && day >= start && day <= end;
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
