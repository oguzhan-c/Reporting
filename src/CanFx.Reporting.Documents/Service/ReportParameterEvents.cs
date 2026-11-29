// Service/ReportParameterEvents.cs: parametre formu olayları (DevExpress'teki ParametersRequestBeforeShow / ValueChanged / Submit) .NET kancası olarak.
namespace CanFx.Reporting.Documents;

/// <summary>
/// Parametre formu olayları (rapor içi betik yerine kod): DI'a kayıtlı her uygulama sırayla çağrılır
/// (<c>services.AddScoped&lt;IReportParameterEvents, SiparisParametreleri&gt;()</c>). Varsayılan uygulamalar bir şey yapmaz.
/// </summary>
public interface IReportParameterEvents
{
    /// <summary>
    /// Form gösterilmeden önce (<c>GET /documents/{ad}</c>): <see cref="ReportParametersShowingEvent.Parameters"/> değiştirilebilir
    /// (varsayılan değer, seçenekler, gizleme, açıklama; ör. kullanıcının şubesi varsayılan olsun).
    /// </summary>
    ValueTask BeforeShowAsync(ReportParametersShowingEvent e, CancellationToken cancellationToken) => default;

    /// <summary>
    /// Formda bir değer değişince: bağımlı parametrelerin değerleri (<see cref="ReportParameterChangedEvent.Values"/>) ve
    /// tanımları (<see cref="ReportParameterChangedEvent.Parameters"/>, ör. seçenek listesi) güncellenebilir.
    /// </summary>
    ValueTask ValueChangedAsync(ReportParameterChangedEvent e, CancellationToken cancellationToken) => default;

    /// <summary>
    /// Rapor çalıştırılmadan önce (görüntüleme, dışa aktarma, kuyruk, e-posta): değerler değiştirilebilir, hata eklenirse
    /// (<see cref="ReportParametersSubmittingEvent.Errors"/>) rapor üretilmez (400, hatalar listelenir).
    /// </summary>
    ValueTask SubmitAsync(ReportParametersSubmittingEvent e, CancellationToken cancellationToken) => default;
}

/// <summary>Parametre formu gösterilecek.</summary>
public sealed class ReportParametersShowingEvent(ReportDocument document, ReportRenderContext? context)
{
    public ReportDocument Document { get; } = document;

    public ReportRenderContext? Context { get; } = context;

    /// <summary>Gösterilecek parametreler (raporun kopyası; öğeler <c>with</c> ile değiştirilir).</summary>
    public List<ReportParameter> Parameters { get; } = [.. document.Parameters];
}

/// <summary>Formda bir değer değişti.</summary>
public sealed class ReportParameterChangedEvent(ReportDocument document, string parameter, IReadOnlyDictionary<string, object?> values, IReadOnlyList<ReportParameter> parameters, ReportRenderContext? context)
{
    public ReportDocument Document { get; } = document;

    /// <summary>Değişen parametrenin adı.</summary>
    public string Parameter { get; } = parameter;

    public ReportRenderContext? Context { get; } = context;

    /// <summary>Formdaki bütün değerler (değiştirilebilir; forma geri döner).</summary>
    public Dictionary<string, object?> Values { get; } = new(values, StringComparer.OrdinalIgnoreCase);

    /// <summary>Parametre tanımları (değiştirilebilir; forma geri döner).</summary>
    public List<ReportParameter> Parameters { get; } = [.. parameters];
}

/// <summary>Rapor bu değerlerle çalıştırılacak.</summary>
public sealed class ReportParametersSubmittingEvent(ReportDocument document, IReadOnlyDictionary<string, object?> values, ReportRenderContext? context)
{
    public ReportDocument Document { get; } = document;

    public ReportRenderContext? Context { get; } = context;

    /// <summary>Değerler (değiştirilebilir).</summary>
    public Dictionary<string, object?> Values { get; } = new(values, StringComparer.OrdinalIgnoreCase);

    /// <summary>Hatalar: eklenirse rapor üretilmez.</summary>
    public List<string> Errors { get; } = [];
}

/// <summary>Değer değişikliğinin sonucu: formun yeni değerleri ve parametre tanımları.</summary>
public sealed record ReportParameterChange(IReadOnlyDictionary<string, object?> Values, IReadOnlyList<ReportParameter> Parameters);
