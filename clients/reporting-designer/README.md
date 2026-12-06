# CanFx Reporting (web)

`.cfxreport` raporları için tarayıcıda çalışan **tasarımcı** ve **görüntüleyici**. Saf HTML, CSS ve JavaScript: bağımlılık ve derleme adımı yok.

Denemek için dosyaları tarayıcıda aç:

- `index.html`: tasarımcı
- `viewer.html`: görüntüleyici

İkisi de `sample.js` içindeki sahte sunucuyla çalışır; gerçek veri ve gerçek dosya çıktısı için CanFx.Reporting sunucusuna (`app.MapCanReporting`) bağlanmak gerekir.

## Dosyalar

| Dosya | İçerik |
|---|---|
| `canfx.css` | Ortak görünüm: açık / koyu tema, ikonlar, düğmeler, menü |
| `icons.js` | Özgün ikon seti (SVG yolları) |
| `client.js` | Sunucu uçlarının istemcisi (`CanFxReporting.createClient`) |
| `designer.js`, `designer.css` | Tasarımcı |
| `templates.js` | Hazır rapor şablonları (`window.CanFxTemplates`); `python3 tools/gen_templates.py` üretir |
| `viewer.js`, `viewer.css` | Görüntüleyici |
| `boot.js`, `ui.css` | Hazır sayfaların açılışı (`app.MapCanReportingUi()`): ayarları `data-*` özelliklerinden ve adresten okur |
| `i18n.js` | Tasarımcı ve görüntüleyicinin arayüz çevirileri (Türkçe); isteğe bağlı, bkz. *Arayüz dili* |
| `pivot.js`, `pivot.css` | Pivot raporları: tasarımcı, tablo, grafik, gösterge paneli |
| `pivot.html`, `pivot-sample.js` | Pivot deneme sayfası ve sahte sunucu |
| `tests/pivot.test.js`, `tests/designer.test.js`, `tests/viewer.test.js`, `tests/i18n.test.js` | Duman testleri (sahte DOM, `tests/fake-dom.js`): `node tests/pivot.test.js` ... |
| `index.html`, `viewer.html`, `sample.js` | Deneme sayfaları, örnek rapor ve sahte sunucu |

## Arayüz dili

Tasarımcı ve görüntüleyicinin metinleri İngilizcedir; `i18n.js` yüklenip `locale` verilirse çevrilir (Türkçe hazır gelir):

```html
<script src="i18n.js"></script>            <!-- designer.js / viewer.js'ten önce -->
<script>
  CanFxDesigner.mount(el, { locale: 'tr', ... });
  CanFxViewer.mount(el, { locale: 'tr', culture: 'tr-TR', ... });   // locale: arayüz, culture: raporun dili ve sayı biçimi
</script>
```

Yalnızca arayüz çevrilir: raporun içeriği, alan adları ve `.cfxreport` dosyasına yazılan değerler değişmez. Başka dil:
`CanFxI18n.add('de', { 'Save': 'Speichern', 'Remove column ': 'Spalte entfernen: ', ... })` (anahtar İngilizce metnin
kendisidir; sonu boşlukla biten anahtar önektir, `{0}` içeren anahtar biçim dizesidir) ya da doğrudan
`locale: { 'Save': 'Speichern' }`. Çevirisi olmayan metin İngilizce kalır. Deneme sayfalarında `?lang=tr` / `?lang=en`.
Sayfadaki bütün tasarımcılar aynı dili kullanır. Pivot arayüzünün çevirileri kendi içindedir (`CanFxPivot.labels`).

## Görüntüleyici

```html
<link rel="stylesheet" href="canfx.css">
<link rel="stylesheet" href="viewer.css">
<div id="viewer" style="height: 100vh"></div>
<script src="icons.js"></script>
<script src="client.js"></script>
<script src="viewer.js"></script>
<script>
  const client = CanFxReporting.createClient({ baseUrl: '/api/reporting' });
  const viewer = CanFxViewer.mount(document.getElementById('viewer'), {
    client,
    report: 'Fatura',                  // verilmezse kullanıcının görebildiği raporlar listelenir
    parameters: { invoiceId: 42 },
    culture: 'tr-TR',
    theme: 'auto',
  });
</script>
```

Yapabildikleri: rapor seçimi, parametre formu (metin, sayı, tarih, evet/hayır, seçenekli, çok değerli, aralık, kademeli seçenekler), sayfalar arası gezinme, yakınlaştırma ve genişliğe sığdırma, belgede arama, içindekiler (yer imleri), bağlantılar (web, belge içi çapa, ayrıntı raporu ve geri dönüş), dışa aktarma (sunucunun desteklediği biçimler: PDF, HTML, Excel, Word, CSV...) ve yazdırma (PDF'i yeni sekmede açar).

Sayfaları sunucu üretir; görüntüleyici yalnızca çizer. Bu yüzden ekrandaki sayfa ile dışa aktarılan dosya aynı düzendedir.

Henüz olmayanlar: düzenlenebilir alanlar, sayfa yapısını görüntüleyiciden değiştirme, e-posta ile gönderme, arka planda dışa aktarma işleri, sıralama / daraltma etkileşimleri.

## Tasarımcı

```html
<link rel="stylesheet" href="canfx.css">
<link rel="stylesheet" href="designer.css">
<div id="designer" style="height: 100vh"></div>
<script src="icons.js"></script>
<script src="client.js"></script>
<script src="templates.js"></script>   <!-- isteğe bağlı: sihirbazın şablon galerisi -->
<script src="designer.js"></script>
<script>
  const designer = CanFxDesigner.mount(document.getElementById('designer'), {
    client,                              // verilirse Save sunucuya yazar, Export sunucudan dosya alır
    reportName: 'Fatura',                // sunucudaki raporu açar; ya da report: json metni / nesnesi
    sources: [{ name: 'brands', caption: 'Brands', fields: [{ name: 'Name', type: 'String' }] }],
    theme: 'auto',                       // 'light' | 'dark' | 'auto'
    onChange: (json) => { /* her değişiklikten sonra dosya metni */ },
    onSave: (json) => { /* verilirse Save bunu çağırır (Rider: dosyaya yaz) */ },
    onExport: (format, json) => { /* verilirse Export bunu çağırır (Rider: canfxgen report preview) */ },
    onRequest: (name, json) => { /* validate, dataSource, parameters, filter */ },
    onAuto: (message) => { /* sihirbazın otomatik düzeni; yanıt: designer.autoResult({ id, purpose, ok, layout, report }) */ },
    onPreview: (message) => { /* önizleme sekmesi; yanıt: designer.previewResult({ id, ok, html, error, info }) */ },
    functions: [{ name: 'Sum', signature: 'Sum(x)', description: 'Toplam' }],   // isteğe bağlı: ifade düzenleyicinin listesi
    templates: [],                       // isteğe bağlı: .cfxtemplate nesneleri (verilmezse window.CanFxTemplates ya da sunucu)
  });
  designer.getJson(); designer.setReport(json); designer.load('Fatura'); designer.setTheme('dark');
  designer.setSources(sources); designer.setStatus('No errors');
  designer.setFunctions(list); designer.setTemplates(list); designer.setView('preview');
</script>
```

**Dışa aktarma:** Export menüsü PDF, HTML, Excel, Word, CSV, RTF ve düz metin sunar. Dosyayı sunucu üretir ve saklı raporu basar; kaydedilmemiş değişiklik varsa tasarımcı önce kaydetmeni ister.

**Önizleme sekmesi:** üstteki Design / Preview düğmeleri tuval ile çıktı arasında geçer. `onPreview` verilmişse HTML'i ev sahibi üretir (Rider: `canfxgen report preview`, sahte veriyle); verilmemişse sunucudan saklı raporun HTML çıktısı alınır (kaydedilmemiş değişiklik varsa önce kaydetmek gerekir).

**Rapor sihirbazı:** iki yol sunar. *Automatic layout* alanlardan liste raporu kurar (`onAuto`). *From a template* hazır şablonlardan birini seçtirir; şablonun yuvaları kaynağın alanlarına otomatik eşlenir (sunucudaki `ReportTemplateApplier.Suggest` ile aynı kural), eşlenmeyenler elle seçilir. Şablonlar `templates.js` ile gelir; yoksa sunucunun `/templates` uçları kullanılır.

**İfade düzenleyici:** özellik panelinde ifade alan satırların yanındaki *ƒ* düğmesi ya da metin öğesine çift tıklama açar. Alan ve fonksiyon listesinden tıklayarak ekleme, yazarken tamamlama (Tab), parantez / tırnak / bilinmeyen alan ve fonksiyon için hızlı denetim. Asıl denetimi yine motor yapar.

**Pencereler:** araç çubuğundaki Data source, Parameters, Filter ve Styles düğmeleri artık tasarımcının kendi pencerelerini açar. Özellik panelindeki *Formatting rules…* koşullu biçimlendirme kurallarını (koşul → stil ya da gizle / göster) düzenler; tablo, grafik ve matris öğelerinde *Edit …* düğmesi (ya da çift tıklama) öğenin düzenleyicisini açar.

**Çoklu seçim:** Shift / Cmd + tık ya da bandın boş yerinden sürükleme (lastik bant); Cmd + A banttaki hepsini seçer. Seçili öğeler birlikte taşınır, silinir, kopyalanır; *Arrange* menüsü hizalar, aynı boyuta getirir, eşit aralıkla dağıtır (aynı banttaki öğeler).

**Kaydetmeden önizleme / dışa aktarma:** istemci tanımı istekle yollar (`definition`); sunucu saklı raporu değil tasarımcıdaki son hali basar (tasarım yetkisi ister).

**Kağıt:** araç çubuğundaki listeden ya da cetvelin köşesindeki kağıt adına tıklayınca açılan **Page setup** penceresinden: A4, A3, A5, Letter, Legal ve 29 hazır ölçü (A0-A7, B3-B6, zarflar, etiket ve kartlar, 57 / 58 / 76 / 80 / 110 mm fiş ruloları), elle genişlik ve yükseklik, yön, kenar boşlukları. **Rulo kağıt** (fiş ve termal yazıcı) işaretliyse sayfa içeriğe göre uzar; yalnızca genişlik önemlidir. Yan paneller ok düğmeleriyle katlanır.

### Şu an yapabildikleri

- Bantlar: sabit bantlar, gruplar, alt bantlar, dikey bantlar, detay raporları (gösterim); bant ekleme, grup ekleme, bant kaldırma, yüksekliği sürükleyerek değiştirme
- Öğeler: araç kutusundan tıklayarak ya da sürükleyerek ekleme; seçme, taşıma, boyutlandırma, bantlar arası taşıma; ızgaraya yapışma (Alt: serbest)
- Metin, çizgi, dikdörtgen ve tablo gerçek görünümüyle; diğer türler ikonlu yer tutucu olarak çizilir
- Özellik paneli (sık kullanılanlar ve "All properties"), alan listesi, rapor gezgini; grup bandında gruplama ifadesi
- Önizleme sekmesi, şablon galerili rapor sihirbazı, ifade düzenleyici
- Geri al / yinele, kes / kopyala / yapıştır / çoğalt, ok tuşlarıyla kaydırma, yakınlaştırma
- Bilinmeyen alanlar olduğu gibi korunur; çıktı biçimi Rider eklentisindeki `ReportJson.write` ile aynıdır

### Henüz olmayanlar

Çeviriler, sıralama, hesaplanan alanlar, parametre seçenek listeleri ve arama kaynakları (bunlar için dosya elle ya da Classic Designer ile düzenlenir), panel içindeki öğelerin düzenlenmesi, detay raporu bantlarının kaldırılması.

## Pivot

Son kullanıcının kendi özet raporunu kurduğu ekran (Excel PivotTable / DevExpress PivotGrid benzeri). Hesabı sunucu yapar
(`POST /run`); burada tanım kurulur ve sonuç çizilir. Denemek için `pivot.html` dosyasını aç.

```html
<link rel="stylesheet" href="canfx.css">
<link rel="stylesheet" href="pivot.css">
<div id="pivot" style="height: 100vh"></div>
<script src="icons.js"></script>
<script src="client.js"></script>
<script src="pivot.js"></script>
<script>
  const client = CanFxReporting.createClient({ baseUrl: '/api/reporting' });
  const pivot = CanFxPivot.mount(document.getElementById('pivot'), {
    client,
    source: 'sales',                   // verilmezse kullanıcı listeden seçer
    report: null,                      // kayıtlı raporun kimliği verilirse o açılır
    locale: 'tr',                      // arayüz dili: 'tr' | 'en' | kendi metinlerin (CanFxPivot.labels.tr'yi örnek al)
    culture: 'tr-TR', currency: 'TRY', // sayı ve tarih biçimi
    theme: 'auto',
    onNotify(message, kind) {},        // "Rapor kaydedildi." gibi bildirimler
    onChange(definition) {},
  });
</script>
```

- **Alanlar** solda: bölgeye sürükle ya da çift tıkla (sayı Değerler'e, diğerleri Satırlar'a). Bölgeler arasında sürükle;
  bölgenin dışına bırakılan alan kaldırılır.
- **Çipe tıkla**: ayarlar. Boyutta başlık, tarih aralığı (yıl, ay, çeyrek ...), aralık genişliği, sıralama (ada ya da değere
  göre), İlk N ve "Diğer". Değerde özet (toplam, ortalama, ortanca, yüzdelik ...), gösterim (satır / sütun / genel toplama
  oranı, kümülatif, öncekinden fark, sıra) ve biçim. Filtrede koşul ve değerler.
- **Hesaplanmış alan**: ifade sunucuda denetlenir (`[amount] / [quantity]`); listede yanındaki ƒ düğmesi düzenler.
- **Tablo**: ara toplamlar, açılır kapanır gruplar, sabit başlık ve ilk sütun. **Grafik**: sütun, çizgi, pasta (SVG).
- **Kaydet / Aç / Farklı kaydet / Sil** (sunucuda depo varsa), **dışa aktarma**: Excel, PDF, CSV.

Parçalar tek başına da kullanılır (ör. kayıtlı bir raporun sonucunu sayfaya koymak):

```js
const result = await client.runSavedReport(id);
host.replaceChildren(CanFxPivot.table(result, { culture: 'tr-TR', totalLabel: 'Toplam' }));
host.appendChild(CanFxPivot.chart(result, { type: 'bar', measure: 0, culture: 'tr-TR' }));   // kapsayıcıya "cfx cfp" sınıflarını ver (renkler)

CanFxPivot.dashboard(document.getElementById('panel'), { client, name: 'ozet', locale: 'tr', culture: 'tr-TR', refreshSeconds: 60 });
```

Gösterge paneli sunucuda `AddDashboard` ile tanımlanır; bileşenler sayı (KPI), grafik ya da tablodur.

**Parametreler**: seçenekler satırındaki *Parametreler…* düğmesi tanımları açar (ad, tip, başlık, isteğe bağlı). Filtre
penceresinde değer yerine bir parametre seçilebilir (`Ülke eşittir ?ulke`); tanımlı parametreler tablonun üstünde form olarak
görünür ve rapor girilen değerlerle çalışır. Başlangıç değerleri `parameters` seçeneğiyle verilir.

**Ayrıntıya inme**: tablodaki bir hücreye tıklayınca o hücreyi oluşturan ham satırlar bir pencerede açılır
(`client.drillDown` → `POST /drilldown`). Sütun başlığına tıklamak sıralar, satırlar 50'şer sayfalanır; sıralama ve
sayfalama sunucuda yapılır. İstemcide `drillDown` yoksa hücreler tıklanmaz.

