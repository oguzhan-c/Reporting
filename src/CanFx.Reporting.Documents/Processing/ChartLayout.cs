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
    public sealed record Series(string Caption, string Color, double?[] Values)
    {
        /// <summary>Kabarcık büyüklükleri (kategori başına); yalnızca <see cref="ChartKind.Bubble"/>.</summary>
        public double?[]? Weights { get; init; }

        /// <summary>İkincil (sağ) değer ekseninde.</summary>
        public bool Secondary { get; init; }

        /// <summary>Panel (0 ana panel).</summary>
        public int Pane { get; init; }

        public ChartMarker Marker { get; init; }

        public double? MarkerSize { get; init; }

        public LineDash Dash { get; init; }

        public double? LineWidth { get; init; }
    }

    /// <param name="chart">Tanım.</param>
    /// <param name="categories">Kategori etiketleri.</param>
    /// <param name="series">Seriler.</param>
    /// <param name="width">Kutu genişliği (pt).</param>
    /// <param name="height">Kutu yüksekliği (pt).</param>
    /// <param name="format">Değer → metin (değer, biçim).</param>
    /// <param name="palette">Renkler (pasta dilimleri); boşsa <see cref="Palette"/>.</param>
    /// <param name="arguments">Kategorilerin sayısal değeri (saçılım / kabarcık X ekseni); sayı olmayan kategori boş.</param>
    public static List<PrintedElement> Build(
        ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series, double width, double height, Func<double, string, string> format,
        string[]? palette = null, IReadOnlyList<double?>? arguments = null)
    {
        palette ??= Palette;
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
        double plotWidth = width;
        if (chart.ShowLegend && (pie || series.Count > 1))
        {
            List<(string Text, string Color)> entries = pie
                ? categories.Select((c, i) => (Text: c, Color: palette[i % palette.Length])).ToList()
                : series.Select(s => (Text: s.Caption, Color: s.Color)).ToList();
            bool titled = !string.IsNullOrWhiteSpace(chart.LegendTitle);
            switch (chart.LegendPosition)
            {
                case LegendPosition.Top:
                    if (titled)
                    {
                        parts.Add(Label(0, top, width, chart.LegendTitle!, size, TextAlign.Center, bold: true));
                        top += line;
                    }

                    top += Legend(parts, entries, width, top, size, fromTop: true);
                    break;
                case LegendPosition.Right:
                    double legendWidth = RightLegend(parts, entries, width, top + (titled ? line : 0), bottom, size);
                    if (titled)
                        parts.Add(Label(width - legendWidth, top, legendWidth - Pad, Fit(chart.LegendTitle!, legendWidth - Pad, size), size, TextAlign.Left, bold: true));
                    plotWidth -= legendWidth;
                    break;
                default:
                    bottom -= Legend(parts, entries, width, bottom, size, fromTop: false);
                    if (titled)
                    {
                        parts.Add(Label(0, bottom - line, width, chart.LegendTitle!, size, TextAlign.Center, bold: true));
                        bottom -= line;
                    }

                    break;
            }
        }

        bool empty = categories.Count == 0 || series.Count == 0 || series.All(s => s.Values.All(v => v is null));
        if (empty)
        {
            parts.Add(Label(0, ((top + bottom) / 2) - (line / 2), width, chart.EmptyText ?? ReportText.Get("Veri yok"), size, TextAlign.Center, color: AxisColor));
            return parts;
        }

        if (bottom - top < 3 * line)
            return parts;

        // %100 yığılmış: her kategori toplamın yüzdesi.
        if (chart.Kind is ChartKind.FullStackedColumn or ChartKind.FullStackedBar)
        {
            series = series.Select(s => s with
            {
                Values = s.Values.Select((v, c) =>
                {
                    double total = series.Sum(x => Math.Abs(x.Values[c] ?? 0));
                    return v is { } value && total > 0 ? value / total * 100 : (double?)null;
                }).ToArray(),
            }).ToList();
        }

        if (pie)
            Pie(parts, chart, categories, series[0], plotWidth, top, bottom, size, format, palette);
        else if (chart.Kind is ChartKind.Bar or ChartKind.StackedBar or ChartKind.FullStackedBar)
            Bars(parts, chart, categories, series, plotWidth, top, bottom, size, format);
        else if (chart.Kind is ChartKind.Scatter or ChartKind.Bubble)
            Scatter(parts, chart, categories, series, arguments, plotWidth, top, bottom, size, format);
        else
            Cartesian(parts, chart, categories, series, plotWidth, top, bottom, size, format);
        return parts;
    }

    private static bool Stacked(ChartKind kind) =>
        kind is ChartKind.StackedColumn or ChartKind.FullStackedColumn or ChartKind.StackedBar or ChartKind.FullStackedBar or ChartKind.StackedArea;

    /// <summary>Yığılmış grafikte her serinin kategori başına alt ve üst ucu (artılar yukarı, eksiler aşağı birikir).</summary>
    private static (double Low, double High)?[][] Stack(IReadOnlyList<Series> series, int n)
    {
        var result = new (double, double)?[series.Count][];
        var positive = new double[n];
        var negative = new double[n];
        for (int s = 0; s < series.Count; s++)
        {
            result[s] = new (double, double)?[n];
            for (int c = 0; c < n; c++)
            {
                if (series[s].Values[c] is not { } v)
                    continue;
                if (v >= 0)
                {
                    result[s][c] = (positive[c], positive[c] + v);
                    positive[c] += v;
                }
                else
                {
                    result[s][c] = (negative[c] + v, negative[c]);
                    negative[c] += v;
                }
            }
        }

        return result;
    }

    /// <summary>Değer ekseninin aralığı: yığılmışta birikmiş toplamlar; <see cref="ChartItem.ValueMin"/> / <see cref="ChartItem.ValueMax"/> ezer.</summary>
    private static (double Min, double Max, double Step) Axis(ChartItem chart, IReadOnlyList<Series> series, int n)
    {
        double[] all = AxisValues(chart, series, n);
        double min = chart.ValueMin ?? Math.Min(0, all.DefaultIfEmpty(0).Min());
        double max = chart.ValueMax ?? Math.Max(0, all.DefaultIfEmpty(0).Max());
        if (chart.Kind is ChartKind.FullStackedColumn or ChartKind.FullStackedBar)
            max = chart.ValueMax ?? Math.Max(100, max);
        if (max - min < 1e-9)
            max = min + 1;
        double step = NiceStep((max - min) / 5);
        return (chart.ValueMin ?? Math.Floor(min / step) * step, chart.ValueMax ?? Math.Ceiling(max / step) * step, step);
    }

    /// <summary>Eksene giren değerler: yığılmışta birikmiş alt / üst uçlar.</summary>
    private static double[] AxisValues(ChartItem chart, IReadOnlyList<Series> series, int n) => Stacked(chart.Kind)
        ? [.. Stack(series, n).SelectMany(s => s).OfType<(double Low, double High)>().SelectMany(p => new[] { p.Low, p.High })]
        : [.. series.SelectMany(s => s.Values).Where(v => v.HasValue).Select(v => v!.Value)];

    /// <summary>
    /// Eksen kırılmaları (sıralı, birleştirilmiş, eksen içine kırpılmış). Elle verilmemişse ve otomatikse: değerler (ve 0)
    /// arasındaki en büyük boşluk eksenin yarısından büyükse o boşluğun %90'ı.
    /// </summary>
    private static List<(double From, double To)> Breaks(ChartItem chart, IReadOnlyList<Series> series, int n, double min, double max)
    {
        List<(double From, double To)> breaks = [.. chart.ScaleBreaks.Where(b => b.To > b.From).Select(b => (Math.Max(b.From, min), Math.Min(b.To, max))).Where(b => b.Item2 > b.Item1)];
        if (breaks.Count == 0 && chart.AutoScaleBreaks)
        {
            List<double> points = [.. AxisValues(chart, series, n).Append(Math.Clamp(0, min, max)).Distinct().Order()];
            (double low, double high) = (0, 0);
            for (int i = 0; i + 1 < points.Count; i++)
            {
                if (points[i + 1] - points[i] > high - low)
                    (low, high) = (points[i], points[i + 1]);
            }

            if (high - low >= (max - min) * 0.5)
                breaks.Add((low + ((high - low) * 0.05), high - ((high - low) * 0.05)));
        }

        breaks.Sort();
        var merged = new List<(double From, double To)>();
        foreach ((double from, double to) in breaks)
        {
            if (merged.Count > 0 && from <= merged[^1].To)
                merged[^1] = (merged[^1].From, Math.Max(merged[^1].To, to));
            else
                merged.Add((from, to));
        }

        // Görünür aralık kalmalı.
        return merged.Sum(b => b.To - b.From) < (max - min) * 0.98 ? merged : [];
    }

    /// <summary>Kırık eksenin tikleri: her görünür parça kendi adımıyla (payına göre en az bir aralık).</summary>
    private static (List<double> Ticks, double Step) BrokenTicks(List<(double From, double To)> breaks, double min, double max)
    {
        var edges = new List<(double Low, double High)>();
        double start = min;
        foreach ((double from, double to) in breaks)
        {
            edges.Add((start, from));
            start = to;
        }

        edges.Add((start, max));
        double visible = edges.Sum(e => e.High - e.Low);
        var ticks = new List<double>();
        double smallest = double.MaxValue;
        foreach ((double low, double high) in edges)
        {
            if (high - low <= 0)
                continue;
            int count = Math.Max(1, (int)Math.Round(5 * (high - low) / visible));
            double step = NiceStep((high - low) / count);
            smallest = Math.Min(smallest, step);
            for (double tick = Math.Ceiling((low - 1e-9) / step) * step; tick <= high + 1e-9 && ticks.Count < 60; tick += step)
                ticks.Add(Math.Round(tick, 10));
        }

        return (ticks.Distinct().ToList(), smallest == double.MaxValue ? 1 : smallest);
    }

    /// <summary>Kırılma işareti: aralığın boşluğu beyaz bant, iki kenarında zikzak çizgi.</summary>
    private static void BreakMarks(List<PrintedElement> parts, List<(double From, double To)> breaks, double left, double right, Func<double, double> y)
    {
        foreach ((double from, double to) in breaks)
        {
            double a = y(from), b = y(to), top = Math.Min(a, b), bottom = Math.Max(a, b);
            parts.Add(new PrintedRectangle(left - 2, top, right - left + 4, bottom - top) { Fill = "#FFFFFF", IsDecoration = true });
            foreach (double edge in new[] { top, bottom })
            {
                var zigzag = new List<PrintedPoint>();
                for (double x = left - 2, k = 0; x <= right + 2.01; x += 3, k++)
                    zigzag.Add(new PrintedPoint(x, edge + (k % 2 == 0 ? -1 : 1)));
                parts.Add(Path(zigzag, closed: false, fill: null, stroke: AxisColor, 0.6));
            }
        }
    }

    /// <summary>Kategori ortalarından geçen yumuşak eğri (Catmull-Rom; uçlar sabit).</summary>
    private static List<PrintedPoint> Smooth(List<PrintedPoint> points)
    {
        if (points.Count < 3)
            return points;
        var result = new List<PrintedPoint>();
        for (int i = 0; i < points.Count - 1; i++)
        {
            PrintedPoint p0 = points[Math.Max(0, i - 1)], p1 = points[i], p2 = points[i + 1], p3 = points[Math.Min(points.Count - 1, i + 2)];
            for (int k = 0; k < 8; k++)
            {
                double t = k / 8.0, t2 = t * t, t3 = t2 * t;
                double x = 0.5 * ((2 * p1.X) + ((-p0.X + p2.X) * t) + (((2 * p0.X) - (5 * p1.X) + (4 * p2.X) - p3.X) * t2) + ((-p0.X + (3 * p1.X) - (3 * p2.X) + p3.X) * t3));
                double y = 0.5 * ((2 * p1.Y) + ((-p0.Y + p2.Y) * t) + (((2 * p0.Y) - (5 * p1.Y) + (4 * p2.Y) - p3.Y) * t2) + ((-p0.Y + (3 * p1.Y) - (3 * p2.Y) + p3.Y) * t3));
                result.Add(new PrintedPoint(x, y));
            }
        }

        result.Add(points[^1]);
        return result;
    }

    // ---------------------------------------------------------------- sütun, çizgi, alan

    private static void Cartesian(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series,
        double width, double top, double bottom, double size, Func<double, string, string> format, bool categoryLabels = true)
    {
        double line = size * TextLayout.LineFactor;
        int n = categories.Count;

        // Paneller: farklı panel numaralı seriler alt alta, her biri kendi değer ekseniyle; kategoriler en alttakinde.
        int[] panes = [.. series.Select(s => s.Pane).Distinct().Order()];
        if (panes.Length > 1 && categoryLabels && !Stacked(chart.Kind))
        {
            double gap = Math.Max(0, chart.PaneDistance);
            double labels = line + 2 + (string.IsNullOrWhiteSpace(chart.CategoryAxisTitle) ? 0 : line + 1);
            double each = (bottom - top - labels - (gap * (panes.Length - 1))) / panes.Length;
            if (each >= 3 * line)
            {
                for (int p = 0; p < panes.Length; p++)
                {
                    bool last = p == panes.Length - 1;
                    double paneTop = top + (p * (each + gap));
                    List<Series> own = [.. series.Where(s => s.Pane == panes[p])];
                    // Sabit çizgiler ilk panelde; seri adı verilmiş notlar kendi panelinde, adsızlar ilk panelde.
                    ChartItem paneChart = chart with
                    {
                        ConstantLines = p == 0 ? chart.ConstantLines : [],
                        Annotations = [.. chart.Annotations.Where(a => a.Series is null ? p == 0 : own.Any(s => s.Caption == a.Series))],
                    };
                    Cartesian(parts, paneChart, categories, own, width, paneTop, last ? bottom : paneTop + each, size, format, categoryLabels: last);
                }

                return;
            }
        }

        // İkincil eksen: yığılmamış türlerde sağda ayrı ölçek (birincil eksen kalan serilerle).
        bool dual = !Stacked(chart.Kind) && series.Any(s => s.Secondary) && series.Any(s => !s.Secondary);
        IReadOnlyList<Series> primary = dual ? series.Where(s => !s.Secondary).ToList() : series;
        (double min, double max, double step) = Axis(chart, primary, n);
        (double min2, double max2, double step2) = dual ? Axis(chart with { ValueMin = null, ValueMax = null, Kind = ChartKind.Line }, series.Where(s => s.Secondary).ToList(), n) : (0, 1, 1);
        // Logaritmik eksen: 10'un kuvvetleri (yığılmamış türlerde, pozitif değerler).
        bool log = chart.ValueLogarithmic && !Stacked(chart.Kind) && series.Any(s => s.Values.Any(v => v > 0));
        if (log)
        {
            double[] positive = series.SelectMany(s => s.Values).Where(v => v > 0).Select(v => v!.Value).ToArray();
            min = chart.ValueMin is > 0 ? chart.ValueMin.Value : Math.Pow(10, Math.Floor(Math.Log10(positive.Min())));
            max = chart.ValueMax is > 0 ? chart.ValueMax.Value : Math.Pow(10, Math.Ceiling(Math.Log10(positive.Max())));
            if (max <= min)
                max = min * 10;
        }

        // Eksen kırılmaları: birincil, logaritmik olmayan eksende; her görünür parça kendi tikleriyle.
        List<(double From, double To)> breaks = log ? [] : Breaks(chart, primary, n, min, max);
        List<double>? brokenTicks = null;
        if (breaks.Count > 0)
            (brokenTicks, step) = BrokenTicks(breaks, min, max);

        string valueFormat = chart.Format ?? (chart.Kind == ChartKind.FullStackedColumn ? "0'%'" : log ? "#,##0.###" : AutoFormat(step));
        List<double> ticks = log
            ? Enumerable.Range((int)Math.Floor(Math.Log10(min)), (int)Math.Ceiling(Math.Log10(max)) - (int)Math.Floor(Math.Log10(min)) + 1).Select(e => Math.Pow(10, e)).Where(t => t >= min - 1e-12 && t <= max + 1e-9).ToList()
            : brokenTicks ?? Ticks(min, max, step);
        double labelWidth = ticks.Max(t => TextLayout.Width(format(t, valueFormat), false, size)) + 3;
        double titleWidth = string.IsNullOrWhiteSpace(chart.ValueAxisTitle) ? 0 : line + 2;
        double categoryTitle = string.IsNullOrWhiteSpace(chart.CategoryAxisTitle) ? 0 : line + 1;

        string secondaryFormat = chart.Format ?? AutoFormat(step2);
        List<double> ticks2 = dual ? Ticks(min2, max2, step2) : [];
        double labelWidth2 = dual ? ticks2.Max(t => TextLayout.Width(format(t, secondaryFormat), false, size)) + 3 : 0;
        double plotLeft = Pad + titleWidth + labelWidth;
        double plotRight = width - Pad - labelWidth2;
        double plotTop = top + (chart.ShowValues ? line : line / 2);
        double plotBottom = categoryLabels ? bottom - line - 2 - categoryTitle : bottom;
        if (plotRight - plotLeft < 10 || plotBottom - plotTop < 10)
            return;
        // Eksen oranı (0 altta, 1 üstte); ters eksende yukarıdan aşağı. Kırılmalar eksende sabit boşluk (8 pt) kaplar.
        double gapFraction = breaks.Count == 0 ? 0 : Math.Min(0.3 / breaks.Count, 8 / (plotBottom - plotTop));
        double visibleSpan = (max - min) - breaks.Sum(b => b.To - b.From);
        double Linear(double value)
        {
            value = Math.Clamp(value, min, max);
            if (breaks.Count == 0)
                return (value - min) / (max - min);
            double below = value - min, extra = 0;
            foreach ((double from, double to) in breaks)
            {
                if (value >= to)
                {
                    below -= to - from;
                    extra += gapFraction;
                }
                else if (value > from)
                {
                    below -= value - from;
                    extra += gapFraction / 2; // kırılmanın içindeki değer boşluğun ortasında
                    break;
                }
                else
                {
                    break;
                }
            }

            return (below / visibleSpan * (1 - (breaks.Count * gapFraction))) + extra;
        }

        double Fraction(double value) => log
            ? (value <= 0 ? 0 : (Math.Log10(Math.Clamp(value, min, max)) - Math.Log10(min)) / (Math.Log10(max) - Math.Log10(min)))
            : Linear(value);
        double Y(double value) => chart.ValueReversed
            ? plotTop + (Fraction(value) * (plotBottom - plotTop))
            : plotBottom - (Fraction(value) * (plotBottom - plotTop));
        double Y2(double value)
        {
            double fraction = (Math.Clamp(value, min2, max2) - min2) / (max2 - min2);
            return chart.ValueReversed ? plotTop + (fraction * (plotBottom - plotTop)) : plotBottom - (fraction * (plotBottom - plotTop));
        }

        Func<double, double> AxisOf(int s) => series[s].Secondary && dual ? Y2 : Y;
        foreach (double tick in ticks2)
            parts.Add(Label(plotRight + 3, Y2(tick) - (line / 2), labelWidth2 - 3, format(tick, secondaryFormat), size, TextAlign.Left));

        if (titleWidth > 0)
            parts.Add(Label(Pad, plotTop, line, chart.ValueAxisTitle!, size, TextAlign.Center) with { Height = plotBottom - plotTop, Angle = 90 });
        if (categoryTitle > 0 && categoryLabels)
            parts.Add(Label(plotLeft, plotBottom + line + 2, plotRight - plotLeft, chart.CategoryAxisTitle!, size, TextAlign.Center));

        // Dönüşümlü şeritler: iki tik arası bir dolu bir boş.
        if (chart.Interlaced)
        {
            for (int t = 0; t + 1 < ticks.Count; t += 2)
            {
                double a = Y(ticks[t]), b = Y(ticks[t + 1]);
                parts.Add(new PrintedRectangle(plotLeft, Math.Min(a, b), plotRight - plotLeft, Math.Abs(a - b)) { Fill = "#F4F5F7", IsDecoration = true });
            }
        }

        foreach (double tick in ticks)
        {
            double y = Y(tick);
            if (chart.ShowGridLines)
                parts.Add(new PrintedLine(plotLeft, y, plotRight - plotLeft, 0) { Color = GridColor, Thickness = 0.5, IsDecoration = true });
            parts.Add(Label(Pad + titleWidth, y - (line / 2), labelWidth - 3, format(tick, valueFormat), size, TextAlign.Right));
        }

        double zero = log ? Y(min) : Y(Math.Clamp(0, min, max));
        parts.Add(new PrintedLine(plotLeft, zero, plotRight - plotLeft, 0) { Color = AxisColor, Thickness = 0.75, IsDecoration = true });

        double slot = (plotRight - plotLeft) / n;
        for (int c = 0; c < n && categoryLabels; c++)
            parts.Add(Label(plotLeft + (c * slot), plotBottom + 2, slot, Fit(categories[c], slot - 2, size), size, TextAlign.Center));

        if (chart.Kind is ChartKind.Column or ChartKind.StackedColumn or ChartKind.FullStackedColumn)
        {
            bool stacked = chart.Kind != ChartKind.Column;
            (double Low, double High)?[][] stack = stacked ? Stack(series, n) : [];
            double group = slot * 0.72;
            double bar = stacked ? group : group / series.Count;
            for (int s = 0; s < series.Count; s++)
            {
                Func<double, double> SY = AxisOf(s);
                for (int c = 0; c < n; c++)
                {
                    if (series[s].Values[c] is not { } value)
                        continue;
                    double x = plotLeft + (c * slot) + ((slot - group) / 2) + (stacked ? 0 : s * bar);
                    (double low, double high) = stacked ? stack[s][c]!.Value : (Math.Min(0, value), Math.Max(0, value));
                    double barTop = Math.Min(SY(high), SY(low)), barBottom = Math.Max(SY(high), SY(low)); // ters eksende de üst < alt
                    parts.Add(new PrintedRectangle(x, barTop, Math.Max(0.5, bar - 0.5), Math.Max(0.1, barBottom - barTop)) { Fill = series[s].Color, IsDecoration = true });
                    if (chart.ShowValues)
                    {
                        double valueWidth = chart.LabelPattern is { Length: > 0 } ? slot : bar + 20;
                        double labelY = stacked || chart.LabelPosition == ChartLabelPosition.Center
                            ? ((barTop + barBottom) / 2) - (line / 2)
                            : chart.LabelPosition == ChartLabelPosition.Inside ? Math.Min(barTop, barBottom) + 1 : Math.Min(barTop, barBottom) - line;
                        parts.Add(Label(x + (bar / 2) - (valueWidth / 2), labelY, valueWidth, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Center));
                    }
                }
            }

            BreakMarks(parts, breaks, plotLeft, plotRight, Y);
            ConstantLines(parts, chart, plotLeft, plotRight, plotTop, plotBottom, Y, size, valueFormat, format);
            Annotations(parts, chart, categories, series, c => plotLeft + ((c + 0.5) * slot), AxisOf, size);
            return;
        }

        // Çizgi, eğri, nokta ve alan: noktalar kategori ortalarında
        (double Low, double High)?[][] areas = chart.Kind == ChartKind.StackedArea ? Stack(series, n) : [];
        for (int s = 0; s < series.Count; s++)
        {
            Func<double, double> SY = AxisOf(s);
            var points = new List<PrintedPoint>();
            var floor = new List<PrintedPoint>();
            for (int c = 0; c < n; c++)
            {
                if (series[s].Values[c] is not { } value)
                    continue;
                double x = plotLeft + ((c + 0.5) * slot);
                if (chart.Kind == ChartKind.StackedArea && areas[s][c] is { } span)
                {
                    points.Add(new PrintedPoint(x, Y(value >= 0 ? span.High : span.Low)));
                    floor.Add(new PrintedPoint(x, Y(value >= 0 ? span.Low : span.High)));
                }
                else
                {
                    points.Add(new PrintedPoint(x, SY(value)));
                }
            }

            if (points.Count == 0)
                continue;
            List<PrintedPoint> curve = chart.Kind switch
            {
                ChartKind.Spline => Smooth(points),
                ChartKind.StepLine => Steps(points),
                _ => points,
            };
            if (chart.Kind is ChartKind.Area or ChartKind.StackedArea && points.Count > 1)
            {
                var area = new List<PrintedPoint>();
                if (chart.Kind == ChartKind.StackedArea)
                {
                    area.AddRange(points);
                    area.AddRange(Enumerable.Reverse(floor));
                }
                else
                {
                    area.Add(new PrintedPoint(points[0].X, zero));
                    area.AddRange(points);
                    area.Add(new PrintedPoint(points[^1].X, zero));
                }

                parts.Add(Path(area, closed: true, fill: chart.Kind == ChartKind.StackedArea ? series[s].Color : Tint(series[s].Color), stroke: null, 0));
            }

            if (curve.Count > 1 && chart.Kind != ChartKind.Point && chart.Kind != ChartKind.StackedArea)
                parts.Add(Path(curve, closed: false, fill: null, stroke: series[s].Color, series[s].LineWidth is { } lineWidth and > 0 ? lineWidth : 1.5) with { Dash = series[s].Dash });
            if (chart.Kind != ChartKind.StackedArea && series[s].Marker != ChartMarker.None)
            {
                double dot = series[s].MarkerSize is { } markerSize and > 0 ? markerSize : chart.Kind == ChartKind.Point ? 4 : 3;
                foreach (PrintedPoint point in points)
                    parts.Add(Marker(series[s].Marker, point, dot, series[s].Color));
            }

            if (chart.ShowValues)
            {
                for (int c = 0, p = 0; c < n; c++)
                {
                    if (series[s].Values[c] is not { } value)
                        continue;
                    parts.Add(Label(plotLeft + (c * slot), points[p++].Y - line - 1, slot, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Center));
                }
            }
        }

        BreakMarks(parts, breaks, plotLeft, plotRight, Y);
        ConstantLines(parts, chart, plotLeft, plotRight, plotTop, plotBottom, Y, size, valueFormat, format);
        Annotations(parts, chart, categories, series, c => plotLeft + ((c + 0.5) * slot), AxisOf, size);
    }

    /// <summary>Nokta işareti: kare (varsayılan), daire, eşkenar dörtgen, üçgen (dolu).</summary>
    internal static PrintedElement Marker(ChartMarker marker, PrintedPoint at, double size, string color)
    {
        double r = size / 2;
        List<PrintedPoint> outline = marker switch
        {
            ChartMarker.Circle => [.. Enumerable.Range(0, 16).Select(i => new PrintedPoint(at.X + (r * Math.Cos(i * Math.PI / 8)), at.Y + (r * Math.Sin(i * Math.PI / 8))))],
            ChartMarker.Diamond => [new(at.X, at.Y - r), new(at.X + r, at.Y), new(at.X, at.Y + r), new(at.X - r, at.Y)],
            ChartMarker.Triangle => [new(at.X, at.Y - r), new(at.X + r, at.Y + r), new(at.X - r, at.Y + r)],
            _ => [],
        };
        return outline.Count == 0
            ? new PrintedRectangle(at.X - r, at.Y - r, size, size) { Fill = color, IsDecoration = true }
            : Path(outline, closed: true, fill: color, stroke: null, 0);
    }

    /// <summary>Not etiketleri: noktanın üstünde kısa çizgi ve kutulu metin (kategori / seri eşleşmezse atlanır).</summary>
    private static void Annotations(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series,
        Func<int, double> x, Func<int, Func<double, double>> axis, double size)
    {
        double line = size * TextLayout.LineFactor;
        foreach (ChartAnnotation note in chart.Annotations)
        {
            int c = categories.ToList().FindIndex(k => string.Equals(k, note.Category, StringComparison.OrdinalIgnoreCase));
            int s = note.Series is null ? 0 : series.ToList().FindIndex(r => string.Equals(r.Caption, note.Series, StringComparison.OrdinalIgnoreCase));
            if (c < 0 || s < 0 || s >= series.Count || series[s].Values[c] is not { } value || string.IsNullOrWhiteSpace(note.Text))
                continue;
            double px = x(c), py = axis(s)(value);
            double textWidth = TextLayout.Width(note.Text, false, size) + 6;
            double boxTop = Math.Max(0, py - 10 - line - 2);
            parts.Add(new PrintedLine(px, py - 1, 0, -(py - 1 - (boxTop + line + 2))) { Color = note.Color, Thickness = 0.5, IsDecoration = true });
            parts.Add(new PrintedRectangle(px - (textWidth / 2), boxTop, textWidth, line + 2) { Fill = "#FFFFFF", BorderColor = note.Color, BorderWidth = 0.5, IsDecoration = true });
            parts.Add(Label(px - (textWidth / 2), boxTop + 1, textWidth, note.Text, size, TextAlign.Center, color: note.Color));
        }
    }

    /// <summary>Basamaklı çizgi: her nokta bir sonrakinin x'ine kadar yatay, sonra dikey.</summary>
    private static List<PrintedPoint> Steps(List<PrintedPoint> points)
    {
        var steps = new List<PrintedPoint>(points.Count * 2);
        for (int i = 0; i < points.Count; i++)
        {
            if (i > 0)
                steps.Add(new PrintedPoint(points[i].X, points[i - 1].Y));
            steps.Add(points[i]);
        }

        return steps;
    }

    /// <summary>Sabit çizgiler: çizim alanı boyunca kesik çizgi, sağ üstünde etiket (çizim alanı dışındakiler atlanır).</summary>
    private static void ConstantLines(
        List<PrintedElement> parts, ChartItem chart, double left, double right, double top, double bottom, Func<double, double> y, double size,
        string valueFormat, Func<double, string, string> format)
    {
        double line = size * TextLayout.LineFactor;
        foreach (ChartConstantLine constant in chart.ConstantLines)
        {
            double at = y(constant.Value);
            if (at < top - 0.01 || at > bottom + 0.01)
                continue;
            parts.Add(new PrintedLine(left, at, right - left, 0) { Color = constant.Color, Thickness = 1, Dash = LineDash.Dash, IsDecoration = true });
            string label = constant.Label ?? format(constant.Value, valueFormat);
            parts.Add(Label(left, at - line, right - left - 2, label, size, TextAlign.Right, color: constant.Color));
        }
    }

    // ---------------------------------------------------------------- yatay çubuk

    private static void Bars(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series,
        double width, double top, double bottom, double size, Func<double, string, string> format)
    {
        double line = size * TextLayout.LineFactor;
        int n = categories.Count;
        (double min, double max, double step) = Axis(chart, series, n);
        string valueFormat = chart.Format ?? (chart.Kind == ChartKind.FullStackedBar ? "0'%'" : AutoFormat(step));
        List<double> ticks = Ticks(min, max, step);
        double categoryWidth = Math.Min(width * 0.35, categories.Max(c => TextLayout.Width(c, false, size)) + 4);
        double valueTitle = string.IsNullOrWhiteSpace(chart.ValueAxisTitle) ? 0 : line + 1;

        double plotLeft = Pad + categoryWidth;
        double plotRight = width - Pad - (chart.ShowValues ? TextLayout.Width(format(max, valueFormat), false, size) + 4 : 6);
        double plotTop = top;
        double plotBottom = bottom - line - 2 - valueTitle;
        if (plotRight - plotLeft < 10 || plotBottom - plotTop < 10)
            return;
        double X(double value)
        {
            double fraction = (Math.Clamp(value, min, max) - min) / (max - min);
            return chart.ValueReversed ? plotRight - (fraction * (plotRight - plotLeft)) : plotLeft + (fraction * (plotRight - plotLeft));
        }

        if (valueTitle > 0)
            parts.Add(Label(plotLeft, plotBottom + line + 2, plotRight - plotLeft, chart.ValueAxisTitle!, size, TextAlign.Center));
        foreach (double tick in ticks)
        {
            double x = X(tick);
            if (chart.ShowGridLines)
                parts.Add(new PrintedLine(x, plotTop, 0, plotBottom - plotTop) { Color = GridColor, Thickness = 0.5, IsDecoration = true });
            parts.Add(Label(x - 25, plotBottom + 2, 50, format(tick, valueFormat), size, TextAlign.Center));
        }

        double zero = X(Math.Clamp(0, min, max));
        parts.Add(new PrintedLine(zero, plotTop, 0, plotBottom - plotTop) { Color = AxisColor, Thickness = 0.75, IsDecoration = true });

        bool stacked = chart.Kind != ChartKind.Bar;
        (double Low, double High)?[][] stack = stacked ? Stack(series, n) : [];
        double slot = (plotBottom - plotTop) / n;
        double group = slot * 0.72;
        double bar = stacked ? group : group / series.Count;
        for (int c = 0; c < n; c++)
        {
            parts.Add(Label(Pad, plotTop + (c * slot) + ((slot - line) / 2), categoryWidth - 4, Fit(categories[c], categoryWidth - 4, size), size, TextAlign.Right));
            for (int s = 0; s < series.Count; s++)
            {
                if (series[s].Values[c] is not { } value)
                    continue;
                double y = plotTop + (c * slot) + ((slot - group) / 2) + (stacked ? 0 : s * bar);
                (double low, double high) = stacked ? stack[s][c]!.Value : (Math.Min(0, value), Math.Max(0, value));
                double left = Math.Min(X(low), X(high)), right = Math.Max(X(low), X(high));
                parts.Add(new PrintedRectangle(left, y, Math.Max(0.1, right - left), Math.Max(0.5, bar - 0.5)) { Fill = series[s].Color, IsDecoration = true });
                if (chart.ShowValues)
                {
                    double labelX = stacked ? left + 1 : right + 2;
                    parts.Add(Label(labelX, y + ((bar - line) / 2), chart.LabelPattern is { Length: > 0 } ? 120 : 60, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Left));
                }
            }
        }
    }

    // ---------------------------------------------------------------- saçılım ve kabarcık

    /// <summary>
    /// Sayısal X ekseni (kategori değerleri), Y değer ekseni; noktalar birleştirilmez. Kabarcıkta yarıçap ağırlığın kareköküyle
    /// orantılı (en büyüğü çizim alanının onda biri). Sayıya çevrilemeyen kategori atlanır.
    /// </summary>
    private static void Scatter(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, IReadOnlyList<Series> series, IReadOnlyList<double?>? arguments,
        double width, double top, double bottom, double size, Func<double, string, string> format)
    {
        double line = size * TextLayout.LineFactor;
        int n = categories.Count;
        double?[] xs = Enumerable.Range(0, n).Select(c => arguments is not null && c < arguments.Count ? arguments[c] : c).ToArray();
        double[] known = xs.OfType<double>().ToArray();
        if (known.Length == 0)
        {
            parts.Add(Label(0, ((top + bottom) / 2) - (line / 2), width, chart.EmptyText ?? ReportText.Get("Veri yok"), size, TextAlign.Center, color: AxisColor));
            return;
        }

        (double min, double max, double step) = Axis(chart, series, n);
        double xLow = known.Min(), xHigh = known.Max();
        if (xHigh - xLow < 1e-9)
        {
            xLow -= 1;
            xHigh += 1;
        }

        double xStep = NiceStep((xHigh - xLow) / 5);
        xLow = Math.Floor(xLow / xStep) * xStep;
        xHigh = Math.Ceiling(xHigh / xStep) * xStep;
        string valueFormat = chart.Format ?? AutoFormat(step);
        string argumentFormat = AutoFormat(xStep);
        List<double> ticks = Ticks(min, max, step);
        double labelWidth = ticks.Max(t => TextLayout.Width(format(t, valueFormat), false, size)) + 3;
        double titleWidth = string.IsNullOrWhiteSpace(chart.ValueAxisTitle) ? 0 : line + 2;
        double categoryTitle = string.IsNullOrWhiteSpace(chart.CategoryAxisTitle) ? 0 : line + 1;

        double plotLeft = Pad + titleWidth + labelWidth;
        double plotRight = width - Pad - 6;
        double plotTop = top + (line / 2);
        double plotBottom = bottom - line - 2 - categoryTitle;
        if (plotRight - plotLeft < 10 || plotBottom - plotTop < 10)
            return;
        double Y(double value)
        {
            double fraction = (Math.Clamp(value, min, max) - min) / (max - min);
            return chart.ValueReversed ? plotTop + (fraction * (plotBottom - plotTop)) : plotBottom - (fraction * (plotBottom - plotTop));
        }

        double X(double value)
        {
            double fraction = (Math.Clamp(value, xLow, xHigh) - xLow) / (xHigh - xLow);
            return chart.CategoryReversed ? plotRight - (fraction * (plotRight - plotLeft)) : plotLeft + (fraction * (plotRight - plotLeft));
        }

        if (titleWidth > 0)
            parts.Add(Label(Pad, plotTop, line, chart.ValueAxisTitle!, size, TextAlign.Center) with { Height = plotBottom - plotTop, Angle = 90 });
        if (categoryTitle > 0)
            parts.Add(Label(plotLeft, plotBottom + line + 2, plotRight - plotLeft, chart.CategoryAxisTitle!, size, TextAlign.Center));
        if (chart.Interlaced)
        {
            for (int t = 0; t + 1 < ticks.Count; t += 2)
            {
                double a = Y(ticks[t]), b = Y(ticks[t + 1]);
                parts.Add(new PrintedRectangle(plotLeft, Math.Min(a, b), plotRight - plotLeft, Math.Abs(a - b)) { Fill = "#F4F5F7", IsDecoration = true });
            }
        }

        foreach (double tick in ticks)
        {
            double y = Y(tick);
            if (chart.ShowGridLines)
                parts.Add(new PrintedLine(plotLeft, y, plotRight - plotLeft, 0) { Color = GridColor, Thickness = 0.5, IsDecoration = true });
            parts.Add(Label(Pad + titleWidth, y - (line / 2), labelWidth - 3, format(tick, valueFormat), size, TextAlign.Right));
        }

        foreach (double tick in Ticks(xLow, xHigh, xStep))
        {
            double x = X(tick);
            if (chart.ShowGridLines)
                parts.Add(new PrintedLine(x, plotTop, 0, plotBottom - plotTop) { Color = GridColor, Thickness = 0.5, IsDecoration = true });
            parts.Add(Label(x - 25, plotBottom + 2, 50, format(tick, argumentFormat), size, TextAlign.Center));
        }

        parts.Add(new PrintedLine(plotLeft, plotBottom, plotRight - plotLeft, 0) { Color = AxisColor, Thickness = 0.75, IsDecoration = true });
        parts.Add(new PrintedLine(plotLeft, plotTop, 0, plotBottom - plotTop) { Color = AxisColor, Thickness = 0.75, IsDecoration = true });

        bool bubble = chart.Kind == ChartKind.Bubble;
        double heaviest = bubble ? series.SelectMany(s => s.Weights ?? []).Where(w => w > 0).Select(w => w!.Value).DefaultIfEmpty(1).Max() : 1;
        double largest = Math.Min(plotRight - plotLeft, plotBottom - plotTop) / 10;
        for (int s = 0; s < series.Count; s++)
        {
            for (int c = 0; c < n; c++)
            {
                if (series[s].Values[c] is not { } value || xs[c] is not { } argument)
                    continue;
                double x = X(argument), y = Y(value);
                if (bubble)
                {
                    double weight = series[s].Weights is { } w && c < w.Length && w[c] is > 0 ? w[c]!.Value : 0;
                    double radius = Math.Max(1.5, largest * Math.Sqrt(weight / heaviest));
                    var circle = Enumerable.Range(0, 24).Select(k => new PrintedPoint(x + (radius * Math.Cos(k * Math.PI / 12)), y + (radius * Math.Sin(k * Math.PI / 12)))).ToList();
                    parts.Add(Path(circle, closed: true, fill: Tint(series[s].Color), stroke: series[s].Color, 0.75));
                }
                else
                {
                    parts.Add(new PrintedRectangle(x - 2, y - 2, 4, 4) { Fill = series[s].Color, IsDecoration = true });
                }

                if (chart.ShowValues)
                    parts.Add(Label(x - 30, y - line - 2, 60, ValueText(chart, categories[c], series[s], value, valueFormat, format), size, TextAlign.Center));
            }
        }

        ConstantLines(parts, chart, plotLeft, plotRight, plotTop, plotBottom, Y, size, valueFormat, format);
    }

    // ---------------------------------------------------------------- pasta ve halka

    private static void Pie(
        List<PrintedElement> parts, ChartItem chart, IReadOnlyList<string> categories, Series series,
        double width, double top, double bottom, double size, Func<double, string, string> format, string[] palette)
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

        double angle = (-Math.PI / 2) + (chart.PieRotation * Math.PI / 180); // saat 12'den (+ döndürme)
        double direction = chart.PieClockwise ? 1 : -1;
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
                double a = angle + (direction * sweep * i / steps);
                points.Add(new PrintedPoint(cx + (radius * Math.Cos(a)), cy + (radius * Math.Sin(a))));
            }

            if (inner > 0)
            {
                for (int i = steps; i >= 0; i--)
                {
                    double a = angle + (direction * sweep * i / steps);
                    points.Add(new PrintedPoint(cx + (inner * Math.Cos(a)), cy + (inner * Math.Sin(a))));
                }
            }

            parts.Add(Path(points, closed: true, fill: palette[c % palette.Length], stroke: "#FFFFFF", 0.75));
            if (chart.ShowValues && sweep > 0.25)
            {
                double middle = angle + (direction * sweep / 2);
                double distance = inner > 0 ? (radius + inner) / 2 : radius * 0.65;
                bool patterned = chart.LabelPattern is { Length: > 0 };
                string text = patterned ? ValueText(chart, categories[c], series, value, chart.Format ?? "N0", format) : format(value / total, "P0");
                double labelWidth = patterned ? 80 : 40;
                parts.Add(Label(cx + (distance * Math.Cos(middle)) - (labelWidth / 2), cy + (distance * Math.Sin(middle)) - (line / 2), labelWidth, text, size, TextAlign.Center, color: "#FFFFFF", bold: true));
            }

            angle += direction * sweep;
        }
    }

    // ---------------------------------------------------------------- yardımcılar

    /// <summary>Gösterge: renk kutusu + ad, sığmazsa alt satıra; yüksekliği döner. <paramref name="edge"/> üst ya da alt kenar.</summary>
    private static double Legend(List<PrintedElement> parts, List<(string Text, string Color)> entries, double width, double edge, double size, bool fromTop)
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
        double y = fromTop ? edge : edge - height + 2;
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

    /// <summary>Sağdaki gösterge: alt alta renk kutusu + ad; genişliği döner.</summary>
    private static double RightLegend(List<PrintedElement> parts, List<(string Text, string Color)> entries, double width, double top, double bottom, double size)
    {
        double line = size * TextLayout.LineFactor;
        double legendWidth = Math.Min(width * 0.35, entries.Select(e => TextLayout.Width(e.Text, false, size)).DefaultIfEmpty(0).Max() + 6 + 3 + Pad + 4);
        double left = width - legendWidth;
        double y = Math.Max(top, ((top + bottom) / 2) - (entries.Count * line / 2));
        foreach ((string text, string color) in entries)
        {
            if (y + line > bottom)
                break;
            parts.Add(new PrintedRectangle(left, y + ((line - 6) / 2), 6, 6) { Fill = color, IsDecoration = true });
            parts.Add(Label(left + 9, y, legendWidth - 9 - Pad, Fit(text, legendWidth - 9 - Pad, size), size, TextAlign.Left));
            y += line;
        }

        return legendWidth;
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

    /// <summary>Adımın ondalık hanesi kadar: 0.25 → N2, 5 → N0.</summary>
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

/// <summary>Grafik paletleri (<see cref="ChartPalette"/>).</summary>
internal static class ChartPalettes
{
    private static readonly string[] Office = ["#4472C4", "#ED7D31", "#A5A5A5", "#FFC000", "#5B9BD5", "#70AD47", "#264478", "#9E480E", "#636363", "#997300"];

    private static readonly string[] Pastel = ["#A6CEE3", "#B2DF8A", "#FB9A99", "#FDBF6F", "#CAB2D6", "#FFFF99", "#8DD3C7", "#BEBADA", "#FB8072", "#80B1D3"];

    private static readonly string[] Bright = ["#E6194B", "#3CB44B", "#FFE119", "#4363D8", "#F58231", "#911EB4", "#46F0F0", "#F032E6", "#BCF60C", "#FABEBE"];

    private static readonly string[] Grayscale = ["#252525", "#525252", "#737373", "#969696", "#BDBDBD", "#D9D9D9", "#404040", "#636363", "#858585", "#A8A8A8"];

    public static string[] Of(ChartPalette palette) => palette switch
    {
        ChartPalette.Office => Office,
        ChartPalette.Pastel => Pastel,
        ChartPalette.Bright => Bright,
        ChartPalette.Grayscale => Grayscale,
        _ => ChartLayout.Palette,
    };
}
