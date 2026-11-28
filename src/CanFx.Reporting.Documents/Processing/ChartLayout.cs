// Processing/ChartLayout.cs: grafiğin çizimi: eksenler, ızgara, sütun/çubuk/çizgi/alan/pasta/halka, etiketler ve gösterge.
namespace CanFx.Reporting.Documents;

/// <summary>Grafiği öğenin kutusunda temel parçalara çizer (dikdörtgen, çizgi, yol, metin; pt, öğeye göre).</summary>
internal static class ChartLayout
{
    /// <summary>Varsayılan palet (Tableau 10: renk körlüğünde ayırt edilir).</summary>
    public static readonly string[] Palette =
        ["#4E79A7", "#F28E2B", "#E15759", "#76B7B2", "#59A14F", "#EDC948", "#B07AA1", "#FF9DA7", "#9C755F", "#BAB0AC"];

    private const string TextColor = "#333333";
    private const string GridColor = "#E3E3E3";
    private const string AxisColor = "#8A8A8A";
    private const double Pad = 4;

    /// <param name="Caption">Göstergedeki ad.</param>
    /// <param name="Color">Renk (#RRGGBB).</param>
    /// <param name="Values">Kategori başına değer (boş: yok).</param>
    public sealed record Series(string Caption, string Color, double?[] Values);

    /// <param name="chart">Tanım.</param>
    /// <param name="categories">Kategori etiketleri.</param>
    /// <param name="series">Seriler.</param>
    /// <param name="width">Kutu genişliği (pt).</param>
    /// <param name="height">Kutu yüksekliği (pt).</param>
    /// <param name="format">Değer → metin (değer, biçim).</param>
    public static List<PrintedElement> Build(
        ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series, double width, double height, Func<double, string, string> format)
    {
        var parts = new List<PrintedElement>();
        if (width <= 2 * Pad || height <= 2 * Pad)
            return parts;

        double size = chart.FontSize > 0 ? chart.FontSize : 7;
        double line = size * TextLayout.LineFactor;
        double top = Pad;
        if (!string.IsNullOrWhiteSpace(chart.Title))
        {
            parts.Add(Label(0, top, width, chart.Title!, size + 2, TextAlign.Center, bold: true));
            top += ((size + 2) * TextLayout.LineFactor) + 2;
        }

        bool pie = chart.Kind is ChartKind.Pie or ChartKind.Doughnut;
        double bottom = height - Pad;
        if (chart.ShowLegend && (pie || series.Count > 1))
        {
            List<(string Text, string Color)> entries = pie
                ? categories.Select((c, i) => (Text: c, Color: Palette[i % Palette.Length])).ToList()
                : series.Select(s => (Text: s.Caption, Color: s.Color)).ToList();
            bottom -= Legend(parts, entries, width, bottom, size);
        }

        if (bottom - top < 3 * line || categories.Count == 0 || series.Count == 0)
            return parts;

        if (pie)
            Pie(parts, chart, categories, series[0], width, top, bottom, size, format);
        else if (chart.Kind == ChartKind.Bar)
            Bars(parts, chart, categories, series, width, top, bottom, size, format);
        else
            Cartesian(parts, chart, categories, series, width, top, bottom, size, format);
        return parts;
    }

    // ---------------------------------------------------------------- sütun, çizgi, alan

    private static void Cartesian(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series,
        double width, double top, double bottom, double size, Func<double, string, string> format)
    {
        double line = size * TextLayout.LineFactor;
        (double min, double max, double step) = Scale(series);
        string valueFormat = chart.Format ?? AutoFormat(step);
        List<double> ticks = Ticks(min, max, step);
        double labelWidth = ticks.Max(t => TextLayout.Width(format(t, valueFormat), false, size)) + 3;

        double plotLeft = Pad + labelWidth;
        double plotRight = width - Pad;
        double plotTop = top + (chart.ShowValues ? line : line / 2);
        double plotBottom = bottom - line - 2;
        if (plotRight - plotLeft < 10 || plotBottom - plotTop < 10)
            return;
        double Y(double value) => plotBottom - ((value - min) / (max - min) * (plotBottom - plotTop));

        foreach (double tick in ticks)
        {
            double y = Y(tick);
            parts.Add(new PrintedLine(plotLeft, y, plotRight - plotLeft, 0) { Color = GridColor, Thickness = 0.5, IsDecoration = true });
            parts.Add(Label(Pad, y - (line / 2), labelWidth - 3, format(tick, valueFormat), size, TextAlign.Right));
        }

        double zero = Y(Math.Clamp(0, min, max));
        parts.Add(new PrintedLine(plotLeft, zero, plotRight - plotLeft, 0) { Color = AxisColor, Thickness = 0.75, IsDecoration = true });

        int n = categories.Count;
        double slot = (plotRight - plotLeft) / n;
        for (int c = 0; c < n; c++)
            parts.Add(Label(plotLeft + (c * slot), plotBottom + 2, slot, Fit(categories[c], slot - 2, size), size, TextAlign.Center));

        if (chart.Kind == ChartKind.Column)
        {
            double group = slot * 0.72;
            double bar = group / series.Count;
            for (int s = 0; s < series.Count; s++)
            {
                for (int c = 0; c < n; c++)
                {
                    if (series[s].Values[c] is not { } value)
                        continue;
                    double x = plotLeft + (c * slot) + ((slot - group) / 2) + (s * bar);
                    double y = Y(value);
                    double barTop = Math.Min(y, zero);
                    parts.Add(new PrintedRectangle(x, barTop, Math.Max(0.5, bar - 0.5), Math.Abs(zero - y)) { Fill = series[s].Color, IsDecoration = true });
                    if (chart.ShowValues)
                    {
                        double valueWidth = chart.LabelPattern is { Length: > 0 } ? slot : bar + 20;
                        parts.Add(Label(x + (bar / 2) - (valueWidth / 2), barTop - line, valueWidth, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Center));
                    }
                }
            }

            return;
        }

        // Çizgi ve alan: noktalar kategori ortalarında
        for (int s = 0; s < series.Count; s++)
        {
            var points = new List<PrintedPoint>();
            for (int c = 0; c < n; c++)
            {
                if (series[s].Values[c] is { } value)
                    points.Add(new PrintedPoint(plotLeft + ((c + 0.5) * slot), Y(value)));
            }

            if (points.Count == 0)
                continue;
            if (chart.Kind == ChartKind.Area && points.Count > 1)
            {
                var area = new List<PrintedPoint> { new(points[0].X, zero) };
                area.AddRange(points);
                area.Add(new PrintedPoint(points[^1].X, zero));
                parts.Add(Path(area, closed: true, fill: Tint(series[s].Color), stroke: null, 0));
            }

            if (points.Count > 1)
                parts.Add(Path(points, closed: false, fill: null, stroke: series[s].Color, 1.5));
            foreach (PrintedPoint point in points)
                parts.Add(new PrintedRectangle(point.X - 1.5, point.Y - 1.5, 3, 3) { Fill = series[s].Color, IsDecoration = true });

            if (chart.ShowValues)
            {
                for (int c = 0; c < n; c++)
                {
                    if (series[s].Values[c] is { } value)
                        parts.Add(Label(plotLeft + (c * slot), Y(value) - line - 1, slot, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Center));
                }
            }
        }
    }

    // ---------------------------------------------------------------- yatay çubuk

    private static void Bars(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series,
        double width, double top, double bottom, double size, Func<double, string, string> format)
    {
        double line = size * TextLayout.LineFactor;
        (double min, double max, double step) = Scale(series);
        string valueFormat = chart.Format ?? AutoFormat(step);
        List<double> ticks = Ticks(min, max, step);
        double categoryWidth = Math.Min(width * 0.35, categories.Max(c => TextLayout.Width(c, false, size)) + 4);

        double plotLeft = Pad + categoryWidth;
        double plotRight = width - Pad - (chart.ShowValues ? TextLayout.Width(format(max, valueFormat), false, size) + 4 : 6);
        double plotTop = top;
        double plotBottom = bottom - line - 2;
        if (plotRight - plotLeft < 10 || plotBottom - plotTop < 10)
            return;
        double X(double value) => plotLeft + ((value - min) / (max - min) * (plotRight - plotLeft));

        foreach (double tick in ticks)
        {
            double x = X(tick);
            parts.Add(new PrintedLine(x, plotTop, 0, plotBottom - plotTop) { Color = GridColor, Thickness = 0.5, IsDecoration = true });
            parts.Add(Label(x - 25, plotBottom + 2, 50, format(tick, valueFormat), size, TextAlign.Center));
        }

        double zero = X(Math.Clamp(0, min, max));
        parts.Add(new PrintedLine(zero, plotTop, 0, plotBottom - plotTop) { Color = AxisColor, Thickness = 0.75, IsDecoration = true });

        int n = categories.Count;
        double slot = (plotBottom - plotTop) / n;
        double group = slot * 0.72;
        double bar = group / series.Count;
        for (int c = 0; c < n; c++)
        {
            parts.Add(Label(Pad, plotTop + (c * slot) + ((slot - line) / 2), categoryWidth - 4, Fit(categories[c], categoryWidth - 4, size), size, TextAlign.Right));
            for (int s = 0; s < series.Count; s++)
            {
                if (series[s].Values[c] is not { } value)
                    continue;
                double y = plotTop + (c * slot) + ((slot - group) / 2) + (s * bar);
                double x = X(value);
                double left = Math.Min(x, zero);
                parts.Add(new PrintedRectangle(left, y, Math.Abs(x - zero), Math.Max(0.5, bar - 0.5)) { Fill = series[s].Color, IsDecoration = true });
                if (chart.ShowValues)
                    parts.Add(Label(Math.Max(x, zero) + 2, y + ((bar - line) / 2), chart.LabelPattern is { Length: > 0 } ? 120 : 60, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Left));
            }
        }
    }

    // ---------------------------------------------------------------- pasta ve halka

    private static void Pie(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, Series series,
        double width, double top, double bottom, double size, Func<double, string, string> format)
    {
        double line = size * TextLayout.LineFactor;
        double total = series.Values.Sum(v => v is > 0 ? v.Value : 0);
        if (total <= 0)
            return;

        double cx = width / 2;
        double cy = (top + bottom) / 2;
        double radius = (Math.Min(width - (2 * Pad), bottom - top) / 2) - 1;
        if (radius < 5)
            return;
        double inner = chart.Kind == ChartKind.Doughnut ? radius * 0.55 : 0;

        double angle = -Math.PI / 2; // saat 12'den, saat yönünde
        for (int c = 0; c < categories.Count; c++)
        {
            if (series.Values[c] is not > 0)
                continue;
            double value = series.Values[c]!.Value;
            double sweep = value / total * 2 * Math.PI;
            int steps = Math.Max(2, (int)Math.Ceiling(sweep / (Math.PI / 36))); // 5 derecede bir nokta
            var points = new List<PrintedPoint>();
            if (inner <= 0)
                points.Add(new PrintedPoint(cx, cy));
            for (int i = 0; i <= steps; i++)
            {
                double a = angle + (sweep * i / steps);
                points.Add(new PrintedPoint(cx + (radius * Math.Cos(a)), cy + (radius * Math.Sin(a))));
            }

            if (inner > 0)
            {
                for (int i = steps; i >= 0; i--)
                {
                    double a = angle + (sweep * i / steps);
                    points.Add(new PrintedPoint(cx + (inner * Math.Cos(a)), cy + (inner * Math.Sin(a))));
                }
            }

            parts.Add(Path(points, closed: true, fill: Palette[c % Palette.Length], stroke: "#FFFFFF", 0.75));
            if (chart.ShowValues && sweep > 0.25)
            {
                double middle = angle + (sweep / 2);
                double distance = inner > 0 ? (radius + inner) / 2 : radius * 0.65;
                bool patterned = chart.LabelPattern is { Length: > 0 };
                string text = patterned ? ValueText(chart, categories[c], series, value, chart.Format ?? "N0", format) : format(value / total, "P0");
                double labelWidth = patterned ? 80 : 40;
                parts.Add(Label(cx + (distance * Math.Cos(middle)) - (labelWidth / 2), cy + (distance * Math.Sin(middle)) - (line / 2), labelWidth, text, size, TextAlign.Center, color: "#FFFFFF", bold: true));
            }

            angle += sweep;
        }
    }

    // ---------------------------------------------------------------- yardımcılar

    /// <summary>Gösterge: renk kutusu + ad, sığmazsa alt satıra; yüksekliği döner.</summary>
    private static double Legend(List<PrintedElement> parts, List<(string Text, string Color)> entries, double width, double bottom, double size)
    {
        double line = size * TextLayout.LineFactor;
        var rows = new List<List<(string Text, string Color, double Width)>> { new() };
        double x = Pad;
        foreach ((string text, string color) in entries)
        {
            string label = Fit(text, (width / 2) - 12, size);
            double entry = 6 + 3 + TextLayout.Width(label, false, size) + 8;
            if (x + entry > width - Pad && rows[^1].Count > 0)
            {
                rows.Add([]);
                x = Pad;
            }

            rows[^1].Add((Text: label, Color: color, Width: entry));
            x += entry;
        }

        double height = (rows.Count * line) + 2;
        double y = bottom - height + 2;
        foreach (List<(string Text, string Color, double Width)> row in rows)
        {
            double total = row.Sum(e => e.Width);
            double left = Math.Max(Pad, (width - total) / 2);
            foreach ((string text, string color, double entry) in row)
            {
                parts.Add(new PrintedRectangle(left, y + ((line - 6) / 2), 6, 6) { Fill = color, IsDecoration = true });
                parts.Add(Label(left + 9, y, entry - 9, text, size, TextAlign.Left));
                left += entry;
            }

            y += line;
        }

        return height;
    }

    /// <summary>Değer ekseni: 0 dahil, güzel adım (1, 2, 2.5, 5 × 10^n), ~5 çizgi.</summary>
    private static (double Min, double Max, double Step) Scale(IReadOnlyList<Series> series)
    {
        double[] values = series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v!.Value).ToArray();
        double min = Math.Min(0, values.DefaultIfEmpty(0).Min());
        double max = Math.Max(0, values.DefaultIfEmpty(0).Max());
        if (max - min < 1e-9)
            max = min + 1;
        double step = NiceStep((max - min) / 5);
        return (Math.Floor(min / step) * step, Math.Ceiling(max / step) * step, step);
    }

    internal static double NiceStep(double raw)
    {
        if (raw <= 0 || double.IsNaN(raw) || double.IsInfinity(raw))
            return 1;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        double fraction = raw / magnitude;
        double nice = fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10;
        return nice * magnitude;
    }

    private static List<double> Ticks(double min, double max, double step)
    {
        var ticks = new List<double>();
        for (int i = 0; i <= 50; i++)
        {
            double tick = min + (i * step);
            if (tick > max + (step / 1000))
                break;
            ticks.Add(Math.Round(tick, 10));
        }

        return ticks;
    }

    /// <summary>Adımın ondalık hanesi kadar: 0.25 → N2, 5 → N0.</summary>
    /// <summary>Değer etiketi: desen yoksa biçimli değer; desende {A}, {S}, {V[:biçim]}, {VP[:biçim]} yerine konur ({{ ve }} sabit).</summary>
    internal static string ValueText(ChartItem chart, string category, Series series, double value, string valueFormat, Func<double, string, string> format)
    {
        string? pattern = chart.LabelPattern;
        if (string.IsNullOrEmpty(pattern))
            return format(value, valueFormat);

        double total = series.Values.Sum(v => v is { } x && x > 0 ? x : 0);
        var text = new System.Text.StringBuilder();
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if ((c == '{' || c == '}') && i + 1 < pattern.Length && pattern[i + 1] == c)
            {
                text.Append(c);
                i++;
                continue;
            }

            int close = c == '{' ? pattern.IndexOf('}', i + 1) : -1;
            if (close < 0)
            {
                text.Append(c);
                continue;
            }

            string token = pattern[(i + 1)..close];
            int colon = token.IndexOf(':', StringComparison.Ordinal);
            string name = (colon < 0 ? token : token[..colon]).Trim().ToUpperInvariant();
            string? custom = colon < 0 ? null : token[(colon + 1)..];
            string? part = name switch
            {
                "A" => category,
                "S" => series.Caption,
                "V" => format(value, custom ?? valueFormat),
                "VP" => total > 0 ? format(value / total, custom ?? "P0") : string.Empty,
                _ => null,
            };
            if (part is null)
            {
                text.Append(c); // tanınmayan: olduğu gibi
                continue;
            }

            text.Append(part);
            i = close;
        }

        return text.ToString();
    }

    private static string AutoFormat(double step)
    {
        int decimals = 0;
        while (decimals < 6 && Math.Abs((step * Math.Pow(10, decimals)) - Math.Round(step * Math.Pow(10, decimals))) > 1e-9)
            decimals++;
        return "N" + decimals.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>Genişliğe sığmayan etiket "…" ile kısalır.</summary>
    private static string Fit(string text, double width, double size)
    {
        if (TextLayout.Width(text, false, size) <= width)
            return text;
        for (int length = text.Length - 1; length > 0; length--)
        {
            string candidate = text[..length].TrimEnd() + "…";
            if (TextLayout.Width(candidate, false, size) <= width)
                return candidate;
        }

        return string.Empty;
    }

    private static PrintedText Label(double x, double y, double width, string text, double size, TextAlign align, bool bold = false, string color = TextColor) =>
        new(x, y, Math.Max(1, width), size * TextLayout.LineFactor, [text])
        {
            FontSize = size,
            Bold = bold,
            Color = color,
            Align = align,
            LineHeight = size * TextLayout.LineFactor,
            Padding = 0,
            IsDecoration = true,
        };

    internal static PrintedPath Path(List<PrintedPoint> points, bool closed, string? fill, string? stroke, double strokeWidth)
    {
        double minX = points.Min(p => p.X), minY = points.Min(p => p.Y);
        double maxX = points.Max(p => p.X), maxY = points.Max(p => p.Y);
        return new PrintedPath(minX, minY, Math.Max(0.1, maxX - minX), Math.Max(0.1, maxY - minY))
        {
            Points = points.Select(p => new PrintedPoint(p.X - minX, p.Y - minY)).ToArray(),
            Closed = closed,
            Fill = fill,
            Stroke = stroke,
            StrokeWidth = strokeWidth,
            IsDecoration = true,
        };
    }

    /// <summary>Alan dolgusu: rengin beyazla yarı yarıya karışımı (saydamlık yerine).</summary>
    internal static string Tint(string color)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        int Mix(double v) => (int)Math.Round(((v + 1) / 2) * 255);
        return $"#{Mix(r):X2}{Mix(g):X2}{Mix(b):X2}";
    }
}
