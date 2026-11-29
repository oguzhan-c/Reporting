// SkiaReportImageRenderer.cs: Sayfalanmış belgeyi SkiaSharp ile PNG / JPEG'e çizer (PDF çıktısıyla aynı yerleşim).
using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using CanFx.Reporting.Documents;
using SkiaSharp;

namespace CanFx.Reporting.Skia;

/// <summary>Skia görüntü çizicisinin seçenekleri.</summary>
public sealed class SkiaImageExportOptions
{
    /// <summary>
    /// Raporda yazı tipi verilmemiş metin için sistem yazı tipleri (sırayla denenir). Satırlar Helvetica ölçüleriyle
    /// kaydırıldığından aynı ölçülü aileler (Arial, Liberation Sans, Arimo) önce gelir.
    /// </summary>
    public IList<string> FallbackFamilies { get; } = ["Helvetica", "Arial", "Liberation Sans", "Arimo", "DejaVu Sans"];

    /// <summary>Sistemde yukarıdakilerin hiçbiri yoksa (yazı tipsiz Docker imajı) kullanılacak TrueType dosyası.</summary>
    public byte[]? FallbackFont { get; set; }
}

/// <summary>
/// <see cref="IReportImageRenderer"/>'ın SkiaSharp uygulaması: metin (döndürme, altı / üstü çizili, kenarlık), çizgi, kutu,
/// çokgen (grafikler), görüntüler ve PDF içeriği (kaynak sayfa <see cref="PdfPagePainter"/> ile çizilir). Raporun TrueType yazı tipleri (<see cref="ReportFontCollection"/>) kullanılır; yoksa
/// sistemdeki Helvetica eşdeğeri. Yazı tipleri çizici boyunca önbellekte tutulur (tekil kayıt).
/// </summary>
public sealed class SkiaReportImageRenderer : IReportImageRenderer, IDisposable
{
    private static readonly SKSamplingOptions Sampling = new(SKFilterMode.Linear, SKMipmapMode.None);

    private readonly SkiaImageExportOptions _options;
    private readonly ConcurrentDictionary<TrueTypeFont, SKTypeface> _embedded = new(ReferenceEqualityComparer.Instance);
    private readonly ConcurrentDictionary<(bool Bold, bool Italic), SKTypeface> _system = new();

    public SkiaReportImageRenderer(SkiaImageExportOptions? options = null) => _options = options ?? new SkiaImageExportOptions();

    /// <inheritdoc />
    public byte[] Render(PrintedDocument document, IReadOnlyList<PrintedPage> pages, ReportDocumentFormat format, ImageExportOptions options, ReportFontCollection? fonts)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(pages);
        ArgumentNullException.ThrowIfNull(options);
        if (!ReportDocumentExporter.IsImage(format))
            throw new ArgumentOutOfRangeException(nameof(format));

        float scale = (options.Resolution ?? 96) / 72f;
        int pageWidth = Math.Max(1, (int)Math.Ceiling(document.PageWidth * scale));
        int pageHeight = Math.Max(1, (int)Math.Ceiling(document.PageHeight * scale));
        int count = Math.Max(1, pages.Count);
        bool jpeg = format == ReportDocumentFormat.Jpeg;
        bool transparent = !jpeg && options.Transparent == true;

        var info = new SKImageInfo(pageWidth, pageHeight * count, SKColorType.Rgba8888, SKAlphaType.Premul);
        using SKSurface surface = SKSurface.Create(info)
            ?? throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"{info.Width}x{info.Height} görüntü yüzeyi oluşturulamadı."));
        SKCanvas canvas = surface.Canvas;
        canvas.Clear(transparent ? SKColors.Transparent : SKColors.White);

        // Aynı görüntü (logo) ve aynı PDF içeriği her sayfada bir kez çözülür.
        var images = new Dictionary<byte[], SKImage?>(ReferenceEqualityComparer.Instance);
        var pdfs = new Dictionary<byte[], PdfPagePainter?>(ReferenceEqualityComparer.Instance);
        try
        {
            for (int i = 0; i < pages.Count; i++)
            {
                canvas.Save();
                canvas.Translate(0, i * pageHeight);
                canvas.Scale(scale);
                canvas.ClipRect(SKRect.Create((float)document.PageWidth, (float)document.PageHeight));
                foreach (PrintedElement element in pages[i].Elements)
                    Draw(canvas, element, fonts, images, pdfs);
                canvas.Restore();
            }

            using SKImage snapshot = surface.Snapshot();
            using SKData data = snapshot.Encode(jpeg ? SKEncodedImageFormat.Jpeg : SKEncodedImageFormat.Png, jpeg ? options.Quality ?? 90 : 100)
                ?? throw new InvalidOperationException("Görüntü kodlanamadı.");
            return data.ToArray();
        }
        finally
        {
            foreach (SKImage? image in images.Values)
                image?.Dispose();
            foreach (PdfPagePainter? painter in pdfs.Values)
                painter?.Dispose();
        }
    }

    public void Dispose()
    {
        // Varsayılan yazı tipi Skia'nın paylaşılan nesnesi: bırakılmaz.
        foreach (SKTypeface typeface in _embedded.Values.Concat(_system.Values).Distinct().Where(t => !ReferenceEquals(t, SKTypeface.Default)))
            typeface.Dispose();
        _embedded.Clear();
        _system.Clear();
    }

    private void Draw(SKCanvas canvas, PrintedElement element, ReportFontCollection? fonts, Dictionary<byte[], SKImage?> images, Dictionary<byte[], PdfPagePainter?> pdfs)
    {
        switch (element)
        {
            case PrintedPdfPage pdfPage when pdfPage.Data.Length > 0:
                DrawPdfPage(canvas, pdfPage, pdfs);
                break;

            case PrintedRectangle rectangle:
            {
                SKRect box = Box(rectangle);
                if (rectangle.Fill is { } fill)
                {
                    using SKPaint paint = Fill(fill);
                    canvas.DrawRect(box, paint);
                }

                if (rectangle.BorderWidth > 0 && rectangle.BorderColor is { } border)
                {
                    using var pen = new Pen(border, rectangle.BorderWidth, rectangle.Dash);
                    canvas.DrawRect(box, pen.Paint);
                }

                break;
            }

            case PrintedPath path when path.Points.Count > 1:
            {
                bool filled = path.Fill is not null;
                bool stroked = path.Stroke is not null && path.StrokeWidth > 0;
                if (!filled && !stroked)
                    break;
                using SKPath? shape = SKPath.ParseSvgPathData(Svg(path));
                if (shape is null)
                    break;
                if (filled)
                {
                    using SKPaint paint = Fill(path.Fill!);
                    canvas.DrawPath(shape, paint);
                }

                if (stroked)
                {
                    using var pen = new Pen(path.Stroke!, path.StrokeWidth, path.Dash, round: true);
                    canvas.DrawPath(shape, pen.Paint);
                }

                break;
            }

            case PrintedImage picture when picture.Data.Length > 0:
            {
                if (!images.TryGetValue(picture.Data, out SKImage? image))
                {
                    image = SKImage.FromEncodedData(picture.Data);
                    images[picture.Data] = image;
                }

                if (image is null)
                    break;

                // Kutuya kesilir; çizim dikdörtgeni kutuya göre.
                canvas.Save();
                canvas.ClipRect(Box(picture));
                using var paint = new SKPaint { IsAntialias = true };
                canvas.DrawImage(
                    image,
                    SKRect.Create((float)(picture.X + picture.ImageX), (float)(picture.Y + picture.ImageY), (float)picture.ImageWidth, (float)picture.ImageHeight),
                    Sampling,
                    paint);
                canvas.Restore();
                break;
            }

            case PrintedLine line:
            {
                using var pen = new Pen(line.Color, line.Thickness, line.Dash);
                canvas.DrawLine((float)line.X, (float)line.Y, (float)(line.X + line.Width), (float)(line.Y + line.Height), pen.Paint);
                break;
            }

            case PrintedText text:
                DrawText(canvas, text, fonts);
                break;
        }
    }

    /// <summary>Başka PDF'in sayfası: kutuya oranı korunarak ortalanır (PDF çıktısıyla aynı yerleşim), kutuya kesilir.</summary>
    private void DrawPdfPage(SKCanvas canvas, PrintedPdfPage element, Dictionary<byte[], PdfPagePainter?> pdfs)
    {
        if (!pdfs.TryGetValue(element.Data, out PdfPagePainter? painter))
        {
            try
            {
                painter = new PdfPagePainter(new PdfDocumentReader(element.Data), canvas, (bold, italic) => _system.GetOrAdd((bold, italic), key => SystemTypeface(key.Bold, key.Italic)));
            }
            catch (Exception e) when (e is InvalidDataException or InvalidCastException or IndexOutOfRangeException or ArgumentException or KeyNotFoundException)
            {
                painter = null; // okunamadı: boş
            }

            pdfs[element.Data] = painter;
        }

        if (painter is null || element.PageIndex < 0 || element.PageIndex >= painter.Pages.Count)
            return;
        PdfPageInfo page = painter.Pages[element.PageIndex];
        double width = Math.Max(1, page.Width), height = Math.Max(1, page.Height);
        double zoom = Math.Min(element.Width / width, element.Height / height);
        double left = element.X + ((element.Width - (width * zoom)) / 2), top = element.Y + ((element.Height - (height * zoom)) / 2);

        // Görünen sayfa (y yukarı, sol alt 0, 0) → tuval (y aşağı).
        var flip = new SKMatrix((float)zoom, 0, (float)left, 0, (float)-zoom, (float)(top + (height * zoom)), 0, 0, 1);
        canvas.Save();
        canvas.ClipRect(Box(element));
        painter.Paint(page, SKMatrix.Concat(canvas.TotalMatrix, flip));
        canvas.Restore();
    }

    private void DrawText(SKCanvas canvas, PrintedText text, ReportFontCollection? fonts)
    {
        if (text.Background is { } background)
        {
            using SKPaint paint = Fill(background);
            canvas.DrawRect(Box(text), paint);
        }

        if (text.Lines.Count > 0)
        {
            canvas.Save();
            PrintedText local = text;
            if (text.Angle is 90 or 180 or 270)
            {
                // Satırlar döndürülmüş kutuda (90 / 270'te genişlik ↔ yükseklik) yerel koordinatlarla çizilir.
                bool sideways = text.Angle != 180;
                local = text with { X = 0, Y = 0, Width = sideways ? text.Height : text.Width, Height = sideways ? text.Width : text.Height, Angle = 0 };
                (double x, double y) = text.Angle switch
                {
                    90 => (text.X, text.Y + text.Height),
                    180 => (text.X + text.Width, text.Y + text.Height),
                    _ => (text.X + text.Width, text.Y),
                };
                canvas.Translate((float)x, (float)y);
                canvas.RotateDegrees(text.Angle == 90 ? -90 : text.Angle == 180 ? 180 : 90);
            }
            else if (text.Angle != 0)
            {
                // Başka açılar (filigran): kutu ortasının çevresinde, saat yönünün tersine.
                local = text with { X = 0, Y = 0, Angle = 0 };
                canvas.Translate((float)(text.X + (text.Width / 2)), (float)(text.Y + (text.Height / 2)));
                canvas.RotateDegrees(-text.Angle);
                canvas.Translate((float)(-text.Width / 2), (float)(-text.Height / 2));
            }

            TextLines(canvas, local, fonts);
            canvas.Restore();
        }

        if (text.BorderWidth > 0 && (text.BorderTop || text.BorderRight || text.BorderBottom || text.BorderLeft))
        {
            using var pen = new Pen(text.BorderColor, text.BorderWidth, text.BorderDash);
            float left = (float)text.X, top = (float)text.Y, right = (float)(text.X + text.Width), bottom = (float)(text.Y + text.Height);
            if (text.BorderTop)
                canvas.DrawLine(left, top, right, top, pen.Paint);
            if (text.BorderBottom)
                canvas.DrawLine(left, bottom, right, bottom, pen.Paint);
            if (text.BorderLeft)
                canvas.DrawLine(left, top, left, bottom, pen.Paint);
            if (text.BorderRight)
                canvas.DrawLine(right, top, right, bottom, pen.Paint);
        }
    }

    /// <summary>Metnin satırları (kutuya kesilir): yerleşim PDF çıktısıyla aynı (hiza, taban çizgisi, iç boşluk).</summary>
    private void TextLines(SKCanvas canvas, PrintedText text, ReportFontCollection? fonts)
    {
        double block = text.Lines.Count * text.LineHeight;
        double inner = text.Height - (2 * text.Padding);
        double top = text.Y + text.Padding + text.VerticalAlign switch
        {
            VerticalAlign.Middle => Math.Max(0, (inner - block) / 2),
            VerticalAlign.Bottom => Math.Max(0, inner - block),
            _ => 0,
        };

        canvas.Save();
        canvas.ClipRect(Box(text));
        (SKTypeface typeface, double ascent) = Typeface(text, fonts);
        using var font = new SKFont(typeface, (float)text.FontSize) { Subpixel = true, Edging = SKFontEdging.Antialias };

        // Sistem yazı tipinde kalın / eğik kesim yoksa yapay olarak.
        font.Embolden = text.Bold && typeface.FontWeight < (int)SKFontStyleWeight.SemiBold;
        font.SkewX = text.Italic && typeface.FontSlant == SKFontStyleSlant.Upright ? -0.2f : 0;
        using var paint = new SKPaint { Color = Color(text.Color), IsAntialias = true };

        for (int i = 0; i < text.Lines.Count; i++)
        {
            string line = BidiText.Visual(text.Lines[i]);
            if (line.Length == 0)
                continue;
            using SKFont? fallback = Fallback(font, line);
            SKFont used = fallback ?? font;
            double width = used.MeasureText(line);
            double x = text.Align switch
            {
                TextAlign.Center => text.X + ((text.Width - width) / 2),
                TextAlign.Right => text.X + text.Width - text.Padding - width,
                _ => text.X + text.Padding,
            };

            // Taban çizgisi: PDF'teki gibi satırın üstünden yükseliş + satır aralığının yarısı.
            double baseline = top + (i * text.LineHeight) + ((text.LineHeight - text.FontSize) / 2) + (text.FontSize * ascent);
            canvas.DrawText(line, (float)x, (float)baseline, SKTextAlign.Left, used, paint);

            if ((text.Underline || text.Strikeout) && width > 0)
            {
                using var pen = new Pen(text.Color, Math.Max(0.4, text.FontSize * 0.06), LineDash.Solid);
                if (text.Underline)
                {
                    float y = (float)(baseline + (text.FontSize * 0.12));
                    canvas.DrawLine((float)x, y, (float)(x + width), y, pen.Paint);
                }

                if (text.Strikeout)
                {
                    float y = (float)(baseline - (text.FontSize * 0.28));
                    canvas.DrawLine((float)x, y, (float)(x + width), y, pen.Paint);
                }
            }
        }

        canvas.Restore();
    }

    /// <summary>Raporun TrueType yazı tipi (yükseliş oranıyla) ya da sistemdeki Helvetica eşdeğeri.</summary>
    private (SKTypeface Typeface, double Ascent) Typeface(PrintedText text, ReportFontCollection? fonts)
    {
        if (fonts?.Face(text.FontFamily, text.Bold, text.Italic) is { } face
            && _embedded.GetOrAdd(face, f => FromData(f.Data) ?? SystemTypeface(text.Bold, text.Italic)) is { } embedded)
        {
            double ascent = face.Ascender - face.Descender > 0 ? (double)face.Ascender / (face.Ascender - face.Descender) : 0.8;
            return (embedded, ascent);
        }

        return (_system.GetOrAdd((text.Bold, text.Italic), key => SystemTypeface(key.Bold, key.Italic)), 0.8);
    }

    private SKTypeface SystemTypeface(bool bold, bool italic)
    {
        var style = new SKFontStyle(
            bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal, SKFontStyleWidth.Normal, italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright);
        foreach (string family in _options.FallbackFamilies)
        {
            if (SKFontManager.Default.MatchFamily(family, style) is { } found)
                return found;
        }

        return (_options.FallbackFont is { Length: > 0 } file ? FromData(file) : null) ?? SKTypeface.Default;
    }

    private static SKTypeface? FromData(byte[] file)
    {
        using SKData data = SKData.CreateCopy(file);
        return SKTypeface.FromData(data);
    }

    /// <summary>Yazı tipinde olmayan karakterler için sistemin önerdiği yazı tipi (satırın tamamı onunla çizilir).</summary>
    private static SKFont? Fallback(SKFont font, string line)
    {
        if (font.ContainsGlyphs(line))
            return null;
        for (int i = 0; i < line.Length; i += char.IsSurrogatePair(line, i) ? 2 : 1)
        {
            int codePoint = char.ConvertToUtf32(line, i);
            if (char.IsWhiteSpace(line, i) || font.ContainsGlyph(codePoint))
                continue;
            return SKFontManager.Default.MatchCharacter(codePoint) is { } typeface
                ? new SKFont(typeface, font.Size) { Subpixel = font.Subpixel, Edging = font.Edging, Embolden = font.Embolden, SkewX = font.SkewX }
                : null;
        }

        return null;
    }

    private static SKRect Box(PrintedElement element) => SKRect.Create((float)element.X, (float)element.Y, (float)element.Width, (float)element.Height);

    /// <summary>Yolun SVG karşılığı (sayfa koordinatı).</summary>
    private static string Svg(PrintedPath path)
    {
        var d = new StringBuilder();
        for (int i = 0; i < path.Points.Count; i++)
            d.Append(CultureInfo.InvariantCulture, $"{(i == 0 ? 'M' : 'L')}{path.X + path.Points[i].X:0.###} {path.Y + path.Points[i].Y:0.###} ");
        if (path.Closed)
            d.Append('Z');
        return d.ToString();
    }

    private static SKPaint Fill(string color) => new() { Color = Color(color), IsAntialias = true, Style = SKPaintStyle.Fill };

    /// <summary><c>#RRGGBB</c> → renk; geçersizse siyah.</summary>
    internal static SKColor Color(string? color) => color is { Length: > 0 } && SKColor.TryParse(color, out SKColor parsed) ? parsed : SKColors.Black;

    /// <summary>Çizgi kalemi: renk, kalınlık, kesik desen (PDF'teki oranlarla).</summary>
    private sealed class Pen : IDisposable
    {
        private readonly SKPathEffect? _effect;

        public Pen(string color, double width, LineDash dash, bool round = false)
        {
            float w = (float)Math.Max(0.5, width);
            float[]? intervals = dash switch
            {
                LineDash.Dash => new[] { w * 3, w * 2 },
                LineDash.Dot => new[] { w, w * 1.5f },
                LineDash.DashDot => new[] { w * 3, w * 1.5f, w, w * 1.5f },
                _ => null,
            };
            _effect = intervals is null ? null : SKPathEffect.CreateDash(intervals, 0);
            Paint = new SKPaint
            {
                Color = Color(color),
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = (float)width,
                StrokeCap = round ? SKStrokeCap.Round : SKStrokeCap.Butt,
                StrokeJoin = round ? SKStrokeJoin.Round : SKStrokeJoin.Miter,
                PathEffect = _effect,
            };
        }

        public SKPaint Paint { get; }

        public void Dispose()
        {
            Paint.Dispose();
            _effect?.Dispose();
        }
    }
}
