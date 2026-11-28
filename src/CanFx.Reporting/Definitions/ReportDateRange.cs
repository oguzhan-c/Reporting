// Definitions/ReportDateRange.cs: Hazır tarih aralıkları (bu ay, geçen yıl, son 30 gün ...).
namespace CanFx.Reporting;

/// <summary>
/// Hazır tarih aralıkları (DevExpress'teki Date Range presets): aralık parametresine ad olarak verilir
/// (<see cref="ReportParameter.Range"/>, <see cref="ReportParameter.DefaultRange"/>). Hafta kültürün ilk gününden başlar.
/// </summary>
public static class ReportDateRange
{
    /// <summary>Hazır aralıkların adları ve Türkçe başlıkları (arayüz: <see cref="ReportText"/> ile çevrilir).</summary>
    public static IReadOnlyList<(string Name, string Caption)> Presets { get; } =
    [
        ("Today", "Bugün"),
        ("Yesterday", "Dün"),
        ("ThisWeek", "Bu hafta"),
        ("LastWeek", "Geçen hafta"),
        ("ThisMonth", "Bu ay"),
        ("LastMonth", "Geçen ay"),
        ("ThisQuarter", "Bu çeyrek"),
        ("LastQuarter", "Geçen çeyrek"),
        ("ThisYear", "Bu yıl"),
        ("LastYear", "Geçen yıl"),
        ("Last7Days", "Son 7 gün"),
        ("Last30Days", "Son 30 gün"),
        ("MonthToDate", "Ay başından bugüne"),
        ("YearToDate", "Yıl başından bugüne"),
    ];

    /// <summary>Adın aralığı (iki uç dahil, gün olarak); ad bilinmiyorsa false.</summary>
    /// <param name="name">Hazır aralığın adı (büyük/küçük harf duyarsız).</param>
    /// <param name="today">Bugün.</param>
    /// <param name="firstDay">Haftanın ilk günü.</param>
    /// <param name="start">Başlangıç günü.</param>
    /// <param name="end">Bitiş günü.</param>
    public static bool TryResolve(string name, DateTime today, DayOfWeek firstDay, out DateTime start, out DateTime end)
    {
        today = today.Date;
        DateTime week = today.AddDays(-(((int)today.DayOfWeek - (int)firstDay + 7) % 7));
        DateTime month = new(today.Year, today.Month, 1);
        DateTime quarter = new(today.Year, ((today.Month - 1) / 3 * 3) + 1, 1);
        DateTime year = new(today.Year, 1, 1);
        (DateTime Start, DateTime End)? range = name.Trim().ToLowerInvariant() switch
        {
            "today" => (today, today),
            "yesterday" => (today.AddDays(-1), today.AddDays(-1)),
            "thisweek" => (week, week.AddDays(6)),
            "lastweek" => (week.AddDays(-7), week.AddDays(-1)),
            "thismonth" => (month, month.AddMonths(1).AddDays(-1)),
            "lastmonth" => (month.AddMonths(-1), month.AddDays(-1)),
            "thisquarter" => (quarter, quarter.AddMonths(3).AddDays(-1)),
            "lastquarter" => (quarter.AddMonths(-3), quarter.AddDays(-1)),
            "thisyear" => (year, year.AddYears(1).AddDays(-1)),
            "lastyear" => (year.AddYears(-1), year.AddDays(-1)),
            "last7days" => (today.AddDays(-6), today),
            "last30days" => (today.AddDays(-29), today),
            "monthtodate" => (month, today),
            "yeartodate" => (year, today),
            _ => null,
        };
        (start, end) = range ?? (default, default);
        return range is not null;
    }
}
