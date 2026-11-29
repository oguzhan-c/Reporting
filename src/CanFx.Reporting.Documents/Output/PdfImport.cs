// Output/PdfImport.cs: başka bir PDF'in sayfalarını okuma ve form nesnesi (XObject) olarak bu PDF'e taşıma (dış paket yok).
using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>PDF nesnesi (okuyucunun modeli).</summary>
internal abstract record PdfValue;

internal sealed record PdfNumber(double Value, bool IsInteger) : PdfValue;

internal sealed record PdfName(string Value) : PdfValue;

internal sealed record PdfBytes(byte[] Value) : PdfValue;

internal sealed record PdfBoolean(bool Value) : PdfValue;

internal sealed record PdfNull : PdfValue
{
    public static readonly PdfNull Instance = new();
}

internal sealed record PdfReference(int Number, int Generation) : PdfValue;

internal sealed record PdfArray(List<PdfValue> Items) : PdfValue;

internal sealed record PdfDictionary(Dictionary<string, PdfValue> Entries) : PdfValue
{
    public PdfValue? this[string key] => Entries.GetValueOrDefault(key);
}

internal sealed record PdfStreamValue(PdfDictionary Dictionary, byte[] Data) : PdfValue;

/// <summary>
/// PDF okuyucu (içe aktarma ve görüntüye çizim için): klasik çapraz başvuru tablosu ve çapraz başvuru akışları (PDF 1.5),
/// nesne akışları, artımlı güncellemeler (<c>/Prev</c>); FlateDecode, LZWDecode (PNG / TIFF tahmin edicileriyle),
/// ASCIIHexDecode, ASCII85Decode, RunLengthDecode. Açma parolası olmayan şifreli PDF'ler (yalnızca izin kısıtlı: RC4,
/// AES-128, AES-256) çözülür; açma parolası isteyen PDF okunmaz.
/// </summary>
internal sealed class PdfDocumentReader
{
    private readonly byte[] _data;
    private readonly Dictionary<int, long> _offsets = [];
    private readonly Dictionary<int, (int Stream, int Index)> _compressed = [];
    private readonly Dictionary<int, PdfValue> _cache = [];
    private readonly Dictionary<int, List<(int Number, PdfValue Value)>> _objectStreams = [];
    private readonly PdfDecryptor? _decryptor;
    private readonly int _encryptObject = -1;

    public PdfDocumentReader(byte[] data)
    {
        _data = data;
        if (data.Length < 8 || Encoding.Latin1.GetString(data, 0, 5) != "%PDF-")
            throw new InvalidDataException(ReportText.Get("Dosya PDF değil."));
        int start = LastIndexOf("startxref");
        if (start < 0)
            throw new InvalidDataException(ReportText.Get("PDF bozuk: startxref yok."));
        var lexer = new Lexer(data, start + 9);
        long xref = (long)((PdfNumber)lexer.Next()!).Value;
        Trailer = ReadXref(xref, 0);
        if (Trailer["Encrypt"] is { } encrypt)
        {
            // Şifreleme sözlüğü ve belge kimliği şifresizdir; anahtar boş kullanıcı parolasıyla bulunur.
            if (encrypt is PdfReference reference)
                _encryptObject = reference.Number;
            byte[] id = Resolve(Trailer["ID"]) is PdfArray { Items.Count: > 0 } ids && Resolve(ids.Items[0]) is PdfBytes first ? first.Value : [];
            _decryptor = Resolve(encrypt) is PdfDictionary dictionary ? PdfDecryptor.Create(dictionary, id, v => Resolve(v)) : null;
            if (_decryptor is null)
                throw new InvalidDataException(ReportText.Get("Parola korumalı PDF içe aktarılamaz (yalnızca açma parolası olmayan şifreli PDF'ler okunur)."));
            _cache.Clear();
            _objectStreams.Clear();
        }

        Pages = [];
        if (Resolve(Resolve(Trailer["Root"]) is PdfDictionary root ? root["Pages"] : null) is PdfDictionary tree)
            CollectPages(tree, null, null, null, null, 0);
    }

    public PdfDictionary Trailer { get; }

    /// <summary>Sayfalar: sözlük ve kalıtılan kaynaklar / ölçü / döndürme (Resources, MediaBox, CropBox, Rotate).</summary>
    public List<PdfPageInfo> Pages { get; }

    public PdfValue? Resolve(PdfValue? value, int depth = 0)
    {
        while (value is PdfReference reference && depth++ < 32)
            value = Get(reference.Number);
        return value;
    }

    public PdfValue? Get(int number)
    {
        if (_cache.TryGetValue(number, out PdfValue? cached))
            return cached;
        PdfValue? value = null;
        if (_offsets.TryGetValue(number, out long offset))
        {
            var lexer = new Lexer(_data, (int)offset);
            lexer.Next(); // nesne numarası
            int generation = lexer.Next() is PdfNumber g ? (int)g.Value : 0;
            lexer.Keyword("obj");
            value = ReadObject(lexer);
            if (_decryptor is not null && number != _encryptObject && value is not null)
                value = _decryptor.Decrypt(value, number, generation);
        }
        else if (_compressed.TryGetValue(number, out (int Stream, int Index) location))
        {
            value = ObjectStream(location.Stream).FirstOrDefault(o => o.Number == number).Value;
        }

        _cache[number] = value ?? PdfNull.Instance;
        return value;
    }

    /// <summary>Akışın çözülmüş verisi.</summary>
    /// <exception cref="InvalidDataException">Görüntü filtresi (DCTDecode vb.) ya da bilinmeyen filtre.</exception>
    public byte[] Decode(PdfStreamValue stream) => Decode(stream, false, out _);

    /// <summary>
    /// Görüntü akışı: genel filtreler çözülür; son filtre görüntü sıkıştırmasıysa (DCTDecode, JPXDecode, CCITTFaxDecode,
    /// JBIG2Decode) veri o hâliyle kalır ve adı <paramref name="imageFilter"/>'da döner.
    /// </summary>
    public byte[] DecodeImage(PdfStreamValue stream, out string? imageFilter) => Decode(stream, true, out imageFilter);

    private static readonly HashSet<string> ImageFilters = new(StringComparer.Ordinal) { "DCTDecode", "DCT", "JPXDecode", "CCITTFaxDecode", "CCF", "JBIG2Decode" };

    private byte[] Decode(PdfStreamValue stream, bool keepImage, out string? imageFilter)
    {
        imageFilter = null;
        PdfValue? filter = Resolve(stream.Dictionary["Filter"]);
        PdfValue? parameters = Resolve(stream.Dictionary["DecodeParms"]);
        List<PdfValue> filters = filter switch
        {
            null => [],
            PdfArray array => array.Items,
            _ => [filter],
        };
        byte[] data = stream.Data;
        for (int i = 0; i < filters.Count; i++)
        {
            string name = (Resolve(filters[i]) as PdfName)?.Value ?? string.Empty;
            PdfDictionary? decode = (parameters is PdfArray list ? (i < list.Items.Count ? Resolve(list.Items[i]) : null) : parameters) as PdfDictionary;
            if (keepImage && ImageFilters.Contains(name))
            {
                imageFilter = name switch { "DCT" => "DCTDecode", "CCF" => "CCITTFaxDecode", _ => name };
                return data;
            }

            data = name switch
            {
                "FlateDecode" or "Fl" => Predict(Inflate(data), decode),
                "LZWDecode" or "LZW" => Predict(PdfFilters.Lzw(data, Resolve(decode?["EarlyChange"]) is PdfNumber early ? (int)early.Value : 1), decode),
                "ASCIIHexDecode" or "AHx" => PdfFilters.AsciiHex(data),
                "ASCII85Decode" or "A85" => PdfFilters.Ascii85(data),
                "RunLengthDecode" or "RL" => PdfFilters.RunLength(data),
                "Crypt" => data, // kimlik şifre süzgeci (nesne şifresi zaten çözüldü)
                _ => throw new InvalidDataException(ReportText.Format("Desteklenmeyen PDF filtresi: {0}", name)),
            };
        }

        return data;
    }

    // ------------------------------------------------------------------ çapraz başvuru

    private PdfDictionary ReadXref(long offset, int depth)
    {
        if (depth > 32)
            throw new InvalidDataException(ReportText.Get("PDF bozuk: çapraz başvuru zinciri çok uzun."));
        var lexer = new Lexer(_data, (int)offset);
        PdfDictionary trailer;
        if (lexer.PeekKeyword("xref"))
        {
            lexer.Keyword("xref");
            while (!lexer.PeekKeyword("trailer"))
            {
                int first = (int)((PdfNumber)lexer.Next()!).Value, count = (int)((PdfNumber)lexer.Next()!).Value;
                for (int k = 0; k < count; k++)
                {
                    long position = (long)((PdfNumber)lexer.Next()!).Value;
                    lexer.Next(); // kuşak
                    string kind = lexer.Word();
                    if (kind == "n" && position > 0)
                        _offsets.TryAdd(first + k, position);
                }
            }

            lexer.Keyword("trailer");
            trailer = (PdfDictionary)ReadValue(lexer)!;
        }
        else
        {
            lexer.Next();
            lexer.Next();
            lexer.Keyword("obj");
            if (ReadObject(lexer) is not PdfStreamValue stream)
                throw new InvalidDataException(ReportText.Get("PDF bozuk: çapraz başvuru bulunamadı."));
            trailer = stream.Dictionary;
            ReadXrefStream(stream);
        }

        if (Resolve(trailer["Prev"]) is PdfNumber previous)
        {
            PdfDictionary older = ReadXref((long)previous.Value, depth + 1);
            foreach ((string key, PdfValue value) in older.Entries)
                trailer.Entries.TryAdd(key, value);
        }

        return trailer;
    }

    private void ReadXrefStream(PdfStreamValue stream)
    {
        int[] widths = [.. ((PdfArray)stream.Dictionary["W"]!).Items.Select(i => (int)((PdfNumber)i).Value)];
        int size = (int)((PdfNumber)stream.Dictionary["Size"]!).Value;
        List<int> index = stream.Dictionary["Index"] is PdfArray ranges ? [.. ranges.Items.Select(i => (int)((PdfNumber)i).Value)] : [0, size];
        byte[] data = Decode(stream);
        int row = widths.Sum(), at = 0;
        for (int r = 0; r + 1 < index.Count; r += 2)
        {
            for (int k = 0; k < index[r + 1] && at + row <= data.Length; k++, at += row)
            {
                long Field(int f)
                {
                    long value = 0;
                    int start = at + widths.Take(f).Sum();
                    for (int b = 0; b < widths[f]; b++)
                        value = (value << 8) | data[start + b];
                    return value;
                }

                long type = widths[0] == 0 ? 1 : Field(0);
                int number = index[r] + k;
                if (type == 1)
                    _offsets.TryAdd(number, Field(1));
                else if (type == 2)
                    _compressed.TryAdd(number, ((int)Field(1), (int)Field(2)));
            }
        }
    }

    private List<(int Number, PdfValue Value)> ObjectStream(int number)
    {
        if (_objectStreams.TryGetValue(number, out List<(int, PdfValue)>? found))
            return found;
        var list = new List<(int Number, PdfValue Value)>();
        _objectStreams[number] = list;
        if (Get(number) is PdfStreamValue stream)
        {
            byte[] data = Decode(stream);
            int count = (int)((PdfNumber)Resolve(stream.Dictionary["N"])!).Value, first = (int)((PdfNumber)Resolve(stream.Dictionary["First"])!).Value;
            var header = new Lexer(data, 0);
            var pairs = new List<(int Number, int Offset)>();
            for (int k = 0; k < count; k++)
                pairs.Add(((int)((PdfNumber)header.Next()!).Value, (int)((PdfNumber)header.Next()!).Value));
            foreach ((int objectNumber, int offset) in pairs)
                list.Add((objectNumber, ReadValue(new Lexer(data, first + offset)) ?? PdfNull.Instance));
        }

        return list;
    }

    // ------------------------------------------------------------------ sayfalar

    private void CollectPages(PdfDictionary node, PdfValue? resources, PdfValue? mediaBox, PdfValue? cropBox, PdfValue? rotate, int depth)
    {
        if (depth > 64)
            return;
        resources = node["Resources"] ?? resources;
        mediaBox = node["MediaBox"] ?? mediaBox;
        cropBox = node["CropBox"] ?? cropBox;
        rotate = node["Rotate"] ?? rotate;
        if ((Resolve(node["Type"]) as PdfName)?.Value == "Page" || node["Kids"] is null)
        {
            // Döndürme 90'ın katına yuvarlanır (saat yönünde, 0-270).
            int degrees = Resolve(rotate) is PdfNumber r ? (int)(Math.Round(r.Value / 90) * 90) : 0;
            degrees = ((degrees % 360) + 360) % 360;
            Pages.Add(new PdfPageInfo(node, Resolve(resources) as PdfDictionary, Box(Resolve(cropBox)) ?? Box(Resolve(mediaBox)) ?? [0, 0, 612, 792], degrees));
            return;
        }

        if (Resolve(node["Kids"]) is PdfArray kids)
        {
            foreach (PdfValue kid in kids.Items)
            {
                if (Resolve(kid) is PdfDictionary child)
                    CollectPages(child, resources, mediaBox, cropBox, rotate, depth + 1);
            }
        }
    }

    /// <summary>Dikdörtgen (sol, alt, sağ, üst; köşeler sıralanır).</summary>
    private double[]? Box(PdfValue? value)
    {
        if (value is not PdfArray { Items.Count: 4 } array || !array.Items.Select(i => Resolve(i)).All(i => i is PdfNumber))
            return null;
        double[] v = [.. array.Items.Select(i => ((PdfNumber)Resolve(i)!).Value)];
        return [Math.Min(v[0], v[2]), Math.Min(v[1], v[3]), Math.Max(v[0], v[2]), Math.Max(v[1], v[3])];
    }

    /// <summary>Sayfanın içeriği: içerik akışları çözülüp birleştirilir.</summary>
    public byte[] Content(PdfPageInfo page)
    {
        var output = new MemoryStream();
        IEnumerable<PdfValue> parts = Resolve(page.Dictionary["Contents"]) switch
        {
            PdfArray array => array.Items,
            PdfValue single => [single],
            null => [],
        };
        foreach (PdfValue part in parts)
        {
            if (Resolve(part) is PdfStreamValue stream)
            {
                output.Write(Decode(stream));
                output.WriteByte((byte)'\n');
            }
        }

        return output.ToArray();
    }

    // ------------------------------------------------------------------ ayrıştırma

    private PdfValue? ReadObject(Lexer lexer)
    {
        PdfValue? value = ReadValue(lexer);
        if (value is PdfDictionary dictionary && lexer.PeekKeyword("stream"))
        {
            int start = lexer.StreamStart();
            int length = Resolve(dictionary["Length"]) is PdfNumber number ? (int)number.Value : -1;
            if (length < 0 || start + length > _data.Length)
            {
                int end = IndexOf("endstream", start);
                length = Math.Max(0, (end < 0 ? _data.Length : end) - start);
                while (length > 0 && _data[start + length - 1] is (byte)'\r' or (byte)'\n')
                    length--;
            }

            return new PdfStreamValue(dictionary, _data.AsSpan(start, length).ToArray());
        }

        return value;
    }

    internal static PdfValue? ReadValue(Lexer lexer)
    {
        PdfValue? token = lexer.Next();
        switch (token)
        {
            case Lexer.Open { Kind: "[" }:
                var items = new List<PdfValue>();
                while (true)
                {
                    if (lexer.Peek() is Lexer.Close { Kind: "]" })
                    {
                        lexer.Next();
                        return new PdfArray(items);
                    }

                    items.Add(ReadValue(lexer) ?? throw new InvalidDataException(ReportText.Get("PDF bozuk: dizi kapanmadı.")));
                }

            case Lexer.Open { Kind: "<<" }:
                var entries = new Dictionary<string, PdfValue>(StringComparer.Ordinal);
                while (true)
                {
                    PdfValue? key = lexer.Next();
                    if (key is Lexer.Close { Kind: ">>" })
                        return new PdfDictionary(entries);
                    if (key is not PdfName name)
                        throw new InvalidDataException(ReportText.Get("PDF bozuk: sözlük anahtarı ad değil."));
                    entries[name.Value] = ReadValue(lexer) ?? PdfNull.Instance;
                }

            case PdfNumber number when number.IsInteger && lexer.PeekReference():
                int generation = (int)((PdfNumber)lexer.Next()!).Value;
                lexer.Word(); // R
                return new PdfReference((int)number.Value, generation);

            default:
                return token;
        }
    }

    private int LastIndexOf(string text)
    {
        byte[] pattern = Encoding.Latin1.GetBytes(text);
        return _data.AsSpan().LastIndexOf(pattern);
    }

    private int IndexOf(string text, int from)
    {
        byte[] pattern = Encoding.Latin1.GetBytes(text);
        int found = _data.AsSpan(from).IndexOf(pattern);
        return found < 0 ? -1 : from + found;
    }

    private static byte[] Inflate(byte[] data)
    {
        using var input = new MemoryStream(data);
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    /// <summary>PNG tahmin edicileri (Predictor 10-15): satır başına filtre baytı.</summary>
    private byte[] Predict(byte[] data, PdfDictionary? parameters)
    {
        int predictor = Resolve(parameters?["Predictor"]) is PdfNumber p ? (int)p.Value : 1;
        if (predictor < 10)
            return data;
        int columns = Resolve(parameters?["Columns"]) is PdfNumber c ? (int)c.Value : 1;
        int colors = Resolve(parameters?["Colors"]) is PdfNumber k ? (int)k.Value : 1;
        int bits = Resolve(parameters?["BitsPerComponent"]) is PdfNumber b ? (int)b.Value : 8;
        int bpp = Math.Max(1, colors * bits / 8), stride = ((columns * colors * bits) + 7) / 8;
        var output = new MemoryStream();
        byte[] previous = new byte[stride], current = new byte[stride];
        for (int at = 0; at + stride + 1 <= data.Length; at += stride + 1)
        {
            int filter = data[at];
            for (int i = 0; i < stride; i++)
            {
                int raw = data[at + 1 + i], left = i >= bpp ? current[i - bpp] : 0, up = previous[i], corner = i >= bpp ? previous[i - bpp] : 0;
                current[i] = (byte)(filter switch
                {
                    1 => raw + left,
                    2 => raw + up,
                    3 => raw + ((left + up) / 2),
                    4 => raw + Paeth(left, up, corner),
                    _ => raw,
                });
            }

            output.Write(current);
            (previous, current) = (current, previous);
        }

        return output.ToArray();

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }

    /// <summary>PDF sözcük çözümleyici (içerik akışları da).</summary>
    internal sealed class Lexer(byte[] data, int position)
    {
        private int _position = position;
        private PdfValue? _peeked;
        private bool _hasPeeked;

        /// <summary>Çözümlenen veri.</summary>
        public byte[] Data => data;

        /// <summary>Konum (bakılan sözcük atılır).</summary>
        public int Position
        {
            get => _hasPeeked ? throw new InvalidOperationException() : _position;
            set
            {
                _position = value;
                _hasPeeked = false;
            }
        }

        public sealed record Open(string Kind) : PdfValue;

        public sealed record Close(string Kind) : PdfValue;

        /// <summary>Anahtar sözcük (içerik akışında işleç).</summary>
        public sealed record Operator(string Value) : PdfValue;

        public PdfValue? Peek()
        {
            if (!_hasPeeked)
            {
                _peeked = Read();
                _hasPeeked = true;
            }

            return _peeked;
        }

        public PdfValue? Next()
        {
            if (_hasPeeked)
            {
                _hasPeeked = false;
                return _peeked;
            }

            return Read();
        }

        public bool PeekKeyword(string keyword) => Peek() is Operator k && k.Value == keyword;

        public void Keyword(string keyword)
        {
            if (Next() is not Operator k || k.Value != keyword)
                throw new InvalidDataException(ReportText.Format("PDF bozuk: '{0}' bekleniyordu.", keyword));
        }

        public string Word() => Next() is Operator k ? k.Value : string.Empty;

        /// <summary>Sıradaki iki sözcük "kuşak R" mi (dolaylı başvuru)?</summary>
        public bool PeekReference()
        {
            int saved = _position;
            if (_hasPeeked)
                return false;
            PdfValue? generation = Read(), r = Read();
            _position = saved;
            return generation is PdfNumber { IsInteger: true } && r is Operator { Value: "R" };
        }

        /// <summary>"stream" sözcüğünden sonra veri başlangıcı (CRLF ya da LF atlanır).</summary>
        public int StreamStart()
        {
            Keyword("stream");
            if (_position < data.Length && data[_position] == '\r')
                _position++;
            if (_position < data.Length && data[_position] == '\n')
                _position++;
            return _position;
        }

        private static bool IsWhite(byte b) => b is 0 or 9 or 10 or 12 or 13 or 32;

        private static bool IsDelimiter(byte b) => b is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';

        private PdfValue? Read()
        {
            while (_position < data.Length)
            {
                if (IsWhite(data[_position]))
                {
                    _position++;
                }
                else if (data[_position] == '%')
                {
                    while (_position < data.Length && data[_position] is not (byte)'\r' and not (byte)'\n')
                        _position++;
                }
                else
                {
                    break;
                }
            }

            if (_position >= data.Length)
                return null;
            byte c = data[_position];
            switch (c)
            {
                case (byte)'[':
                    _position++;
                    return new Open("[");
                case (byte)']':
                    _position++;
                    return new Close("]");
                case (byte)'<' when _position + 1 < data.Length && data[_position + 1] == '<':
                    _position += 2;
                    return new Open("<<");
                case (byte)'>' when _position + 1 < data.Length && data[_position + 1] == '>':
                    _position += 2;
                    return new Close(">>");
                case (byte)'<':
                    return HexString();
                case (byte)'(':
                    return LiteralString();
                case (byte)'/':
                    return Name();
            }

            int start = _position;
            while (_position < data.Length && !IsWhite(data[_position]) && !IsDelimiter(data[_position]))
                _position++;
            if (_position == start)
            {
                _position++; // tanınmayan ayraç
                return Read();
            }

            string word = Encoding.Latin1.GetString(data, start, _position - start);
            if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
                return new PdfNumber(number, !word.Contains('.', StringComparison.Ordinal));
            return word switch
            {
                "true" => new PdfBoolean(true),
                "false" => new PdfBoolean(false),
                "null" => PdfNull.Instance,
                _ => new Operator(word),
            };
        }

        private PdfName Name()
        {
            _position++;
            var builder = new StringBuilder();
            while (_position < data.Length && !IsWhite(data[_position]) && !IsDelimiter(data[_position]))
            {
                if (data[_position] == '#' && _position + 2 < data.Length
                    && byte.TryParse(Encoding.Latin1.GetString(data, _position + 1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte escaped))
                {
                    builder.Append((char)escaped);
                    _position += 3;
                }
                else
                {
                    builder.Append((char)data[_position++]);
                }
            }

            return new PdfName(builder.ToString());
        }

        private PdfBytes HexString()
        {
            _position++;
            var hex = new StringBuilder();
            while (_position < data.Length && data[_position] != '>')
            {
                if (Uri.IsHexDigit((char)data[_position]))
                    hex.Append((char)data[_position]);
                _position++;
            }

            _position++;
            if (hex.Length % 2 == 1)
                hex.Append('0');
            return new PdfBytes(Convert.FromHexString(hex.ToString()));
        }

        private PdfBytes LiteralString()
        {
            _position++;
            var bytes = new List<byte>();
            int depth = 1;
            while (_position < data.Length)
            {
                byte b = data[_position++];
                if (b == '\\' && _position < data.Length)
                {
                    byte e = data[_position++];
                    switch (e)
                    {
                        case (byte)'n': bytes.Add(10); break;
                        case (byte)'r': bytes.Add(13); break;
                        case (byte)'t': bytes.Add(9); break;
                        case (byte)'b': bytes.Add(8); break;
                        case (byte)'f': bytes.Add(12); break;
                        case (byte)'\r':
                            if (_position < data.Length && data[_position] == '\n')
                                _position++;
                            break;
                        case (byte)'\n': break;
                        case >= (byte)'0' and <= (byte)'7':
                            int value = e - '0';
                            for (int k = 0; k < 2 && _position < data.Length && data[_position] is >= (byte)'0' and <= (byte)'7'; k++)
                                value = (value * 8) + (data[_position++] - '0');
                            bytes.Add((byte)value);
                            break;
                        default: bytes.Add(e); break;
                    }
                }
                else if (b == '(')
                {
                    depth++;
                    bytes.Add(b);
                }
                else if (b == ')')
                {
                    if (--depth == 0)
                        break;
                    bytes.Add(b);
                }
                else
                {
                    bytes.Add(b);
                }
            }

            return new PdfBytes([.. bytes]);
        }
    }
}

/// <summary>İçe aktarılacak sayfa: sözlüğü, kalıtılan kaynakları, görünür kutusu (pt) ve döndürmesi (saat yönünde derece).</summary>
internal sealed record PdfPageInfo(PdfDictionary Dictionary, PdfDictionary? Resources, double[] Box, int Rotate = 0)
{
    /// <summary>Görünen genişlik (döndürme uygulanmış).</summary>
    public double Width => Rotate is 90 or 270 ? Box[3] - Box[1] : Box[2] - Box[0];

    /// <summary>Görünen yükseklik (döndürme uygulanmış).</summary>
    public double Height => Rotate is 90 or 270 ? Box[2] - Box[0] : Box[3] - Box[1];

    /// <summary>Sayfa uzayından görünen sayfaya (sol alt köşe 0, 0; döndürülmüş) dönüşüm: <c>[a b c d e f]</c>.</summary>
    public double[] Matrix => Rotate switch
    {
        90 => [0, -1, 1, 0, -Box[1], Box[2]],
        180 => [-1, 0, 0, -1, Box[2], Box[3]],
        270 => [0, 1, -1, 0, Box[3], -Box[0]],
        _ => [1, 0, 0, 1, -Box[0], -Box[1]],
    };
}

/// <summary>
/// İçe aktarma: sayfa bir form nesnesi (XObject) olur, kaynakları (yazı tipleri, görüntüler, iç içe formlar) dolaylı
/// başvurularıyla birlikte yeni numaralarla kopyalanır. Aynı kaynak PDF'in nesneleri bir kez kopyalanır.
/// </summary>
internal sealed class PdfImporter
{
    private readonly Dictionary<string, (PdfDocumentReader Reader, Dictionary<int, int> Copied)> _sources = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Source, int Page), string> _forms = [];
    private readonly List<(string Resource, string Source, int Page)> _requested = [];

    /// <summary>Kopyalanan nesneler (numara, gövde, akış verisi); <see cref="Build"/> sonrası.</summary>
    public List<(int Number, string Body, byte[]? Stream)> Objects { get; } = [];

    /// <summary>Form nesneleri: kaynak adı → numara; <see cref="Build"/> sonrası.</summary>
    public List<(string Resource, int Number)> Forms { get; } = [];

    public bool IsEmpty => _requested.Count == 0;

    private int _next;

    /// <summary>
    /// Sayfanın form nesnesinin kaynak adı ve görünen kutusu (0, 0, genişlik, yükseklik; döndürme form matrisinde; kopyalama
    /// <see cref="Build"/>'de); sayfa yoksa <see langword="null"/>.
    /// </summary>
    /// <exception cref="InvalidDataException">PDF okunamadı.</exception>
    public (string Resource, double[] Box)? Register(byte[] pdf, int pageIndex)
    {
        string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pdf));
        if (!_sources.TryGetValue(key, out (PdfDocumentReader Reader, Dictionary<int, int> Copied) source))
        {
            source = (new PdfDocumentReader(pdf), []);
            _sources[key] = source;
        }

        if (pageIndex < 0 || pageIndex >= source.Reader.Pages.Count)
            return null;
        if (!_forms.TryGetValue((key, pageIndex), out string? resource))
        {
            resource = string.Create(CultureInfo.InvariantCulture, $"Pdf{_requested.Count + 1}");
            _requested.Add((resource, key, pageIndex));
            _forms[(key, pageIndex)] = resource;
        }

        PdfPageInfo page = source.Reader.Pages[pageIndex];
        return (resource, [0, 0, page.Width, page.Height]);
    }

    /// <summary>İstenen sayfaları <paramref name="first"/>'ten başlayan numaralarla kopyalar; sonraki boş numarayı döner.</summary>
    public int Build(int first)
    {
        _next = first;
        foreach ((string resource, string key, int pageIndex) in _requested)
        {
            (PdfDocumentReader reader, Dictionary<int, int> copied) = _sources[key];
            PdfPageInfo page = reader.Pages[pageIndex];
            int number = _next++;
            string resources = page.Resources is null ? "<< >>" : Write(page.Resources, reader, copied);
            double[] box = page.Box, m = page.Matrix;
            Objects.Add((number, string.Create(CultureInfo.InvariantCulture,
                $"/Type /XObject /Subtype /Form /BBox [{N(box[0])} {N(box[1])} {N(box[2])} {N(box[3])}] /Matrix [{N(m[0])} {N(m[1])} {N(m[2])} {N(m[3])} {N(m[4])} {N(m[5])}] /Resources {resources} /Filter /FlateDecode"), Compress(reader.Content(page))));
            Forms.Add((resource, number));
        }

        return _next;
    }

    /// <summary>Değeri PDF sözdizimiyle yazar; dolaylı başvurular kopyalanıp yeni numaraya çevrilir.</summary>
    private string Write(PdfValue value, PdfDocumentReader reader, Dictionary<int, int> copied, int depth = 0)
    {
        if (depth > 64)
            return "null";
        switch (value)
        {
            case PdfNumber number:
                return number.IsInteger ? ((long)number.Value).ToString(CultureInfo.InvariantCulture) : number.Value.ToString("0.######", CultureInfo.InvariantCulture);
            case PdfName name:
                return "/" + string.Concat(name.Value.Select(c => c is > ' ' and < '\u007f' and not '#' and not '/' and not '(' and not ')' and not '<' and not '>' and not '[' and not ']' and not '{' and not '}' and not '%'
                    ? c.ToString()
                    : string.Create(CultureInfo.InvariantCulture, $"#{(int)c:X2}")));
            case PdfBytes bytes:
                return "<" + Convert.ToHexString(bytes.Value) + ">";
            case PdfBoolean boolean:
                return boolean.Value ? "true" : "false";
            case PdfArray array:
                return "[" + string.Join(' ', array.Items.Select(i => Write(i, reader, copied, depth + 1))) + "]";
            case PdfDictionary dictionary:
                return "<< " + string.Join(' ', dictionary.Entries.Where(e => e.Key is not "Parent" and not "P").Select(e => $"{Write(new PdfName(e.Key), reader, copied)} {Write(e.Value, reader, copied, depth + 1)}")) + " >>";
            case PdfReference reference:
                return Copy(reference.Number, reader, copied, depth) + " 0 R";
            default:
                return "null";
        }
    }

    private int Copy(int number, PdfDocumentReader reader, Dictionary<int, int> copied, int depth)
    {
        if (copied.TryGetValue(number, out int existing))
            return existing;
        int target = _next++;
        copied[number] = target;
        PdfValue? value = reader.Get(number);
        if (value is PdfStreamValue stream)
        {
            // Akış verisi olduğu gibi (filtreleriyle); uzunluk yeniden yazılır.
            var entries = new Dictionary<string, PdfValue>(stream.Dictionary.Entries, StringComparer.Ordinal);
            entries.Remove("Length");
            string body = Write(new PdfDictionary(entries), reader, copied, depth + 1);
            Objects.Add((target, body[2..^2].Trim(), stream.Data));
        }
        else
        {
            Objects.Add((target, Write(value ?? PdfNull.Instance, reader, copied, depth + 1), null));
        }

        return target;
    }

    private static string N(double value) => (value + 0.0).ToString("0.###", CultureInfo.InvariantCulture); // -0 → 0

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }
}

/// <summary>PDF akış süzgeçleri (FlateDecode dışındakiler).</summary>
internal static class PdfFilters
{
    /// <summary>LZW (değişken kod uzunluğu 9-12 bit, 256 temizle, 257 son).</summary>
    public static byte[] Lzw(byte[] data, int earlyChange)
    {
        var output = new MemoryStream();
        var table = new List<byte[]>(4096);

        void Reset()
        {
            table.Clear();
            for (int i = 0; i < 256; i++)
                table.Add([(byte)i]);
            table.Add([]); // 256 temizle
            table.Add([]); // 257 son
        }

        Reset();
        int codeLength = 9, bits = 0, buffer = 0, at = 0;
        byte[]? previous = null;
        while (true)
        {
            while (bits < codeLength && at < data.Length)
            {
                buffer = (buffer << 8) | data[at++];
                bits += 8;
            }

            if (bits < codeLength)
                break;
            int code = (buffer >> (bits - codeLength)) & ((1 << codeLength) - 1);
            bits -= codeLength;
            if (code == 257)
                break;
            if (code == 256)
            {
                Reset();
                codeLength = 9;
                previous = null;
                continue;
            }

            byte[] entry;
            if (code < table.Count)
                entry = table[code];
            else if (code == table.Count && previous is not null)
                entry = [.. previous, previous[0]];
            else
                break; // bozuk veri

            output.Write(entry);
            if (previous is not null && table.Count < 4096)
                table.Add([.. previous, entry[0]]);
            previous = entry;
            if (table.Count + earlyChange >= 1 << codeLength && codeLength < 12)
                codeLength++;
        }

        return output.ToArray();
    }

    /// <summary>Onaltılık (boşluklar atlanır, <c>&gt;</c> sonu, tek hane 0 ile tamamlanır).</summary>
    public static byte[] AsciiHex(byte[] data)
    {
        var output = new List<byte>(data.Length / 2);
        int high = -1;
        foreach (byte b in data)
        {
            if (b == '>')
                break;
            int digit = b switch
            {
                >= (byte)'0' and <= (byte)'9' => b - '0',
                >= (byte)'a' and <= (byte)'f' => b - 'a' + 10,
                >= (byte)'A' and <= (byte)'F' => b - 'A' + 10,
                _ => -1,
            };
            if (digit < 0)
                continue;
            if (high < 0)
            {
                high = digit;
            }
            else
            {
                output.Add((byte)((high << 4) | digit));
                high = -1;
            }
        }

        if (high >= 0)
            output.Add((byte)(high << 4));
        return [.. output];
    }

    /// <summary>ASCII85 (<c>z</c> dört sıfır, <c>~&gt;</c> sonu, eksik son grup <c>u</c> ile tamamlanır).</summary>
    public static byte[] Ascii85(byte[] data)
    {
        var output = new List<byte>(data.Length);
        int start = data.Length > 1 && data[0] == '<' && data[1] == '~' ? 2 : 0;
        Span<int> group = stackalloc int[5];
        int count = 0;
        for (int i = start; i < data.Length; i++)
        {
            byte b = data[i];
            if (b == '~')
                break;
            if (b == 'z' && count == 0)
            {
                output.AddRange([0, 0, 0, 0]);
                continue;
            }

            if (b is < (byte)'!' or > (byte)'u')
                continue;
            group[count++] = b - '!';
            if (count == 5)
            {
                Emit(group, 4);
                count = 0;
            }
        }

        if (count > 1)
        {
            for (int k = count; k < 5; k++)
                group[k] = 84;
            Emit(group, count - 1);
        }

        return [.. output];

        void Emit(Span<int> digits, int bytes)
        {
            uint value = 0;
            foreach (int d in digits)
                value = unchecked((value * 85) + (uint)d);
            for (int k = 0; k < bytes; k++)
                output.Add((byte)(value >> (24 - (k * 8))));
        }
    }

    /// <summary>Uzunluk kodlaması: 0-127 sonraki n+1 bayt, 129-255 sonraki bayt 257-n kez, 128 son.</summary>
    public static byte[] RunLength(byte[] data)
    {
        var output = new MemoryStream();
        int at = 0;
        while (at < data.Length)
        {
            int length = data[at++];
            if (length == 128)
                break;
            if (length < 128)
            {
                int count = Math.Min(length + 1, data.Length - at);
                output.Write(data, at, count);
                at += count;
            }
            else if (at < data.Length)
            {
                byte value = data[at++];
                for (int k = 0; k < 257 - length; k++)
                    output.WriteByte(value);
            }
        }

        return output.ToArray();
    }
}

/// <summary>
/// Standart güvenlik işleyicisiyle şifrelenmiş PDF'in çözücüsü (ISO 32000-2, 7.6.4): boş kullanıcı parolasıyla (ya da boş
/// sahip parolasıyla) belge anahtarı bulunur. RC4 (V1, V2), AES-128 (V4 AESV2), AES-256 (V5 AESV3, R5 / R6).
/// </summary>
internal sealed class PdfDecryptor
{
    private static readonly byte[] Padding = Convert.FromHexString("28BF4E5E4E758A4164004E56FFFA01082E2E00B6D0683E802F0CA9FE6453697A");

    private readonly byte[] _key;
    private readonly string _streams, _strings; // RC4, AESV2, AESV3, None
    private readonly bool _metadata;

    private PdfDecryptor(byte[] key, string streams, string strings, bool metadata)
    {
        _key = key;
        _streams = streams;
        _strings = strings;
        _metadata = metadata;
    }

    /// <summary>Çözücü; parola gerekiyorsa ya da işleyici tanınmıyorsa <see langword="null"/>.</summary>
    public static PdfDecryptor? Create(PdfDictionary encrypt, byte[] id, Func<PdfValue?, PdfValue?> resolve)
    {
        if ((resolve(encrypt["Filter"]) as PdfName)?.Value != "Standard")
            return null;
        int Int(string key, int fallback) => resolve(encrypt[key]) is PdfNumber n ? (int)n.Value : fallback;
        byte[] Bytes(string key) => resolve(encrypt[key]) is PdfBytes b ? b.Value : [];
        int v = Int("V", 0), r = Int("R", 2), length = Int("Length", 40);
        bool metadata = resolve(encrypt["EncryptMetadata"]) is not PdfBoolean { Value: false };
        string Method(string filterKey)
        {
            if (v < 4)
                return "RC4";
            string name = (resolve(encrypt[filterKey]) as PdfName)?.Value ?? "Identity";
            if (name == "Identity")
                return "None";
            PdfDictionary? filters = resolve(encrypt["CF"]) as PdfDictionary;
            string? cfm = (resolve((resolve(filters?[name]) as PdfDictionary)?["CFM"]) as PdfName)?.Value;
            return cfm switch { "V2" => "RC4", "AESV2" => "AESV2", "AESV3" => "AESV3", "None" => "None", _ => v >= 5 ? "AESV3" : "AESV2" };
        }

        byte[] o = Bytes("O"), u = Bytes("U");
        byte[]? key = r >= 5
            ? ModernKey(r, o, u, Bytes("OE"), Bytes("UE"))
            : LegacyKey(r, r == 2 ? 5 : Math.Clamp(length / 8, 5, 16), o, u, Int("P", 0), id, metadata);
        return key is null ? null : new PdfDecryptor(key, Method("StmF"), Method("StrF"), metadata);
    }

    /// <summary>Değerdeki dizeler ve akış verisi çözülür (çapraz başvuru akışı ve şifresiz bırakılan üst veri hariç).</summary>
    public PdfValue Decrypt(PdfValue value, int number, int generation, int depth = 0)
    {
        if (depth > 64)
            return value;
        switch (value)
        {
            case PdfBytes bytes:
                return new PdfBytes(Apply(_strings, bytes.Value, number, generation));
            case PdfArray array:
                return new PdfArray([.. array.Items.Select(i => Decrypt(i, number, generation, depth + 1))]);
            case PdfDictionary dictionary:
                return new PdfDictionary(dictionary.Entries.ToDictionary(e => e.Key, e => Decrypt(e.Value, number, generation, depth + 1), StringComparer.Ordinal));
            case PdfStreamValue stream:
            {
                var decrypted = (PdfDictionary)Decrypt(stream.Dictionary, number, generation, depth + 1);
                string? type = (decrypted["Type"] as PdfName)?.Value;
                if (type == "XRef" || (type == "Metadata" && !_metadata))
                    return stream with { Dictionary = decrypted };
                return new PdfStreamValue(decrypted, Apply(_streams, stream.Data, number, generation));
            }

            default:
                return value;
        }
    }

    private byte[] Apply(string method, byte[] data, int number, int generation)
    {
        switch (method)
        {
            case "RC4":
                return Rc4(ObjectKey(number, generation, false), data);
            case "AESV2":
                return Aes(ObjectKey(number, generation, true), data);
            case "AESV3":
                return Aes(_key, data);
            default:
                return data;
        }
    }

    private byte[] ObjectKey(int number, int generation, bool aes)
    {
        byte[] input = [.. _key, (byte)number, (byte)(number >> 8), (byte)(number >> 16), (byte)generation, (byte)(generation >> 8), .. aes ? "sAlT"u8.ToArray() : []];
        return System.Security.Cryptography.MD5.HashData(input)[..Math.Min(_key.Length + 5, 16)];
    }

    private static byte[] Aes(byte[] key, byte[] data)
    {
        if (data.Length < 32 || data.Length % 16 != 0)
            return data.Length < 16 ? [] : data[16..];
        using var aes = System.Security.Cryptography.Aes.Create();
        aes.Key = key;
        try
        {
            return aes.DecryptCbc(data.AsSpan(16), data.AsSpan(0, 16), System.Security.Cryptography.PaddingMode.PKCS7);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return aes.DecryptCbc(data.AsSpan(16), data.AsSpan(0, 16), System.Security.Cryptography.PaddingMode.None);
        }
    }

    // ------------------------------------------------------------------ R2-R4 (algoritma 2, 4, 5, 7)

    private static byte[]? LegacyKey(int r, int n, byte[] o, byte[] u, int p, byte[] id, bool metadata)
    {
        // Önce boş kullanıcı parolası; olmazsa boş sahip parolasıyla O'dan kullanıcı parolası.
        if (LegacyUserKey(r, n, [], o, u, p, id, metadata) is { } key)
            return key;
        byte[] hash = System.Security.Cryptography.MD5.HashData(Padding);
        if (r >= 3)
        {
            for (int i = 0; i < 50; i++)
                hash = System.Security.Cryptography.MD5.HashData(hash.AsSpan(0, n));
        }

        byte[] ownerKey = hash[..n];
        byte[] user = o.Length >= 32 ? o[..32] : o;
        if (r == 2)
        {
            user = Rc4(ownerKey, user);
        }
        else
        {
            for (int i = 19; i >= 0; i--)
                user = Rc4(Xor(ownerKey, i), user);
        }

        return LegacyUserKey(r, n, user, o, u, p, id, metadata);
    }

    private static byte[]? LegacyUserKey(int r, int n, byte[] password, byte[] o, byte[] u, int p, byte[] id, bool metadata)
    {
        byte[] padded = [.. password.Take(32), .. Padding.Take(32 - Math.Min(32, password.Length))];
        byte[] permissions = [(byte)p, (byte)(p >> 8), (byte)(p >> 16), (byte)(p >> 24)];
        byte[] hash = System.Security.Cryptography.MD5.HashData([.. padded, .. o.Take(32), .. permissions, .. id, .. r >= 4 && !metadata ? new byte[] { 255, 255, 255, 255 } : []]);
        if (r >= 3)
        {
            for (int i = 0; i < 50; i++)
                hash = System.Security.Cryptography.MD5.HashData(hash.AsSpan(0, n));
        }

        byte[] key = hash[..n];
        if (r == 2)
            return u.Length >= 32 && Rc4(key, Padding).AsSpan().SequenceEqual(u.AsSpan(0, 32)) ? key : null;
        byte[] check = Rc4(key, System.Security.Cryptography.MD5.HashData([.. Padding, .. id]));
        for (int i = 1; i <= 19; i++)
            check = Rc4(Xor(key, i), check);
        return u.Length >= 16 && check.AsSpan(0, 16).SequenceEqual(u.AsSpan(0, 16)) ? key : null;
    }

    // ------------------------------------------------------------------ R5 / R6 (AES-256)

    private static byte[]? ModernKey(int r, byte[] o, byte[] u, byte[] oe, byte[] ue)
    {
        if (u.Length < 48 || o.Length < 48)
            return null;
        byte[] Hash(byte[] salt, byte[] userData) => r == 6
            ? Hash2B([], salt, userData)
            : System.Security.Cryptography.SHA256.HashData([.. salt, .. userData]);

        if (Hash(u[32..40], []).AsSpan().SequenceEqual(u.AsSpan(0, 32)) && ue.Length >= 32)
            return Unwrap(Hash(u[40..48], []), ue);
        if (Hash(o[32..40], u[..48]).AsSpan().SequenceEqual(o.AsSpan(0, 32)) && oe.Length >= 32)
            return Unwrap(Hash(o[40..48], u[..48]), oe);
        return null;

        static byte[] Unwrap(byte[] intermediate, byte[] wrapped)
        {
            using var aes = System.Security.Cryptography.Aes.Create();
            aes.Key = intermediate;
            return aes.DecryptCbc(wrapped.AsSpan(0, 32), new byte[16], System.Security.Cryptography.PaddingMode.None);
        }
    }

    /// <summary>Algoritma 2.B (R6): SHA-256 / 384 / 512 ve AES-128 ile en az 64 tur.</summary>
    private static byte[] Hash2B(byte[] password, byte[] salt, byte[] userData)
    {
        byte[] k = System.Security.Cryptography.SHA256.HashData([.. password, .. salt, .. userData]);
        using var aes = System.Security.Cryptography.Aes.Create();
        byte[] e;
        int round = 0;
        do
        {
            byte[] block = [.. password, .. k, .. userData];
            byte[] k1 = new byte[block.Length * 64];
            for (int i = 0; i < 64; i++)
                block.CopyTo(k1, i * block.Length);
            aes.Key = k[..16];
            e = aes.EncryptCbc(k1, k.AsSpan(16, 16), System.Security.Cryptography.PaddingMode.None);
            int sum = 0;
            for (int i = 0; i < 16; i++)
                sum += e[i];
            k = (sum % 3) switch
            {
                0 => System.Security.Cryptography.SHA256.HashData(e),
                1 => System.Security.Cryptography.SHA384.HashData(e),
                _ => System.Security.Cryptography.SHA512.HashData(e),
            };
            round++;
        }
        while (round < 64 || e[^1] > round - 32);

        return k[..32];
    }

    private static byte[] Xor(byte[] key, int value) => [.. key.Select(b => (byte)(b ^ value))];

    private static byte[] Rc4(byte[] key, byte[] data)
    {
        byte[] s = new byte[256];
        for (int i = 0; i < 256; i++)
            s[i] = (byte)i;
        for (int i = 0, j = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
        }

        byte[] output = new byte[data.Length];
        for (int k = 0, i = 0, j = 0; k < data.Length; k++)
        {
            i = (i + 1) & 255;
            j = (j + s[i]) & 255;
            (s[i], s[j]) = (s[j], s[i]);
            output[k] = (byte)(data[k] ^ s[(s[i] + s[j]) & 255]);
        }

        return output;
    }
}
