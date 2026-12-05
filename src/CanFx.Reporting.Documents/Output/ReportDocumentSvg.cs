// Output/ReportDocumentSvg.cs: SVG dışa aktarma: sayfalanmış belgeyi vektörel SVG olarak üretir.
// Her sayfa bağımsız SVG; birden fazla sayfada ZIP arşivi.
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;

namespace CanFx.Reporting.Documents;

/// <summary>
/// SVG dışa aktarma: <see cref="PrintedDocument"/>'tan bağımsız SVG dosyaları üretir. Her <see cref="PrintedPage"/>
/// bir SVG olur; birden fazla sayfa varsa ZIP arşivi döner (tek sayfada doğrudan SVG).
/// Tüm <see cref="PrintedElement"/> tipleri desteklenir: metin, dikdörtgen, çizgi, yol, görüntü.
/// </summary>
internal static class ReportDocumentSvg
{
    /// <summary>Belgeyi SVG olarak dışa aktarır: tek sayfa SVG, birden fazla sayfa ZIP.</summary>
    public static byte[] ToSvg(PrintedDocument document, SvgExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        options ??= new SvgExportOptions();

        if (document.Pages.Count == 0)
            return Encoding.UTF8.GetBytes(BuildSvg(document, new PrintedPage(1, []), options));

        if (document.Pages.Count == 1)
            return Encoding.UTF8.GetBytes(BuildSvg(document, document.Pages[0], options));

        // Birden fazla sayfa: ZIP arşivi
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (PrintedPage page in document.Pages)
            {
                string svg = BuildSvg(document, page, options);
                ZipArchiveEntry entry = zip.CreateEntry($"page-{page.Number:D3}.svg", CompressionLevel.Optimal);
                using Stream stream = entry.Open();
                stream.Write(Encoding.UTF8.GetBytes(svg));
            }
        }

        return ms.ToArray();
    }

    /// <summary>Tek bir sayfayı SVG olarak üretir.</summary>
    private static string BuildSvg(PrintedDocument document, PrintedPage page, SvgExportOptions options)
    {
        double w = document.PageWidth;
        double h = document.PageHeight;
        var sb = new StringBuilder();

        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
        sb.Append(CultureInfo.InvariantCulture,
            $"<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" ");
        sb.Append(CultureInfo.InvariantCulture,
            $"viewBox=\"0 0 {F(w)} {F(h)}\" width=\"{F(w)}pt\" height=\"{F(h)}pt\">\n");

        // Arka plan (beyaz)
        sb.Append(CultureInfo.InvariantCulture,
            $"<rect width=\"{F(w)}\" height=\"{F(h)}\" fill=\"white\"/>\n");

        foreach (PrintedElement element in page.Elements)
        {
            switch (element)
            {
                case PrintedText text:
                    RenderText(sb, text);
                    break;
                case PrintedRectangle rect:
                    RenderRectangle(sb, rect);
                    break;
                case PrintedLine line:
                    RenderLine(sb, line);
                    break;
                case PrintedPath path:
                    RenderPath(sb, path);
                    break;
                case PrintedImage image:
                    RenderImage(sb, image);
                    break;
            }
        }

        sb.Append("</svg>");
        return sb.ToString();
    }

    /// <summary>Metin elemanı: SVG text olarak çizilir; arka plan ve kenarlıklar ayrı rect/line ile.</summary>
    private static void RenderText(StringBuilder sb, PrintedText text)
    {
        if (text.Lines.Count == 0)
            return;

        string fontFamily = string.IsNullOrWhiteSpace(text.FontFamily) ? "Arial" : text.FontFamily;
        string color = text.Color ?? "#000000";
        string fontWeight = text.Bold ? "bold" : "normal";
        string fontStyle = text.Italic ? "italic" : "normal";
        double fontSize = text.FontSize > 0 ? text.FontSize : 10;

        // Arka plan dikdörtgeni
        if (!string.IsNullOrEmpty(text.Background))
        {
            sb.Append(CultureInfo.InvariantCulture,
                $"<rect x=\"{F(text.X)}\" y=\"{F(text.Y)}\" width=\"{F(text.Width)}\" height=\"{F(text.Height)}\" fill=\"{Esc(text.Background)}\"/>\n");
        }

        // Kenarlıklar
        if (text.BorderWidth > 0)
        {
            string bc = text.BorderColor ?? "#000000";
            double bw = text.BorderWidth;
            string dash = DashArray(text.BorderDash);
            if (text.BorderTop)
                sb.Append(CultureInfo.InvariantCulture,
                    $"<line x1=\"{F(text.X)}\" y1=\"{F(text.Y)}\" x2=\"{F(text.X + text.Width)}\" y2=\"{F(text.Y)}\" stroke=\"{Esc(bc)}\" stroke-width=\"{F(bw)}\"{dash}/>\n");
            if (text.BorderBottom)
                sb.Append(CultureInfo.InvariantCulture,
                    $"<line x1=\"{F(text.X)}\" y1=\"{F(text.Y + text.Height)}\" x2=\"{F(text.X + text.Width)}\" y2=\"{F(text.Y + text.Height)}\" stroke=\"{Esc(bc)}\" stroke-width=\"{F(bw)}\"{dash}/>\n");
            if (text.BorderLeft)
                sb.Append(CultureInfo.InvariantCulture,
                    $"<line x1=\"{F(text.X)}\" y1=\"{F(text.Y)}\" x2=\"{F(text.X)}\" y2=\"{F(text.Y + text.Height)}\" stroke=\"{Esc(bc)}\" stroke-width=\"{F(bw)}\"{dash}/>\n");
            if (text.BorderRight)
                sb.Append(CultureInfo.InvariantCulture,
                    $"<line x1=\"{F(text.X + text.Width)}\" y1=\"{F(text.Y)}\" x2=\"{F(text.X + text.Width)}\" y2=\"{F(text.Y + text.Height)}\" stroke=\"{Esc(bc)}\" stroke-width=\"{F(bw)}\"{dash}/>\n");
        }

        // Metin hizalama
        string anchor = text.Align switch
        {
            TextAlign.Center => "middle",
            TextAlign.Right => "end",
            _ => "start",
        };

        double textX = text.Align switch
        {
            TextAlign.Center => text.X + (text.Width / 2),
            TextAlign.Right => text.X + text.Width - text.Padding,
            _ => text.X + text.Padding,
        };

        // Dikey hizalama
        double lineHeight = text.LineHeight > 0 ? text.LineHeight : fontSize * 1.2;
        double totalTextHeight = text.Lines.Count * lineHeight;
        double startY = text.VerticalAlign switch
        {
            VerticalAlign.Middle => text.Y + ((text.Height - totalTextHeight) / 2) + fontSize,
            VerticalAlign.Bottom => text.Y + text.Height - totalTextHeight + fontSize - text.Padding,
            _ => text.Y + text.Padding + fontSize,
        };

        // Döndürme
        string transform = text.Angle is not 0
            ? $" transform=\"rotate({F(-text.Angle)},{F(text.X + text.Width / 2)},{F(text.Y + text.Height / 2)})\""
            : "";

        // Dekorasyon
        string decoration = "";
        if (text.Underline)
            decoration = " text-decoration=\"underline\"";
        else if (text.Strikeout)
            decoration = " text-decoration=\"line-through\"";

        for (int i = 0; i < text.Lines.Count; i++)
        {
            double ly = startY + (i * lineHeight);
            sb.Append(CultureInfo.InvariantCulture,
                $"<text x=\"{F(textX)}\" y=\"{F(ly)}\" font-family=\"{Esc(fontFamily)}\" font-size=\"{F(fontSize)}\" " +
                $"font-weight=\"{fontWeight}\" font-style=\"{fontStyle}\" fill=\"{Esc(color)}\" " +
                $"text-anchor=\"{anchor}\"{decoration}{transform}>");
            sb.Append(Esc(text.Lines[i]));
            sb.Append("</text>\n");
        }
    }

    /// <summary>Dikdörtgen elemanı.</summary>
    private static void RenderRectangle(StringBuilder sb, PrintedRectangle rect)
    {
        string fill = rect.Fill ?? "none";
        string stroke = rect.BorderColor ?? "none";
        double sw = rect.BorderWidth;
        string dash = DashArray(rect.Dash);

        sb.Append(CultureInfo.InvariantCulture,
            $"<rect x=\"{F(rect.X)}\" y=\"{F(rect.Y)}\" width=\"{F(rect.Width)}\" height=\"{F(rect.Height)}\" " +
            $"fill=\"{Esc(fill)}\" stroke=\"{Esc(stroke)}\" stroke-width=\"{F(sw)}\"{dash}/>\n");
    }

    /// <summary>Çizgi elemanı.</summary>
    private static void RenderLine(StringBuilder sb, PrintedLine line)
    {
        string color = line.Color ?? "#000000";
        string dash = DashArray(line.Dash);

        sb.Append(CultureInfo.InvariantCulture,
            $"<line x1=\"{F(line.X)}\" y1=\"{F(line.Y)}\" x2=\"{F(line.X + line.Width)}\" y2=\"{F(line.Y + line.Height)}\" " +
            $"stroke=\"{Esc(color)}\" stroke-width=\"{F(line.Thickness)}\"{dash}/>\n");
    }

    /// <summary>Yol elemanı (polygon / polyline).</summary>
    private static void RenderPath(StringBuilder sb, PrintedPath path)
    {
        if (path.Points.Count < 2)
            return;

        string fill = path.Fill ?? "none";
        string stroke = path.Stroke ?? "none";
        double sw = path.StrokeWidth;
        string dash = DashArray(path.Dash);

        var d = new StringBuilder();
        for (int i = 0; i < path.Points.Count; i++)
        {
            PrintedPoint pt = path.Points[i];
            d.Append(i == 0 ? 'M' : 'L');
            d.Append(CultureInfo.InvariantCulture, $"{F(path.X + pt.X)},{F(path.Y + pt.Y)} ");
        }

        if (path.Closed)
            d.Append('Z');

        sb.Append(CultureInfo.InvariantCulture,
            $"<path d=\"{d}\" fill=\"{Esc(fill)}\" stroke=\"{Esc(stroke)}\" stroke-width=\"{F(sw)}\"{dash}/>\n");
    }

    /// <summary>Görüntü elemanı: base64 veri URI olarak gömülür.</summary>
    private static void RenderImage(StringBuilder sb, PrintedImage image)
    {
        string contentType = image.ContentType ?? "image/png";

        sb.Append(CultureInfo.InvariantCulture,
            $"<image x=\"{F(image.X + image.ImageX)}\" y=\"{F(image.Y + image.ImageY)}\" " +
            $"width=\"{F(image.ImageWidth)}\" height=\"{F(image.ImageHeight)}\" " +
            $"preserveAspectRatio=\"none\" " +
            $"href=\"data:{Esc(contentType)};base64,{image.Data}\"/>\n");
    }

    // ================================================================ yardımcılar

    /// <summary>Sayı biçimlendirme: en fazla 2 ondalık, nokta ayırıcı.</summary>
    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>XML kaçışlama.</summary>
    private static string Esc(string value) => WebUtility.HtmlEncode(value);

    /// <summary>Çizgi deseni: SVG stroke-dasharray niteliği.</summary>
    private static string DashArray(LineDash? dash) => dash switch
    {
        LineDash.Dash => " stroke-dasharray=\"6,3\"",
        LineDash.Dot => " stroke-dasharray=\"2,2\"",
        LineDash.DashDot => " stroke-dasharray=\"6,3,2,3\"",
        _ => "",
    };
}

/// <summary>SVG dışa aktarma seçenekleri.</summary>
public sealed class SvgExportOptions
{
    /// <summary>Yazı tiplerini SVG'ye göm (boşsa gömülmez; tarayıcı sisteme bağlı).</summary>
    public bool EmbedFonts { get; set; }

    /// <summary>Görüntüleri SVG'ye göm (varsayılan true; false ise harici referans).</summary>
    public bool EmbedImages { get; set; } = true;
}
