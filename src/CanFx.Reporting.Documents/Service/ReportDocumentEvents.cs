// Service/ReportDocumentEvents.cs: belge üretim olayları (DevExpress'teki BeforePrint / AfterPrint, hata işleyici) .NET kancası olarak.
namespace CanFx.Reporting.Documents;

/// <summary>
/// Belge üretim olayları (rapor içi betik yerine kod): DI'a kayıtlı her uygulama sırayla çağrılır
/// (<c>services.AddSingleton&lt;IReportDocumentEvents, Denetim&gt;()</c>). Varsayılan uygulamalar bir şey yapmaz.
/// </summary>
public interface IReportDocumentEvents
{
    /// <summary>Satırlar okunmadan önce (yetki, denetim kaydı, parametre ön denetimi). Hata atarsa üretim durur.</summary>
    ValueTask BeforeRenderAsync(ReportRenderingEvent e, CancellationToken cancellationToken) => default;

    /// <summary>
    /// Her öğe parçası basılmadan önce (DevExpress'teki BeforePrint): <see cref="ReportPrintEvent.Element"/> değiştirilebilir
    /// (renk, metin), <see cref="ReportPrintEvent.Cancel"/> parçayı atar. Senkron ve hızlı olmalı (her satırda çağrılır).
    /// </summary>
    void BeforePrint(ReportPrintEvent e)
    {
    }

    /// <summary>Belge üretildikten sonra (süre, sayfa sayısı; denetim kaydı, ölçüm).</summary>
    ValueTask AfterRenderAsync(ReportRenderedEvent e, CancellationToken cancellationToken) => default;

    /// <summary>Üretim hata verdiğinde (DevExpress'teki exception handler): kayıt / bildirim; hata yine yukarı atılır.</summary>
    ValueTask OnErrorAsync(ReportRenderErrorEvent e, CancellationToken cancellationToken) => default;
}

/// <summary>Üretim başlıyor.</summary>
public sealed record ReportRenderingEvent(ReportDocument Document, IReadOnlyDictionary<string, object?>? Parameters, ReportRenderContext? Context);

/// <summary>Üretim bitti.</summary>
public sealed record ReportRenderedEvent(ReportDocument Document, PrintedDocument Printed, TimeSpan Elapsed, ReportRenderContext? Context);

/// <summary>Üretim hata verdi.</summary>
public sealed record ReportRenderErrorEvent(ReportDocument Document, Exception Error, ReportRenderContext? Context);

/// <summary>Basılacak öğe parçası: satırın alanları okunabilir, parça değiştirilebilir ya da atılabilir.</summary>
public sealed class ReportPrintEvent
{
    private readonly Func<string, object?> _field;

    internal ReportPrintEvent(string? itemName, string band, int rowNumber, PrintedElement element, Func<string, object?> field)
    {
        ItemName = itemName;
        Band = band;
        RowNumber = rowNumber;
        Element = element;
        _field = field;
    }

    /// <summary>Öğenin adı (<see cref="ReportItem.Name"/>); boş olabilir.</summary>
    public string? ItemName { get; }

    /// <summary>Bant türü: <c>Detail</c>, <c>GroupHeader</c>, <c>ReportFooter</c> …</summary>
    public string Band { get; }

    /// <summary>Detay satırının sırası (1'den; başka bantlarda 0).</summary>
    public int RowNumber { get; }

    /// <summary>Basılacak parça; yenisi atanabilir (ör. <c>text with { Color = "#FF0000" }</c>).</summary>
    public PrintedElement Element { get; set; }

    /// <summary>true: parça basılmaz.</summary>
    public bool Cancel { get; set; }

    /// <summary>Satırdaki alanın değeri (yoksa boş).</summary>
    public object? Field(string name) => _field(name);
}
