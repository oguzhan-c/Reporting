// Output/ReportDocumentWord.cs: Sayfalanmış belgeden Word (DOCX): her sayfa bir bölüm, öğeler sayfaya göre konumlu çizimler.
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Word (Office Open XML) dosyası, sayfa sayfa (DevExpress'teki SingleFilePageByPage): her sayfa ayrı bölüm (kenar boşluğu
/// yok), metinler sayfaya göre konumlu metin kutuları, çizgi / dikdörtgen / grafik yolları şekil, görüntüler resim. Bağlantılar
/// ve çapalar (Word yer imi) korunur; ayrıntı raporu bağlantısı alınmaz.
/// </summary>
public static class ReportDocumentWord
{
    private const double Emu = 12700; // 1 pt
    private const string Namespaces =
        "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\" "
        + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:wp=\"http://schemas.openxmlformats.org/drawingml/2006/wordprocessingDrawing\" "
        + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" "
        + "xmlns:pic=\"http://schemas.openxmlformats.org/drawingml/2006/picture\" "
        + "xmlns:wps=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\" "
        + "xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" "
        + "xmlns:wp14=\"http://schemas.microsoft.com/office/word/2010/wordprocessingDrawing\" mc:Ignorable=\"wp14\"";

    /// <summary>Belgeyi DOCX'e çevirir.</summary>
    /// <param name="document">Belge.</param>
    /// <param name="author">Yazar (belge bilgisi).</param>
    public static byte[] ToDocx(PrintedDocument document, string? author = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var writer = new Writer(document);
        string body = writer.Body();

        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            var types = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">")
                .Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/>");
            foreach (string extension in writer.Media.Select(m => m.Extension).Distinct(StringComparer.Ordinal))
                types.Append("<Default Extension=\"").Append(extension).Append("\" ContentType=\"image/").Append(extension).Append("\"/>");
            types.Append("<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>")
                .Append("<Override PartName=\"/word/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.styles+xml\"/>")
                .Append("<Override PartName=\"/docProps/core.xml\" ContentType=\"application/vnd.openxmlformats-package.core-properties+xml\"/></Types>");
            Add(zip, "[Content_Types].xml", types.ToString());
            Add(zip, "_rels/.rels", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/><Relationship Id=\"rId2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"docProps/core.xml\"/></Relationships>");

            var rels = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">")
                .Append("<Relationship Id=\"rIdStyles\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
            foreach ((string id, string extension, byte[] _, int index) in writer.Media)
                rels.Append("<Relationship Id=\"").Append(id).Append(CultureInfo.InvariantCulture, $"\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/image\" Target=\"media/image{index}.{extension}\"/>");
            foreach ((string id, string url) in writer.Links)
                rels.Append("<Relationship Id=\"").Append(id).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink\" Target=\"").Append(Xml(url)).Append("\" TargetMode=\"External\"/>");
            Add(zip, "word/_rels/document.xml.rels", rels.Append("</Relationships>").ToString());
            Add(zip, "word/document.xml", $"<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:document {Namespaces}><w:body>{body}</w:body></w:document>");
            Add(zip, "word/styles.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><w:styles xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"><w:docDefaults><w:rPrDefault><w:rPr><w:rFonts w:ascii=\"Arial\" w:hAnsi=\"Arial\" w:cs=\"Arial\"/><w:sz w:val=\"18\"/></w:rPr></w:rPrDefault><w:pPrDefault><w:pPr><w:spacing w:before=\"0\" w:after=\"0\"/></w:pPr></w:pPrDefault></w:docDefaults></w:styles>");
            Add(zip, "docProps/core.xml", "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?><cp:coreProperties xmlns:cp=\"http://schemas.openxmlformats.org/package/2006/metadata/core-properties\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\">"
                + $"<dc:title>{Xml(document.Title ?? string.Empty)}</dc:title>{(string.IsNullOrWhiteSpace(author) ? string.Empty : $"<dc:creator>{Xml(author)}</dc:creator>")}"
                + (string.IsNullOrEmpty(document.Culture) ? string.Empty : $"<dc:language>{Xml(document.Culture)}</dc:language>") + "</cp:coreProperties>");
            foreach ((string _, string extension, byte[] data, int index) in writer.Media)
            {
                ZipArchiveEntry entry = zip.CreateEntry($"word/media/image{index}.{extension}", CompressionLevel.NoCompression);
                using Stream stream = entry.Open();
                stream.Write(data);
            }
        }

        return output.ToArray();
    }

    private sealed class Writer(PrintedDocument document)
    {
        private int _shape; // docPr kimliği ve z sırası
        private int _bookmark;
        private readonly Dictionary<string, string> _anchors = new(StringComparer.Ordinal);

        public List<(string Id, string Extension, byte[] Data, int Index)> Media { get; } = [];

        public List<(string Id, string Url)> Links { get; } = [];

        public string Body()
        {
            var body = new StringBuilder();
            string section = Section();
            for (int i = 0; i < document.Pages.Count; i++)
            {
                body.Append("<w:p><w:pPr><w:spacing w:before=\"0\" w:after=\"0\" w:line=\"20\" w:lineRule=\"exact\"/>");
                if (i < document.Pages.Count - 1)
                    body.Append(section);
                body.Append("</w:pPr>");
                foreach (PrintedElement element in document.Pages[i].Elements)
                    Element(body, element);
                body.Append("</w:p>");
            }

            return body.Append(section).ToString();
        }

        /// <summary>Bölüm: sayfa boyutu (twip), kenar boşluğu yok.</summary>
        private string Section() =>
            $"<w:sectPr><w:pgSz w:w=\"{Twip(document.PageWidth)}\" w:h=\"{Twip(document.PageHeight)}\"{(document.PageWidth > document.PageHeight ? " w:orient=\"landscape\"" : string.Empty)}/>"
            + "<w:pgMar w:top=\"0\" w:right=\"0\" w:bottom=\"0\" w:left=\"0\" w:header=\"0\" w:footer=\"0\" w:gutter=\"0\"/></w:sectPr>";

        private void Element(StringBuilder body, PrintedElement element)
        {
            switch (element)
            {
                case PrintedText text:
                    Text(body, text);
                    break;
                case PrintedRectangle rectangle:
                    Shape(body, rectangle.X, rectangle.Y, rectangle.Width, rectangle.Height, "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", rectangle.Fill, rectangle.BorderWidth > 0 ? rectangle.BorderColor : null, rectangle.BorderWidth, dash: rectangle.Dash);
                    break;
                case PrintedLine line:
                {
                    // Çizgi: kutu sol üstten; ters yönler çevirme (flipH / flipV) ile.
                    double x = Math.Min(line.X, line.X + line.Width), y = Math.Min(line.Y, line.Y + line.Height);
                    string flip = (line.Width < 0 ? " flipH=\"1\"" : string.Empty) + (line.Height < 0 ? " flipV=\"1\"" : string.Empty);
                    Shape(body, x, y, Math.Abs(line.Width), Math.Abs(line.Height), "<a:prstGeom prst=\"line\"><a:avLst/></a:prstGeom>", null, line.Color, line.Thickness, flip, dash: line.Dash);
                    break;
                }

                case PrintedPath path when path.Points.Count > 1:
                {
                    long w = Math.Max(1, E(path.Width)), h = Math.Max(1, E(path.Height));
                    var geometry = new StringBuilder($"<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst/><a:rect l=\"0\" t=\"0\" r=\"r\" b=\"b\"/><a:pathLst><a:path w=\"{w}\" h=\"{h}\">");
                    for (int i = 0; i < path.Points.Count; i++)
                    {
                        geometry.Append(i == 0 ? "<a:moveTo>" : "<a:lnTo>")
                            .Append(CultureInfo.InvariantCulture, $"<a:pt x=\"{E(path.Points[i].X)}\" y=\"{E(path.Points[i].Y)}\"/>")
                            .Append(i == 0 ? "</a:moveTo>" : "</a:lnTo>");
                    }

                    if (path.Closed)
                        geometry.Append("<a:close/>");
                    geometry.Append("</a:path></a:pathLst></a:custGeom>");
                    Shape(body, path.X, path.Y, path.Width, path.Height, geometry.ToString(), path.Fill, path.StrokeWidth > 0 ? path.Stroke : null, path.StrokeWidth, dash: path.Dash);
                    break;
                }

                case PrintedImage image when image.Data.Length > 0:
                    Picture(body, image);
                    break;
            }
        }

        private void Text(StringBuilder body, PrintedText text)
        {
            // 90 / 270: kutu yerinde, metin dikey (vert270 / vert); diğer açılar şekil döndürülerek (kutu ortası çevresinde).
            int angle = ((text.Angle % 360) + 360) % 360;
            string vertical = angle switch { 90 => " vert=\"vert270\"", 270 => " vert=\"vert\"", _ => string.Empty };
            int rotation = angle is 0 or 90 or 270 ? 0 : 360 - angle;

            string align = text.Align switch { TextAlign.Center => "center", TextAlign.Right => "right", _ => "left" };
            var content = new StringBuilder();
            string? bookmark = text.Anchor is { Length: > 0 } anchor ? Bookmark(anchor) : null;
            for (int i = 0; i < text.Lines.Count; i++)
            {
                content.Append(CultureInfo.InvariantCulture, $"<w:p><w:pPr><w:spacing w:before=\"0\" w:after=\"0\" w:line=\"{Twip(text.LineHeight)}\" w:lineRule=\"exact\"/><w:jc w:val=\"{align}\"/></w:pPr>");
                if (i == 0 && bookmark is not null)
                    content.Append(CultureInfo.InvariantCulture, $"<w:bookmarkStart w:id=\"{_bookmark}\" w:name=\"{bookmark}\"/>");
                string run = Run(text, text.Lines[i]);
                content.Append(Hyperlink(text.Link) is { } open ? open + run + "</w:hyperlink>" : run);
                if (i == 0 && bookmark is not null)
                    content.Append(CultureInfo.InvariantCulture, $"<w:bookmarkEnd w:id=\"{_bookmark++}\"/>");
                content.Append("</w:p>");
            }

            if (text.Lines.Count == 0)
                content.Append("<w:p/>");

            string anchorV = text.VerticalAlign switch { VerticalAlign.Middle => "ctr", VerticalAlign.Bottom => "b", _ => "t" };
            long inset = E(text.Padding);
            string? all = text.BorderWidth > 0 && text.BorderTop && text.BorderRight && text.BorderBottom && text.BorderLeft ? text.BorderColor : null; // dört kenar: şeklin çizgisi
            string box = $"<wps:txbx><w:txbxContent>{content}</w:txbxContent></wps:txbx><wps:bodyPr rot=\"0\" wrap=\"none\" lIns=\"{inset}\" tIns=\"{inset}\" rIns=\"{inset}\" bIns=\"{inset}\" anchor=\"{anchorV}\"{vertical}><a:noAutofit/></wps:bodyPr>";
            Shape(body, text.X, text.Y, text.Width, text.Height, "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>", text.Background, all, text.BorderWidth, string.Empty, rotation, box, text.BorderDash);

            // Kenarların bir kısmı: ayrı çizgiler.
            if (text.BorderWidth > 0 && all is null)
            {
                void Side(bool on, double x1, double y1, double x2, double y2)
                {
                    if (on)
                        Element(body, new PrintedLine(x1, y1, x2 - x1, y2 - y1) { Color = text.BorderColor, Thickness = text.BorderWidth, Dash = text.BorderDash });
                }

                double r = text.X + text.Width, b = text.Y + text.Height;
                Side(text.BorderTop, text.X, text.Y, r, text.Y);
                Side(text.BorderRight, r, text.Y, r, b);
                Side(text.BorderBottom, text.X, b, r, b);
                Side(text.BorderLeft, text.X, text.Y, text.X, b);
            }
        }

        private static string Run(PrintedText text, string line)
        {
            string family = Xml(string.IsNullOrWhiteSpace(text.FontFamily) ? "Arial" : text.FontFamily);
            var run = new StringBuilder($"<w:r><w:rPr><w:rFonts w:ascii=\"{family}\" w:hAnsi=\"{family}\" w:cs=\"{family}\"/>");
            if (text.Bold)
                run.Append("<w:b/>");
            if (text.Italic)
                run.Append("<w:i/>");
            if (text.Strikeout)
                run.Append("<w:strike/>");
            run.Append("<w:color w:val=\"").Append(Hex(text.Color) ?? "000000").Append("\"/>")
                .Append(CultureInfo.InvariantCulture, $"<w:sz w:val=\"{Math.Max(2, (int)Math.Round(text.FontSize * 2))}\"/>")
                .Append(text.Underline ? "<w:u w:val=\"single\"/>" : string.Empty)
                .Append("</w:rPr>")
                .Append("<w:t xml:space=\"preserve\">").Append(Xml(line)).Append("</w:t></w:r>");
            return run.ToString();
        }

        /// <summary>Bağlantının açılışı: dış adres ilişkiyle, #çapa Word yer imiyle; ayrıntı raporu yok.</summary>
        private string? Hyperlink(string? link)
        {
            if (string.IsNullOrEmpty(link) || link.StartsWith("report:", StringComparison.Ordinal) || ReportDocumentExporter.IsViewerOnly(link))
                return null;
            if (link[0] == '#')
                return $"<w:hyperlink w:anchor=\"{Bookmark(link[1..])}\">";
            string? id = Links.FirstOrDefault(l => l.Url == link).Id;
            if (id is null)
            {
                id = $"rIdLink{Links.Count + 1}";
                Links.Add((id, link));
            }

            return $"<w:hyperlink r:id=\"{id}\">";
        }

        /// <summary>Çapanın Word yer imi adı (harfle başlar, en çok 40 karakter, boşluksuz): sırayla <c>cfx1</c>, <c>cfx2</c>…</summary>
        private string Bookmark(string anchor)
        {
            if (!_anchors.TryGetValue(anchor, out string? name))
                _anchors[anchor] = name = $"cfx{_anchors.Count + 1}";
            return name;
        }

        private void Shape(
            StringBuilder body, double x, double y, double width, double height, string geometry, string? fill, string? stroke, double strokeWidth,
            string flip = "", int rotation = 0, string? textBox = null, LineDash dash = LineDash.Solid)
        {
            int id = ++_shape;
            body.Append(Anchor(id, x, y, width, height))
                .Append("<a:graphic><a:graphicData uri=\"http://schemas.microsoft.com/office/word/2010/wordprocessingShape\"><wps:wsp>")
                .Append(textBox is null ? "<wps:cNvSpPr/>" : "<wps:cNvSpPr txBox=\"1\"/>")
                .Append(CultureInfo.InvariantCulture, $"<wps:spPr><a:xfrm{(rotation != 0 ? $" rot=\"{rotation * 60000}\"" : string.Empty)}{flip}><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{E(width)}\" cy=\"{E(height)}\"/></a:xfrm>")
                .Append(geometry)
                .Append(Hex(fill) is { } fillHex ? $"<a:solidFill><a:srgbClr val=\"{fillHex}\"/></a:solidFill>" : "<a:noFill/>")
                .Append(Hex(stroke) is { } strokeHex
                    ? $"<a:ln w=\"{E(strokeWidth)}\"><a:solidFill><a:srgbClr val=\"{strokeHex}\"/></a:solidFill>{dash switch { LineDash.Dash => "<a:prstDash val=\"dash\"/>", LineDash.Dot => "<a:prstDash val=\"sysDot\"/>", LineDash.DashDot => "<a:prstDash val=\"dashDot\"/>", _ => string.Empty }}</a:ln>"
                    : "<a:ln><a:noFill/></a:ln>")
                .Append("</wps:spPr>")
                .Append(textBox ?? "<wps:bodyPr/>")
                .Append("</wps:wsp></a:graphicData></a:graphic></wp:anchor></w:drawing></w:r>");
        }

        private void Picture(StringBuilder body, PrintedImage image)
        {
            string extension = image.ContentType switch { "image/jpeg" => "jpeg", "image/gif" => "gif", "image/bmp" => "bmp", _ => "png" };
            int index = Media.Count + 1;
            string relation = $"rIdImage{index}";
            Media.Add((relation, extension, image.Data, index));
            int id = ++_shape;
            double x = image.X + image.ImageX, y = image.Y + image.ImageY;
            body.Append(Anchor(id, x, y, image.ImageWidth, image.ImageHeight))
                .Append("<a:graphic><a:graphicData uri=\"http://schemas.openxmlformats.org/drawingml/2006/picture\"><pic:pic>")
                .Append(CultureInfo.InvariantCulture, $"<pic:nvPicPr><pic:cNvPr id=\"{id}\" name=\"image{index}\"/><pic:cNvPicPr/></pic:nvPicPr>")
                .Append("<pic:blipFill><a:blip r:embed=\"").Append(relation).Append("\"/><a:stretch><a:fillRect/></a:stretch></pic:blipFill>")
                .Append(CultureInfo.InvariantCulture, $"<pic:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"{E(image.ImageWidth)}\" cy=\"{E(image.ImageHeight)}\"/></a:xfrm><a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom></pic:spPr>")
                .Append("</pic:pic></a:graphicData></a:graphic></wp:anchor></w:drawing></w:r>");
        }

        /// <summary>Sayfaya göre konumlu, metni itmeyen çizim (z sırası çizim sırası).</summary>
        private static string Anchor(int id, double x, double y, double width, double height) =>
            "<w:r><w:drawing>"
            + $"<wp:anchor distT=\"0\" distB=\"0\" distL=\"0\" distR=\"0\" simplePos=\"0\" relativeHeight=\"{id + 1024}\" behindDoc=\"0\" locked=\"1\" layoutInCell=\"1\" allowOverlap=\"1\">"
            + $"<wp:simplePos x=\"0\" y=\"0\"/><wp:positionH relativeFrom=\"page\"><wp:posOffset>{E(x)}</wp:posOffset></wp:positionH>"
            + $"<wp:positionV relativeFrom=\"page\"><wp:posOffset>{E(y)}</wp:posOffset></wp:positionV>"
            + $"<wp:extent cx=\"{E(width)}\" cy=\"{E(height)}\"/><wp:effectExtent l=\"0\" t=\"0\" r=\"0\" b=\"0\"/><wp:wrapNone/>"
            + $"<wp:docPr id=\"{id}\" name=\"Shape {id}\"/><wp:cNvGraphicFramePr/>";
    }

    private static long E(double points) => (long)Math.Round(points * Emu);

    private static string Twip(double points) => ((long)Math.Round(points * 20)).ToString(CultureInfo.InvariantCulture);

    private static string? Hex(string? color) =>
        color is { Length: 7 } && color[0] == '#' && color.Skip(1).All(char.IsAsciiHexDigit) ? color[1..].ToUpperInvariant() : null;

    private static string Xml(string text) =>
        WebUtility.HtmlEncode(new string(text.Where(c => c is '\t' or '\n' or '\r' || c >= ' ').ToArray()));

    private static void Add(ZipArchive zip, string path, string content)
    {
        ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.Optimal);
        using Stream stream = entry.Open();
        stream.Write(new UTF8Encoding(false).GetBytes(content));
    }
}
