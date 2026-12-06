// designer.test.js: belge tasarımcısının duman testi (node tests/designer.test.js): açılış, sayfa yapısı penceresi, kağıt seçimi.
const { Node } = require('./fake-dom.js');
require('../icons.js'); require('../designer.js');

const assert = (ok, message) => { if (!ok) { console.error('FAIL: ' + message); process.exitCode = 1; } else console.log('ok  ' + message); };
const host = new Node('div');
const api = window.CanFxDesigner.mount(host, { report: { name: 'Test', page: { size: 'A4' }, detail: { height: 10, items: [{ type: 'text', x: 0, y: 0, width: 40, height: 6, text: 'Merhaba' }] } }, sources: [], onChange() {} });
const root = host.children[0];
const find = selector => root.querySelectorAll(selector);
const page = () => JSON.parse(api.getJson()).page;
const dialogSelect = () => find('.cfx-dialog')[0].querySelectorAll('select')[0];
const dialogInputs = () => find('.cfx-dialog')[0].querySelectorAll('input');
const choose = name => { const select = dialogSelect(); select.value = name; select.fire('change'); };

assert(find('.cfx-ruler-corner')[0].tagName === 'BUTTON' && find('.cfx-ruler-corner')[0].textContent.startsWith('A4'), 'cetvel köşesi kağıdı gösteren bir düğme');
find('.cfx-ruler-corner')[0].fire('click');
assert(find('.cfx-dialog').length === 1 && find('.cfx-dialog')[0].children[0].textContent === 'Page setup', 'köşeye tıklayınca sayfa yapısı açılır');
assert(dialogSelect().querySelectorAll('option').length > 30, 'kağıt listesi: ' + dialogSelect().querySelectorAll('option').length + ' seçenek');

choose('Receipt 80 mm');
assert(page().size === 'Custom' && page().width === 80 && page().rollPaper === true && page().orientation === 'Portrait', 'fiş rulosu: 80 mm, rulo, dikey');
assert(page().marginLeft === 3 && page().marginRight === 3, 'küçük kağıtta kenar boşlukları 3 mm olur');
assert(find('.cfx-ruler-corner')[0].textContent.startsWith('Receipt 80 mm · roll'), 'köşe: ' + find('.cfx-ruler-corner')[0].textContent);

let inputs = dialogInputs(); inputs[0].value = '72'; inputs[0].fire('change');
assert(page().width === 72 && page().rollPaper === true, 'genişlik elle 72 mm');

choose('A5');
assert(page().size === 'A5' && page().width === undefined && page().rollPaper === undefined, 'yerleşik kağıda dönünce özel ölçü ve rulo silinir');

inputs = dialogInputs(); inputs[0].value = '300'; inputs[0].fire('change');
assert(page().size === 'Custom' && page().width === 300 && page().height === 210 && page().orientation === 'Landscape', 'genişlik yükseklikten büyükse yatay');

choose('Label 100 \u00d7 150');
assert(page().width === 100 && page().height === 150 && !page().rollPaper, 'etiket 100 × 150');

api.undo();
assert(page().width === 300, 'geri al önceki kağıda döner');
console.log(process.exitCode ? 'BAŞARISIZ' : 'TAMAM');
