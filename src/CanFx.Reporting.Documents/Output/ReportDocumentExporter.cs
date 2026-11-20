// Output/ReportDocumentExporter.cs: Sayfalanmış belgeden HTML ve PDF.
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using CanFx.Reporting.Export;

namespace CanFx.Reporting.Documents;

/// <summary>Sayfalanmış belgeyi dosyaya çevirir: HTML (önizleme, e-posta) ve PDF.</summary>
public static class ReportDocumentExporter
{
    /// <summary>Tek başına açılabilen HTML sayfası: her sayfa bir kutu, öğeler mutlak konumlu (pt). Yazdırırken sayfa sonları korunur.</summary>
    public static string ToHtml(PrintedDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var html = new StringBuilder();
        html.Append("<!doctype html><html")
            .Append(string.IsNullOrEmpty(document.Culture) ? string.Empty : $" lang=\"{WebUtility.HtmlEncode(document.Culture)}\"")
            .Append("><head><meta charset=\"utf-8\"><title>")
            .Append(WebUtility.HtmlEncode(TitleOf(document)))
            .Append("</title><style>")
            .Append("body{margin:0;background:#e9eaee;font-family:Helvetica,Arial,sans-serif}")
            .Append(".cfx-page{position:relative;overflow:hidden;background:#fff;margin:16pt auto;box-shadow:0 1pt 4pt rgba(0,0,0,.25)}")
            .Append(".cfx-page>div{position:absolute;box-sizing:border-box;overflow:hidden;white-space:pre}")
            .Append("@media print{body{background:#fff}.cfx-page{margin:0;box-shadow:none;page-break-after:always}}")
            .Append("</style></head><body>");

        foreach (PrintedPage page in document.Pages)
        {
            html.Append(CultureInfo.InvariantCulture, $"<div class=\"cfx-page\" data-page=\"{page.Number}\" style=\"width:{N(document.PageWidth)}pt;height:{N(document.PageHeight)}pt\">");
            foreach (PrintedElement element in page.Elements)
                AppendElement(html, element);
            html.Append("</div>");
        }

        return html.Append("</body></html>").ToString();
    }

    private static void AppendElement(StringBuilder html, PrintedElement element)
    {
        string box = $"left:{N(element.X)}pt;top:{N(element.Y)}pt;width:{N(element.Width)}pt;height:{N(element.Height)}pt";
        switch (element)
        {
            case PrintedText text:
                var style = new StringBuilder(box);
                style.Append(CultureInfo.InvariantCulture, $";font-size:{N(text.FontSize)}pt;line-height:{N(text.LineHeight)}pt;padding:{N(text.Padding)}pt;color:{Color(text.Color)}");
                if (text.Bold)
                    style.Append(";font-weight:bold");
                if (text.Italic)
                    style.Append(";font-style:italic");
                if (text.Background is { } background)
                    style.Append(";background:").Append(Color(background));
                style.Append(";text-align:").Append(text.Align.ToString().ToLowerInvariant());
                if (text.VerticalAlign != VerticalAlign.Top)
                {
                    style.Append(";display:flex;flex-direction:column;justify-content:")
                        .Append(text.VerticalAlign == VerticalAlign.Middle ? "center" : "flex-end");
                }

                string border = $"{N(text.BorderWidth)}pt solid {Color(text.BorderColor)}";
                if (text.BorderTop)
                    style.Append(";border-top:").Append(border);
                if (text.BorderRight)
                    style.Append(";border-right:").Append(border);
                if (text.BorderBottom)
                    style.Append(";border-bottom:").Append(border);
                if (text.BorderLeft)
                    style.Append(";border-left:").Append(border);

                html.Append("<div style=\"").Append(style).Append("\">");
                string body = string.Join("\n", text.Lines.Select(WebUtility.HtmlEncode));
                html.Append(text.VerticalAlign == VerticalAlign.Top ? body : $"<span>{body}</span>").Append("</div>");
                break;

            case PrintedLine line:
                // Çizgi: başlangıçtan bitişe döndürülmüş ince kutu.
                double length = Math.Sqrt((line.Width * line.Width) + (line.Height * line.Height));
                double angle = Math.Atan2(line.Height, line.Width) * 180 / Math.PI;
                html.Append(CultureInfo.InvariantCulture,
                    $"<div style=\"left:{N(line.X)}pt;top:{N(line.Y)}pt;width:{N(length)}pt;height:0;border-top:{N(line.Thickness)}pt solid {Color(line.Color)};transform-origin:0 0;transform:rotate({N(angle)}deg)\"></div>");
                break;

            case PrintedRectangle rectangle:
                html.Append("<div style=\"").Append(box);
                if (rectangle.Fill is { } fill)
                    html.Append(";background:").Append(Color(fill));
                if (rectangle.BorderWidth > 0 && rectangle.BorderColor is { } borderColor)
                    html.Append(CultureInfo.InvariantCulture, $";border:{N(rectangle.BorderWidth)}pt solid {Color(borderColor)}");
                html.Append("\"></div>");
                break;
        }
    }

    /// <summary>Renk yalnızca #RRGGBB olarak yazılır (stil enjeksiyonuna karşı).</summary>
    private static string Color(string? color)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        return $"#{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}";
    }

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    /// PDF (1.7, dış paket yok): standart Helvetica yazı tipleri (düz, kalın, eğik, kalın eğik), Türkçe harfler WinAnsi
    /// üzerinde (pivot PDF'iyle aynı kodlama). Yazı tipi gömme ve tam Unicode Faz 2'de.
    /// </summary>
    public static byte[] ToPdf(PrintedDocument document, DateTimeOffset? created = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pages = new List<string>(document.Pages.Count);
        foreach (PrintedPage page in document.Pages)
        {
            var content = new StringBuilder();
            foreach (PrintedElement element in page.Elements)
                PdfElement(content, element, document.PageHeight);
            pages.Add(content.ToString());
        }

        if (pages.Count == 0)
            pages.Add(string.Empty);
        return PdfFile(pages, document.PageWidth, document.PageHeight, TitleOf(document), created ?? DateTimeOffset.UtcNow);
    }

    private static void PdfElement(StringBuilder pdf, PrintedElement element, double pageHeight)
    {
        // PDF'te başlangıç sol alt köşe: y = sayfa yüksekliği - üstten uzaklık.
        double Flip(double y) => pageHeight - y;

        switch (element)
        {
            case PrintedRectangle rectangle:
                if (rectangle.Fill is { } fill)
                    Rect(pdf, rectangle.X, Flip(rectangle.Y + rectangle.Height), rectangle.Width, rectangle.Height, fill, fillOnly: true, 0);
                if (rectangle.BorderWidth > 0 && rectangle.BorderColor is { } border)
                    Rect(pdf, rectangle.X, Flip(rectangle.Y + rectangle.Height), rectangle.Width, rectangle.Height, border, fillOnly: false, rectangle.BorderWidth);
                break;

            case PrintedLine line:
                Stroke(pdf, line.Color, line.Thickness);
                pdf.Append(CultureInfo.InvariantCulture, $"{N(line.X)} {N(Flip(line.Y))} m {N(line.X + line.Width)} {N(Flip(line.Y + line.Height))} l S\n");
                break;

            case PrintedText text:
                if (text.Background is { } background)
                    Rect(pdf, text.X, Flip(text.Y + text.Height), text.Width, text.Height, background, fillOnly: true, 0);

                if (text.Lines.Count > 0)
                {
                    double block = text.Lines.Count * text.LineHeight;
                    double inner = text.Height - (2 * text.Padding);
                    double top = text.Y + text.Padding + text.VerticalAlign switch
                    {
                        VerticalAlign.Middle => Math.Max(0, (inner - block) / 2),
                        VerticalAlign.Bottom => Math.Max(0, inner - block),
                        _ => 0,
                    };

                    // Kutu dışına taşan metin kesilir.
                    pdf.Append("q ").Append(CultureInfo.InvariantCulture, $"{N(text.X)} {N(Flip(text.Y + text.Height))} {N(text.Width)} {N(text.Height)} re W n\n");
                    (double r, double g, double b) = TextLayout.Rgb(text.Color);
                    string font = (text.Bold, text.Italic) switch
                    {
                        (true, true) => "F4",
                        (true, false) => "F2",
                        (false, true) => "F3",
                        _ => "F1",
                    };

                    for (int i = 0; i < text.Lines.Count; i++)
                    {
                        string content = PdfFont.Prepare(text.Lines[i]);
                        double width = PdfFont.Width(content, text.Bold, text.FontSize);
                        double x = text.Align switch
                        {
                            TextAlign.Center => text.X + ((text.Width - width) / 2),
                            TextAlign.Right => text.X + text.Width - text.Padding - width,
                            _ => text.X + text.Padding,
                        };

                        // Taban çizgisi: satırın üstünden yazı boyutunun ~%80'i (Helvetica'nın yükselişi) + satır aralığının yarısı.
                        double baseline = top + (i * text.LineHeight) + ((text.LineHeight - text.FontSize) / 2) + (text.FontSize * 0.8);
                        pdf.Append(CultureInfo.InvariantCulture, $"BT /{font} {N(text.FontSize)} Tf {N(r)} {N(g)} {N(b)} rg {N(x)} {N(Flip(baseline))} Td ")
                            .Append(PdfString(content)).Append(" Tj ET\n");
                    }

                    pdf.Append("Q\n");
                }

                if (text.BorderWidth > 0)
                {
                    Stroke(pdf, text.BorderColor, text.BorderWidth);
                    double left = text.X, right = text.X + text.Width, top2 = Flip(text.Y), bottom = Flip(text.Y + text.Height);
                    if (text.BorderTop)
                        pdf.Append(CultureInfo.InvariantCulture, $"{N(left)} {N(top2)} m {N(right)} {N(top2)} l S\n");
                    if (text.BorderBottom)
                        pdf.Append(CultureInfo.InvariantCulture, $"{N(left)} {N(bottom)} m {N(right)} {N(bottom)} l S\n");
                    if (text.BorderLeft)
                        pdf.Append(CultureInfo.InvariantCulture, $"{N(left)} {N(top2)} m {N(left)} {N(bottom)} l S\n");
                    if (text.BorderRight)
                        pdf.Append(CultureInfo.InvariantCulture, $"{N(right)} {N(top2)} m {N(right)} {N(bottom)} l S\n");
                }

                break;
        }
    }

    private static void Rect(StringBuilder pdf, double x, double y, double width, double height, string color, bool fillOnly, double lineWidth)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        if (fillOnly)
            pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} rg {N(x)} {N(y)} {N(width)} {N(height)} re f\n");
        else
            pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} RG {N(lineWidth)} w {N(x)} {N(y)} {N(width)} {N(height)} re S\n");
    }

    private static void Stroke(StringBuilder pdf, string color, double width)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} RG {N(width)} w\n");
    }

    /// <summary>PDF metin dizesi: ( ) \ kaçışlı, ASCII dışı baytlar sekizli (\ooo).</summary>
    private static string PdfString(string text)
    {
        var builder = new StringBuilder("(");
        foreach (byte b in PdfFont.Encode(text))
        {
            if (b is (byte)'(' or (byte)')' or (byte)'\\')
                builder.Append('\\').Append((char)b);
            else if (b is < 32 or > 126)
                builder.Append('\\').Append(Convert.ToString(b, 8).PadLeft(3, '0'));
            else
                builder.Append((char)b);
        }

        return builder.Append(')').ToString();
    }

    /// <summary>Nesneler, çapraz başvuru tablosu ve trailer.</summary>
    private static byte[] PdfFile(List<string> pages, double width, double height, string title, DateTimeOffset created)
    {
        using var output = new MemoryStream();
        var offsets = new List<long> { 0 };

        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        void Object(int number, string body)
        {
            while (offsets.Count <= number)
                offsets.Add(0);
            offsets[number] = output.Position;
            Write($"{number} 0 obj\n{body}\nendobj\n");
        }

        void Stream(int number, byte[] data)
        {
            while (offsets.Count <= number)
                offsets.Add(0);
            offsets[number] = output.Position;
            Write($"{number} 0 obj\n<< /Length {data.Length} /Filter /FlateDecode >>\nstream\n");
            output.Write(data);
            Write("\nendstream\nendobj\n");
        }

        Write("%PDF-1.7\n%âãÏÓ\n");

        const int catalog = 1, pagesObject = 2, info = 3, firstFont = 4; // 4 yazı tipi: 4-7
        string[] fonts = ["Helvetica", "Helvetica-Bold", "Helvetica-Oblique", "Helvetica-BoldOblique"];
        int firstPage = firstFont + fonts.Length;
        string kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => $"{firstPage + (i * 2)} 0 R"));

        Object(catalog, $"<< /Type /Catalog /Pages {pagesObject} 0 R >>");
        Object(pagesObject, $"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>");
        Object(info, $"<< /Title {TextString(title)} /Producer (CanFx.Reporting) /CreationDate (D:{created.UtcDateTime:yyyyMMddHHmmss}Z) >>");
        for (int f = 0; f < fonts.Length; f++)
            Object(firstFont + f, $"<< /Type /Font /Subtype /Type1 /BaseFont /{fonts[f]} /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences {PdfFont.Differences} >> >>");

        string mediaBox = $"[0 0 {N(width)} {N(height)}]";
        string resources = string.Join(' ', fonts.Select((_, f) => $"/F{f + 1} {firstFont + f} 0 R"));
        for (int i = 0; i < pages.Count; i++)
        {
            int page = firstPage + (i * 2);
            Object(page, $"<< /Type /Page /Parent {pagesObject} 0 R /MediaBox {mediaBox} /Resources << /Font << {resources} >> >> /Contents {page + 1} 0 R >>");
            Stream(page + 1, Compress(Encoding.Latin1.GetBytes(pages[i])));
        }

        long xref = output.Position;
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count}\n");
        table.Append("0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++)
            table.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count} /Root {catalog} 0 R /Info {info} 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        Write(table.ToString());
        return output.ToArray();
    }

    private static byte[] Compress(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
            zlib.Write(data);
        return output.ToArray();
    }

    private static string TextString(string text)
    {
        var hex = new StringBuilder("<FEFF");
        foreach (byte b in Encoding.BigEndianUnicode.GetBytes(text))
            hex.Append(b.ToString("X2", CultureInfo.InvariantCulture));
        return hex.Append('>').ToString();
    }

    // Başlık yoksa basıldığı dilde "Rapor".
    private static string TitleOf(PrintedDocument document) =>
        document.Title ?? ReportText.Get("Rapor", string.IsNullOrEmpty(document.Culture) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(document.Culture));
}
