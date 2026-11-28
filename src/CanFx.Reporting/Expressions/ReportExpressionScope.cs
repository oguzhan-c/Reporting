// Expressions/ReportExpressionScope.cs: İfade ortamı: alanlar, parametreler, kültür, sınırlar, uygulamanın fonksiyonları.
using System.Globalization;

namespace CanFx.Reporting;

/// <summary>
/// İfadenin ayrıştırıldığı ortam: alanlar (ad → sıra, tip), parametreler, kültür, sınırlar ve uygulamanın kendi
/// fonksiyonları. Tasarım anında (değerler olmadan, yalnızca tip denetimi) ve çalışırken (parametre değerleriyle) kullanılır.
/// </summary>
public sealed class ReportExpressionScope
{
    public ReportExpressionScope(Func<string, int> fieldIndex)
    {
        ArgumentNullException.ThrowIfNull(fieldIndex);
        FieldIndex = fieldIndex;
    }

    /// <summary>Alan adı → satırdaki sırası (yoksa -1).</summary>
    public Func<string, int> FieldIndex { get; }

    /// <summary>Alanın tipi (tip denetimi için); boşsa ya da <see langword="null"/> dönerse tip bilinmiyor sayılır.</summary>
    public Func<int, ReportDataType?>? FieldType { get; init; }

    /// <summary>Parametreler (<c>?ad</c>; büyük/küçük harf duyarsız). Boşsa parametre kullanılamaz.</summary>
    public IReadOnlyDictionary<string, ReportParameterBinding>? Parameters { get; init; }

    /// <summary>Metin fonksiyonlarının kültürü (Upper/Lower'da Türkçe I/İ, Format, Contains).</summary>
    public CultureInfo Culture { get; init; } = CultureInfo.InvariantCulture;

    public ReportExpressionLimits Limits { get; init; } = ReportExpressionLimits.Default;

    /// <summary>Uygulamanın eklediği fonksiyonlar (<see cref="CanReportingOptions.Functions"/>); yalnızca bellekte hesaplanır.</summary>
    public IReadOnlyDictionary<string, ReportFunction>? Functions { get; init; }

    /// <summary>
    /// Toplama fonksiyonları açık mı (belge raporlarında): <c>Sum(x)</c>, <c>Avg(x)</c>, <c>Count()</c>, <c>Count(x)</c>,
    /// <c>CountDistinct(x)</c>, tek argümanlı <c>Min(x)</c> / <c>Max(x)</c>. Değerlendirilirken kapsamın satırları
    /// (<see cref="ReportEvaluationContext.Rows"/>: grup, rapor) üzerinde hesaplanır. Yürüyen toplamlar da açıktır:
    /// <c>RunningSum(x[, 'Group' | 'Report'])</c>, <c>RunningCount([kapsam])</c>, <c>RunningAvg</c>, <c>RunningMin</c>,
    /// <c>RunningMax</c> (kapsamın başından bu satıra kadar) ve <c>PercentOfTotal(x[, kapsam])</c> (x / kapsamın toplamı).
    /// Koşullu toplamalar: <c>SumIf(x, koşul)</c>, <c>AvgIf</c>, <c>MinIf</c>, <c>MaxIf</c>, <c>CountDistinctIf</c>, <c>CountIf(koşul)</c>.
    /// </summary>
    public bool AllowAggregates { get; init; }

    /// <summary>Sayfa bilgisi fonksiyonları açık mı (belge raporlarında): <c>PageNumber()</c>, <c>TotalPages()</c>.</summary>
    public bool AllowPageInfo { get; init; }

    /// <summary>
    /// İç içe koleksiyon alanının öğe ortamı (<see cref="ReportField.Items"/>): <c>[satirlar].Sum([tutar])</c>,
    /// <c>[satirlar][[tutar] &gt; 0].Count()</c>. Boşsa ya da <see langword="null"/> dönerse alan koleksiyon değil.
    /// </summary>
    public Func<int, ReportExpressionScope?>? FieldItems { get; init; }

    /// <summary>Üst ortam: <c>[^.alan]</c> üst satırın alanı (iç içe koleksiyon süzgecinde ana satır, detay raporunda ana rapor).</summary>
    public ReportExpressionScope? Parent { get; init; }

    internal static ReportExpressionScope For(
        IReadOnlyList<ReportField> fields,
        IReadOnlyDictionary<string, ReportParameterBinding>? parameters,
        CultureInfo culture,
        ReportExpressionLimits limits,
        IReadOnlyDictionary<string, ReportFunction>? functions,
        ReportExpressionScope? parent = null)
    {
        ReportExpressionScope? self = null;
        self = new ReportExpressionScope(name => IndexOf(fields, name))
        {
            FieldType = index => index >= 0 && index < fields.Count ? fields[index].Type : null,
            Parameters = parameters,
            Culture = culture,
            Limits = limits,
            Functions = functions,
            Parent = parent,
            FieldItems = ItemsOf(fields, () => self!),
        };
        return self;
    }

    /// <summary>Koleksiyon alanlarının öğe ortamları: öğelerin alanları, üst ortam bu ortam (parametreler, kültür aynı).</summary>
    internal static Func<int, ReportExpressionScope?> ItemsOf(IReadOnlyList<ReportField> fields, Func<ReportExpressionScope> outer) =>
        index => index >= 0 && index < fields.Count && fields[index].Items is { } items
            ? For(items, outer().Parameters, outer().Culture, outer().Limits, outer().Functions, outer())
            : null;

    private static int IndexOf(IReadOnlyList<ReportField> fields, string name)
    {
        for (int i = 0; i < fields.Count; i++)
        {
            if (string.Equals(fields[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }
}

/// <summary>Bir parametrenin ifadedeki karşılığı: tipi, çok değerli mi ve (çalışırken) değeri.</summary>
/// <param name="Type">Değer tipi.</param>
/// <param name="MultiValue">Çok değerli: yalnızca <c>in (?ad)</c> ve <c>IsNull(?ad)</c> içinde kullanılabilir.</param>
/// <param name="Value">Değer (çok değerlide <see cref="IReadOnlyList{T}"/>); tasarım anında boş.</param>
public sealed record ReportParameterBinding(ReportDataType Type, bool MultiValue, object? Value);

/// <summary>
/// İfade sınırları (SSRS'teki "RDL sandboxing"in karşılığı): kullanıcının yazdığı ifade sunucuyu yoramasın diye.
/// Aşılırsa rapor reddedilir.
/// </summary>
public sealed record ReportExpressionLimits
{
    public static readonly ReportExpressionLimits Default = new();

    /// <summary>İfade metninin en fazla uzunluğu.</summary>
    public int MaxLength { get; init; } = 4_000;

    /// <summary>İç içe en fazla derinlik (parantez, fonksiyon, işleç zinciri).</summary>
    public int MaxDepth { get; init; } = 64;

    /// <summary>Bir metin sonucunun en fazla uzunluğu (birleştirme, Replace ...).</summary>
    public int MaxTextLength { get; init; } = 100_000;
}

/// <summary>Uygulamanın eklediği fonksiyon (ör. <c>KdvDahil([tutar])</c>). Veritabanına çevrilmez: kullanan rapor bellekte hesaplanır.</summary>
/// <param name="Name">İfadedeki adı (büyük/küçük harf duyarsız).</param>
/// <param name="MinArguments">En az argüman.</param>
/// <param name="MaxArguments">En çok argüman (-1: sınırsız).</param>
/// <param name="ReturnType">Dönüş tipi (tip denetimi için; boşsa bilinmiyor).</param>
/// <param name="Invoke">Hesaplama: argümanlar (sayılar decimal, tarihler DateTime) → sonuç.</param>
public sealed record ReportFunction(
    string Name,
    int MinArguments,
    int MaxArguments,
    ReportDataType? ReturnType,
    Func<IReadOnlyList<object?>, ReportFunctionContext, object?> Invoke)
{
    /// <summary>Tasarımcıda gösterilen yazım (ör. <c>KdvDahil(tutar)</c>).</summary>
    public string? Signature { get; init; }

    public string? Description { get; init; }
}

/// <summary>Değerlendirme ortamı (belge raporlarında): toplama kapsamının satırları ve sayfa bilgisi.</summary>
public sealed record ReportEvaluationContext
{
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>Toplama fonksiyonlarının satırları (grup altbilgisinde grubun satırları, rapor altbilgisinde hepsi).</summary>
    public IReadOnlyList<object?[]>? Rows { get; init; }

    public int PageNumber { get; init; }

    public int TotalPages { get; init; }

    /// <summary>Detay satırının kapsamındaki sırası (1'den; grupta grubun içinde): <c>RowNumber()</c>. Detay dışında 0.</summary>
    public int RowNumber { get; init; }

    /// <summary>
    /// Raporun bütün satırları (sıralı): <c>RunningSum(x, 'Report')</c>, <c>PercentOfTotal(x, 'Report')</c> gibi rapor
    /// kapsamlı hesaplar için. Boşsa <see cref="Rows"/> kullanılır.
    /// </summary>
    public IReadOnlyList<object?[]>? AllRows { get; init; }

    /// <summary>
    /// Grupların içinde sayfa numarası ve sayfa sayısı (dıştan içe; <c>GroupPageNumber(1)</c>, <c>GroupTotalPages(1)</c>):
    /// sayfanın ilk bandının grubunda kaçıncı sayfa ve grup kaç sayfa.
    /// </summary>
    public IReadOnlyList<(int Number, int Total)>? GroupPages { get; init; }

    /// <summary>Üst satır (<c>[^.alan]</c>): detay raporunda ana raporun satırı.</summary>
    public object?[]? Parent { get; init; }
}

/// <summary>Fonksiyon çağrısının ortamı.</summary>
public readonly record struct ReportFunctionContext(CultureInfo Culture, TimeProvider TimeProvider);

/// <summary>Tasarımcının ifade editörü için fonksiyon bilgisi (<c>GET /functions</c>).</summary>
/// <param name="Name">Ad.</param>
/// <param name="Signature">Yazım: <c>Round(sayı[, basamak])</c>.</param>
/// <param name="ReturnType">Dönüş tipi (boş: argümana bağlı).</param>
/// <param name="Description">Açıklama.</param>
/// <param name="Database">Veritabanına çevrilebilir mi (değilse kullanan rapor bellekte hesaplanır).</param>
public sealed record ReportFunctionInfo(string Name, string Signature, ReportDataType? ReturnType, string Description, bool Database);
