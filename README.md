# CanFx Reporting

CanFx için raporlama paketleri: son kullanıcının kurduğu pivot raporlar ve sayfalı belge raporları (`.cfxreport`;
fatura, liste, etiket, form), HTML / PDF / Excel / Word / RTF / CSV / PNG dışa aktarma, kuyruklu dışa aktarma ve
zamanlanmış gönderim, tarayıcıda çalışan (yalnızca HTML, CSS ve JavaScript) tasarımcı ve görüntüleyici.

[CanFx (Core)](https://github.com/oguzhan-c/Core) paketlerini kullanır; proje şablonu (`--Reporting true`) ve rapor
tasarımcısı (`canfxgen report`, Rider eklentisi) [CanFx Generator](https://github.com/oguzhan-c/Generator) reposundadır.
Lisans: MIT.

```bash
dotnet add package CanFx.Reporting.AspNetCore
dotnet add package CanFx.Reporting.EntityFrameworkCore
```

| Paket | Bağımlılık | İçerik |
|---|---|---|
| `CanFx.Reporting` | DI.Abstractions | Pivot rapor motoru: satır/sütun gruplama, ara/genel toplam, 14 özet (ortanca, yüzdelik, std. sapma ...), yüzde/kümülatif/fark/sıra gösterimleri, Top N + "Diğer", ifade dili, veritabanında GROUP BY, CSV/Excel/PDF (paketsiz) |
| `CanFx.Reporting.EntityFrameworkCore` | EF Core | Raporlama tabloları ve depoları (kaydedilmiş raporlar, belge raporları, dışa aktarma işleri, abonelikler): `ApplyCanReportingModel()`, `UseEntityFrameworkStore<TContext>()` |
| `CanFx.Reporting.AspNetCore` | ASP.NET Core | `MapCanReporting()`: kaynaklar, çalıştır, dışa aktar, kayıtlı raporlar, belge raporları (görüntüleyici, tasarım), kuyruklu dışa aktarma, abonelikler, gösterge panelleri; yetki ve tenant denetimi |
| `CanFx.Reporting.Documents` | Reporting | Sayfalı belge raporları (fatura, liste, ekstre): bantlar, gruplar, toplamlar, tablo, pivot, alt rapor, grafik, biçimlendirme kuralları, çeviriler; tanım `.cfxreport` (JSON), çıktı HTML, PDF (TrueType gömme), Excel, CSV; önbellek, veritabanında saklama |
| `CanFx.Reporting.Jobs` | Documents, BackgroundJobs, Mailing | Kuyruklu dışa aktarma ve zamanlanmış e-posta gönderimi (cron); işler isteyen kullanıcının adına (yetki ve satır süzgeçleri korunur) |
| `CanFx.Reporting.Skia` | Documents, SkiaSharp | Belge raporlarını PNG / JPEG olarak dışa aktarma: `AddSkiaImageExport()`; sayfa başına görüntü (ZIP) ya da tek görüntü, çözünürlük, JPEG kalitesi, saydam arka plan |
| `clients/reporting-designer` | yok | Web arayüzü (yalnızca HTML, CSS, JavaScript): belge raporları için tasarımcı ve görüntüleyici (sihirbaz ve 26 şablon, ifade düzenleyici, önizleme, dışa aktarma, zamanlama), pivot tasarımcısı, tablo, grafik ve gösterge paneli |

## Kullanım

Son kullanıcının kendi raporunu kurduğu pivot raporlama (DevExpress PivotGrid / Excel PivotTable benzeri). Üç .NET
paketi: motor (`CanFx.Reporting`), kaydedilmiş raporlar (`.EntityFrameworkCore`) ve HTTP uçları (`.AspNetCore`).
Dış paket yok: Excel
(OpenXML) ve PDF dosyaları elle yazılır.

```csharp
// veri kaynakları: herhangi bir IQueryable (EF sorgusu: tenant filtresi kendiliğinden uygulanır)
builder.Services.AddCanReporting()
    .AddSource("sales", sp => sp.GetRequiredService<AppDbContext>().SalesRows, o =>
    {
        o.Caption = "Satışlar";
        o.Permission = "reports.sales";          // yetkisi olmayan kaynağı göremez/çalıştıramaz (Admin hepsini)
        o.Field("lineTotal", "Tutar", "N2").Hide("tenantId");
    })
    .UseEntityFrameworkStore<AppDbContext>();     // kayıtlı raporlar; DbContext'te modelBuilder.ApplyCanReportingModel()

app.MapCanReporting("/api/reporting", o => o.AdminRole = "Admin");
```

Kod içinden (arka plan işi, e-posta eki):

```csharp
ReportResult result = await reports.RunAsync(new ReportDefinition
{
    DataSource = "sales",
    CalculatedFields = { new("margin", "[lineTotal] - [cost]") },
    Filters = { ReportFilter.Between("orderDate", new DateTime(2025, 1, 1), new DateTime(2025, 12, 31)) },
    Rows = { new ReportDimension("category"), new ReportDimension("product") { Top = 5, Sort = DimensionSort.MeasureDescending, SortByMeasure = "revenue" } },
    Columns = { new ReportDimension("orderDate") { DateGrouping = DateGrouping.Quarter } },
    Measures =
    {
        new ReportMeasure("lineTotal", ReportAggregate.Sum) { Name = "revenue", Caption = "Ciro", Format = "N2" },
        new ReportMeasure("lineTotal", ReportAggregate.Sum) { Name = "share", Display = MeasureDisplay.PercentOfColumnTotal },
    },
}, ct);
byte[] xlsx = ReportExporter.Export(result, ReportExportFormat.Xlsx, new() { Title = "Çeyreklik satış" });
```

**Parametreler.** Rapor çalışırken istenen değerler (tarih aralığı, ülke listesi ...). İfadelerde `?ad`, yapısal
filtrelerde `ReportFilter.ForParameter(...)` ile kullanılır. Değer sunucuda tipine çevrilir ve denetlenir; sorguya metin
olarak eklenmez (veritabanında sabit / parametre olur).

```csharp
var definition = new ReportDefinition
{
    DataSource = "sales",
    Parameters =
    {
        new ReportParameter("bitis", ReportDataType.Date) { Caption = "Bitiş", DefaultExpression = "Today()" },
        new ReportParameter("baslangic", ReportDataType.Date) { Caption = "Başlangıç", DefaultExpression = "AddMonths(?bitis, -1)" },
        new ReportParameter("ulkeler", ReportDataType.String) { Caption = "Ülkeler", MultiValue = true, AllowNull = true, Lookup = new("country") },
        new ReportParameter("sehirler", ReportDataType.String) { MultiValue = true, AllowNull = true,
            Lookup = new("city") { FilterExpression = "IsNull(?ulkeler) or [country] in (?ulkeler)" } }, // kademeli
    },
    FilterExpression = "[orderDate] between (?baslangic, ?bitis)",
    Filters = { ReportFilter.ForParameter("country", FilterOperator.In, "ulkeler") }, // boşsa uygulanmaz: "tümü"
    ...
};
ReportResult result = await reports.RunAsync(definition, new Dictionary<string, object?> { ["ulkeler"] = new[] { "TR" } }, ct);
// result.Parameters: çözülmüş değerler (varsayılanlar dahil); dışa aktarmada alt başlık olur
```

- Sıra kendiliğinden: varsayılanı ya da seçenek filtresi başka parametreye başvuran sonra çözülür; döngü hatadır.
- Denetim: zorunluluk (`AllowNull` yoksa), tip, çok değerlide `MaxValues` (1000), seçenekler (`Options` sabit liste ya da
  `Lookup` kaynaktaki değerler; `ValidateValues` kapatılabilir). Bütün hatalar birlikte döner.
- Çok değerli parametre ifadede yalnızca `in (?ad)` ve `IsNull(?ad)` içinde; yapısal filtrede In / NotIn ile.

**İfade dili.** Hesaplanmış alanlar, filtre ifadesi, parametre varsayılanları ve seçenek filtreleri aynı dil. Kendi
yorumlayıcısı vardır (kod çalıştırmaz); ayrıştırırken tipler denetlenir (`[tutar] * 'x'`, `Year([adet])` hata), hesaplanmış
alanın tipi ifadeden bulunur. `in`, `not in`, `between`, 43 fonksiyon (`GET /functions` listeler; hangilerinin veritabanına
çevrildiği de yazar). Metin fonksiyonları raporun kültürüyle çalışır (`Upper('istanbul')` = `İSTANBUL`).
Sınırlar (`CanReportingOptions.ExpressionLimits`): ifade 4.000 karakter, derinlik 64, metin sonucu 100.000 karakter.
Uygulamanın kendi fonksiyonu (yalnızca bellekte hesaplanır):

```csharp
builder.Services.AddCanReporting()
    .AddFunction(new ReportFunction("KdvDahil", 1, 2, ReportDataType.Number,
        (args, _) => (decimal?)args[0] * (1 + ((decimal?)args.ElementAtOrDefault(1) ?? 0.20m))) { Signature = "KdvDahil(tutar[, oran])" });
```

**Tanım sürümü.** Tanım `schemaVersion` ile saklanır (`ReportDefinitionJson`). Kayıtlı eski tanım okunurken güncel
sürüme taşınır; daha yeni bir CanFx sürümüyle kaydedilmiş tanım reddedilir. Özet fonksiyonlarının türü
`ReportAggregates.KindOf`: Distributive (Sum, Count, Min, Max) ve Algebraic (Average, varyans) veritabanında gruplanıp
birleştirilir; Holistic (ortanca, yüzdelik, farklı sayısı, ilk/son) bellekte hesaplanır.

| Uç | |
|---|---|
| `GET /sources`, `GET /sources/{name}` | Kullanıcının erişebildiği kaynaklar ve alanları (ad, başlık, tip, biçim) |
| `POST /run` | `{ definition, parameters }` → `ReportResult` (başlıklar, değerler, `mode`: `database`/`memory`, `parameters`) |
| `POST /drilldown` | `{ definition, parameters, rowKeys, columnKeys, offset, limit, sortField, sortDescending, fields }` → pivot hücresini oluşturan ham satırlar `{ fields, rows, totalCount, offset, limit }` (anahtarlar `ReportResult` başlıklarındaki `keys`) |
| `POST /export` | `{ definition, parameters, format: Xlsx/Pdf/Csv, title, subtitle, pdfPageSize }` → dosya (alt başlık yoksa parametre değerleri) |
| `POST /validate` | `ReportDefinition` → `{ valid, errors }` (tasarımcıda erken denetim) |
| `POST /parameters/{name}/options` | `{ definition, parameters }` → seçenekler `[{ value, label }]` (kademeli) |
| `GET /functions` | İfade fonksiyonları: ad, yazım, dönüş tipi, açıklama, veritabanına çevrilir mi |
| `GET/POST /saved`, `GET/PUT/DELETE /saved/{id}` | Kayıtlı raporlar: kendi raporların + tenant'ta paylaşılanlar; değiştirme/silme sahibe (paylaşılanı Admin de silebilir) |
| `POST /saved/{id}/run`, `POST /saved/{id}/export` | Kayıtlı raporu parametrelerle çalıştırma / dışa aktarma |

Hatalar ProblemDetails: 400 `report.invalid` (ifade hatası, bilinmeyen alan ...), 403 `report.forbidden`, 404
`report.not_found`. Başka tenant'ın ya da başkasının paylaşılmamış raporu 404 döner (varlığı bile sızmaz).
Seçenekler: `Permission` (raporlamaya genel yetki), `SharePermission` (paylaşma yetkisi), `MaxSavedReportsPerUser`.
CSV dışa aktarmada `=`, `+`, `-`, `@` ile başlayan metinlerin önüne `'` eklenir (formül enjeksiyonu: rapordaki bir
müşteri adı `=HYPERLINK(...)` olsa bile dosyayı açanın Excel'inde formül olarak çalışmaz); sayılar etkilenmez.

**Nasıl hesaplanır.** DevExpress'in pivot motoru incelenerek aynı iş akışı kuruldu: alanlar dört bölgeye (filtre,
satır, sütun, değer) yerleşir; önce filtreler, sonra gruplama ve özet, en sonda gösterim dönüşümleri (yüzde, kümülatif,
sıra) ve Top N uygulanır.

- *Veritabanı modu* (DevExpress "Server Mode"): filtreler WHERE'e, tarih aralıkları ve hesaplanmış alanlar SQL
  ifadelerine, gruplar GROUP BY'a çevrilir; her grup için yalnızca n, Σx, Σx², min, max gelir. Ara ve genel toplamlar
  bu kısmi özetlerin birleştirilmesiyle bulunur (varyans dahil; Chan'in birleştirme formülü). Milyonlarca satır
  belleğe hiç gelmez.
- *Bellek modu*: ortanca, yüzdelik, farklı değer sayısı, ISO hafta gibi SQL'e çevrilemeyen tanımlar kendiliğinden
  satırları okuyup tek geçişte hesaplar. Her satır, satır yolunun ve sütun yolunun tüm öneklerine eklenir; ara toplamlar
  ham veriden gelir (ortalama ortalamaların ortalaması değildir). Varyans Welford ile sayısal olarak kararlıdır.
- İki modun sonucu aynıdır; hangisinin kullanıldığı `result.Mode`'da. Bellekte hesaplandıysa nedeni
  `result.ModeReason`'da (`Code`: `aggregate`, `dimension`, `filter`, `measure`, `slots`, `translation`,
  `disabled`; `Message`: açıklama). Neden ayrıca loglanır (`translation` uyarı, diğerleri bilgi) ve
  `can.report.runs` metriğinin `can.report.fallback` etiketine yazılır: yavaş raporların nedeni panodan görülür.

**Sınırlar.**

| Sınır | Varsayılan | Aşılırsa |
|---|---|---|
| Veritabanı modunda gruplama + özet yuvası (`ReportSlots`) | 16 (anahtarlar + 1 satır sayısı + değer başına 1-3) | Bellek moduna düşer (`slots`) |
| Bellek modunda okunan satır (`ReportSourceOptions.MaxRows`) | 1.000.000 | Rapor reddedilir: filtreyi daralt |
| Sonuç hücresi (`CanReportingOptions.MaxCells`, satır × sütun × değer) | 2.000.000 | Rapor reddedilir: Top N ya da daha kaba aralık |

Sum/Average/Count(alan) 2, Min/Max 1, varyans ailesi 3 yuva kullanır. Bellek modu satırları bellekte tutar:
büyük kaynaklarda `MaxRows`'u düşür.

**Denetim ve yetki.** `IReportService.RunAsync` çalıştırmadan önce tanımı `ReportDefinition.Validate(fields)` ile
denetler: bilinmeyen alan, aynı değer adı, hatalı ifade, yüzdelik aralığı, tarih olmayan alanda tarih gruplaması,
satır gruplaması olmadan having ... TÜM hatalar `ReportDefinitionException.Errors`'da (uç nokta bunları ProblemDetails
`errors` alanında döner; tasarımcı hepsini birden gösterebilir). Kaynak yetkisi (`Permission`) uç noktada denetlenir;
`IReportService`'i doğrudan kullanıyorsan (arka plan işi, kendi uç noktan) `IReportAccessPolicy` kaydet, servis her
çalıştırmada sorar ve izin yoksa `ReportAccessDeniedException` fırlatır:

```csharp
builder.Services.AddScoped<IReportAccessPolicy>(sp => new DelegateReportAccessPolicy(source =>
    source.Permission is null || sp.GetRequiredService<ICurrentUser>().HasPermission(source.Permission)));
```

**Arayüz.** `clients/reporting-designer/pivot.js` (yalnızca HTML, CSS ve JavaScript): sürükle-bırak pivot tasarımcısı
(alan listesi, dört bölge, öğe ayarları, hesaplanmış alan), ara toplamlı ve açılır kapanır tablo, SVG grafikler (sütun,
çizgi, pasta), Excel / PDF / CSV, kaydet / paylaş ve gösterge paneli. Tablo ve grafik tek başına da kullanılır.

```html
<link rel="stylesheet" href="canfx.css"><link rel="stylesheet" href="pivot.css">
<div id="pivot" style="height: 100vh"></div>
<script src="icons.js"></script><script src="client.js"></script><script src="pivot.js"></script>
<script>
  CanFxPivot.mount(document.getElementById('pivot'), { client: CanFxReporting.createClient({ baseUrl: '/api/reporting' }), locale: 'tr', culture: 'tr-TR' });
</script>
```

### Web tasarımcı ve görüntüleyici

Tasarımcı, görüntüleyici ve pivot arayüzü `CanFx.Reporting.AspNetCore` paketine gömülüdür; tek satırla hazır sayfalar olarak gelir:

```csharp
app.MapCanReporting("/api/reporting");
app.MapCanReportingUi("/reporting");      // o => { o.Currency = "TRY"; o.Designer = false; o.Locale = "tr"; }
```

| Sayfa | Ne açar |
|---|---|
| `/reporting` | Giriş sayfası (bağlantılar) |
| `/reporting/viewer?report=Fatura` | Görüntüleyici |
| `/reporting/designer?report=Fatura` | Belge tasarımcısı (adsız açılırsa boş rapor) |
| `/reporting/pivot?source=sales` | Pivot tasarımcı (`?report={kimlik}`: kayıtlı rapor) |
| `/reporting/dashboard?name=ozet` | Gösterge paneli |

Sayfalar giriş ister (`RequireAuthorization`, kapatılabilir); veriyi ve yetkiyi `MapCanReporting` uçları denetler. Arayüz dili
isteğin dilidir (`UseRequestLocalization`; adreste `?lang=tr` / `?lang=en`), tema `?theme=light|dark`. Sayfalarda satır içi
betik ve stil yoktur, sıkı Content-Security-Policy ile çalışır. Dosyalar `/reporting/assets/...` altından ETag ile sunulur.

Arayüzü kendi sayfana gömmek istersen dosyalar `clients/reporting-designer` klasöründedir (yalnızca HTML, CSS ve JavaScript;
bağımlılık ve derleme adımı yok) ya da aynı dosyaları `/reporting/assets/` altından yükleyebilirsin:

```html
<link rel="stylesheet" href="canfx.css">
<link rel="stylesheet" href="viewer.css">
<div id="viewer" style="height: 100vh"></div>
<script src="icons.js"></script>
<script src="client.js"></script>
<script src="viewer.js"></script>
<script>
  const client = CanFxReporting.createClient({ baseUrl: '/api/reporting' });
  CanFxViewer.mount(document.getElementById('viewer'), { client, report: 'Fatura', parameters: { invoiceId: 42 } });
</script>
```

- **Görüntüleyici** (`viewer.js`): rapor listesi, parametre formu, sayfalar, arama, dışa aktarma (PDF, Excel, Word, HTML
  ...), zamanlanmış e-posta gönderimi (Schedule…).
- **Tasarımcı** (`designer.js`): bantlar ve öğeler sürükle-bırak, çoklu seçim ve hizalama, ifade düzenleyici, koşullu
  biçimlendirme, tablo / matris / grafik pencereleri, veri kaynağı / parametre / süzgeç / stil pencereleri, kâğıt
  boyutları, açılır kapanır paneller, açık ve koyu tema; Preview sekmesi kaydedilmemiş raporu sunucuda basar.
- **Rapor sihirbazı**: otomatik yerleşim ya da 26 hazır şablondan biri (liste, fatura, etiket, stok hareketi, yaşlandırma,
  e-posta ...); şablonun alanları kaynağın alanlarıyla kendiliğinden eşleşir.
- Aynı tasarımcı Rider eklentisinin içinde de çalışır ([CanFx Generator](https://github.com/oguzhan-c/Generator)).

Ayrıntı ve bütün seçenekler: [`clients/reporting-designer/README.md`](clients/reporting-designer/README.md).

### Belge raporları

Pivot "analiz" içindir; fatura, irsaliye, sipariş listesi, ekstre gibi **sayfalı belgeler** `CanFx.Reporting.Documents`
ile (FastReport / DevExpress'teki bantlı model). Rapor çözümde bir dosyadır (`Reports/Fatura.cfxreport`, JSON) ve
derlemeye gömülür; veri kaynakları, yetki, parametreler ve ifade dili pivotla aynıdır.

```xml
<ItemGroup>
  <EmbeddedResource Include="Reports\**\*.cfxreport" />
</ItemGroup>
```

```csharp
builder.Services.AddCanReporting()
    .AddSource("orders", sp => sp.GetRequiredService<AppDbContext>().OrderLines.AsNoTracking())
    .AddDocuments(typeof(Program).Assembly);              // gömülü .cfxreport dosyaları

PrintedDocument printed = await documents.RenderAsync(documents.Find("Fatura")!, new Dictionary<string, object?> { ["orderId"] = id }, ct);
byte[] pdf = ReportDocumentExporter.ToPdf(printed);
string html = ReportDocumentExporter.ToHtml(printed);     // önizleme
```

Bantlar: `ReportHeader` (bir kez), `PageHeader` / `PageFooter` (her sayfa; `PrintOnFirstPage`, `PrintOnLastPage`),
`Groups[i].Header` / `Footer` (grup değeri değişince; `KeepTogether`, `PageBreakBefore`, `RepeatHeader`), `Detail`
(her satır), `ReportFooter` (bir kez), `NoData` (satır yoksa). Bant: `Height` (mm), `CanGrow`, `CanShrink`,
`KeepTogether`, `PageBreakBefore/After`, `Visible` (ifade), `Background`. Öğeler: `text`, `line`, `rectangle`
(konum ve ölçüler mm; adlı biçimler `Styles`).

Metin, sabit yazı ve süslü parantez içinde ifade: `Müşteri: {[customer]}`, `{Sum([amount])}`,
`Sayfa {PageNumber()} / {TotalPages()}`. Toplamalar (`Sum`, `Avg`, `Count`, `CountDistinct`, `Min`, `Max`) bandın
kapsamında hesaplanır: grup altlığında grubun, rapor altlığında tüm raporun, sayfa altlığında o sayfanın satırları
(sayfa toplamı). Büyüyen metin altındaki öğeleri iter; sığmayan bant sonraki sayfaya geçer, açık grupların başlıkları
yeni sayfada tekrar basılır; grup başlığı sayfa dibinde yalnız kalmaz. Sayfa bilgisi en sonda hesaplanır (iki geçiş).
Denetim: `ReportDocumentJson.Validate(document, fields)` bütün hataları döner. Yazı tipi verilmezse PDF standart
Helvetica kullanır (Türkçe harfler dahil); `AddFonts` ile verilen TrueType yazı tipleri PDF'e gömülür (alt küme).

Diğer DevExpress karşılıkları:

- **Kenar boşluğu bantları** `TopMargin` / `BottomMargin` (her sayfada kenar boşluğunun içinde), **dikey bantlar**
  `VerticalBands` (satırlar sütun; şerit dolunca başlık tekrarlanır), **rulo kağıt** `Page.RollPaper` (fiş: sayfa
  içeriğe göre uzar), tasarımcı ölçü birimi `Unit` (tanım her zaman mm).
- **Dışa aktarma**: RTF, MHT (tek dosya HTML arşivi), düz metin ve Excel 97-2003
  (`ReportDocumentFormat.Rtf / Mht / Text / Xls`; XLS: BIFF8, XLSX seçenekleri, sayfa başına 65 536 satır / 256 sütun,
  56 renklik palet).
- **PDF içeriği** `PdfContentItem` (`"type": "pdf"`): başka PDF'in sayfaları ayrı rapor sayfaları olarak (ya da ilk sayfa
  kutuda); PDF çıktısında vektörel form nesnesi, PNG / JPEG'de (`CanFx.Reporting.Skia`) çizilir, diğer çıktılarda yer
  tutucu. Sayfa döndürme (`/Rotate`) uygulanır; FlateDecode, LZW, ASCIIHex, ASCII85 ve RunLength süzgeçleri; açma parolası
  olmayan şifreli PDF'ler (izin kısıtlı: RC4, AES-128, AES-256) okunur, açma parolası isteyen PDF boş kutu olur.
- **Önizlemede düzenleme** `EditOptions` (metin, onay kutusu; aynı `GroupId` seçenek düğmesi): görüntüleyicide girdi,
  PDF'te form alanı (AcroForms; gruplu kutular tek seçenek düğmesi alanı); dışa aktarırken düzenlenen değerler basılır.
- **Rapor kalıtımı** `BaseReport`: temel raporun kopyası, yalnızca değiştirilenler (öğeler ve parametreler ada göre birleşir).
- **Parametre olayları** `IReportParameterEvents`: form öncesi (`BeforeShowAsync`), değer değişince (`ValueChangedAsync`,
  bağımlı değerler), çalıştırmadan önce (`SubmitAsync`, doğrulama).
- **Grafik**: çoklu panel (`ChartSeries.Pane`), nokta işaretleri (`Marker`, `MarkerSize`), çizgi stili / kalınlığı,
  eksen kırılması (`ScaleBreaks` elle, `AutoScaleBreaks` en büyük boşlukta), pasta dönüş yönü (`PieClockwise`).

Yazı tipleri Google Fonts'tan seçilebilir: katalog bütün aileleri sunar, yalnızca seçilen iner (dış paket yok):

```csharp
builder.Services.AddCanReporting()
    .AddDocuments(typeof(Program).Assembly)
    .AddGoogleFonts(o => o.CacheDirectory = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "fonts"));
```

- `GET /fonts?search=&category=&subset=&skip=&take=`: katalog (tasarım yetkisi); `POST /fonts/{aile}`: arka planda
  indirir (202); `GET /fonts/installed`: kullanılabilir aileler.
- Rapor kaydedilince (`PUT /documents/{ad}`) ve basılırken kullandığı eksik aileler kendiliğinden iner; basarken en çok
  `RenderTimeout` (20 sn) beklenir, sonra Helvetica ile basılır ve indirme sürer.
- Kesimler statik TrueType olarak iner (düz, kalın, eğik, kalın eğik), lisans dosyası (`*-LICENSE.txt`) yanına yazılır;
  uygulama yeniden başlayınca önbellekten (`fonts.json`) okunur. Yalnızca Google adreslerine gidilir, dosya TrueType ve
  boyut sınırı içinde olmalı. İsteğe bağlı `ApiKey` (Developer API; user-secrets) verilirse resmi API kullanılır.

PNG / JPEG çekirdek paketi dış pakete bağlamamak için ayrı pakettedir (`CanFx.Reporting.Skia`, SkiaSharp):

```csharp
builder.Services.AddCanReporting()
    .AddDocuments(typeof(Program).Assembly)
    .AddSkiaImageExport();   // ReportDocumentFormat.Png / Jpeg; görüntüleyici GET /documents/formats ile listeye ekler
```

Tek sayfa ya da `Image.SingleFile` tek görüntü verir; birden çok sayfa ZIP içinde `001.png`, `002.png` … olarak gelir.
Seçenekler `ExportOptions.Image`: `Resolution` (36-600 dpi, varsayılan 96), `Quality` (JPEG, 1-100), `Transparent` (PNG).
Metin raporun TrueType yazı tipleriyle (`AddFonts`) çizilir; yoksa sistemdeki Helvetica eşdeğeri (Arial, Liberation Sans …).
PDF içeriği öğesinin sayfaları da çizilir: yollar, renkler, saydamlık, görüntüler (JPEG ve ham), form nesneleri ve metin
(gömülü TrueType glif çizgileriyle; gömülü olmayan yazı tipi sistemdeki eşdeğeriyle). Gölgeleme / desen dolguları ve
JPEG 2000 / CCITT / JBIG2 görüntüleri çizilmez.
Linux / Docker imajında fontconfig ve bir yazı tipi paketi gerekir (ör. `fonts-liberation`), yoksa
`AddSkiaImageExport(o => o.FallbackFont = File.ReadAllBytes("Fonts/Arimo-Regular.ttf"))`.

## Geliştirme

```bash
dotnet build Reporting.slnx
dotnet test --solution Reporting.slnx
build/pack-local.sh                    # yerel sürümle paketler → artifacts/packages
./build/ci.sh client                   # reporting-designer sözdizimi denetimi (node --check)
```

## Sürümler

- Paketler bu reponun sürümüyle yayınlanır: `Directory.Build.props` → `VersionPrefix`. CanFx (Core) sürümünden
  bağımsızdır; kullanılan Core sürümü `CanFxVersion`.
- Yayınlanmamış Core paketleriyle derlemek: Core'da `build/pack-local.sh`, sonra burada
  `CANFX_VERSION=$(cat ../Core/artifacts/local-version.txt) CANFX_FEED=$PWD/../Core/artifacts/packages dotnet build Reporting.slnx`.
- Yayın: `CHANGELOG.md`'de `## [x.y.z] - YYYY-AA-GG` bölümü, sonra `vx.y.z` etiketi. CI (GitHub Actions) derler, test
  eder ve nuget.org'a gönderir (Trusted Publishing).
