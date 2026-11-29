// Processing/ReportDocumentSources.cs: Alt raporların ihtiyacı: başka veri kaynaklarının satırları ve adı verilen raporlar.
namespace CanFx.Reporting.Documents;

/// <summary>
/// Alt raporlar için ek kaynaklar: veri kaynağı adı → satırlar ve adıyla verilen raporların çözümü.
/// <see cref="IReportDocumentService"/> bunları kendisi doldurur; motor doğrudan kullanılıyorsa çağıran verir.
/// </summary>
public sealed class ReportDocumentSources
{
    /// <summary>Veri kaynağı adı → ham satırlar (alt raporun filtreleri ve hesaplanmış alanları motorda uygulanır).</summary>
    public Dictionary<string, ReportDataSet> Data { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Adı verilen raporu bulur (<see cref="SubreportItem.ReportName"/>); yoksa <see langword="null"/>.</summary>
    public Func<string, ReportDocument?>? Reports { get; init; }

    /// <summary>Adı verilen stil sayfasını bulur (<see cref="ReportDocument.StyleSheet"/>); yoksa <see langword="null"/>.</summary>
    public Func<string, ReportStyleSheet?>? StyleSheets { get; init; }

    /// <summary>Sayfalama ilerlemesi (yerleştirilen bant / toplam, üretilen sayfa); ara sıra bildirilir.</summary>
    public IProgress<ReportRenderProgress>? Progress { get; init; }

    /// <summary>Her öğe parçası basılmadan önce (<see cref="IReportDocumentEvents.BeforePrint"/>); boşsa çağrılmaz.</summary>
    public Action<ReportPrintEvent>? BeforePrint { get; init; }

    /// <summary>İptal: sayfalama sırasında da denetlenir (büyük raporlarda isteği bırakan kullanıcı).</summary>
    public CancellationToken Cancellation { get; init; }

    /// <summary>Görüntüleyicinin etkileşim durumu (sıralama, açılan gruplar).</summary>
    internal ReportInteraction Interaction { get; set; } = ReportInteraction.None;

    /// <summary>Alt raporun tanımı: dosyadaki ya da adıyla bulunan.</summary>
    /// <exception cref="ReportDefinitionException">Adı verilen rapor yok.</exception>
    internal ReportDocument Resolve(SubreportItem item)
    {
        if (item.Report is { } inline)
            return inline.WithStyleSheet(StyleSheets);
        if (!string.IsNullOrWhiteSpace(item.ReportName) && Reports?.Invoke(item.ReportName) is { } named)
            return named.WithStyleSheet(StyleSheets);
        throw new ReportDefinitionException(ReportText.Format("Alt rapor bulunamadı: '{0}'.", item.ReportName));
    }

    /// <summary>Dokümanın (alt raporlar ve detay raporları dahil, iç içe) kullandığı alt rapor tanımları.</summary>
    internal static IEnumerable<ReportDocument> Subreports(ReportDocument document, Func<string, ReportDocument?>? reports, int depth = 0)
    {
        if (depth >= MaxDepth)
            yield break;
        foreach ((_, ReportBand band) in document.Bands)
        {
            foreach (SubreportItem item in band.Items.OfType<SubreportItem>())
            {
                ReportDocument? sub = item.Report ?? (string.IsNullOrWhiteSpace(item.ReportName) ? null : reports?.Invoke(item.ReportName));
                if (sub is null)
                    continue;
                yield return sub;
                foreach (ReportDocument nested in Subreports(sub, reports, depth + 1))
                    yield return nested;
            }
        }

        // Detay raporları da kendi kaynaklarını okur.
        foreach (DetailReportBand detail in document.DetailReports)
        {
            yield return detail.Report;
            foreach (ReportDocument nested in Subreports(detail.Report, reports, depth + 1))
                yield return nested;
        }
    }

    /// <summary>İç içe alt rapor sınırı (kendini çağıran rapora karşı).</summary>
    internal const int MaxDepth = 8;
}
