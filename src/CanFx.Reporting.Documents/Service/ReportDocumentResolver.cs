// Service/ReportDocumentResolver.cs: Raporu adla ve argümanlarla çözmek (DevExpress'teki ReportResolver): "Fatura?tip=ozet".
namespace CanFx.Reporting.Documents;

/// <summary>
/// Raporu adıyla ve argümanlarıyla üretir ya da bulur (ör. koddan kurulan, argümana göre değişen rapor). Kayıtlı
/// çözücüler sırayla sorulur; hepsi <see langword="null"/> dönerse saklanan ve gömülü raporlara bakılır.
/// </summary>
public interface IReportDocumentResolver
{
    /// <param name="address">Ad ve argümanlar (<c>Fatura?tip=ozet</c>).</param>
    /// <param name="context">Kimin adına (tenant, kullanıcı); bilinmiyorsa boş.</param>
    /// <param name="cancellationToken">İptal.</param>
    Task<ReportDocument?> ResolveAsync(ReportDocumentAddress address, ReportRenderContext? context, CancellationToken cancellationToken = default);
}

/// <summary>Rapor adresi: ad ve <c>?anahtar=değer&amp;…</c> argümanları (URL kodlu).</summary>
/// <param name="Name">Raporun adı.</param>
/// <param name="Arguments">Argümanlar (büyük/küçük harf duyarsız).</param>
public sealed record ReportDocumentAddress(string Name, IReadOnlyDictionary<string, string> Arguments)
{
    /// <summary><c>ad?a=1&amp;b=x</c> biçimini ayrıştırır; argümansız ad da geçerlidir.</summary>
    public static ReportDocumentAddress Parse(string address)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(address);
        int question = address.IndexOf('?', StringComparison.Ordinal);
        string name = Uri.UnescapeDataString(question < 0 ? address : address[..question]).Trim();
        var arguments = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (question >= 0)
        {
            foreach (string pair in address[(question + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int equals = pair.IndexOf('=', StringComparison.Ordinal);
                string key = Uri.UnescapeDataString((equals < 0 ? pair : pair[..equals]).Replace('+', ' '));
                arguments[key] = equals < 0 ? string.Empty : Uri.UnescapeDataString(pair[(equals + 1)..].Replace('+', ' '));
            }
        }

        return new ReportDocumentAddress(name, arguments);
    }

    public override string ToString() =>
        Arguments.Count == 0 ? Name : Name + "?" + string.Join('&', Arguments.Select(a => Uri.EscapeDataString(a.Key) + "=" + Uri.EscapeDataString(a.Value)));
}

/// <summary>Temsilciyle çözücü (<c>AddDocumentResolver</c>).</summary>
internal sealed class DelegateReportDocumentResolver(Func<ReportDocumentAddress, ReportRenderContext?, IServiceProvider, CancellationToken, Task<ReportDocument?>> resolve, IServiceProvider services)
    : IReportDocumentResolver
{
    public Task<ReportDocument?> ResolveAsync(ReportDocumentAddress address, ReportRenderContext? context, CancellationToken cancellationToken = default) =>
        resolve(address, context, services, cancellationToken);
}
