// DataSources/ExcelReportSource.cs: Excel (.xlsx) dosyasından kaynak: ilk satır başlık, tipler hücrelerden; dış paket yok.
using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace CanFx.Reporting;

/// <summary>
/// Excel kaynağı (DevExpress'teki Excel File veri kaynağı): çalışma sayfasının ilk satırı başlık (alan adları camelCase:
/// "Birim Fiyat" → <c>birimFiyat</c>), alttaki satırlar veri. Tipler sütundaki hücrelerden: sayı, tarih (tarih biçimli sayı),
/// mantıksal, metin. Alanlar kayıtta dosyadan bir kez çıkarılır; satırlar her çalıştırmada okunur.
/// </summary>
public sealed class ExcelReportSource : RowsReportSource
{
    /// <param name="name">Kaynağın adı.</param>
    /// <param name="file">Dosyayı açan kanca (her çalıştırmada; alanlar için kayıtta bir kez).</param>
    /// <param name="sheet">Çalışma sayfası adı; boşsa ilk sayfa.</param>
    /// <param name="options">Başlık, yetki, alan başlıkları.</param>
    public ExcelReportSource(string name, Func<Stream> file, string? sheet = null, ReportSourceOptions? options = null)
        : this(name, file, sheet, Describe(file, sheet), options)
    {
    }

    private ExcelReportSource(string name, Func<Stream> file, string? sheet, (IReadOnlyList<ReportField> Fields, string[] Headers) shape, ReportSourceOptions? options)
        : base(name, shape.Fields, (_, _) =>
        {
            using Stream stream = file();
            (string[] headers, List<object?[]> rows) = XlsxReader.Read(stream, sheet);
            int[] map = shape.Headers.Select(h => Array.IndexOf(headers, h)).ToArray();
            return Task.FromResult<IEnumerable<object?[]>>(rows.Select(r => map.Select((index, i) => index >= 0 && index < r.Length ? Coerce(r[index], shape.Fields[i].Type) : null).ToArray()).ToList());
        }, options)
    {
    }

    /// <summary>Başlıklardan alanlar; tip, sütundaki boş olmayan hücrelerin ortak tipi (karışıksa metin).</summary>
    private static (IReadOnlyList<ReportField>, string[]) Describe(Func<Stream> file, string? sheet)
    {
        using Stream stream = file();
        (string[] headers, List<object?[]> rows) = XlsxReader.Read(stream, sheet);
        var fields = new List<ReportField>(headers.Length);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int c = 0; c < headers.Length; c++)
        {
            IEnumerable<object?> values = rows.Select(r => c < r.Length ? r[c] : null).Where(v => v is not null and not "");
            ReportDataType type = values.Select(Type).Distinct().ToList() switch
            {
                [] => ReportDataType.String,
                [var only] => only,
                _ => ReportDataType.String,
            };
            string fieldName = FieldName(headers[c], c);
            while (!used.Add(fieldName))
                fieldName += "_" + (c + 1).ToString(CultureInfo.InvariantCulture);
            fields.Add(new ReportField(fieldName, type) { Caption = headers[c] });
        }

        return (fields, headers);
    }

    private static ReportDataType Type(object? value) => value switch
    {
        decimal => ReportDataType.Number,
        DateTime => ReportDataType.Date,
        bool => ReportDataType.Boolean,
        _ => ReportDataType.String,
    };

    private static object? Coerce(object? value, ReportDataType type) => value switch
    {
        null or "" => null,
        _ when type == ReportDataType.String => value is string text ? text : ReportValue.ToText(value, CultureInfo.InvariantCulture),
        _ => value,
    };

    /// <summary>"Birim Fiyat" → <c>birimFiyat</c>; harf / rakam dışı atılır; boşsa <c>column1</c>.</summary>
    private static string FieldName(string header, int index)
    {
        var words = header.Split((char[])[' ', '_', '-', '.', '/', '(', ')'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(char.IsLetterOrDigit).ToArray())).Where(w => w.Length > 0).ToList();
        if (words.Count == 0)
            return "column" + (index + 1).ToString(CultureInfo.InvariantCulture);
        string name = words[0].ToLowerInvariant() + string.Concat(words.Skip(1).Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        return char.IsDigit(name[0]) ? "c" + name : name;
    }
}

/// <summary>Küçük .xlsx okuyucu: paylaşılan metinler, satır içi metin, sayı, mantıksal, tarih biçimli sayı (stiller).</summary>
internal static class XlsxReader
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>Başlık satırı ve veri satırları (boş satırlar atlanır).</summary>
    public static (string[] Headers, List<object?[]> Rows) Read(Stream stream, string? sheetName)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen: true);
        List<string> shared = SharedStrings(zip);
        HashSet<int> dateStyles = DateStyles(zip);
        string path = SheetPath(zip, sheetName);
        ZipArchiveEntry entry = zip.GetEntry(path) ?? throw new ReportDefinitionException(ReportText.Format("Excel dosyasında '{0}' sayfası yok.", sheetName ?? path));

        var rows = new List<List<(int Column, object? Value)>>();
        using (XmlReader xml = XmlReader.Create(entry.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, IgnoreWhitespace = false }))
        {
            List<(int, object?)>? row = null;
            while (xml.Read())
            {
                if (xml.NodeType != XmlNodeType.Element || xml.NamespaceURI != Main)
                    continue;
                if (xml.LocalName == "row")
                {
                    row = [];
                    rows.Add(row);
                }
                else if (xml.LocalName == "c" && row is not null)
                {
                    string? reference = xml.GetAttribute("r");
                    string? type = xml.GetAttribute("t");
                    int style = int.TryParse(xml.GetAttribute("s"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int s) ? s : 0;
                    int column = reference is null ? row.Count : Column(reference);
                    string? raw = null;
                    if (!xml.IsEmptyElement)
                    {
                        int depth = xml.Depth;
                        while (xml.Read() && xml.Depth > depth)
                        {
                            if (xml.NodeType == XmlNodeType.Element && xml.LocalName is "v")
                                raw = xml.ReadElementContentAsString();
                            else if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "is")
                                raw = InlineText(xml);
                            if (xml.Depth <= depth)
                                break;
                        }
                    }

                    row.Add((column, Value(raw, type, style, shared, dateStyles)));
                }
            }
        }

        List<object?[]> table = rows.Where(r => r.Any(c => c.Value is not null and not "")).Select(r =>
        {
            int width = r.Count == 0 ? 0 : r.Max(c => c.Column) + 1;
            var values = new object?[width];
            foreach ((int column, object? value) in r)
                values[column] = value;
            return values;
        }).ToList();
        if (table.Count == 0)
            return ([], []);
        string[] headers = table[0].Select((v, i) => v is null ? $"Column {i + 1}" : ReportValue.ToText(v, CultureInfo.InvariantCulture) ?? string.Empty).ToArray();
        return (headers, table.Skip(1).ToList());
    }

    private static object? Value(string? raw, string? type, int style, List<string> shared, HashSet<int> dateStyles)
    {
        if (raw is null)
            return null;
        switch (type)
        {
            case "s":
                return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int index) && index < shared.Count ? shared[index] : null;
            case "inlineStr" or "str":
                return raw;
            case "b":
                return raw == "1";
            case "e":
                return null;
        }

        if (!double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
            return raw;
        if (dateStyles.Contains(style) && number is > -657435 and < 2958466)
            return DateTime.FromOADate(number);
        return (decimal)number;
    }

    /// <summary>"BC12" → 54 (0'dan).</summary>
    private static int Column(string reference)
    {
        int column = 0;
        foreach (char c in reference)
        {
            if (!char.IsLetter(c))
                break;
            column = (column * 26) + (char.ToUpperInvariant(c) - 'A' + 1);
        }

        return Math.Max(0, column - 1);
    }

    private static string InlineText(XmlReader xml)
    {
        var text = new System.Text.StringBuilder();
        int depth = xml.Depth;
        while (xml.Read() && xml.Depth > depth)
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "t")
                text.Append(xml.ReadElementContentAsString());
        }

        return text.ToString();
    }

    private static List<string> SharedStrings(ZipArchive zip)
    {
        var list = new List<string>();
        if (zip.GetEntry("xl/sharedStrings.xml") is not { } entry)
            return list;
        using XmlReader xml = XmlReader.Create(entry.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
        while (xml.Read())
        {
            if (xml.NodeType == XmlNodeType.Element && xml.LocalName == "si")
            {
                var text = new System.Text.StringBuilder();
                using XmlReader item = xml.ReadSubtree();
                while (item.Read())
                {
                    // Fonetik metin (rPh) atlanır.
                    if (item.NodeType == XmlNodeType.Element && item.LocalName == "rPh")
                        item.Skip();
                    if (item.NodeType == XmlNodeType.Element && item.LocalName == "t")
                        text.Append(item.ReadElementContentAsString());
                }

                list.Add(text.ToString());
            }
        }

        return list;
    }

    /// <summary>Tarih biçimli hücre stilleri (yerleşik 14–22, 45–47 ve d / y içeren özel biçimler).</summary>
    private static HashSet<int> DateStyles(ZipArchive zip)
    {
        var result = new HashSet<int>();
        if (zip.GetEntry("xl/styles.xml") is not { } entry)
            return result;
        var doc = new XmlDocument { XmlResolver = null };
        using (XmlReader reader = XmlReader.Create(entry.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
            doc.Load(reader);
        var ns = new XmlNamespaceManager(doc.NameTable);
        ns.AddNamespace("m", Main);
        var custom = new HashSet<int>();
        foreach (XmlElement format in doc.SelectNodes("//m:numFmts/m:numFmt", ns)!.OfType<XmlElement>())
        {
            string code = System.Text.RegularExpressions.Regex.Replace(format.GetAttribute("formatCode"), "\"[^\"]*\"|\\[[^\\]]*]", string.Empty);
            if (int.TryParse(format.GetAttribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && code.IndexOfAny(['d', 'y', 'D', 'Y']) >= 0)
                custom.Add(id);
        }

        int index = 0;
        foreach (XmlElement xf in doc.SelectNodes("//m:cellXfs/m:xf", ns)!.OfType<XmlElement>())
        {
            if (int.TryParse(xf.GetAttribute("numFmtId"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && (id is >= 14 and <= 22 or >= 45 and <= 47 || custom.Contains(id)))
                result.Add(index);
            index++;
        }

        return result;
    }

    /// <summary>Sayfanın zip içindeki yolu: adıyla (workbook + ilişkiler) ya da ilk sayfa.</summary>
    private static string SheetPath(ZipArchive zip, string? name)
    {
        var workbook = new XmlDocument { XmlResolver = null };
        using (XmlReader reader = XmlReader.Create((zip.GetEntry("xl/workbook.xml") ?? throw new ReportDefinitionException(ReportText.Get("Excel dosyası okunamadı."))).Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
            workbook.Load(reader);
        var ns = new XmlNamespaceManager(workbook.NameTable);
        ns.AddNamespace("m", Main);
        XmlElement? sheet = workbook.SelectNodes("//m:sheets/m:sheet", ns)!.OfType<XmlElement>()
            .FirstOrDefault(s => name is null || string.Equals(s.GetAttribute("name"), name, StringComparison.OrdinalIgnoreCase));
        if (sheet is null)
            throw new ReportDefinitionException(ReportText.Format("Excel dosyasında '{0}' sayfası yok.", name ?? "?"));
        string id = sheet.GetAttribute("id", Relationships);
        if (zip.GetEntry("xl/_rels/workbook.xml.rels") is { } rels)
        {
            var relations = new XmlDocument { XmlResolver = null };
            using (XmlReader reader = XmlReader.Create(rels.Open(), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit }))
                relations.Load(reader);
            foreach (XmlElement relation in relations.DocumentElement!.ChildNodes.OfType<XmlElement>())
            {
                if (relation.GetAttribute("Id") == id)
                {
                    string target = relation.GetAttribute("Target").TrimStart('/');
                    return target.StartsWith("xl/", StringComparison.Ordinal) ? target : "xl/" + target;
                }
            }
        }

        return "xl/worksheets/sheet1.xml";
    }
}
