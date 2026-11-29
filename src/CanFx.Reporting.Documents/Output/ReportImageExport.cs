// Output/ReportImageExport.cs: Görüntü (PNG / JPEG) dışa aktarma sözleşmesi; çizim ayrı pakette (CanFx.Reporting.Skia).
using System.IO.Compression;

namespace CanFx.Reporting.Documents;

/// <summary>
/// Sayfaları görüntüye çizen motor. Çekirdek paket dış pakete bağlı kalmasın diye ayrı pakette uygulanır
/// (<c>CanFx.Reporting.Skia</c>: <c>AddSkiaImageExport()</c>); kayıtlı değilse PNG / JPEG dışa aktarılamaz.
/// </summary>
public interface IReportImageRenderer
{
    /// <summary>Sayfaları alt alta tek görüntüye çizer.</summary>
    /// <param name="document">Belge (sayfa ölçüsü, sağdan sola).</param>
    /// <param name="pages">Çizilecek sayfalar (en az bir).</param>
    /// <param name="format"><see cref="ReportDocumentFormat.Png"/> ya da <see cref="ReportDocumentFormat.Jpeg"/>.</param>
    /// <param name="options">Çözünürlük, kalite, saydamlık (boş değerler varsayılanla doldurulmuş).</param>
    /// <param name="fonts">Belgeyi basan motorun yazı tipleri (satırlar bunların ölçüleriyle kaydırıldı).</param>
    byte[] Render(PrintedDocument document, IReadOnlyList<PrintedPage> pages, ReportDocumentFormat format, ImageExportOptions options, ReportFontCollection? fonts);
}

/// <summary>Görüntü dışa aktarma: tek görüntü ya da sayfa başına dosya (ZIP).</summary>
internal static class ReportDocumentImages
{
    /// <summary>Tek görüntünün en çok piksel sayısı (RGBA ~400 MB).</summary>
    internal const long MaxPixels = 100_000_000;

    public static byte[] Export(PrintedDocument document, ReportDocumentFormat format, IReportImageRenderer? renderer, ImageExportOptions? options, ReportFontCollection? fonts)
    {
        if (renderer is null)
            throw new ReportDefinitionException(ReportText.Get("Görüntü dışa aktarma kayıtlı değil (AddSkiaImageExport)."));
        ImageExportOptions resolved = (options ?? new ImageExportOptions()).Resolved();
        IReadOnlyList<PrintedPage> pages = document.Pages.Count > 0 ? document.Pages : [new PrintedPage(1, [])];

        double scale = resolved.Resolution!.Value / 72d;
        long pagePixels = (long)Math.Ceiling(document.PageWidth * scale) * (long)Math.Ceiling(document.PageHeight * scale);
        bool single = resolved.SingleFile == true || pages.Count == 1;
        if (pagePixels * (single ? pages.Count : 1) > MaxPixels)
            throw new ReportDefinitionException(ReportText.Get("Görüntü çok büyük: çözünürlüğü düşürün ya da sayfa başına dosya seçin."));
        if (single)
            return renderer.Render(document, pages, format, resolved, fonts);

        string extension = ReportDocumentExporter.FileExtension(format);
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (PrintedPage page in pages)
            {
                // PNG / JPEG zaten sıkıştırılmış: yeniden sıkıştırılmaz.
                ZipArchiveEntry entry = zip.CreateEntry(page.Number.ToString("D3", System.Globalization.CultureInfo.InvariantCulture) + extension, CompressionLevel.NoCompression);
                byte[] image = renderer.Render(document, [page], format, resolved, fonts);
                using Stream output = entry.Open();
                output.Write(image);
            }
        }

        return stream.ToArray();
    }

    /// <summary>ZIP dosyası mı (yerel dosya başlığı imzası).</summary>
    public static bool IsZip(byte[] file) => file.Length >= 4 && file[0] == 0x50 && file[1] == 0x4B && file[2] == 3 && file[3] == 4;
}
