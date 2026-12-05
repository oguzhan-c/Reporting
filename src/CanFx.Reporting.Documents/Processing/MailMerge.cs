// Processing/MailMerge.cs: Adres mektup birleştirme (mail merge): şablon belge + veri kaynağı → birleştirilmiş çıktı.
// DevExpress'in MailMerge özelliğine karşılık gelir. Her kayıt için şablon tekrarlanır;
// alan birleştirme ({[alan]}) ifadeler aracılığıyla yapılır.
namespace CanFx.Reporting.Documents;

/// <summary>
/// Adres mektup birleştirme (mail merge): bir şablon raporu (<see cref="ReportDocument"/>) ile
/// bir veri kaynağını birleştirerek kayıt başına belge üretir. Sonuç tek bir <see cref="PrintedDocument"/>
/// olarak döner (her kayıt yeni sayfada başlar) veya kayıt başına ayrı belge olarak.
/// </summary>
public sealed class MailMergeEngine
{
    private readonly IReportDocumentService _documentService;

    public MailMergeEngine(IReportDocumentService documentService)
    {
        ArgumentNullException.ThrowIfNull(documentService);
        _documentService = documentService;
    }

    /// <summary>
    /// Şablon raporu her kayıt için çalıştırır ve tek bir birleşik belge üretir.
    /// Her kayıt yeni sayfada başlar; parametreler kaydın alanlarından otomatik doldurulur.
    /// </summary>
    /// <param name="templateName">Şablon raporun adı (.cfxreport).</param>
    /// <param name="records">Her kayıt: parametre adı → değer sözlüğü.</param>
    /// <param name="culture">Dil (boşsa raporun dili).</param>
    /// <param name="cancellationToken">İptal belirteci.</param>
    /// <returns>Birleştirilmiş sayfalanmış belge.</returns>
    public async Task<PrintedDocument> MergeAsync(
        string templateName,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> records,
        string? culture = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateName);
        ArgumentNullException.ThrowIfNull(records);

        if (records.Count == 0)
            return new PrintedDocument(595, 842, []);

        var allPages = new List<PrintedPage>();
        double pageWidth = 0, pageHeight = 0;
        string? title = null;

        foreach (IReadOnlyDictionary<string, object?> record in records)
        {
            cancellationToken.ThrowIfCancellationRequested();

            // Her kayıt için parametre olarak geçir
            var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach ((string key, object? value) in record)
                parameters[key] = value;

            ReportDocument? report = _documentService.Find(templateName)
                ?? throw new ReportDefinitionException(ReportText.Format("Rapor bulunamadı: '{0}'.", templateName));
            PrintedDocument doc = await _documentService.RenderAsync(
                report, parameters, culture is not null ? new System.Globalization.CultureInfo(culture) : null, cancellationToken).ConfigureAwait(false);

            if (title is null)
            {
                title = doc.Title;
                pageWidth = doc.PageWidth;
                pageHeight = doc.PageHeight;
            }

            // Sayfa numaralarını birleşik belgede sürekli yap
            int offset = allPages.Count;
            foreach (PrintedPage page in doc.Pages)
            {
                allPages.Add(page with { Number = offset + page.Number });
            }
        }

        return new PrintedDocument(pageWidth, pageHeight, allPages)
        {
            Title = title,
        };
    }

    /// <summary>
    /// Her kayıt için ayrı belge üretir (toplu dışa aktarma: her fatura ayrı PDF).
    /// </summary>
    /// <param name="templateName">Şablon raporun adı.</param>
    /// <param name="records">Kayıtlar.</param>
    /// <param name="culture">Dil.</param>
    /// <param name="cancellationToken">İptal.</param>
    /// <returns>Kayıt başına belge.</returns>
    public async IAsyncEnumerable<MailMergeResult> MergeEachAsync(
        string templateName,
        IReadOnlyList<IReadOnlyDictionary<string, object?>> records,
        string? culture = null,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(templateName);
        ArgumentNullException.ThrowIfNull(records);

        for (int i = 0; i < records.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var parameters = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach ((string key, object? value) in records[i])
                parameters[key] = value;

            ReportDocument? report = _documentService.Find(templateName)
                ?? throw new ReportDefinitionException(ReportText.Format("Rapor bulunamadı: '{0}'.", templateName));
            PrintedDocument doc = await _documentService.RenderAsync(
                report, parameters, culture is not null ? new System.Globalization.CultureInfo(culture) : null, cancellationToken).ConfigureAwait(false);

            yield return new MailMergeResult(i, records[i], doc);
        }
    }
}

/// <summary>Tek bir kaydın birleştirme sonucu.</summary>
/// <param name="Index">Kaydın sırası (0 tabanlı).</param>
/// <param name="Record">Kaydın verileri.</param>
/// <param name="Document">Üretilen belge.</param>
public sealed record MailMergeResult(
    int Index,
    IReadOnlyDictionary<string, object?> Record,
    PrintedDocument Document);

/// <summary>Adres mektup birleştirme seçenekleri.</summary>
public sealed class MailMergeOptions
{
    /// <summary>Şablon raporun adı (.cfxreport).</summary>
    public string TemplateName { get; set; } = string.Empty;

    /// <summary>Veri kaynağının adı (kayıtlar buradan okunur).</summary>
    public string? DataSource { get; set; }

    /// <summary>Çıktı biçimi.</summary>
    public ReportDocumentFormat OutputFormat { get; set; } = ReportDocumentFormat.Pdf;

    /// <summary>Kayıt başına ayrı dosya mı (true) yoksa tek birleşik dosya mı (false).</summary>
    public bool SeparateFiles { get; set; }

    /// <summary>Dosya adı şablonu ({alan} ile): ör. "Fatura_{FaturaNo}.pdf".</summary>
    public string? FileNameTemplate { get; set; }

    /// <summary>Dil (boşsa raporun dili).</summary>
    public string? Culture { get; set; }

    /// <summary>Filtre ifadesi (kayıtları daraltmak için).</summary>
    public string? FilterExpression { get; set; }

    /// <summary>En fazla kayıt (0 = sınırsız).</summary>
    public int MaxRecords { get; set; }
}
