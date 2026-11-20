// Output/DocumentGrid.cs: sayfalanmış belgeden hücre ızgarası (Excel ve CSV için; DevExpress'teki "veri odaklı" dışa aktarma gibi).
using System.Globalization;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Belgedeki metin kutularından satır/sütun ızgarası. Sayfalar alt alta eklenir; sayfa başlığı ve altlığı yalnızca ilk
/// sayfada (başlık) ve son sayfada (altlık) alınır. Sütun sınırları kutuların sol ve sağ kenarlarından (yakın kenarlar
/// birleşir); kutu birden çok sütunu kaplarsa hücre birleştirilir.
/// </summary>
internal sealed class DocumentGrid
{
    private const double Tolerance = 2; // pt: bundan yakın kenarlar aynı sütun/satır

    private DocumentGrid(List<double> columns, List<DocumentGridRow> rows)
    {
        Columns = columns;
        Rows = rows;
    }

    /// <summary>Sütun sınırları (pt, soldan); sütun sayısı = sınır - 1.</summary>
    public List<double> Columns { get; }

    public List<DocumentGridRow> Rows { get; }

    public int ColumnCount => Math.Max(0, Columns.Count - 1);

    public static DocumentGrid From(PrintedDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var texts = new List<(PrintedText Text, double Top)>();
        for (int p = 0; p < document.Pages.Count; p++)
        {
            bool first = p == 0;
            bool last = p == document.Pages.Count - 1;
            double offset = p * document.PageHeight;
            List<PrintedText> page = document.Pages[p].Elements.OfType<PrintedText>().ToList();

            // Bölünen tablonun yeni sayfada tekrar basılan başlığı: sayfanın gövdesinin en üstündeki başlık satırı.
            double bodyTop = page.Where(t => !t.IsPageBand).Select(t => t.Y).DefaultIfEmpty(0).Min();
            foreach (PrintedText text in page)
            {
                if (text.IsPageBand && !(first && text.Y < document.PageHeight / 2) && !(last && text.Y >= document.PageHeight / 2))
                    continue;
                if (text.IsRepeatHeader && !first && Math.Abs(text.Y - bodyTop) < Tolerance)
                    continue;
                if (text.IsDecoration || (text.Lines.All(string.IsNullOrWhiteSpace) && text.Background is null && text.BorderWidth <= 0))
                    continue;
                texts.Add((text, text.Y + offset));
            }
        }

        // Sütun sınırları
        var edges = new List<double>();
        foreach ((PrintedText text, _) in texts)
        {
            AddEdge(edges, text.X);
            AddEdge(edges, text.X + text.Width);
        }

        edges.Sort();

        // Satırlar: üst kenarı aynı olan kutular aynı satırda
        var rows = new List<DocumentGridRow>();
        foreach (IGrouping<double, (PrintedText Text, double Top)> line in texts.GroupBy(t => Math.Round(t.Top / Tolerance) * Tolerance).OrderBy(g => g.Key))
        {
            var row = new DocumentGridRow(line.Max(t => t.Text.Height));
            foreach ((PrintedText text, _) in line.OrderBy(t => t.Text.X))
            {
                int start = Nearest(edges, text.X);
                int end = Math.Max(start + 1, Nearest(edges, text.X + text.Width));
                if (row.Cells.Any(c => start < c.Column + c.Span && c.Column < end))
                    continue; // üst üste binen kutu: ilki kalır
                row.Cells.Add(new DocumentGridCell(start, end - start, text));
            }

            rows.Add(row);
        }

        return new DocumentGrid(edges, rows);
    }

    private static void AddEdge(List<double> edges, double value)
    {
        if (edges.All(e => Math.Abs(e - value) > Tolerance))
            edges.Add(value);
    }

    private static int Nearest(List<double> edges, double value)
    {
        int best = 0;
        for (int i = 1; i < edges.Count; i++)
        {
            if (Math.Abs(edges[i] - value) < Math.Abs(edges[best] - value))
                best = i;
        }

        return best;
    }

    /// <summary>Hücrenin metni: satırlar boşlukla birleşir (kaydırma Excel'de yeniden yapılır).</summary>
    public static string Text(DocumentGridCell cell) => string.Join(" ", cell.Source.Lines.Select(l => l.Trim())).Trim();

    /// <summary>
    /// Sayıya benzeyen metin (kültürün biçimiyle: <c>1.234,50</c>, <c>%12</c>, <c>₺5</c>) sayı olarak: Excel'de toplanabilsin.
    /// Ondalık hane sayısı biçime yansır.
    /// </summary>
    public static bool TryNumber(string text, CultureInfo culture, out decimal value, out int decimals, out bool percent)
    {
        value = 0;
        decimals = 0;
        percent = false;
        string number = text.Trim();
        if (number.Length == 0 || number.Length > 40 || !number.Any(char.IsDigit))
            return false;

        if (number.Contains('%', StringComparison.Ordinal) || number.Contains(culture.NumberFormat.PercentSymbol, StringComparison.Ordinal))
        {
            percent = true;
            number = number.Replace("%", string.Empty, StringComparison.Ordinal).Replace(culture.NumberFormat.PercentSymbol, string.Empty, StringComparison.Ordinal);
        }

        foreach (string symbol in new[] { culture.NumberFormat.CurrencySymbol, "€", "$", "₺", "TL" })
        {
            if (symbol.Length > 0)
                number = number.Replace(symbol, string.Empty, StringComparison.Ordinal);
        }

        number = number.Trim();
        if (number.Any(char.IsLetter))
            return false;
        if (!decimal.TryParse(number, NumberStyles.Number, culture, out value))
            return false;
        int separator = number.LastIndexOf(culture.NumberFormat.NumberDecimalSeparator, StringComparison.Ordinal);
        decimals = separator < 0 ? 0 : number.Length - separator - culture.NumberFormat.NumberDecimalSeparator.Length;
        if (percent)
            value /= 100;
        return true;
    }
}

internal sealed class DocumentGridRow(double height)
{
    /// <summary>Satır yüksekliği (pt).</summary>
    public double Height { get; } = height;

    public List<DocumentGridCell> Cells { get; } = [];
}

/// <param name="Column">Başladığı sütun (0'dan).</param>
/// <param name="Span">Kapladığı sütun sayısı.</param>
/// <param name="Source">Belgedeki kutu (biçim için).</param>
internal sealed record DocumentGridCell(int Column, int Span, PrintedText Source);
