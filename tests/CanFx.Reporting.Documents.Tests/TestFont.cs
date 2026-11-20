// TestFont.cs: testler için küçük TrueType dosyası (dışarıdan yazı tipi gerekmez): 6 glif, biri bileşik.
using System.Buffers.Binary;
using System.Text;

namespace CanFx.Reporting.Documents.Tests;

/// <summary>
/// Glifler: 0 .notdef, 1 'A' (600), 2 'ğ' (550), 3 'B' (620, bileşik: 1'i kullanır), 4 'Z' (700), 5 ' ' (250, boş).
/// Birim 1000, yükseliş 800, iniş -200.
/// </summary>
internal static class TestFont
{
    public static readonly int[] Advances = [500, 600, 550, 620, 700, 250];

    public static byte[] Build(string postScriptName = "TestSans-Regular", bool bold = false, string family = "Test Sans")
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);

        // glyf ve loca (kısa biçim)
        var glyphs = new List<byte[]> { Box(0, 0, 400, 700), Box(50, 0, 550, 700), Box(50, 0, 500, 500), Composite(1), Box(20, 0, 680, 700), Array.Empty<byte>() };
        using var glyf = new MemoryStream();
        var loca = new byte[(glyphs.Count + 1) * 2];
        for (int g = 0; g < glyphs.Count; g++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(g * 2), (ushort)(glyf.Length / 2));
            glyf.Write(glyphs[g]);
            while (glyf.Length % 4 != 0)
                glyf.WriteByte(0);
        }

        BinaryPrimitives.WriteUInt16BigEndian(loca.AsSpan(glyphs.Count * 2), (ushort)(glyf.Length / 2));
        tables["glyf"] = glyf.ToArray();
        tables["loca"] = loca;

        var head = new byte[54];
        BinaryPrimitives.WriteUInt32BigEndian(head, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(head.AsSpan(12), 0x5F0F3CF5);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(18), 1000);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(36), 0);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(38), -200);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(40), 700);
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(42), 800);
        BinaryPrimitives.WriteUInt16BigEndian(head.AsSpan(44), (ushort)(bold ? 1 : 0));
        BinaryPrimitives.WriteInt16BigEndian(head.AsSpan(50), 0); // kısa loca
        tables["head"] = head;

        var hhea = new byte[36];
        BinaryPrimitives.WriteUInt32BigEndian(hhea, 0x00010000);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(4), 800);
        BinaryPrimitives.WriteInt16BigEndian(hhea.AsSpan(6), -200);
        BinaryPrimitives.WriteUInt16BigEndian(hhea.AsSpan(34), (ushort)Advances.Length);
        tables["hhea"] = hhea;

        var maxp = new byte[6];
        BinaryPrimitives.WriteUInt32BigEndian(maxp, 0x00005000);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)Advances.Length);
        tables["maxp"] = maxp;

        var hmtx = new byte[Advances.Length * 4];
        for (int g = 0; g < Advances.Length; g++)
            BinaryPrimitives.WriteUInt16BigEndian(hmtx.AsSpan(g * 4), (ushort)Advances[g]);
        tables["hmtx"] = hmtx;

        tables["cmap"] = Cmap([(' ', 5), ('A', 1), ('B', 3), ('Z', 4), ('ğ', 2)]);
        tables["name"] = Name(postScriptName, family, bold ? "Bold" : "Regular");

        return Write(tables);
    }

    /// <summary>Tek konturlu dikdörtgen glif.</summary>
    private static byte[] Box(short xMin, short yMin, short xMax, short yMax)
    {
        using var data = new MemoryStream();
        void S16(int value)
        {
            Span<byte> b = stackalloc byte[2];
            BinaryPrimitives.WriteInt16BigEndian(b, (short)value);
            data.Write(b);
        }

        S16(1);
        S16(xMin);
        S16(yMin);
        S16(xMax);
        S16(yMax);
        S16(3); // endPtsOfContours
        S16(0); // instructionLength
        for (int i = 0; i < 4; i++)
            data.WriteByte(0x01); // eğri üstünde, koordinatlar 2 bayt
        foreach (int dx in new[] { xMin, xMax - xMin, 0, xMin - xMax })
            S16(dx);
        foreach (int dy in new[] { yMin, 0, yMax - yMin, 0 })
            S16(dy);
        return data.ToArray();
    }

    /// <summary>Bileşik glif: <paramref name="component"/> glifi (0, 0) konumunda.</summary>
    private static byte[] Composite(int component)
    {
        var data = new byte[10 + 8];
        BinaryPrimitives.WriteInt16BigEndian(data, -1);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(6), 550);
        BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(8), 700);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(10), 0x0003); // ARG_1_AND_2_ARE_WORDS | ARGS_ARE_XY_VALUES
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(12), (ushort)component);
        return data;
    }

    /// <summary>cmap: (3,1) biçim 4, karakter başına bir parça + 0xFFFF.</summary>
    private static byte[] Cmap((char Char, int Glyph)[] map)
    {
        int segments = map.Length + 1;
        int length = 16 + (segments * 8);
        var data = new byte[12 + length];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(2), 1);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), 3);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(6), 1);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), 12);
        int t = 12;
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(t), 4);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(t + 2), (ushort)length);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(t + 6), (ushort)(segments * 2));
        int ends = t + 14, starts = ends + (segments * 2) + 2, deltas = starts + (segments * 2), ranges = deltas + (segments * 2);
        for (int s = 0; s < segments; s++)
        {
            int c = s < map.Length ? map[s].Char : 0xFFFF;
            int delta = s < map.Length ? map[s].Glyph - c : 1;
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(ends + (s * 2)), (ushort)c);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(starts + (s * 2)), (ushort)c);
            BinaryPrimitives.WriteInt16BigEndian(data.AsSpan(deltas + (s * 2)), (short)delta);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(ranges + (s * 2)), 0);
        }

        return data;
    }

    /// <summary>name tablosu: 1 aile, 2 kesim, 6 PostScript adı (Windows, UTF-16BE).</summary>
    private static byte[] Name(string postScriptName, string family, string style)
    {
        (int Id, byte[] Text)[] names =
        [
            (1, Encoding.BigEndianUnicode.GetBytes(family)),
            (2, Encoding.BigEndianUnicode.GetBytes(style)),
            (6, Encoding.BigEndianUnicode.GetBytes(postScriptName)),
        ];
        int header = 6 + (names.Length * 12);
        var data = new byte[header + names.Sum(n => n.Text.Length)];
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(2), (ushort)names.Length);
        BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(4), (ushort)header);
        int offset = 0;
        for (int i = 0; i < names.Length; i++)
        {
            int record = 6 + (i * 12);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record), 3);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 4), 0x0409);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 6), (ushort)names[i].Id);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 8), (ushort)names[i].Text.Length);
            BinaryPrimitives.WriteUInt16BigEndian(data.AsSpan(record + 10), (ushort)offset);
            names[i].Text.CopyTo(data, header + offset);
            offset += names[i].Text.Length;
        }

        return data;
    }

    private static byte[] Write(SortedDictionary<string, byte[]> tables)
    {
        int offset = 12 + (tables.Count * 16);
        var header = new byte[offset];
        BinaryPrimitives.WriteUInt32BigEndian(header, 0x00010000);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)tables.Count);
        using var output = new MemoryStream();
        int i = 0;
        foreach ((string tag, byte[] data) in tables)
        {
            int record = 12 + (i++ * 16);
            Encoding.ASCII.GetBytes(tag).CopyTo(header, record);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(record + 8), (uint)offset);
            BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(record + 12), (uint)data.Length);
            offset += (data.Length + 3) & ~3;
        }

        output.Write(header);
        foreach (byte[] data in tables.Values)
        {
            output.Write(data);
            for (int pad = data.Length; pad % 4 != 0; pad++)
                output.WriteByte(0);
        }

        return output.ToArray();
    }

    /// <summary>Gömülü (alt küme) dosyada glifin veri uzunluğu (uzun loca).</summary>
    public static int GlyphLength(byte[] font, int glyph)
    {
        int count = BinaryPrimitives.ReadUInt16BigEndian(font.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (i * 16);
            if (Encoding.ASCII.GetString(font, record, 4) != "loca")
                continue;
            int loca = (int)BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(record + 8));
            return (int)(BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(loca + ((glyph + 1) * 4))) - BinaryPrimitives.ReadUInt32BigEndian(font.AsSpan(loca + (glyph * 4))));
        }

        throw new InvalidOperationException("loca yok");
    }
}
