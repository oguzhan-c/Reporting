// Processing/IndicatorLayout.cs: Satır içi göstergeler: sparkline (çizgi, alan, çubuk, kazanç/kayıp) ve gauge (yay, yatay çubuk).
using System.Globalization;

namespace CanFx.Reporting.Documents;

/// <summary>Sparkline ve gauge çizimleri: parçalar öğenin kutusuna göre (pt).</summary>
internal static class IndicatorLayout
{
    private const string Highlight = "#E04B4B";

    /// <summary>Sparkline: değerler kutuya yayılır; en büyük / en küçük / ilk / son ve eksi noktalar vurgulanır.</summary>
    public static List<PrintedElement> Sparkline(SparklineItem item, IReadOnlyList<double> values, double width, double height)
    {
        var parts = new List<PrintedElement>();
        if (values.Count == 0 || width <= 2 || height <= 2)
            return parts;
        string color = item.Color ?? "#3B6FB6";
        string negative = item.NegativeColor ?? Highlight;
        double pad = 1.5;
        double min = Math.Min(values.Min(), item.View is SparklineView.Bar ? 0 : values.Min());
        double max = Math.Max(values.Max(), item.View is SparklineView.Bar ? 0 : values.Max());
        if (max - min < 1e-12)
        {
            max += 1;
            min -= 1;
        }

        double Y(double v) => pad + ((max - v) / (max - min) * (height - (2 * pad)));
        int n = values.Count;

        if (item.View is SparklineView.Bar or SparklineView.WinLoss)
        {
            double slot = (width - (2 * pad)) / n;
            double bar = Math.Max(0.5, slot * 0.7);
            double middle = height / 2;
            for (int i = 0; i < n; i++)
            {
                double v = values[i];
                double x = pad + (i * slot) + ((slot - bar) / 2);
                (double top, double h) = item.View == SparklineView.WinLoss
                    ? (v >= 0 ? (pad, middle - pad - 0.5) : (middle + 0.5, middle - pad - 0.5))
                    : (Math.Min(Y(v), Y(0)), Math.Max(0.5, Math.Abs(Y(0) - Y(v))));
                if (item.View == SparklineView.WinLoss && v == 0)
                    continue;
                string fill = v < 0 && item.HighlightNegative ? negative : Marked(i) ? Highlight : color;
                parts.Add(new PrintedRectangle(x, top, bar, h) { Fill = fill, IsDecoration = true });
            }

            return parts;
        }

        double step = n > 1 ? (width - (2 * pad)) / (n - 1) : 0;
        var points = values.Select((v, i) => new PrintedPoint(pad + (i * step), Y(v))).ToList();
        if (n == 1)
            points = [new PrintedPoint(pad, points[0].Y), new PrintedPoint(width - pad, points[0].Y)];
        if (item.View == SparklineView.Area)
        {
            double baseline = Y(Math.Clamp(0, min, max));
            var area = new List<PrintedPoint> { new(points[0].X, baseline) };
            area.AddRange(points);
            area.Add(new PrintedPoint(points[^1].X, baseline));
            parts.Add(ChartLayout.Path(area, closed: true, fill: ChartLayout.Tint(color), stroke: null, 0));
        }

        parts.Add(ChartLayout.Path(points, closed: false, fill: null, stroke: color, item.LineWidth));
        double dot = Math.Max(1.5, item.LineWidth * 2);
        for (int i = 0; i < n; i++)
        {
            bool mark = Marked(i) || (values[i] < 0 && item.HighlightNegative);
            if (mark)
                parts.Add(new PrintedRectangle(points[Math.Min(i, points.Count - 1)].X - (dot / 2), Y(values[i]) - (dot / 2), dot, dot) { Fill = values[i] < 0 ? negative : Highlight, IsDecoration = true });
        }

        return parts;

        bool Marked(int i) =>
            (item.HighlightMax && values[i] == values.Max()) || (item.HighlightMin && values[i] == values.Min())
            || (item.HighlightStart && i == 0) || (item.HighlightEnd && i == values.Count - 1);
    }

    /// <summary>
    /// Gauge: aralık renkleri, değer (yayda ibre, çubukta dolgu), hedef çizgisi ve değer yazısı. Değer en az / en çok
    /// arasına kırpılır.
    /// </summary>
    public static List<PrintedElement> Gauge(GaugeItem item, double? value, double? target, string text, double width, double height, double fontSize)
    {
        var parts = new List<PrintedElement>();
        double min = item.Minimum, max = item.Maximum > item.Minimum ? item.Maximum : item.Minimum + 1;
        double Ratio(double v) => Math.Clamp((v - min) / (max - min), 0, 1);
        string color = item.Color ?? "#3B6FB6";
        double line = fontSize * TextLayout.LineFactor;
        PrintedText Label(double y, double h) => new(0, y, width, h, [text])
        {
            FontSize = fontSize,
            Bold = true,
            Align = TextAlign.Center,
            VerticalAlign = VerticalAlign.Middle,
            LineHeight = line,
            Padding = 0,
            Color = item.TextColor ?? "#333333",
        };

        if (item.Kind == GaugeKind.Linear)
        {
            double barHeight = Math.Max(2, (item.ShowValue ? height - line : height) * 0.6);
            double top = item.ShowValue ? line + ((height - line - barHeight) / 2) : (height - barHeight) / 2;
            parts.Add(new PrintedRectangle(0, top, width, barHeight) { Fill = "#E6E8EB", IsDecoration = true });
            foreach (GaugeRange range in item.Ranges)
            {
                double a = Ratio(Math.Min(range.From, range.To)) * width, b = Ratio(Math.Max(range.From, range.To)) * width;
                parts.Add(new PrintedRectangle(a, top + (barHeight * 0.75), Math.Max(0.5, b - a), barHeight * 0.25) { Fill = range.Color, IsDecoration = true });
            }

            if (value is { } v)
                parts.Add(new PrintedRectangle(0, top + (barHeight * 0.15), Math.Max(0.5, Ratio(v) * width), barHeight * 0.55) { Fill = color, IsDecoration = true });
            if (target is { } t)
                parts.Add(new PrintedLine(Ratio(t) * width, top - 1, 0, barHeight + 2) { Color = "#222222", Thickness = 1.5, IsDecoration = true });
            if (item.ShowValue)
                parts.Add(Label(0, line));
            return parts;
        }

        // Yarım daire: soldan (en az) sağa (en çok).
        double radius = Math.Max(2, Math.Min(width / 2, (item.ShowValue ? height - line : height) * 0.95) - 2);
        double cx = width / 2, cy = Math.Min(height - (item.ShowValue ? line : 0) - 1, radius + 2);
        double thickness = Math.Max(1, radius * 0.22);
        PrintedPath Arc(double from, double to, string stroke, double w)
        {
            var points = new List<PrintedPoint>();
            int steps = Math.Max(2, (int)Math.Ceiling((to - from) * 36));
            for (int i = 0; i <= steps; i++)
            {
                double angle = Math.PI * (1 - (from + ((to - from) * i / steps)));
                points.Add(new PrintedPoint(cx + (radius * Math.Cos(angle)), cy - (radius * Math.Sin(angle))));
            }

            return ChartLayout.Path(points, closed: false, fill: null, stroke: stroke, w);
        }

        parts.Add(Arc(0, 1, "#E6E8EB", thickness));
        foreach (GaugeRange range in item.Ranges)
            parts.Add(Arc(Ratio(Math.Min(range.From, range.To)), Ratio(Math.Max(range.From, range.To)), range.Color, thickness * 0.45));
        if (value is { } val)
        {
            double r = Ratio(val);
            if (r > 0.001)
                parts.Add(Arc(0, r, color, thickness));
            double needle = Math.PI * (1 - r);
            parts.Add(new PrintedLine(cx, cy, (radius - thickness) * Math.Cos(needle), -(radius - thickness) * Math.Sin(needle)) { Color = "#333333", Thickness = 1.2, IsDecoration = true });
        }

        if (target is { } tg)
        {
            double angle = Math.PI * (1 - Ratio(tg));
            double inner = radius - thickness, outer = radius + thickness * 0.6;
            parts.Add(new PrintedLine(cx + (inner * Math.Cos(angle)), cy - (inner * Math.Sin(angle)), (outer - inner) * Math.Cos(angle), -(outer - inner) * Math.Sin(angle)) { Color = "#222222", Thickness = 1.5, IsDecoration = true });
        }

        if (item.ShowValue)
            parts.Add(Label(cy + 1, line));
        return parts;
    }

    /// <summary>Değer → sayı (sayı değilse boş).</summary>
    public static double? Number(object? value) => ReportValue.ToDecimal(ReportValue.Normalize(value)) is { } d ? (double)d : null;

    /// <summary>Değer bir sayı dizisiyse (alan: <c>decimal[]</c>, <c>List&lt;int&gt;</c>) sayıları; değilse null.</summary>
    public static List<double>? Sequence(object? value)
    {
        if (value is null or string || value is not System.Collections.IEnumerable list)
            return null;
        var result = new List<double>();
        foreach (object? item in list)
        {
            if (Number(item) is { } number)
                result.Add(number);
        }

        return result;
    }

    public static string Text(double? value, string? format, CultureInfo culture) =>
        value is null ? string.Empty : ((decimal)value.Value).ToString(string.IsNullOrEmpty(format) ? "N0" : format, culture);
}
