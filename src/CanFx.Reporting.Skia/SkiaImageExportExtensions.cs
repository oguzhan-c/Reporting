// SkiaImageExportExtensions.cs: Skia görüntü çizicisinin DI kaydı (AddSkiaImageExport).
using CanFx.Reporting.Documents;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace CanFx.Reporting.Skia;

public static class SkiaImageExportExtensions
{
    /// <summary>
    /// Belge raporlarını PNG / JPEG olarak dışa aktarır (<see cref="ReportDocumentFormat.Png"/>, <see cref="ReportDocumentFormat.Jpeg"/>):
    /// görüntüleyicinin dışa aktarma listesine, kuyruklu dışa aktarmaya ve e-postaya eklenir. Linux'ta yazı tipleri fontconfig
    /// ile bulunur; yazı tipsiz imajda <see cref="SkiaImageExportOptions.FallbackFont"/> verin ya da raporlara <c>AddFonts</c> ile
    /// TrueType yazı tipi ekleyin.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddCanReporting()
    ///     .AddDocuments(typeof(Program).Assembly)
    ///     .AddSkiaImageExport();
    /// </code>
    /// </example>
    public static CanReportingBuilder AddSkiaImageExport(this CanReportingBuilder builder, Action<SkiaImageExportOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        var options = new SkiaImageExportOptions();
        configure?.Invoke(options);
        builder.Services.TryAddSingleton<IReportImageRenderer>(_ => new SkiaReportImageRenderer(options));
        return builder;
    }
}
