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
/// PDF okuyucu (yalnızca içe aktarma için): klasik çapraz başvuru tablosu ve çapraz başvuru akışları (PDF 1.5), nesne
/// akışları, artımlı güncellemeler (<c>/Prev</c>), FlateDecode ve PNG tahmin ediciler. Şifreli PDF desteklenmez.
/// </summary>
internal sealed class PdfDocumentReader
{
    private readonly byte[] _data;
    private readonly Dictionary<int, long> _offsets = [];
    private readonly Dictionary<int, (int Stream, int Index)> _compressed = [];
    private readonly Dictionary<int, PdfValue> _cache = [];
    private readonly Dictionary<int, List<(int Number, PdfValue Value)>> _objectStreams = [];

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
        if (Trailer["Encrypt"] is not null)
            throw new InvalidDataException(ReportText.Get("Şifreli PDF içe aktarılamaz."));
        Pages = [];
        if (Resolve(Resolve(Trailer["Root"]) is PdfDictionary root ? root["Pages"] : null) is PdfDictionary tree)
            CollectPages(tree, null, null, null, 0);
    }

    public PdfDictionary Trailer { get; }

    /// <summary>Sayfalar: sözlük ve kalıtılan kaynaklar / ölçü (Resources, MediaBox, CropBox, Rotate).</summary>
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
            lexer.Next(); // kuşak
            lexer.Keyword("obj");
            value = ReadObject(lexer);
        }
        else if (_compressed.TryGetValue(number, out (int Stream, int Index) location))
        {
            value = ObjectStream(location.Stream).FirstOrDefault(o => o.Number == number).Value;
        }

        _cache[number] = value ?? PdfNull.Instance;
        return value;
    }

    /// <summary>Akışın çözülmüş verisi (FlateDecode; filtresiz).</summary>
    public byte[] Decode(PdfStreamValue stream)
    {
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
            data = name switch
            {
                "FlateDecode" or "Fl" => Predict(Inflate(data), decode),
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

    private void CollectPages(PdfDictionary node, PdfValue? resources, PdfValue? mediaBox, PdfValue? cropBox, int depth)
    {
        if (depth > 64)
            return;
        resources = node["Resources"] ?? resources;
        mediaBox = node["MediaBox"] ?? mediaBox;
        cropBox = node["CropBox"] ?? cropBox;
        if ((Resolve(node["Type"]) as PdfName)?.Value == "Page" || node["Kids"] is null)
        {
            Pages.Add(new PdfPageInfo(node, Resolve(resources) as PdfDictionary, Box(Resolve(cropBox)) ?? Box(Resolve(mediaBox)) ?? [0, 0, 612, 792]));
            return;
        }

        if (Resolve(node["Kids"]) is PdfArray kids)
        {
            foreach (PdfValue kid in kids.Items)
            {
                if (Resolve(kid) is PdfDictionary child)
                    CollectPages(child, resources, mediaBox, cropBox, depth + 1);
            }
        }
    }

    private double[]? Box(PdfValue? value) =>
        value is PdfArray { Items.Count: 4 } array && array.Items.Select(i => Resolve(i)).All(i => i is PdfNumber)
            ? [.. array.Items.Select(i => ((PdfNumber)Resolve(i)!).Value)]
            : null;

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

    private static PdfValue? ReadValue(Lexer lexer)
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

    /// <summary>PDF sözcük çözümleyici.</summary>
    private sealed class Lexer(byte[] data, int position)
    {
        private int _position = position;
        private PdfValue? _peeked;
        private bool _hasPeeked;

        public sealed record Open(string Kind) : PdfValue;

        public sealed record Close(string Kind) : PdfValue;

        private sealed record Keyword_(string Value) : PdfValue;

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

        public bool PeekKeyword(string keyword) => Peek() is Keyword_ k && k.Value == keyword;

        public void Keyword(string keyword)
        {
            if (Next() is not Keyword_ k || k.Value != keyword)
                throw new InvalidDataException(ReportText.Format("PDF bozuk: '{0}' bekleniyordu.", keyword));
        }

        public string Word() => Next() is Keyword_ k ? k.Value : string.Empty;

        /// <summary>Sıradaki iki sözcük "kuşak R" mi (dolaylı başvuru)?</summary>
        public bool PeekReference()
        {
            int saved = _position;
            if (_hasPeeked)
                return false;
            PdfValue? generation = Read(), r = Read();
            _position = saved;
            return generation is PdfNumber { IsInteger: true } && r is Keyword_ { Value: "R" };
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
                _ => new Keyword_(word),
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

/// <summary>İçe aktarılacak sayfa: sözlüğü, kalıtılan kaynakları ve görünür kutusu (pt).</summary>
internal sealed record PdfPageInfo(PdfDictionary Dictionary, PdfDictionary? Resources, double[] Box);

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

    /// <summary>Sayfanın form nesnesinin kaynak adı ve kutusu (kopyalama <see cref="Build"/>'de); sayfa yoksa <see langword="null"/>.</summary>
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

        return (resource, source.Reader.Pages[pageIndex].Box);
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
            double[] box = page.Box;
            Objects.Add((number, string.Create(CultureInfo.InvariantCulture,
                $"/Type /XObject /Subtype /Form /BBox [{N(box[0])} {N(box[1])} {N(box[2])} {N(box[3])}] /Resources {resources} /Filter /FlateDecode"), Compress(reader.Content(page))));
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

    private static string N(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }
}
