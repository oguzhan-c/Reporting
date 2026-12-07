# Değişiklik geçmişi

Bu dosya [Keep a Changelog](https://keepachangelog.com/tr-TR/1.1.0/) biçimindedir; sürümler
[Semantic Versioning](https://semver.org/lang/tr/)'e uyar. Tüm `CanFx.Reporting.*` paketleri aynı sürümle yayınlanır.

- **major** (2.0.0): kırıcı değişiklik (public API'den bir şey kaldırıldı/değişti, davranış uyumsuz değişti)
- **minor** (1.3.0): geriye uyumlu yeni özellik (`feat` commit'leri)
- **patch** (1.2.1): geriye uyumlu düzeltme (`fix` commit'leri)
- 1.0.0'dan önce (0.x) minor sürümler de kırıcı olabilir.

Yayın: `## [Unreleased]` başlığını `## [x.y.z] - YYYY-AA-GG` yap, `Directory.Build.props`'taki `VersionPrefix`'i bir
sonraki sürüme al, commit'le ve `vx.y.z` etiketini push et. CI paketleri derler, test eder ve NuGet'e yayınlar
(bu dosyada sürümün bölümü yoksa yayın durur).

## [Unreleased]

## [0.8.0] - 2026-12-06

### Değişti

- İlk sayfada rapor başlığı artık sayfa başlığının üstünde basılır (önce başlık, sonra sütun başlıkları; DevExpress'teki sıra).

### Kaldırıldı

- `@canfx/reporting-react` (`clients/reporting-react`): React istemcisi kaldırıldı. Belge raporlarının tasarımcısı ve
  görüntüleyicisi ile pivot arayüzü `clients/reporting-designer` içindedir (yalnızca HTML, CSS ve JavaScript); uçlar aynıdır.

### Düzeltildi

- Pivot raporda tarih filtresi PostgreSQL'de (`timestamp with time zone`) gruplamayı belleğe düşürüyordu: gruplayan sorgu da
  tarih sabitleri UTC sayılarak yeniden denenir, özet veritabanında kalır (`mode: database`).

- `ReportEngine.DrillDown`: yıldan bağımsız tarih gruplamalarında (çeyrek, ay, haftanın günü, ayın günü, saat, yıl-hafta) ve
  aralık / ilk harf gruplamalarında hücrenin satırları bulunamıyordu. Artık her satırın anahtarı pivotla aynı kuralla
  hesaplanıp karşılaştırılır; boyut sayısından fazla anahtar verilirse hata döner.

- EF Core kaynağında veritabanı sağlayıcısı süzgeçli sorguyu çalıştıramazsa (ör. Npgsql: `timestamp with time zone`
  sütununun türü belirsiz tarihle karşılaştırılması) rapor artık hata vermez: sorgu önce tarih sabitleri UTC sayılarak
  yeniden denenir (süzme veritabanında kalır), o da olmazsa satırlar okunur ve süzme bellekte yapılır. Pivot raporların
  bellek modundaki okuması da aynı yolu kullanır.

### Eklendi
- Web tasarımcı: sayfa daralınca (kağıt, yön ya da kenar boşluğu) taşan bantların öğeleri yeni genişliğe orantılı sığdırılır
  (tablo sütunları ve panel içindekiler dahil); sığan bantlara dokunulmaz, geri al eski haline döndürür.
- Hazır şablon: **Fiş (80 mm rulo)** (`Fis`): fiş ve termal yazıcılar için; her belge ayrı fiş, kalemler ve toplam.
- Görüntüleyicinin duman testi (`tests/viewer.test.js`); CI'da PostgreSQL servisi: `CanFx.Reporting.Postgres.Tests` her derlemede
  gerçek sunucuya karşı çalışır.
- Web arayüzü pakete gömüldü: `app.MapCanReportingUi("/reporting")` (CanFx.Reporting.AspNetCore) tasarımcıyı, görüntüleyiciyi,
  pivotu ve gösterge panelini hazır sayfalar olarak sunar (`/reporting/viewer`, `/designer`, `/pivot`, `/dashboard`); dosyaları
  kopyalamak gerekmez. Giriş ister, isteğin dilinde açılır, satır içi betik yoktur (sıkı CSP ile çalışır).
- Belge tasarımcısı ve görüntüleyici Türkçe: `CanFxDesigner.mount(el, { locale: 'tr' })`, `CanFxViewer.mount(el, { locale: 'tr' })`.
  Çeviriler `i18n.js` dosyasındadır (yüklenmezse ya da dil verilmezse arayüz İngilizce kalır); yeni dil
  `CanFxI18n.add('de', { ... })` ile eklenir. Yalnızca arayüz çevrilir: raporun içeriği, alan adları ve dosyaya yazılan
  değerler aynı kalır. `tests/i18n.test.js` kaynak koddaki her arayüz metninin çevirisi olduğunu denetler.
- Pivot hücresinden ayrıntıya inme: `POST /drilldown` hücreyi oluşturan ham satırları sayfalı ve sıralı döner
  (`IReportService.DrillDownAsync`; hücre anahtarları kaynakta ön filtre olur, böylece yalnızca ilgili satırlar okunur).
  Pivot arayüzünde hücreye tıklayınca ayrıntı penceresi açılır (sütun başlığına tıkla: sırala; önceki / sonraki sayfa).
  `client.js`: `drillDown`.
- Web tasarımcı: **Page setup** penceresi (cetvelin köşesindeki kağıt adına tıkla): 34 hazır kağıt (ISO A / B, Kuzey Amerika,
  zarflar, etiket ve kartlar, fiş ruloları), elle genişlik / yükseklik, yön, kenar boşlukları ve **rulo kağıt** (fiş ve termal
  yazıcılar: sayfa içeriğe göre uzar). Küçük kağıt seçilince kenar boşlukları 3 mm'ye iner. `tests/designer.test.js`.
- Pivot arayüzü (`pivot.js`, `pivot.css`): sürükle-bırak tasarımcı (alanlar, Filtreler / Sütunlar / Satırlar / Değerler,
  boyut / değer / filtre ayarları, hesaplanmış alan), ara toplamlı ve açılır kapanır tablo, sütun / çizgi / pasta grafik,
  kaydet / aç / sil, Excel / PDF / CSV, gösterge paneli (`CanFxPivot.dashboard`); Türkçe ve İngilizce arayüz (`locale`).
  `client.js`: `run`, `validate`, `exportReport`, kayıtlı raporlar ve gösterge paneli yöntemleri. Deneme: `pivot.html`.
  Parametreler: tanım penceresi (ad, tip, başlık, isteğe bağlı), filtreyi parametreye bağlama ve değer formu.
- `tests/CanFx.Reporting.Postgres.Tests`: gerçek PostgreSQL'e karşı testler (`CAN_TEST_POSTGRES` verilirse çalışır).
- Web tasarımcı: koşullu biçimlendirme kuralları ve stiller, veri kaynağı / parametre / filtre pencereleri, tablo / grafik / matris
  düzenleyicileri, çoklu seçim (Shift + tık, lastik bant, Cmd + A) ve *Arrange* menüsü (hizala, aynı boyut, dağıt), araç çubuğunda
  kağıt ve yön seçimi (hazır özel ölçülerle), katlanır yan paneller.
- Web okuyucu: **Schedule…** penceresi (zamanlanmış e-posta gönderimi; `/subscriptions` uçları).
- `POST /documents/{name}/pages`, `/pages/stream` ve `/export` isteklerinde `definition`: tasarımcının kaydedilmemiş tanımı saklı
  rapor yerine basılır (tasarım yetkisi ister). Web tasarımcı önizleme ve dışa aktarmada bunu kullanır.

- Hazır şablonlar (9 yeni, toplam 26): stok: `StokHareket` (yürüyen bakiyeli stok defteri), `StokDurum` (stok değeri), `KritikStok`,
  `SayimListesi`; mali: `Yaslandirma` (0-30 / 31-60 / 61-90 / 90+ gün); satış: `SatisAnalizi` (pay yüzdeli); e-posta:
  `EpostaSiparisOnayi`, `EpostaStokUyarisi`, `EpostaOdemeHatirlatma`.
- Web tasarımcı (`clients/reporting-designer`): **Preview** sekmesi (çıktıyı tasarımcının içinde gösterir), rapor sihirbazında
  **şablon galerisi** (yuvalar alanlara otomatik eşlenir; `templates.js`, yoksa `/templates` uçları) ve **ifade düzenleyici**
  (alan / fonksiyon listesi, Tab ile tamamlama, hızlı denetim; özellik panelindeki *ƒ* düğmesi ya da metne çift tıklama).
  İstemciye `sources`, `source`, `functions`, `templates`, `applyTemplate` eklendi.
- Rapor şablonları (DevExpress'teki Report Gallery'nin karşılığı): düzen veri kaynağından bağımsız tanımlanır, alanlar yerine
  adlı **yuvalar** (`[$tutar]`, başlık için `[$tutar.caption]`, rapor başlığı için `[$$title]`) kullanır. Şablon bir veri
  kaynağına uygulanınca yuvalar alanlara eşlenir ve normal bir rapor üretilir (`ReportTemplateApplier.Suggest` / `Apply`).
  Otomatik eşleme alan adı ve başlık ipuçlarından yapılır; eşlenemeyen yuvalar kullanıcıdan istenir.
- Kitaplıkla gelen şablonlar (17): liste ve belge: `Liste`, `GrupluListe`, `Belge` (ana-detay), `Fatura` (belge başına sayfa),
  `KayitKarti`, `Mektup` (posta birleştirme); katalog: `UrunKartlari`, `Menu`; etiket: `FiyatEtiketi` (barkodlu), `Rozet`
  (QR'li kartvizit); mali: `Bilanco`, `Ekstre`; e-posta (dar sayfa, HTML'e dışa aktarılıp ileti gövdesi yapılır):
  `EpostaBildirim`, `EpostaHosgeldin`, `EpostaSifreSifirlama`, `EpostaFatura`, `EpostaDuyuru`. `tools/gen_templates.py` ile üretilir. Assembly'lere gömülü `*.cfxtemplate` dosyaları
  `AddDocuments` / `AddTemplates` ile yüklenir; kullanıcı şablonları `IReportTemplateStore` ile saklanır
  (`AddInMemoryTemplateStore`, EF Core: `UseEntityFrameworkStore` yeni `ReportTemplates` tablosunu kullanır, **migration gerekir**).
- React: `TemplateWizard` (şablon galerisi → alan eşleme → ad) ve istemcide `templates`, `template`, `suggestTemplate`,
  `applyTemplate`, `saveDocument`; metinler `turkishTemplateLabels` / `englishTemplateLabels`.
- Uçlar: `GET /templates`, `GET /templates/{ad}`, `POST /templates/{ad}/suggest`, `POST /templates/{ad}/apply`
  (rapor tanımını döndürür, kaydetmez), `PUT` ve `DELETE /templates/{ad}` (tasarım yetkisi).

## [0.7.0] - 2026-11-30

İlk sürüm bu repodan; kod 0.6.0 ile aynı, yalnızca yeri ve paket bilgileri değişti. CanFx (Core) 0.6.0 ile.

### Değişti
- Raporlama paketleri (`CanFx.Reporting`, `.AspNetCore`, `.Documents`, `.EntityFrameworkCore`, `.Jobs`, `.Skia`) ve
  `@canfx/reporting-react` CanFx (Core) reposundan bu repoya taşındı (git geçmişiyle). Paket adları ve ad alanları
  aynı; sürümler bundan sonra Core'dan bağımsız ilerler. Core paketleri NuGet'ten gelir (`CanFxVersion`).
- Paket bilgileri: proje ve kaynak repo adresi artık `https://github.com/oguzhan-c/Reporting` (nuget.org sayfasındaki
  "Source repository" / "Project website" bağlantıları bu sürümle güncellenir). Ürün adı `CanFx Reporting`.
- 0.6.0 ve önceki sürümlerin notları: [Core CHANGELOG](https://github.com/oguzhan-c/Core/blob/main/CHANGELOG.md).
