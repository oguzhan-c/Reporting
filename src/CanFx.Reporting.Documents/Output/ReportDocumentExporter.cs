// Output/ReportDocumentExporter.cs: Sayfalanmış belgeden HTML ve PDF.
using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using CanFx.Reporting.Export;

namespace CanFx.Reporting.Documents;

/// <summary>Belgenin dosya biçimi.</summary>
[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<ReportDocumentFormat>))]
public enum ReportDocumentFormat
{
    Pdf,
    Html,
    Xlsx,
    Csv,
    Docx,
    Png,
    Jpeg,
    Rtf,
    /// <summary>MHTML web arşivi (tek dosya HTML).</summary>
    Mht,
    /// <summary>Düz metin.</summary>
    Text,
    /// <summary>Excel 97-2003 (BIFF8).</summary>
    Xls,
    /// <summary>Vektörel SVG: tek sayfa SVG, birden fazla sayfa ZIP.</summary>
    Svg,
}

/// <summary>Sayfalanmış belgeyi dosyaya çevirir: HTML (önizleme, e-posta), PDF, Excel, CSV ve Word.</summary>
public static class ReportDocumentExporter
{
    /// <summary>Belgeyi istenen biçimde dosyaya çevirir.</summary>
    /// <param name="document">Belge.</param>
    /// <param name="format">Biçim.</param>
    /// <param name="fonts">Belgeyi basan motorun yazı tipleri (PDF'e gömülür, HTML'e eklenir).</param>
    /// <param name="created">PDF'in oluşturma zamanı.</param>
    /// <param name="options">Çalışırken verilen seçenekler: raporun seçeneklerinin (<see cref="ReportDocument.ExportOptions"/>) üstüne yazılır.</param>
    /// <param name="images">PNG / JPEG için görüntü çizici (ör. CanFx.Reporting.Skia); yoksa görüntü biçimleri hata verir.</param>
    public static byte[] Export(
        PrintedDocument document, ReportDocumentFormat format, ReportFontCollection? fonts = null, DateTimeOffset? created = null, ReportExportOptions? options = null,
        IReportImageRenderer? images = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ReportExportOptions effective = (document.ExportOptions ?? new ReportExportOptions()).Merge(options);
        PrintedDocument pages = document.WithPages(effective.PageRange).Published();
        return format switch
        {
            ReportDocumentFormat.Pdf => ToPdf(pages, created, fonts, effective.Pdf),
            ReportDocumentFormat.Html => Encoding.UTF8.GetBytes(ToHtml(pages, effective.Html?.EmbedFonts == false ? null : fonts, effective.Html)),
            ReportDocumentFormat.Xlsx => ReportDocumentSpreadsheet.ToXlsx(pages, effective.Xlsx?.SheetName, effective.Xlsx),
            ReportDocumentFormat.Xls => ReportDocumentSpreadsheet.ToXls(pages, effective.Xlsx?.SheetName, effective.Xlsx),
            ReportDocumentFormat.Csv => ReportDocumentSpreadsheet.ToCsv(pages, effective.Csv?.Separator, effective.Csv?.IncludeBom != false),
            ReportDocumentFormat.Docx => ReportDocumentWord.ToDocx(pages, effective.Pdf?.Author),
            ReportDocumentFormat.Png or ReportDocumentFormat.Jpeg => ReportDocumentImages.Export(pages, format, images, effective.Image, fonts),
            ReportDocumentFormat.Rtf => ReportDocumentTextFormats.ToRtf(pages),
            ReportDocumentFormat.Mht => ReportDocumentTextFormats.ToMht(ToHtml(pages, effective.Html?.EmbedFonts == false ? null : fonts, effective.Html), pages.Title),
            ReportDocumentFormat.Text => Encoding.UTF8.GetBytes(ReportDocumentTextFormats.ToText(pages)),
            ReportDocumentFormat.Svg => ReportDocumentSvg.ToSvg(pages),
            _ => throw new ArgumentOutOfRangeException(nameof(format)),
        };
    }

    public static string ContentType(ReportDocumentFormat format) => format switch
    {
        ReportDocumentFormat.Pdf => "application/pdf",
        ReportDocumentFormat.Html => "text/html; charset=utf-8",
        ReportDocumentFormat.Xlsx => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ReportDocumentFormat.Csv => "text/csv; charset=utf-8",
        ReportDocumentFormat.Docx => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ReportDocumentFormat.Png => "image/png",
        ReportDocumentFormat.Jpeg => "image/jpeg",
        ReportDocumentFormat.Rtf => "application/rtf",
        ReportDocumentFormat.Mht => "multipart/related",
        ReportDocumentFormat.Text => "text/plain; charset=utf-8",
        ReportDocumentFormat.Xls => "application/vnd.ms-excel",
        ReportDocumentFormat.Svg => "image/svg+xml",
        _ => "application/octet-stream",
    };

    /// <summary>Üretilen dosyanın MIME tipi: sayfa başına görüntüler ZIP içindeyse <c>application/zip</c>.</summary>
    public static string ContentType(ReportDocumentFormat format, byte[] file) =>
        IsImage(format) && ReportDocumentImages.IsZip(file) ? "application/zip" : ContentType(format);

    /// <summary>Üretilen dosyanın uzantısı: sayfa başına görüntüler ZIP içindeyse <c>.zip</c>.</summary>
    public static string FileExtension(ReportDocumentFormat format, byte[] file) =>
        IsImage(format) && ReportDocumentImages.IsZip(file) ? ".zip" : FileExtension(format);

    /// <summary>Görüntü biçimi (PNG, JPEG): <see cref="IReportImageRenderer"/> gerektirir.</summary>
    public static bool IsImage(ReportDocumentFormat format) => format is ReportDocumentFormat.Png or ReportDocumentFormat.Jpeg;

    public static string FileExtension(ReportDocumentFormat format) => format switch
    {
        ReportDocumentFormat.Pdf => ".pdf",
        ReportDocumentFormat.Html => ".html",
        ReportDocumentFormat.Xlsx => ".xlsx",
        ReportDocumentFormat.Csv => ".csv",
        ReportDocumentFormat.Docx => ".docx",
        ReportDocumentFormat.Png => ".png",
        ReportDocumentFormat.Jpeg => ".jpg",
        ReportDocumentFormat.Rtf => ".rtf",
        ReportDocumentFormat.Mht => ".mht",
        ReportDocumentFormat.Text => ".txt",
        ReportDocumentFormat.Xls => ".xls",
        ReportDocumentFormat.Svg => ".svg",
        _ => string.Empty,
    };

    /// <summary>Tek başına açılabilen HTML sayfası: her sayfa bir kutu, öğeler mutlak konumlu (pt). Yazdırırken sayfa sonları korunur.</summary>
    /// <param name="document">Belge.</param>
    /// <param name="fonts">
    /// Belgenin yazı tipleri: verilirse kullanılan kesimler sayfaya gömülür (<c>@font-face</c>, base64), böylece satırlar PDF'teki
    /// gibi kırılır. Verilmezse aile adı yazılır, tarayıcıda yoksa Helvetica/Arial.
    /// </param>
    /// <param name="options">HTML seçenekleri (belge haritası).</param>
    public static string ToHtml(PrintedDocument document, ReportFontCollection? fonts = null, HtmlExportOptions? options = null)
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
            .Append(".cfx-page>a,.cfx-page>span{position:absolute;display:block}")
            .Append(".cfx-map{max-width:640pt;margin:16pt auto;padding:8pt 16pt;background:#fff;font-size:10pt}.cfx-map ul{margin:0;padding-left:14pt;list-style:none}.cfx-map a{color:#1a4f9c;text-decoration:none}")
            .Append("@media print{body{background:#fff}.cfx-page{margin:0;box-shadow:none;page-break-after:always}.cfx-map{display:none}}");
        if (fonts is not null)
            AppendFontFaces(html, document, fonts);
        html.Append("</style></head><body>");

        // Belge haritası: yer imleri iç içe liste; her biri sayfadaki konumuna (cfx-b{n}) atlar.
        var marks = new List<(PrintedBookmark Mark, int Index)>();
        if (document.Bookmarks.Count > 0 && options?.ShowDocumentMap != false)
        {
            html.Append("<nav class=\"cfx-map\">");
            AppendBookmarks(html, document.Bookmarks, marks);
            html.Append("</nav>");
        }

        foreach (PrintedPage page in document.Pages)
        {
            html.Append(CultureInfo.InvariantCulture, $"<div class=\"cfx-page\" id=\"cfx-p{page.Number}\" data-page=\"{page.Number}\"{(document.RightToLeft ? " dir=\"rtl\"" : string.Empty)} style=\"width:{N(document.PageWidth)}pt;height:{N(document.PageHeight)}pt\">");
            foreach ((PrintedBookmark mark, int index) in marks.Where(m => m.Mark.Page == page.Number))
                html.Append(CultureInfo.InvariantCulture, $"<span id=\"cfx-b{index}\" style=\"left:0;top:{N(mark.Y)}pt\"></span>");
            foreach (PrintedElement element in page.Elements)
            {
                if (element.Anchor is { Length: > 0 } anchor)
                    html.Append("<span id=\"").Append(AnchorId(anchor)).Append(CultureInfo.InvariantCulture, $"\" style=\"left:{N(element.X)}pt;top:{N(element.Y)}pt\"></span>");
                AppendElement(html, element);
            }

            // Bağlantılar öğelerin üstünde, saydam kutular.
            foreach (PrintedElement element in page.Elements.Where(e => e.Link is { Length: > 0 }))
                AppendLink(html, element);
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
                bool rotated = text.Angle is 90 or 180 or 270;
                var style = new StringBuilder(rotated ? string.Empty : box);
                if (rotated)
                {
                    // Döndürülmüş metin: dış kutu yerinde (arka plan, kenarlık), iç kutu döndürülmüş boyutta ve transform ile.
                    bool sideways = text.Angle != 180;
                    double width = sideways ? text.Height : text.Width, height = sideways ? text.Width : text.Height;
                    string transform = text.Angle switch
                    {
                        90 => $"translate(0,{N(text.Height)}pt) rotate(-90deg)",
                        180 => $"translate({N(text.Width)}pt,{N(text.Height)}pt) rotate(180deg)",
                        _ => $"translate({N(text.Width)}pt,0) rotate(90deg)",
                    };
                    style.Append(CultureInfo.InvariantCulture, $"position:absolute;left:0;top:0;box-sizing:border-box;overflow:hidden;white-space:pre;width:{N(width)}pt;height:{N(height)}pt;transform-origin:0 0;transform:{transform}");
                }

                if (FamilyName(text.FontFamily) is { } family)
                    style.Append(";font-family:'").Append(family).Append("',Helvetica,Arial,sans-serif");
                style.Append(CultureInfo.InvariantCulture, $";font-size:{N(text.FontSize)}pt;line-height:{N(text.LineHeight)}pt;padding:{N(text.Padding)}pt;color:{Color(text.Color)}");
                if (text.Bold)
                    style.Append(";font-weight:bold");
                if (text.Italic)
                    style.Append(";font-style:italic");
                var frame = new StringBuilder(box); // döndürülmüşte dış kutunun biçimi
                StringBuilder outer = rotated ? frame : style;
                if (text.Background is { } background)
                    outer.Append(";background:").Append(Color(background));
                style.Append(";text-align:").Append(text.Align.ToString().ToLowerInvariant());
                if (!rotated && text.Angle != 0)
                    style.Append(CultureInfo.InvariantCulture, $";transform:rotate({N(-text.Angle)}deg);transform-origin:50% 50%");
                if (text.VerticalAlign != VerticalAlign.Top)
                {
                    style.Append(";display:flex;flex-direction:column;justify-content:")
                        .Append(text.VerticalAlign == VerticalAlign.Middle ? "center" : "flex-end");
                }

                string border = $"{N(text.BorderWidth)}pt {CssDash(text.BorderDash)} {Color(text.BorderColor)}";
                if (text.Underline || text.Strikeout)
                    style.Append(";text-decoration:").Append(text.Underline && text.Strikeout ? "underline line-through" : text.Underline ? "underline" : "line-through");
                if (text.BorderTop)
                    outer.Append(";border-top:").Append(border);
                if (text.BorderRight)
                    outer.Append(";border-right:").Append(border);
                if (text.BorderBottom)
                    outer.Append(";border-bottom:").Append(border);
                if (text.BorderLeft)
                    outer.Append(";border-left:").Append(border);

                if (rotated)
                    html.Append("<div style=\"").Append(frame).Append("\">");
                html.Append("<div").Append(text.Alt is { Length: > 0 } label ? $" aria-label=\"{WebUtility.HtmlEncode(label)}\"" : string.Empty).Append(" style=\"").Append(style).Append("\">");
                string body = string.Join("\n", text.Lines.Select(WebUtility.HtmlEncode));
                html.Append(text.VerticalAlign == VerticalAlign.Top ? body : $"<span>{body}</span>").Append("</div>");
                if (rotated)
                    html.Append("</div>");
                break;

            case PrintedLine line:
                // Çizgi: başlangıçtan bitişe döndürülmüş ince kutu.
                double length = Math.Sqrt((line.Width * line.Width) + (line.Height * line.Height));
                double angle = Math.Atan2(line.Height, line.Width) * 180 / Math.PI;
                html.Append(CultureInfo.InvariantCulture,
                    $"<div style=\"left:{N(line.X)}pt;top:{N(line.Y)}pt;width:{N(length)}pt;height:0;border-top:{N(line.Thickness)}pt {CssDash(line.Dash)} {Color(line.Color)};transform-origin:0 0;transform:rotate({N(angle)}deg)\"></div>");
                break;

            case PrintedPath path when path.Points.Count > 1:
                // Grafik yolu: kutunun boyutunda SVG (birim pt)
                html.Append(CultureInfo.InvariantCulture, $"<svg style=\"position:absolute;left:{N(path.X)}pt;top:{N(path.Y)}pt;overflow:visible\" width=\"{N(path.Width)}pt\" height=\"{N(path.Height)}pt\" viewBox=\"0 0 {N(path.Width)} {N(path.Height)}\"><path d=\"");
                for (int i = 0; i < path.Points.Count; i++)
                    html.Append(i == 0 ? 'M' : 'L').Append(N(path.Points[i].X)).Append(' ').Append(N(path.Points[i].Y)).Append(' ');
                if (path.Closed)
                    html.Append('Z');
                html.Append("\" fill=\"").Append(path.Fill is null ? "none" : Color(path.Fill)).Append('"');
                if (path.Stroke is not null && path.StrokeWidth > 0)
                {
                    html.Append(" stroke=\"").Append(Color(path.Stroke)).Append(CultureInfo.InvariantCulture, $"\" stroke-width=\"{N(path.StrokeWidth)}\" stroke-linejoin=\"round\"");
                    if (path.Dash != LineDash.Solid)
                        html.Append(" stroke-dasharray=\"").Append(DashPattern(path.Dash, path.StrokeWidth)[1..^5]).Append('"');
                }

                html.Append("/></svg>");
                break;

            case PrintedPdfPage pdfPage:
                html.Append("<div style=\"").Append(box).Append(";border:1px dashed #bbb;display:flex;align-items:center;justify-content:center;color:#888;font:9pt Helvetica,Arial,sans-serif\">")
                    .Append(WebUtility.HtmlEncode(ReportText.Format("PDF sayfası {0}", pdfPage.PageIndex + 1))).Append("</div>");
                break;

            case PrintedImage picture when picture.Data.Length > 0:
                html.Append("<div style=\"").Append(box).Append("\"><img alt=\"").Append(WebUtility.HtmlEncode(picture.Alt ?? string.Empty)).Append("\" src=\"data:").Append(WebUtility.HtmlEncode(picture.ContentType)).Append(";base64,")
                    .Append(Convert.ToBase64String(picture.Data))
                    .Append(CultureInfo.InvariantCulture, $"\" style=\"position:absolute;left:{N(picture.ImageX)}pt;top:{N(picture.ImageY)}pt;width:{N(picture.ImageWidth)}pt;height:{N(picture.ImageHeight)}pt\"></div>");
                break;

            case PrintedRectangle rectangle:
                html.Append("<div style=\"").Append(box);
                if (rectangle.Fill is { } fill)
                    html.Append(";background:").Append(Color(fill));
                if (rectangle.BorderWidth > 0 && rectangle.BorderColor is { } borderColor)
                    html.Append(CultureInfo.InvariantCulture, $";border:{N(rectangle.BorderWidth)}pt {CssDash(rectangle.Dash)} {Color(borderColor)}");
                html.Append("\"></div>");
                break;
        }
    }

    private static void AppendBookmarks(StringBuilder html, IReadOnlyList<PrintedBookmark> bookmarks, List<(PrintedBookmark, int)> marks)
    {
        html.Append("<ul>");
        foreach (PrintedBookmark mark in bookmarks)
        {
            int index = marks.Count;
            marks.Add((mark, index));
            html.Append(CultureInfo.InvariantCulture, $"<li><a href=\"#cfx-b{index}\">").Append(WebUtility.HtmlEncode(mark.Text)).Append("</a>");
            if (mark.Children.Count > 0)
                AppendBookmarks(html, mark.Children, marks);
            html.Append("</li>");
        }

        html.Append("</ul>");
    }

    private static void AppendLink(StringBuilder html, PrintedElement element)
    {
        string link = element.Link!;
        if (IsViewerOnly(link))
            return; // sıralama / açılır grup yalnızca görüntüleyicide
        string box = $"left:{N(element.X)}pt;top:{N(element.Y)}pt;width:{N(element.Width)}pt;height:{N(element.Height)}pt";
        if (link.StartsWith("report:", StringComparison.Ordinal))
        {
            // Ayrıntı raporu: sayfayı barındıran uygulama data-report'u yakalar.
            html.Append("<a data-report=\"").Append(WebUtility.HtmlEncode(link)).Append("\" style=\"").Append(box).Append(";cursor:pointer\"></a>");
            return;
        }

        string href = link[0] == '#' ? "#" + AnchorId(link[1..]) : link;
        html.Append("<a href=\"").Append(WebUtility.HtmlEncode(href)).Append('"')
            .Append(link[0] == '#' ? string.Empty : " target=\"_blank\" rel=\"noopener noreferrer\"")
            .Append(" style=\"").Append(box).Append("\"></a>");
    }

    /// <summary>Yalnızca görüntüleyicinin anladığı bağlantı: etkileşimli sıralama (<c>sort:</c>), açılır grup (<c>drill:</c>).</summary>
    internal static bool IsViewerOnly(string link) =>
        link.StartsWith("sort:", StringComparison.Ordinal) || link.StartsWith("drill:", StringComparison.Ordinal);

    /// <summary>Çapa adından HTML kimliği (bağlantı ve hedef aynı yoldan).</summary>
    private static string AnchorId(string anchor) => "cfx-a-" + Uri.EscapeDataString(anchor).Replace('%', '_');

    /// <summary>Kullanılan kesimler (aile, kalın, eğik) @font-face olarak: dosya base64.</summary>
    private static void AppendFontFaces(StringBuilder html, PrintedDocument document, ReportFontCollection fonts)
    {
        var used = document.Pages.SelectMany(p => p.Elements).OfType<PrintedText>()
            .Where(t => t.FontFamily is not null)
            .Select(t => (Family: t.FontFamily!, t.Bold, t.Italic))
            .Distinct();
        foreach ((string family, bool bold, bool italic) in used)
        {
            if (FamilyName(family) is not { } name || fonts.Face(family, bold, italic) is not { } face)
                continue;
            html.Append("@font-face{font-family:'").Append(name).Append("';src:url(data:font/ttf;base64,")
                .Append(Convert.ToBase64String(face.Data)).Append(") format('truetype');font-weight:")
                .Append(bold ? "bold" : "normal").Append(";font-style:").Append(italic ? "italic" : "normal").Append('}');
        }
    }

    /// <summary>CSS'e yazılabilir aile adı (harf, rakam, boşluk, - ve _); değilse yazılmaz.</summary>
    private static string? FamilyName(string? family) =>
        family is { Length: > 0 } && family.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_') ? family : null;

    /// <summary>Renk yalnızca #RRGGBB olarak yazılır (stil enjeksiyonuna karşı).</summary>
    private static string Color(string? color)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        return $"#{(int)Math.Round(r * 255):X2}{(int)Math.Round(g * 255):X2}{(int)Math.Round(b * 255):X2}";
    }

    private static string N(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>
    /// PDF (1.7, dış paket yok). Yazı tipi ailesi olan metinler (<see cref="PrintedText.FontFamily"/>) TrueType olarak
    /// gömülür: yalnızca kullanılan glifler (alt küme), Type0 / Identity-H, ToUnicode (tam Unicode; metin kopyalanabilir).
    /// Ailesi olmayanlar standart Helvetica (gömülmez; Türkçe harfler WinAnsi üzerinde).
    /// </summary>
    /// <param name="document">Belge.</param>
    /// <param name="created">Oluşturma zamanı (bilgi sözlüğü).</param>
    /// <param name="fonts">Belgeyi basan motorun yazı tipleri; verilmezse aileler Helvetica'ya düşer.</param>
    /// <param name="options">Bilgiler (yazar, konu, anahtar sözcükler), parola ve izinler (AES-128), belge haritası.</param>
    public static byte[] ToPdf(PrintedDocument document, DateTimeOffset? created = null, ReportFontCollection? fonts = null, PdfExportOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var embedded = new PdfFonts(fonts ?? ReportFontCollection.None);
        var images = new PdfImages();
        var imports = new PdfImporter();
        var pages = new List<string>(document.Pages.Count);
        var links = new List<List<PdfLink>>(document.Pages.Count);

        // Çapalar: ad → ilk göründüğü sayfa ve konum.
        var anchors = new Dictionary<string, (int Page, double Y)>(StringComparer.Ordinal);
        for (int i = 0; i < document.Pages.Count; i++)
        {
            foreach (PrintedElement element in document.Pages[i].Elements)
            {
                if (element.Anchor is { Length: > 0 } anchor)
                    anchors.TryAdd(anchor, (i, element.Y));
            }
        }

        options ??= new PdfExportOptions();
        bool tagged = options.Tagged == true;
        // Düzenlenebilir alanlar form alanı olur (PDF/A ve etiketli PDF'te düz metin olarak basılır).
        bool forms = options.PdfA != true && !tagged;
        var fields = new List<List<PdfField>>(document.Pages.Count);
        var structure = new List<List<(string Tag, string? Alt)>>(document.Pages.Count); // sayfa → MCID sırasıyla yapı öğeleri
        foreach (PrintedPage page in document.Pages)
        {
            var content = new StringBuilder();
            var pageLinks = new List<PdfLink>();
            var marked = new List<(string Tag, string? Alt)>();
            var pageFields = new List<PdfField>();
            structure.Add(marked);
            fields.Add(pageFields);
            foreach (PrintedElement source in page.Elements)
            {
                PrintedElement element = source;
                if (forms && element.FieldPart is not null)
                    continue; // onay işareti alanın görünümünde
                if (forms && element.Field is { } field)
                {
                    pageFields.Add(new PdfField(field, element, document.PageHeight));
                    if (element is PrintedText fieldText)
                        element = fieldText with { Lines = [] }; // değer alanda; arka plan ve kenarlık sayfada
                }

                // Etiketli PDF: metin paragraf, resim şekil (alt metinli), diğerleri süs.
                string? tag = !tagged ? null
                    : element is PrintedText { Lines.Count: > 0 } && !element.IsDecoration ? "P"
                    : element is PrintedImage ? "Figure"
                    : null;
                if (tagged)
                {
                    content.Append(tag is null ? "/Artifact BMC\n" : string.Create(CultureInfo.InvariantCulture, $"/{tag} <</MCID {marked.Count}>> BDC\n"));
                    if (tag is not null)
                        marked.Add((tag, element.Alt ?? (element is PrintedText t ? null : string.Empty)));
                }

                PdfElement(content, element, document.PageHeight, embedded, images, imports);
                if (tagged)
                    content.Append("EMC\n");
                if (element.Link is not { Length: > 0 } link || link.StartsWith("report:", StringComparison.Ordinal) || IsViewerOnly(link))
                    continue; // ayrıntı raporu, sıralama ve açılır grup PDF'te yok
                double x1 = element.X, y1 = document.PageHeight - element.Y - element.Height, x2 = element.X + element.Width, y2 = document.PageHeight - element.Y;
                if (link[0] == '#')
                {
                    if (anchors.TryGetValue(link[1..], out (int Page, double Y) target))
                        pageLinks.Add(new PdfLink(x1, y1, x2, y2, null, target.Page, document.PageHeight - target.Y));
                }
                else
                {
                    pageLinks.Add(new PdfLink(x1, y1, x2, y2, link, 0, 0));
                }
            }

            pages.Add(content.ToString());
            links.Add(pageLinks);
        }

        if (pages.Count == 0)
        {
            pages.Add(string.Empty);
            links.Add([]);
            fields.Add([]);
        }

        // Yer imleri sayfa numarasıyla, PDF sayfa sırasıyla (sayfa aralığında numaralar atlanabilir).
        var index = new Dictionary<int, int>();
        for (int i = 0; i < document.Pages.Count; i++)
            index.TryAdd(document.Pages[i].Number, i);
        if (options.Signature is not null && options.Encrypted)
            throw new ReportDefinitionException(ReportText.Get("İmzalı PDF parola ya da izin kısıtıyla birlikte kullanılamaz."));
        if (options.PdfA == true)
        {
            if (options.Encrypted)
                throw new ReportDefinitionException(ReportText.Get("PDF/A parola ya da izin kısıtıyla birlikte kullanılamaz."));
            if (document.Pages.SelectMany(p => p.Elements).OfType<PrintedText>().Any(t => t.Lines.Any(l => l.Length > 0) && embedded.For(t) is null))
                throw new ReportDefinitionException(ReportText.Get("PDF/A için bütün yazı tipleri gömülü olmalı: rapora TrueType yazı tipi verin (Font, AddFonts)."));
        }

        if (tagged && document.Pages.SelectMany(p => p.Elements).OfType<PrintedText>().Any(t => t.Lines.Any(l => l.Length > 0) && embedded.For(t) is null))
            throw new ReportDefinitionException(ReportText.Get("Etiketli PDF (PDF/UA) için bütün yazı tipleri gömülü olmalı: rapora TrueType yazı tipi verin (Font, AddFonts)."));

        return PdfFile(
            pages, links, document.Bookmarks, number => index.GetValueOrDefault(number), document.PageWidth, document.PageHeight,
            options.Title ?? TitleOf(document), created ?? DateTimeOffset.UtcNow, embedded, images, options, tagged ? structure : null, document.Culture, fields, imports);
    }

    /// <summary>Form alanı (AcroForms): metin ya da onay kutusu; konum PDF koordinatında.</summary>
    private sealed record PdfField(PrintedField Field, PrintedElement Element, double PageHeight)
    {
        public double X1 => Element.X;

        public double Y1 => PageHeight - Element.Y - Element.Height;

        public double X2 => Element.X + Element.Width;

        public double Y2 => PageHeight - Element.Y;

        /// <summary>Nesne sayısı: alan (onay kutusunda + iki görünüm).</summary>
        public int Objects => Field.Kind == PrintedFieldKind.CheckBox ? 3 : 1;

        /// <summary>Seçenek düğmesi grubu (GroupId'li onay kutusu); yoksa <see langword="null"/>.</summary>
        public string? Group => Field is { Kind: PrintedFieldKind.CheckBox, GroupId: { Length: > 0 } id } ? id : null;
    }

    /// <summary>PDF ad sözdizimi (ayraçlar ve ASCII dışı karakterler #XX).</summary>
    private static string NameToken(string value) => string.Concat(Encoding.UTF8.GetBytes(value).Select(b =>
        b is > (byte)' ' and < 127 and not (byte)'#' and not (byte)'/' and not (byte)'(' and not (byte)')' and not (byte)'<' and not (byte)'>' and not (byte)'[' and not (byte)']' and not (byte)'{' and not (byte)'}' and not (byte)'%'
            ? ((char)b).ToString()
            : string.Create(CultureInfo.InvariantCulture, $"#{b:X2}")));

    private static void PdfElement(StringBuilder pdf, PrintedElement element, double pageHeight, PdfFonts fonts, PdfImages images, PdfImporter imports)
    {
        // PDF'te başlangıç sol alt köşe: y = sayfa yüksekliği - üstten uzaklık.
        double Flip(double y) => pageHeight - y;

        switch (element)
        {
            case PrintedRectangle rectangle:
                if (rectangle.Fill is { } fill)
                    Rect(pdf, rectangle.X, Flip(rectangle.Y + rectangle.Height), rectangle.Width, rectangle.Height, fill, fillOnly: true, 0);
                if (rectangle.BorderWidth > 0 && rectangle.BorderColor is { } border)
                    Rect(pdf, rectangle.X, Flip(rectangle.Y + rectangle.Height), rectangle.Width, rectangle.Height, border, fillOnly: false, rectangle.BorderWidth, rectangle.Dash);
                break;

            case PrintedPath path when path.Points.Count > 1:
            {
                var d = new StringBuilder();
                for (int i = 0; i < path.Points.Count; i++)
                    d.Append(CultureInfo.InvariantCulture, $"{N(path.X + path.Points[i].X)} {N(Flip(path.Y + path.Points[i].Y))} {(i == 0 ? "m" : "l")} ");
                if (path.Closed)
                    d.Append("h ");
                bool filled = path.Fill is not null;
                bool stroked = path.Stroke is not null && path.StrokeWidth > 0;
                if (!filled && !stroked)
                    break;
                pdf.Append("q 1 J 1 j ");
                if (filled)
                {
                    (double r, double g, double b) = TextLayout.Rgb(path.Fill);
                    pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} rg ");
                }

                if (stroked)
                    Stroke(pdf, path.Stroke!, path.StrokeWidth, path.Dash);
                pdf.Append(d).Append(filled && stroked ? "B" : filled ? "f" : "S").Append(" Q\n");
                break;
            }

            case PrintedPdfPage pdfPage when pdfPage.Data.Length > 0:
            {
                // Başka PDF'in sayfası: form nesnesi, kutuya oranı korunarak ortalanır.
                (string Resource, double[] Box)? form;
                try
                {
                    form = imports.Register(pdfPage.Data, pdfPage.PageIndex);
                }
                catch (Exception e) when (e is InvalidDataException or InvalidCastException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException)
                {
                    form = null;
                }

                if (form is not { } found)
                    break;
                double sourceWidth = Math.Max(1, found.Box[2] - found.Box[0]), sourceHeight = Math.Max(1, found.Box[3] - found.Box[1]);
                double zoom = Math.Min(pdfPage.Width / sourceWidth, pdfPage.Height / sourceHeight);
                double drawnWidth = sourceWidth * zoom, drawnHeight = sourceHeight * zoom;
                double left = pdfPage.X + ((pdfPage.Width - drawnWidth) / 2), bottom = Flip(pdfPage.Y + pdfPage.Height) + ((pdfPage.Height - drawnHeight) / 2);
                pdf.Append(CultureInfo.InvariantCulture, $"q {N(pdfPage.X)} {N(Flip(pdfPage.Y + pdfPage.Height))} {N(pdfPage.Width)} {N(pdfPage.Height)} re W n ")
                    .Append(CultureInfo.InvariantCulture, $"{zoom:0.######} 0 0 {zoom:0.######} {N(left - (found.Box[0] * zoom))} {N(bottom - (found.Box[1] * zoom))} cm /{found.Resource} Do Q\n");
                break;
            }

            case PrintedImage picture when images.For(picture) is { } image:
                // Kutuya kesilir; birim kare görüntü cm ile çizim dikdörtgenine ölçeklenir.
                pdf.Append(CultureInfo.InvariantCulture, $"q {N(picture.X)} {N(Flip(picture.Y + picture.Height))} {N(picture.Width)} {N(picture.Height)} re W n ")
                    .Append(CultureInfo.InvariantCulture, $"{N(picture.ImageWidth)} 0 0 {N(picture.ImageHeight)} {N(picture.X + picture.ImageX)} {N(Flip(picture.Y + picture.ImageY + picture.ImageHeight))} cm /{image.Resource} Do Q\n");
                break;

            case PrintedLine line:
                Stroke(pdf, line.Color, line.Thickness, line.Dash);
                pdf.Append(CultureInfo.InvariantCulture, $"{N(line.X)} {N(Flip(line.Y))} m {N(line.X + line.Width)} {N(Flip(line.Y + line.Height))} l S\n");
                break;

            case PrintedText text:
                if (text.Background is { } background)
                    Rect(pdf, text.X, Flip(text.Y + text.Height), text.Width, text.Height, background, fillOnly: true, 0);

                if (text.Lines.Count > 0)
                {
                    if (text.Angle is 90 or 180 or 270)
                    {
                        // Satırlar döndürülmüş kutuda (90 / 270'te genişlik ↔ yükseklik) yerel koordinatlarla çizilir; cm kutuya taşır.
                        bool sideways = text.Angle != 180;
                        PrintedText local = text with { X = 0, Y = 0, Width = sideways ? text.Height : text.Width, Height = sideways ? text.Width : text.Height, Angle = 0 };
                        double x = text.X, bottom = Flip(text.Y + text.Height), right = text.X + text.Width, top = bottom + text.Height;
                        string matrix = text.Angle switch
                        {
                            90 => $"0 1 -1 0 {N(right)} {N(bottom)}",
                            180 => $"-1 0 0 -1 {N(right)} {N(top)}",
                            _ => $"0 -1 1 0 {N(x)} {N(top)}",
                        };
                        pdf.Append("q ").Append(matrix).Append(" cm\n");
                        TextLines(pdf, local, y => local.Height - y, fonts);
                        pdf.Append("Q\n");
                    }
                    else if (text.Angle != 0)
                    {
                        // Başka açılar (filigran): kutu ortasının çevresinde döner, ölçüsü aynı.
                        PrintedText local = text with { X = 0, Y = 0, Angle = 0 };
                        double radians = text.Angle * Math.PI / 180, cos = Math.Cos(radians), sin = Math.Sin(radians);
                        double cx = text.X + (text.Width / 2), cy = Flip(text.Y + (text.Height / 2));
                        double e = cx - (text.Width / 2 * cos) + (text.Height / 2 * sin), f = cy - (text.Width / 2 * sin) - (text.Height / 2 * cos);
                        pdf.Append(CultureInfo.InvariantCulture, $"q {cos:0.#####} {sin:0.#####} {-sin:0.#####} {cos:0.#####} {N(e)} {N(f)} cm\n");
                        TextLines(pdf, local, y => local.Height - y, fonts);
                        pdf.Append("Q\n");
                    }
                    else
                    {
                        TextLines(pdf, text, Flip, fonts);
                    }
                }

                if (text.BorderWidth > 0)
                {
                    Stroke(pdf, text.BorderColor, text.BorderWidth, text.BorderDash);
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

    /// <summary>Metnin satırları (kutuya kesilir); <paramref name="flip"/> üstten uzaklığı PDF'in y'sine çevirir.</summary>
    private static void TextLines(StringBuilder pdf, PrintedText text, Func<double, double> flip, PdfFonts fonts)
    {
        double Flip(double y) => flip(y);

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
        EmbeddedFont? embedded = fonts.For(text);
        string font = embedded?.Resource ?? (text.Bold, text.Italic) switch
        {
            (true, true) => "F4",
            (true, false) => "F2",
            (false, true) => "F3",
            _ => "F1",
        };
        double ascent = embedded?.AscentRatio ?? 0.8;

        for (int i = 0; i < text.Lines.Count; i++)
        {
            string line = BidiText.Visual(text.Lines[i]);
            string content = embedded is null ? PdfFont.Prepare(line) : line;
            double width = embedded?.Face.Width(content, text.FontSize) ?? PdfFont.Width(content, text.Bold, text.FontSize);
            double x = text.Align switch
            {
                TextAlign.Center => text.X + ((text.Width - width) / 2),
                TextAlign.Right => text.X + text.Width - text.Padding - width,
                _ => text.X + text.Padding,
            };

            // Taban çizgisi: satırın üstünden yazı boyutunun ~%80'i (Helvetica'nın yükselişi) + satır aralığının yarısı.
            double baseline = top + (i * text.LineHeight) + ((text.LineHeight - text.FontSize) / 2) + (text.FontSize * ascent);
            pdf.Append(CultureInfo.InvariantCulture, $"BT /{font} {N(text.FontSize)} Tf {N(r)} {N(g)} {N(b)} rg {N(x)} {N(Flip(baseline))} Td ")
                .Append(embedded is null ? PdfString(content) : embedded.Encode(content)).Append(" Tj ET\n");

            // Altı / üstü çizili: satırın genişliğinde, yazı rengiyle.
            if ((text.Underline || text.Strikeout) && width > 0)
            {
                double thickness = Math.Max(0.4, text.FontSize * 0.06);
                pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} RG {N(thickness)} w [] 0 d\n");
                if (text.Underline)
                    pdf.Append(CultureInfo.InvariantCulture, $"{N(x)} {N(Flip(baseline + (text.FontSize * 0.12)))} m {N(x + width)} {N(Flip(baseline + (text.FontSize * 0.12)))} l S\n");
                if (text.Strikeout)
                    pdf.Append(CultureInfo.InvariantCulture, $"{N(x)} {N(Flip(baseline - (text.FontSize * 0.28)))} m {N(x + width)} {N(Flip(baseline - (text.FontSize * 0.28)))} l S\n");
            }
        }

        pdf.Append("Q\n");
    }

    private static void Rect(StringBuilder pdf, double x, double y, double width, double height, string color, bool fillOnly, double lineWidth, LineDash dash = LineDash.Solid)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        if (fillOnly)
            pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} rg {N(x)} {N(y)} {N(width)} {N(height)} re f\n");
        else
            pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} RG {N(lineWidth)} w {DashPattern(dash, lineWidth)} {N(x)} {N(y)} {N(width)} {N(height)} re S\n");
    }

    private static void Stroke(StringBuilder pdf, string color, double width, LineDash dash = LineDash.Solid)
    {
        (double r, double g, double b) = TextLayout.Rgb(color);
        pdf.Append(CultureInfo.InvariantCulture, $"{N(r)} {N(g)} {N(b)} RG {N(width)} w {DashPattern(dash, width)}\n");
    }

    /// <summary>PDF kesik çizgi deseni (d işleci; düz çizgide sıfırlanır), kalınlıkla orantılı.</summary>
    private static string DashPattern(LineDash dash, double width)
    {
        double w = Math.Max(0.5, width);
        return dash switch
        {
            LineDash.Dash => $"[{N(w * 3)} {N(w * 2)}] 0 d",
            LineDash.Dot => $"[{N(w)} {N(w * 1.5)}] 0 d",
            LineDash.DashDot => $"[{N(w * 3)} {N(w * 1.5)} {N(w)} {N(w * 1.5)}] 0 d",
            _ => "[] 0 d",
        };
    }

    /// <summary>HTML / CSS kenarlık biçimi.</summary>
    private static string CssDash(LineDash dash) => dash switch
    {
        LineDash.Dash => "dashed",
        LineDash.Dot or LineDash.DashDot => "dotted",
        _ => "solid",
    };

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

    /// <summary>Bağlantı alanı (PDF koordinatı): adres ya da belgedeki hedef (sayfa sırası, üst konum).</summary>
    private sealed record PdfLink(double X1, double Y1, double X2, double Y2, string? Uri, int Page, double Top);

    /// <summary>PDF adresi: ASCII dışı karakterler yüzde kodlu, parantez ve ters bölü kaçışlı.</summary>
    private static string PdfUri(string uri)
    {
        var builder = new StringBuilder("(");
        foreach (byte b in Encoding.UTF8.GetBytes(uri))
        {
            if (b is < 0x21 or > 0x7E)
                builder.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            else if (b is (byte)'(' or (byte)')' or (byte)'\\')
                builder.Append('\\').Append((char)b);
            else
                builder.Append((char)b);
        }

        return builder.Append(')').ToString();
    }

    /// <summary>Nesneler, çapraz başvuru tablosu ve trailer.</summary>
    private static byte[] PdfFile(
        List<string> pages, List<List<PdfLink>> links, IReadOnlyList<PrintedBookmark> bookmarks, Func<int, int> pageIndex, double width, double height,
        string title, DateTimeOffset created, PdfFonts embedded, PdfImages images, PdfExportOptions options,
        List<List<(string Tag, string? Alt)>>? structure = null, string? language = null, List<List<PdfField>>? fields = null, PdfImporter? imports = null)
    {
        // Belge kimliği: içerikten (aynı girdi aynı kimlik); şifreleme anahtarına da girer.
        byte[] id = System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(
            $"{title}|{created.UtcTicks.ToString(CultureInfo.InvariantCulture)}|{pages.Count.ToString(CultureInfo.InvariantCulture)}|{string.Concat(pages.Select(p => p.Length.ToString(CultureInfo.InvariantCulture) + ","))}"));
        PdfEncryption? encryption = options.Encrypted
            ? PdfEncryption.Create(options.UserPassword, options.OwnerPassword, PdfEncryption.PermissionsOf(options), id)
            : null;
        int encryptObject = 0; // şifreleme sözlüğünün nesnesi (dizeleri şifrelenmez)

        using var output = new MemoryStream();
        var offsets = new List<long> { 0 };

        void Write(string text) => output.Write(Encoding.Latin1.GetBytes(text));

        void Object(int number, string body)
        {
            while (offsets.Count <= number)
                offsets.Add(0);
            offsets[number] = output.Position;
            if (encryption is not null && number != encryptObject)
                body = encryption.EncryptStrings(number, body);
            Write($"{number} 0 obj\n{body}\nendobj\n");
        }

        void Stream(int number, byte[] data, string extra = "")
        {
            if (encryption is not null)
                data = encryption.Encrypt(number, data);
            while (offsets.Count <= number)
                offsets.Add(0);
            offsets[number] = output.Position;
            Write($"{number} 0 obj\n<< /Length {data.Length} /Filter /FlateDecode{extra} >>\nstream\n");
            output.Write(data);
            Write("\nendstream\nendobj\n");
        }

        void Raw(int number, byte[] data, string dictionary)
        {
            if (encryption is not null)
                data = encryption.Encrypt(number, data);
            while (offsets.Count <= number)
                offsets.Add(0);
            offsets[number] = output.Position;
            Write($"{number} 0 obj\n<< {dictionary} /Length {data.Length} >>\nstream\n");
            output.Write(data);
            Write("\nendstream\nendobj\n");
        }

        Write("%PDF-1.7\n%âãÏÓ\n");

        const int catalog = 1, pagesObject = 2, info = 3, firstFont = 4; // 4 yazı tipi: 4-7
        string[] fonts = ["Helvetica", "Helvetica-Bold", "Helvetica-Oblique", "Helvetica-BoldOblique"];
        int firstEmbedded = firstFont + fonts.Length; // gömülü yazı tipi başına 5 nesne
        int firstImage = firstEmbedded + (embedded.Used.Count * 5); // görüntü başına 1 nesne, saydamlık maskesi varsa 2
        int firstPage = firstImage + images.Used.Sum(i => i.Mask is null ? 1 : 2);
        string kids = string.Join(' ', Enumerable.Range(0, pages.Count).Select(i => $"{firstPage + (i * 2)} 0 R"));

        int firstOutline = firstPage + (pages.Count * 2); // anahat kökü, sonra yer imleri (önce-kök sırasıyla)
        string PageRef(int index) => $"{firstPage + (Math.Clamp(index, 0, pages.Count - 1) * 2)} 0 R";

        // PDF/A: anahattan sonra XMP ve ICC nesneleri.
        static int Marks(IReadOnlyList<PrintedBookmark> list) => list.Sum(b => 1 + Marks(b.Children));
        // Anahattan sonraki nesneler sırayla: XMP (PDF/A ya da etiketli), ICC (PDF/A), imza alanı ve değeri, yapı ağacı.
        bool archive = options.PdfA == true;
        bool tagged = structure is not null;
        PdfSignatureOptions? signing = options.Signature;
        int nextObject = firstOutline + (bookmarks.Count > 0 ? 1 + Marks(bookmarks) : 0);
        int metadataObject = archive || tagged ? nextObject++ : 0;
        int profileObject = archive ? nextObject++ : 0;
        int signatureField = signing is not null ? nextObject++ : 0;
        int signatureValue = signing is not null ? nextObject++ : 0;
        int structRoot = 0, documentElement = 0, parentTree = 0, firstElement = 0;
        if (structure is not null)
        {
            structRoot = nextObject++;
            documentElement = nextObject++;
            parentTree = nextObject++;
            firstElement = nextObject;
            nextObject += structure.Sum(p => p.Count);
        }

        // Form alanları: sayfa sırasıyla, alan başına nesne (onay kutusunda iki görünüm daha).
        fields ??= [];
        var fieldObjects = new List<(int Page, PdfField Field, int Number)>();
        for (int p = 0; p < fields.Count; p++)
        {
            foreach (PdfField field in fields[p])
            {
                fieldObjects.Add((p, field, nextObject));
                nextObject += field.Objects;
            }
        }

        // Aynı GroupId'li onay kutuları tek seçenek düğmesi alanı: grup başına üst alan, kutular onun widget'ları.
        var radioGroups = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((_, PdfField field, _) in fieldObjects)
        {
            if (field.Group is { } group && !radioGroups.ContainsKey(group))
                radioGroups[group] = nextObject++;
        }

        string archiveEntries = (archive || tagged ? $" /Metadata {metadataObject} 0 R" : string.Empty)
            + (archive
                ? $" /OutputIntents [<< /Type /OutputIntent /S /GTS_PDFA1 /OutputConditionIdentifier (sRGB IEC61966-2.1) /Info (sRGB IEC61966-2.1) /DestOutputProfile {profileObject} 0 R >>]"
                : string.Empty);
        if (signing is not null || fieldObjects.Count > 0)
        {
            string formFields = string.Join(' ', (signing is not null ? [signatureField] : Array.Empty<int>())
                .Concat(fieldObjects.Where(f => f.Field.Group is null).Select(f => f.Number)).Concat(radioGroups.Values).Select(n => $"{n} 0 R"));
            archiveEntries += $" /AcroForm << /Fields [{formFields}]"
                + (fieldObjects.Count > 0 ? $" /NeedAppearances true /DA (/Helv 0 Tf 0 g) /DR << /Font << /Helv {firstFont} 0 R /ZaDb << /Type /Font /Subtype /Type1 /BaseFont /ZapfDingbats >> >> >>" : string.Empty)
                + (signing is not null ? " /SigFlags 3" : string.Empty) + " >>";
        }
        if (tagged)
        {
            archiveEntries += $" /MarkInfo << /Marked true >> /StructTreeRoot {structRoot} 0 R /ViewerPreferences << /DisplayDocTitle true >>";
            if (!string.IsNullOrWhiteSpace(language))
                archiveEntries += $" /Lang {TextString(language)}";
        }
        Object(catalog, bookmarks.Count > 0
            ? $"<< /Type /Catalog /Pages {pagesObject} 0 R /Outlines {firstOutline} 0 R{(options.ShowDocumentMap != false ? " /PageMode /UseOutlines" : string.Empty)}{archiveEntries} >>"
            : $"<< /Type /Catalog /Pages {pagesObject} 0 R{archiveEntries} >>");
        Object(pagesObject, $"<< /Type /Pages /Kids [{kids}] /Count {pages.Count} >>");
        var information = new StringBuilder("<< /Title ").Append(TextString(title));
        foreach ((string key, string? value) in new[] { ("Author", options.Author), ("Subject", options.Subject), ("Keywords", options.Keywords), ("Creator", options.Creator) })
        {
            if (!string.IsNullOrWhiteSpace(value))
                information.Append(" /").Append(key).Append(' ').Append(TextString(value));
        }

        information.Append(CultureInfo.InvariantCulture, $" /Producer (CanFx.Reporting) /CreationDate (D:{created.UtcDateTime:yyyyMMddHHmmss}Z) >>");
        Object(info, information.ToString());
        for (int f = 0; f < fonts.Length; f++)
            Object(firstFont + f, $"<< /Type /Font /Subtype /Type1 /BaseFont /{fonts[f]} /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences {PdfFont.Differences} >> >>");

        for (int e = 0; e < embedded.Used.Count; e++)
            WriteEmbedded(embedded.Used[e], firstEmbedded + (e * 5), Object, Stream);

        var xobjects = new StringBuilder();
        int next = firstImage;
        foreach (PdfImage image in images.Used)
        {
            string common = $"/Type /XObject /Subtype /Image /Width {image.Width} /Height {image.Height} /BitsPerComponent 8";
            if (image.Mask is { } mask)
            {
                Raw(next, image.Data, $"{common} {image.Dictionary} /SMask {next + 1} 0 R");
                Raw(next + 1, mask, $"{common} /ColorSpace /DeviceGray /Filter /FlateDecode");
            }
            else
            {
                Raw(next, image.Data, $"{common} {image.Dictionary}");
            }

            xobjects.Append(CultureInfo.InvariantCulture, $"/{image.Resource} {next} 0 R ");
            next += image.Mask is null ? 1 : 2;
        }

        // İçe aktarılan PDF sayfaları: form nesneleri ve kaynakları en sona (numaraları buradan).
        if (imports is { IsEmpty: false })
        {
            nextObject = imports.Build(nextObject);
            foreach ((int number, string body, byte[]? data) in imports.Objects)
            {
                if (data is null)
                    Object(number, body);
                else
                    Raw(number, data, body);
            }

            foreach ((string resource, int number) in imports.Forms)
                xobjects.Append(CultureInfo.InvariantCulture, $"/{resource} {number} 0 R ");
        }

        string mediaBox = $"[0 0 {N(width)} {N(height)}]";
        // PDF/A'da gömülmeyen standart yazı tipleri kaynaklarda yer almaz (hepsi gömülü olmalı).
        string resources = string.Join(' ', (archive ? [] : fonts).Select((_, f) => $"/F{f + 1} {firstFont + f} 0 R")
            .Concat(embedded.Used.Select((font, e) => $"/{font.Resource} {firstEmbedded + (e * 5)} 0 R")));
        for (int i = 0; i < pages.Count; i++)
        {
            int page = firstPage + (i * 2);
            var annots = new StringBuilder();
            foreach (PdfLink link in links[i])
            {
                annots.Append(CultureInfo.InvariantCulture, $"<< /Type /Annot /Subtype /Link /F 4 /Rect [{N(link.X1)} {N(link.Y1)} {N(link.X2)} {N(link.Y2)}] /Border [0 0 0] ");
                annots.Append(link.Uri is { } uri
                    ? $"/A << /S /URI /URI {PdfUri(uri)} >> >> "
                    : $"/Dest [{PageRef(link.Page)} /XYZ 0 {N(link.Top)} null] >> ");
            }

            if (signing is not null && i == 0)
                annots.Append(CultureInfo.InvariantCulture, $"{signatureField} 0 R ");
            foreach ((int fieldPage, _, int number) in fieldObjects)
            {
                if (fieldPage == i)
                    annots.Append(CultureInfo.InvariantCulture, $"{number} 0 R ");
            }
            string tagging = tagged ? string.Create(CultureInfo.InvariantCulture, $" /StructParents {i} /Tabs /S") : string.Empty;
            Object(page, $"<< /Type /Page /Parent {pagesObject} 0 R /MediaBox {mediaBox} /Resources << /Font << {resources} >>{(xobjects.Length > 0 ? $" /XObject << {xobjects}>>" : string.Empty)} >>{(annots.Length > 0 ? $" /Annots [{annots}]" : string.Empty)}{tagging} /Contents {page + 1} 0 R >>");
            Stream(page + 1, Compress(Encoding.Latin1.GetBytes(pages[i])));
        }

        // Form alanları (AcroForms): metin alanı değeriyle, onay kutusu işaretli / boş görünümüyle (NeedAppearances: okuyucu çizer).
        foreach ((int fieldPage, PdfField field, int number) in fieldObjects)
        {
            string rect = $"[{N(field.X1)} {N(field.Y1)} {N(field.X2)} {N(field.Y2)}]";
            string pageRef = PageRef(fieldPage);
            if (field.Field.Kind == PrintedFieldKind.Text)
            {
                var text = field.Element as PrintedText;
                (double r, double g, double b) = TextLayout.Rgb(text?.Color);
                bool multiline = (text?.Lines.Count ?? 1) > 1 || (field.Field.Value?.Contains('\n', StringComparison.Ordinal) ?? false);
                int flags = (field.Field.ReadOnly ? 1 : 0) | (multiline ? 4096 : 0);
                int quadding = text?.Align switch { TextAlign.Center => 1, TextAlign.Right => 2, _ => 0 };
                string value = TextString(field.Field.Value ?? string.Empty);
                Object(number, $"<< /Type /Annot /Subtype /Widget /FT /Tx /T {TextString(field.Field.Name)} /V {value} /DV {value} /Rect {rect} /F 4 /P {pageRef} /DA (/Helv {N(text?.FontSize ?? 9)} Tf {N(r)} {N(g)} {N(b)} rg) /Q {quadding} /Ff {flags} >>");
            }
            else if (field.Group is { } group)
            {
                // Seçenek düğmesi: açık durumun adı alanın adı; görünüm daire içinde nokta.
                string on = NameToken(field.Field.Name), state = field.Field.Checked ? on : "Off";
                double w = field.Element.Width, h = field.Element.Height;
                (double r, double g, double b) = TextLayout.Rgb((field.Element as PrintedRectangle)?.BorderColor ?? "#000000");
                Object(number, $"<< /Type /Annot /Subtype /Widget /Parent {radioGroups[group]} 0 R /AS /{state} /Rect {rect} /F 4 /P {pageRef}"
                    + $" /MK << /CA (l) >> /DA (/ZaDb 0 Tf {N(r)} {N(g)} {N(b)} rg) /AP << /N << /{on} {number + 1} 0 R /Off {number + 2} 0 R >> >> >>");
                double cx = w / 2, cy = h / 2, radius = Math.Min(w, h) * 0.25, k = radius * 0.5523;
                string dot = $"q {N(r)} {N(g)} {N(b)} rg {N(cx + radius)} {N(cy)} m {N(cx + radius)} {N(cy + k)} {N(cx + k)} {N(cy + radius)} {N(cx)} {N(cy + radius)} c "
                    + $"{N(cx - k)} {N(cy + radius)} {N(cx - radius)} {N(cy + k)} {N(cx - radius)} {N(cy)} c {N(cx - radius)} {N(cy - k)} {N(cx - k)} {N(cy - radius)} {N(cx)} {N(cy - radius)} c "
                    + $"{N(cx + k)} {N(cy - radius)} {N(cx + radius)} {N(cy - k)} {N(cx + radius)} {N(cy)} c f Q";
                string box = $"/Type /XObject /Subtype /Form /BBox [0 0 {N(w)} {N(h)}]";
                Raw(number + 1, Encoding.Latin1.GetBytes(dot), box);
                Raw(number + 2, [], box);
            }
            else
            {
                string state = field.Field.Checked ? "Yes" : "Off";
                double w = field.Element.Width, h = field.Element.Height;
                (double r, double g, double b) = TextLayout.Rgb((field.Element as PrintedRectangle)?.BorderColor ?? "#000000");
                Object(number, $"<< /Type /Annot /Subtype /Widget /FT /Btn /T {TextString(field.Field.Name)} /V /{state} /AS /{state} /Rect {rect} /F 4 /P {pageRef}"
                    + $"{(field.Field.ReadOnly ? " /Ff 1" : string.Empty)} /MK << /CA (4) >> /DA (/ZaDb 0 Tf {N(r)} {N(g)} {N(b)} rg) /AP << /N << /Yes {number + 1} 0 R /Off {number + 2} 0 R >> >> >>");
                string check = $"q {N(r)} {N(g)} {N(b)} RG {N(Math.Max(0.8, w / 8))} w 1 J 1 j {N(w * 0.2)} {N(h - (w * 0.52))} m {N(w * 0.42)} {N(h - (w * 0.76))} l {N(w * 0.8)} {N(h - (w * 0.24))} l S Q";
                string box = $"/Type /XObject /Subtype /Form /BBox [0 0 {N(w)} {N(h)}]";
                Raw(number + 1, Encoding.Latin1.GetBytes(check), box);
                Raw(number + 2, [], box);
            }
        }

        // Seçenek düğmesi grupları: değer işaretli kutunun durumu (yoksa Off); hepsi salt okunursa grup da.
        foreach ((string group, int parent) in radioGroups)
        {
            var members = fieldObjects.Where(f => f.Field.Group == group).ToList();
            string value = members.FirstOrDefault(f => f.Field.Field.Checked) is { Field: not null } chosen ? NameToken(chosen.Field.Field.Name) : "Off";
            int flags = 32768 | 16384 | (members.All(f => f.Field.Field.ReadOnly) ? 1 : 0); // Radio, NoToggleToOff
            Object(parent, $"<< /FT /Btn /T {TextString(group)} /Ff {flags} /V /{value} /DV /{value} /Kids [{string.Join(' ', members.Select(f => $"{f.Number} 0 R"))}] >>");
        }

        if (bookmarks.Count > 0)
        {
            // Anahat: her yer imine bir nesne; kardeşler Prev / Next, alt öğeler First / Last, Count açık alt öğe sayısı.
            int nextOutline = firstOutline + 1;
            int Total(IReadOnlyList<PrintedBookmark> list) => list.Sum(b => 1 + Total(b.Children));

            (int First, int Last) Outline(IReadOnlyList<PrintedBookmark> list, int parent)
            {
                int[] numbers = new int[list.Count];
                for (int k = 0; k < list.Count; k++)
                {
                    numbers[k] = nextOutline;
                    nextOutline += 1 + Total(list[k].Children);
                }

                for (int k = 0; k < list.Count; k++)
                {
                    PrintedBookmark mark = list[k];
                    var body = new StringBuilder($"<< /Title {TextString(mark.Text)} /Parent {parent} 0 R");
                    if (k > 0)
                        body.Append(CultureInfo.InvariantCulture, $" /Prev {numbers[k - 1]} 0 R");
                    if (k < list.Count - 1)
                        body.Append(CultureInfo.InvariantCulture, $" /Next {numbers[k + 1]} 0 R");
                    if (mark.Children.Count > 0)
                    {
                        int saved = nextOutline;
                        nextOutline = numbers[k] + 1;
                        (int first, int last) = Outline(mark.Children, numbers[k]);
                        nextOutline = saved;
                        body.Append(CultureInfo.InvariantCulture, $" /First {first} 0 R /Last {last} 0 R /Count {Total(mark.Children)}");
                    }

                    body.Append(CultureInfo.InvariantCulture, $" /Dest [{PageRef(pageIndex(mark.Page))} /XYZ 0 {N(height - mark.Y)} null] >>");
                    Object(numbers[k], body.ToString());
                }

                return (numbers[0], numbers[^1]);
            }

            (int top, int bottom) = Outline(bookmarks, firstOutline);
            Object(firstOutline, $"<< /Type /Outlines /First {top} 0 R /Last {bottom} 0 R /Count {Total(bookmarks)} >>");
        }

        if (archive || tagged)
            Raw(metadataObject, Encoding.UTF8.GetBytes(PdfArchive.Metadata(title, options, created, "CanFx.Reporting")), "/Type /Metadata /Subtype /XML");
        if (archive)
            Raw(profileObject, Compress(PdfArchive.SrgbProfile()), "/N 3 /Filter /FlateDecode");

        // Yapı ağacı: kök → belge → sayfa sırasıyla paragraf / şekil öğeleri (MCID ile içerikteki işaretli bölüme bağlı).
        if (structure is not null)
        {
            var structKids = new StringBuilder();
            var nums = new StringBuilder();
            int element = firstElement;
            for (int p = 0; p < structure.Count; p++)
            {
                nums.Append(CultureInfo.InvariantCulture, $"{p} [");
                for (int m = 0; m < structure[p].Count; m++)
                {
                    (string tag, string? alt) = structure[p][m];
                    string altText = alt is null ? string.Empty : $" /Alt {TextString(alt)}";
                    Object(element, string.Create(CultureInfo.InvariantCulture, $"<< /Type /StructElem /S /{tag} /P {documentElement} 0 R /Pg {firstPage + (p * 2)} 0 R /K {m}{altText} >>"));
                    structKids.Append(CultureInfo.InvariantCulture, $"{element} 0 R ");
                    nums.Append(CultureInfo.InvariantCulture, $"{element} 0 R ");
                    element++;
                }

                nums.Append("] ");
            }

            Object(structRoot, string.Create(CultureInfo.InvariantCulture, $"<< /Type /StructTreeRoot /K [{documentElement} 0 R] /ParentTree {parentTree} 0 R /ParentTreeNextKey {structure.Count} >>"));
            Object(documentElement, $"<< /Type /StructElem /S /Document /P {structRoot} 0 R /K [{structKids}] >>");
            Object(parentTree, $"<< /Nums [{nums}] >>");
        }

        // İmza sözlüğü: ByteRange ve Contents yer tutucu; dosya bitince doldurulur.
        const string byteRangeHolder = "[0 0000000000 0000000000 0000000000]";
        long byteRangeAt = 0, contentsAt = 0;
        if (signing is not null)
        {
            Object(signatureField, $"<< /Type /Annot /Subtype /Widget /FT /Sig /F 132 /Rect [0 0 0 0] /T {TextString("Signature1")} /V {signatureValue} 0 R /P {firstPage} 0 R >>");
            var signature = new StringBuilder("<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached");
            foreach ((string key, string? value) in new[] { ("Name", signing.Name ?? signing.Certificate.GetNameInfo(System.Security.Cryptography.X509Certificates.X509NameType.SimpleName, false)), ("Reason", signing.Reason), ("Location", signing.Location), ("ContactInfo", signing.ContactInfo) })
            {
                if (!string.IsNullOrWhiteSpace(value))
                    signature.Append(" /").Append(key).Append(' ').Append(TextString(value));
            }

            signature.Append(CultureInfo.InvariantCulture, $" /M (D:{created.UtcDateTime:yyyyMMddHHmmss}Z) /ByteRange ");
            string head = $"{signatureValue} 0 obj\n{signature}";
            byteRangeAt = output.Position + Encoding.Latin1.GetByteCount(head);
            signature.Append(byteRangeHolder).Append(" /Contents ");
            contentsAt = output.Position + Encoding.Latin1.GetByteCount($"{signatureValue} 0 obj\n{signature}");
            signature.Append('<').Append('0', PdfSigner.Reserved * 2).Append("> >>");
            Object(signatureValue, signature.ToString());
        }

        if (encryption is not null)
        {
            encryptObject = offsets.Count;
            Object(encryptObject, encryption.Dictionary);
        }

        long xref = output.Position;
        var table = new StringBuilder();
        table.Append(CultureInfo.InvariantCulture, $"xref\n0 {offsets.Count}\n");
        table.Append("0000000000 65535 f \n");
        for (int i = 1; i < offsets.Count; i++)
            table.Append(offsets[i].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        string hexId = Convert.ToHexString(id);
        table.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {offsets.Count} /Root {catalog} 0 R /Info {info} 0 R");
        if (encryption is not null)
            table.Append(CultureInfo.InvariantCulture, $" /Encrypt {encryptObject} 0 R");
        table.Append(CultureInfo.InvariantCulture, $" /ID [<{hexId}> <{hexId}>] >>\nstartxref\n{xref}\n%%EOF\n");
        Write(table.ToString());
        byte[] file = output.ToArray();
        if (signing is null)
            return file;

        // ByteRange: /Contents değerinin (< … >) iki yanı; imza bu baytların ayrık CMS imzası.
        long gapStart = contentsAt, gapEnd = contentsAt + (PdfSigner.Reserved * 2) + 2;
        string range = string.Create(CultureInfo.InvariantCulture, $"[0 {gapStart:D10} {gapEnd:D10} {file.Length - gapEnd:D10}]");
        Encoding.Latin1.GetBytes(range).CopyTo(file, byteRangeAt);
        byte[] signed = [.. file.AsSpan(0, (int)gapStart), .. file.AsSpan((int)gapEnd)];
        byte[] cms = PdfSigner.Sign(signed, signing, created);
        Encoding.Latin1.GetBytes(Convert.ToHexString(cms)).CopyTo(file, gapStart + 1);
        return file;
    }

    /// <summary>
    /// Gömülü TrueType: Type0 (Identity-H) → CIDFontType2 (genişlikler /W, CIDToGIDMap /Identity) → FontDescriptor →
    /// FontFile2 (alt küme) ve ToUnicode CMap.
    /// </summary>
    private static void WriteEmbedded(EmbeddedFont font, int first, Action<int, string> obj, Action<int, byte[], string> stream)
    {
        TrueTypeFont face = font.Face;
        int type0 = first, cid = first + 1, descriptor = first + 2, file = first + 3, toUnicode = first + 4;
        byte[] subset = face.Subset(font.Glyphs.Keys);
        string baseFont = $"{SubsetTag(font)}+{face.PostScriptName}";
        double scale = 1000.0 / face.UnitsPerEm;
        string W(int glyph) => N(face.Advance(glyph) * scale);

        obj(type0, $"<< /Type /Font /Subtype /Type0 /BaseFont /{baseFont} /Encoding /Identity-H /DescendantFonts [{cid} 0 R] /ToUnicode {toUnicode} 0 R >>");
        string widths = string.Join(' ', font.Glyphs.Keys.Select(g => $"{g} [{W(g)}]"));
        obj(cid, $"<< /Type /Font /Subtype /CIDFontType2 /BaseFont /{baseFont} /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /FontDescriptor {descriptor} 0 R /DW {W(0)} /W [{widths}] /CIDToGIDMap /Identity >>");
        int flags = 32 | (face.IsItalic || face.ItalicAngle != 0 ? 64 : 0);
        obj(descriptor, string.Create(CultureInfo.InvariantCulture,
            $"<< /Type /FontDescriptor /FontName /{baseFont} /Flags {flags} /FontBBox [{N(face.XMin * scale)} {N(face.YMin * scale)} {N(face.XMax * scale)} {N(face.YMax * scale)}] /ItalicAngle {N(face.ItalicAngle)} /Ascent {N(face.Ascender * scale)} /Descent {N(face.Descender * scale)} /CapHeight {N(face.CapHeight * scale)} /StemV {(face.IsBold ? 120 : 80)} /FontFile2 {file} 0 R >>"));
        stream(file, Compress(subset), $" /Length1 {subset.Length}");
        stream(toUnicode, Compress(Encoding.ASCII.GetBytes(ToUnicode(font))), string.Empty);
    }

    /// <summary>Glif → Unicode eşlemesi (metin seçme, kopyalama, arama).</summary>
    private static string ToUnicode(EmbeddedFont font)
    {
        var cmap = new StringBuilder()
            .Append("/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n")
            .Append("/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n")
            .Append("/CMapName /Adobe-Identity-UCS def\n/CMapType 2 def\n")
            .Append("1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n");
        var entries = font.Glyphs.Where(p => p.Key > 0).ToList();
        for (int start = 0; start < entries.Count; start += 100)
        {
            List<KeyValuePair<int, int>> block = entries.GetRange(start, Math.Min(100, entries.Count - start));
            cmap.Append(CultureInfo.InvariantCulture, $"{block.Count} beginbfchar\n");
            foreach ((int glyph, int codePoint) in block)
            {
                cmap.Append(CultureInfo.InvariantCulture, $"<{glyph:X4}> <");
                foreach (char c in char.ConvertFromUtf32(codePoint))
                    cmap.Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                cmap.Append(">\n");
            }

            cmap.Append("endbfchar\n");
        }

        return cmap.Append("endcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n").ToString();
    }

    /// <summary>Alt küme etiketi: altı büyük harf (gliflerden; aynı alt küme aynı etiketi alır).</summary>
    private static string SubsetTag(EmbeddedFont font)
    {
        uint hash = 2166136261;
        foreach (char c in font.Face.PostScriptName)
            hash = unchecked((hash ^ c) * 16777619);
        foreach (int glyph in font.Glyphs.Keys)
            hash = unchecked((hash ^ (uint)glyph) * 16777619);
        var tag = new char[6];
        for (int i = 0; i < 6; i++)
        {
            tag[i] = (char)('A' + (hash % 26));
            hash /= 26;
        }

        return new string(tag);
    }

    /// <summary>Belgede kullanılan gömülü yazı tipleri (kesim başına bir tane; kaynak adı /E1, /E2 ...).</summary>
    private sealed class PdfFonts(ReportFontCollection fonts)
    {
        private readonly Dictionary<TrueTypeFont, EmbeddedFont> _faces = new();

        public List<EmbeddedFont> Used { get; } = [];

        public EmbeddedFont? For(PrintedText text)
        {
            if (fonts.Face(text.FontFamily, text.Bold, text.Italic) is not { } face)
                return null;
            if (!_faces.TryGetValue(face, out EmbeddedFont? font))
            {
                font = new EmbeddedFont(face, $"E{Used.Count + 1}");
                _faces[face] = font;
                Used.Add(font);
            }

            return font;
        }
    }

    private sealed class EmbeddedFont(TrueTypeFont face, string resource)
    {
        public TrueTypeFont Face => face;

        public string Resource => resource;

        /// <summary>Kullanılan glifler → karakter (ToUnicode).</summary>
        public SortedDictionary<int, int> Glyphs { get; } = new();

        /// <summary>Taban çizgisinin yazı boyutuna oranı (yükseliş / (yükseliş + iniş)).</summary>
        public double AscentRatio => face.Ascender - face.Descender > 0 ? (double)face.Ascender / (face.Ascender - face.Descender) : 0.8;

        /// <summary>Metin → glif numaraları (iki bayt, onaltılık).</summary>
        public string Encode(string text)
        {
            var hex = new StringBuilder("<");
            foreach (Rune rune in text.EnumerateRunes())
            {
                int glyph = face.GlyphId(rune.Value);
                Glyphs.TryAdd(glyph, rune.Value);
                hex.Append(glyph.ToString("X4", CultureInfo.InvariantCulture));
            }

            return hex.Append('>').ToString();
        }
    }

    /// <summary>Belgenin görüntüleri: aynı içerik bir kez gömülür. PNG çözülüp (RGB + alfa maskesi) sıkıştırılır, JPEG olduğu gibi.</summary>
    private sealed class PdfImages
    {
        private readonly Dictionary<string, PdfImage?> _byContent = new(StringComparer.Ordinal);

        public List<PdfImage> Used { get; } = [];

        public PdfImage? For(PrintedImage image)
        {
            if (image.Data.Length == 0)
                return null;
            string key = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(image.Data));
            if (!_byContent.TryGetValue(key, out PdfImage? found))
            {
                found = Create(image.Data, $"Im{Used.Count + 1}");
                if (found is not null)
                    Used.Add(found);
                _byContent[key] = found;
            }

            return found;
        }

        private static PdfImage? Create(byte[] data, string resource)
        {
            if (ReportImage.Jpeg(data) is { Width: > 0, Height: > 0 } jpeg)
            {
                string space = jpeg.Components switch
                {
                    1 => "/DeviceGray",
                    4 => "/DeviceCMYK" + (jpeg.Adobe ? " /Decode [1 0 1 0 1 0 1 0]" : string.Empty), // Adobe CMYK ters kaydedilir
                    _ => "/DeviceRGB",
                };
                return new PdfImage(resource, jpeg.Width, jpeg.Height, $"/ColorSpace {space} /Filter /DCTDecode", data, null);
            }

            if (ReportImage.TryDecodePng(data, out int width, out int height, out byte[] rgb, out byte[]? alpha))
                return new PdfImage(resource, width, height, "/ColorSpace /DeviceRGB /Filter /FlateDecode", Compress(rgb), alpha is null ? null : Compress(alpha));

            return null; // GIF, BMP: PDF'te çizilmez
        }
    }

    /// <param name="Resource">Sayfa kaynağı adı (<c>Im1</c>).</param>
    /// <param name="Width">Genişlik (piksel).</param>
    /// <param name="Height">Yükseklik (piksel).</param>
    /// <param name="Dictionary">Renk uzayı ve süzgeç.</param>
    /// <param name="Data">Akışın baytları (sıkıştırılmış ya da JPEG).</param>
    /// <param name="Mask">Saydamlık maskesi (sıkıştırılmış, 8 bit gri) ya da null.</param>
    private sealed record PdfImage(string Resource, int Width, int Height, string Dictionary, byte[] Data, byte[]? Mask);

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
