// Output/ReportDocumentSpreadsheet.cs: belgeden Excel (.xlsx) ve CSV (ızgara: DocumentGrid; dış paket yok).
using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Belgenin tablo olarak dışa aktarımı: metin kutuları satır ve sütunlara yerleşir (sayfa başlığı/altlığı ve tekrarlanan
/// tablo başlıkları bir kez). Sayıya benzeyen hücreler sayı olarak yazılır (Excel'de toplanır); kalın, eğik, renk,
/// arka plan, hizalama ve kenarlık korunur; birden çok sütunu kaplayan kutu birleştirilmiş hücre olur.
/// </summary>
public static class ReportDocumentSpreadsheet
{
    /// <summary>Excel (Office Open XML) dosyası; tek sayfa (sayfa adı başlıktan).</summary>
    /// <param name="document">Belge.</param>
    /// <param name="sheetName">Sayfa adı (boşsa başlık).</param>
    /// <param name="options">Belge sayfası başına çalışma sayfası, köprüler, ızgara çizgileri.</param>
    public static byte[] ToXlsx(PrintedDocument document, string? sheetName = null, XlsxExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        CultureInfo culture = CultureOf(document);
        var styles = new Styles();
        string name = SheetName(sheetName ?? options?.SheetName ?? document.Title);

        // Çalışma sayfaları: tek sayfa ya da belge sayfası başına bir tane ("Ad 1", "Ad 2" …).
        var sheets = new List<(string Name, DocumentGrid Grid)>();
        if (options?.SheetPerPage == true && document.Pages.Count > 1)
        {
            for (int i = 0; i < document.Pages.Count; i++)
            {
                string suffix = " " + (i + 1).ToString(CultureInfo.InvariantCulture);
                sheets.Add((name[..Math.Min(name.Length, 31 - suffix.Length)] + suffix, DocumentGrid.From(document with { Pages = [document.Pages[i]] })));
            }
        }
        else
        {
            sheets.Add((name, DocumentGrid.From(document)));
        }

        bool links = options?.ExportHyperlinks != false;
        bool gridLines = options?.ShowGridLines != false;
        var sheetXml = new List<(string Xml, List<string> Links)>();
        foreach ((_, DocumentGrid sheetGrid) in sheets)
        {
            var hyperlinks = new List<string>();
            sheetXml.Add((Sheet(sheetGrid, culture, styles, gridLines, links ? hyperlinks : null), hyperlinks));
        }

        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var types = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>""");
            var workbookRels = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
            for (int i = 1; i <= sheets.Count; i++)
            {
                types.Append(CultureInfo.InvariantCulture, $"""<Override PartName="/xl/worksheets/sheet{i}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>""");
                workbookRels.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{i}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet{i}.xml"/>""");
            }

            types.Append("""<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/></Types>""");
            workbookRels.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rId{sheets.Count + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/></Relationships>""");
            Add(zip, "[Content_Types].xml", types.ToString());
            Add(zip, "_rels/.rels", """<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""");
            Add(zip, "xl/_rels/workbook.xml.rels", workbookRels.ToString());
            Add(zip, "xl/workbook.xml", Xml(w =>
            {
                w.WriteStartElement("workbook", Main);
                w.WriteAttributeString("xmlns", "r", null, Relationships);
                w.WriteStartElement("sheets", Main);
                for (int i = 0; i < sheets.Count; i++)
                {
                    w.WriteStartElement("sheet", Main);
                    w.WriteAttributeString("name", sheets[i].Name);
                    w.WriteAttributeString("sheetId", (i + 1).ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("id", Relationships, $"rId{i + 1}");
                    w.WriteEndElement();
                }

                w.WriteEndElement();
                w.WriteEndElement();
            }));
            for (int i = 0; i < sheets.Count; i++)
            {
                Add(zip, $"xl/worksheets/sheet{i + 1}.xml", sheetXml[i].Xml);
                if (sheetXml[i].Links.Count > 0)
                {
                    var rels = new StringBuilder("""<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">""");
                    for (int l = 0; l < sheetXml[i].Links.Count; l++)
                    {
                        rels.Append(CultureInfo.InvariantCulture, $"""<Relationship Id="rIdLink{l + 1}" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink" Target="{System.Net.WebUtility.HtmlEncode(sheetXml[i].Links[l])}" TargetMode="External"/>""");
                    }

                    Add(zip, $"xl/worksheets/_rels/sheet{i + 1}.xml.rels", rels.Append("</Relationships>").ToString());
                }
            }

            Add(zip, "xl/styles.xml", styles.Xml());
        }

        return stream.ToArray();
    }

    /// <summary>
    /// Excel 97-2003 (.xls, BIFF8) dosyası: XLSX ile aynı ızgara ve biçimler (56 renklik palet); sayfa başına en çok
    /// 65 536 satır (fazlası sonraki çalışma sayfasında) ve 256 sütun. Seçenekler XLSX'inkiler.
    /// </summary>
    /// <param name="document">Belge.</param>
    /// <param name="sheetName">Sayfa adı (boşsa başlık).</param>
    /// <param name="options">Belge sayfası başına çalışma sayfası, köprüler, ızgara çizgileri.</param>
    public static byte[] ToXls(PrintedDocument document, string? sheetName = null, XlsxExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        return ReportDocumentXls.Write(document, SheetName(sheetName ?? options?.SheetName ?? document.Title), options, CultureOf(document));
    }

    /// <summary>Çalışma sayfası XML'i; <paramref name="hyperlinks"/> verilirse dış bağlantılı hücreler köprü olur (adresler listeye eklenir).</summary>
    private static string Sheet(DocumentGrid grid, CultureInfo culture, Styles styles, bool gridLines, List<string>? hyperlinks)
    {
        var linkCells = new List<(string Reference, int Index)>();
        return Xml(w =>
        {
            w.WriteStartElement("worksheet", Main);
            w.WriteAttributeString("xmlns", "r", null, Relationships);
            if (!gridLines)
            {
                w.WriteStartElement("sheetViews", Main);
                w.WriteStartElement("sheetView", Main);
                w.WriteAttributeString("showGridLines", "0");
                w.WriteAttributeString("workbookViewId", "0");
                w.WriteEndElement();
                w.WriteEndElement();
            }

            if (grid.ColumnCount > 0)
            {
                w.WriteStartElement("cols", Main);
                for (int c = 0; c < grid.ColumnCount; c++)
                {
                    double points = grid.Columns[c + 1] - grid.Columns[c];
                    w.WriteStartElement("col", Main);
                    w.WriteAttributeString("min", (c + 1).ToString(CultureInfo.InvariantCulture));
                    w.WriteAttributeString("max", (c + 1).ToString(CultureInfo.InvariantCulture));
                    // Excel sütun genişliği karakter birimi (~7 px), 1 pt = 4/3 px
                    w.WriteAttributeString("width", Math.Max(1, (points * 4 / 3 / 7) + 0.7).ToString("0.##", CultureInfo.InvariantCulture));
                    w.WriteAttributeString("customWidth", "1");
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            var merges = new List<string>();
            w.WriteStartElement("sheetData", Main);
            for (int r = 0; r < grid.Rows.Count; r++)
            {
                DocumentGridRow row = grid.Rows[r];
                w.WriteStartElement("row", Main);
                w.WriteAttributeString("r", (r + 1).ToString(CultureInfo.InvariantCulture));
                w.WriteAttributeString("ht", Math.Max(12, row.Height).ToString("0.##", CultureInfo.InvariantCulture));
                w.WriteAttributeString("customHeight", "1");
                foreach (DocumentGridCell cell in row.Cells.OrderBy(c => c.Column))
                {
                    string reference = Reference(r, cell.Column);
                    string text = DocumentGrid.Text(cell);
                    if (hyperlinks is not null && cell.Source.Link is { Length: > 0 } link && !link.StartsWith('#') && !ReportDocumentExporter.IsViewerOnly(link) && !link.StartsWith("report:", StringComparison.Ordinal))
                    {
                        hyperlinks.Add(link);
                        linkCells.Add((reference, hyperlinks.Count));
                    }

                    bool number = DocumentGrid.TryNumber(text, culture, out decimal value, out int decimals, out bool percent);
                    // Tarih biçimi (d / y var, # / 0 yok) verilmişse Excel tarihi (seri gün sayısı) olarak yazılır.
                    if (cell.Source.XlsxFormat is { Length: > 0 } cellFormat && cellFormat.IndexOfAny(['d', 'D', 'y', 'Y']) >= 0 && cellFormat.IndexOfAny(['#', '0']) < 0
                        && DateTime.TryParse(text, culture, DateTimeStyles.AllowWhiteSpaces, out DateTime when))
                    {
                        number = true;
                        value = (decimal)when.ToOADate();
                        decimals = 0;
                        percent = false;
                    }

                    int style = styles.Index(cell.Source, number ? (decimals, percent) : null);
                    w.WriteStartElement("c", Main);
                    w.WriteAttributeString("r", reference);
                    w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
                    if (number)
                    {
                        w.WriteElementString("v", Main, value.ToString("0.############################", CultureInfo.InvariantCulture));
                    }
                    else if (text.Length > 0)
                    {
                        w.WriteAttributeString("t", "inlineStr");
                        w.WriteStartElement("is", Main);
                        w.WriteStartElement("t", Main);
                        w.WriteAttributeString("xml", "space", null, "preserve");
                        w.WriteString(Clean(text));
                        w.WriteEndElement();
                        w.WriteEndElement();
                    }

                    w.WriteEndElement();
                    for (int extra = 1; extra < cell.Span; extra++)
                    {
                        w.WriteStartElement("c", Main);
                        w.WriteAttributeString("r", Reference(r, cell.Column + extra));
                        w.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
                        w.WriteEndElement();
                    }

                    if (cell.Span > 1)
                        merges.Add($"{reference}:{Reference(r, cell.Column + cell.Span - 1)}");
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
            if (merges.Count > 0)
            {
                w.WriteStartElement("mergeCells", Main);
                w.WriteAttributeString("count", merges.Count.ToString(CultureInfo.InvariantCulture));
                foreach (string merge in merges)
                {
                    w.WriteStartElement("mergeCell", Main);
                    w.WriteAttributeString("ref", merge);
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            if (linkCells.Count > 0)
            {
                w.WriteStartElement("hyperlinks", Main);
                foreach ((string reference, int index) in linkCells)
                {
                    w.WriteStartElement("hyperlink", Main);
                    w.WriteAttributeString("ref", reference);
                    w.WriteAttributeString("id", Relationships, $"rIdLink{index}");
                    w.WriteEndElement();
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
        });
    }

    /// <summary>
    /// CSV (UTF-8, BOM'lu): ayırıcı kültürün liste ayırıcısı (tr-TR'de <c>;</c>), metinler olduğu gibi (biçimli). Birleşik hücre
    /// ilk sütununa yazılır.
    /// </summary>
    /// <param name="document">Belge.</param>
    /// <param name="separator">Ayırıcı (<c>\t</c> sekme); boşsa kültürün liste ayırıcısı.</param>
    /// <param name="bom">UTF-8 BOM yazılır.</param>
    public static byte[] ToCsv(PrintedDocument document, string? separator = null, bool bom = true)
    {
        ArgumentNullException.ThrowIfNull(document);
        DocumentGrid grid = DocumentGrid.From(document);
        string delimiter = separator == "\\t" ? "\t" : separator ?? CultureOf(document).TextInfo.ListSeparator;
        if (string.IsNullOrEmpty(delimiter))
            delimiter = ",";
        var csv = new StringBuilder();
        foreach (DocumentGridRow row in grid.Rows)
        {
            var cells = new string[grid.ColumnCount];
            foreach (DocumentGridCell cell in row.Cells)
            {
                if (cell.Column < cells.Length)
                    cells[cell.Column] = DocumentGrid.Text(cell);
            }

            csv.AppendJoin(delimiter, cells.Select(c => Quote(c ?? string.Empty, delimiter))).Append("\r\n");
        }

        byte[] text = Encoding.UTF8.GetBytes(csv.ToString());
        return bom ? [.. Encoding.UTF8.GetPreamble(), .. text] : text;
    }

    /// <summary>Tırnak, ayırıcı ya da satır sonu varsa tırnak içinde; formül gibi başlayan metin (=, +, -, @) tek tırnakla (CSV enjeksiyonu).</summary>
    private static string Quote(string value, string delimiter)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '@' or '\t' or '\r' || (value.Length > 1 && value[0] == '-' && !char.IsDigit(value[1])))
            value = "'" + value;
        bool quote = value.Contains('"', StringComparison.Ordinal) || value.Contains(delimiter, StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal);
        return quote ? "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"" : value;
    }

    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relationships = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    private static CultureInfo CultureOf(PrintedDocument document) =>
        string.IsNullOrEmpty(document.Culture) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(document.Culture);

    internal static string Reference(int row, int column)
    {
        var name = new StringBuilder();
        for (int c = column + 1; c > 0; c = (c - 1) / 26)
            name.Insert(0, (char)('A' + ((c - 1) % 26)));
        return name.Append((row + 1).ToString(CultureInfo.InvariantCulture)).ToString();
    }

    /// <summary>Sayfa adı: en çok 31 karakter, <c>[]:*?/\</c> yok.</summary>
    private static string SheetName(string? title)
    {
        string name = new((title ?? "Rapor").Where(c => c is not ('[' or ']' or ':' or '*' or '?' or '/' or '\\')).ToArray());
        name = name.Trim();
        if (name.Length > 31)
            name = name[..31];
        return name.Length == 0 ? "Rapor" : name;
    }

    /// <summary>XML'de geçersiz denetim karakterleri atılır.</summary>
    private static string Clean(string text) => new(text.Where(c => c is '\t' or '\n' or '\r' || c >= ' ').ToArray());

    private static string Xml(Action<XmlWriter> write)
    {
        var builder = new StringBuilder();
        using (var writer = XmlWriter.Create(builder, new XmlWriterSettings { Encoding = Encoding.UTF8, OmitXmlDeclaration = false }))
        {
            writer.WriteStartDocument(standalone: true);
            write(writer);
            writer.WriteEndDocument();
        }

        // StringBuilder UTF-16 bildirir; dosya UTF-8 yazılıyor.
        return builder.ToString().Replace("encoding=\"utf-16\"", "encoding=\"UTF-8\"", StringComparison.Ordinal);
    }

    private static void Add(ZipArchive zip, string path, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        byte[] bytes = new UTF8Encoding(false).GetBytes(content);
        stream.Write(bytes);
    }

    /// <summary>Hücre biçimleri: yazı tipi, dolgu, kenarlık ve sayı biçimi birleşimleri (cellXfs).</summary>
    private sealed class Styles
    {
        private readonly List<string> _fonts = ["<font><sz val=\"10\"/><name val=\"Calibri\"/></font>"];
        private readonly List<string> _fills = ["<fill><patternFill patternType=\"none\"/></fill>", "<fill><patternFill patternType=\"gray125\"/></fill>"];
        private readonly List<string> _borders = ["<border><left/><right/><top/><bottom/><diagonal/></border>"];
        private readonly List<(int Id, string Code)> _formats = [];
        private readonly List<string> _xfs = ["<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>"];

        public int Index(PrintedText text, (int Decimals, bool Percent)? number)
        {
            string color = Argb(text.Color);
            int font = Add(_fonts, $"<font>{(text.Bold ? "<b/>" : string.Empty)}{(text.Italic ? "<i/>" : string.Empty)}<sz val=\"{text.FontSize.ToString("0.#", CultureInfo.InvariantCulture)}\"/><color rgb=\"{color}\"/><name val=\"{Escape(text.FontFamily ?? "Calibri")}\"/></font>");
            int fill = text.Background is null ? 0 : Add(_fills, $"<fill><patternFill patternType=\"solid\"><fgColor rgb=\"{Argb(text.Background)}\"/><bgColor indexed=\"64\"/></patternFill></fill>");
            int borderId = text.BorderWidth > 0 ? Add(_borders, Border(text)) : 0;
            int format = 0;
            if (number is { } n)
            {
                string code = text.XlsxFormat is { Length: > 0 } custom
                    ? custom
                    : (n.Decimals > 0 ? "#,##0." + new string('0', Math.Min(n.Decimals, 10)) : "#,##0") + (n.Percent ? "%" : string.Empty);
                int existing = _formats.FindIndex(f => f.Code == code);
                if (existing < 0)
                {
                    _formats.Add((164 + _formats.Count, code));
                    existing = _formats.Count - 1;
                }

                format = _formats[existing].Id;
            }

            string horizontal = text.Align switch
            {
                TextAlign.Center => "center",
                TextAlign.Right => "right",
                _ => number is null ? "left" : "general",
            };
            string vertical = text.VerticalAlign switch
            {
                VerticalAlign.Middle => "center",
                VerticalAlign.Bottom => "bottom",
                _ => "top",
            };
            return Add(_xfs, $"<xf numFmtId=\"{format}\" fontId=\"{font}\" fillId=\"{fill}\" borderId=\"{borderId}\" xfId=\"0\" applyNumberFormat=\"1\" applyFont=\"1\" applyFill=\"1\" applyBorder=\"1\" applyAlignment=\"1\"><alignment horizontal=\"{horizontal}\" vertical=\"{vertical}\" wrapText=\"1\"/></xf>");
        }

        private static string Border(PrintedText text)
        {
            string color = Argb(text.BorderColor);
            string Side(string name, bool on) => on ? $"<{name} style=\"thin\"><color rgb=\"{color}\"/></{name}>" : $"<{name}/>";
            return $"<border>{Side("left", text.BorderLeft)}{Side("right", text.BorderRight)}{Side("top", text.BorderTop)}{Side("bottom", text.BorderBottom)}<diagonal/></border>";
        }

        public string Xml()
        {
            var xml = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><styleSheet xmlns=\"" + Main + "\">");
            if (_formats.Count > 0)
            {
                xml.Append(CultureInfo.InvariantCulture, $"<numFmts count=\"{_formats.Count}\">");
                foreach ((int id, string code) in _formats)
                    xml.Append(CultureInfo.InvariantCulture, $"<numFmt numFmtId=\"{id}\" formatCode=\"{Escape(code)}\"/>");
                xml.Append("</numFmts>");
            }

            Section(xml, "fonts", _fonts);
            Section(xml, "fills", _fills);
            Section(xml, "borders", _borders);
            xml.Append("<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>");
            Section(xml, "cellXfs", _xfs);
            xml.Append("<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>");
            return xml.Append("</styleSheet>").ToString();
        }

        private static void Section(StringBuilder xml, string name, List<string> items)
        {
            xml.Append(CultureInfo.InvariantCulture, $"<{name} count=\"{items.Count}\">");
            foreach (string item in items)
                xml.Append(item);
            xml.Append(CultureInfo.InvariantCulture, $"</{name}>");
        }

        private static int Add(List<string> list, string item)
        {
            int index = list.IndexOf(item);
            if (index >= 0)
                return index;
            list.Add(item);
            return list.Count - 1;
        }

        private static string Argb(string? color)
        {
            (double r, double g, double b) = TextLayout.Rgb(color);
            return $"FF{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}";
        }

        private static string Escape(string text) => System.Security.SecurityElement.Escape(text) ?? string.Empty;
    }
}
