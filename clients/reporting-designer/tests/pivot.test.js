// pivot.test.js: pivot arayüzünün duman testi (node tests/pivot.test.js). Küçük bir sahte DOM ile mount, pencereler, grafik ve gösterge paneli çalıştırılır.
class Node {
  constructor(tag) { this.tagName = String(tag).toUpperCase(); this.children = []; this.attrs = {}; this.style = {}; this.listeners = {}; this.parent = null;
    this._text = ''; this.className = ''; this.hidden = false; this.value = ''; this.checked = false; this.disabled = false; this.title = ''; this.type = ''; this.tabIndex = 0; this.placeholder=''; this.rowSpan=1; this.colSpan=1; this.scope=''; this.min='';this.max='';this.step='';this.rows=0;
    const self = this;
    this.classList = { add(c){ if(!self.has(c)) self.className = (self.className+' '+c).trim(); }, remove(c){ self.className = self.className.split(/\s+/).filter(x=>x!==c).join(' '); }, contains(c){ return self.has(c); }, toggle(c,on){ if(on===undefined) on=!self.has(c); on?this.add(c):this.remove(c); } };
  }
  has(c){ return this.className.split(/\s+/).indexOf(c)>=0; }
  appendChild(k){ if (k.parent) k.parent.children = k.parent.children.filter(x=>x!==k); k.parent=this; this.children.push(k); return k; }
  replaceChildren(...kids){ this.children.forEach(c=>c.parent=null); this.children=[]; this._text=''; kids.forEach(k=>this.appendChild(typeof k==='string'?new Text(k):k)); }
  setAttribute(k,v){ this.attrs[k]=String(v); } getAttribute(k){ return k in this.attrs ? this.attrs[k] : null; }
  addEventListener(t,f){ (this.listeners[t]=this.listeners[t]||[]).push(f); }
  fire(t,e){ e=Object.assign({ target:this, key:'', button:0, clientX:0, clientY:0, stopPropagation(){}, preventDefault(){} }, e||{}); let n=this; while(n){ (n.listeners[t]||[]).forEach(f=>f(e)); n=n.parent; } }
  get firstChild(){ return this.children[0]||null; }
  set textContent(v){ this.children=[]; this._text=String(v); }
  get textContent(){ return this._text + this.children.map(c=>c.textContent).join(''); }
  set innerHTML(v){ this._html=v; } get innerHTML(){ return this._html||''; }
  all(){ return this.children.reduce((a,c)=>a.concat([c], c.all? c.all():[]), []); }
  match(sel){ sel=sel.trim(); if(sel[0]==='.') return this.has(sel.slice(1)); return this.tagName===sel.toUpperCase(); }
  querySelectorAll(sel){ const parts=sel.split(','); return this.all().filter(n=>n.match && parts.some(p=>n.match(p))); }
  querySelector(sel){ return this.querySelectorAll(sel)[0]||null; }
  closest(sel){ let n=this; while(n){ if(n.match && n.match(sel)) return n; n=n.parent; } return null; }
  getBoundingClientRect(){ return { left:0, top:0, right:10, bottom:10, width:10, height:10 }; }
  focus(){}
}
class Text { constructor(t){ this.textContent=t; this.parent=null; } }
global.document = { createElement:t=>new Node(t), createElementNS:(n,t)=>new Node(t), createTextNode:t=>new Text(t), elementFromPoint:()=>null };
global.window = { addEventListener(){}, removeEventListener(){}, confirm:()=>true };
require('../icons.js'); require('../pivot.js'); require('../pivot-sample.js');
const P = window.CanFxPivot, S = window.CanFxPivotSample;
const wait = ms => new Promise(r=>setTimeout(r,ms));
const assert = (c,m)=>{ if(!c){ console.error('FAIL: '+m); process.exitCode=1; } else console.log('ok  '+m); };
(async () => {
  const host = new Node('div');
  const api = P.mount(host, { client: S.client, source: 'sales', definition: S.definition, locale: 'tr', culture: 'tr-TR' });
  await wait(400);
  const root = host.children[0];
  const find = sel => root.querySelectorAll(sel);
  assert(find('.cfp-field').length === 7, 'alan listesi 7 alan: ' + find('.cfp-field').length);
  assert(find('.cfp-chip').length === 4, 'dört çip (2 satır, 1 sütun, 1 değer): ' + find('.cfp-chip').length);
  assert(find('table').length === 1, 'tablo çizildi');
  const bodyRows = find('tbody')[0].children.length;
  assert(bodyRows > 5, 'tablo satırları: ' + bodyRows);
  const text = find('table')[0].textContent;
  assert(text.includes('İçecek') && text.includes('Toplam') && text.includes('2024'), 'tabloda kategori, toplam ve yıl var');
  // grup daralt
  const toggles = find('.cfp-toggle'); toggles[0].fire('click'); 
  assert(root.querySelectorAll('tbody')[0].children.length < bodyRows, 'grup daraltınca satır azaldı');
  // ölçü penceresi
  const labels = find('.cfp-chip-label'); labels[labels.length-1].fire('click');
  assert(find('.cfp-dialog').length === 1, 'ölçü penceresi açıldı');
  const selects = find('.cfp-dialog')[0].querySelectorAll('select'); selects[0].value = 'Average';
  find('.cfp-dialog')[0].querySelectorAll('button').filter(b=>b.textContent==='Uygula')[0].fire('click');
  await wait(300);
  assert(api.getDefinition().measures[0].aggregate === 'Average', 'özet Ortalama oldu');
  assert(api.getDefinition().measures[0].caption === 'Ortalama · Tutar', 'başlık: ' + api.getDefinition().measures[0].caption);
  // boyut penceresi
  find('.cfp-chip-label')[0].fire('click');
  assert(find('.cfp-dialog').length === 1, 'boyut penceresi açıldı');
  find('.cfp-dialog')[0].querySelectorAll('button').filter(b=>b.textContent==='Vazgeç')[0].fire('click');
  // alan çift tık → filtre ekle (model), filtre penceresi
  find('.cfp-field')[2].fire('dblclick'); await wait(200);
  assert(api.getDefinition().rows.length === 3, 'çift tık satıra ekledi');
  find('.cfp-x').filter(b=>b.textContent==='×')[0].fire('click'); await wait(200);
  // grafik
  find('button').filter(b=>b.textContent==='Grafik')[0].fire('click');
  assert(find('svg').length === 1, 'grafik çizildi (sütun)');
  ['line','pie'].forEach(t => { const sel = find('.cfx-row')[0].querySelectorAll('select')[1]; sel.value=t; sel.fire('change'); assert(find('svg').length===1, 'grafik: '+t); });
  // hesaplanmış alan
  find('.cfp-add-calculated')[0].fire('click');
  const d = find('.cfp-dialog')[0]; const inputs = d.querySelectorAll('input'); inputs[0].value='birim'; d.querySelectorAll('textarea')[0].value='[amount] / [quantity]';
  d.querySelectorAll('button').filter(b=>b.textContent==='Uygula')[0].fire('click'); await wait(300);
  assert(api.getDefinition().calculatedFields.length === 1 && find('.cfp-field').length === 8, 'hesaplanmış alan eklendi');
  // kaydet
  find('button').filter(b=>b.textContent==='Kaydet')[0].fire('click');
  const sd = find('.cfp-dialog')[0]; sd.querySelectorAll('input')[0].value='Deneme';
  sd.querySelectorAll('button').filter(b=>b.textContent==='Uygula')[0].fire('click'); await wait(400);
  assert(find('.cfx-title')[0].textContent === 'Deneme', 'rapor kaydedildi ve başlık güncellendi: ' + find('.cfx-title')[0].textContent);
  // filtre penceresi
  api.setDefinition({ rows:[{field:'country'}], measures:[{field:'amount',aggregate:'Sum',name:'m1'}], filters:[{field:'quantity',operator:'GreaterThanOrEqual',values:[10]}] }, 'sales'); await wait(400);
  const fl = find('.cfp-chip-label')[0]; assert(fl.textContent.includes('Adet') , 'filtre özeti: ' + fl.textContent); fl.fire('click');
  assert(find('.cfp-dialog').length===1, 'filtre penceresi açıldı');
  find('.cfp-dialog')[0].querySelectorAll('button').filter(b=>b.textContent==='Uygula')[0].fire('click'); await wait(300);
  assert(api.getDefinition().filters[0].values[0] === 10, 'filtre değeri korundu');
  // parametreler: tanımla, filtreye bağla, değer gir
  find('button').filter(b=>b.textContent.startsWith('Parametreler'))[0].fire('click');
  find('.cfp-dialog')[0].querySelectorAll('button').filter(b=>b.textContent==='+ Parametre')[0].fire('click');
  const pin = find('.cfp-dialog')[0].querySelectorAll('input')[0]; pin.value='ulke'; pin.fire('input');
  find('.cfp-dialog')[0].querySelectorAll('button').filter(b=>b.textContent==='Uygula')[0].fire('click'); await wait(300);
  assert(api.getDefinition().parameters.length===1 && api.getDefinition().parameters[0].name==='ulke', 'parametre tanımlandı');
  assert(find('.cfp-param').length===1, 'parametre formu göründü');
  api.setDefinition({ parameters: api.getDefinition().parameters, rows:[{field:'country'}], measures:[{field:null,aggregate:'Count',name:'m1'}], filters:[{field:'country',operator:'Equal',values:[],parameter:'ulke'}] }, 'sales'); await wait(400);
  assert(find('.cfp-chip-label')[0].textContent.includes('?ulke'), 'filtre özeti parametreyi gösterir: ' + find('.cfp-chip-label')[0].textContent);
  find('button').filter(b=>b.textContent==='Tablo')[0].fire('click');
  const before = find('tbody')[0].children.length;
  const pv = find('.cfp-param')[0].querySelectorAll('input')[0]; pv.value='TR'; pv.fire('change'); await wait(300);
  const after = find('tbody')[0].children.length;
  assert(before===5 && after===2, 'parametre değeri sonucu süzdü: ' + before + ' → ' + after + ' satır');
  find('.cfp-chip-label')[0].fire('click');
  assert(find('.cfp-dialog')[0].querySelectorAll('select').length===2, 'filtre penceresinde parametre seçimi var');
  find('.cfp-dialog')[0].querySelectorAll('button').filter(b=>b.textContent==='Vazgeç')[0].fire('click');
  // ayrıntıya inme: hücreye tıkla, satırlar gelsin, sırala, sayfala
  api.setDefinition({ rows:[{field:'category'}], columns:[{field:'country'}], measures:[{field:null,aggregate:'Count',name:'m1'}] }, 'sales'); await wait(300);
  find('button').filter(b=>b.textContent==='Tablo')[0].fire('click');
  const cellEl = find('tbody')[0].children[0].children[1];
  const cellCount = Number(cellEl.textContent.replace(/\D/g,''));
  cellEl.fire('click'); await wait(200);
  assert(find('.cfp-details').length===1, 'ayrıntı penceresi açıldı');
  const dt = () => find('.cfp-details')[0];
  assert(dt().querySelectorAll('thead')[0].children[0].children.length===7, 'yedi alan başlığı');
  assert(dt().querySelectorAll('tbody')[0].children.length===Math.min(50, cellCount), 'ilk sayfa: ' + dt().querySelectorAll('tbody')[0].children.length + ' / ' + cellCount);
  assert(find('.cfp-details-status')[0].textContent.includes(String(cellCount)), 'toplam satır sayısı hücreyle aynı: ' + find('.cfp-details-status')[0].textContent);
  const amountHead = dt().querySelectorAll('th').filter(h=>h.textContent.startsWith('Tutar'))[0];
  amountHead.fire('click'); await wait(200); dt().querySelectorAll('th').filter(h=>h.textContent.startsWith('Tutar'))[0].fire('click'); await wait(200);
  const amounts = dt().querySelectorAll('tbody')[0].children.map(tr=>tr.children[5].textContent);
  assert(dt().querySelectorAll('th').filter(h=>h.textContent.startsWith('Tutar'))[0].textContent.includes('▾'), 'azalan sıralama işareti');
  const maxAmount = Math.max.apply(null, S.rows.filter(x=>x.category===S.rows.map(y=>y.category).sort()[0] && x.country==='DE').map(x=>x.amount));
  assert(amounts[0]===P.formatValue(maxAmount,'N2',{culture:'tr-TR'}), 'en büyük tutar başta: ' + amounts[0] + ' / ' + maxAmount);
  dt().querySelectorAll('button').filter(b=>b.textContent==='Kapat')[0].fire('click');
  assert(find('.cfp-details').length===0, 'ayrıntı penceresi kapandı');
  // genel toplam hücresi: tüm satırlar, sayfalama
  const lastRow = find('tbody')[0].children[find('tbody')[0].children.length-1];
  lastRow.children[lastRow.children.length-1].fire('click'); await wait(200);
  assert(find('.cfp-details-status')[0].textContent.includes('400'), 'genel toplam: 400 satır: ' + find('.cfp-details-status')[0].textContent);
  dt().querySelectorAll('button').filter(b=>b.textContent.startsWith('Sonraki'))[0].fire('click'); await wait(200);
  assert(find('.cfp-details-status')[0].textContent.startsWith('51'), 'ikinci sayfa: ' + find('.cfp-details-status')[0].textContent);
  dt().querySelectorAll('button').filter(b=>b.textContent==='Kapat')[0].fire('click');
  // gösterge paneli
  const host2 = new Node('div'); P.dashboard(host2, { client: S.client, name: 'ozet', locale: 'tr', culture: 'tr-TR' }); await wait(300);
  const board = host2.children[0];
  assert(board.querySelectorAll('.cfp-widget').length === 5, 'beş bileşen');
  assert(board.querySelectorAll('.cfp-kpi-value')[0].textContent.length > 0, 'KPI değeri: ' + board.querySelectorAll('.cfp-kpi-value')[0].textContent);
  assert(board.querySelectorAll('svg').length === 2 && board.querySelectorAll('table').length === 1, 'iki grafik, bir tablo');
  // model
  const M = P.model;
  const moved = M.moveItem(M.normalize(S.definition), 'rows', 0, 'columns', 0, []);
  assert(moved.rows.length === 1 && moved.columns.length === 2, 'moveItem satırdan sütuna');
  assert(JSON.stringify(M.niceTicks(0, 97)) === '[0,20,40,60,80,100]', 'niceTicks: ' + JSON.stringify(M.niceTicks(0,97)));
  assert(P.formatValue(1234.5, 'N2', { culture: 'tr-TR' }) === '1.234,50', 'formatValue N2');
  assert(P.formatValue(0.256, 'P1', { culture: 'en-US' }) === '25.6%', 'formatValue P1');
  const pr = M.prepare(M.normalize({ filters:[{field:'orderDate',operator:'Between',values:['2025-01-01',null]},{field:'country',operator:'In',values:[]}] }), 'sales', [], P.labels.tr);
  assert(pr.filters.length===1 && pr.filters[0].operator==='GreaterThanOrEqual', 'prepare: açık uçlu aralık ve yarım filtre');
  console.log(process.exitCode ? 'BAŞARISIZ' : 'TAMAM');
})().catch(e => { console.error(e); process.exitCode = 1; });
