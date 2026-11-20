# CanFx.Reporting

Raporlama çekirdeği: rapor tanımı, ifade dili, pivot motoru, veri kaynakları ve dışa aktarma. Belge (sayfalı)
raporları ayrı pakette: `CanFx.Reporting.Documents`.

## Bir rapor nasıl çalışır

```
ReportDefinition ──► IReportService.RunAsync ──► parametreler çözülür ──► IReportDataSource
 (Definitions/)        (Service/)                 (Definitions/ReportParameters)   (DataSources/)
                                                                                  │ veritabanında GROUP BY
                                                                                  │ ya da satırlar okunur
                                                                                  ▼
                                                     ReportResult ◄── ReportEngine (Engine/)
                                                          │
                                                          ▼
                                                Export/ (Excel, PDF, CSV)
```

## Klasörler

| Klasör | İçerik |
| --- | --- |
| `Definitions/` | Rapor tanımı (`ReportDefinition`: alanlar, filtreler, gruplar, değerler), tanım denetimi, JSON biçimi ve sürümleri, parametreler (tip, varsayılan, seçenekler, çözme) |
| `Expressions/` | İfade dili: ayrıştırıcı ve tip denetimi (`ReportExpression`), ortam (`ReportExpressionScope`: alanlar, parametreler, sınırlar), yerleşik fonksiyonlar |
| `Engine/` | Pivot motoru (`ReportEngine`: gruplama, ara/genel toplamlar, gösterimler, Top N), özetleyici (`Accumulator`), sonuç (`ReportResult`), değer dönüşümleri |
| `DataSources/` | Veri kaynakları (`IReportDataSource`, `IQueryable` kaynağı), LINQ'e çevirme (veritabanı modu), bellekteki veri (`ReportDataSet`) |
| `Service/` | `IReportService` (denetim, yetki, parametreler, çalıştırma), DI kaydı, yetki politikası, telemetri |
| `Export/` | Excel (OpenXML), PDF ve CSV yazıcıları (dış paket yok) |
| `SavedReports/` | Kaydedilmiş raporlar ve deposu |

Ad alanı (namespace) klasörlerden bağımsız olarak `CanFx.Reporting`'tir (yalnızca `Export/` → `CanFx.Reporting.Export`):
kullanan kod klasör değişince etkilenmez.
