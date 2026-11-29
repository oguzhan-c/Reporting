// Output/ReportDocumentText.cs: Sayfalanmış belgeden düz metin, RTF (konumlu çerçeveler ve şekiller) ve MHT (tek dosyalık HTML arşivi).
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace CanFx.Reporting.Documents;

/// <summary>Düz metin, RTF ve MHT çıktıları (dış paket yok).</summary>
public static partial class ReportDocumentTextFormats
{
    // ------------------------------------------------------------------ düz metin

    /// <summary>
    /// Düz metin: her sayfanın metinleri satırlara (üst konum) ve sütunlara (sol konum, sabit karakter genişliği) yerleştirilir;
    /// sayfalar form besleme (<c>\f</c>) ile ayrılır. Çizgi, kutu ve görüntüler alınmaz.
    /// </summary>
    /// <param name="document">Belge.</param>
    /// <param name="characterWidth">Bir karakterin genişliği (pt; varsayılan 5.4, 9 pt Helvetica ortalaması).</param>
    public static string ToText(PrintedDocument document, double characterWidth = 5.4)
    {
        ArgumentNullException.ThrowIfNull(document);
        characterWidth = Math.Max(1, characterWidth);
        var output = new StringBuilder();
        for (int p = 0; p < document.Pages.Count; p++)
        {
            if (p > 0)
                output.Append('\f');
            var lines = new List<(double Y, double X, string Text)>();
            foreach (PrintedText text in document.Pages[p].Elements.OfType<PrintedText>())
            {
                double top = text.Y + text.Padding;
                for (int i = 0; i < text.Lines.Count; i++)
                {
                    string line = text.Lines[i].Replace('\t', ' ');
                    if (line.Trim().Length == 0)
                        continue;
                    double width = line.Length * characterWidth;
                    double x = text.Align switch
                    {
                        TextAlign.Right => text.X + text.Width - text.Padding - width,
                        TextAlign.Center => text.X + ((text.Width - width) / 2),
                        _ => text.X + text.Padding,
                    };
                    lines.Add((top + (i * Math.Max(1, text.LineHeight)), Math.Max(0, x), line));
                }
            }

            double left = lines.Count > 0 ? lines.Min(l => l.X) : 0;
            foreach (IGrouping<double, (double Y, double X, string Text)> row in Rows(lines))
            {
                var builder = new StringBuilder();
                foreach ((_, double x, string text) in row.OrderBy(l => l.X))
                {
                    int column = (int)Math.Round((x - left) / characterWidth);
                    if (builder.Length > 0 && column <= builder.Length)
                        column = builder.Length + 1; // üst üste binmesin: en az bir boşluk
                    builder.Append(' ', Math.Max(0, column - builder.Length)).Append(text);
                }

                output.Append(builder.ToString().TrimEnd()).Append('\n');
            }
        }

        return output.ToString();
    }

    /// <summary>Aynı satırdakiler (üst konumu 3 pt'den yakın) bir arada, yukarıdan aşağı.</summary>
    private static IEnumerable<IGrouping<double, (double Y, double X, string Text)>> Rows(List<(double Y, double X, string Text)> lines)
    {
        double? current = null;
        var keyed = new List<(double Key, (double Y, double X, string Text) Line)>();
        foreach ((double Y, double X, string Text) line in lines.OrderBy(l => l.Y))
        {
            if (current is null || line.Y - current.Value > 3)
                current = line.Y;
            keyed.Add((current.Value, line));
        }

        return keyed.GroupBy(k => k.Key, k => k.Line);
    }

    // ------------------------------------------------------------------ RTF

    /// <summary>
    /// RTF: her sayfa ayrı (sayfa sonu), metinler sayfaya göre konumlu çerçeveler (yazı tipi, boyut, kalın / eğik / altı çizili,
    /// renk, hiza, arka plan, kenarlık), çizgi ve kutular şekil, PNG / JPEG görüntüler resim. Word, LibreOffice ve WordPad açar.
    /// </summary>
    public static byte[] ToRtf(PrintedDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var colors = new List<string> { "#000000" };
        int Color(string? hex)
        {
            string value = hex is { Length: 7 } && hex[0] == '#' ? hex.ToUpperInvariant() : "#000000";
            int index = colors.IndexOf(value);
            if (index < 0)
            {
                colors.Add(value);
                index = colors.Count - 1;
            }

            return index + 1; // \cf0 otomatik renk
        }

        var fonts = new List<string> { "Helvetica" };
        int Font(string? family)
        {
            string name = string.IsNullOrWhiteSpace(family) ? "Helvetica" : family;
            int index = fonts.FindIndex(f => string.Equals(f, name, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                fonts.Add(name);
                index = fonts.Count - 1;
            }

            return index;
        }

        static long Twips(double points) => (long)Math.Round(points * 20);
        static long Emu(double points) => (long)Math.Round(points * 12700);

        var body = new StringBuilder();
        for (int p = 0; p < document.Pages.Count; p++)
        {
            if (p > 0)
                body.Append("\\page\n");
            body.Append("\\pard\\plain\\fs2\\par\n"); // sayfanın çapası
            foreach (PrintedElement element in document.Pages[p].Elements)
            {
                switch (element)
                {
                    case PrintedText text:
                    {
                        body.Append(CultureInfo.InvariantCulture, $"{{\\pard\\plain\\pvpg\\phpg\\posx{Twips(text.X)}\\posy{Twips(text.Y)}\\absw{Math.Max(1, Twips(text.Width))}\\absh-{Math.Max(1, Twips(text.Height))}\\nowrap");
                        body.Append(text.Align switch { TextAlign.Center => "\\qc", TextAlign.Right => "\\qr", _ => "\\ql" });
                        if (text.Padding > 0)
                            body.Append(CultureInfo.InvariantCulture, $"\\li{Twips(text.Padding)}\\ri{Twips(text.Padding)}");
                        if (text.LineHeight > 0)
                            body.Append(CultureInfo.InvariantCulture, $"\\sl-{Twips(text.LineHeight)}\\slmult0");
                        if (text.Background is { } background)
                            body.Append(CultureInfo.InvariantCulture, $"\\cbpat{Color(background)}\\shading10000");
                        if (text.BorderWidth > 0)
                        {
                            string border = string.Create(CultureInfo.InvariantCulture, $"\\brdrs\\brdrw{Math.Max(1, Twips(text.BorderWidth))}\\brdrcf{Color(text.BorderColor)}");
                            if (text.BorderTop)
                                body.Append("\\brdrt").Append(border);
                            if (text.BorderBottom)
                                body.Append("\\brdrb").Append(border);
                            if (text.BorderLeft)
                                body.Append("\\brdrl").Append(border);
                            if (text.BorderRight)
                                body.Append("\\brdrr").Append(border);
                        }

                        body.Append(CultureInfo.InvariantCulture, $"\\f{Font(text.FontFamily)}\\fs{(int)Math.Round(text.FontSize * 2)}\\cf{Color(text.Color)}");
                        if (text.Bold)
                            body.Append("\\b");
                        if (text.Italic)
                            body.Append("\\i");
                        if (text.Underline)
                            body.Append("\\ul");
                        if (text.Strikeout)
                            body.Append("\\strike");
                        body.Append(' ');
                        for (int i = 0; i < text.Lines.Count; i++)
                        {
                            if (i > 0)
                                body.Append("\\line ");
                            Escape(body, BidiText.Visual(text.Lines[i]));
                        }

                        body.Append("\\par}\n");
                        break;
                    }

                    case PrintedImage image when image.Data.Length > 0 && (image.ContentType is "image/png" or "image/jpeg"):
                    {
                        // Kutuya kesilmez: çizim dikdörtgeni kadar.
                        body.Append(CultureInfo.InvariantCulture, $"{{\\pard\\plain\\pvpg\\phpg\\posx{Twips(image.X + image.ImageX)}\\posy{Twips(image.Y + image.ImageY)}\\absw{Math.Max(1, Twips(image.ImageWidth))}\\absh-{Math.Max(1, Twips(image.ImageHeight))}\\nowrap ");
                        body.Append(CultureInfo.InvariantCulture, $"{{\\pict{(image.ContentType == "image/png" ? "\\pngblip" : "\\jpegblip")}\\picw{image.PixelWidth}\\pich{image.PixelHeight}\\picwgoal{Twips(image.ImageWidth)}\\pichgoal{Twips(image.ImageHeight)}\n");
                        body.Append(Convert.ToHexString(image.Data)).Append("}\\par}\n");
                        break;
                    }

                    case PrintedLine line:
                        Shape(body, 20, line.X, line.Y, line.X + line.Width, line.Y + line.Height, line.Color, null, line.Thickness, flipY: line.Height < 0, flipX: line.Width < 0);
                        break;

                    case PrintedRectangle rectangle when rectangle.Fill is not null || (rectangle.BorderWidth > 0 && rectangle.BorderColor is not null):
                        Shape(body, 1, rectangle.X, rectangle.Y, rectangle.X + rectangle.Width, rectangle.Y + rectangle.Height,
                            rectangle.BorderWidth > 0 ? rectangle.BorderColor : null, rectangle.Fill, rectangle.BorderWidth, flipY: false, flipX: false);
                        break;
                }
            }
        }

        // Şekil: tür (1 dikdörtgen, 20 çizgi), sayfaya göre konum; renkler BGR tamsayı.
        static void Shape(StringBuilder body, int type, double x1, double y1, double x2, double y2, string? stroke, string? fill, double width, bool flipY, bool flipX)
        {
            (double left, double right) = (Math.Min(x1, x2), Math.Max(x1, x2));
            (double top, double bottom) = (Math.Min(y1, y2), Math.Max(y1, y2));
            body.Append(CultureInfo.InvariantCulture, $"{{\\shp{{\\*\\shpinst\\shpleft{Twips(left)}\\shptop{Twips(top)}\\shpright{Twips(right)}\\shpbottom{Twips(bottom)}\\shpbxpage\\shpbypage\\shpwr3\\shpz0");
            Property(body, "shapeType", type.ToString(CultureInfo.InvariantCulture));
            Property(body, "fFlipH", flipX ? "1" : "0");
            Property(body, "fFlipV", flipY ? "1" : "0");
            Property(body, "fLine", stroke is null ? "0" : "1");
            if (stroke is not null)
            {
                Property(body, "lineColor", Bgr(stroke));
                Property(body, "lineWidth", Emu(Math.Max(0.25, width)).ToString(CultureInfo.InvariantCulture));
            }

            Property(body, "fFilled", fill is null ? "0" : "1");
            if (fill is not null)
                Property(body, "fillColor", Bgr(fill));
            body.Append("}}\n");
        }

        static void Property(StringBuilder body, string name, string value) => body.Append("{\\sp{\\sn ").Append(name).Append("}{\\sv ").Append(value).Append("}}");

        static string Bgr(string hex)
        {
            (double r, double g, double b) = TextLayout.Rgb(hex);
            return ((int)Math.Round(r * 255) | ((int)Math.Round(g * 255) << 8) | ((int)Math.Round(b * 255) << 16)).ToString(CultureInfo.InvariantCulture);
        }

        var rtf = new StringBuilder("{\\rtf1\\ansi\\ansicpg1252\\deff0\\uc1\n{\\fonttbl");
        for (int i = 0; i < fonts.Count; i++)
        {
            rtf.Append(CultureInfo.InvariantCulture, $"{{\\f{i}\\fswiss ");
            Escape(rtf, fonts[i]);
            rtf.Append(";}");
        }

        rtf.Append("}\n{\\colortbl;");
        foreach (string color in colors)
        {
            (double r, double g, double b) = TextLayout.Rgb(color);
            rtf.Append(CultureInfo.InvariantCulture, $"\\red{(int)Math.Round(r * 255)}\\green{(int)Math.Round(g * 255)}\\blue{(int)Math.Round(b * 255)};");
        }

        rtf.Append("}\n{\\info{\\title ");
        Escape(rtf, document.Title ?? string.Empty);
        rtf.Append("}}\n");
        rtf.Append(CultureInfo.InvariantCulture, $"\\paperw{Twips(document.PageWidth)}\\paperh{Twips(document.PageHeight)}\\margl0\\margr0\\margt0\\margb0\\sectd\\pgwsxn{Twips(document.PageWidth)}\\pghsxn{Twips(document.PageHeight)}\\marglsxn0\\margrsxn0\\margtsxn0\\margbsxn0\n");
        rtf.Append(body).Append('}');
        return Encoding.ASCII.GetBytes(rtf.ToString()); // ASCII dışı karakterler \uN ile
    }

    /// <summary>RTF metni: \ { } kaçışlı, ASCII dışı \uN? (yedek karakter ?).</summary>
    private static void Escape(StringBuilder rtf, string text)
    {
        foreach (char c in text)
        {
            if (c is '\\' or '{' or '}')
                rtf.Append('\\').Append(c);
            else if (c == '\t')
                rtf.Append("\\tab ");
            else if (c is '\r' or '\n')
                rtf.Append("\\line ");
            else if (c < 0x80)
                rtf.Append(c);
            else
                rtf.Append(CultureInfo.InvariantCulture, $"\\u{(short)c}?");
        }
    }

    // ------------------------------------------------------------------ MHT

    /// <summary>
    /// MHT (MHTML, tek dosyalık web arşivi): HTML çıktısı ve gömülü görüntü / yazı tipleri ayrı MIME parçaları olarak
    /// (<c>multipart/related</c>). Tarayıcılar, Word ve Outlook açar.
    /// </summary>
    /// <param name="html">HTML çıktısı (<see cref="ReportDocumentExporter.ToHtml"/>).</param>
    /// <param name="title">Belgenin başlığı (konu satırı).</param>
    public static byte[] ToMht(string html, string? title = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        string boundary = "----=_CanFx_" + Guid.NewGuid().ToString("N");
        var parts = new List<(string Location, string ContentType, string Base64)>();
        var known = new Dictionary<string, string>(StringComparer.Ordinal);
        string page = DataUri().Replace(html, match =>
        {
            string type = match.Groups["type"].Value, data = match.Groups["data"].Value;
            if (!known.TryGetValue(data, out string? location))
            {
                string extension = type switch
                {
                    "image/png" => "png",
                    "image/jpeg" => "jpg",
                    "image/gif" => "gif",
                    "image/bmp" => "bmp",
                    "image/svg+xml" => "svg",
                    "font/ttf" => "ttf",
                    _ => "bin",
                };
                location = string.Create(CultureInfo.InvariantCulture, $"part{parts.Count + 1}.{extension}");
                parts.Add((location, type, data));
                known[data] = location;
            }

            return location;
        });

        var mime = new StringBuilder();
        mime.Append("From: <CanFx.Reporting>\r\n");
        mime.Append("Subject: ").Append(MimeHeader(title ?? "Rapor")).Append("\r\n");
        mime.Append("MIME-Version: 1.0\r\n");
        mime.Append("Content-Type: multipart/related; type=\"text/html\"; boundary=\"").Append(boundary).Append("\"\r\n\r\n");
        mime.Append("This is a multi-part message in MIME format.\r\n\r\n");
        mime.Append("--").Append(boundary).Append("\r\n");
        mime.Append("Content-Type: text/html; charset=\"utf-8\"\r\nContent-Transfer-Encoding: base64\r\nContent-Location: report.html\r\n\r\n");
        Lines(mime, Convert.ToBase64String(Encoding.UTF8.GetBytes(page)));
        foreach ((string location, string type, string data) in parts)
        {
            mime.Append("--").Append(boundary).Append("\r\n");
            mime.Append("Content-Type: ").Append(type).Append("\r\nContent-Transfer-Encoding: base64\r\nContent-Location: ").Append(location).Append("\r\n\r\n");
            Lines(mime, data);
        }

        mime.Append("--").Append(boundary).Append("--\r\n");
        return Encoding.ASCII.GetBytes(mime.ToString());

        static void Lines(StringBuilder mime, string base64)
        {
            for (int i = 0; i < base64.Length; i += 76)
                mime.Append(base64, i, Math.Min(76, base64.Length - i)).Append("\r\n");
        }
    }

    /// <summary>Başlık alanı: ASCII değilse RFC 2047 (UTF-8, base64).</summary>
    private static string MimeHeader(string value)
    {
        string clean = value.Replace("\r", " ", StringComparison.Ordinal).Replace("\n", " ", StringComparison.Ordinal);
        return clean.All(c => c is >= ' ' and < (char)0x7F) ? clean : "=?utf-8?B?" + Convert.ToBase64String(Encoding.UTF8.GetBytes(clean)) + "?=";
    }

    [GeneratedRegex(@"data:(?<type>[a-z]+/[a-z0-9.+-]+);base64,(?<data>[A-Za-z0-9+/=]+)")]
    private static partial Regex DataUri();
}
