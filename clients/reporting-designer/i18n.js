// i18n.js: belge tasarımcısı (designer.js) ve görüntüleyicinin (viewer.js) arayüz çevirileri.
// Kaynak dil İngilizcedir ve anahtar metnin kendisidir; bu dosya yüklenmezse ya da dil bulunmazsa arayüz İngilizce kalır.
// Kullanım: CanFxDesigner.mount(el, { locale: 'tr' }) / CanFxViewer.mount(el, { locale: 'tr' }).
// Yeni dil: CanFxI18n.add('de', { 'Save': 'Speichern', ... }) ya da doğrudan locale: { 'Save': 'Speichern' }.
// Sonu boşlukla / iki noktayla biten anahtarlar önektir: 'Remove column ' + 3 → 'Sütunu kaldır: 3'.
// {0}, {1} içeren anahtarlar biçim dizesidir (F('Row {0}, column {1}', 2, 3)).
(function () {
  'use strict';

  const LANGUAGES = {};

  function identity(text) { return text; }

  /** Sözlükten çevirici kurar: tam eşleşme → süs (… ▾ *) ayıklanmış eşleşme → önek. Bulunamayan metin olduğu gibi kalır. */
  function translator(locale) {
    const dict = locale && typeof locale === 'object' ? locale : LANGUAGES[String(locale || 'en').slice(0, 2).toLowerCase()];
    if (!dict) return identity;
    const has = Object.prototype.hasOwnProperty;
    const prefixes = Object.keys(dict).filter(function (k) { return /[ \[?(]$/.test(k) && k.trim().length > 1; }).sort(function (a, b) { return b.length - a.length; });

    function core(text) {
      if (has.call(dict, text)) return dict[text];
      for (let i = 0; i < prefixes.length; i++) {
        const p = prefixes[i];
        if (text.length > p.length && text.lastIndexOf(p, 0) === 0) {
          const rest = text.slice(p.length);
          return dict[p] + (has.call(dict, rest) ? dict[rest] : rest);
        }
      }
      return null;
    }

    return function (text) {
      if (typeof text !== 'string' || text === '') return text;
      const direct = core(text);
      if (direct !== null) return direct;
      const m = /^([\s\S]*?)(\s*(?:…|▾|⇥|\*|\.\.\.))$/.exec(text);
      if (m && m[1]) {
        const inner = core(m[1]);
        if (inner !== null) return inner + m[2];
      }
      return text;
    };
  }

  function add(name, dictionary) {
    const key = String(name).slice(0, 2).toLowerCase();
    LANGUAGES[key] = Object.assign(LANGUAGES[key] || {}, dictionary);
  }

  add('tr', {
    // ---- genel
    "OK": "Tamam", "OK (Cmd/Ctrl + Enter)": "Tamam (Cmd/Ctrl + Enter)", "Cancel": "Vazgeç", "Close": "Kapat", "Save": "Kaydet", "Saved": "Kaydedildi",
    "Saving": "Kaydediliyor", "Open": "Aç", "Delete": "Sil", "Add": "Ekle", "Refresh": "Yenile", "Yes": "Evet", "No": "Hayır", "True": "Doğru", "False": "Yanlış",
    "Working": "Çalışıyor", "Loading": "Yükleniyor", "Back": "Geri", "Run": "Çalıştır", "Export": "Dışa aktar", "Print": "Yazdır", "Other": "Diğer",
    "Light / Dark": "Açık / Koyu", "Name": "Ad", "Title": "Başlık", "Type": "Tip", "Caption": "Başlık", "Value": "Değer", "Values": "Değerler", "Default": "Varsayılan",
    "Empty": "Boş", "Format": "Biçim", "Report": "Rapor", "Parameters": "Parametreler", "Parameter": "Parametre", "Page": "Sayfa", "none": "yok", "on": "açık", "off": "kapalı",
    "Custom": "Özel", "Standard": "Standart", "Automatic": "Otomatik", "Kind": "Tür", "Item": "Öğe", "Language": "Dil", "Time": "Saat", "When": "Ne zaman",
    "Exporting ": "Dışa aktarılıyor: ", "Plain text": "Düz metin",

    // ---- veri tipleri
    "String": "Metin", "Number": "Sayı", "Integer": "Tam sayı", "Date": "Tarih", "Boolean": "Evet / Hayır",

    // ---- araç kutusu ve öğeler
    "Toolbox": "Araç kutusu", "Text": "Metin", "Rich text": "Zengin metin", "Line": "Çizgi", "Rectangle": "Dikdörtgen", "Table": "Tablo", "Matrix": "Matris",
    "Chart": "Grafik", "Sparkline": "Mini grafik", "Gauge": "Gösterge", "Barcode": "Barkod", "Image": "Resim", "Check box": "Onay kutusu", "Page info": "Sayfa bilgisi",
    "Subreport": "Alt rapor", "Panel": "Panel", "Page break": "Sayfa sonu", "Ellipse": "Elips", "Arrow": "Ok",
    "Click to add to the selected band, or drag onto a band": "Seçili banda eklemek için tıkla ya da bir bandın üstüne sürükle",
    "Drag onto a band, or click to add to the selected band": "Bir bandın üstüne sürükle ya da seçili banda eklemek için tıkla",

    // ---- bantlar
    "Bands": "Bantlar", "Top Margin": "Üst Kenar Boşluğu", "Report Header": "Rapor Üst Bilgisi", "Page Header": "Sayfa Üst Bilgisi", "Detail": "Ayrıntı",
    "Report Footer": "Rapor Alt Bilgisi", "Page Footer": "Sayfa Alt Bilgisi", "Bottom Margin": "Alt Kenar Boşluğu", "No Data": "Veri Yok",
    "Vertical Header": "Dikey Üst Bilgi", "Vertical Detail": "Dikey Ayrıntı", "Vertical Total": "Dikey Toplam",
    "Group Header: ": "Grup Üst Bilgisi: ", "Group Footer: ": "Grup Alt Bilgisi: ", "Detail Report ": "Ayrıntı Raporu ", "Header": "Üst Bilgi", "Footer": "Alt Bilgi",
    "{0}: Sub-Band {1}": "{0}: Alt Bant {1}", "{0}: Header": "{0}: Üst Bilgi", "{0}: Footer": "{0}: Alt Bilgi", "{0}: Detail": "{0}: Ayrıntı", "{0}: No Data": "{0}: Veri Yok",
    "{0}: Group Header: {1}": "{0}: Grup Üst Bilgisi: {1}", "{0}: Group Footer: {1}": "{0}: Grup Alt Bilgisi: {1}",
    "Group Header: {0}": "Grup Üst Bilgisi: {0}", "Group Footer: {0}": "Grup Alt Bilgisi: {0}",
    "Sub-band of ": "Alt bant: ", "Add ": "Ekle: ", "Band to add": "Eklenecek bant", "Remove this band": "Bu bandı kaldır", "Drag to change the band height": "Bant yüksekliğini değiştirmek için sürükle",
    "Group": "Grup", "Group (suggested)": "Grup (önerilen)", "Group by": "Grupla", "Field to group by": "Gruplanacak alan", "Group the rows by this field": "Satırları bu alana göre grupla",
    "Where to add the group": "Grup nereye eklensin", "Innermost": "En içe", "Outermost": "En dışa", "Inside selected": "Seçilinin içine", "Outside selected": "Seçilinin dışına",
    "New group (innermost)…": "Yeni grup (en içe)…", "New group (outermost)…": "Yeni grup (en dışa)…",
    "New group inside this one…": "Bunun içine yeni grup…", "New group outside this one…": "Bunun dışına yeni grup…",
    "Remove group": "Grubu kaldır", "Move in": "İçe al", "Move out": "Dışa al", "Move group inward": "Grubu içe al", "Move group outward": "Grubu dışa al",
    "Move the selected group one level inward": "Seçili grubu bir düzey içe al", "Move the selected group one level outward": "Seçili grubu bir düzey dışa al",

    // ---- araç çubuğu
    "Home": "Giriş", "Design": "Tasarım", "Preview": "Önizleme", "Undo": "Geri al", "Redo": "Yinele", "Cut": "Kes", "Copy": "Kopyala", "Paste": "Yapıştır",
    "Paste into the selected band": "Seçili banda yapıştır", "Open a .cfxreport file": "Bir .cfxreport dosyası aç", "Download the report file": "Rapor dosyasını indir",
    "Validate": "Denetle", "Wizard": "Sihirbaz", "Report wizard": "Rapor sihirbazı", "Report Wizard": "Rapor Sihirbazı",
    "Report wizard: build the layout from the fields or from a template": "Rapor sihirbazı: düzeni alanlardan ya da bir şablondan kur",
    "Styles": "Stiller", "Styles…": "Stiller…", "Styles: named looks for items, bands and formatting rules": "Stiller: öğeler, bantlar ve biçimlendirme kuralları için adlandırılmış görünümler",
    "Zoom": "Yakınlaştırma", "Zoom in": "Yakınlaştır", "Zoom out": "Uzaklaştır", "Zoom in (Cmd/Ctrl + wheel also zooms)": "Yakınlaştır (Cmd/Ctrl + tekerlek de yakınlaştırır)",
    "Snap to grid": "Izgaraya yapış", "Snap to grid (hold Alt to move freely)": "Izgaraya yapış (serbest taşımak için Alt'ı basılı tut)",
    "Arrange": "Düzenle", "Align": "Hizala", "Layout": "Yerleşim", "Automatic layout": "Otomatik yerleşim",
    "Align left edges": "Sol kenarları hizala", "Align right edges": "Sağ kenarları hizala", "Align top edges": "Üst kenarları hizala", "Align bottom edges": "Alt kenarları hizala",
    "Center horizontally": "Yatayda ortala", "Center vertically": "Dikeyde ortala", "Distribute horizontally": "Yatayda eşit dağıt", "Distribute vertically": "Dikeyde eşit dağıt",
    "Make same width": "Aynı genişlik yap", "Make same height": "Aynı yükseklik yap", "Bring to front": "Öne getir", "Send to back": "Arkaya gönder",
    "Bold": "Kalın", "Italic": "İtalik", "Underline": "Altı çizili", "Align left": "Sola hizala", "Align center": "Ortala", "Align right": "Sağa hizala",
    "Align text left": "Metni sola hizala", "Align text center": "Metni ortala", "Align text right": "Metni sağa hizala", "Justify": "İki yana yasla",
    "Font": "Yazı tipi", "Font size": "Yazı boyutu", "Font size (pt)": "Yazı boyutu (pt)", "Text color": "Metin rengi", "Background": "Arka plan", "Color": "Renk",
    "{0} picker": "{0} seçici", "Hide the {0}": "{0} panelini gizle", "Show the {0}": "{0} panelini göster", "properties panel": "Özellikler", "toolbox": "Araç kutusu",
    "Data source: ": "Veri kaynağı: ", "No data source": "Veri kaynağı yok", "Could not read the file: ": "Dosya okunamadı: ",

    // ---- gezgin, özellikler, durum çubuğu
    "Explorer": "Gezgin", "Properties": "Özellikler", "Fields": "Alanlar", "Functions": "Fonksiyonlar", "All properties": "Tüm özellikler", "Common properties": "Sık kullanılan özellikler",
    "Nothing selected": "Seçili öğe yok", "Report: ": "Rapor: ", "Groups: ": "Gruplar: ", "{0} items selected ({1})": "{0} öğe seçili ({1})", "{0} · height {1} mm": "{0} · yükseklik {1} mm",
    "Grid {0} mm · snap {1}": "Izgara {0} mm · yapışma {1}",
    "Appearance": "Görünüm", "Behavior": "Davranış", "Content": "İçerik", "Position (mm)": "Konum (mm)", "Width": "Genişlik", "Height": "Yükseklik", "Width (mm)": "Genişlik (mm)", "Height (mm)": "Yükseklik (mm)",
    "Left": "Sol", "Right": "Sağ", "Top": "Üst", "Bottom": "Alt", "Center": "Orta", "Middle": "Orta", "Padding": "İç boşluk", "Border color": "Kenarlık rengi", "Border width": "Kenarlık kalınlığı",
    "Vertical align": "Dikey hizalama", "Word wrap": "Sözcük kaydır", "Can grow": "Büyüyebilir", "Can shrink": "Küçülebilir", "Keep together": "Birlikte tut",
    "Break before": "Öncesinde sayfa sonu", "Break after": "Sonrasında sayfa sonu", "Visible": "Görünür", "Visibility": "Görünürlük", "Style": "Stil", "(no style)": "(stil yok)", "(default)": "(varsayılan)",
    "Expression": "İfade", "Data source": "Veri kaynağı", "Culture": "Kültür", "(report language)": "(raporun dili)", "(report title)": "(rapor başlığı)",
    "Symbology": "Barkod türü", "Checked": "İşaretli", "Value format": "Değer biçimi", "Value field": "Değer alanı", "Category": "Kategori", "Series": "Seriler",
    "Show legend": "Göstergeyi göster", "Show values": "Değerleri göster", "Split series by": "Seriyi şuna göre böl", "Hide": "Gizle", "Show": "Göster",
    "Formatting rules": "Biçimlendirme kuralları", "Formatting rules: ": "Biçimlendirme kuralları: ", "Edit chart…": "Grafiği düzenle…", "Edit matrix…": "Matrisi düzenle…", "Edit table…": "Tabloyu düzenle…",
    "Current page": "Geçerli sayfa", "Page count": "Sayfa sayısı", "Row number": "Satır numarası", "Number of rows": "Satır sayısı",
    "Solid": "Düz", "Dash": "Kesikli", "Dot": "Noktalı", "DashDot": "Kesik-nokta", "Circular": "Dairesel", "Linear": "Doğrusal",

    // ---- grafik türleri ve özetler
    "Bar": "Çubuk", "Column": "Sütun", "Area": "Alan", "Pie": "Pasta", "Doughnut": "Halka", "Scatter": "Dağılım", "Bubble": "Balon", "Radar": "Radar", "Funnel": "Huni",
    "Pyramid": "Piramit", "Spline": "Eğri", "Point": "Nokta", "StackedBar": "Yığılmış çubuk", "StackedColumn": "Yığılmış sütun", "StackedArea": "Yığılmış alan",
    "FullStackedBar": "%100 yığılmış çubuk", "FullStackedColumn": "%100 yığılmış sütun", "StepLine": "Basamaklı çizgi",
    "Aggregate": "Özet", "Sum": "Toplam", "Avg": "Ortalama", "Average": "Ortalama", "Count": "Adet", "CountDistinct": "Farklı değer sayısı", "Min": "En küçük", "Max": "En büyük", "Median": "Medyan",
    "Year": "Yıl", "Quarter": "Çeyrek", "Month": "Ay", "Day": "Gün", "Date grouping": "Tarih gruplaması", "(no date grouping)": "(tarih gruplaması yok)",

    // ---- filtreler ve koşullar
    "Filter": "Filtre", "Filter expression": "Filtre ifadesi", "Field": "Alan", "Operator": "İşleç", "Condition": "Koşul", "Add condition": "Koşul ekle", "Remove condition ": "Koşulu kaldır: ",
    "Equal": "Eşittir", "NotEqual": "Eşit değildir", "GreaterThan": "Büyüktür", "GreaterThanOrEqual": "Büyük ya da eşittir", "LessThan": "Küçüktür", "LessThanOrEqual": "Küçük ya da eşittir",
    "Between": "Arasında", "In": "Listede", "NotIn": "Listede değil", "Contains": "İçerir", "StartsWith": "İle başlar", "IsNull": "Boş", "IsNotNull": "Boş değil",
    "in list": "listede", "not in list": "listede değil", "is empty": "boş", "is not empty": "boş değil", "starts with": "ile başlar",
    "(any)": "(herhangi)", "(none)": "(yok)", "(rows)": "(satırlar)", "(unchanged)": "(değişmeden)",
    "(fixed value)": "(sabit değer)", "(from the parameter)": "(parametreden)", "(field)": "(alan)", "Values (separate several with commas)": "Değerler (birden fazlaysa virgülle ayır)",
    "Values separated by commas": "Virgülle ayrılmış değerler", "value, value": "değer, değer",
    "Only rows that match every condition are printed. A condition can take its value from a parameter.": "Yalnızca bütün koşullara uyan satırlar basılır. Koşul değerini bir parametreden alabilir.",

    // ---- parametreler
    "Add parameter": "Parametre ekle", "Remove parameter ": "Parametreyi kaldır: ", "Default value": "Varsayılan değer", "Multi": "Çoklu", "Allow several values": "Birden fazla değere izin ver",
    "Allow empty": "Boş bırakılabilir",
    "Values the viewer asks for before running the report. Use one in an expression as ?name, for example [date] >= ?from.": "Görüntüleyicinin raporu çalıştırmadan önce sorduğu değerler. İfadede ?ad biçiminde kullanılır, örneğin [date] >= ?from.",

    // ---- stiller ve kurallar
    "Add style": "Stil ekle", "Delete style": "Stili sil", "Style name": "Stil adı", "Add rule": "Kural ekle", "Remove rule ": "Kuralı kaldır: ", "Back to rules": "Kurallara dön",
    "No styles yet. A style is a named look (font, colors, border) that items, bands and formatting rules can use.": "Henüz stil yok. Stil; öğelerin, bantların ve biçimlendirme kurallarının kullanabildiği adlandırılmış bir görünümdür (yazı tipi, renkler, kenarlık).",
    "When a condition is true, its style is applied on top of the item’s own look (later rules win), or the item is hidden.": "Koşul doğruysa stili öğenin kendi görünümünün üstüne uygulanır (sonraki kural kazanır) ya da öğe gizlenir.",

    // ---- tablo, matris, grafik düzenleyicileri
    "Columns": "Sütunlar", "Rows": "Satırlar", "Add column": "Sütun ekle", "Add header row": "Başlık satırı ekle", "Add data row": "Veri satırı ekle", "Header row": "Başlık satırı", "Data row": "Veri satırı",
    "Row kind": "Satır türü", "Column width (mm)": "Sütun genişliği (mm)", "Width of column ": "Sütun genişliği: ", "Remove column ": "Sütunu kaldır: ", "Remove row ": "Satırı kaldır: ",
    "Row {0}, column {1}": "Satır {0}, sütun {1}", "Column 1": "Sütun 1", "Column 2": "Sütun 2",
    "Header rows print once at the top; data rows repeat for every record. Cells take text with expressions in braces.": "Başlık satırları en üstte bir kez basılır; veri satırları her kayıt için yinelenir. Hücrelere metin yazılır, ifadeler süslü ayraç içinde verilir.",
    "Add series": "Seri ekle", "Remove series ": "Seriyi kaldır: ", "Add value": "Değer ekle", "Remove value ": "Değeri kaldır: ", "Value (an aggregate per category)": "Değer (her kategori için bir özet)",
    "Add a series: each one is drawn from an aggregate, for example Sum([amount]) or Count().": "Seri ekle: her seri bir özetten çizilir, örneğin Sum([amount]) ya da Count().",
    "Fields listed down the left side.": "Sol tarafta alt alta sıralanan alanlar.", "Fields spread across the top.": "Üstte yan yana dizilen alanlar.",
    "What is calculated in each cell, for example the sum of an amount.": "Her hücrede hesaplanan değer, örneğin bir tutarın toplamı.",
    "Subtotals": "Ara toplamlar", "Row grand total": "Satır genel toplamı", "Column grand total": "Sütun genel toplamı",
    "{0} field": "{0} alanı", "Remove {0} field {1}": "{0} alanını kaldır: {1}", "Add to {0}": "Şuraya ekle: {0}",

    // ---- sayfa düzeni
    "Page setup": "Sayfa düzeni", "Paper": "Kağıt", "Paper size": "Kağıt boyutu", "Orientation": "Yön", "Portrait": "Dikey", "Landscape": "Yatay", "Custom size…": "Özel boyut…",
    "Margin top": "Üst kenar boşluğu", "Margin bottom": "Alt kenar boşluğu", "Margin left": "Sol kenar boşluğu", "Margin right": "Sağ kenar boşluğu",
    "Margin top (mm)": "Üst kenar boşluğu (mm)", "Margin bottom (mm)": "Alt kenar boşluğu (mm)", "Margin left (mm)": "Sol kenar boşluğu (mm)", "Margin right (mm)": "Sağ kenar boşluğu (mm)",
    "Height (mm, design only)": "Yükseklik (mm, yalnızca tasarımda)", "Maximum length (mm)": "En fazla uzunluk (mm)", "Roll paper": "Rulo kağıt",
    "Roll paper (receipt and thermal printers)": "Rulo kağıt (fiş ve termal yazıcılar)", "roll": "rulo",
    "Page setup: paper, size, orientation, margins ({0} × {1} mm)": "Sayfa düzeni: kağıt, boyut, yön, kenar boşlukları ({0} × {1} mm)",
    "Roll paper: the page grows with the content and prints as one long page, so only the width matters. Use small margins (2 to 4 mm) for receipt printers.": "Rulo kağıt: sayfa içerikle birlikte uzar ve tek uzun sayfa olarak basılır; bu yüzden yalnızca genişlik önemlidir. Fiş yazıcılarında küçük kenar boşluğu kullan (2-4 mm).",
    "Items were scaled to fit the new page width. Undo restores them.": "Öğeler yeni sayfa genişliğine sığacak şekilde küçültüldü. Geri al eski haline döndürür.",
    "Printable width: {0} mm.": "Basılabilir genişlik: {0} mm.", "Custom sizes are saved with the report.": "Özel boyutlar raporla birlikte kaydedilir.",
    "The margins leave almost no room for content.": "Kenar boşlukları içeriğe neredeyse yer bırakmıyor.",
    "ISO A": "ISO A", "ISO B": "ISO B", "North America": "Kuzey Amerika", "Envelopes": "Zarflar", "Receipt rolls": "Fiş ruloları", "Labels and cards": "Etiketler ve kartlar",
    "Envelope #10": "Zarf #10", "Envelope C4": "Zarf C4", "Envelope C5": "Zarf C5", "Envelope C6": "Zarf C6", "Envelope DL": "Zarf DL",
    "Receipt 57 mm": "Fiş 57 mm", "Receipt 58 mm": "Fiş 58 mm", "Receipt 76 mm": "Fiş 76 mm", "Receipt 80 mm": "Fiş 80 mm", "Receipt 110 mm": "Fiş 110 mm",
    "Label 50 × 30": "Etiket 50 × 30", "Label 62 × 100": "Etiket 62 × 100", "Label 100 × 100": "Etiket 100 × 100", "Label 100 × 150": "Etiket 100 × 150",
    "Card 85.6 × 54": "Kart 85.6 × 54", "Photo 10 × 15": "Fotoğraf 10 × 15",

    // ---- ifade düzenleyici
    "Expression editor": "İfade düzenleyici", "Expression Editor": "İfade Düzenleyici", "Edit {0} in the expression editor": "İfade düzenleyicide düzenle: {0}", "value": "değer",
    "Search fields and functions": "Alan ve fonksiyon ara", "Press Tab to insert the first suggestion": "İlk öneriyi eklemek için Tab'a bas",
    "No field matches.": "Eşleşen alan yok.", "No function matches.": "Eşleşen fonksiyon yok.", "The report has no data source with known fields.": "Raporun alanları bilinen bir veri kaynağı yok.",
    "No problems found": "Sorun bulunmadı", "Plain text. Put expressions in braces: {[field]}": "Düz metin. İfadeleri süslü ayraç içine yaz: {[field]}",
    "Missing }": "Eksik }", "Unexpected }": "Beklenmeyen }", "Missing closing quote (')": "Kapanış tırnağı eksik (')", "Unbalanced ": "Dengesiz: ",
    "Unknown field: ": "Bilinmeyen alan: ", "Unknown function: ": "Bilinmeyen fonksiyon: ", "Insert [": "Ekle: [", "Insert ?": "Ekle: ?",
    "A single expression, for example: [amount] > 1000. Click a field or a function to insert it.": "Tek bir ifade, örneğin: [amount] > 1000. Eklemek için bir alana ya da fonksiyona tıkla.",
    "Text with expressions in braces, for example: Total: {Sum([amount]):N2}. Click a field or a function to insert it.": "Süslü ayraç içinde ifadeler barındıran metin, örneğin: Toplam: {Sum([amount]):N2}. Eklemek için bir alana ya da fonksiyona tıkla.",
    "Total of the rows in the band scope": "Bant kapsamındaki satırların toplamı", "Number of rows": "Satır sayısı", "Smallest value": "En küçük değer", "Largest value": "En büyük değer",
    "Running total up to this row (restarts in each group unless 'Report')": "Bu satıra kadarki yürüyen toplam ('Report' verilmezse her grupta yeniden başlar)",
    "Running row count": "Yürüyen satır sayısı", "Share of the group (or report) total": "Grup (ya da rapor) toplamındaki pay",
    "Chooses a value by a condition": "Koşula göre değer seçer", "True when empty; with a fallback, the first non-empty value": "Boşsa doğru; yedek değer verilirse ilk dolu değer",
    "First non-empty value": "İlk dolu değer", "Formats with the report culture": "Raporun kültürüyle biçimlendirir", "Absolute value": "Mutlak değer", "Rounds": "Yuvarlar",
    "Joins values": "Değerleri birleştirir", "Upper case": "Büyük harf", "Lower case": "Küçük harf", "Removes leading and trailing spaces": "Baştaki ve sondaki boşlukları siler",
    "Length": "Uzunluk", "Part of a text (start from 0)": "Metnin bir parçası (0'dan başlar)", "True when the text contains the search": "Metin aranan değeri içeriyorsa doğru",
    "Today's date": "Bugünün tarihi", "Current date and time": "Şu anki tarih ve saat", "Month (1-12)": "Ay (1-12)", "Day of the month": "Ayın günü", "Adds days": "Gün ekler", "Adds months": "Ay ekler",
    "Days between two dates": "İki tarih arasındaki gün sayısı", "Page count": "Sayfa sayısı",

    // ---- sihirbaz ve şablonlar
    "Create report": "Raporu oluştur", "From a template": "Şablondan", "Loading the templates…": "Şablonlar yükleniyor…", "No templates are available.": "Kullanılabilir şablon yok.",
    "This template has no layout.": "Bu şablonun yerleşimi yok.", "Reading the fields…": "Alanlar okunuyor…", "Fields of this source:": "Bu kaynağın alanları:",
    "This source is not known here; its fields cannot be listed.": "Bu kaynak burada bilinmiyor; alanları listelenemiyor.",
    "Choose where the rows of the report come from.": "Raporun satırlarının nereden geleceğini seç.",
    "No data sources are known. The host application provides them.": "Bilinen veri kaynağı yok. Kaynakları uygulama sağlar.",
    "No data sources yet. The host application provides them (in Rider: the [ReportSource] types of the solution).": "Henüz veri kaynağı yok. Kaynakları uygulama sağlar (Rider'da: çözümdeki [ReportSource] tipleri).",
    "Checked fields become columns, top to bottom = left to right. This replaces the current layout; you can undo it.": "İşaretli alanlar sütun olur; yukarıdan aşağı sıra soldan sağa sıradır. Geçerli yerleşimin yerini alır; geri alabilirsin.",
    "Each slot of the template is filled with a field of the data source. This replaces the current layout; you can undo it.": "Şablonun her yuvası veri kaynağının bir alanıyla doldurulur. Geçerli yerleşimin yerini alır; geri alabilirsin.",
    "Choose at least one column.": "En az bir sütun seç.", "Give the report a name first.": "Önce rapora bir ad ver.", "Totals for numeric columns": "Sayısal sütunlar için toplamlar",
    "(choose a field)": "(alan seç)", "(no {0} field)": "({0} tipinde alan yok)", "Choose a field for: ": "Şunlar için alan seç: ", "No field is chosen for: ": "Alan seçilmedi: ",
    "{0} needs a {1} field; {2} is {3}.": "{0} için {1} tipinde alan gerekir; {2} alanının tipi {3}.", "The template uses an undefined slot: ": "Şablon tanımsız bir yuva kullanıyor: ",
    "Created from the template: ": "Şablondan oluşturuldu: ", "Did not fit on the page: ": "Sayfaya sığmadı: ", "The generated report could not be read: ": "Oluşturulan rapor okunamadı: ",
    "The report could not be generated.": "Rapor oluşturulamadı.", "{0} (Is canfxgen up to date?)": "{0} (canfxgen güncel mi?)", "Move up": "Yukarı taşı", "Move down": "Aşağı taşı",
    "Move {0} up": "Yukarı taşı: {0}", "Move {0} down": "Aşağı taşı: {0}", "{0} (report source)": "{0} (raporun kaynağı)",

    // ---- önizleme ve görüntüleyici
    "Report preview": "Rapor önizlemesi", "Preparing the preview…": "Önizleme hazırlanıyor…", "The preview could not be prepared.": "Önizleme hazırlanamadı.",
    "The server returned an archive; use Export to see this report.": "Sunucu bir arşiv döndürdü; bu raporu görmek için Dışa aktar'ı kullan.",
    "Run report": "Raporu çalıştır", "Run the report again": "Raporu yeniden çalıştır", "Back to the previous report": "Önceki rapora dön", "Contents": "İçindekiler",
    "First page": "İlk sayfa", "Previous page": "Önceki sayfa", "Next page": "Sonraki sayfa", "Last page": "Son sayfa", "Fit width": "Genişliğe sığdır", "Fit to width": "Genişliğe sığdır",
    "Find in document": "Belgede bul", "Previous match": "Önceki eşleşme", "Next match": "Sonraki eşleşme", "Print (opens the PDF)": "Yazdır (PDF'i açar)",
    "{0} match": "{0} eşleşme", "{0} matches": "{0} eşleşme", "{0} row": "{0} satır", "{0} rows": "{0} satır", "{0} page": "{0} sayfa", "{0} pages": "{0} sayfa",
    "Choose a report to view it.": "Görüntülemek için bir rapor seç.", "Choose a report.": "Bir rapor seç.", "(choose a report)": "(rapor seç)", "No report": "Rapor yok",
    "No reporting client was given.": "Raporlama istemcisi verilmedi.", "This report has no parameters.": "Bu raporun parametresi yok.", "The report has no pages.": "Raporun sayfası yok.",
    "Preparing the report…": "Rapor hazırlanıyor…", "Fill in the parameters marked with *, then press Run report.": "* ile işaretli parametreleri doldur, sonra Raporu çalıştır'a bas.",
    "Fill in: ": "Doldur: ", "Fill in the report parameters first: ": "Önce rapor parametrelerini doldur: ", "(all)": "(hepsi)", "(choose)": "(seç)",
    "{0} from": "{0} başlangıç", "{0} to": "{0} bitiş", "Page ": "Sayfa ", "PDF page ": "PDF sayfası ",
    "Excel (XLSX)": "Excel (XLSX)", "Excel 97-2003 (XLS)": "Excel 97-2003 (XLS)", "Word (DOCX)": "Word (DOCX)", "Rich Text (RTF)": "Zengin metin (RTF)",

    // ---- zamanlama
    "Schedule": "Zamanla", "Schedule…": "Zamanla…", "Schedule: ": "Zamanlama: ", "Scheduled.": "Zamanlandı.", "Schedules of this report": "Bu raporun zamanlamaları", "Add schedule": "Zamanlama ekle",
    "Send this report by e-mail on a schedule": "Bu raporu belirli aralıklarla e-postayla gönder", "Recipients": "Alıcılar", "Subject": "Konu", "Frequency": "Sıklık",
    "Every day": "Her gün", "Every week": "Her hafta", "Every month": "Her ay", "Weekdays": "Hafta içi", "Weekdays (Mon-Fri)": "Hafta içi (Pzt-Cum)", "Day of the week": "Haftanın günü",
    "Monday": "Pazartesi", "Tuesday": "Salı", "Wednesday": "Çarşamba", "Thursday": "Perşembe", "Friday": "Cuma", "Saturday": "Cumartesi", "Sunday": "Pazar",
    "Day ": "Gün ", "Every day at {0}": "Her gün {0}", "Weekdays at {0}": "Hafta içi her gün {0}", "Every {0} at {1}": "Her {0} {1}", "Day {0} of every month at {1}": "Her ayın {0}. günü {1}",
    "Pause": "Duraklat", "Resume": "Sürdür", "{0} (paused)": "{0} (duraklatıldı)", "None yet.": "Henüz yok.", "Last run failed: ": "Son çalıştırma başarısız: ", "Next: ": "Sıradaki: ",
    "Delete the schedule ": "Zamanlamayı sil: ",
    "Enter the recipients’ e-mail addresses, separated by commas.": "Alıcıların e-posta adreslerini virgülle ayırarak yaz.",
    "The report is produced with the parameter values chosen on the left and sent as an e-mail attachment.": "Rapor soldaki parametre değerleriyle üretilir ve e-posta eki olarak gönderilir.",
  });

  window.CanFxI18n = { translator: translator, add: add, languages: LANGUAGES };
})();
