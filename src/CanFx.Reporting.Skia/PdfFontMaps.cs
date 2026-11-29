// PdfFontMaps.cs: PDF yazı tiplerinde kod → Unicode: standart kodlamalar, glif adları ve ToUnicode CMap.
using System.Globalization;
using System.Text;
using CanFx.Reporting.Documents;

namespace CanFx.Reporting.Skia;

/// <summary>Basit yazı tiplerinin kodlamaları (WinAnsi, MacRoman, Standard), glif adları (AGL alt kümesi) ve ToUnicode CMap.</summary>
internal static class PdfFontMaps
{
    private const string WinAnsiHigh = "€\u0081‚ƒ„…†‡ˆ‰Š‹Œ\u008DŽ\u008F\u0090‘’“”•–—˜™š›œ\u009DžŸ";

    private const string MacRomanHigh =
        "ÄÅÇÉÑÖÜáàâäãåçéèêëíìîïñóòôöõúùûü†°¢£§•¶ß®©™´¨≠ÆØ∞±≤≥¥µ∂∑∏π∫ªºΩæø¿¡¬√ƒ≈∆«»… ÀÃÕŒœ–—“”‘’÷◊ÿŸ⁄€‹›ﬁﬂ‡·‚„‰ÂÊÁËÈÍÎÏÌÓÔÒÚÛÙıˆ˜¯˘˙˚¸˝˛ˇ";

    private static readonly Dictionary<string, string> Names = new(StringComparer.Ordinal)
    {
        ["space"] = " ", ["exclam"] = "!", ["quotedbl"] = "\"", ["numbersign"] = "#", ["dollar"] = "$", ["percent"] = "%",
        ["ampersand"] = "&", ["quotesingle"] = "'", ["quoteright"] = "’", ["parenleft"] = "(", ["parenright"] = ")", ["asterisk"] = "*",
        ["plus"] = "+", ["comma"] = ",", ["hyphen"] = "-", ["minus"] = "−", ["period"] = ".", ["slash"] = "/", ["zero"] = "0", ["one"] = "1",
        ["two"] = "2", ["three"] = "3", ["four"] = "4", ["five"] = "5", ["six"] = "6", ["seven"] = "7", ["eight"] = "8", ["nine"] = "9",
        ["colon"] = ":", ["semicolon"] = ";", ["less"] = "<", ["equal"] = "=", ["greater"] = ">", ["question"] = "?", ["at"] = "@",
        ["bracketleft"] = "[", ["backslash"] = "\\", ["bracketright"] = "]", ["asciicircum"] = "^", ["underscore"] = "_", ["grave"] = "`",
        ["quoteleft"] = "‘", ["braceleft"] = "{", ["bar"] = "|", ["braceright"] = "}", ["asciitilde"] = "~", ["bullet"] = "•",
        ["endash"] = "–", ["emdash"] = "—", ["quotedblleft"] = "“", ["quotedblright"] = "”", ["quotesinglbase"] = "‚", ["quotedblbase"] = "„",
        ["guilsinglleft"] = "‹", ["guilsinglright"] = "›", ["guillemotleft"] = "«", ["guillemotright"] = "»", ["ellipsis"] = "…",
        ["Euro"] = "€", ["dagger"] = "†", ["daggerdbl"] = "‡", ["perthousand"] = "‰", ["trademark"] = "™", ["copyright"] = "©",
        ["registered"] = "®", ["degree"] = "°", ["section"] = "§", ["paragraph"] = "¶", ["periodcentered"] = "·", ["florin"] = "ƒ",
        ["cent"] = "¢", ["sterling"] = "£", ["yen"] = "¥", ["currency"] = "¤", ["brokenbar"] = "¦", ["exclamdown"] = "¡", ["questiondown"] = "¿",
        ["ordfeminine"] = "ª", ["ordmasculine"] = "º", ["logicalnot"] = "¬", ["plusminus"] = "±", ["multiply"] = "×", ["divide"] = "÷",
        ["mu"] = "µ", ["onehalf"] = "½", ["onequarter"] = "¼", ["threequarters"] = "¾", ["onesuperior"] = "¹", ["twosuperior"] = "²",
        ["threesuperior"] = "³", ["nbspace"] = " ", ["sfthyphen"] = "­", ["fi"] = "ﬁ", ["fl"] = "ﬂ", ["ff"] = "ﬀ", ["ffi"] = "ﬃ", ["ffl"] = "ﬄ",
        ["dotlessi"] = "ı", ["Idotaccent"] = "İ", ["Idot"] = "İ", ["germandbls"] = "ß", ["AE"] = "Æ", ["ae"] = "æ", ["OE"] = "Œ", ["oe"] = "œ",
        ["Oslash"] = "Ø", ["oslash"] = "ø", ["Eth"] = "Ð", ["eth"] = "ð", ["Thorn"] = "Þ", ["thorn"] = "þ", ["Lslash"] = "Ł", ["lslash"] = "ł",
        ["circumflex"] = "ˆ", ["tilde"] = "˜", ["macron"] = "¯", ["breve"] = "˘", ["dotaccent"] = "˙", ["ring"] = "˚", ["cedilla"] = "¸",
        ["hungarumlaut"] = "˝", ["ogonek"] = "˛", ["caron"] = "ˇ", ["dieresis"] = "¨", ["acute"] = "´", ["fraction"] = "⁄",
    };

    private static readonly Dictionary<string, char> Accents = new(StringComparer.Ordinal)
    {
        ["acute"] = '́', ["grave"] = '̀', ["circumflex"] = '̂', ["tilde"] = '̃', ["dieresis"] = '̈', ["ring"] = '̊',
        ["cedilla"] = '̧', ["caron"] = '̌', ["breve"] = '̆', ["macron"] = '̄', ["dotaccent"] = '̇', ["ogonek"] = '̨',
        ["hungarumlaut"] = '̋', ["commaaccent"] = '̦',
    };

    /// <summary>Kodlamanın 256 kodluk Unicode tablosu (bilinmeyen ad: Standard ≈ ASCII + Latin-1).</summary>
    public static string?[] Base(string? name)
    {
        var table = new string?[256];
        for (int code = 32; code < 256; code++)
        {
            char c = name switch
            {
                "WinAnsiEncoding" when code is >= 0x80 and < 0xA0 => WinAnsiHigh[code - 0x80],
                "MacRomanEncoding" when code >= 0x80 && MacRomanHigh.Length == 128 => MacRomanHigh[code - 0x80],
                _ => (char)code,
            };
            table[code] = c.ToString();
        }

        if (name is null or "StandardEncoding")
        {
            table[0x27] = "’";
            table[0x60] = "‘";
        }

        return table;
    }

    /// <summary>Glif adının Unicode karşılığı (<c>uniXXXX</c>, <c>uXXXX</c>, tek harf, aksanlı harf, AGL alt kümesi).</summary>
    public static string? FromGlyphName(string name)
    {
        int dot = name.IndexOf('.', StringComparison.Ordinal);
        if (dot > 0)
            name = name[..dot];
        if (Names.TryGetValue(name, out string? known))
            return known;
        if (name.Length == 1)
            return name;
        if (name.Length >= 7 && name.StartsWith("uni", StringComparison.Ordinal)
            && int.TryParse(name.AsSpan(3, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int uni))
            return char.ConvertFromUtf32(uni);
        if (name.Length is >= 5 and <= 7 && name[0] == 'u'
            && int.TryParse(name.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int u) && u <= 0x10FFFF && (u < 0xD800 || u > 0xDFFF))
            return char.ConvertFromUtf32(u);
        foreach ((string accent, char mark) in Accents)
        {
            if (name.Length == accent.Length + 1 && name.EndsWith(accent, StringComparison.Ordinal) && char.IsAsciiLetter(name[0]))
                return (name[0] + mark.ToString()).Normalize(NormalizationForm.FormC);
        }

        return null;
    }

    /// <summary>ToUnicode CMap: kod → metin (bfchar, bfrange); <paramref name="codeBytes"/> kod alanının bayt sayısı.</summary>
    public static Dictionary<int, string> ToUnicode(byte[] cmap, out int codeBytes)
    {
        var map = new Dictionary<int, string>();
        codeBytes = 0;
        var lexer = new PdfDocumentReader.Lexer(cmap, 0);
        var operands = new List<PdfValue>();
        string mode = string.Empty;
        while (true)
        {
            PdfValue? token;
            try
            {
                token = PdfDocumentReader.ReadValue(lexer);
            }
            catch (InvalidDataException)
            {
                break;
            }

            if (token is null)
                break;
            if (token is PdfDocumentReader.Lexer.Operator op)
            {
                mode = op.Value switch
                {
                    "beginbfchar" => "char",
                    "beginbfrange" => "range",
                    "begincodespacerange" => "space",
                    _ => string.Empty,
                };
                operands.Clear();
                continue;
            }

            operands.Add(token);
            if (mode == "space" && operands.Count == 2)
            {
                if (operands[0] is PdfBytes low)
                    codeBytes = Math.Max(codeBytes, low.Value.Length);
                operands.Clear();
            }
            else if (mode == "char" && operands.Count == 2)
            {
                if (operands[0] is PdfBytes source && operands[1] is PdfBytes target)
                    map[Code(source.Value)] = Utf16(target.Value);
                operands.Clear();
            }
            else if (mode == "range" && operands.Count == 3)
            {
                if (operands[0] is PdfBytes first && operands[1] is PdfBytes last)
                {
                    int from = Code(first.Value), to = Math.Min(Code(last.Value), from + 65535);
                    for (int code = from; code <= to; code++)
                    {
                        if (operands[2] is PdfArray list)
                        {
                            if (code - from < list.Items.Count && list.Items[code - from] is PdfBytes item)
                                map[code] = Utf16(item.Value);
                        }
                        else if (operands[2] is PdfBytes start && start.Value.Length > 0)
                        {
                            // Hedefin son baytı artar.
                            byte[] next = (byte[])start.Value.Clone();
                            int carry = code - from;
                            for (int k = next.Length - 1; k >= 0 && carry > 0; k--)
                            {
                                int sum = next[k] + carry;
                                next[k] = (byte)sum;
                                carry = sum >> 8;
                            }

                            map[code] = Utf16(next);
                        }
                    }
                }

                operands.Clear();
            }
            else if (mode.Length == 0 && operands.Count > 16)
            {
                operands.Clear();
            }
        }

        return map;
    }

    private static int Code(byte[] bytes)
    {
        int code = 0;
        foreach (byte b in bytes.Take(4))
            code = (code << 8) | b;
        return code;
    }

    private static string Utf16(byte[] bytes)
    {
        var builder = new StringBuilder(bytes.Length / 2);
        for (int i = 0; i + 1 < bytes.Length; i += 2)
            builder.Append((char)((bytes[i] << 8) | bytes[i + 1]));
        return builder.ToString();
    }
}
