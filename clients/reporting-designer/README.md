# CanFx Report Designer (web)

`.cfxreport` dosyaları için tarayıcıda çalışan tasarımcı. Saf HTML, CSS ve JavaScript: bağımlılık ve derleme adımı yok.

Denemek için `index.html` dosyasını tarayıcıda aç. Örnek rapor yüklenir; **Open** ile kendi `.cfxreport` dosyanı açabilir, **Save** ile indirebilirsin.

## Dosyalar

| Dosya | İçerik |
|---|---|
| `designer.js` | Tasarımcı: model, tuval, sürükleme, özellik paneli, geçmiş |
| `designer.css` | Görünüm; açık ve koyu tema (`.cfx` / `.cfx-dark`) |
| `icons.js` | Özgün ikon seti (SVG yolları) |
| `index.html`, `sample.js` | Tek başına deneme sayfası ve örnek rapor |

## Kullanım

```html
<link rel="stylesheet" href="designer.css">
<div id="designer" style="height: 100vh"></div>
<script src="icons.js"></script>
<script src="designer.js"></script>
<script>
  const designer = CanFxDesigner.mount(document.getElementById('designer'), {
    report: reportJsonTextOrObject,
    sources: [{ name: 'brands', caption: 'Brands', fields: [{ name: 'Name', type: 'String' }] }],
    theme: 'auto',                       // 'light' | 'dark' | 'auto'
    onChange: (json) => { /* her değişiklikten sonra dosya metni */ },
    onSave: (json) => { /* verilirse Save bunu çağırır, Open düğmesi gizlenir */ },
    onRequest: (name, json) => { /* preview, validate, wizard, dataSource, parameters, filter */ },
  });
  designer.getJson(); designer.setReport(json); designer.setTheme('dark');
  designer.setSources(sources); designer.setStatus('No errors');
</script>
```

## Şu an yapabildikleri

- Bantlar: sabit bantlar, gruplar, alt bantlar, dikey bantlar, detay raporları (gösterim); bant ekleme, grup ekleme, bant kaldırma, yüksekliği sürükleyerek değiştirme
- Öğeler: araç kutusundan tıklayarak ya da sürükleyerek ekleme; seçme, taşıma, boyutlandırma, bantlar arası taşıma; ızgaraya yapışma (Alt: serbest)
- Metin, çizgi, dikdörtgen ve tablo gerçek görünümüyle; diğer türler ikonlu yer tutucu olarak çizilir
- Özellik paneli (sık kullanılanlar ve "All properties"), alan listesi, rapor gezgini
- Geri al / yinele, kes / kopyala / yapıştır / çoğalt, ok tuşlarıyla kaydırma, yakınlaştırma
- Bilinmeyen alanlar olduğu gibi korunur; çıktı biçimi Rider eklentisindeki `ReportJson.write` ile aynıdır

## Henüz olmayanlar

Çoklu seçim ve hizalama komutları, tablo/matris/grafik düzenleyicileri, stiller, kural sayfası, parametreler, filtre, çeviriler, sihirbaz, önizleme (bunlar `onRequest` ile ev sahibi uygulamaya bırakılır), panel içindeki öğelerin düzenlenmesi, detay raporu bantlarının kaldırılması.
