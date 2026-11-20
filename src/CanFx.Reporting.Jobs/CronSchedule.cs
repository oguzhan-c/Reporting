// CronSchedule.cs: 5 alanlı cron ifadesi (dakika saat gün ay haftanın-günü) ve saat dilimine göre sonraki çalışma zamanı.
using System.Globalization;

namespace CanFx.Reporting.Jobs;

/// <summary>
/// Cron: <c>dakika saat ayın-günü ay haftanın-günü</c>. Her alanda <c>*</c>, liste (<c>1,15</c>), aralık (<c>1-5</c>),
/// adım (<c>*/15</c>, <c>8-18/2</c>); haftanın günü 0-7 (0 ve 7 pazar). Ayın günü ve haftanın günü ikisi de verilirse
/// biri tutması yeter (standart cron). Hazır adlar: <c>@hourly</c>, <c>@daily</c>, <c>@weekly</c>, <c>@monthly</c>.
/// </summary>
/// <example><c>0 8 * * 1-5</c>: hafta içi her gün 08:00; <c>30 7 1 * *</c>: her ayın 1'i 07:30.</example>
public sealed class CronSchedule
{
    private readonly bool[] _minutes = new bool[60];
    private readonly bool[] _hours = new bool[24];
    private readonly bool[] _days = new bool[32];
    private readonly bool[] _months = new bool[13];
    private readonly bool[] _weekdays = new bool[7];
    private readonly bool _anyDay;
    private readonly bool _anyWeekday;

    private CronSchedule(string expression)
    {
        Expression = expression;
        string[] parts = expression.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length != 5)
            throw Invalid(expression);
        Fill(_minutes, parts[0], 0, 59, expression);
        Fill(_hours, parts[1], 0, 23, expression);
        Fill(_days, parts[2], 1, 31, expression);
        Fill(_months, parts[3], 1, 12, expression);
        var weekdays = new bool[8];
        Fill(weekdays, parts[4], 0, 7, expression);
        for (int d = 0; d < 7; d++)
            _weekdays[d] = weekdays[d] || (d == 0 && weekdays[7]);
        _anyDay = parts[2] == "*";
        _anyWeekday = parts[4] == "*";
    }

    public string Expression { get; }

    /// <exception cref="ReportDefinitionException">İfade geçersiz.</exception>
    public static CronSchedule Parse(string expression)
    {
        ArgumentNullException.ThrowIfNull(expression);
        string text = expression.Trim().ToLowerInvariant() switch
        {
            "@hourly" => "0 * * * *",
            "@daily" or "@midnight" => "0 0 * * *",
            "@weekly" => "0 0 * * 0",
            "@monthly" => "0 0 1 * *",
            "@yearly" or "@annually" => "0 0 1 1 *",
            _ => expression.Trim(),
        };
        return new CronSchedule(text);
    }

    public static bool TryParse(string expression, out CronSchedule? schedule)
    {
        try
        {
            schedule = Parse(expression);
            return true;
        }
        catch (ReportDefinitionException)
        {
            schedule = null;
            return false;
        }
    }

    /// <summary>
    /// <paramref name="after"/>'dan sonraki ilk zaman (dakika hassasiyetinde), <paramref name="timeZone"/> saatine göre.
    /// Yaz saatine geçişte olmayan saatler atlanır. Dört yıl içinde yoksa <see langword="null"/> (ör. 30 Şubat).
    /// </summary>
    public DateTimeOffset? Next(DateTimeOffset after, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);
        DateTime local = TimeZoneInfo.ConvertTime(after, timeZone).DateTime;
        local = new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified).AddMinutes(1);
        DateTime limit = local.AddYears(4);
        while (local < limit)
        {
            if (!_months[local.Month])
            {
                local = new DateTime(local.Year, local.Month, 1, 0, 0, 0, DateTimeKind.Unspecified).AddMonths(1);
                continue;
            }

            if (!DayMatches(local))
            {
                local = local.Date.AddDays(1);
                continue;
            }

            if (!_hours[local.Hour])
            {
                local = local.Date.AddHours(local.Hour + 1);
                continue;
            }

            if (!_minutes[local.Minute])
            {
                local = local.AddMinutes(1);
                continue;
            }

            if (timeZone.IsInvalidTime(local))
            {
                local = local.AddMinutes(1);
                continue;
            }

            return new DateTimeOffset(local, timeZone.GetUtcOffset(local));
        }

        return null;
    }

    private bool DayMatches(DateTime date)
    {
        bool day = _days[date.Day];
        bool weekday = _weekdays[(int)date.DayOfWeek];
        if (_anyDay && _anyWeekday)
            return true;
        if (_anyDay)
            return weekday;
        if (_anyWeekday)
            return day;
        return day || weekday;
    }

    private static void Fill(bool[] target, string field, int min, int max, string expression)
    {
        foreach (string part in field.Split(','))
        {
            string range = part;
            int step = 1;
            int slash = part.IndexOf('/', StringComparison.Ordinal);
            if (slash >= 0)
            {
                if (!int.TryParse(part[(slash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out step) || step < 1)
                    throw Invalid(expression);
                range = part[..slash];
            }

            int from, to;
            if (range == "*")
            {
                (from, to) = (min, max);
            }
            else if (range.IndexOf('-', StringComparison.Ordinal) is var dash and > 0)
            {
                if (!int.TryParse(range[..dash], NumberStyles.None, CultureInfo.InvariantCulture, out from)
                    || !int.TryParse(range[(dash + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out to))
                {
                    throw Invalid(expression);
                }
            }
            else
            {
                if (!int.TryParse(range, NumberStyles.None, CultureInfo.InvariantCulture, out from))
                    throw Invalid(expression);
                to = slash >= 0 ? max : from;
            }

            if (from < min || to > max || from > to)
                throw Invalid(expression);
            for (int value = from; value <= to; value += step)
                target[value] = true;
        }
    }

    private static ReportDefinitionException Invalid(string expression) =>
        new(ReportText.Format("Zamanlama geçersiz: '{0}' (beş alan: dakika saat gün ay haftanın-günü).", expression));
}
