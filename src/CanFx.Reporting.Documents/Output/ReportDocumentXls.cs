// Output/ReportDocumentXls.cs: belgeden eski Excel (.xls, BIFF8 + bileşik belge) — DocumentGrid ızgarasıyla; dış paket yok.
using System.Globalization;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Excel 97-2003 çalışma kitabı (BIFF8, OLE bileşik belge içinde "Workbook" akışı). XLSX ile aynı ızgara: sayı hücreleri
/// (biçimli), paylaşılan dizeler (SST), yazı tipi / renk (56 renklik palet) / dolgu / kenarlık / hiza, birleşik hücreler,
/// sütun genişlikleri, satır yükseklikleri, köprüler. Sayfa en çok 65 536 satır ve 256 sütun: fazla satırlar sonraki
/// çalışma sayfasına geçer, fazla sütunlar atılır.
/// </summary>
internal static class ReportDocumentXls
{
    private const int MaxRows = 65536, MaxColumns = 256, MaxRecord = 8224;

    public static byte[] Write(PrintedDocument document, string name, XlsxExportOptions? options, CultureInfo culture)
    {
        var grids = new List<(string Name, DocumentGrid Grid)>();
        if (options?.SheetPerPage == true && document.Pages.Count > 1)
        {
            for (int i = 0; i < document.Pages.Count; i++)
            {
                string suffix = " " + (i + 1).ToString(CultureInfo.InvariantCulture);
                grids.Add((name[..Math.Min(name.Length, 31 - suffix.Length)] + suffix, DocumentGrid.From(document with { Pages = [document.Pages[i]] })));
            }
        }
        else
        {
            grids.Add((name, DocumentGrid.From(document)));
        }

        // 65 536 satırı aşan ızgara parçalara bölünür ("Ad (2)" …).
        var sheets = new List<(string Name, DocumentGrid Grid, int First, int Count)>();
        foreach ((string sheetName, DocumentGrid grid) in grids)
        {
            int parts = Math.Max(1, (grid.Rows.Count + MaxRows - 1) / MaxRows);
            for (int p = 0; p < parts; p++)
            {
                string suffix = p == 0 ? string.Empty : string.Create(CultureInfo.InvariantCulture, $" ({p + 1})");
                sheets.Add((sheetName[..Math.Min(sheetName.Length, 31 - suffix.Length)] + suffix, grid, p * MaxRows, Math.Min(MaxRows, grid.Rows.Count - (p * MaxRows))));
            }
        }

        var styles = new Styles();
        var strings = new Strings();
        bool links = options?.ExportHyperlinks != false, gridLines = options?.ShowGridLines != false;
        List<byte[]> bodies = [.. sheets.Select((s, i) => Sheet(s.Grid, s.First, s.Count, i == 0, culture, styles, strings, gridLines, links))];

        // Genel bölüm iki kez yazılır: önce uzunluğu (çalışma sayfası konumları için), sonra konumlarla.
        byte[] globals = Globals(sheets.Select(s => s.Name).ToList(), [.. Enumerable.Repeat(0, sheets.Count)], styles, strings);
        var positions = new int[sheets.Count];
        int position = globals.Length;
        for (int i = 0; i < sheets.Count; i++)
        {
            positions[i] = position;
            position += bodies[i].Length;
        }

        globals = Globals(sheets.Select(s => s.Name).ToList(), positions, styles, strings);
        var workbook = new MemoryStream();
        workbook.Write(globals);
        foreach (byte[] body in bodies)
            workbook.Write(body);
        return Compound(workbook.ToArray());
    }

    // ------------------------------------------------------------------ çalışma kitabı genel bölümü

    private static byte[] Globals(List<string> names, int[] positions, Styles styles, Strings strings)
    {
        var biff = new Biff();
        biff.Record(0x0809, w => w.U16(0x0600).U16(0x0005).U16(0x0DBB).U16(0x07CC).U32(0).U32(6)); // BOF: çalışma kitabı
        biff.Record(0x0042, w => w.U16(1200)); // CODEPAGE: UTF-16
        biff.Record(0x003D, w => w.U16(0).U16(0).U16(0x3A5C).U16(0x23BE).U16(0x0038).U16(0).U16(0).U16(1).U16(0x0258)); // WINDOW1
        biff.Record(0x0022, w => w.U16(0)); // DATEMODE: 1900
        styles.Write(biff);
        for (int i = 0; i < names.Count; i++)
        {
            string sheet = names[i];
            int position = positions[i];
            biff.Record(0x0085, w => w.U32((uint)position).U8(0).U8(0).ShortString(sheet)); // BOUNDSHEET8
        }

        strings.Write(biff);
        biff.Record(0x000A, _ => { }); // EOF
        return biff.ToArray();
    }

    // ------------------------------------------------------------------ çalışma sayfası

    private static byte[] Sheet(DocumentGrid grid, int first, int count, bool selected, CultureInfo culture, Styles styles, Strings strings, bool gridLines, bool links)
    {
        var biff = new Biff();
        int columns = Math.Min(MaxColumns, grid.ColumnCount);
        biff.Record(0x0809, w => w.U16(0x0600).U16(0x0010).U16(0x0DBB).U16(0x07CC).U32(0).U32(6)); // BOF: çalışma sayfası
        for (int c = 0; c < columns; c++)
        {
            double points = grid.Columns[c + 1] - grid.Columns[c];
            int width = (int)Math.Clamp(((points * 4 / 3 / 7) + 0.7) * 256, 256, 65535);
            int column = c;
            biff.Record(0x007D, w => w.U16((ushort)column).U16((ushort)column).U16((ushort)width).U16(15).U16(0x0002).U16(0)); // COLINFO (özel genişlik)
        }

        biff.Record(0x0200, w => w.U32(0).U32((uint)count).U16(0).U16((ushort)columns).U16(0)); // DIMENSIONS

        var merges = new List<(int Row, int First, int Last)>();
        var hyperlinks = new List<(int Row, int Column, int Last, string Url)>();
        for (int block = 0; block < count; block += 32)
        {
            int end = Math.Min(count, block + 32);
            for (int r = block; r < end; r++)
            {
                int row = r;
                int height = (int)Math.Clamp(Math.Max(12, grid.Rows[first + r].Height) * 20, 1, 8192);
                biff.Record(0x0208, w => w.U16((ushort)row).U16(0).U16((ushort)columns).U16((ushort)height).U16(0).U16(0).U32(0x000F0140)); // ROW (özel yükseklik)
            }

            for (int r = block; r < end; r++)
            {
                foreach (DocumentGridCell cell in grid.Rows[first + r].Cells.Where(c => c.Column < columns).OrderBy(c => c.Column))
                {
                    int row = r, column = cell.Column, last = Math.Min(columns, cell.Column + cell.Span) - 1;
                    string text = DocumentGrid.Text(cell);
                    bool number = DocumentGrid.TryNumber(text, culture, out decimal value, out int decimals, out bool percent);
                    if (cell.Source.XlsxFormat is { Length: > 0 } cellFormat && cellFormat.IndexOfAny(['d', 'D', 'y', 'Y']) >= 0 && cellFormat.IndexOfAny(['#', '0']) < 0
                        && DateTime.TryParse(text, culture, DateTimeStyles.AllowWhiteSpaces, out DateTime when))
                    {
                        number = true;
                        value = (decimal)when.ToOADate();
                        decimals = 0;
                        percent = false;
                    }

                    int xf = styles.Index(cell.Source, number ? (decimals, percent) : null);
                    if (number)
                    {
                        double numeric = (double)value;
                        biff.Record(0x0203, w => w.U16((ushort)row).U16((ushort)column).U16((ushort)xf).F64(numeric)); // NUMBER
                    }
                    else if (text.Length > 0)
                    {
                        int index = strings.Add(Clean(text));
                        biff.Record(0x00FD, w => w.U16((ushort)row).U16((ushort)column).U16((ushort)xf).U32((uint)index)); // LABELSST
                    }
                    else
                    {
                        biff.Record(0x0201, w => w.U16((ushort)row).U16((ushort)column).U16((ushort)xf)); // BLANK
                    }

                    for (int extra = column + 1; extra <= last; extra++)
                    {
                        int blank = extra;
                        biff.Record(0x0201, w => w.U16((ushort)row).U16((ushort)blank).U16((ushort)xf));
                    }

                    if (last > column)
                        merges.Add((row, column, last));
                    if (links && cell.Source.Link is { Length: > 0 } link && !link.StartsWith('#') && !ReportDocumentExporter.IsViewerOnly(link)
                        && !link.StartsWith("report:", StringComparison.Ordinal) && link.Length < 2000)
                        hyperlinks.Add((row, column, last, link));
                }
            }
        }

        // WINDOW2: formül 0, ızgara, başlıklar, sıfırlar, varsayılan renk, anahat; ilk sayfa seçili.
        int flags = 0x00B4 | (gridLines ? 0x0002 : 0) | (selected ? 0x0600 : 0);
        biff.Record(0x023E, w => w.U16((ushort)flags).U16(0).U16(0).U16(64).U16(0).U16(0).U16(0).U32(0));
        for (int at = 0; at < merges.Count; at += 1026)
        {
            List<(int Row, int First, int Last)> chunk = merges.GetRange(at, Math.Min(1026, merges.Count - at));
            biff.Record(0x00E5, w =>
            {
                w.U16((ushort)chunk.Count);
                foreach ((int row, int from, int to) in chunk)
                    w.U16((ushort)row).U16((ushort)row).U16((ushort)from).U16((ushort)to);
            });
        }

        foreach ((int row, int column, int last, string url) in hyperlinks)
        {
            // HLINK: StdHyperlink nesnesi, URL takma adı (mutlak adres).
            biff.Record(0x01B8, w => w.U16((ushort)row).U16((ushort)row).U16((ushort)column).U16((ushort)last)
                .Bytes(new Guid("79EAC9D0-BAF9-11CE-8C82-00AA004BA90B").ToByteArray()).U32(2).U32(3)
                .Bytes(new Guid("79EAC9E0-BAF9-11CE-8C82-00AA004BA90B").ToByteArray()).U32((uint)((url.Length + 1) * 2)).Utf16(url).U16(0));
        }

        biff.Record(0x000A, _ => { }); // EOF
        return biff.ToArray();
    }

    private static string Clean(string text)
    {
        string cleaned = new(text.Where(c => c is '\t' or '\n' or '\r' || c >= ' ').ToArray());
        return cleaned.Length > 32767 ? cleaned[..32767] : cleaned;
    }

    // ------------------------------------------------------------------ biçimler

    /// <summary>Yazı tipleri, sayı biçimleri, palet ve hücre biçimleri (XF).</summary>
    private sealed class Styles
    {
        private readonly List<(string Name, int Height, bool Bold, bool Italic, bool Underline, bool Strike, int Color)> _fonts = [];
        private readonly List<string> _formats = [];
        private readonly List<(int R, int G, int B)> _palette = [(0, 0, 0), (255, 255, 255)];
        private readonly List<byte[]> _xfs = [];
        private readonly Dictionary<string, int> _xfIndex = new(StringComparer.Ordinal);

        /// <summary>Hücre biçiminin XF dizini (16'dan; 0-14 stil, 15 varsayılan hücre biçimi).</summary>
        public int Index(PrintedText text, (int Decimals, bool Percent)? number)
        {
            int font = Font(text);
            int format = 0;
            if (number is { } n)
            {
                string code = text.XlsxFormat is { Length: > 0 } custom
                    ? custom
                    : (n.Decimals > 0 ? "#,##0." + new string('0', Math.Min(n.Decimals, 10)) : "#,##0") + (n.Percent ? "%" : string.Empty);
                int existing = _formats.IndexOf(code);
                if (existing < 0)
                {
                    _formats.Add(code);
                    existing = _formats.Count - 1;
                }

                format = 164 + existing;
            }

            int horizontal = text.Align switch { TextAlign.Center => 2, TextAlign.Right => 3, _ => number is null ? 1 : 0 };
            int vertical = text.VerticalAlign switch { VerticalAlign.Middle => 1, VerticalAlign.Bottom => 2, _ => 0 };
            bool border = text.BorderWidth > 0;
            int borderColor = border ? Color(text.BorderColor) : 0;
            int Line(bool on) => border && on ? 1 : 0;
            int fill = text.Background is { } background ? Color(background) : -1;

            var w = new Writer();
            w.U16((ushort)(font < 4 ? font : font + 1)).U16((ushort)format).U16(0x0001)
                .U8((byte)(horizontal | 0x08 | (vertical << 4))).U8(0).U8(0).U8(0xFC)
                .U32((uint)(Line(text.BorderLeft) | (Line(text.BorderRight) << 4) | (Line(text.BorderTop) << 8) | (Line(text.BorderBottom) << 12)
                    | (borderColor << 16) | (borderColor << 23)))
                .U32((uint)(borderColor | (borderColor << 7) | ((fill >= 0 ? 1 : 0) << 26)))
                .U16((ushort)(fill >= 0 ? fill | (64 << 7) : 64 | (65 << 7)));
            byte[] xf = w.ToArray();
            string key = Convert.ToHexString(xf);
            if (!_xfIndex.TryGetValue(key, out int index))
            {
                _xfs.Add(xf);
                index = 16 + _xfs.Count - 1;
                _xfIndex[key] = index;
            }

            return index;
        }

        private int Font(PrintedText text)
        {
            string name = (text.FontFamily ?? "Calibri") is { Length: > 31 } longName ? longName[..31] : text.FontFamily ?? "Calibri";
            var font = (name, (int)Math.Clamp(Math.Round(text.FontSize * 20), 20, 8000), text.Bold, text.Italic, text.Underline, text.Strikeout, Color(text.Color));
            int index = _fonts.IndexOf(font);
            if (index < 0)
            {
                _fonts.Add(font);
                index = _fonts.Count - 1;
            }

            return index + 4; // 0-3 varsayılan yazı tipleri
        }

        /// <summary>Renk → palet dizini (8-63); palet doluysa en yakını.</summary>
        private int Color(string? color)
        {
            (double r, double g, double b) = TextLayout.Rgb(color);
            (int R, int G, int B) rgb = ((int)Math.Round(r * 255), (int)Math.Round(g * 255), (int)Math.Round(b * 255));
            int index = _palette.IndexOf(rgb);
            if (index < 0 && _palette.Count < 56)
            {
                _palette.Add(rgb);
                index = _palette.Count - 1;
            }
            else if (index < 0)
            {
                index = _palette.Select((p, i) => (Distance: Math.Pow(p.R - rgb.R, 2) + Math.Pow(p.G - rgb.G, 2) + Math.Pow(p.B - rgb.B, 2), Index: i)).MinBy(p => p.Distance).Index;
            }

            return 8 + index;
        }

        public void Write(Biff biff)
        {
            // Yazı tipleri: 4 varsayılan (dizin 4 BIFF'te atlanır), sonra hücrelerinkiler.
            for (int i = 0; i < 4; i++)
                biff.Record(0x0031, w => w.U16(200).U16(0).U16(0x7FFF).U16(400).U16(0).U8(0).U8(0).U8(1).U8(0).ShortString("Calibri"));
            foreach ((string name, int height, bool bold, bool italic, bool underline, bool strike, int color) in _fonts)
            {
                biff.Record(0x0031, w => w.U16((ushort)height).U16((ushort)((italic ? 0x02 : 0) | (strike ? 0x08 : 0))).U16((ushort)color)
                    .U16((ushort)(bold ? 700 : 400)).U16(0).U8((byte)(underline ? 1 : 0)).U8(0).U8(1).U8(0).ShortString(name));
            }

            for (int i = 0; i < _formats.Count; i++)
            {
                int id = 164 + i;
                string code = _formats[i].Length > 255 ? _formats[i][..255] : _formats[i];
                biff.Record(0x041E, w => w.U16((ushort)id).U16((ushort)code.Length).U8(1).Utf16(code));
            }

            // XF 0-14 stil, 15 varsayılan hücre, 16+ hücreler.
            for (int i = 0; i < 15; i++)
                biff.Record(0x00E0, w => w.U16(0).U16(0).U16(0xFFF5).U8(0x20).U8(0).U8(0).U8(0).U32(0).U32(0).U16(64 | (65 << 7)));
            biff.Record(0x00E0, w => w.U16(0).U16(0).U16(0x0001).U8(0x20).U8(0).U8(0).U8(0).U32(0).U32(0).U16(64 | (65 << 7)));
            foreach (byte[] xf in _xfs)
                biff.Record(0x00E0, w => w.Bytes(xf));

            biff.Record(0x0293, w => w.U16(0x8000).U8(0).U8(0xFF)); // STYLE: Normal
            biff.Record(0x0092, w =>
            {
                w.U16(56); // PALETTE
                for (int i = 0; i < 56; i++)
                {
                    (int r, int g, int b) = i < _palette.Count ? _palette[i] : (255, 255, 255);
                    w.U8((byte)r).U8((byte)g).U8((byte)b).U8(0);
                }
            });
        }
    }

    /// <summary>Paylaşılan dize tablosu (SST, CONTINUE ile bölünür) ve arama tablosu (EXTSST).</summary>
    private sealed class Strings
    {
        private readonly List<string> _unique = [];
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
        private int _total;

        public int Add(string text)
        {
            _total++;
            if (!_index.TryGetValue(text, out int index))
            {
                index = _unique.Count;
                _unique.Add(text);
                _index[text] = index;
            }

            return index;
        }

        public void Write(Biff biff)
        {
            int bucket = Math.Max(8, (_unique.Count + 127) / 128);
            var buckets = new List<(int Position, int Offset)>();
            var data = new MemoryStream();
            bool first = true;
            long start = biff.Position;

            void Flush()
            {
                biff.Record(first ? 0x00FC : 0x003C, data.ToArray());
                first = false;
                data.SetLength(0);
                start = biff.Position;
            }

            data.Write(BitConverter.GetBytes(_total));
            data.Write(BitConverter.GetBytes(_unique.Count));
            for (int i = 0; i < _unique.Count; i++)
            {
                byte[] chars = Encoding.Unicode.GetBytes(_unique[i]);
                if (data.Length + 3 + Math.Min(2, chars.Length) > MaxRecord)
                    Flush();
                if (i % bucket == 0)
                    buckets.Add(((int)(start + 4 + data.Length), (int)(4 + data.Length)));
                data.Write(BitConverter.GetBytes((ushort)_unique[i].Length));
                data.WriteByte(1); // UTF-16
                int at = 0;
                while (at < chars.Length)
                {
                    int space = (int)(MaxRecord - data.Length) & ~1;
                    if (space < 2)
                    {
                        Flush();
                        data.WriteByte(1); // devam eden dizenin seçenekleri
                        space = (MaxRecord - 1) & ~1;
                    }

                    int take = Math.Min(space, chars.Length - at);
                    data.Write(chars, at, take);
                    at += take;
                }
            }

            Flush();
            biff.Record(0x00FF, w =>
            {
                w.U16((ushort)bucket);
                foreach ((int position, int offset) in buckets)
                    w.U32((uint)position).U16((ushort)offset).U16(0);
            });
        }
    }

    // ------------------------------------------------------------------ kayıt yazıcı

    /// <summary>BIFF kayıtları: tür, uzunluk, veri.</summary>
    private sealed class Biff
    {
        private readonly MemoryStream _stream = new();

        public long Position => _stream.Position;

        public void Record(int type, Action<Writer> body)
        {
            var writer = new Writer();
            body(writer);
            Record(type, writer.ToArray());
        }

        public void Record(int type, byte[] data)
        {
            _stream.Write(BitConverter.GetBytes((ushort)type));
            _stream.Write(BitConverter.GetBytes((ushort)data.Length));
            _stream.Write(data);
        }

        public byte[] ToArray() => _stream.ToArray();
    }

    /// <summary>Küçük uçlu (little-endian) ikili yazıcı.</summary>
    private sealed class Writer
    {
        private readonly MemoryStream _stream = new();

        public Writer U8(byte value)
        {
            _stream.WriteByte(value);
            return this;
        }

        public Writer U16(int value)
        {
            _stream.Write(BitConverter.GetBytes((ushort)value));
            return this;
        }

        public Writer U32(uint value)
        {
            _stream.Write(BitConverter.GetBytes(value));
            return this;
        }

        public Writer F64(double value)
        {
            _stream.Write(BitConverter.GetBytes(value));
            return this;
        }

        public Writer Bytes(byte[] value)
        {
            _stream.Write(value);
            return this;
        }

        public Writer Utf16(string value)
        {
            _stream.Write(Encoding.Unicode.GetBytes(value));
            return this;
        }

        /// <summary>Kısa Unicode dize: karakter sayısı (1 bayt, en çok 255), UTF-16 bayrağı, karakterler.</summary>
        public Writer ShortString(string value)
        {
            string text = value.Length > 255 ? value[..255] : value;
            return U8((byte)text.Length).U8(1).Utf16(text);
        }

        public byte[] ToArray() => _stream.ToArray();
    }

    // ------------------------------------------------------------------ bileşik belge (CFB v3)

    private const uint Free = 0xFFFFFFFF, EndOfChain = 0xFFFFFFFE, FatSector = 0xFFFFFFFD, DifatSector = 0xFFFFFFFC, NoStream = 0xFFFFFFFF;

    /// <summary>
    /// OLE bileşik belge: 512 baytlık kesimler, tek akış ("Workbook", en az 4096 bayt: küçük akış tablosu gerekmez), dizin,
    /// FAT ve gerekiyorsa DIFAT kesimleri.
    /// </summary>
    internal static byte[] Compound(byte[] workbook)
    {
        if (workbook.Length < 4096)
            Array.Resize(ref workbook, 4096);
        int data = (workbook.Length + 511) / 512;
        int fat = 1, difat = 0;
        while (true)
        {
            int total = data + 1 + fat + difat;
            int needFat = (total + 127) / 128;
            int needDifat = needFat > 109 ? (needFat - 109 + 126) / 127 : 0;
            if (needFat == fat && needDifat == difat)
                break;
            (fat, difat) = (needFat, needDifat);
        }

        int directory = data, firstFat = data + 1, firstDifat = data + 1 + fat;
        uint[] table = new uint[fat * 128];
        Array.Fill(table, Free);
        for (int s = 0; s < data; s++)
            table[s] = s == data - 1 ? EndOfChain : (uint)(s + 1);
        table[directory] = EndOfChain;
        for (int f = 0; f < fat; f++)
            table[firstFat + f] = FatSector;
        for (int d = 0; d < difat; d++)
            table[firstDifat + d] = DifatSector;

        var output = new MemoryStream();
        var header = new byte[512];
        Convert.FromHexString("D0CF11E0A1B11AE1").CopyTo(header, 0);
        Put16(header, 24, 0x003E);
        Put16(header, 26, 0x0003);
        Put16(header, 28, 0xFFFE);
        Put16(header, 30, 9);
        Put16(header, 32, 6);
        Put32(header, 44, (uint)fat);
        Put32(header, 48, (uint)directory);
        Put32(header, 56, 4096);
        Put32(header, 60, EndOfChain);
        Put32(header, 68, difat > 0 ? (uint)firstDifat : EndOfChain);
        Put32(header, 72, (uint)difat);
        for (int i = 0; i < 109; i++)
            Put32(header, 76 + (i * 4), i < fat ? (uint)(firstFat + i) : Free);
        output.Write(header);

        output.Write(workbook);
        output.Write(new byte[(data * 512) - workbook.Length]);

        // Dizin: kök ve Workbook (+ iki boş giriş).
        var entries = new byte[512];
        Entry(entries, 0, "Root Entry", 5, 1, EndOfChain, 0);
        Entry(entries, 128, "Workbook", 2, NoStream, 0, (uint)workbook.Length);
        for (int e = 2; e < 4; e++)
        {
            Put32(entries, (e * 128) + 68, NoStream);
            Put32(entries, (e * 128) + 72, NoStream);
            Put32(entries, (e * 128) + 76, NoStream);
        }

        output.Write(entries);
        var fatBytes = new byte[fat * 512];
        for (int i = 0; i < table.Length; i++)
            Put32(fatBytes, i * 4, table[i]);
        output.Write(fatBytes);

        // DIFAT: kesim başına 127 FAT kesimi + sonraki DIFAT kesimi.
        for (int d = 0; d < difat; d++)
        {
            var sector = new byte[512];
            for (int k = 0; k < 127; k++)
            {
                int index = 109 + (d * 127) + k;
                Put32(sector, k * 4, index < fat ? (uint)(firstFat + index) : Free);
            }

            Put32(sector, 508, d == difat - 1 ? EndOfChain : (uint)(firstDifat + d + 1));
            output.Write(sector);
        }

        return output.ToArray();

        static void Entry(byte[] buffer, int at, string name, byte type, uint child, uint start, uint size)
        {
            byte[] chars = Encoding.Unicode.GetBytes(name);
            chars.CopyTo(buffer, at);
            Put16(buffer, at + 64, chars.Length + 2);
            buffer[at + 66] = type;
            buffer[at + 67] = 1; // siyah
            Put32(buffer, at + 68, NoStream);
            Put32(buffer, at + 72, NoStream);
            Put32(buffer, at + 76, child);
            Put32(buffer, at + 116, start);
            Put32(buffer, at + 120, size);
        }
    }

    private static void Put16(byte[] buffer, int at, int value)
    {
        buffer[at] = (byte)value;
        buffer[at + 1] = (byte)(value >> 8);
    }

    private static void Put32(byte[] buffer, int at, uint value)
    {
        buffer[at] = (byte)value;
        buffer[at + 1] = (byte)(value >> 8);
        buffer[at + 2] = (byte)(value >> 16);
        buffer[at + 3] = (byte)(value >> 24);
    }
}
