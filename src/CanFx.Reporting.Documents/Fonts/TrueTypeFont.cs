// Fonts/TrueTypeFont.cs: TrueType (.ttf) okuyucu: ölçüler, karakter → glif eşlemesi ve PDF'e gömmek için alt küme.
using System.Buffers.Binary;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// TrueType yazı tipi (glyf tabanlı; CFF'li .otf desteklenmez). Okunanlar: birim (unitsPerEm), yükseliş/iniş, glif
/// genişlikleri (hmtx), karakter eşlemesi (cmap biçim 4 ve 12), PostScript adı. <see cref="Subset"/> kullanılmayan
/// gliflerin verisini boşaltır; glif numaraları değişmez (PDF'te Identity-H + CIDToGIDMap /Identity).
/// </summary>
internal sealed class TrueTypeFont
{
    private static readonly string[] Required = ["head", "hhea", "maxp", "hmtx", "cmap", "loca", "glyf"];

    // PDF'e gömülen alt kümede kalan tablolar (ISO 32000: CIDFontType2 için gerekenler).
    private static readonly string[] Embedded = ["cvt ", "fpgm", "glyf", "head", "hhea", "hmtx", "loca", "maxp", "prep"];

    private readonly byte[] _data;
    private readonly Dictionary<string, (int Offset, int Length)> _tables = new(StringComparer.Ordinal);
    private readonly ushort[] _advances;
    private readonly Dictionary<int, ushort> _cmap = new();
    private readonly int[] _loca;

    public TrueTypeFont(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        _data = data;
        if (data.Length < 12)
            throw Invalid("dosya çok kısa");
        uint version = U32(0);
        if (version == 0x4F54544F) // 'OTTO'
            throw new ReportDefinitionException(ReportText.Get("CFF tabanlı OpenType (.otf) yazı tipi desteklenmiyor; TrueType (.ttf) kullanın."));
        if (version != 0x00010000 && version != 0x74727565) // 1.0 ya da 'true'
            throw Invalid("TrueType değil");

        int count = U16(4);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (i * 16);
            Check(record, 16);
            string tag = Encoding.ASCII.GetString(data, record, 4);
            long offset = U32(record + 8);
            long length = U32(record + 12);
            if (offset + length > data.Length)
                throw Invalid($"'{tag}' tablosu dosyanın dışında");
            _tables[tag] = ((int)offset, (int)length);
        }

        foreach (string tag in Required)
        {
            if (!_tables.ContainsKey(tag))
                throw Invalid($"'{tag}' tablosu yok");
        }

        int head = Table("head");
        UnitsPerEm = U16(head + 18);
        if (UnitsPerEm is < 16 or > 16384)
            throw Invalid("unitsPerEm geçersiz");
        XMin = S16(head + 36);
        YMin = S16(head + 38);
        XMax = S16(head + 40);
        YMax = S16(head + 42);
        int macStyle = U16(head + 44);
        IsBold = (macStyle & 1) != 0;
        IsItalic = (macStyle & 2) != 0;
        bool longLoca = S16(head + 50) == 1;

        int hhea = Table("hhea");
        Ascender = S16(hhea + 4);
        Descender = S16(hhea + 6);
        int metrics = U16(hhea + 34);

        GlyphCount = U16(Table("maxp") + 4);
        if (GlyphCount == 0)
            throw Invalid("glif yok");
        metrics = Math.Clamp(metrics, 1, GlyphCount);

        int hmtx = Table("hmtx");
        _advances = new ushort[GlyphCount];
        ushort advance = 0;
        for (int g = 0; g < GlyphCount; g++)
        {
            if (g < metrics)
                advance = (ushort)U16(hmtx + (g * 4));
            _advances[g] = advance;
        }

        int loca = Table("loca");
        _loca = new int[GlyphCount + 1];
        for (int g = 0; g <= GlyphCount; g++)
            _loca[g] = longLoca ? (int)U32(loca + (g * 4)) : U16(loca + (g * 2)) * 2;

        ReadCmap();

        if (_tables.TryGetValue("OS/2", out (int Offset, int Length) os2) && os2.Length >= 90 && U16(os2.Offset) >= 2)
            CapHeight = S16(os2.Offset + 88);
        else
            CapHeight = (int)(Ascender * 0.7);
        if (_tables.TryGetValue("post", out (int Offset, int Length) post) && post.Length >= 8)
            ItalicAngle = (int)U32(post.Offset + 4) / 65536.0;

        PostScriptName = Sanitize(ReadName(6) ?? ReadName(4) ?? "CanFxFont");
        FamilyName = (ReadName(16) ?? ReadName(1))?.Trim() is { Length: > 0 } family ? family : PostScriptName;
        string style = (ReadName(17) ?? ReadName(2) ?? string.Empty).ToLowerInvariant();
        IsBold |= style.Contains("bold", StringComparison.Ordinal);
        IsItalic |= style.Contains("italic", StringComparison.Ordinal) || style.Contains("oblique", StringComparison.Ordinal);
    }

    /// <summary>Aile adı (name tablosu: tipografik aile, yoksa aile).</summary>
    public string FamilyName { get; }

    /// <summary>Dosyanın kendisi (HTML'e gömmek için).</summary>
    public byte[] Data => _data;

    public int UnitsPerEm { get; }

    public int Ascender { get; }

    /// <summary>İniş (negatif).</summary>
    public int Descender { get; }

    public int CapHeight { get; }

    public double ItalicAngle { get; }

    public int XMin { get; }

    public int YMin { get; }

    public int XMax { get; }

    public int YMax { get; }

    public int GlyphCount { get; }

    public bool IsBold { get; private set; }

    public bool IsItalic { get; private set; }

    /// <summary>PDF'teki /BaseFont adı (boşluk ve özel karakterler olmadan).</summary>
    public string PostScriptName { get; }

    /// <summary>Karakterin glifi; yazı tipinde yoksa 0 (.notdef).</summary>
    public int GlyphId(int codePoint) => _cmap.TryGetValue(codePoint, out ushort glyph) ? glyph : 0;

    public bool HasGlyph(int codePoint) => _cmap.ContainsKey(codePoint);

    /// <summary>Glifin genişliği (yazı tipi birimi).</summary>
    public int Advance(int glyph) => glyph >= 0 && glyph < _advances.Length ? _advances[glyph] : 0;

    /// <summary>Metnin genişliği (punto).</summary>
    public double Width(string text, double size)
    {
        long units = 0;
        foreach (Rune rune in text.EnumerateRunes())
            units += Advance(GlyphId(rune.Value));
        return units * size / UnitsPerEm;
    }

    /// <summary>
    /// PDF'e gömülecek yazı tipi dosyası: yalnızca <paramref name="glyphs"/> (ve bileşik gliflerin parçaları) kalır,
    /// diğer gliflerin verisi boşaltılır. Glif numaraları aynı kalır.
    /// </summary>
    public byte[] Subset(IEnumerable<int> glyphs)
    {
        var keep = new HashSet<int> { 0 };
        var pending = new Stack<int>(glyphs.Where(g => g > 0 && g < GlyphCount));
        while (pending.Count > 0)
        {
            int glyph = pending.Pop();
            if (!keep.Add(glyph))
                continue;
            foreach (int component in Components(glyph))
            {
                if (!keep.Contains(component))
                    pending.Push(component);
            }
        }

        // glyf ve loca (uzun biçim) yeniden
        int glyf = Table("glyf");
        int glyfLength = _tables["glyf"].Length;
        using var glyfOut = new MemoryStream();
        var loca = new byte[(GlyphCount + 1) * 4];
        for (int g = 0; g < GlyphCount; g++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(g * 4), (uint)glyfOut.Length);
            int start = _loca[g];
            int end = _loca[g + 1];
            if (keep.Contains(g) && end > start && end <= glyfLength)
            {
                glyfOut.Write(_data, glyf + start, end - start);
                while (glyfOut.Length % 4 != 0)
                    glyfOut.WriteByte(0);
            }
        }

        BinaryPrimitives.WriteUInt32BigEndian(loca.AsSpan(GlyphCount * 4), (uint)glyfOut.Length);

        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (string tag in Embedded)
        {
            if (!_tables.TryGetValue(tag, out (int Offset, int Length) table))
                continue;
            tables[tag] = tag switch
            {
                "glyf" => glyfOut.ToArray(),
                "loca" => loca,
                _ => _data.AsSpan(table.Offset, table.Length).ToArray(),
            };
        }

        byte[] head = tables["head"];
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(8), 0); // checkSumAdjustment sonra
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), 1); // indexToLocFormat: uzun
        return WriteFont(tables);
    }

    // ---------------------------------------------------------------- yazma

    private static byte[] WriteFont(SortedDictionary<string, byte[]> tables)
    {
        int count = tables.Count;
        int power = 1;
        int selector = 0;
        while (power * 2 <= count)
        {
            power *= 2;
            selector++;
        }

        int offset = 12 + (count * 16);
        using var output = new MemoryStream();
        var header = new byte[offset];
        BinaryPrimitives.WriteUInt32BigEndian(header, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)count);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(6), (ushort)(power * 16));
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(8), (ushort)selector);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(10), (ushort)((count * 16) - (power * 16)));

        int i = 0;
        int headOffset = 0;
        foreach ((string tag, byte[] data) in tables)
        {
            int record = 12 + (i * 16);
            Encoding.ASCII.GetBytes(tag, header.AsSpan(record, 4));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(record + 4), Checksum(data));
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(record + 8), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(record + 12), (uint)data.Length);
            if (tag == "head")
                headOffset = offset;
            offset += (data.Length + 3) & ~3;
            i++;
        }

        output.Write(header);
        foreach (byte[] data in tables.Values)
        {
            output.Write(data);
            for (int pad = data.Length; pad % 4 != 0; pad++)
                output.WriteByte(0);
        }

        byte[] font = output.ToArray();
        uint adjustment = unchecked(0xB1B0AFBA - Checksum(font));
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(headOffset + 8), adjustment);
        return font;
    }

    private static uint Checksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i += 4)
        {
            uint word = 0;
            for (int b = 0; b < 4; b++)
                word = (word << 8) | (i + b < data.Length ? data[i + b] : 0u);
            sum = unchecked(sum + word);
        }

        return sum;
    }

    // ---------------------------------------------------------------- okuma

    /// <summary>Bileşik glifin parçaları (basit glifte boş).</summary>
    private IEnumerable<int> Components(int glyph)
    {
        int start = _loca[glyph];
        int end = _loca[glyph + 1];
        if (end - start < 10)
            yield break;
        int offset = Table("glyf") + start;
        if (S16(offset) >= 0)
            yield break;

        int position = offset + 10;
        int limit = offset + (end - start);
        while (position + 4 <= limit)
        {
            int flags = U16(position);
            int component = U16(position + 2);
            if (component < GlyphCount)
                yield return component;
            position += 4;
            position += (flags & 0x0001) != 0 ? 4 : 2; // ARG_1_AND_2_ARE_WORDS
            if ((flags & 0x0008) != 0) // WE_HAVE_A_SCALE
                position += 2;
            else if ((flags & 0x0040) != 0) // WE_HAVE_AN_X_AND_Y_SCALE
                position += 4;
            else if ((flags & 0x0080) != 0) // WE_HAVE_A_TWO_BY_TWO
                position += 8;
            if ((flags & 0x0020) == 0) // MORE_COMPONENTS
                yield break;
        }
    }

    /// <summary>Unicode eşlemesi: (3,10) ve (0,x) biçim 12 önce, sonra (3,1) / (0,x) biçim 4.</summary>
    private void ReadCmap()
    {
        int cmap = Table("cmap");
        int count = U16(cmap + 2);
        int format4 = -1;
        int format12 = -1;
        for (int i = 0; i < count; i++)
        {
            int record = cmap + 4 + (i * 8);
            int platform = U16(record);
            int encoding = U16(record + 2);
            int subtable = cmap + (int)U32(record + 4);
            bool unicode = platform == 0 || (platform == 3 && encoding is 1 or 10);
            if (!unicode)
                continue;
            int format = U16(subtable);
            if (format == 12 && format12 < 0)
                format12 = subtable;
            else if (format == 4 && format4 < 0)
                format4 = subtable;
        }

        if (format12 >= 0)
            ReadFormat12(format12);
        else if (format4 >= 0)
            ReadFormat4(format4);
        else
            throw Invalid("Unicode karakter eşlemesi (cmap) yok");
    }

    private void ReadFormat4(int table)
    {
        int segments = U16(table + 6) / 2;
        int ends = table + 14;
        int starts = ends + (segments * 2) + 2;
        int deltas = starts + (segments * 2);
        int ranges = deltas + (segments * 2);
        for (int s = 0; s < segments; s++)
        {
            int end = U16(ends + (s * 2));
            int start = U16(starts + (s * 2));
            int delta = S16(deltas + (s * 2));
            int rangeOffset = U16(ranges + (s * 2));
            for (int c = start; c <= end && c != 0xFFFF; c++)
            {
                int glyph;
                if (rangeOffset == 0)
                {
                    glyph = (c + delta) & 0xFFFF;
                }
                else
                {
                    int address = ranges + (s * 2) + rangeOffset + ((c - start) * 2);
                    if (address + 2 > _data.Length)
                        continue;
                    glyph = U16(address);
                    if (glyph != 0)
                        glyph = (glyph + delta) & 0xFFFF;
                }

                if (glyph > 0 && glyph < GlyphCount)
                    _cmap.TryAdd(c, (ushort)glyph);
            }
        }
    }

    private void ReadFormat12(int table)
    {
        long groups = U32(table + 12);
        long mapped = 0;
        for (long i = 0; i < groups; i++)
        {
            int record = table + 16 + (int)(i * 12);
            long start = U32(record);
            long end = U32(record + 4);
            long glyph = U32(record + 8);
            if (end < start || end > 0x10FFFF)
                continue;
            mapped += end - start + 1;
            if (mapped > 0x110000)
                throw Invalid("cmap çok büyük");
            for (long c = start; c <= end; c++, glyph++)
            {
                if (glyph > 0 && glyph < GlyphCount)
                    _cmap.TryAdd((int)c, (ushort)glyph);
            }
        }
    }

    /// <summary>name tablosundan ad (Windows Unicode önce, sonra Mac Roman).</summary>
    private string? ReadName(int id)
    {
        if (!_tables.TryGetValue("name", out (int Offset, int Length) name) || name.Length < 6)
            return null;
        int count = U16(name.Offset + 2);
        int strings = name.Offset + U16(name.Offset + 4);
        string? fallback = null;
        for (int i = 0; i < count; i++)
        {
            int record = name.Offset + 6 + (i * 12);
            if (record + 12 > name.Offset + name.Length)
                break;
            int platform = U16(record);
            int nameId = U16(record + 6);
            int length = U16(record + 8);
            int offset = strings + U16(record + 10);
            if (nameId != id || offset + length > _data.Length)
                continue;
            if (platform is 0 or 3)
                return Encoding.BigEndianUnicode.GetString(_data, offset, length);
            if (platform == 1)
                fallback ??= Encoding.Latin1.GetString(_data, offset, length);
        }

        return fallback;
    }

    private static string Sanitize(string name)
    {
        var builder = new StringBuilder();
        foreach (char c in name)
        {
            if (c is > ' ' and < '\u007f' and not ('[' or ']' or '(' or ')' or '{' or '}' or '<' or '>' or '/' or '%' or '#'))
                builder.Append(c);
        }

        return builder.Length == 0 ? "CanFxFont" : builder.ToString();
    }

    private int Table(string tag) => _tables[tag].Offset;

    private void Check(int offset, int length)
    {
        if (offset < 0 || offset + length > _data.Length)
            throw Invalid("dosya bozuk (tablo sınırı aşıldı)");
    }

    private int U16(int offset)
    {
        Check(offset, 2);
        return BinaryPrimitives.ReadUInt16BigEndian(_data.AsSpan(offset));
    }

    private int S16(int offset)
    {
        Check(offset, 2);
        return BinaryPrimitives.ReadInt16BigEndian(_data.AsSpan(offset));
    }

    private uint U32(int offset)
    {
        Check(offset, 4);
        return BinaryPrimitives.ReadUInt32BigEndian(_data.AsSpan(offset));
    }

    private static ReportDefinitionException Invalid(string detail) =>
        new(ReportText.Format("Yazı tipi okunamadı: {0}.", detail));
}
