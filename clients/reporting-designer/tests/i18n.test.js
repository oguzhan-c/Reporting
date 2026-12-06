// i18n.test.js: belge tasarımcısı ve görüntüleyicinin Türkçe arayüzü (node tests/i18n.test.js).
// Arayüz metni çevrilir; raporun içeriği (öğe metni, alan adları) ve kaydedilen değerler çevrilmez.
const fs = require('fs');
const path = require('path');
const { Node } = require('./fake-dom.js');
require('../icons.js'); require('../i18n.js'); require('../designer.js');

const assert = (ok, message) => { if (!ok) { console.error('FAIL: ' + message); process.exitCode = 1; } else console.log('ok  ' + message); };
const T = window.CanFxI18n.translator('tr');

// ---- çevirici
assert(T('Save') === 'Kaydet' && T('Nope') === 'Nope', 'tam eşleşme; bilinmeyen metin olduğu gibi kalır');
assert(T('Working…') === 'Çalışıyor…' && T('Exporting PDF…') === 'Dışa aktarılıyor: PDF…', 'süs (…) korunur, önek çevrilir');
assert(T('Remove column 3') === 'Sütunu kaldır: 3' && T('Add Page Header') === 'Ekle: Sayfa Üst Bilgisi', 'önek + kalan');
assert(window.CanFxI18n.translator('en')('Save') === 'Save' && window.CanFxI18n.translator({ Save: 'Speichern' })('Save') === 'Speichern', 'İngilizce ve özel sözlük');

// ---- kapsama: kaynak koddaki büyük harfle başlayan arayüz metinlerinin çevirisi var mı
const SKIP = /^(\(prefers-color-scheme|[A-Z][A-Za-z]*\(|Abs$|AddDays$|AddMonths$|Coalesce$|Concat$|DateDiffDay$|Iif$|Len$|Lower$|Upper$|Trim$|Round$|Now$|Today$|Substring$|NumberOfTotal$|PageNumber$|PercentOfTotal$|RowNumber$|RunningCount$|RunningSum$|TotalPages$|CSV$|Csv$|PDF$|Pdf$|HTML$|Html$|Docx$|Xlsx$|Rtf$|Png$|Jpeg$|Code128$|INPUT$|SELECT$|TEXTAREA$|End$|Enter$|Escape$|Tab$|Letter$|Legal$|Executive$|Folio$|Statement$|Tabloid$)/;
const missing = new Set();
['designer.js', 'viewer.js'].forEach(function (file) {
  const code = fs.readFileSync(path.join(__dirname, '..', file), 'utf8').replace(/\/\*[\s\S]*?\*\//g, '').split('\n').filter(l => !l.trim().startsWith('//')).join('\n');
  const literal = /'((?:[^'\\\n]|\\.)*)'/g;
  let m;
  while ((m = literal.exec(code))) {
    let text;
    try { text = eval("'" + m[1] + "'"); } catch (error) { continue; }
    if (!/[A-Za-z]{2}/.test(text) || !/^[A-Z(]/.test(text.trim()) || /^(cfx|cfv)/.test(text) || SKIP.test(text.trim())) continue;
    if (T(text) === text && !(text in window.CanFxI18n.languages.tr)) missing.add(text);
  }
});
assert(missing.size === 0, 'her arayüz metninin Türkçesi var' + (missing.size ? ': eksik → ' + Array.from(missing).join(' | ') : ''));

// ---- tasarımcı Türkçe açılır
const host = new Node('div');
const report = { name: 'Test', dataSource: 'sales', page: { size: 'A4' }, detail: { height: 10, items: [{ type: 'text', x: 0, y: 0, width: 40, height: 6, text: 'Text' }] } };
const api = window.CanFxDesigner.mount(host, { locale: 'tr', report: report, sources: [{ name: 'sales', caption: 'Satışlar', fields: [{ name: 'Name', type: 'String' }, { name: 'Date', type: 'Date' }] }] });
const root = host.children[0];
const find = selector => root.querySelectorAll(selector);
const texts = selector => find(selector).map(n => n.textContent);

assert(find('button').some(b => b.textContent === 'Önizleme') && find('button').some(b => b.title === 'Geri al' || b.textContent === 'Geri al'), 'araç çubuğu Türkçe');
assert(!find('button').some(b => b.textContent === 'Preview'), 'İngilizce düğme kalmadı (Preview)');
assert(texts('.cfx-it').some(t => t === 'Text'), 'öğenin kendi metni çevrilmez: ' + JSON.stringify(texts('.cfx-it')));
find('.cfx-ruler-corner')[0].fire('click');
const dialog = find('.cfx-dialog')[0];
assert(dialog.children[0].textContent === 'Sayfa düzeni', 'sayfa düzeni penceresi: ' + dialog.children[0].textContent);
const paper = dialog.querySelectorAll('select')[0];
assert(paper.querySelectorAll('option').some(o => o.textContent.startsWith('Fiş 80 mm')), 'kağıt adları Türkçe');
paper.value = 'Receipt 80 mm'; paper.fire('change');
const page = JSON.parse(api.getJson()).page;
assert(page.size === 'Custom' && page.width === 80 && page.rollPaper === true, 'kaydedilen değerler çevrilmez (Receipt 80 mm → 80 mm rulo)');
assert(find('.cfx-ruler-corner')[0].textContent.startsWith('Fiş 80 mm · rulo'), 'köşe: ' + find('.cfx-ruler-corner')[0].textContent);
assert(JSON.parse(api.getJson()).detail.items[0].text === 'Text', 'rapor içeriği değişmedi');

// ---- dil verilmezse İngilizce
const host2 = new Node('div');
window.CanFxDesigner.mount(host2, { report: report });
assert(host2.children[0].querySelectorAll('button').some(b => b.textContent === 'Preview'), 'dil verilmezse arayüz İngilizce');
console.log(process.exitCode ? 'BAŞARISIZ' : 'TAMAM');
