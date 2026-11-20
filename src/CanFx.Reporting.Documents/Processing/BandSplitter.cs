// Processing/BandSplitter.cs: Sayfaya sığmayan bandı bölme: kesim çizgisi, metnin satırlardan bölünmesi, kalan parça.
namespace CanFx.Reporting.Documents;

/// <summary>
/// Bandı verilen yükseklikten ikiye böler (FastReport'taki CanBreak). Kesim çizgisi bölünemeyen öğelerin üstüne çekilir:
/// <list type="bullet">
/// <item>Metin satır sınırından bölünür: sığan satırlar bu sayfada, kalanlar sonraki parçanın başında.</item>
/// <item>Dikdörtgen (arka plan, çerçeve) ve dikey çizgi iki parçaya kesilir.</item>
/// <item>Yatay/eğik çizgi, tek satırlık metin (tablo hücresi) ve bütün satırları zaten sığan ya da tek satırı bile sığmayan
/// metin kutusu bölünmez: kesim onların üstüne çekilir.</item>
/// </list>
/// Kesim sıfıra inerse (bölünemeyen öğe sayfadan uzun) öğeler bu parçada bırakılır: sonsuz döngü yerine taşma.
/// Koordinatlar bandın içinde (pt, bandın üstü 0).
/// </summary>
internal static class BandSplitter
{
    private const double Tolerance = 0.01;

    /// <summary>Bölme sonucu: ilk parça kesime kadar; kalanın koordinatları 0'dan başlar.</summary>
    /// <param name="First">Bu sayfaya basılacak öğeler.</param>
    /// <param name="FirstHeight">İlk parçanın yüksekliği (kesim).</param>
    /// <param name="Rest">Sonraki parçanın öğeleri.</param>
    /// <param name="RestHeight">Sonraki parçanın yüksekliği.</param>
    /// <param name="Forced">Uygun kesim bulunamadı (bölünemeyen öğe üstte): sayfada başka içerik varsa yeni sayfada denenmeli.</param>
    internal sealed record Split(IReadOnlyList<PrintedElement> First, double FirstHeight, IReadOnlyList<PrintedElement> Rest, double RestHeight, bool Forced);

    public static Split At(IReadOnlyList<PrintedElement> elements, double height, double available)
    {
        double cut = Cut(elements, available);
        bool forced = cut <= Tolerance;
        if (forced)
            cut = available;

        var first = new List<PrintedElement>();
        var rest = new List<PrintedElement>();
        foreach (PrintedElement element in elements)
        {
            double bottom = element.Y + element.Height;
            if (bottom <= cut + Tolerance)
            {
                first.Add(element);
                continue;
            }

            if (element.Y >= cut - Tolerance)
            {
                rest.Add(element with { Y = element.Y - cut });
                continue;
            }

            // Kesimi geçen öğe.
            switch (element)
            {
                case PrintedText text:
                    SplitText(text, cut, first, rest, forced);
                    break;
                case PrintedRectangle or PrintedLine { Width: <= Tolerance }:
                    first.Add(element with { Height = cut - element.Y });
                    rest.Add(element with { Y = 0, Height = bottom - cut });
                    break;
                default:
                    first.Add(element); // zorunlu kesimde bölünemeyen öğe taşar
                    break;
            }
        }

        double inserted = RepeatHeaders(elements, first, rest);
        double restHeight = Math.Max(height - cut + inserted, rest.Count == 0 ? 0 : rest.Max(e => e.Y + e.Height));
        return new Split(first, cut, rest, restHeight, forced);
    }

    /// <summary>
    /// Bölünen tablolar (Table, Matrix) sonraki parçada başlık satırlarıyla başlar: tablonun gövdesi kesimin iki yanında
    /// da varsa başlık hücreleri kalan parçada tablonun en üstüne kopyalanır, altındaki öğeler başlık kadar aşağı itilir.
    /// </summary>
    /// <returns>Eklenen toplam yükseklik.</returns>
    private static double RepeatHeaders(IReadOnlyList<PrintedElement> elements, List<PrintedElement> first, List<PrintedElement> rest)
    {
        var groups = first.Where(e => e is { RepeatGroup: not null, IsRepeatHeader: false }).Select(e => e.RepeatGroup!.Value)
            .Intersect(rest.Where(e => e is { RepeatGroup: not null, IsRepeatHeader: false }).Select(e => e.RepeatGroup!.Value))
            .ToArray();
        double inserted = 0;
        foreach (int group in groups)
        {
            // Başlık: bölmeden önceki öğelerde (önceki kopyalar dahil) bu tablonun en üstteki başlık hücreleri.
            List<PrintedElement> headers = elements.Where(e => e.RepeatGroup == group && e.IsRepeatHeader).ToList();
            if (headers.Count == 0)
                continue;
            double headerTop = headers.Min(e => e.Y);
            double headerHeight = headers.Max(e => e.Y + e.Height) - headerTop;
            double top = rest.Where(e => e.RepeatGroup == group).Min(e => e.Y);

            for (int i = 0; i < rest.Count; i++)
            {
                if (rest[i].Y >= top - Tolerance)
                    rest[i] = rest[i] with { Y = rest[i].Y + headerHeight };
                else if (rest[i].Y + rest[i].Height > top + Tolerance)
                    rest[i] = rest[i] with { Height = rest[i].Height + headerHeight }; // tabloyu saran arka plan da uzar
            }

            rest.AddRange(headers.Select(h => h with { Y = top + (h.Y - headerTop) }));
            inserted += headerHeight;
        }

        return inserted;
    }

    /// <summary>
    /// Kesim çizgisi: önce <paramref name="available"/>; kesimi geçen bölünemeyen öğe varsa kesim onun üstüne çekilir
    /// (yeni kesim başka öğeleri geçebilir, durana kadar tekrarlanır).
    /// </summary>
    private static double Cut(IReadOnlyList<PrintedElement> elements, double available)
    {
        double cut = available;
        bool moved = true;
        while (moved && cut > Tolerance)
        {
            moved = false;
            foreach (PrintedElement element in elements)
            {
                if (element.Y >= cut - Tolerance || element.Y + element.Height <= cut + Tolerance)
                    continue;
                if (Breakable(element, cut))
                    continue;
                cut = element.Y;
                moved = true;
            }
        }

        return Math.Max(0, cut);
    }

    private static bool Breakable(PrintedElement element, double cut) => element switch
    {
        PrintedRectangle => true,
        PrintedLine line => line.Width <= Tolerance,
        // Tek satırlık kutu (tablo hücresi, etiket) bölünmez; çok satırlı metin en az bir satır sığıyorsa satır sınırından bölünür.
        PrintedText text => text.Lines.Count == 0 || (FittingLines(text, cut) is var fit && fit >= 1 && fit < text.Lines.Count),
        _ => false,
    };

    private static int FittingLines(PrintedText text, double cut) =>
        text.LineHeight <= 0 ? text.Lines.Count : (int)Math.Floor((cut - text.Y - text.Padding + Tolerance) / text.LineHeight);

    private static void SplitText(PrintedText text, double cut, List<PrintedElement> first, List<PrintedElement> rest, bool forced)
    {
        int fit = Math.Min(text.Lines.Count, Math.Max(0, FittingLines(text, cut)));
        if (fit == 0 && forced)
            fit = Math.Min(1, text.Lines.Count); // sayfadan uzun satır: en az bir satır bas, ilerle

        if (fit >= text.Lines.Count)
        {
            // Bütün satırlar sığıyor; yalnızca kutunun boş alt kısmı taşıyor.
            first.Add(text with { Height = cut - text.Y });
            return;
        }

        first.Add(text with
        {
            Lines = text.Lines.Take(fit).ToArray(),
            Height = cut - text.Y,
            VerticalAlign = VerticalAlign.Top,
            BorderBottom = false,
        });
        int left = text.Lines.Count - fit;
        rest.Add(text with
        {
            Y = 0,
            Lines = text.Lines.Skip(fit).ToArray(),
            Height = Math.Max(text.Y + text.Height - cut, (left * text.LineHeight) + (2 * text.Padding)),
            VerticalAlign = VerticalAlign.Top,
            BorderTop = false,
        });
    }
}
