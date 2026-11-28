// Processing/TextLayout.cs: Metin şablonu ({ifade}), metin ölçümü ve satır kaydırma, birim ve renk yardımcıları.
using System.Globalization;
using System.Text;
using CanFx.Reporting.Export;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Metin şablonu: sabit metin + süslü parantez içinde ifadeler (<c>Toplam: {Sum([tutar])}</c>). <c>{{</c> ve <c>}}</c>
/// sabit parantezdir. İfadenin içindeki tırnaklı metinler ve köşeli alan adları parantez saymaz.
/// </summary>
internal sealed class TextTemplate
{
    private readonly List<(string? Literal, ReportExpression? Expression)> _parts;
    private readonly Dictionary<int, string> _formats = []; // parça sırası → satır içi biçim ({ifade:biçim})

    private TextTemplate(List<(string?, ReportExpression?)> parts)
    {
        _parts = parts;
        UsesPageInfo = parts.Any(p => p.Item2?.UsesPageInfo == true);
    }

    /// <summary>Değeri sayfalama bittikten sonra hesaplanır (Sayfa X / Y).</summary>
    public bool UsesPageInfo { get; }

    /// <summary>Hiç ifade yoksa sabit metin.</summary>
    public bool IsConstant => _parts.All(p => p.Expression is null);

    /// <exception cref="ReportDefinitionException">Kapanmayan parantez ya da hatalı ifade.</exception>
    public static TextTemplate Parse(string? text, ReportExpressionScope scope)
    {
        var parts = new List<(string?, ReportExpression?)>();
        var formats = new Dictionary<int, string>();
        if (string.IsNullOrEmpty(text))
            return new TextTemplate(parts);

        var literal = new StringBuilder();
        int i = 0;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '{' && i + 1 < text.Length && text[i + 1] == '{')
            {
                literal.Append('{');
                i += 2;
                continue;
            }

            if (c == '}' && i + 1 < text.Length && text[i + 1] == '}')
            {
                literal.Append('}');
                i += 2;
                continue;
            }

            if (c != '{')
            {
                literal.Append(c);
                i++;
                continue;
            }

            int end = Closing(text, i + 1);
            if (end < 0)
                throw new ReportDefinitionException(ReportText.Format("Metinde '{{' kapanmamış: {0}", text));
            if (literal.Length > 0)
            {
                parts.Add((literal.ToString(), null));
                literal.Clear();
            }

            string expression = text[(i + 1)..end];
            // Satır içi biçim: {[tarih]:dd.MM.yyyy} — ifade dilinde ':' yok; tırnak/köşeli parantez dışındaki ilk ':' biçimi ayırır.
            int colon = FormatSeparator(expression);
            if (colon >= 0)
            {
                string format = expression[(colon + 1)..];
                expression = expression[..colon];
                if (format.Length > 0)
                    formats[parts.Count] = format;
            }

            if (string.IsNullOrWhiteSpace(expression))
                throw new ReportDefinitionException(ReportText.Format("Metinde boş ifade ('{{}}'): {0}", text));
            parts.Add((null, ReportExpression.Parse(expression, scope)));
            i = end + 1;
        }

        if (literal.Length > 0)
            parts.Add((literal.ToString(), null));
        var template = new TextTemplate(parts);
        foreach ((int index, string format) in formats)
            template._formats[index] = format;
        return template;
    }

    /// <summary>İfadedeki biçim ayıracı ':' (tırnak ve köşeli parantez dışında); yoksa -1.</summary>
    private static int FormatSeparator(string expression)
    {
        bool quoted = false;
        bool field = false;
        for (int i = 0; i < expression.Length; i++)
        {
            char c = expression[i];
            if (quoted)
            {
                if (c == '\'')
                    quoted = false; // '' kaçışı: ikinci tırnak yeniden açar
            }
            else if (field)
            {
                if (c == ']')
                    field = false;
            }
            else if (c == '\'')
                quoted = true;
            else if (c == '[')
                field = true;
            else if (c == ':')
                return i;
        }

        return -1;
    }

    /// <summary>İfadelerin dışında harf var mı (çevrilecek metin mi): <c>"Toplam: {x}"</c> evet, <c>"{x}"</c> hayır.</summary>
    public static bool HasLiteralText(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '{' && i + 1 < text.Length && text[i + 1] != '{')
            {
                int end = Closing(text, i + 1);
                if (end < 0)
                    return true;
                i = end;
                continue;
            }

            if (char.IsLetter(c))
                return true;
        }

        return false;
    }

    /// <summary>İfadeyi kapatan '}' (tırnak ve köşeli parantez içleri atlanır); yoksa -1.</summary>
    private static int Closing(string text, int start)
    {
        bool quoted = false;
        bool field = false;
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (quoted)
            {
                if (c == '\'')
                {
                    if (i + 1 < text.Length && text[i + 1] == '\'')
                        i++;
                    else
                        quoted = false;
                }
            }
            else if (field)
            {
                if (c == ']')
                    field = false;
            }
            else if (c == '\'')
                quoted = true;
            else if (c == '[')
                field = true;
            else if (c == '}')
                return i;
        }

        return -1;
    }

    public string Evaluate(object?[] row, ReportEvaluationContext context, Func<object?, string> format) =>
        Evaluate(row, context, (value, _) => format(value));

    /// <summary>Metni hesaplar; biçimleyici değeri ve parçanın satır içi biçimini (<c>{x:N2}</c>; yoksa boş) alır.</summary>
    public string Evaluate(object?[] row, ReportEvaluationContext context, Func<object?, string?, string> format)
    {
        if (_parts.Count == 1 && _parts[0].Literal is { } only)
            return only;
        var builder = new StringBuilder();
        for (int i = 0; i < _parts.Count; i++)
        {
            (string? literal, ReportExpression? expression) = _parts[i];
            builder.Append(literal ?? format(expression!.Evaluate(row, context), _formats.GetValueOrDefault(i)));
        }

        return builder.ToString();
    }
}

/// <summary>Metin ölçümü ve satır kaydırma (PDF'in Helvetica ölçüleriyle; HTML aynı satırları basar).</summary>
internal static class TextLayout
{
    /// <summary>Satır yüksekliği / yazı boyutu.</summary>
    public const double LineFactor = 1.2;

    public static double Width(string text, bool bold, double size) => PdfFont.Width(PdfFont.Prepare(text), bold, size);

    /// <summary>Genişliğe sığacak satırlar (Helvetica ölçüleriyle).</summary>
    public static List<string> Wrap(string text, double width, bool bold, double size, bool wordWrap) =>
        Wrap(text, width, t => Width(t, bold, size), wordWrap);

    /// <summary>
    /// İlk <paramref name="fit"/> satır kalır; atılan satır varsa ya da bir satır genişliğe sığmıyorsa satır "…" ile biter
    /// (sığana kadar sondan harf atılır).
    /// </summary>
    public static List<string> Ellipsis(List<string> lines, int fit, double width, Func<string, double> measure)
    {
        const string Mark = "…";
        var result = lines.Take(Math.Max(1, fit)).ToList();
        for (int i = 0; i < result.Count; i++)
        {
            bool cut = i == result.Count - 1 && result.Count < lines.Count;
            string line = result[i];
            if (!cut && measure(line) <= width)
                continue;
            string trimmed = line.TrimEnd();
            while (trimmed.Length > 0 && measure(trimmed + Mark) > width)
                trimmed = trimmed[..^1].TrimEnd();
            result[i] = trimmed + Mark;
        }

        return result;
    }

    /// <summary>Genişliğe sığacak satırlar (kelime sınırında; tek kelime sığmazsa harf harf bölünür).</summary>
    public static List<string> Wrap(string text, double width, Func<string, double> measure, bool wordWrap)
    {
        var lines = new List<string>();
        foreach (string paragraph in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (!wordWrap || width <= 0)
            {
                lines.Add(paragraph);
                continue;
            }

            var current = new StringBuilder();
            foreach (string word in paragraph.Split(' '))
            {
                string candidate = current.Length == 0 ? word : current + " " + word;
                if (measure(candidate) <= width)
                {
                    current.Clear().Append(candidate);
                    continue;
                }

                if (current.Length > 0)
                {
                    lines.Add(current.ToString());
                    current.Clear();
                }

                // Kelime tek başına sığmıyorsa bölünür.
                string rest = word;
                while (rest.Length > 0 && measure(rest) > width)
                {
                    int take = 1;
                    while (take < rest.Length && measure(rest[..(take + 1)]) <= width)
                        take++;
                    lines.Add(rest[..take]);
                    rest = rest[take..];
                }

                current.Append(rest);
            }

            lines.Add(current.ToString());
        }

        return lines;
    }

    public static double Millimeters(double mm) => mm * 72 / 25.4;

    /// <summary><c>#RRGGBB</c> → 0-1 aralığında (r, g, b); geçersizse siyah.</summary>
    public static (double R, double G, double B) Rgb(string? color)
    {
        if (color is { Length: 7 } && color[0] == '#'
            && int.TryParse(color.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int value))
            return (((value >> 16) & 0xFF) / 255d, ((value >> 8) & 0xFF) / 255d, (value & 0xFF) / 255d);
        return (0, 0, 0);
    }
}
