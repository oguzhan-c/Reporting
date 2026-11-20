# CanFx.Reporting.Documents

Sayfalı belge raporları (fatura, sipariş listesi, ekstre): bantlar, gruplar, toplamlar, sayfa başlığı/altlığı,
"Sayfa X / Y". Satırlar `CanFx.Reporting`'ten (aynı veri kaynakları, yetki, parametreler, ifade dili) gelir.

## Bir belge nasıl üretilir

```
ReportDocument (.cfxreport) ──► IReportDocumentService.RenderAsync
 (Model/)                         (Service/)
                                   │ IReportService.ReadRowsAsync: yetki, parametreler, filtreler, hesaplanmış alanlar
                                   ▼
                          ReportDocumentEngine (Processing/)
                           1. sıralama (grup ifadeleri, sonra detay sıralaması)
                           2. bant örnekleri (rapor başlığı, grup başlık/altlıkları, detay, rapor altlığı)
                           3. ölçme (metin kaydırma, büyüyen öğeler altındakileri iter)
                           4. sayfalama (sığmayan yeni sayfaya, grup başlığı tekrarı, sayfa sonları)
                           5. sayfa başlığı/altlığı ve PageNumber() / TotalPages() en sonda
                                   │
                                   ▼
                          PrintedDocument (Output/) ──► ReportDocumentExporter: HTML, PDF
```

## Klasörler

| Klasör | İçerik |
| --- | --- |
| `Model/` | Rapor tanımı (`ReportDocument`, bantlar, gruplar, öğeler, biçimler, sayfa ayarları) ve `.cfxreport` JSON biçimi + denetimi |
| `Processing/` | Motor (`ReportDocumentEngine`: işleme, ölçme, sayfalama), metin şablonu ve kaydırma, ifade ortamları |
| `Output/` | Sayfalanmış belge (`PrintedDocument`: sayfalar ve konumlu öğeler, pt) ve HTML/PDF çıktısı |
| `Service/` | `IReportDocumentService`, gömülü raporların yüklenmesi (`ReportDocumentLibrary`), DI kaydı (`AddDocuments`) |

Ölçüler: tanımda milimetre, `PrintedDocument`'ta punto (1 mm = 72 / 25,4 pt).
