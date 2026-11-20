// Processing/MatrixLayout.cs: Matrix öğesinin hücreleri: pivot sonucunu (ReportGrid) konumlu metin kutularına çevirir.
using System.Globalization;
using CanFx.Reporting.Export;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Matrix öğesini basar: pivot motoru satırları özetler, <see cref="ReportGrid"/> (Excel/PDF dışa aktarmasıyla aynı)
/// iki boyutlu tabloya çevirir, burada her hücre bir metin kutusu olur. Koordinatlar öğenin sol üst köşesine göre (pt).
/// </summary>
internal static class MatrixLayout
{
    /// <summary>Tablonun hücreleri ve yüksekliği.</summary>
    public static (List<PrintedElement> Elements, double Height) Build(MatrixItem matrix, ReportResult result, CultureInfo culture, double width)
    {
        ReportGrid grid = ReportGrid.Build(result, culture);
        int columns = grid.ColumnCount;
        if (columns == 0 || grid.Rows.Count == 0)
            return ([], 0);

        double size = matrix.FontSize;
        double padding = TextLayout.Millimeters(1);
        double lineHeight = size * TextLayout.LineFactor;
        double rowHeight = lineHeight + (2 * padding);

        // Sütun genişlikleri: sığmazsa orantılı daraltılır.
        var widths = new double[columns];
        for (int c = 0; c < columns; c++)
            widths[c] = TextLayout.Millimeters(c < grid.RowHeaderColumns ? matrix.RowHeaderWidth : matrix.ColumnWidth);
        double total = widths.Sum();
        if (width > 0 && total > width)
        {
            double scale = width / total;
            for (int c = 0; c < columns; c++)
                widths[c] *= scale;
        }

        var lefts = new double[columns];
        for (int c = 1; c < columns; c++)
            lefts[c] = lefts[c - 1] + widths[c - 1];

        // Başlık satırlarında yatay birleştirmeler: ilk hücre genişler, diğerleri basılmaz.
        var spans = grid.Merges.ToDictionary(m => (m.Row, m.FirstColumn), m => m.LastColumn);
        var covered = grid.Merges.SelectMany(m => Enumerable.Range(m.FirstColumn + 1, m.LastColumn - m.FirstColumn).Select(c => (m.Row, c))).ToHashSet();

        var elements = new List<PrintedElement>();
        for (int r = 0; r < grid.Rows.Count; r++)
        {
            GridCell[] line = grid.Rows[r];
            for (int c = 0; c < columns; c++)
            {
                if (covered.Contains((r, c)))
                    continue;
                int last = spans.TryGetValue((r, c), out int end) ? end : c;
                double cellWidth = lefts[last] + widths[last] - lefts[c];
                elements.Add(Cell(matrix, line[c], c < grid.RowHeaderColumns, lefts[c], r * rowHeight, cellWidth, rowHeight, lineHeight, padding) with
                {
                    RepeatGroup = 0,
                    IsRepeatHeader = r < grid.HeaderRows, // bölünen tabloda başlık satırları her sayfada
                });
            }
        }

        return (elements, grid.Rows.Count * rowHeight);
    }

    private static PrintedText Cell(MatrixItem matrix, GridCell cell, bool rowHeader, double x, double y, double width, double height, double lineHeight, double padding)
    {
        bool bold = cell.Style is GridStyle.Header or GridStyle.Group or GridStyle.Total;
        string? background = cell.Style switch
        {
            GridStyle.Header => matrix.HeaderBackground,
            GridStyle.Total => matrix.TotalBackground,
            _ => null,
        };
        TextAlign align = cell.Numeric ? TextAlign.Right : cell.Style == GridStyle.Header && !rowHeader ? TextAlign.Center : TextAlign.Left;
        bool border = matrix.BorderWidth > 0;
        return new PrintedText(x, y, width, height, [Fit(cell.Text, width - (2 * padding), bold, matrix.FontSize)])
        {
            FontSize = matrix.FontSize,
            Bold = bold,
            Background = background,
            Align = align,
            LineHeight = lineHeight,
            Padding = padding,
            BorderWidth = matrix.BorderWidth,
            BorderColor = matrix.BorderColor,
            BorderTop = border,
            BorderRight = border,
            BorderBottom = border,
            BorderLeft = border,
        };
    }

    /// <summary>Hücreye sığmayan metin "..." ile kısaltılır (tablo tek satırlı kalır).</summary>
    private static string Fit(string text, double width, bool bold, double size)
    {
        if (width <= 0 || TextLayout.Width(text, bold, size) <= width)
            return text;
        for (int length = text.Length - 1; length > 0; length--)
        {
            string candidate = text[..length].TrimEnd() + "...";
            if (TextLayout.Width(candidate, bold, size) <= width)
                return candidate;
        }

        return string.Empty;
    }
}
