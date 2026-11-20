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
| `Localization/` | `ReportText` (metin kataloğu) ve gömülü çeviriler (`en.json`) |

Ad alanı (namespace) klasörlerden bağımsız olarak `CanFx.Reporting`'tir (yalnızca `Export/` → `CanFx.Reporting.Export`):
kullanan kod klasör değişince etkilenmez.

## Yerelleştirme

Paketin metinleri `ReportText` ile çevrilir. Anahtar Türkçe kaynak metnin kendisidir (gettext usulü); çevirisi olmayan
metin Türkçe kalır. Gömülü diller: `tr` (kaynak) ve `en` (`Localization/en.json`, düz `{ "kaynak": "çeviri" }`).

| Ne | Hangi dilde |
| --- | --- |
| Hata ve denetim mesajları, fonksiyon açıklamaları (`/functions`) | `CultureInfo.CurrentUICulture`: Rider eklentisi IDE'nin dilini, web isteğin dilini (`UseRequestLocalization`) verir |
| Rapordaki etiketler (`(Boş)`, `Diğer`, `Genel toplam`, `Evet`/`Hayır`, `Ç1`, dışa aktarmada `Toplam`, `Sayfa 1 / 3`) | Raporun kültürü (`ReportEngineOptions.Culture`, `ReportExportOptions.Culture`); etiket elle verilirse o kullanılır |

Dil zinciri `en-GB` → `en` → kaynak metin. Uygulama dil ekleyebilir ya da gömülü çeviriyi ezebilir (açılışta):

```csharp
ReportText.AddLanguage("de", File.OpenRead("Localization/reporting.de.json"));
```

Yeni mesaj eklerken: `ReportText.Get("...")` ya da `ReportText.Format("'{0}' alanı yok", name)` kullan ve `en.json`'a
çevirisini ekle (`ReportTextTests` yer tutucuların aynı olduğunu denetler).
