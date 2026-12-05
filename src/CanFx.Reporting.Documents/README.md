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
| `Model/` | Rapor tanımı (`ReportDocument`, bantlar, gruplar, öğeler: metin, çizgi, dikdörtgen, tablo, matrix, alt rapor; biçimler, sayfa ayarları) ve `.cfxreport` JSON biçimi + denetimi |
| `Processing/` | Motor (`ReportDocumentEngine`: işleme, ölçme, sayfalama), sayfa sonunda bant bölme (`BandSplitter`), Matrix hücreleri (`MatrixLayout`), metin şablonu ve kaydırma, ifade ortamları |
| `Output/` | Sayfalanmış belge (`PrintedDocument`: sayfalar ve konumlu öğeler, pt) ve HTML/PDF çıktısı |
| `Localization/` | İçerik çevirisi: aynı raporu başka dilde basmak (`Localize`, `Translate`, `TranslatableTexts`) |
| `Service/` | `IReportDocumentService`, gömülü raporların yüklenmesi (`ReportDocumentLibrary`), DI kaydı (`AddDocuments`) |

Ölçüler: tanımda milimetre, `PrintedDocument`'ta punto (1 mm = 72 / 25,4 pt).

## Şablondan rapor üretmek

Şablon (`.cfxtemplate`), veri kaynağından bağımsız bir düzendir: alan adı yerine adlı yuvalar yazar (`{[$tutar]}`), sütun
başlığı için `[$tutar.caption]`, rapor başlığı için `[$$title]`. Şablonu bir veri kaynağına uygulamak, yuvaları alanlara
eşleyip normal bir `ReportDocument` üretir; üretilen rapor şablonu sonradan izlemez (şablon değişince değişmez; bunun için
`BaseReport` kalıtımı vardır).

```csharp
ReportTemplate template = library.Find("GrupluListe")!;
ReportTemplateSuggestion suggestion = ReportTemplateApplier.Suggest(template, source.Fields);   // yuva → alan önerisi
ReportDocument document = ReportTemplateApplier.Apply(template, "sales-lines", source.Fields, suggestion.Mapping, "SatisOzeti", "Satış özeti");
```

Hazır şablonlar (kategori → ad): **Liste** `Liste`, `GrupluListe`; **Belge** `Belge`, `Fatura`, `KayitKarti`, `Mektup`;
**Katalog** `UrunKartlari`, `Menu`; **Etiket** `FiyatEtiketi` (barkod), `Rozet` (QR); **Mali** `Bilanco`, `Ekstre`;
**E-posta** `EpostaBildirim`, `EpostaHosgeldin`, `EpostaSifreSifirlama`, `EpostaFatura`, `EpostaDuyuru`. E-posta şablonları
dar sayfada her kaydı ayrı ileti olarak basar; HTML'e dışa aktarılan çıktı ileti gövdesi olarak kullanılır. Kendi şablonun için projeye `Templates\**\*.cfxtemplate` dosyalarını gömülü kaynak
olarak ekle ve `AddDocuments(typeof(Program).Assembly)` (ya da `AddTemplates`) çağır.

## Başka dilde basmak

FastReport'taki gibi çeviriler rapor dosyasında durur. `culture` raporun yazıldığı dil ve biçim kültürüdür;
`translations` dil → (rapordaki metin → çeviri). Metin öğelerinde anahtar şablonun tamamıdır, böylece çeviride
ifadelerin yeri değişebilir.

```json
{
  "title": "Satışlar",
  "culture": "tr-TR",
  "translations": {
    "en": {
      "Satışlar": "Sales",
      "Toplam: {Sum([amount])}": "Total: {Sum([amount])}",
      "Sayfa {PageNumber()} / {TotalPages()}": "Page {PageNumber()} of {TotalPages()}"
    }
  }
}
```

```csharp
PrintedDocument printed = await documents.RenderAsync(report, parameters, CultureInfo.GetCultureInfo("en-US"), ct);
```

Kültür sırası: verilen kültür → raporun `culture`'ı → `CanReportingOptions.Culture` / isteğin kültürü. Çevrilenler:
başlık, metin öğeleri, parametre adları, açıklamaları ve seçenek adları. Sayı/tarih biçimleri, ay adları ve hazır
etiketler basılan kültürden gelir; veri çevrilmez. Çeviriler denetlenir (geçersiz dil adı, hatalı şablon).
`TranslatableTexts()` çevrilecek metinleri verir (Rider tasarımcısının çeviri tablosu bunu kullanacak).
