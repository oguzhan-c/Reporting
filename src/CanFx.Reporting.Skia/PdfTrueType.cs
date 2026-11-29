// PdfTrueType.cs: PDF'e gömülü TrueType yazı tipinden glif seçimi (cmap) ve glif çizgileri (glyf); alt küme yazı tipleri için.
using SkiaSharp;

namespace CanFx.Reporting.Skia;

/// <summary>
/// Gömülü TrueType (FontFile2) okuyucusu: cmap alt tabloları (3,1), (3,0), (1,0), (0,x) — biçim 0, 4, 6, 12 — ve glyf
/// çizgileri (basit ve bileşik glifler, ikinci dereceden eğriler). Ad / OS/2 tabloları olmayan alt kümeler de okunur.
/// Çizgiler glif birimindedir (y yukarı); <see cref="UnitsPerEm"/>'e bölününce em.
/// </summary>
internal sealed class PdfTrueType
{
    private readonly byte[] _data;
    private readonly int _glyf;
    private readonly int[] _loca;
    private readonly Dictionary<int, int> _unicode = [], _symbol = [], _mac = [];

    private PdfTrueType(byte[] data, int glyf, int[] loca, int unitsPerEm)
    {
        _data = data;
        _glyf = glyf;
        _loca = loca;
        UnitsPerEm = unitsPerEm;
    }

    public int UnitsPerEm { get; }

    public int GlyphCount => _loca.Length - 1;

    /// <summary>Unicode (3,1 / 0,x) alt tablosu var.</summary>
    public bool HasUnicode => _unicode.Count > 0;

    /// <summary>Okunamazsa ya da glyf yoksa (CFF tabanlı OpenType) <see langword="null"/>.</summary>
    public static PdfTrueType? TryCreate(byte[] data)
    {
        try
        {
            return Create(data);
        }
        catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    private static PdfTrueType? Create(byte[] data)
    {
        if (data.Length < 12)
            return null;
        int count = U16(data, 4);
        var tables = new Dictionary<string, (int Offset, int Length)>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (i * 16);
            string tag = System.Text.Encoding.ASCII.GetString(data, record, 4);
            tables[tag] = ((int)U32(data, record + 8), (int)U32(data, record + 12));
        }

        if (!tables.TryGetValue("head", out var head) || !tables.TryGetValue("loca", out var loca) || !tables.TryGetValue("glyf", out var glyf) || !tables.TryGetValue("maxp", out var maxp))
            return null;
        int unitsPerEm = Math.Clamp(U16(data, head.Offset + 18), 16, 16384);
        bool longLoca = S16(data, head.Offset + 50) == 1;
        int glyphs = U16(data, maxp.Offset + 4);
        int available = longLoca ? (loca.Length / 4) - 1 : (loca.Length / 2) - 1;
        glyphs = Math.Clamp(Math.Min(glyphs, available), 0, 65535);
        int[] offsets = new int[glyphs + 1];
        for (int g = 0; g <= glyphs; g++)
            offsets[g] = longLoca ? (int)U32(data, loca.Offset + (g * 4)) : U16(data, loca.Offset + (g * 2)) * 2;

        var font = new PdfTrueType(data, glyf.Offset, offsets, unitsPerEm);
        if (tables.TryGetValue("cmap", out var cmap))
            font.ReadCmap(cmap.Offset);
        return font;
    }

    /// <summary>
    /// Basit yazı tipinde kodun glifi (ISO 32000, 9.6.5.4): Unicode biliniyorsa (3,1); simgesel tabloda F000 + kod, kod;
    /// Mac tablosunda kod. Bulunmazsa 0.
    /// </summary>
    public int GlyphForCode(int code, int? unicode)
    {
        if (unicode is { } u && _unicode.TryGetValue(u, out int byUnicode))
            return byUnicode;
        foreach (int key in (ReadOnlySpan<int>)[0xF000 + code, code, 0xF100 + code, 0xF200 + code])
        {
            if (_symbol.TryGetValue(key, out int bySymbol))
                return bySymbol;
        }

        return _mac.TryGetValue(code, out int byMac) ? byMac : 0;
    }

    /// <summary>Glifin çizgisi (glif birimi, y yukarı); boş glifte <see langword="null"/>.</summary>
    public SKPath? Outline(int glyph)
    {
        using var path = new PathText();
        if (!Append(path, glyph, SKMatrix.Identity, 0) || path.IsEmpty)
            return null;
        return path.Detach();
    }

    private bool Append(PathText path, int glyph, SKMatrix transform, int depth)
    {
        if (glyph < 0 || glyph >= GlyphCount || depth > 8)
            return false;
        int start = _glyf + _loca[glyph], end = _glyf + _loca[glyph + 1];
        if (end <= start || end > _data.Length)
            return false;
        int contours = S16(_data, start);
        return contours >= 0 ? Simple(path, start, contours, transform) : Composite(path, start, transform, depth);
    }

    private bool Simple(PathText path, int start, int contours, SKMatrix transform)
    {
        int at = start + 10;
        int[] ends = new int[contours];
        for (int c = 0; c < contours; c++, at += 2)
            ends[c] = U16(_data, at);
        int points = contours == 0 ? 0 : ends[^1] + 1;
        at += 2 + U16(_data, at); // komutlar atlanır
        byte[] flags = new byte[points];
        for (int p = 0; p < points;)
        {
            byte flag = _data[at++];
            flags[p++] = flag;
            if ((flag & 8) != 0)
            {
                int repeat = _data[at++];
                for (int r = 0; r < repeat && p < points; r++)
                    flags[p++] = flag;
            }
        }

        int[] xs = new int[points], ys = new int[points];
        int value = 0;
        for (int p = 0; p < points; p++)
        {
            byte flag = flags[p];
            if ((flag & 2) != 0)
                value += (flag & 16) != 0 ? _data[at++] : -_data[at++];
            else if ((flag & 16) == 0)
            {
                value += S16(_data, at);
                at += 2;
            }

            xs[p] = value;
        }

        value = 0;
        for (int p = 0; p < points; p++)
        {
            byte flag = flags[p];
            if ((flag & 4) != 0)
                value += (flag & 32) != 0 ? _data[at++] : -_data[at++];
            else if ((flag & 32) == 0)
            {
                value += S16(_data, at);
                at += 2;
            }

            ys[p] = value;
        }

        int first = 0;
        for (int c = 0; c < contours; c++)
        {
            int last = ends[c];
            if (last >= first)
                Contour(path, xs, ys, flags, first, last, transform);
            first = last + 1;
        }

        return true;
    }

    /// <summary>İkinci dereceden kontur: ardışık eğri dışı noktaların ortası örtük eğri üstü nokta.</summary>
    private static void Contour(PathText path, int[] xs, int[] ys, byte[] flags, int first, int last, SKMatrix transform)
    {
        int count = last - first + 1;
        SKPoint Point(int k) => transform.MapPoint(xs[first + (k % count)], ys[first + (k % count)]);
        bool On(int k) => (flags[first + (k % count)] & 1) != 0;

        // Başlangıç: ilk eğri üstü nokta; yoksa ilk iki eğri dışının ortası.
        int origin = Enumerable.Range(0, count).FirstOrDefault(On, -1);
        SKPoint begin = origin >= 0 ? Point(origin) : Mid(Point(0), Point(1));
        int offset = origin >= 0 ? origin : 0;
        path.MoveTo(begin);
        SKPoint? control = null;
        for (int k = 1; k <= count; k++)
        {
            int index = offset + k;
            SKPoint point = Point(index);
            if (On(index))
            {
                if (control is { } c)
                    path.QuadTo(c, point);
                else
                    path.LineTo(point);
                control = null;
            }
            else
            {
                if (control is { } c)
                    path.QuadTo(c, Mid(c, point));
                control = point;
            }
        }

        if (control is { } tail)
            path.QuadTo(tail, begin);
        path.Close();

        static SKPoint Mid(SKPoint a, SKPoint b) => new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
    }

    private bool Composite(PathText path, int start, SKMatrix transform, int depth)
    {
        int at = start + 10;
        bool drawn = false;
        int flags;
        do
        {
            flags = U16(_data, at);
            int glyph = U16(_data, at + 2);
            at += 4;
            float dx, dy;
            if ((flags & 1) != 0)
            {
                dx = S16(_data, at);
                dy = S16(_data, at + 2);
                at += 4;
            }
            else
            {
                dx = (sbyte)_data[at];
                dy = (sbyte)_data[at + 1];
                at += 2;
            }

            if ((flags & 2) == 0)
                dx = dy = 0; // nokta eşleme desteklenmez
            float a = 1, b = 0, c = 0, d = 1;
            if ((flags & 8) != 0)
            {
                a = d = F2Dot14(at);
                at += 2;
            }
            else if ((flags & 0x40) != 0)
            {
                a = F2Dot14(at);
                d = F2Dot14(at + 2);
                at += 4;
            }
            else if ((flags & 0x80) != 0)
            {
                a = F2Dot14(at);
                b = F2Dot14(at + 2);
                c = F2Dot14(at + 4);
                d = F2Dot14(at + 6);
                at += 8;
            }

            var local = new SKMatrix(a, c, dx, b, d, dy, 0, 0, 1);
            drawn |= Append(path, glyph, SKMatrix.Concat(transform, local), depth + 1);
        }
        while ((flags & 0x20) != 0);

        return drawn;
    }

    private void ReadCmap(int cmap)
    {
        int count = U16(_data, cmap + 2);
        for (int i = 0; i < count; i++)
        {
            int platform = U16(_data, cmap + 4 + (i * 8)), encoding = U16(_data, cmap + 6 + (i * 8));
            int table = cmap + (int)U32(_data, cmap + 8 + (i * 8));
            Dictionary<int, int>? target = (platform, encoding) switch
            {
                (3, 1) or (3, 10) or (0, _) => _unicode,
                (3, 0) => _symbol,
                (1, 0) => _mac,
                _ => null,
            };
            if (target is null || target.Count > 0)
                continue;
            try
            {
                Subtable(table, target);
            }
            catch (IndexOutOfRangeException)
            {
                // bozuk alt tablo: okunabildiği kadarı
            }
        }
    }

    private void Subtable(int at, Dictionary<int, int> map)
    {
        switch (U16(_data, at))
        {
            case 0:
                for (int code = 0; code < 256; code++)
                    map.TryAdd(code, _data[at + 6 + code]);
                break;

            case 4:
            {
                int segments = U16(_data, at + 6) / 2;
                int endCodes = at + 14, startCodes = endCodes + (segments * 2) + 2, deltas = startCodes + (segments * 2), ranges = deltas + (segments * 2);
                for (int s = 0; s < segments; s++)
                {
                    int end = U16(_data, endCodes + (s * 2)), begin = U16(_data, startCodes + (s * 2));
                    int delta = S16(_data, deltas + (s * 2)), range = U16(_data, ranges + (s * 2));
                    for (int code = begin; code <= end && code != 0xFFFF; code++)
                    {
                        int glyph = range == 0
                            ? (code + delta) & 0xFFFF
                            : U16(_data, ranges + (s * 2) + range + ((code - begin) * 2)) is var raw && raw != 0 ? (raw + delta) & 0xFFFF : 0;
                        if (glyph != 0)
                            map.TryAdd(code, glyph);
                    }
                }

                break;
            }

            case 6:
            {
                int first = U16(_data, at + 6), entries = U16(_data, at + 8);
                for (int k = 0; k < entries; k++)
                    map.TryAdd(first + k, U16(_data, at + 10 + (k * 2)));
                break;
            }

            case 12:
            {
                long groups = U32(_data, at + 12);
                for (long g = 0; g < groups && map.Count < 200_000; g++)
                {
                    int group = at + 16 + (int)(g * 12);
                    long begin = U32(_data, group), end = U32(_data, group + 4), glyph = U32(_data, group + 8);
                    for (long code = begin; code <= end && code <= 0x10FFFF; code++)
                        map.TryAdd((int)code, (int)(glyph + code - begin));
                }

                break;
            }
        }
    }

    private float F2Dot14(int at) => S16(_data, at) / 16384f;

    private static int U16(byte[] data, int at) => (data[at] << 8) | data[at + 1];

    private static int S16(byte[] data, int at) => (short)U16(data, at);

    private static uint U32(byte[] data, int at) => ((uint)data[at] << 24) | ((uint)data[at + 1] << 16) | ((uint)data[at + 2] << 8) | data[at + 3];
}
