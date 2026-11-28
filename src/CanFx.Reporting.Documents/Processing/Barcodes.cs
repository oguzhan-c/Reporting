// Processing/Barcodes.cs: Barkod kodlayıcıları (dış paket yok): QR (bayt kipi, sürüm 1-40), Code 128, Code 39, EAN-13.
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>Barkod kodlayıcıları: çizgi barkodlarda modül dizisi (true: koyu), QR'de modül matrisi.</summary>
internal static class Barcodes
{
    /// <summary>Kodlanamayan değer (geçersiz karakter, uzunluk, sağlama).</summary>
    public sealed class InvalidValueException(string message) : Exception(message);

    // ================================================================ Code 128

    private static readonly string[] Code128Patterns =
        ("212222 222122 222221 121223 121322 131222 122213 122312 132212 221213 221312 231212 112232 122132 122231 113222 123122 123221 " +
         "223211 221132 221231 213212 223112 312131 311222 321122 321221 312212 322112 322211 212123 212321 232121 111323 131123 131321 " +
         "112313 132113 132311 211313 231113 231311 112133 112331 132131 113123 113321 133121 313121 211331 231131 213113 213311 213131 " +
         "311123 311321 331121 312113 312311 332111 314111 221411 431111 111224 111422 121124 121421 141122 141221 112214 112412 122114 " +
         "122411 142112 142211 241211 221114 413111 241112 134111 111242 121142 121241 114212 124112 124211 411212 421112 421211 212141 " +
         "214121 412121 111143 111341 131141 114113 114311 411113 411311 113141 114131 311141 411131 211412 211214 211232 2331112").Split(' ');

    /// <summary>
    /// Code 128: yalnızca rakamlardan oluşan çift uzunlukta değer C kümesiyle (ikişer rakam), diğerleri B kümesiyle
    /// (ASCII 32-127). Sağlama karakteri eklenir.
    /// </summary>
    public static bool[] Code128(string text)
    {
        if (text.Length == 0)
            throw new InvalidValueException(ReportText.Get("Barkod değeri boş."));
        var values = new List<int>();
        if (text.All(char.IsAsciiDigit) && text.Length % 2 == 0)
        {
            values.Add(105);
            for (int i = 0; i < text.Length; i += 2)
                values.Add(((text[i] - '0') * 10) + (text[i + 1] - '0'));
        }
        else
        {
            values.Add(104);
            foreach (char c in text)
            {
                if (c < 32 || c > 127)
                    throw new InvalidValueException(ReportText.Format("Code 128: '{0}' karakteri kodlanamaz (ASCII 32-127).", c));
                values.Add(c - 32);
            }
        }

        int check = values[0];
        for (int i = 1; i < values.Count; i++)
            check += values[i] * i;
        values.Add(check % 103);
        values.Add(106);
        var modules = new List<bool>();
        foreach (int value in values)
            AddWidths(modules, Code128Patterns[value]);
        return modules.ToArray();
    }

    private static void AddWidths(List<bool> modules, string widths)
    {
        bool bar = true;
        foreach (char w in widths)
        {
            modules.AddRange(Enumerable.Repeat(bar, w - '0'));
            bar = !bar;
        }
    }

    // ================================================================ Code 39

    private const string Code39Chars = "0123456789ABCDEFGHIJKLMNOPQRSTUVWXYZ-. $/+%*";

    private static readonly string[] Code39Patterns =
        ("nnnwwnwnn wnnwnnnnw nnwwnnnnw wnwwnnnnn nnnwwnnnw wnnwwnnnn nnwwwnnnn nnnwnnwnw wnnwnnwnn nnwwnnwnn wnnnnwnnw nnwnnwnnw wnwnnwnnn " +
         "nnnnwwnnw wnnnwwnnn nnwnwwnnn nnnnnwwnw wnnnnwwnn nnwnnwwnn nnnnwwwnn wnnnnnnww nnwnnnnww wnwnnnnwn nnnnwnnww wnnnwnnwn nnwnwnnwn " +
         "nnnnnnwww wnnnnnwwn nnwnnnwwn nnnnwnwwn wwnnnnnnw nwwnnnnnw wwwnnnnnn nwnnwnnnw wwnnwnnnn nwwnwnnnn nwnnnnwnw wwnnnnwnn nwwnnnwnn " +
         "nwnwnwnnn nwnwnnnwn nwnnnwnwn nnnwnwnwn nwnnwnwnn").Split(' ');

    /// <summary>Code 39 (büyük harf, rakam, <c>- . boşluk $ / + %</c>): başta ve sonda <c>*</c>; geniş çubuk 3 modül.</summary>
    public static bool[] Code39(string text)
    {
        if (text.Length == 0)
            throw new InvalidValueException(ReportText.Get("Barkod değeri boş."));
        string upper = text.ToUpperInvariant();
        var modules = new List<bool>();
        string full = "*" + upper + "*";
        for (int k = 0; k < full.Length; k++)
        {
            int index = Code39Chars.IndexOf(full[k], StringComparison.Ordinal);
            if (index < 0 || (full[k] == '*' && k > 0 && k < full.Length - 1))
                throw new InvalidValueException(ReportText.Format("Code 39: '{0}' karakteri kodlanamaz (A-Z, 0-9, - . boşluk $ / + %).", full[k]));
            AddWidths(modules, string.Concat(Code39Patterns[index].Select(c => c == 'w' ? '3' : '1')));
            if (k < full.Length - 1)
                modules.Add(false); // karakter arası boşluk
        }

        return modules.ToArray();
    }

    // ================================================================ EAN-13

    private static readonly string[] EanLeft = "0001101 0011001 0010011 0111101 0100011 0110001 0101111 0111011 0110111 0001011".Split(' ');

    private static readonly string[] EanParity = "LLLLLL LLGLGG LLGGLG LLGGGL LGLLGG LGGLLG LGGGLL LGLGLG LGLGGL LGGLGL".Split(' ');

    /// <summary>EAN-13: 12 rakam (sağlama eklenir) ya da 13 rakam (sağlama denetlenir). İkinci değer basılacak 13 rakam.</summary>
    public static (bool[] Modules, string Digits) Ean13(string text)
    {
        if (!text.All(char.IsAsciiDigit) || text.Length is not (12 or 13))
            throw new InvalidValueException(ReportText.Get("EAN-13: 12 ya da 13 rakam olmalı."));
        int[] d = text.Select(c => c - '0').ToArray();
        int sum = 0;
        for (int i = 0; i < 12; i++)
            sum += d[i] * (i % 2 == 1 ? 3 : 1);
        int check = (10 - (sum % 10)) % 10;
        if (d.Length == 13 && d[12] != check)
            throw new InvalidValueException(ReportText.Format("EAN-13: sağlama rakamı yanlış ({0} olmalı).", check));
        if (d.Length == 12)
            d = [.. d, check];

        var bits = new StringBuilder("101");
        for (int i = 0; i < 6; i++)
        {
            string code = EanLeft[d[i + 1]];
            bits.Append(EanParity[d[0]][i] == 'G' ? new string(Complement(code).Reverse().ToArray()) : code);
        }

        bits.Append("01010");
        for (int i = 0; i < 6; i++)
            bits.Append(Complement(EanLeft[d[i + 7]]));
        bits.Append("101");
        return (bits.ToString().Select(c => c == '1').ToArray(), string.Concat(d));

        static string Complement(string code) => string.Concat(code.Select(c => c == '0' ? '1' : '0'));
    }

    // ================================================================ QR

    private static readonly int[][] EccPerBlock =
    [
        [-1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
        [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28],
        [-1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
        [-1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
    ];

    private static readonly int[][] BlockCount =
    [
        [-1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25],
        [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49],
        [-1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68],
        [-1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81],
    ];

    private static readonly int[] FormatBits = [1, 0, 3, 2]; // L, M, Q, H

    private static int RawModules(int version)
    {
        int result = ((16 * version) + 128) * version + 64;
        if (version >= 2)
        {
            int align = (version / 7) + 2;
            result -= ((25 * align) - 10) * align - 55;
            if (version >= 7)
                result -= 36;
        }

        return result;
    }

    private static int DataCodewords(int version, int ecl) => (RawModules(version) / 8) - (EccPerBlock[ecl][version] * BlockCount[ecl][version]);

    private static int Multiply(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }

        return z & 0xFF;
    }

    private static int[] Divisor(int degree)
    {
        var result = new int[degree];
        result[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < degree)
                    result[j] ^= result[j + 1];
            }

            root = Multiply(root, 2);
        }

        return result;
    }

    private static int[] Remainder(IReadOnlyList<int> data, int[] divisor)
    {
        var result = new int[divisor.Length];
        foreach (int b in data)
        {
            int factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (int i = 0; i < result.Length; i++)
                result[i] ^= Multiply(divisor[i], factor);
        }

        return result;
    }

    private static int[] AlignmentPositions(int version)
    {
        if (version == 1)
            return [];
        int count = (version / 7) + 2;
        int step = (((version * 8) + (count * 3) + 5) / ((count * 4) - 4)) * 2;
        var result = new int[count];
        result[0] = 6;
        int position = (version * 4) + 17 - 7;
        for (int i = count - 1; i >= 1; i--, position -= step)
            result[i] = position;
        return result;
    }

    /// <summary>
    /// QR kodu (bayt kipi, UTF-8): en küçük uygun sürüm, Reed-Solomon, en düşük cezalı maske. <paramref name="ecl"/>:
    /// 0 L, 1 M, 2 Q, 3 H. Satır satır modüller (true: koyu); ölçü sürüm * 4 + 17.
    /// </summary>
    public static bool[,] QrCode(byte[] data, int ecl, int? forcedMask = null)
    {
        int version = 1;
        for (; version <= 40; version++)
        {
            int countBits = version < 10 ? 8 : 16;
            if (4 + countBits + (8 * data.Length) <= DataCodewords(version, ecl) * 8)
                break;
        }

        if (version > 40)
            throw new InvalidValueException(ReportText.Format("QR: değer çok uzun ({0} bayt).", data.Length));

        // Veri bitleri: kip (bayt), uzunluk, baytlar, bitiş, dolgu.
        var bits = new List<bool>();
        void Append(int value, int count)
        {
            for (int i = count - 1; i >= 0; i--)
                bits.Add(((value >> i) & 1) == 1);
        }

        Append(4, 4);
        Append(data.Length, version < 10 ? 8 : 16);
        foreach (byte b in data)
            Append(b, 8);
        int capacity = DataCodewords(version, ecl) * 8;
        Append(0, Math.Min(4, capacity - bits.Count));
        Append(0, (8 - (bits.Count % 8)) % 8);
        for (int pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11)
            Append(pad, 8);
        var codewords = new int[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++)
            codewords[i >> 3] |= (bits[i] ? 1 : 0) << (7 - (i & 7));

        // Bloklar ve hata düzeltme; sırayla iç içe.
        int blocks = BlockCount[ecl][version];
        int eccLength = EccPerBlock[ecl][version];
        int raw = RawModules(version) / 8;
        int shortBlocks = blocks - (raw % blocks);
        int shortLength = raw / blocks;
        int[] divisor = Divisor(eccLength);
        var all = new List<int[]>(blocks);
        for (int i = 0, k = 0; i < blocks; i++)
        {
            int length = shortLength - eccLength + (i < shortBlocks ? 0 : 1);
            int[] block = codewords[k..(k + length)];
            k += length;
            int[] ecc = Remainder(block, divisor);
            all.Add([.. block, .. (i < shortBlocks ? [0] : Array.Empty<int>()), .. ecc]);
        }

        var stream = new List<int>(raw);
        for (int i = 0; i < all[0].Length; i++)
        {
            for (int j = 0; j < all.Count; j++)
            {
                if (i != shortLength - eccLength || j >= shortBlocks)
                    stream.Add(all[j][i]);
            }
        }

        int size = (version * 4) + 17;
        var modules = new bool[size, size]; // [y, x]
        var function = new bool[size, size];
        void Set(int x, int y, bool dark)
        {
            modules[y, x] = dark;
            function[y, x] = true;
        }

        for (int i = 0; i < size; i++)
        {
            Set(6, i, i % 2 == 0);
            Set(i, 6, i % 2 == 0);
        }

        void Finder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
            {
                for (int dx = -4; dx <= 4; dx++)
                {
                    int x = cx + dx, y = cy + dy;
                    int distance = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    if (x >= 0 && x < size && y >= 0 && y < size)
                        Set(x, y, distance != 2 && distance != 4);
                }
            }
        }

        Finder(3, 3);
        Finder(size - 4, 3);
        Finder(3, size - 4);

        int[] align = AlignmentPositions(version);
        for (int i = 0; i < align.Length; i++)
        {
            for (int j = 0; j < align.Length; j++)
            {
                if ((i == 0 && j == 0) || (i == 0 && j == align.Length - 1) || (i == align.Length - 1 && j == 0))
                    continue;
                for (int dy = -2; dy <= 2; dy++)
                {
                    for (int dx = -2; dx <= 2; dx++)
                        Set(align[i] + dx, align[j] + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
                }
            }
        }

        void DrawFormat(int mask)
        {
            int value = (FormatBits[ecl] << 3) | mask;
            int remainder = value;
            for (int i = 0; i < 10; i++)
                remainder = (remainder << 1) ^ ((remainder >> 9) * 0x537);
            int format = ((value << 10) | remainder) ^ 0x5412;
            bool Bit(int i) => ((format >> i) & 1) == 1;
            for (int i = 0; i <= 5; i++)
                Set(8, i, Bit(i));
            Set(8, 7, Bit(6));
            Set(8, 8, Bit(7));
            Set(7, 8, Bit(8));
            for (int i = 9; i < 15; i++)
                Set(14 - i, 8, Bit(i));
            for (int i = 0; i < 8; i++)
                Set(size - 1 - i, 8, Bit(i));
            for (int i = 8; i < 15; i++)
                Set(8, size - 15 + i, Bit(i));
            Set(8, size - 8, true);
        }

        DrawFormat(0);
        if (version >= 7)
        {
            int remainder = version;
            for (int i = 0; i < 12; i++)
                remainder = (remainder << 1) ^ ((remainder >> 11) * 0x1F25);
            int info = (version << 12) | remainder;
            for (int i = 0; i < 18; i++)
            {
                bool bit = ((info >> i) & 1) == 1;
                int a = size - 11 + (i % 3), b = i / 3;
                Set(a, b, bit);
                Set(b, a, bit);
            }
        }

        // Veri modülleri: sağ alttan, iki sütunluk şeritlerle yukarı / aşağı.
        int index = 0;
        for (int right = size - 1; right >= 1; right -= 2)
        {
            if (right == 6)
                right = 5;
            for (int vertical = 0; vertical < size; vertical++)
            {
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j;
                    bool upward = ((right + 1) & 2) == 0;
                    int y = upward ? size - 1 - vertical : vertical;
                    if (!function[y, x] && index < stream.Count * 8)
                    {
                        modules[y, x] = ((stream[index >> 3] >> (7 - (index & 7))) & 1) == 1;
                        index++;
                    }
                }
            }
        }

        void ApplyMask(int mask)
        {
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool invert = mask switch
                    {
                        0 => (x + y) % 2 == 0,
                        1 => y % 2 == 0,
                        2 => x % 3 == 0,
                        3 => (x + y) % 3 == 0,
                        4 => ((x / 3) + (y / 2)) % 2 == 0,
                        5 => ((x * y) % 2) + ((x * y) % 3) == 0,
                        6 => (((x * y) % 2) + ((x * y) % 3)) % 2 == 0,
                        _ => (((x + y) % 2) + ((x * y) % 3)) % 2 == 0,
                    };
                    if (!function[y, x] && invert)
                        modules[y, x] = !modules[y, x];
                }
            }
        }

        int chosen = forcedMask ?? -1;
        if (chosen < 0)
        {
            int best = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(mask);
                DrawFormat(mask);
                int penalty = Penalty(modules, size);
                if (penalty < best)
                {
                    best = penalty;
                    chosen = mask;
                }

                ApplyMask(mask); // geri al (XOR)
            }
        }

        ApplyMask(chosen);
        DrawFormat(chosen);
        return modules;
    }

    /// <summary>Maske cezası: uzun aynı renk dizileri, bulucu benzeri desenler, 2x2 bloklar, koyu oranı.</summary>
    private static int Penalty(bool[,] m, int size)
    {
        int penalty = 0;
        var line = new bool[size];
        var text = new StringBuilder(size);
        for (int pass = 0; pass < 2; pass++)
        {
            for (int a = 0; a < size; a++)
            {
                for (int b = 0; b < size; b++)
                    line[b] = pass == 0 ? m[a, b] : m[b, a];
                int run = 1;
                for (int k = 1; k <= size; k++)
                {
                    if (k < size && line[k] == line[k - 1])
                    {
                        run++;
                        continue;
                    }

                    if (run >= 5)
                        penalty += 3 + (run - 5);
                    run = 1;
                }

                text.Clear();
                foreach (bool dark in line)
                    text.Append(dark ? '1' : '0');
                string row = text.ToString();
                foreach (string pattern in new[] { "10111010000", "00001011101" })
                {
                    for (int start = 0; (start = row.IndexOf(pattern, start, StringComparison.Ordinal)) >= 0; start++)
                        penalty += 40;
                }
            }
        }

        for (int y = 0; y < size - 1; y++)
        {
            for (int x = 0; x < size - 1; x++)
            {
                bool c = m[y, x];
                if (c == m[y, x + 1] && c == m[y + 1, x] && c == m[y + 1, x + 1])
                    penalty += 3;
            }
        }

        int darkCount = 0;
        foreach (bool dark in m)
            darkCount += dark ? 1 : 0;
        int total = size * size;
        int k2 = ((Math.Abs((darkCount * 20) - (total * 10)) + total - 1) / total) - 1;
        return penalty + (k2 * 10);
    }
}
