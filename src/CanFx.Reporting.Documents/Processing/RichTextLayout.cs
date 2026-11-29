// Processing/RichTextLayout.cs: zengin metin: RTF alt kümesi ya da basit işaretleme, parçalı biçimli satırlar.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Zengin metin (DevExpress'teki XRRichText ve AllowMarkupText): <c>{\rtf</c> ile başlıyorsa RTF alt kümesi (kalın, italik,
/// altı / üstü çizili, yazı boyutu <c>\fs</c>, renk tablosu <c>\cf</c>, paragraf, satır, sekme, <c>\'hh</c>, <c>\u</c>), değilse
/// işaretleme: <c>&lt;b&gt;</c>, <c>&lt;i&gt;</c>, <c>&lt;u&gt;</c>, <c>&lt;s&gt;</c>, <c>&lt;color=#RRGGBB&gt;</c>,
/// <c>&lt;size=10&gt;</c>, <c>&lt;br&gt;</c> (kapanışlar <c>&lt;/b&gt;</c> …). Yazı tipi tablosu ve resimler yok sayılır.
/// </summary>
internal static class RichTextLayout
{
    /// <summary>Biçimli parça; <see cref="Text"/> <c>\n</c> içermez (satır sonu ayrı parça).</summary>
    public sealed record Run(string Text, bool Bold, bool Italic, bool Underline, bool Strikeout, double? Size, string? Color)
    {
        public bool IsBreak => Text == "\n";
    }

    private sealed record State(bool Bold, bool Italic, bool Underline, bool Strikeout, double? Size, string? Color);

    public static List<Run> Parse(string text) =>
        text.TrimStart().StartsWith(@"{\rtf", StringComparison.Ordinal) ? Rtf(text) : Markup(text);

    // ---------------------------------------------------------------- işaretleme

    private static List<Run> Markup(string text)
    {
        var runs = new List<Run>();
        var stack = new Stack<State>();
        var state = new State(false, false, false, false, null, null);
        var buffer = new StringBuilder();
        void Flush()
        {
            if (buffer.Length > 0)
                runs.Add(new Run(buffer.ToString(), state.Bold, state.Italic, state.Underline, state.Strikeout, state.Size, state.Color));
            buffer.Clear();
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            int close = c == '<' ? text.IndexOf('>', i + 1) : -1;
            string tag = close > i ? text[(i + 1)..close].Trim() : string.Empty;
            State? next = tag.ToLowerInvariant() switch
            {
                "b" => state with { Bold = true },
                "i" => state with { Italic = true },
                "u" => state with { Underline = true },
                "s" => state with { Strikeout = true },
                _ when tag.StartsWith("color=", StringComparison.OrdinalIgnoreCase) => state with { Color = tag[6..].Trim('"', '\'', ' ') },
                _ when tag.StartsWith("size=", StringComparison.OrdinalIgnoreCase) && double.TryParse(tag[5..].Trim('"', '\'', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out double size) => state with { Size = Math.Clamp(size, 2, 200) },
                _ => null,
            };
            if (next is not null)
            {
                Flush();
                stack.Push(state);
                state = next;
                i = close;
            }
            else if (tag is "br" or "br/" or "br /")
            {
                Flush();
                runs.Add(new Run("\n", false, false, false, false, null, null));
                i = close;
            }
            else if (tag.Length > 1 && tag[0] == '/' && tag[1..].Trim().ToLowerInvariant() is "b" or "i" or "u" or "s" or "color" or "size")
            {
                Flush();
                if (stack.Count > 0)
                    state = stack.Pop();
                i = close;
            }
            else if (c == '\n')
            {
                Flush();
                runs.Add(new Run("\n", false, false, false, false, null, null));
            }
            else if (c != '\r')
            {
                buffer.Append(c);
            }
        }

        Flush();
        return runs;
    }

    // ---------------------------------------------------------------- RTF

    private static List<Run> Rtf(string rtf)
    {
        var runs = new List<Run>();
        var stack = new Stack<(State State, bool Skip, int Skips)>();
        var state = new State(false, false, false, false, null, null);
        var colors = new List<string?>();
        bool skip = false; // yok sayılan hedef (yazı tipi tablosu, resim …)
        int unicodeSkip = 1, pendingSkip = 0;
        var buffer = new StringBuilder();
        Encoding encoding = Encoding.Latin1;
        void Flush()
        {
            if (buffer.Length > 0)
                runs.Add(new Run(buffer.ToString(), state.Bold, state.Italic, state.Underline, state.Strikeout, state.Size, state.Color));
            buffer.Clear();
        }

        void Text(string value)
        {
            if (skip)
                return;
            if (pendingSkip > 0)
            {
                pendingSkip--;
                return;
            }

            buffer.Append(value);
        }

        void Break()
        {
            if (skip)
                return;
            Flush();
            runs.Add(new Run("\n", false, false, false, false, null, null));
        }

        // Renk tablosu: {\colortbl ;\red255\green0\blue0;} → indeks 0 varsayılan.
        int table = rtf.IndexOf(@"{\colortbl", StringComparison.Ordinal);
        if (table >= 0)
        {
            int end = rtf.IndexOf('}', table);
            string body = end > table ? rtf[(table + 10)..end] : string.Empty;
            foreach (string entry in body.Split(';'))
            {
                int Value(string name)
                {
                    int at = entry.IndexOf(@"\" + name, StringComparison.Ordinal);
                    if (at < 0)
                        return 0;
                    int start = at + name.Length + 1, stop = start;
                    while (stop < entry.Length && char.IsDigit(entry[stop]))
                        stop++;
                    return int.TryParse(entry[start..stop], NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) ? Math.Clamp(v, 0, 255) : 0;
                }

                colors.Add(entry.Contains(@"\red", StringComparison.Ordinal) ? $"#{Value("red"):X2}{Value("green"):X2}{Value("blue"):X2}" : null);
            }
        }

        for (int i = 0; i < rtf.Length; i++)
        {
            char c = rtf[i];
            switch (c)
            {
                case '{':
                    stack.Push((state, skip, unicodeSkip));
                    if (i + 2 < rtf.Length && rtf[i + 1] == '\\' && rtf[i + 2] == '*')
                        skip = true;
                    continue;
                case '}':
                    Flush();
                    if (stack.Count > 0)
                        (state, skip, unicodeSkip) = stack.Pop();
                    continue;
                case '\r' or '\n':
                    continue;
                case '\\':
                    break;
                default:
                    Text(c.ToString());
                    continue;
            }

            // Denetim sözcüğü ya da simgesi.
            if (i + 1 >= rtf.Length)
                break;
            char n = rtf[i + 1];
            if (n is '\\' or '{' or '}')
            {
                Text(n.ToString());
                i++;
                continue;
            }

            if (n == '\'' && i + 3 < rtf.Length && int.TryParse(rtf.AsSpan(i + 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int code))
            {
                Text(encoding.GetString([(byte)code]));
                i += 3;
                continue;
            }

            if (n == '~')
            {
                Text(" ");
                i++;
                continue;
            }

            if (n == '*')
            {
                skip = true;
                i++;
                continue;
            }

            if (!char.IsLetter(n))
            {
                i++;
                continue;
            }

            int wordStart = i + 1, wordEnd = wordStart;
            while (wordEnd < rtf.Length && char.IsLetter(rtf[wordEnd]))
                wordEnd++;
            string word = rtf[wordStart..wordEnd];
            int numberEnd = wordEnd;
            if (numberEnd < rtf.Length && (rtf[numberEnd] == '-' || char.IsDigit(rtf[numberEnd])))
            {
                numberEnd++;
                while (numberEnd < rtf.Length && char.IsDigit(rtf[numberEnd]))
                    numberEnd++;
            }

            int? parameter = numberEnd > wordEnd && int.TryParse(rtf.AsSpan(wordEnd, numberEnd - wordEnd), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int p) ? p : null;
            i = numberEnd < rtf.Length && rtf[numberEnd] == ' ' ? numberEnd : numberEnd - 1; // sözcükten sonraki tek boşluk sınırlayıcıdır

            bool on = parameter is null or not 0;
            switch (word)
            {
                case "fonttbl" or "colortbl" or "stylesheet" or "info" or "pict" or "header" or "footer" or "listtable" or "listoverridetable":
                    skip = true;
                    break;
                case "ansicpg" when parameter is { } page:
                    try
                    {
                        encoding = CodePagesEncoding(page);
                    }
                    catch (ArgumentException)
                    {
                        // bilinmeyen kod sayfası: Latin-1
                    }

                    break;
                case "b":
                    Flush();
                    state = state with { Bold = on };
                    break;
                case "i":
                    Flush();
                    state = state with { Italic = on };
                    break;
                case "ul":
                    Flush();
                    state = state with { Underline = on };
                    break;
                case "ulnone":
                    Flush();
                    state = state with { Underline = false };
                    break;
                case "strike":
                    Flush();
                    state = state with { Strikeout = on };
                    break;
                case "fs" when parameter is > 0:
                    Flush();
                    state = state with { Size = Math.Clamp(parameter.Value / 2.0, 2, 200) };
                    break;
                case "cf" when parameter is { } index:
                    Flush();
                    state = state with { Color = index > 0 && index < colors.Count ? colors[index] : null };
                    break;
                case "plain":
                    Flush();
                    state = new State(false, false, false, false, null, null);
                    break;
                case "par" or "line":
                    Break();
                    break;
                case "tab":
                    Text("    ");
                    break;
                case "uc" when parameter is { } count:
                    unicodeSkip = Math.Max(0, count);
                    break;
                case "u" when parameter is { } unicode:
                    Text(((char)(unicode < 0 ? unicode + 65536 : unicode)).ToString());
                    pendingSkip = unicodeSkip;
                    break;
                case "emdash":
                    Text("—");
                    break;
                case "endash":
                    Text("–");
                    break;
                case "bullet":
                    Text("•");
                    break;
                case "lquote":
                    Text("‘");
                    break;
                case "rquote":
                    Text("’");
                    break;
                case "ldblquote":
                    Text("“");
                    break;
                case "rdblquote":
                    Text("”");
                    break;
            }
        }

        Flush();
        // Sondaki boş paragraf atılır.
        while (runs.Count > 0 && runs[^1].IsBreak)
            runs.RemoveAt(runs.Count - 1);
        return runs;
    }

    /// <summary>Windows kod sayfası (1252, 1254 …); .NET'te yalnızca Latin-1 / UTF yerleşik, diğerleri sağlayıcı kayıtlıysa.</summary>
    private static Encoding CodePagesEncoding(int page) => page switch
    {
        1252 or 28591 => Encoding.Latin1,
        65001 => Encoding.UTF8,
        _ => Encoding.GetEncoding(page),
    };

    // ---------------------------------------------------------------- yerleşim

    /// <summary>Biçimli kelimeleri genişliğe sarar; her satırdaki her biçim parçası ayrı metin kutusu.</summary>
    /// <param name="runs">Parçalar.</param>
    /// <param name="width">Kutu genişliği (pt).</param>
    /// <param name="baseSize">Parçada boyut yoksa (pt).</param>
    /// <param name="baseColor">Parçada renk yoksa.</param>
    /// <param name="baseBold">Parçada kalınlık yoksa.</param>
    /// <param name="baseItalic">Parçada italik yoksa.</param>
    /// <param name="align">Satır hizası.</param>
    /// <param name="measurer">Aile, kalın, italik, boyut → (genişlik ölçer, gömülü aile adı).</param>
    public static (List<PrintedText> Parts, double Height) Layout(
        List<Run> runs, double width, double baseSize, string baseColor, bool baseBold, bool baseItalic, TextAlign align,
        Func<bool, bool, double, (Func<string, double> Measure, string? Family)> measurer)
    {
        var parts = new List<PrintedText>();
        var line = new List<(Run Run, string Text, double Width, double Size, Func<string, double> Measure, string? Family)>();
        double y = 0;

        void EndLine()
        {
            // Satır sonundaki boşluklar atılır.
            while (line.Count > 0 && line[^1].Text.Length > 0 && string.IsNullOrWhiteSpace(line[^1].Text))
                line.RemoveAt(line.Count - 1);
            double lineHeight = (line.Count == 0 ? baseSize : line.Max(p => p.Size)) * TextLayout.LineFactor;
            double lineWidth = line.Sum(p => p.Width);
            double x = align switch
            {
                TextAlign.Center => Math.Max(0, (width - lineWidth) / 2),
                TextAlign.Right => Math.Max(0, width - lineWidth),
                _ => 0,
            };

            // Aynı biçimli ardışık kelimeler tek kutuda.
            int k = 0;
            while (k < line.Count)
            {
                int start = k;
                var text = new StringBuilder(line[k].Text);
                double partWidth = line[k].Width;
                while (k + 1 < line.Count && SameStyle(line[k + 1].Run, line[start].Run))
                {
                    k++;
                    text.Append(line[k].Text);
                    partWidth += line[k].Width;
                }

                (Run first, _, _, double partSize, _, string? partFamily) = line[start];
                double baseline = lineHeight - (partSize * TextLayout.LineFactor); // küçük yazı satırın altına hizalı
                parts.Add(new PrintedText(x, y + baseline, partWidth + 0.5, partSize * TextLayout.LineFactor, [text.ToString()])
                {
                    FontFamily = partFamily,
                    FontSize = partSize,
                    Bold = first.Bold || baseBold,
                    Italic = first.Italic || baseItalic,
                    Underline = first.Underline,
                    Strikeout = first.Strikeout,
                    Color = first.Color ?? baseColor,
                    LineHeight = partSize * TextLayout.LineFactor,
                    Padding = 0,
                });
                x += partWidth;
                k++;
            }

            y += lineHeight;
            line.Clear();
        }

        double used = 0;
        foreach (Run run in runs)
        {
            if (run.IsBreak)
            {
                EndLine();
                used = 0;
                continue;
            }

            double size = run.Size ?? baseSize;
            (Func<string, double> measure, string? family) = measurer(run.Bold || baseBold, run.Italic || baseItalic, size);
            // Kelime ve boşluklar ayrı: satır yalnızca boşlukta kırılır (uzun kelime satıra sığmazsa harf harf).
            foreach (string token in Tokens(run.Text))
            {
                double tokenWidth = measure(token);
                if (used + tokenWidth > width + 0.01 && line.Count > 0 && !string.IsNullOrWhiteSpace(token))
                {
                    EndLine();
                    used = 0;
                }

                if (string.IsNullOrWhiteSpace(token) && line.Count == 0)
                    continue; // satır başında boşluk yok
                if (tokenWidth > width && !string.IsNullOrWhiteSpace(token))
                {
                    var piece = new StringBuilder();
                    foreach (char ch in token)
                    {
                        if (measure(piece.ToString() + ch) > width - used && piece.Length > 0)
                        {
                            line.Add((run, piece.ToString(), measure(piece.ToString()), size, measure, family));
                            EndLine();
                            used = 0;
                            piece.Clear();
                        }

                        piece.Append(ch);
                    }

                    line.Add((run, piece.ToString(), measure(piece.ToString()), size, measure, family));
                    used += measure(piece.ToString());
                    continue;
                }

                line.Add((run, token, tokenWidth, size, measure, family));
                used += tokenWidth;
            }
        }

        if (line.Count > 0)
            EndLine();
        return (parts, y);
    }

    private static bool SameStyle(Run a, Run b) =>
        a.Bold == b.Bold && a.Italic == b.Italic && a.Underline == b.Underline && a.Strikeout == b.Strikeout && a.Size == b.Size && a.Color == b.Color;

    private static IEnumerable<string> Tokens(string text)
    {
        int start = 0;
        for (int i = 1; i <= text.Length; i++)
        {
            if (i == text.Length || char.IsWhiteSpace(text[i]) != char.IsWhiteSpace(text[i - 1]))
            {
                yield return text[start..i];
                start = i;
            }
        }
    }
}
