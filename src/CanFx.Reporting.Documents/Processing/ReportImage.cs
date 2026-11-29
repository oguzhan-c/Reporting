// Processing/ReportImage.cs: Görüntü verisi: kaynağın çözülmesi (byte[], base64, data URI, adlı görüntü), biçim ve ölçü, PNG çözme.
using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>Tanınan görüntü: baytlar, MIME tipi ve piksel ölçüsü.</summary>
/// <param name="Bytes">Dosyanın baytları.</param>
/// <param name="ContentType"><c>image/png</c>, <c>image/jpeg</c>, <c>image/gif</c>, <c>image/bmp</c>.</param>
/// <param name="PixelWidth">Genişlik (piksel).</param>
/// <param name="PixelHeight">Yükseklik (piksel).</param>
internal sealed record ReportImageData(byte[] Bytes, string ContentType, int PixelWidth, int PixelHeight);

/// <summary>Görüntü yardımcıları (dış paket yok).</summary>
internal static class ReportImage
{
    /// <summary>Çözülen görüntünün en çok piksel sayısı (bellek koruması).</summary>
    public const long MaxPixels = 40_000_000;

    /// <summary>
    /// İfade sonucunu ya da sabit veriyi görüntüye çevirir: <c>byte[]</c>, <c>data:image/...;base64,...</c>, raporun adlı
    /// görüntüsü (<see cref="ReportDocument.Images"/>) ya da base64 metin. Tanınmıyorsa null.
    /// </summary>
    public static ReportImageData? Load(object? value, IReadOnlyDictionary<string, string>? images)
    {
        byte[]? bytes = value switch
        {
            byte[] b => b,
            ReadOnlyMemory<byte> m => m.ToArray(),
            string text => FromText(text, images, depth: 0),
            _ => null,
        };
        return bytes is null ? null : Identify(bytes);
    }

    /// <summary>İfade sonucunun ya da sabit verinin baytları (görüntü olması gerekmez: PDF içeriği).</summary>
    public static byte[]? Bytes(object? value, IReadOnlyDictionary<string, string>? images) => value switch
    {
        byte[] b => b,
        ReadOnlyMemory<byte> m => m.ToArray(),
        string text => FromText(text, images, depth: 0),
        _ => null,
    };

    private static byte[]? FromText(string text, IReadOnlyDictionary<string, string>? images, int depth)
    {
        text = text.Trim();
        if (text.Length == 0)
            return null;
        if (depth == 0 && images is not null && images.TryGetValue(text, out string? named))
            return FromText(named, null, depth + 1);
        if (text.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
        {
            int comma = text.IndexOf(',', StringComparison.Ordinal);
            if (comma < 0 || !text.AsSpan(0, comma).EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
                return null;
            text = text[(comma + 1)..];
        }

        var buffer = new byte[(text.Length * 3 / 4) + 3];
        return Convert.TryFromBase64String(text, buffer, out int written) ? buffer[..written] : null;
    }

    /// <summary>Biçimi ve ölçüyü başlıktan bulur (PNG, JPEG, GIF, BMP); tanınmıyorsa null.</summary>
    public static ReportImageData? Identify(byte[] bytes)
    {
        ReadOnlySpan<byte> b = bytes;
        if (b.Length >= 24 && b[..8].SequenceEqual(PngSignature) && b.Slice(12, 4).SequenceEqual("IHDR"u8))
            return Make("image/png", BinaryPrimitives.ReadInt32BigEndian(b[16..]), BinaryPrimitives.ReadInt32BigEndian(b[20..]));
        if (b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8 && Jpeg(bytes) is { } jpeg)
            return Make("image/jpeg", jpeg.Width, jpeg.Height);
        if (b.Length >= 10 && (b[..6].SequenceEqual("GIF87a"u8) || b[..6].SequenceEqual("GIF89a"u8)))
            return Make("image/gif", BinaryPrimitives.ReadUInt16LittleEndian(b[6..]), BinaryPrimitives.ReadUInt16LittleEndian(b[8..]));
        if (b.Length >= 26 && b[0] == 'B' && b[1] == 'M')
            return Make("image/bmp", BinaryPrimitives.ReadInt32LittleEndian(b[18..]), Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(b[22..])));
        return null;

        ReportImageData? Make(string type, int width, int height) =>
            width > 0 && height > 0 && (long)width * height <= MaxPixels ? new ReportImageData(bytes, type, width, height) : null;
    }

    private static ReadOnlySpan<byte> PngSignature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>JPEG başlığı: ölçü, renk bileşeni sayısı (1 gri, 3 RGB, 4 CMYK) ve Adobe işareti (ters CMYK).</summary>
    public static (int Width, int Height, int Components, bool Adobe)? Jpeg(byte[] bytes)
    {
        bool adobe = false;
        int pos = 2;
        while (pos + 4 <= bytes.Length)
        {
            if (bytes[pos] != 0xFF)
                return null;
            byte marker = bytes[pos + 1];
            if (marker == 0xFF)
            {
                pos++; // dolgu
                continue;
            }

            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                pos += 2;
                continue;
            }

            int length = (bytes[pos + 2] << 8) | bytes[pos + 3];
            if (length < 2 || pos + 2 + length > bytes.Length)
                return null;
            int data = pos + 4;
            if (marker == 0xEE && length >= 7 && Encoding.ASCII.GetString(bytes, data, 5) == "Adobe")
                adobe = true;
            if (marker is (>= 0xC0 and <= 0xC3) or (>= 0xC5 and <= 0xC7) or (>= 0xC9 and <= 0xCB) or (>= 0xCD and <= 0xCF))
            {
                if (length < 8)
                    return null;
                int height = (bytes[data + 1] << 8) | bytes[data + 2];
                int width = (bytes[data + 3] << 8) | bytes[data + 4];
                return (width, height, bytes[data + 5], adobe);
            }

            if (marker == 0xDA)
                return null; // ölçüden önce görüntü verisi
            pos += 2 + length;
        }

        return null;
    }

    /// <summary>
    /// PNG'yi 8 bit RGB'ye ve (saydamlık varsa) 8 bit alfaya çözer: bütün renk tipleri (gri, RGB, paletli, alfalı), bit
    /// derinlikleri (1-16), süzgeçler ve Adam7 taraması; tRNS saydamlığı. Bozuk dosyada false.
    /// </summary>
    public static bool TryDecodePng(byte[] png, out int width, out int height, out byte[] rgb, out byte[]? alpha)
    {
        width = height = 0;
        rgb = [];
        alpha = null;
        int bitDepth = 0, colorType = -1, interlace = 0;
        byte[]? palette = null, transparency = null;
        using var compressed = new MemoryStream();
        int pos = 8;
        while (pos + 8 <= png.Length)
        {
            int length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(pos));
            string type = Encoding.ASCII.GetString(png, pos + 4, 4);
            int data = pos + 8;
            if (length < 0 || data + length > png.Length)
                return false;
            switch (type)
            {
                case "IHDR" when length >= 13:
                    width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(data));
                    height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(data + 4));
                    bitDepth = png[data + 8];
                    colorType = png[data + 9];
                    interlace = png[data + 12];
                    break;
                case "PLTE":
                    palette = png[data..(data + length)];
                    break;
                case "tRNS":
                    transparency = png[data..(data + length)];
                    break;
                case "IDAT":
                    compressed.Write(png, data, length);
                    break;
            }

            if (type == "IEND")
                break;
            pos = data + length + 4; // CRC
        }

        int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        bool depthOk = colorType switch
        {
            0 => bitDepth is 1 or 2 or 4 or 8 or 16,
            3 => bitDepth is 1 or 2 or 4 or 8,
            _ => bitDepth is 8 or 16,
        };
        if (channels == 0 || !depthOk || width <= 0 || height <= 0 || (long)width * height > MaxPixels || (colorType == 3 && palette is null))
            return false;

        byte[] raw;
        try
        {
            compressed.Position = 0;
            using var zlib = new ZLibStream(compressed, CompressionMode.Decompress);
            using var output = new MemoryStream();
            zlib.CopyTo(output);
            raw = output.ToArray();
        }
        catch (InvalidDataException)
        {
            return false;
        }

        int bitsPerPixel = channels * bitDepth;
        int filterStep = Math.Max(1, bitsPerPixel / 8);
        int maximum = (1 << Math.Min(bitDepth, 8)) - 1;
        var color = new byte[width * height * 3];
        var opacity = new byte[width * height];
        Array.Fill(opacity, (byte)255);
        bool transparent = false;

        (int X, int Y, int DX, int DY)[] passes = interlace == 1
            ? [(0, 0, 8, 8), (4, 0, 8, 8), (0, 4, 4, 8), (2, 0, 4, 4), (0, 2, 2, 4), (1, 0, 2, 2), (0, 1, 1, 2)]
            : [(0, 0, 1, 1)];
        int offset = 0;
        foreach ((int x0, int y0, int dx, int dy) in passes)
        {
            int passWidth = (width - x0 + dx - 1) / dx;
            int passHeight = (height - y0 + dy - 1) / dy;
            if (passWidth <= 0 || passHeight <= 0)
                continue;
            int rowBytes = (int)(((long)passWidth * bitsPerPixel + 7) / 8);
            var previous = new byte[rowBytes];
            var current = new byte[rowBytes];
            for (int r = 0; r < passHeight; r++)
            {
                if (offset + 1 + rowBytes > raw.Length)
                    return false;
                byte filter = raw[offset];
                Array.Copy(raw, offset + 1, current, 0, rowBytes);
                offset += 1 + rowBytes;
                if (!Unfilter(filter, current, previous, filterStep))
                    return false;

                for (int c = 0; c < passWidth; c++)
                {
                    int pixel = ((y0 + (r * dy)) * width) + x0 + (c * dx);
                    int Sample(int channel) => Read(current, (c * channels) + channel, bitDepth);
                    int Eight(int value) => bitDepth == 16 ? value >> 8 : bitDepth == 8 ? value : value * 255 / maximum;
                    byte red, green, blue, alphaValue = 255;
                    switch (colorType)
                    {
                        case 0:
                        {
                            int gray = Sample(0);
                            red = green = blue = (byte)Eight(gray);
                            if (transparency is { Length: >= 2 } && gray == BinaryPrimitives.ReadUInt16BigEndian(transparency))
                                alphaValue = 0;
                            break;
                        }

                        case 2:
                        {
                            int rr = Sample(0), gg = Sample(1), bb = Sample(2);
                            (red, green, blue) = ((byte)Eight(rr), (byte)Eight(gg), (byte)Eight(bb));
                            if (transparency is { Length: >= 6 }
                                && rr == BinaryPrimitives.ReadUInt16BigEndian(transparency)
                                && gg == BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(2))
                                && bb == BinaryPrimitives.ReadUInt16BigEndian(transparency.AsSpan(4)))
                                alphaValue = 0;
                            break;
                        }

                        case 3:
                        {
                            int index = Sample(0);
                            (red, green, blue) = index * 3 + 2 < palette!.Length ? (palette[index * 3], palette[(index * 3) + 1], palette[(index * 3) + 2]) : ((byte)0, (byte)0, (byte)0);
                            if (transparency is not null && index < transparency.Length)
                                alphaValue = transparency[index];
                            break;
                        }

                        case 4:
                            red = green = blue = (byte)Eight(Sample(0));
                            alphaValue = (byte)Eight(Sample(1));
                            break;
                        default:
                            (red, green, blue) = ((byte)Eight(Sample(0)), (byte)Eight(Sample(1)), (byte)Eight(Sample(2)));
                            alphaValue = (byte)Eight(Sample(3));
                            break;
                    }

                    color[pixel * 3] = red;
                    color[(pixel * 3) + 1] = green;
                    color[(pixel * 3) + 2] = blue;
                    opacity[pixel] = alphaValue;
                    transparent |= alphaValue != 255;
                }

                (previous, current) = (current, previous);
            }
        }

        rgb = color;
        alpha = transparent ? opacity : null;
        return true;
    }

    /// <summary>Satırın süzgecini geri alır (0 yok, 1 Sub, 2 Up, 3 Average, 4 Paeth).</summary>
    private static bool Unfilter(byte filter, byte[] current, byte[] previous, int step)
    {
        if (filter > 4)
            return false;
        for (int i = 0; i < current.Length; i++)
        {
            int left = i >= step ? current[i - step] : 0;
            int up = previous[i];
            int corner = i >= step ? previous[i - step] : 0;
            int add = filter switch
            {
                1 => left,
                2 => up,
                3 => (left + up) / 2,
                4 => Paeth(left, up, corner),
                _ => 0,
            };
            current[i] = (byte)(current[i] + add);
        }

        return true;
    }

    private static int Paeth(int a, int b, int c)
    {
        int p = a + b - c;
        int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
        return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
    }

    /// <summary>Satırdaki n'inci örnek (bit derinliğinde ham değer; 16 bitte tam değer).</summary>
    private static int Read(byte[] row, int sample, int bitDepth)
    {
        switch (bitDepth)
        {
            case 8:
                return row[sample];
            case 16:
                return (row[sample * 2] << 8) | row[(sample * 2) + 1];
            default:
                int bit = sample * bitDepth;
                int shift = 8 - bitDepth - (bit & 7);
                return (row[bit >> 3] >> shift) & ((1 << bitDepth) - 1);
        }
    }
}
