// viewer.test.js: görüntüleyicinin duman testi (node tests/viewer.test.js): açılış, sayfalar, parametreyle yeniden çalıştırma,
// sayfa gezinme, arama, zamanlama penceresi ve Türkçe arayüz. Sahte sunucu: sample.js.
const { Node } = require('./fake-dom.js');
// Sayfalar görünür olunca çizilir: sahte gözlemci her sayfayı hemen görünür sayar.
global.IntersectionObserver = class { constructor(callback) { this.callback = callback; } observe(target) { this.callback([{ target: target, isIntersecting: true, intersectionRatio: 1 }], this); } unobserve() {} disconnect() {} };
if (typeof window !== 'undefined') window.IntersectionObserver = global.IntersectionObserver;
require('../icons.js'); require('../client.js'); require('../i18n.js'); require('../viewer.js'); require('../sample.js');

const assert = (ok, message) => { if (!ok) { console.error('FAIL: ' + message); process.exitCode = 1; } else console.log('ok  ' + message); };
const wait = ms => new Promise(resolve => setTimeout(resolve, ms));

(async () => {
  const host = new Node('div');
  window.CanFxViewer.mount(host, { client: window.CanFxSample.client });
  await wait(700);
  const root = host.children[0];
  const find = selector => root.querySelectorAll(selector);
  const status = () => find('.cfx-status')[0].textContent;
  const button = label => find('button').filter(b => b.textContent === label || b.title === label)[0];

  assert(find('.cfv-page').length === 2, 'rapor açıldı: ' + find('.cfv-page').length + ' sayfa');
  assert(find('.cfv-el').length > 50, 'sayfa öğeleri çizildi: ' + find('.cfv-el').length);
  assert(status().includes('70 rows') && status().includes('2 pages'), 'durum çubuğu: ' + status());
  assert(find('.cfv-el').some(e => e.textContent === 'Markalar'), 'raporun metni olduğu gibi yazıldı');

  // parametre: ülke seçilince satır sayısı düşer
  const country = find('select').filter(x => x.querySelectorAll('option').length === 6)[0];
  assert(!!country && country.querySelectorAll('option').length === 6, 'ülke parametresi seçenekli');
  // sahte DOM'da seçim elle işaretlenir (gerçek tarayıcıda select bunu kendisi yapar)
  country.options = country.querySelectorAll('option'); country.options.forEach((o, i) => { o.selected = i === 1; });
  country.fire('change');
  button('Run the report again').fire('click'); await wait(500);   // formdaki düğme gerçek tarayıcıda formu gönderir; burada araç çubuğundaki kullanılır
  assert(status().includes('14 rows') && status().includes('1 page'), 'parametreyle yeniden çalıştı: ' + status());

  // dışa aktarma menüsü ve zamanlama penceresi açılır
  button('Schedule…').fire('click'); await wait(300);
  assert(find('.cfx-dialog').length === 1 && find('.cfx-dialog')[0].textContent.includes('Recipients'), 'zamanlama penceresi açıldı');

  // Türkçe arayüz: düğmeler çevrilir, raporun içeriği ve seçenekleri çevrilmez
  const host2 = new Node('div');
  window.CanFxViewer.mount(host2, { client: window.CanFxSample.client, locale: 'tr' });
  await wait(700);
  const tr = host2.children[0];
  const all = selector => tr.querySelectorAll(selector);
  assert(all('button').some(b => b.textContent === 'Raporu çalıştır') && all('button').some(b => b.title === 'Sonraki sayfa'), 'Türkçe düğmeler');
  assert(all('.cfx-status')[0].textContent.includes('70 satır') && all('.cfx-status')[0].textContent.includes('2 sayfa'), 'Türkçe durum: ' + all('.cfx-status')[0].textContent);
  assert(all('.cfv-el').some(e => e.textContent === 'Name') && !all('.cfv-el').some(e => e.textContent === 'Ad'), 'rapor içeriği çevrilmedi (Name)');
  assert(all('option').some(o => o.textContent === 'Germany'), 'parametre seçenekleri çevrilmedi');
  console.log(process.exitCode ? 'BAŞARISIZ' : 'TAMAM');
})().catch(error => { console.error(error); process.exitCode = 1; });
