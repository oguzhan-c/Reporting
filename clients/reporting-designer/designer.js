// designer.js: CanFx rapor tasarımcısı (.cfxreport) — bağımlılıksız, derleme adımı olmayan tarayıcı modülü.
// Kullanım: CanFxDesigner.mount(element, { report, theme, locale, sources, templates, functions, client, onChange, onSave, onRequest, onAuto, onPreview })
// Tasarımcı yalnızca rapor ağacını (JSON) değiştirir; bilmediği alanlara dokunmaz, böylece yeni sürümlerin alanları kaybolmaz.
// Ölçüler milimetredir; ekrana zoom * 96 / 25.4 ile çevrilir (Rider eklentisindeki tuvalle aynı kural).
(function () {
  'use strict';

  const Icons = window.CanFxIcons;
  const MM = 96 / 25.4;

  // Arayüz dili: mount(host, { locale: 'tr' }). Sözlük i18n.js'tedir; yüklenmemişse ya da dil yoksa arayüz İngilizce kalır.
  // Sayfadaki tasarımcılar aynı dili kullanır (son mount belirler).
  let T = function (text) { return text; };
  /** Biçim dizesi: F('Row {0}, column {1}', 2, 3). Dizenin kendisi çevrilir, değerler olduğu gibi yerleştirilir. */
  function F(text) {
    const args = arguments;
    return T(text).replace(/\{(\d)\}/g, function (_, i) { const v = args[Number(i) + 1]; return v === undefined || v === null ? '' : String(v); });
  }
  const TRANSLATED = { text: 1, title: 1, placeholder: 1, 'aria-label': 1, label: 1 };
  const TAG_WIDTH = 132;

  // Araç kutusu: [tür, görünen ad, ikon adı]
  const TOOLS = [
    ['text', 'Text', 'Text'], ['richtext', 'Rich text', 'Rich text'], ['line', 'Line', 'Line'],
    ['rectangle', 'Rectangle', 'Rectangle'], ['table', 'Table', 'Table'], ['matrix', 'Matrix', 'Matrix'],
    ['chart', 'Chart', 'Chart'], ['sparkline', 'Sparkline', 'Sparkline'], ['gauge', 'Gauge', 'Gauge'],
    ['barcode', 'Barcode', 'Barcode'], ['image', 'Image', 'Image'], ['checkbox', 'Check box', 'Check box'],
    ['pageinfo', 'Page info', 'Page info'], ['subreport', 'Subreport', 'Subreport'], ['panel', 'Panel', 'Panel'],
    ['pagebreak', 'Page break', 'Page break'],
  ];
  const TOOL_BY_TYPE = {};
  TOOLS.forEach(function (t) { TOOL_BY_TYPE[t[0]] = t; });

  const TEXT_TYPES = ['text', 'richtext', 'checkbox', 'pageinfo', 'comb'];
  const LINE_TYPES = ['line', 'pagebreak'];
  const BOX_TYPES = ['rectangle', 'shape', 'panel'];

  const FIXED_BANDS = [
    ['topMargin', 'Top Margin'], ['reportHeader', 'Report Header'], ['pageHeader', 'Page Header'], ['detail', 'Detail'],
    ['reportFooter', 'Report Footer'], ['pageFooter', 'Page Footer'], ['bottomMargin', 'Bottom Margin'], ['noData', 'No Data'],
  ];
  const VERTICAL = [['header', 'Vertical Header'], ['detail', 'Vertical Detail'], ['total', 'Vertical Total']];

  // ------------------------------------------------------------------ küçük yardımcılar

  function obj(v) { return v && typeof v === 'object' && !Array.isArray(v) ? v : null; }
  function arr(v) { return Array.isArray(v) ? v : []; }
  function num(o, key, fallback) { return o && typeof o[key] === 'number' && isFinite(o[key]) ? o[key] : (fallback === undefined ? 0 : fallback); }
  function round3(v) { return Math.round(v * 1000) / 1000; }
  function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }
  function clone(v) { return JSON.parse(JSON.stringify(v)); }

  /** DOM öğesi kurar. Kullanıcı metni her zaman textContent ile yazılır (rapor içeriği HTML olarak yorumlanmaz). */
  function el(tag, props, kids) {
    const node = document.createElement(tag);
    if (props) {
      Object.keys(props).forEach(function (key) {
        let value = props[key];
        if (value === undefined || value === null) return;
        if (TRANSLATED[key] === 1 && typeof value === 'string') value = T(value); // arayüz metni; kullanıcı içeriği 'raw' ile yazılır
        if (key === 'class') node.className = value;
        else if (key === 'text' || key === 'raw') node.textContent = value;
        else if (key === 'icon') node.innerHTML = Icons.svg(value, props.iconSize || 24); // ikonlar sabit, güvenilir metin
        else if (key === 'iconSize') return;
        else if (key === 'style') Object.assign(node.style, value);
        else if (key === 'data') Object.keys(value).forEach(function (k) { node.dataset[k] = value[k]; });
        else if (key === 'on') Object.keys(value).forEach(function (k) { node.addEventListener(k, value[k]); });
        else if (key in node && key !== 'list') node[key] = value;
        else node.setAttribute(key, value);
      });
      // Değeri verilmemiş seçenekte değer, çevrilmemiş metindir (çeviri kaydedilen değeri değiştirmesin).
      if (tag === 'option' && props.value === undefined && typeof props.text === 'string') node.value = props.text;
    }
    arr(kids).forEach(function (kid) {
      if (kid === null || kid === undefined || kid === false) return;
      node.appendChild(typeof kid === 'string' ? document.createTextNode(kid) : kid);
    });
    return node;
  }

  /** Öğenin çocuklarını değiştirir; boş (null / false) girdiler atlanır. */
  function setKids(node, kids) {
    node.replaceChildren.apply(node, arr(kids).filter(function (kid) { return kid !== null && kid !== undefined && kid !== false; }));
  }

  // ------------------------------------------------------------------ rapor modeli

  /** Kağıt (mm): ReportPage.PaperMillimeters ile aynı kural. */
  // Motorun bildiği kağıtlar adıyla saklanır; diğer hazır ölçüler Custom + width / height olarak yazılır (kısa kenar, uzun kenar; mm).
  const PAPERS = ['A4', 'A3', 'A5', 'Letter', 'Legal'];
  // [ad, kısa kenar, uzun kenar, grup, rulo mu]. Rulo kağıtta (fiş yazıcısı) yükseklik içeriğe göre uzar; ölçüdeki yükseklik yalnızca tasarım içindir.
  const CUSTOM_PAPERS = [
    ['A0', 841, 1189, 'ISO A'], ['A1', 594, 841, 'ISO A'], ['A2', 420, 594, 'ISO A'], ['A6', 105, 148, 'ISO A'], ['A7', 74, 105, 'ISO A'],
    ['B3', 353, 500, 'ISO B'], ['B4', 250, 353, 'ISO B'], ['B5', 176, 250, 'ISO B'], ['B6', 125, 176, 'ISO B'],
    ['Executive', 184.2, 266.7, 'North America'], ['Tabloid', 279.4, 431.8, 'North America'], ['Statement', 139.7, 215.9, 'North America'], ['Folio', 215.9, 330.2, 'North America'],
    ['Envelope DL', 110, 220, 'Envelopes'], ['Envelope C4', 229, 324, 'Envelopes'], ['Envelope C5', 162, 229, 'Envelopes'], ['Envelope C6', 114, 162, 'Envelopes'], ['Envelope #10', 104.8, 241.3, 'Envelopes'],
    ['Label 100 \u00d7 150', 100, 150, 'Labels and cards'], ['Label 100 \u00d7 100', 100, 100, 'Labels and cards'], ['Label 62 \u00d7 100', 62, 100, 'Labels and cards'], ['Label 50 \u00d7 30', 30, 50, 'Labels and cards'],
    ['Card 85.6 \u00d7 54', 54, 85.6, 'Labels and cards'], ['Photo 10 \u00d7 15', 100, 150.1, 'Labels and cards'],
    ['Receipt 80 mm', 80, 297, 'Receipt rolls', true], ['Receipt 58 mm', 58, 297, 'Receipt rolls', true], ['Receipt 57 mm', 57, 297, 'Receipt rolls', true],
    ['Receipt 76 mm', 76, 297, 'Receipt rolls', true], ['Receipt 110 mm', 110, 297, 'Receipt rolls', true],
  ];
  const PAPER_GROUPS = ['ISO A', 'ISO B', 'North America', 'Envelopes', 'Labels and cards', 'Receipt rolls'];
  /** Kağıt seçimini sayfaya yazar: yerleşik ad, hazır özel ölçü (genişlik / yükseklik, rulo) ya da geçerli ölçüyle Custom. */
  function applyPaper(root, value) {
    const current = paper(root);
    if (!obj(root.page)) root.page = {};
    const page = root.page, preset = CUSTOM_PAPERS.find(function (c) { return c[0] === value; });
    if (PAPERS.indexOf(value) >= 0) { page.size = value; delete page.width; delete page.height; delete page.rollPaper; return; }
    page.size = 'Custom';
    page.width = preset ? preset[1] : round3(Math.min(current[0], current[1]));
    page.height = preset ? preset[2] : round3(Math.max(current[0], current[1]));
    if (preset && preset[4]) { page.rollPaper = true; page.orientation = 'Portrait'; }
    else if (preset) delete page.rollPaper;
    // Küçük kağıtta (fiş, etiket, kart) varsayılan 15 mm kenar boşluğu içeriğe yer bırakmaz: 3 mm'ye iner
    if (preset && (preset[4] || num(page, 'marginLeft', 15) + num(page, 'marginRight', 15) > page.width * 0.3)) { page.marginLeft = 3; page.marginRight = 3; }
    if (preset && (preset[4] || num(page, 'marginTop', 15) + num(page, 'marginBottom', 15) > page.height * 0.3)) { page.marginTop = 3; page.marginBottom = 3; }
  }
  /** Seçili kağıdın anahtarı: yerleşik adı, hazır özel ölçünün adı ya da 'Custom'. */
  function paperName(root) {
    const page = obj(root.page) || {};
    if (page.size !== 'Custom') return PAPERS.indexOf(page.size) >= 0 ? page.size : 'A4';
    const w = Math.min(num(page, 'width', 210), num(page, 'height', 297)), h = Math.max(num(page, 'width', 210), num(page, 'height', 297));
    const preset = CUSTOM_PAPERS.find(function (c) { return Math.abs(c[1] - w) < 0.05 && Math.abs(c[2] - h) < 0.05; });
    return preset ? preset[0] : 'Custom';
  }

  function paper(root) {
    const page = obj(root.page) || {};
    let size;
    switch (page.size || 'A4') {
      case 'A3': size = [297, 420]; break;
      case 'A5': size = [148, 210]; break;
      case 'Letter': size = [215.9, 279.4]; break;
      case 'Legal': size = [215.9, 355.6]; break;
      case 'Custom': size = [num(page, 'width', 210), num(page, 'height', 297)]; break;
      default: size = [210, 297];
    }
    const w = Math.min(size[0], size[1]), h = Math.max(size[0], size[1]);
    return page.orientation === 'Landscape' ? [h, w] : [w, h];
  }

  /** Kenar boşlukları içindeki genişlik (mm). */
  function contentWidth(root) {
    const page = obj(root.page) || {};
    return Math.max(20, paper(root)[0] - num(page, 'marginLeft', 15) - num(page, 'marginRight', 15));
  }

  /**
   * Basılabilir genişlik küçüldüyse taşan bantları yeni genişliğe sığdırır: bandın öğelerinin x ve genişlikleri (tablo sütunları
   * ve panel içindekiler dahil) aynı oranla küçültülür, böylece yerleşim bozulmaz. Sığan bantlara dokunulmaz.
   * Dönen değer: değişen bant sayısı.
   */
  function fitToPage(root, widthBefore) {
    const width = contentWidth(root);
    if (!(width < widthBefore - 0.01)) return 0;
    function scale(items, ratio) {
      arr(items).forEach(function (item) {
        if (!obj(item)) return;
        if (typeof item.x === 'number') item.x = round3(item.x * ratio);
        if (typeof item.width === 'number') item.width = round3(Math.max(1, item.width * ratio));
        if (Array.isArray(item.columns) && item.columns.every(function (c) { return typeof c === 'number'; })) item.columns = item.columns.map(function (c) { return round3(Math.max(1, c * ratio)); });
        if (Array.isArray(item.items)) scale(item.items, ratio);
      });
    }
    let changed = 0;
    bandsOf(root).forEach(function (entry) {
      const items = arr(entry.band.items);
      const right = items.reduce(function (max, item) { return obj(item) ? Math.max(max, num(item, 'x') + num(item, 'width')) : max; }, 0);
      if (right <= width + 0.01) return;
      scale(items, width / Math.max(right, widthBefore));
      changed++;
    });
    return changed;
  }

  /** Bantlar basılış düzeninde: { slot, label, band, kind }. slot, bandın dosyadaki yoludur (groups[0].header ...). */
  function bandsOf(root) {
    const out = [];
    function add(slot, label, value, kind) {
      const band = obj(value);
      if (!band) return;
      out.push({ slot: slot, label: label, band: band, kind: kind });
      arr(band.subBands).forEach(function (sub, i) { add(slot + '.subBands[' + i + ']', F('{0}: Sub-Band {1}', label, i + 1), sub, kind); });
    }
    function expression(group) { return (obj(group) && group.expression) || '?'; }
    const groups = arr(root.groups);
    add('topMargin', T('Top Margin'), root.topMargin, 'page');
    add('reportHeader', T('Report Header'), root.reportHeader, 'report');
    add('pageHeader', T('Page Header'), root.pageHeader, 'page');
    groups.forEach(function (g, i) { add('groups[' + i + '].header', F('Group Header: {0}', expression(g)), obj(g) && g.header, 'group'); });
    add('detail', T('Detail'), root.detail, 'detail');
    const vertical = obj(root.verticalBands);
    if (vertical) VERTICAL.forEach(function (v) { add('verticalBands.' + v[0], T(v[1]), vertical[v[0]], 'detail'); });
    arr(root.detailReports).forEach(function (entry, i) {
      const report = obj(entry) && obj(entry.report);
      if (!report) return;
      const name = T('Detail Report ') + (entry.name || report.dataSource || (i + 1));
      const prefix = 'detailReports[' + i + '].report';
      const child = arr(report.groups);
      add(prefix + '.reportHeader', F('{0}: Header', name), report.reportHeader, 'report');
      child.forEach(function (g, k) { add(prefix + '.groups[' + k + '].header', F('{0}: Group Header: {1}', name, expression(g)), obj(g) && g.header, 'group'); });
      add(prefix + '.detail', F('{0}: Detail', name), report.detail, 'detail');
      for (let k = child.length - 1; k >= 0; k--) add(prefix + '.groups[' + k + '].footer', F('{0}: Group Footer: {1}', name, expression(child[k])), obj(child[k]) && child[k].footer, 'group');
      add(prefix + '.reportFooter', F('{0}: Footer', name), report.reportFooter, 'report');
      add(prefix + '.noData', F('{0}: No Data', name), report.noData, 'page');
    });
    for (let i = groups.length - 1; i >= 0; i--) add('groups[' + i + '].footer', F('Group Footer: {0}', expression(groups[i])), obj(groups[i]) && groups[i].footer, 'group');
    add('reportFooter', T('Report Footer'), root.reportFooter, 'report');
    add('pageFooter', T('Page Footer'), root.pageFooter, 'page');
    add('bottomMargin', 'Bottom Margin', root.bottomMargin, 'page');
    add('noData', 'No Data', root.noData, 'page');
    return out;
  }

  function itemsOf(band) {
    if (!Array.isArray(band.items)) band.items = [];
    return band.items;
  }

  function textItem(x, y, width, height, text) {
    return { type: 'text', x: x, y: y, width: width, height: height, text: text };
  }

  /** Araç kutusundan yeni öğe (mm): Rider eklentisindeki ReportModel.newItem ile aynı başlangıç değerleri. */
  function newItem(type, x, y, width) {
    switch (type) {
      case 'line': return { type: 'line', x: x, y: y, width: Math.min(60, width), height: 0 };
      case 'rectangle': return { type: 'rectangle', x: x, y: y, width: 40, height: 15 };
      case 'table': return {
        type: 'table', x: x, y: y, width: Math.min(120, width), height: 12, columns: [60, 60],
        rows: [
          { header: true, cells: [{ text: 'Column 1' }, { text: 'Column 2' }] },
          { repeat: true, cells: [{ text: '' }, { text: '' }] },
        ],
      };
      case 'matrix': return { type: 'matrix', x: x, y: y, width: Math.min(150, width), height: 12, rows: [], columns: [], measures: [] };
      case 'chart': return { type: 'chart', x: x, y: y, width: Math.min(120, width), height: 60, kind: 'Column', category: '', series: [{ value: 'Count()' }] };
      case 'image': return { type: 'image', x: x, y: y, width: 30, height: 20, sizing: 'Zoom' };
      case 'checkbox': return { type: 'checkbox', x: x, y: y, width: 35, height: 5, checked: 'false', text: 'Check box' };
      case 'pageinfo': return { type: 'pageinfo', x: x, y: y, width: 40, height: 6, kind: 'NumberOfTotal' };
      case 'pagebreak': return { type: 'pagebreak', x: 0, y: y, width: width, height: 0 };
      case 'barcode': return { type: 'barcode', x: x, y: y, width: 45, height: 15, symbology: 'Code128', text: '123456' };
      case 'panel': return { type: 'panel', x: x, y: y, width: Math.min(80, width), height: 20, borderWidth: 0.5, items: [] };
      case 'sparkline': return { type: 'sparkline', x: x, y: y, width: 30, height: 8, value: '', view: 'Line' };
      case 'gauge': return { type: 'gauge', x: x, y: y, width: 35, height: 22, value: '0', kind: 'Circular', maximum: 100 };
      case 'richtext': return { type: 'richtext', x: x, y: y, width: Math.min(80, width), height: 12, text: '<b>Rich</b> text' };
      case 'subreport': return { type: 'subreport', x: x, y: y, width: Math.min(150, width), height: 10, reportName: '', parameters: {} };
      default: return textItem(x, y, 40, 6, 'Text');
    }
  }

  function typeLabel(item) {
    const tool = TOOL_BY_TYPE[item.type || 'text'];
    return tool ? T(tool[1]) : (item.type || T('Item'));
  }

  /** Dosyaya yazılan metin: 2 boşluk girinti, sayılar 3 ondalığa yuvarlanır, sonda satır sonu (ReportJson.write ile aynı). */
  function toJson(root) {
    return JSON.stringify(root, function (key, value) { return typeof value === 'number' ? round3(value) : value; }, 2) + '\n';
  }

  // ------------------------------------------------------------------ özellik tanımları: [anahtar, etiket, tür, seçenekler]

  const ITEM_PROPS = [
    ['Content', [
      ['text', 'Text', 'text'], ['format', 'Format', 'text'], ['kind', 'Kind', 'text'], ['value', 'Value', 'text'],
      ['reportName', 'Report', 'text'], ['symbology', 'Symbology', 'text'], ['checked', 'Checked', 'text'],
    ]],
    ['Position (mm)', [['x', 'X', 'num'], ['y', 'Y', 'num'], ['width', 'Width', 'num'], ['height', 'Height', 'num']]],
    ['Appearance', [
      ['fontFamily', 'Font', 'text'], ['fontSize', 'Font size', 'num'], ['bold', 'Bold', 'nbool'], ['italic', 'Italic', 'nbool'],
      ['underline', 'Underline', 'bool'], ['color', 'Color', 'color'], ['background', 'Background', 'color'],
      ['align', 'Align', 'enum', ['', 'Left', 'Center', 'Right', 'Justify']], ['verticalAlign', 'Vertical align', 'enum', ['', 'Top', 'Middle', 'Bottom']],
      ['borderWidth', 'Border width', 'num'], ['borderColor', 'Border color', 'color'], ['style', 'Style', 'text'],
    ]],
    ['Behavior', [['name', 'Name', 'text'], ['visible', 'Visible', 'text'], ['canGrow', 'Can grow', 'bool'], ['canShrink', 'Can shrink', 'bool'], ['wordWrap', 'Word wrap', 'bool']]],
  ];
  const ALWAYS_ITEM = ['x', 'y', 'width', 'height', 'name'];
  const ALWAYS_TEXT = ['text', 'fontSize', 'bold', 'italic', 'color', 'background', 'align'];

  const BAND_PROPS = [
    ['Layout', [['height', 'Height', 'num'], ['canGrow', 'Can grow', 'bool'], ['canShrink', 'Can shrink', 'bool'], ['keepTogether', 'Keep together', 'bool'],
      ['pageBreakBefore', 'Break before', 'bool'], ['pageBreakAfter', 'Break after', 'bool'], ['columnCount', 'Columns', 'num']]],
    ['Appearance', [['background', 'Background', 'color'], ['style', 'Style', 'text'], ['borderWidth', 'Border width', 'num'], ['borderColor', 'Border color', 'color']]],
    ['Behavior', [['visible', 'Visible', 'text']]],
  ];
  const REPORT_PROPS = [['Report', [['name', 'Name', 'text'], ['title', 'Title', 'text'], ['dataSource', 'Data source', 'text'], ['culture', 'Culture', 'text']]]];
  const PAGE_PROPS = [['Page', [
    ['size', 'Paper', 'enum', ['A4', 'A3', 'A5', 'Letter', 'Legal', 'Custom']], ['orientation', 'Orientation', 'enum', ['Portrait', 'Landscape']],
    ['width', 'Width', 'num'], ['height', 'Height', 'num'], ['rollPaper', 'Roll paper', 'bool'],
    ['marginLeft', 'Margin left', 'num'], ['marginTop', 'Margin top', 'num'], ['marginRight', 'Margin right', 'num'], ['marginBottom', 'Margin bottom', 'num'],
  ]]];

  // ------------------------------------------------------------------ şablonlar (.cfxtemplate): ReportTemplateApplier ile aynı kurallar

  /** Başlığı olmayan alan için okunur ad: unitsInStock → Units in stock. */
  function readable(name) {
    const words = String(name || '').replace(/[_\-]+/g, ' ').replace(/([\p{Ll}\p{N}])(\p{Lu})/gu, '$1 $2').replace(/(\p{Lu})(\p{Lu}\p{Ll})/gu, '$1 $2').trim().split(/\s+/);
    return words.map(function (w, i) { return i === 0 ? w.charAt(0).toUpperCase() + w.slice(1) : /^\p{Lu}+$/u.test(w) ? w : w.toLowerCase(); }).join(' ');
  }
  function normalize(text) { return String(text === null || text === undefined ? '' : text).replace(/[^\p{L}\p{N}]/gu, '').toLowerCase(); }
  function slotFits(slot, field) { return !slot.type || String(slot.type).toLowerCase() === String(field.type || 'string').toLowerCase(); }
  /** Alanın yuvaya uygunluğu: en iyi ipucunun puanı (ad tam 100, başlık tam 90, içerme 50) artı eşleşen her ek ipucu için 1. */
  function slotScore(slot, field) {
    const name = normalize(field.name), caption = normalize(field.caption);
    let best = 0, matches = 0;
    arr(slot.hints).map(normalize).filter(Boolean).forEach(function (hint) {
      let score = 0;
      if (name === hint) score = 100;
      else if (caption === hint) score = 90;
      else if (hint.length >= 3 && (name.indexOf(hint) >= 0 || caption.indexOf(hint) >= 0)) score = 50;
      if (score > 0) matches++;
      best = Math.max(best, score);
    });
    return best === 0 ? 0 : best + matches - 1;
  }
  /** Yuvaları alanlara eşler: önce ipuçlu yuvalar; ipucu olmayan yuva tipine uyan ilk boş alanı alır. { mapping, unmapped } */
  function suggestMapping(template, fields) {
    const mapping = {}, taken = {}, unmapped = [];
    const slots = arr(template.slots).filter(obj);
    slots.slice().sort(function (a, b) { return (arr(a.hints).length ? 0 : 1) - (arr(b.hints).length ? 0 : 1); }).forEach(function (slot) {
      let best = null, bestScore = 0;
      arr(fields).forEach(function (field) {
        if (taken[field.name] || !slotFits(slot, field)) return;
        const score = arr(slot.hints).length ? slotScore(slot, field) : 1;
        if (score > bestScore) { best = field; bestScore = score; }
      });
      if (!best || (arr(slot.hints).length && bestScore < 50)) { unmapped.push(slot.name); return; }
      mapping[slot.name] = best.name;
      taken[best.name] = true;
    });
    return { mapping: mapping, unmapped: unmapped };
  }
  /** Şablonu kaynağa uygular: [$yuva] → [alan], [$yuva.caption] → alanın başlığı, [$$title] → rapor başlığı. */
  function applyTemplate(template, source, mapping, name, title) {
    const byName = {}, resolved = {}, errors = [];
    arr(source.fields).forEach(function (f) { byName[String(f.name).toLowerCase()] = f; });
    arr(template.slots).forEach(function (slot) {
      const field = byName[String(mapping[slot.name] || '').toLowerCase()];
      if (!field) errors.push('No field is chosen for: ' + (slot.caption || slot.name));
      else if (!slotFits(slot, field)) errors.push(F('{0} needs a {1} field; {2} is {3}.', slot.caption || slot.name, T(slot.type), field.name, T(field.type)));
      else resolved[slot.name.toLowerCase()] = field;
    });
    if (errors.length) throw new Error(errors.join(' '));
    const finalTitle = title || template.title || (obj(template.document) && template.document.title) || name;
    function fill(text) {
      return text.split('[$$title]').join(finalTitle).replace(/\[\$([A-Za-z0-9_]+)(\.caption)?\]/g, function (all, slot, caption) {
        const field = resolved[slot.toLowerCase()];
        if (!field) throw new Error('The template uses an undefined slot: ' + slot);
        return caption ? field.caption || readable(field.name) : '[' + field.name + ']';
      });
    }
    function walk(node) {
      if (Array.isArray(node)) { node.forEach(function (v, i) { if (typeof v === 'string') node[i] = fill(v); else walk(v); }); }
      else if (obj(node)) Object.keys(node).forEach(function (k) { if (typeof node[k] === 'string') node[k] = fill(node[k]); else walk(node[k]); });
    }
    const report = clone(template.document);
    walk(report);
    delete report.baseReport;
    const out = { name: name, title: finalTitle, dataSource: source.name };
    Object.keys(report).forEach(function (k) { if (!(k in out)) out[k] = report[k]; });
    return out;
  }

  // ------------------------------------------------------------------ ifade fonksiyonları (ev sahibi liste vermezse bunlar gösterilir)

  const FUNCTIONS = [
    ['Sum', 'Sum(x)', 'Total of the rows in the band scope'], ['Avg', 'Avg(x)', 'Average'], ['Count', 'Count()', 'Number of rows'],
    ['Min', 'Min(x)', 'Smallest value'], ['Max', 'Max(x)', 'Largest value'],
    ['RunningSum', 'RunningSum(x[, \'Report\'])', 'Running total up to this row (restarts in each group unless \'Report\')'],
    ['RunningCount', 'RunningCount([\'Report\'])', 'Running row count'], ['PercentOfTotal', 'PercentOfTotal(x[, \'Report\'])', 'Share of the group (or report) total'],
    ['RowNumber', 'RowNumber()', 'Row number'], ['PageNumber', 'PageNumber()', 'Current page'], ['TotalPages', 'TotalPages()', 'Page count'],
    ['Iif', 'Iif(condition, then, else)', 'Chooses a value by a condition'], ['IsNull', 'IsNull(x[, fallback])', 'True when empty; with a fallback, the first non-empty value'],
    ['Coalesce', 'Coalesce(a, b, ...)', 'First non-empty value'],
    ['Today', 'Today()', 'Today\'s date'], ['Now', 'Now()', 'Current date and time'], ['Year', 'Year(date)', 'Year'], ['Month', 'Month(date)', 'Month (1-12)'], ['Day', 'Day(date)', 'Day of the month'],
    ['AddDays', 'AddDays(date, days)', 'Adds days'], ['AddMonths', 'AddMonths(date, months)', 'Adds months'], ['DateDiffDay', 'DateDiffDay(start, end)', 'Days between two dates'],
    ['Upper', 'Upper(text)', 'Upper case'], ['Lower', 'Lower(text)', 'Lower case'], ['Trim', 'Trim(text)', 'Removes leading and trailing spaces'], ['Len', 'Len(text)', 'Length'],
    ['Substring', 'Substring(text, start[, length])', 'Part of a text (start from 0)'], ['Concat', 'Concat(a, b, ...)', 'Joins values'], ['Contains', 'Contains(text, search)', 'True when the text contains the search'],
    ['Format', 'Format(x, \'N2\')', 'Formats with the report culture'], ['Abs', 'Abs(x)', 'Absolute value'], ['Round', 'Round(x[, digits])', 'Rounds'],
  ].map(function (f) { return { name: f[0], signature: f[1], description: f[2] }; });

  /** Ev sahibinin listesi (canfxgen report functions / GET functions) yerleşik listenin önüne geçer; adlar imzadaki yazımıyla gösterilir. */
  function mergeFunctions(list) {
    const seen = {}, out = [];
    arr(list).concat(FUNCTIONS).forEach(function (f) {
      if (!obj(f) || !f.name) return;
      const signature = String(f.signature || f.name + '()');
      const open = signature.indexOf('(');
      const name = open > 0 && signature.slice(0, open).toLowerCase() === String(f.name).toLowerCase() ? signature.slice(0, open) : String(f.name);
      if (seen[name.toLowerCase()]) return;
      seen[name.toLowerCase()] = true;
      out.push({ name: name, signature: signature, description: String(f.description || '') });
    });
    return out.sort(function (a, b) { return a.name.localeCompare(b.name); });
  }
  function inBraces(text, position) {
    let depth = 0;
    for (let i = 0; i < position; i++) { if (text[i] === '{') depth++; else if (text[i] === '}') depth = Math.max(0, depth - 1); }
    return depth > 0;
  }
  // Özellik panelinde ifade düzenleyicisi açılan alanlar: text = içinde {ifade} geçen metin, expr = yalın ifade.
  const EXPR_KEYS = { text: 'text', url: 'text', value: 'expr', visible: 'expr', checked: 'expr', expression: 'expr', source: 'expr' };

  // ------------------------------------------------------------------ tasarımcı

  function mount(host, options) {
    const opts = options || {};
    T = window.CanFxI18n && opts.locale ? window.CanFxI18n.translator(opts.locale) : function (text) { return text; };
    const state = {
      root: {}, sel: null, zoom: 1, snap: true, step: 1, undo: [], redo: [], tab: 'props', clip: null,
      allProps: false, groupPos: 'inner', sources: arr(opts.sources), status: '', theme: 'light', dirty: false,
      view: 'design', functions: mergeFunctions(opts.functions), templates: arr(opts.templates),
    };
    let sequence = 0;
    let drag = null;
    const bodyBySlot = {};
    const buttons = [];

    function px(mm) { return Math.round(mm * MM * state.zoom); }
    function toMm(pixels) { return pixels / (MM * state.zoom); }
    function snapMm(value, free) { return free || !state.snap ? round3(value) : round3(Math.round(value / state.step) * state.step); }

    // ---- iskelet

    const titleEl = el('h1', { class: 'cfx-title' });
    const chipEl = el('span', { class: 'cfx-dn cfx-chip' });
    const toolRow = el('div', { class: 'cfx-row' });
    const formatRow = el('div', { class: 'cfx-row' });
    const toolList = el('div', { class: 'cfx-dn cfx-list' });
    const bandTools = el('div', { class: 'cfx-stack' });
    const pageEl = el('div', { class: 'cfx-page' });
    const deskEl = el('main', { class: 'cfx-dn cfx-desk' }, [pageEl]);
    const tabsEl = el('div', { class: 'cfx-tabs' });
    const targetEl = el('div', { class: 'cfx-dn cfx-target' });
    const paneEl = el('div', { class: 'cfx-dn cfx-pane' });
    const statusEl = el('footer', { class: 'cfx-status' });
    const contextMenu = el('div', { class: 'cfx-up cfx-menu cfx-context', hidden: true });
    const modal = el('div', { class: 'cfx-modal', hidden: true });
    const ghost = el('div', { class: 'cfx-ghost', hidden: true });
    const lasso = el('div', { class: 'cfx-lasso' });
    const fileInput = el('input', { type: 'file', accept: '.cfxreport,.json,application/json', style: { display: 'none' } });

    const designTools = el('span', { class: 'cfx-design-tools' });
    const previewNote = el('span', { class: 'cfx-grow cfx-preview-note', role: 'status' });
    const previewFrame = el('iframe', { class: 'cfx-preview-frame', title: 'Report preview', sandbox: '' });
    const previewRefresh = el('button', { class: 'cfx-btn', text: 'Refresh', on: { click: function () { refreshPreview(); } } });
    const previewEl = el('div', { class: 'cfx-dn cfx-preview', hidden: true }, [el('div', { class: 'cfx-row' }, [previewRefresh, previewNote]), previewFrame]);
    // Yan paneller katlanır: tuvale yer açmak için araç kutusu ve özellik paneli ayrı ayrı gizlenir (seçim tarayıcıda saklanır).
    const toolboxEl = el('nav', { class: 'cfx-up cfx-toolbox', 'aria-label': 'Toolbox' });
    const sideEl = el('aside', { class: 'cfx-up cfx-side' }, [tabsEl, targetEl, paneEl]);
    function stored(key) { try { return window.localStorage.getItem('cfx.' + key); } catch (error) { return null; } }
    function store(key, value) { try { window.localStorage.setItem('cfx.' + key, value); } catch (error) { /* saklanamazsa oturum boyunca geçerli */ } }
    function fold(panel, key, name, openGlyph, closedGlyph) {
      const button = el('button', { class: 'cfx-fold', on: { click: function () { apply(panel.hidden); store(key, panel.hidden ? 'closed' : 'open'); } } });
      function apply(open) {
        panel.hidden = !open;
        button.textContent = open ? openGlyph : closedGlyph;
        button.title = F(open ? 'Hide the {0}' : 'Show the {0}', T(name));
        button.setAttribute('aria-label', button.title);
        button.setAttribute('aria-expanded', String(open));
      }
      apply(stored(key) !== 'closed');
      return button;
    }
    const mainEl = el('div', { class: 'cfx-main' }, [
        setKids(toolboxEl, [
          el('h2', { class: 'cfx-bar', text: 'Toolbox' }), toolList,
          el('h2', { class: 'cfx-bar', text: 'Bands' }), bandTools,
        ]) || toolboxEl,
        fold(toolboxEl, 'toolbox', 'toolbox', '\u2039', '\u203a'),
        deskEl,
        fold(sideEl, 'side', 'properties panel', '\u203a', '\u2039'),
        sideEl,
    ]);
    const rootEl = el('div', { class: 'cfx', tabIndex: 0 }, [
      toolRow, formatRow, mainEl, previewEl,
      statusEl, fileInput, contextMenu, ghost, modal,
    ]);
    host.replaceChildren(rootEl);

    // ---- seçim

    function bands() { return bandsOf(state.root); }
    function findBand(slot) { return bands().find(function (b) { return b.slot === slot; }) || null; }
    function selBand() { return state.sel ? findBand(state.sel.slot) : null; }
    function selItem() {
      const band = selBand();
      return band && state.sel.index !== undefined ? (itemsOf(band.band)[state.sel.index] || null) : null;
    }
    function fixSelection() {
      if (!state.sel) return;
      const band = selBand();
      if (!band) { state.sel = null; return; }
      if (state.sel.index !== undefined && !itemsOf(band.band)[state.sel.index]) state.sel = { slot: state.sel.slot };
      else if (arr(state.sel.more).length) {
        const count = itemsOf(band.band).length, primary = state.sel.index;
        state.sel.more = state.sel.more.filter(function (i, at, all) { return i !== primary && i < count && all.indexOf(i) === at; });
      }
    }
    function select(sel) { state.sel = sel; renderAll(); }
    function currentSlot() {
      if (state.sel) return state.sel.slot;
      const all = bands();
      const detail = all.find(function (b) { return b.slot === 'detail'; });
      return detail ? detail.slot : (all[0] ? all[0].slot : null);
    }

    // ---- değişiklik ve geçmiş

    function emit() { state.dirty = true; if (opts.onChange) opts.onChange(toJson(state.root)); }

    /** Değişikliği geçmişe yazarak uygular. keepSide: özellik paneli yeniden kurulmaz (yazarken odak kaybolmasın). */
    function mutate(change, keepSide) {
      state.undo.push(JSON.stringify(state.root));
      if (state.undo.length > 200) state.undo.shift();
      state.redo = [];
      const widthBefore = contentWidth(state.root);
      change();
      // Sayfa daraldıysa (kağıt, yön ya da kenar boşluğu) taşan bantların öğeleri yeni genişliğe oranlanır; geri al eskisine döndürür.
      const FIT_NOTE = 'Items were scaled to fit the new page width. Undo restores them.';
      if (fitToPage(state.root, widthBefore) > 0) state.status = FIT_NOTE;
      else if (state.status === FIT_NOTE) state.status = '';
      fixSelection();
      renderAll(keepSide);
      emit();
    }
    function restore(from, to) {
      if (!from.length) return;
      to.push(JSON.stringify(state.root));
      state.root = JSON.parse(from.pop());
      fixSelection();
      renderAll();
      emit();
    }

    /** Alan listesinden gelen öğe: türüne göre kontrol (evet/hayır → onay kutusu, sayı → sağa yaslı); sayfa başlığında alanın başlığı. */
    function fieldItem(field, slot) {
      const caption = field.caption || readable(field.name);
      if (slot === 'pageHeader') { const head = textItem(0, 0, 40, 6, caption); head.bold = true; return head; }
      if (field.type === 'Boolean' || field.type === 'boolean') return { type: 'checkbox', x: 0, y: 0, width: 5, height: 5, checked: '[' + field.name + ']' };
      const number = field.type === 'Number' || field.type === 'number';
      const item = textItem(0, 0, number ? 25 : 40, 6, '{[' + field.name + ']}');
      if (number) item.align = 'Right';
      if (field.format) item.format = field.format;
      return item;
    }

    function moveGhost(e, text) {
      ghost.hidden = false;
      ghost.textContent = text;
      const box = rootEl.getBoundingClientRect();
      ghost.style.left = (e.clientX - box.left + 12) + 'px';
      ghost.style.top = (e.clientY - box.top + 12) + 'px';
    }

    // ---- öğe işlemleri

    function addItem(type, slot, x, y, preset) {
      const band = findBand(slot);
      if (!band) return;
      const width = contentWidth(state.root);
      mutate(function () {
        const item = preset || newItem(type, 0, 0, width);
        item.x = round3(clamp(x, 0, Math.max(0, width - num(item, 'width', 10))));
        item.y = round3(Math.max(0, y));
        if (type === 'pagebreak') item.x = 0;
        const list = itemsOf(band.band);
        list.push(item);
        const bottom = item.y + num(item, 'height', 0);
        if (bottom > num(band.band, 'height', 0)) band.band.height = round3(bottom);
        state.sel = { slot: slot, index: list.length - 1 };
      });
    }
    function removeSelected() {
      const band = selBand();
      if (!band || !selItem()) return;
      const indexes = selIndexes().sort(function (a, b) { return b - a; });
      mutate(function () { indexes.forEach(function (i) { itemsOf(band.band).splice(i, 1); }); state.sel = { slot: band.slot }; });
    }
    function copySelected() { const items = selItems(); if (items.length) state.clip = items.length > 1 ? items.map(clone) : clone(items[0]); renderToolbar(); }
    function selectAllInBand() {
      const slot = currentSlot(), band = slot && findBand(slot);
      const count = band ? itemsOf(band.band).length : 0;
      if (!count) return;
      state.sel = { slot: slot, index: 0, more: Array.from({ length: count - 1 }, function (_, i) { return i + 1; }) };
      renderAll();
    }
    function paste() {
      const slot = currentSlot();
      if (!state.clip || !slot) return;
      if (Array.isArray(state.clip)) {
        // Birden çok öğe: hepsi tek adımda eklenir ve seçili gelir.
        const band = findBand(slot);
        if (!band) return;
        mutate(function () {
          const list = itemsOf(band.band), first = list.length;
          state.clip.forEach(function (source) {
            const copy = clone(source);
            if (copy.name) copy.name = null;
            copy.x = round3(num(copy, 'x') + 2); copy.y = round3(num(copy, 'y') + 2);
            list.push(copy);
            const bottom = copy.y + num(copy, 'height', 0);
            if (bottom > num(band.band, 'height', 0)) band.band.height = round3(bottom);
          });
          state.sel = { slot: slot, index: first, more: state.clip.map(function (_, i) { return first + i; }).slice(1) };
        });
        return;
      }
      const copy = clone(state.clip);
      if (copy.name) copy.name = null;
      addItem(copy.type || 'text', slot, num(copy, 'x') + 2, num(copy, 'y') + 2, copy);
    }
    function reorder(toFront) {
      const band = selBand(), item = selItem();
      if (!band || !item) return;
      mutate(function () {
        const list = itemsOf(band.band);
        list.splice(state.sel.index, 1);
        if (toFront) list.push(item); else list.unshift(item);
        state.sel = { slot: band.slot, index: toFront ? list.length - 1 : 0 };
      });
    }
    function setProp(target, key, value, keepSide) { mutate(function () { target[key] = value; }, keepSide); }
    function toggle(key) { const item = selItem(); if (item) setProp(item, key, !item[key]); }

    // ---- bant işlemleri

    function addFixedBand(slot) {
      if (!slot || findBand(slot)) return;
      mutate(function () { state.root[slot] = { height: 10, items: [] }; state.sel = { slot: slot }; });
    }
    function groupIndexOf(slot) {
      const match = /^groups\[(\d+)]\.(header|footer)$/.exec(slot || '');
      return match ? Number(match[1]) : -1;
    }
    function selectedGroup() { return state.sel ? groupIndexOf(state.sel.slot) : -1; }

    /** Grup ekler. position: inner (en içe), outer (en dışa), before / after (seçili grubun dışına / içine). */
    function addGroup(expression, position) {
      const typed = (expression || '').trim();
      if (!typed) return;
      // Düz alan adı yazıldıysa ifadeye çevrilir: Country → [Country]. Başka ifadeler (Year([date]) gibi) olduğu gibi kalır.
      const field = /^[A-Za-z_][A-Za-z0-9_]*$/.test(typed) ? '[' + typed + ']' : typed;
      const selected = selectedGroup();
      mutate(function () {
        if (!Array.isArray(state.root.groups)) state.root.groups = [];
        const groups = state.root.groups;
        const header = textItem(0, 1, 80, 6, '{' + field + '}');
        header.bold = true;
        const group = { expression: field, header: { height: 8, items: [header] }, footer: { height: 8, items: [] } };
        let index = groups.length;
        if (position === 'outer') index = 0;
        else if (position === 'before' && selected >= 0) index = selected;
        else if (position === 'after' && selected >= 0) index = selected + 1;
        groups.splice(index, 0, group);
        state.sel = { slot: 'groups[' + index + '].header' };
      });
    }
    /** Grubu bir düzey dışa (-1) ya da içe (+1) taşır. */
    function moveGroup(index, delta) {
      const groups = arr(state.root.groups), target = index + delta;
      if (index < 0 || target < 0 || target >= groups.length) return;
      const part = state.sel && /footer$/.test(state.sel.slot) ? 'footer' : 'header';
      mutate(function () {
        const moved = groups.splice(index, 1)[0];
        groups.splice(target, 0, moved);
        state.sel = { slot: 'groups[' + target + '].' + (obj(moved[part]) ? part : part === 'header' ? 'footer' : 'header') };
      });
    }
    function removeGroup(index) {
      if (index < 0 || !arr(state.root.groups)[index]) return;
      mutate(function () { state.root.groups.splice(index, 1); state.sel = null; });
    }
    /** Grubun eksik başlığını ya da altlığını ekler. */
    function addGroupPart(index, part) {
      const group = obj(arr(state.root.groups)[index]);
      if (!group || obj(group[part])) return;
      mutate(function () { group[part] = { height: 8, items: [] }; state.sel = { slot: 'groups[' + index + '].' + part }; });
    }
    /** Bandın altına alt bant ekler (aynı bandın ikinci, üçüncü satırı gibi basılır). */
    function addSubBand(slot) {
      const owner = findBand(slot);
      if (!owner) return;
      mutate(function () {
        if (!Array.isArray(owner.band.subBands)) owner.band.subBands = [];
        owner.band.subBands.push({ height: 6, items: [] });
        state.sel = { slot: slot + '.subBands[' + (owner.band.subBands.length - 1) + ']' };
      });
    }
    /** Seçili bandı kaldırır. Detay raporlarının bantları şimdilik buradan kaldırılmaz. */
    function removableBand(slot) { return !!slot && slot.indexOf('detailReports') !== 0 && slot !== 'detail'; }
    function removeBand(slot) {
      if (!removableBand(slot)) return;
      mutate(function () {
        const root = state.root;
        let match = /^(.+)\.subBands\[(\d+)]$/.exec(slot);
        if (match) {
          const owner = findBand(match[1]);
          if (owner) owner.band.subBands.splice(Number(match[2]), 1);
        } else if ((match = /^groups\[(\d+)]\.(header|footer)$/.exec(slot))) {
          const index = Number(match[1]), group = obj(root.groups[index]);
          if (group) {
            group[match[2]] = null;
            if (!group.header && !group.footer) root.groups.splice(index, 1);
          }
        } else if ((match = /^verticalBands\.(header|detail|total)$/.exec(slot))) {
          delete root.verticalBands[match[1]];
          if (!VERTICAL.some(function (v) { return root.verticalBands[v[0]]; })) delete root.verticalBands;
        } else {
          root[slot] = null;
        }
        state.sel = null;
      });
    }

    // ---- araç çubukları

    function tool(icon, label, action, enabled, pressed) {
      const button = el('button', { class: 'cfx-tb', icon: icon, title: label, 'aria-label': label, on: { click: action } });
      buttons.push({ node: button, enabled: enabled, pressed: pressed });
      return button;
    }
    function textTool(text, label, action, enabled, pressed, style) {
      const button = el('button', { class: 'cfx-btn', text: text, title: label, 'aria-label': label, style: Object.assign({ width: '28px', padding: '0' }, style), on: { click: action } });
      buttons.push({ node: button, enabled: enabled, pressed: pressed });
      return button;
    }
    function sep() { return el('span', { class: 'cfx-sep' }); }
    function hasItem() { return !!selItem(); }
    function isTextItem() { const item = selItem(); return !!item && TEXT_TYPES.indexOf(item.type || 'text') >= 0; }
    function request(name) { return function () { if (opts.onRequest) opts.onRequest(name, toJson(state.root)); }; }
    function hasHost() { return !!opts.onRequest; }
    function setStatus(text) { state.status = text || ''; renderToolbar(); }
    function showError(error) { setStatus((error && error.message ? error.message : String(error)) + (error && arr(error.errors).length ? ': ' + error.errors.join('; ') : '')); }

    /** Kaydet: ev sahibi (onSave) → sunucu (client) → yoksa dosya olarak indirilir. */
    function save() {
      const text = toJson(state.root);
      if (opts.onSave) { opts.onSave(text); state.dirty = false; return; }
      if (opts.client) {
        if (!state.root.name) { setStatus('Give the report a name first.'); return; }
        setStatus('Saving\u2026');
        opts.client.saveDocument(state.root.name, text).then(function () { state.dirty = false; setStatus('Saved'); }).catch(showError);
        return;
      }
      const link = el('a', { href: URL.createObjectURL(new Blob([text], { type: 'application/json' })), download: (state.root.name || 'report') + '.cfxreport' });
      link.click();
      URL.revokeObjectURL(link.href);
    }

    // Dışa aktarma: dosyayı sunucu üretir. onExport verilirse ev sahibi üstlenir (Rider: canfxgen report preview).
    const EXPORT_LABELS = { Pdf: 'PDF', Html: 'HTML', Xlsx: 'Excel (XLSX)', Docx: 'Word (DOCX)', Csv: 'CSV', Xls: 'Excel 97-2003 (XLS)', Rtf: 'Rich Text (RTF)', Text: 'Plain text' };
    function canExport() { return !!opts.onExport || !!opts.client; }
    function exportReport(format) {
      if (opts.onExport) { opts.onExport(format, toJson(state.root)); return; }
      if (!opts.client) return;
      // Tanım istekle gider: sunucu saklı raporu değil tasarımcıdaki son hali basar (kaydetmek gerekmez).
      setStatus('Exporting ' + (EXPORT_LABELS[format] || format) + '\u2026');
      opts.client.exportDocument(state.root.name || 'report', { format: format, definition: toJson(state.root) }).then(function (file) {
        window.CanFxReporting.download(file);
        setStatus('');
      }).catch(showError);
    }
    function menuButton(label, items, pick, enabled) {
      const menu = el('div', { class: 'cfx-up cfx-menu', hidden: true });
      const button = el('button', { class: 'cfx-btn', text: label + ' \u25be', 'aria-haspopup': 'true', on: { click: function (e) {
        e.stopPropagation();
        if (!menu.hidden) { menu.hidden = true; return; }
        setKids(menu, items().map(function (item) {
          return el('button', { class: 'cfx-tool', text: item[1], on: { click: function () { menu.hidden = true; pick(item[0]); } } });
        }));
        menu.hidden = false;
      } } });
      document.addEventListener('click', function () { menu.hidden = true; });
      document.addEventListener('keydown', function (e) { if (e.key === 'Escape') menu.hidden = true; });
      buttons.push({ node: button, enabled: enabled });
      return el('span', { class: 'cfx-menu-wrap' }, [button, menu]);
    }
    function setAlign(value) { return function () { const item = selItem(); if (item) setProp(item, 'align', item.align === value ? null : value); }; }
    function alignIs(value) { return function () { const item = selItem(); return !!item && item.align === value; }; }

    const sizeInput = el('input', { class: 'cfx-field', type: 'number', min: 1, max: 200, step: 0.5, title: 'Font size (pt)', 'aria-label': 'Font size', style: { width: '58px' },
      on: { change: function () { const item = selItem(), v = Number(sizeInput.value); if (item && v > 0) setProp(item, 'fontSize', v); } } });

    // Kağıt ve yön: araç çubuğundan seçilir (rapor özelliklerindeki Page bölümüyle aynı alanlar).
    const paperSelect = el('select', { class: 'cfx-field', title: 'Paper size', 'aria-label': 'Paper size', on: { change: function () {
      const value = paperSelect.value;
      mutate(function () { applyPaper(state.root, value); });
      if (value === 'Custom') openPageSetup(); // genişlik ve yükseklik pencerede yazılır
    } } }, paperOptions());
    const orientationSelect = el('select', { class: 'cfx-field', title: 'Orientation', 'aria-label': 'Orientation', on: { change: function () {
      mutate(function () { if (!obj(state.root.page)) state.root.page = {}; state.root.page.orientation = orientationSelect.value; });
    } } }, ['Portrait', 'Landscape'].map(function (o) { return el('option', { value: o, text: o }); }));

    /** Kağıt listesi: yerleşikler, gruplu hazır ölçüler ve Custom. */
    function paperOptions() {
      return [el('optgroup', { label: 'Standard' }, PAPERS.map(function (name) { return el('option', { value: name, text: name }); }))]
        .concat(PAPER_GROUPS.map(function (group) {
          return el('optgroup', { label: group }, CUSTOM_PAPERS.filter(function (c) { return c[3] === group; }).map(function (c) {
            return el('option', { value: c[0], raw: T(c[0]) + '  (' + c[1] + ' \u00d7 ' + (c[4] ? T('roll') : c[2]) + ' mm)' });
          }));
        }))
        .concat([el('option', { value: 'Custom', text: 'Custom size\u2026' })]);
    }

    function buildToolbars() {
      function viewButton(text, view) {
        const button = el('button', { class: 'cfx-btn', text: text, 'aria-pressed': 'false', on: { click: function () { setView(view); } } });
        buttons.push({ node: button, enabled: view === 'preview' ? function () { return canPreview() || hasHost(); } : null, pressed: function () { return state.view === view; } });
        return button;
      }
      setKids(designTools, [
        sep(),
        tool('Undo', 'Undo', function () { restore(state.undo, state.redo); }, function () { return state.undo.length > 0; }),
        tool('Redo', 'Redo', function () { restore(state.redo, state.undo); }, function () { return state.redo.length > 0; }),
        sep(),
        tool('Cut', 'Cut', function () { copySelected(); removeSelected(); }, hasItem),
        tool('Copy', 'Copy', copySelected, hasItem),
        tool('Paste', 'Paste into the selected band', paste, function () { return !!state.clip; }),
        tool('Delete', 'Delete', removeSelected, hasItem),
        sep(),
        tool('Zoom out', 'Zoom out', function () { setZoom(state.zoom - 0.25); }),
        tool('Zoom in', 'Zoom in (Cmd/Ctrl + wheel also zooms)', function () { setZoom(state.zoom + 0.25); }),
        sep(),
        tool('Validate', 'Validate', request('validate'), hasHost),
        tool('Wizard', 'Report wizard: build the layout from the fields or from a template', function () { if (canWizard()) openWizard(); else request('wizard')(); }, function () { return canWizard() || hasHost(); }),
        tool('Data source', 'Data source', openDataSource),
        tool('Parameters', 'Parameters', openParameters),
        tool('Filter', 'Filter', openFilter),
        tool('Styles', 'Styles: named looks for items, bands and formatting rules', function () { openStyles(); }),
      ]);
      setKids(toolRow, [
        titleEl,
        viewButton('Design', 'design'),
        viewButton('Preview', 'preview'),
        sep(),
        opts.onSave ? null : tool('Open', 'Open a .cfxreport file', function () { fileInput.click(); }),
        tool('Save', opts.onSave || opts.client ? 'Save' : 'Download the report file', save),
        designTools,
        sep(),
        menuButton('Export', function () {
          return (opts.exportFormats || ['Pdf', 'Html', 'Xlsx', 'Docx', 'Csv', 'Rtf', 'Text']).map(function (f) { return [f, EXPORT_LABELS[f] || f]; });
        }, exportReport, canExport),
        el('div', { class: 'cfx-grow' }),
        chipEl
      ]);
      setKids(formatRow, [
        sizeInput,
        textTool('B', 'Bold', function () { toggle('bold'); }, isTextItem, function () { const i = selItem(); return !!i && !!i.bold; }, { fontWeight: '700' }),
        textTool('I', 'Italic', function () { toggle('italic'); }, isTextItem, function () { const i = selItem(); return !!i && !!i.italic; }, { fontStyle: 'italic' }),
        textTool('U', 'Underline', function () { toggle('underline'); }, isTextItem, function () { const i = selItem(); return !!i && !!i.underline; }, { textDecoration: 'underline' }),
        sep(),
        tool('Align left', 'Align text left', setAlign('Left'), isTextItem, alignIs('Left')),
        tool('Align center', 'Align text center', setAlign('Center'), isTextItem, alignIs('Center')),
        tool('Align right', 'Align text right', setAlign('Right'), isTextItem, alignIs('Right')),
        sep(),
        tool('Bring to front', 'Bring to front', function () { reorder(true); }, hasItem),
        tool('Send to back', 'Send to back', function () { reorder(false); }, hasItem),
        sep(),
        tool('Snap to grid', 'Snap to grid (hold Alt to move freely)', function () { state.snap = !state.snap; renderAll(); }, null, function () { return state.snap; }),
        menuButton('Arrange', function () { return ARRANGE; }, arrange, multi),
        sep(),
        paperSelect, orientationSelect,
        el('div', { class: 'cfx-grow' }),
        opts.themeToggle === false ? null : el('button', { class: 'cfx-btn', text: 'Light / Dark', on: { click: function () { setTheme(state.theme === 'dark' ? 'light' : 'dark'); } } })
      ]);
    }

    function renderToolbar() {
      buttons.forEach(function (b) {
        if (b.enabled) b.node.disabled = !b.enabled();
        if (b.pressed) { b.node.classList.toggle('cfx-on', !!b.pressed()); if (b.node.hasAttribute('aria-pressed')) b.node.setAttribute('aria-pressed', String(!!b.pressed())); }
      });
      const item = selItem();
      sizeInput.disabled = !isTextItem();
      sizeInput.value = item && isTextItem() ? num(item, 'fontSize', 9) : '';
      paperSelect.value = paperName(state.root);
      orientationSelect.value = obj(state.root.page) && state.root.page.orientation === 'Landscape' ? 'Landscape' : 'Portrait';
      titleEl.textContent = (state.root.name || T('Report')) + '.cfxreport';
      chipEl.textContent = state.status ? T(state.status) : state.root.dataSource ? T('Data source: ') + state.root.dataSource : T('No data source');
    }

    // ---- araç kutusu

    function buildToolbox() {
      setKids(toolList, TOOLS.map(function (t) {
        return el('button', { class: 'cfx-tool', title: 'Click to add to the selected band, or drag onto a band', data: { type: t[0] } }, [
          el('span', { icon: t[2], style: { display: 'flex' } }), t[1],
        ]);
      }));
    }
    const groupField = el('input', { class: 'cfx-field', type: 'text', placeholder: 'Field to group by', 'aria-label': 'Field to group by', list: 'cfx-group-fields' });
    groupField.addEventListener('keydown', function (e) { if (e.key === 'Enter') addGroup(groupField.value, state.groupPos); e.stopPropagation(); });

    /** Eklenebilecek bantlar: eksik sabit bantlar, grupların eksik başlık / altlıkları, seçili bandın alt bandı. */
    function addableBands() {
      const out = FIXED_BANDS.filter(function (b) { return !obj(state.root[b[0]]); }).map(function (b) {
        return { label: b[1], run: function () { addFixedBand(b[0]); } };
      });
      arr(state.root.groups).forEach(function (group, index) {
        if (!obj(group)) return;
        ['header', 'footer'].forEach(function (part) {
          if (!obj(group[part])) out.push({ label: F(part === 'header' ? 'Group Header: {0}' : 'Group Footer: {0}', group.expression || '?'), run: function () { addGroupPart(index, part); } });
        });
      });
      const band = selBand();
      if (band && band.slot.indexOf('.subBands[') < 0) out.push({ label: 'Sub-band of ' + band.label, run: function () { addSubBand(band.slot); } });
      return out;
    }

    function renderBandTools() {
      const options = addableBands();
      const picker = el('select', { class: 'cfx-field', 'aria-label': 'Band to add' }, options.map(function (o, i) { return el('option', { value: String(i), text: o.label }); }));
      const selected = selectedGroup(), groups = arr(state.root.groups);
      if (selected < 0 && (state.groupPos === 'before' || state.groupPos === 'after')) state.groupPos = 'inner';
      const positions = [['inner', 'Innermost'], ['outer', 'Outermost']].concat(selected >= 0 ? [['before', 'Outside selected'], ['after', 'Inside selected']] : []);
      const where = el('select', { class: 'cfx-field', 'aria-label': 'Where to add the group', on: { change: function () { state.groupPos = where.value; } } }, positions.map(function (p) {
        return el('option', { value: p[0], text: p[1], selected: state.groupPos === p[0] });
      }));
      const source = state.sources.find(function (x) { return x.name === state.root.dataSource; }) || state.sources[0];
      const fields = el('datalist', { id: 'cfx-group-fields' }, arr(source && source.fields).map(function (f) { return el('option', { value: f.name }); }));
      setKids(bandTools, [
        el('div', { class: 'cfx-inline' }, [picker, el('button', { class: 'cfx-btn', text: 'Add', disabled: !options.length, on: { click: function () { const o = options[Number(picker.value)]; if (o) o.run(); } } })]),
        groupField, fields,
        el('div', { class: 'cfx-inline' }, [where, el('button', { class: 'cfx-btn', text: 'Group', on: { click: function () { addGroup(groupField.value, where.value); } } })]),
        selected < 0 ? null : el('div', { class: 'cfx-inline' }, [
          el('button', { class: 'cfx-btn', text: 'Move out', title: 'Move the selected group one level outward', disabled: selected === 0, on: { click: function () { moveGroup(selected, -1); } } }),
          el('button', { class: 'cfx-btn', text: 'Move in', title: 'Move the selected group one level inward', disabled: selected >= groups.length - 1, on: { click: function () { moveGroup(selected, 1); } } }),
        ]),
      ]);
    }

    // ---- bant etiketinde sağ tık menüsü

    function closeContext() { contextMenu.hidden = true; }
    function openContext(x, y, slot) {
      const band = findBand(slot);
      if (!band) return;
      state.sel = { slot: slot };
      renderAll();
      const group = groupIndexOf(slot), groups = arr(state.root.groups);
      const items = [];
      function item(label, run, disabled) { items.push(el('button', { class: 'cfx-tool', text: label, disabled: !!disabled, on: { click: function () { closeContext(); run(); } } })); }
      function newGroup(position) { return function () { state.groupPos = position; renderBandTools(); groupField.focus(); }; }
      if (group >= 0) {
        item('New group outside this one\u2026', newGroup('before'));
        item('New group inside this one\u2026', newGroup('after'));
        item('Move group outward', function () { moveGroup(group, -1); }, group === 0);
        item('Move group inward', function () { moveGroup(group, 1); }, group >= groups.length - 1);
        item('Remove group', function () { removeGroup(group); });
      } else {
        item('New group (outermost)\u2026', newGroup('outer'));
        item('New group (innermost)\u2026', newGroup('inner'));
      }
      addableBands().forEach(function (o) { item('Add ' + o.label, o.run); });
      if (removableBand(slot)) item('Remove this band', function () { removeBand(slot); });
      setKids(contextMenu, items);
      contextMenu.hidden = false;
      const box = rootEl.getBoundingClientRect();
      contextMenu.style.left = Math.min(x - box.left, box.width - 240) + 'px';
      contextMenu.style.top = Math.min(y - box.top, box.height - contextMenu.offsetHeight - 8) + 'px';
    }

    // ---- tuval

    function place(node, item) {
      const type = item.type || 'text';
      const height = px(num(item, 'height', 0));
      node.style.left = px(num(item, 'x')) + 'px';
      node.style.top = px(num(item, 'y')) + 'px';
      node.style.width = Math.max(px(num(item, 'width', 10)), 2) + 'px';
      node.style.height = (LINE_TYPES.indexOf(type) >= 0 && height < 2 ? 1 : Math.max(height, 2)) + 'px';
    }

    function fontPx(item, fallback) { return Math.max(6, Math.round(num(item, 'fontSize', fallback || 9) * state.zoom * 96 / 72)); }

    function tableEl(item) {
      const columns = arr(item.columns).filter(function (c) { return typeof c === 'number'; });
      const widths = columns.length ? columns : [num(item, 'width', 60)];
      const total = widths.reduce(function (a, b) { return a + b; }, 0) || 1;
      const scale = Math.min(1, num(item, 'width', 60) / total);
      return el('div', { class: 'cfx-table' }, arr(item.rows).map(function (row) {
        if (!obj(row)) return null;
        let column = 0;
        const rowEl = el('div', { class: 'cfx-tr' + (row.header ? ' cfx-th' : ''), style: { height: px(num(row, 'height', 6)) + 'px', background: row.background || '' } });
        arr(row.cells).forEach(function (cell) {
          if (!obj(cell) || column >= widths.length) return;
          const span = clamp(Math.floor(num(cell, 'colSpan', 1)), 1, widths.length - column);
          let width = 0;
          for (let i = 0; i < span; i++) width += widths[column + i];
          column += span;
          rowEl.appendChild(el('div', { class: 'cfx-td', raw: cell.text || '', style: { width: px(width * scale) + 'px', fontWeight: cell.bold ? '700' : '', background: cell.background || '', color: cell.color || '' } }));
        });
        return rowEl;
      }));
    }

    function itemEl(item, index, selected) {
      const type = item.type || 'text';
      const node = el('div', { class: 'cfx-it', data: { index: String(index) } });
      place(node, item);
      if (LINE_TYPES.indexOf(type) >= 0) {
        node.classList.add('cfx-line');
        if (type === 'pagebreak') node.style.background = 'repeating-linear-gradient(90deg,#2563eb 0 6px,transparent 6px 10px)';
        else if (item.color) node.style.background = item.color;
      } else if (TEXT_TYPES.indexOf(type) >= 0) {
        const text = type === 'pageinfo' ? '[' + (item.kind || 'Page') + ']' : (type === 'checkbox' ? '☐ ' : '') + (item.text || '');
        node.appendChild(el('span', { raw: text }));
        if (item.wordWrap === false) node.classList.add('cfx-nowrap');
        node.style.fontSize = fontPx(item) + 'px';
        if (item.fontFamily) node.style.fontFamily = '"' + String(item.fontFamily).replace(/"/g, '') + '", Inter, Arial, sans-serif';
        if (item.bold) node.style.fontWeight = '700';
        if (item.italic) node.style.fontStyle = 'italic';
        node.style.textDecoration = [item.underline ? 'underline' : '', item.strikeout ? 'line-through' : ''].join(' ').trim();
        if (item.color) node.style.color = item.color;
        if (item.background) node.style.background = item.background;
        node.style.justifyContent = item.align === 'Center' ? 'center' : item.align === 'Right' ? 'flex-end' : 'flex-start';
        node.style.textAlign = item.align === 'Center' ? 'center' : item.align === 'Right' ? 'right' : 'left';
        node.style.alignItems = item.verticalAlign === 'Middle' ? 'center' : item.verticalAlign === 'Bottom' ? 'flex-end' : 'flex-start';
      } else if (type === 'table') {
        node.style.fontSize = fontPx(item) + 'px';
        node.appendChild(tableEl(item));
      } else if (BOX_TYPES.indexOf(type) >= 0) {
        node.classList.add('cfx-box');
        if (item.background) node.style.background = item.background;
        if (item.borderColor) node.style.borderColor = item.borderColor;
        if (type === 'shape' && item.kind === 'Ellipse') node.style.borderRadius = '50%';
      } else {
        const known = TOOL_BY_TYPE[type];
        node.classList.add('cfx-ph');
        node.appendChild(el('span', { icon: known ? known[2] : 'Panel', iconSize: 18, style: { display: 'flex' } }));
        node.appendChild(el('span', { text: typeLabel(item) + (item.reportName ? ': ' + item.reportName : item.kind ? ': ' + item.kind : '') }));
      }
      if (selected) {
        node.classList.add('cfx-selected');
        const dirs = LINE_TYPES.indexOf(type) >= 0 ? ['w', 'e'] : ['nw', 'n', 'ne', 'e', 'se', 's', 'sw', 'w'];
        dirs.forEach(function (dir) {
          const style = { cursor: (dir === 'n' || dir === 's' ? 'ns' : dir === 'e' || dir === 'w' ? 'ew' : dir === 'nw' || dir === 'se' ? 'nwse' : 'nesw') + '-resize' };
          style.left = dir.indexOf('w') >= 0 ? '-5px' : dir.indexOf('e') >= 0 ? 'calc(100% - 3px)' : 'calc(50% - 4px)';
          style.top = dir.indexOf('n') >= 0 ? '-5px' : dir.indexOf('s') >= 0 ? 'calc(100% - 3px)' : 'calc(50% - 4px)';
          node.appendChild(el('span', { class: 'cfx-h', style: style, data: { dir: dir } }));
        });
      }
      return node;
    }

    function renderCanvas() {
      const width = contentWidth(state.root);
      const scale = el('div', { class: 'cfx-ruler-scale', style: { width: px(width) + 'px' } });
      for (let mm = 0; mm < width; mm += 20) scale.appendChild(el('span', { text: String(mm), style: { left: px(mm) + 'px' } }));
      const page = obj(state.root.page) || {};
      const size = paper(state.root);
      const corner = el('button', {
        class: 'cfx-ruler-corner', type: 'button', title: F('Page setup: paper, size, orientation, margins ({0} \u00d7 {1} mm)', round3(size[0]), page.rollPaper ? T('roll') : round3(size[1])),
        raw: T(paperName(state.root)) + (page.rollPaper ? ' · ' + T('roll') : ' · mm') + ' \u25be', on: { click: openPageSetup },
      });
      const rows = [el('div', { class: 'cfx-ruler' }, [corner, scale])];
      Object.keys(bodyBySlot).forEach(function (k) { delete bodyBySlot[k]; });
      const grid = px(5);
      bands().forEach(function (entry) {
        const selectedBand = !!state.sel && state.sel.slot === entry.slot;
        const body = el('div', { class: 'cfx-body', style: { width: px(width) + 'px', height: Math.max(px(num(entry.band, 'height', 0)), 6) + 'px', backgroundSize: grid + 'px ' + grid + 'px' } });
        if (entry.band.background) body.style.backgroundColor = entry.band.background;
        arr(entry.band.items).forEach(function (item, index) {
          if (!obj(item)) return;
          const node = itemEl(item, index, selectedBand && state.sel.index === index);
          if (selectedBand && arr(state.sel.more).indexOf(index) >= 0) node.classList.add('cfx-multi');
          body.appendChild(node);
        });
        body.appendChild(el('div', { class: 'cfx-grip', title: 'Drag to change the band height' }));
        bodyBySlot[entry.slot] = body;
        rows.push(el('div', { class: 'cfx-band cfx-kind-' + entry.kind + (selectedBand && state.sel.index === undefined ? ' cfx-sel' : ''), data: { slot: entry.slot } }, [
          el('div', { class: 'cfx-tag', text: entry.label, title: entry.label }), body,
        ]));
      });
      pageEl.style.width = (px(width) + TAG_WIDTH + 2) + 'px';
      setKids(pageEl, rows);
    }

    // ---- sürükleme: taşıma, boyutlandırma, bant yüksekliği, araç kutusundan bırakma

    function bodyAt(x, y) {
      const hit = document.elementsFromPoint(x, y).find(function (n) { return n.classList && n.classList.contains('cfx-body'); });
      if (!hit) return null;
      const slot = Object.keys(bodyBySlot).find(function (k) { return bodyBySlot[k] === hit; });
      return slot ? { slot: slot, node: hit } : null;
    }
    function markDrop(target) {
      Object.keys(bodyBySlot).forEach(function (k) { bodyBySlot[k].classList.toggle('cfx-drop', !!target && target.slot === k); });
    }
    function selectedNode() {
      const body = state.sel && bodyBySlot[state.sel.slot];
      return body && state.sel.index !== undefined ? body.querySelector('.cfx-it[data-index="' + state.sel.index + '"]') : null;
    }

    pageEl.addEventListener('pointerdown', function (e) {
      if (e.button !== 0) return;
      const row = e.target.closest('.cfx-band');
      if (!row) return;
      const slot = row.dataset.slot;
      const handle = e.target.closest('.cfx-h'), grip = e.target.closest('.cfx-grip'), itemNode = e.target.closest('.cfx-it');
      const band = findBand(slot);
      if (!band) return;
      rootEl.focus({ preventScroll: true });
      e.preventDefault();
      if (grip) {
        state.sel = { slot: slot };
        renderAll();
        drag = { mode: 'band', slot: slot, sy: e.clientY, original: num(band.band, 'height', 0), before: JSON.stringify(state.root) };
        return;
      }
      if (itemNode && itemNode.parentElement === bodyBySlot[slot]) {
        const index = Number(itemNode.dataset.index);
        const item = itemsOf(band.band)[index];
        if (!item) return;
        const sameBand = !!state.sel && state.sel.slot === slot && state.sel.index !== undefined;
        if ((e.shiftKey || e.metaKey || e.ctrlKey) && sameBand && !handle) {
          // Shift / Cmd + tık: öğeyi seçime ekler ya da seçimden çıkarır (aynı bantta).
          const more = arr(state.sel.more).slice(), at = more.indexOf(index);
          if (index === state.sel.index) { if (more.length) state.sel = { slot: slot, index: more[0], more: more.slice(1) }; }
          else if (at >= 0) { more.splice(at, 1); state.sel = { slot: slot, index: state.sel.index, more: more }; }
          else state.sel = { slot: slot, index: state.sel.index, more: more.concat([index]) };
          renderAll();
          return;
        }
        const member = sameBand && selIndexes().indexOf(index) >= 0;
        if (!member) { state.sel = { slot: slot, index: index }; renderAll(); }
        if (member && multi() && !handle) {
          // Seçili grubun bir üyesinden tutuldu: hepsi birlikte taşınır.
          drag = { mode: 'group', slot: slot, sx: e.clientX, sy: e.clientY, before: JSON.stringify(state.root),
            originals: selIndexes().map(function (i) { const it = itemsOf(band.band)[i]; return { index: i, x: num(it, 'x'), y: num(it, 'y'), w: num(it, 'width', 10) }; }) };
          return;
        }
        const box = selectedNode().getBoundingClientRect();
        drag = {
          mode: handle ? 'resize' : 'move', dir: handle ? handle.dataset.dir : null, slot: slot, index: index, sx: e.clientX, sy: e.clientY,
          original: { x: num(item, 'x'), y: num(item, 'y'), w: num(item, 'width', 10), h: num(item, 'height', 0) },
          grabY: e.clientY - box.top, before: JSON.stringify(state.root),
        };
        return;
      }
      const onBody = e.target.closest('.cfx-body') === bodyBySlot[slot]; // seçim tuvali yeniden kurar: önce bakılır
      select({ slot: slot });
      // Bandın boş yerinden sürükleme: lastik bantla seçim.
      if (onBody) drag = { mode: 'lasso', slot: slot, sx: e.clientX, sy: e.clientY };
    });
    pageEl.addEventListener('contextmenu', function (e) {
      const row = e.target.closest('.cfx-band');
      if (!row) return;
      e.preventDefault();
      openContext(e.clientX, e.clientY, row.dataset.slot);
    });
    document.addEventListener('pointerdown', function (e) { if (!contextMenu.hidden && !contextMenu.contains(e.target)) closeContext(); });

    // Cmd / Ctrl + tekerlek (ve dokunmatik yüzeyde iki parmakla kıstırma): yakınlaştırma.
    deskEl.addEventListener('wheel', function (e) {
      if (!e.ctrlKey && !e.metaKey) return;
      e.preventDefault();
      const before = state.zoom;
      const next = clamp(Math.round((before + (e.deltaY < 0 ? 0.1 : -0.1)) * 20) / 20, 0.5, 4);
      if (next === before) return;
      // İmlecin altındaki nokta yerinde kalsın.
      const box = deskEl.getBoundingClientRect();
      const px0 = e.clientX - box.left + deskEl.scrollLeft, py0 = e.clientY - box.top + deskEl.scrollTop;
      setZoom(next);
      deskEl.scrollLeft = px0 * next / before - (e.clientX - box.left);
      deskEl.scrollTop = py0 * next / before - (e.clientY - box.top);
    }, { passive: false });

    deskEl.addEventListener('pointerdown', function (e) { if (e.target === deskEl) { rootEl.focus({ preventScroll: true }); select(null); } });

    toolList.addEventListener('pointerdown', function (e) {
      const button = e.target.closest('.cfx-tool');
      if (!button || e.button !== 0) return;
      const type = button.dataset.type;
      drag = { mode: 'place', type: type, label: TOOL_BY_TYPE[type][1], source: button, sx: e.clientX, sy: e.clientY, make: function () { return null; } };
    });

    window.addEventListener('pointermove', function (e) {
      if (!drag) return;
      if (drag.mode === 'place') {
        if (Math.abs(e.clientX - drag.sx) + Math.abs(e.clientY - drag.sy) > 4) { drag.moved = true; moveGhost(e, drag.label); }
        markDrop(bodyAt(e.clientX, e.clientY));
        return;
      }
      if (drag.mode === 'lasso') {
        if (Math.abs(e.clientX - drag.sx) + Math.abs(e.clientY - drag.sy) < 4 && !drag.moved) return;
        drag.moved = true;
        const body = bodyBySlot[drag.slot], box = body.getBoundingClientRect();
        const x1 = clamp(Math.min(drag.sx, e.clientX) - box.left, 0, box.width), x2 = clamp(Math.max(drag.sx, e.clientX) - box.left, 0, box.width);
        const y1 = clamp(Math.min(drag.sy, e.clientY) - box.top, 0, box.height), y2 = clamp(Math.max(drag.sy, e.clientY) - box.top, 0, box.height);
        if (lasso.parentElement !== body) body.appendChild(lasso);
        Object.assign(lasso.style, { left: x1 + 'px', top: y1 + 'px', width: (x2 - x1) + 'px', height: (y2 - y1) + 'px' });
        drag.rect = [toMm(x1), toMm(y1), toMm(x2), toMm(y2)];
        return;
      }
      const dx = toMm(e.clientX - drag.sx), dy = toMm(e.clientY - drag.sy);
      const band = findBand(drag.slot);
      if (!band) return;
      if (Math.abs(e.clientX - (drag.sx || e.clientX)) + Math.abs(e.clientY - drag.sy) > 2) drag.moved = true;
      if (!drag.moved) return;
      if (drag.mode === 'band') {
        band.band.height = Math.max(0, snapMm(drag.original + dy, e.altKey));
        bodyBySlot[drag.slot].style.height = Math.max(px(band.band.height), 6) + 'px';
        return;
      }
      if (drag.mode === 'group') {
        // Grup birlikte kayar: hiçbiri sayfanın dışına çıkmayacak kadar.
        const limit = contentWidth(state.root);
        let gx = snapMm(dx, e.altKey), gy = snapMm(dy, e.altKey);
        drag.originals.forEach(function (o) { gx = clamp(gx, -o.x, Math.max(-o.x, limit - o.w - o.x)); gy = Math.max(gy, -o.y); });
        drag.originals.forEach(function (o) {
          const it = itemsOf(band.band)[o.index], itNode = bodyBySlot[drag.slot].querySelector('.cfx-it[data-index="' + o.index + '"]');
          if (!it) return;
          it.x = round3(o.x + gx); it.y = round3(o.y + gy);
          if (itNode) place(itNode, it);
        });
        renderStatus();
        return;
      }
      const item = itemsOf(band.band)[drag.index];
      const node = selectedNode();
      if (!item || !node) return;
      const o = drag.original, width = contentWidth(state.root), isLine = LINE_TYPES.indexOf(item.type || 'text') >= 0;
      if (drag.mode === 'move') {
        item.x = clamp(snapMm(o.x + dx, e.altKey), 0, Math.max(0, width - o.w));
        item.y = Math.max(0, snapMm(o.y + dy, e.altKey));
        const target = bodyAt(e.clientX, e.clientY);
        markDrop(target && target.slot !== drag.slot ? target : null);
      } else {
        const dir = drag.dir, minH = isLine ? 0 : 1;
        if (dir.indexOf('e') >= 0) item.width = clamp(snapMm(o.w + dx, e.altKey), 1, Math.max(1, width - o.x));
        if (dir.indexOf('s') >= 0) item.height = Math.max(minH, snapMm(o.h + dy, e.altKey));
        if (dir.indexOf('w') >= 0) {
          const x = clamp(snapMm(o.x + dx, e.altKey), 0, o.x + o.w - 1);
          item.x = x; item.width = round3(o.x + o.w - x);
        }
        if (dir.indexOf('n') >= 0) {
          const y = clamp(snapMm(o.y + dy, e.altKey), 0, o.y + o.h - minH);
          item.y = y; item.height = round3(o.y + o.h - y);
        }
      }
      place(node, item);
      renderStatus();
    });

    window.addEventListener('pointerup', function (e) {
      if (!drag) return;
      const d = drag;
      drag = null;
      markDrop(null);
      if (d.mode === 'place') {
        ghost.hidden = true;
        const target = bodyAt(e.clientX, e.clientY);
        if (target) {
          const box = target.node.getBoundingClientRect();
          addItem(d.type, target.slot, snapMm(toMm(e.clientX - box.left), e.altKey), snapMm(toMm(e.clientY - box.top), e.altKey), d.make(target.slot));
        } else if (!d.moved && e.target.closest && e.target.closest('button') === d.source) {
          const slot = currentSlot();
          if (slot) addItem(d.type, slot, 2, 1, d.make(slot));
        }
        return;
      }
      if (d.mode === 'lasso') {
        lasso.remove();
        const band = findBand(d.slot);
        if (!d.moved || !d.rect || !band) return;
        const hit = [];
        itemsOf(band.band).forEach(function (item, index) {
          if (!obj(item)) return;
          const x = num(item, 'x'), y = num(item, 'y');
          if (x < d.rect[2] && x + num(item, 'width', 0) > d.rect[0] && y < d.rect[3] && y + Math.max(num(item, 'height', 0), 0.5) > d.rect[1]) hit.push(index);
        });
        if (hit.length) { state.sel = { slot: d.slot, index: hit[0], more: hit.slice(1) }; renderAll(); }
        return;
      }
      if (!d.moved) return;
      if (d.mode === 'move') {
        // Başka bir bandın üzerine bırakıldıysa öğe o banda taşınır.
        const target = bodyAt(e.clientX, e.clientY);
        const from = findBand(d.slot), to = target && findBand(target.slot);
        if (to && from && target.slot !== d.slot) {
          const item = itemsOf(from.band).splice(d.index, 1)[0];
          const top = target.node.getBoundingClientRect().top;
          item.y = Math.max(0, snapMm(toMm(e.clientY - d.grabY - top), e.altKey));
          itemsOf(to.band).push(item);
          state.sel = { slot: target.slot, index: itemsOf(to.band).length - 1 };
        }
      }
      state.undo.push(d.before);
      state.redo = [];
      renderAll();
      emit();
    });

    // ---- klavye

    rootEl.addEventListener('keydown', function (e) {
      const tag = e.target.tagName;
      if (tag === 'INPUT' || tag === 'SELECT' || tag === 'TEXTAREA') return;
      const mod = e.metaKey || e.ctrlKey, key = e.key.toLowerCase();
      if (expr.open) { if (key === 'escape') { closeExpr(); e.preventDefault(); } return; }
      if (dlg.open) { if (key === 'escape') { closeDialog(); e.preventDefault(); } return; }
      if (state.view !== 'design') {
        // Önizlemede tuval görünmez: düzenleme kısayolları çalışmaz.
        if (mod && key === 's') { save(); e.preventDefault(); } else if (key === 'escape') { setView('design'); e.preventDefault(); }
        return;
      }
      let handled = true;
      if (mod && key === 'z') { if (e.shiftKey) restore(state.redo, state.undo); else restore(state.undo, state.redo); }
      else if (mod && key === 'y') restore(state.redo, state.undo);
      else if (mod && key === 'c') copySelected();
      else if (mod && key === 'x') { copySelected(); removeSelected(); }
      else if (mod && key === 'v') paste();
      else if (mod && key === 'd') { copySelected(); paste(); }
      else if (mod && key === 's') save();
      else if (mod && (key === '=' || key === '+')) setZoom(state.zoom + 0.25);
      else if (mod && key === '-') setZoom(state.zoom - 0.25);
      else if (mod && key === '0') setZoom(1);
      else if (mod && key === 'a') selectAllInBand();
      else if (key === 'delete' || key === 'backspace') removeSelected();
      else if (key === 'escape') { closeContext(); if (wizard.open) closeWizard(); else select(null); }
      else if (key.indexOf('arrow') === 0 && selItem()) {
        const moving = selItems(), amount = (e.shiftKey ? 5 : 1) * state.step, width = contentWidth(state.root);
        mutate(function () {
          moving.forEach(function (item) {
            if (key === 'arrowleft') item.x = round3(Math.max(0, num(item, 'x') - amount));
            if (key === 'arrowright') item.x = round3(Math.min(Math.max(0, width - num(item, 'width', 10)), num(item, 'x') + amount));
            if (key === 'arrowup') item.y = round3(Math.max(0, num(item, 'y') - amount));
            if (key === 'arrowdown') item.y = round3(num(item, 'y') + amount);
          });
        });
      } else handled = false;
      if (handled) e.preventDefault();
    });

    function typing() { const a = document.activeElement; return state.view !== 'design' || (!!a && (a.tagName === 'INPUT' || a.tagName === 'SELECT' || a.tagName === 'TEXTAREA')); }
    // IDE içinde Kes / Kopyala / Yapıştır kısayolları tuş olarak değil pano olayı olarak gelir.
    document.addEventListener('copy', function (e) { if (!typing() && selItem()) { copySelected(); e.preventDefault(); } });
    document.addEventListener('cut', function (e) { if (!typing() && selItem()) { copySelected(); removeSelected(); e.preventDefault(); } });
    document.addEventListener('paste', function (e) { if (!typing() && state.clip) { paste(); e.preventDefault(); } });

    /** Geri al / yinele: yazı alanındayken alanın kendi geçmişi, değilse tasarımcının geçmişi. */
    function undoOrRedo(redo) {
      if (state.view !== 'design') return;
      if (typing()) { document.execCommand(redo ? 'redo' : 'undo'); return; }
      if (redo) restore(state.redo, state.undo); else restore(state.undo, state.redo);
    }

    // ---- rapor sihirbazı: otomatik düzen (ev sahibi üretir: canfxgen report auto) ya da hazır şablon (yuvalar alanlara eşlenir)

    const wizard = {
      open: false, mode: opts.onAuto ? 'auto' : 'template', source: null, title: '', fields: [], checked: {}, groups: {}, totals: true, orientation: 'auto',
      busy: false, note: '', pending: 0, templates: null, template: null, mapping: {}, loading: false,
    };

    function localTemplates() { return (arr(state.templates).length ? state.templates : arr(window.CanFxTemplates)).filter(obj); }
    function canTemplates() { return localTemplates().length > 0 || !!(opts.client && opts.client.templates); }
    function canAuto() { return !!opts.onAuto && state.sources.length > 0; }
    function canWizard() { return state.sources.length > 0 && (!!opts.onAuto || canTemplates()); }
    function wizardSource() { return state.sources.find(function (x) { return x.name === wizard.source; }) || state.sources[0]; }
    function currentTemplate() { return arr(wizard.templates).find(function (t) { return t.name === wizard.template; }) || null; }

    /** Ev sahibinden algoritmanın önerisini ister (boş seçimle): sütun sırası, grup adayları. */
    function askSuggestion() {
      const source = wizardSource();
      if (!source) return;
      wizard.busy = true; wizard.note = '';
      wizard.pending = ++sequence;
      opts.onAuto({ id: wizard.pending, purpose: 'suggest', source: source.name, fields: [], groups: [], totals: true, orientation: 'auto', title: '' });
      renderWizard();
    }
    /** Şablonu seçer ve yuvalarını seçili kaynağın alanlarına otomatik eşler. */
    function pickTemplate(name) {
      const list = arr(wizard.templates);
      const template = list.find(function (t) { return t.name === name; }) || list[0] || null;
      wizard.template = template ? template.name : null;
      wizard.mapping = template ? suggestMapping(template, arr((wizardSource() || {}).fields)).mapping : {};
      renderWizard();
    }
    function enterTemplates() {
      wizard.busy = false;
      if (!wizard.templates || !wizard.templates.length) {
        const local = localTemplates();
        if (local.length) wizard.templates = local;
        else if (opts.client && opts.client.templates && !wizard.loading) {
          wizard.loading = true;
          opts.client.templates().then(function (list) { wizard.templates = arr(list); }).catch(function (error) {
            wizard.templates = []; wizard.note = error && error.message ? error.message : String(error);
          }).then(function () { wizard.loading = false; if (wizard.open && wizard.mode === 'template') pickTemplate(wizard.template); });
        }
      }
      pickTemplate(wizard.template);
    }
    function setWizardMode(mode) {
      wizard.mode = mode === 'auto' && opts.onAuto ? 'auto' : 'template';
      wizard.note = '';
      if (wizard.mode === 'auto') askSuggestion(); else enterTemplates();
    }
    function openWizard() {
      if (!canWizard()) return;
      closeExpr(); closeDialog();
      wizard.open = true;
      wizard.source = (state.sources.find(function (x) { return x.name === state.root.dataSource; }) || state.sources[0]).name;
      wizard.title = state.root.title || state.root.name || '';
      wizard.groups = {};
      setWizardMode(wizard.mode);
    }
    function closeWizard() { if (!wizard.open) return; wizard.open = false; modal.hidden = true; }
    /** Sihirbazın ürettiği raporu açar: raporun adı korunur, yerleşim değişir (geri alınabilir). */
    function adoptReport(report) {
      mutate(function () {
        if (state.root.name) report.name = state.root.name;
        state.root = report;
        state.sel = null;
      });
      closeWizard();
    }
    function createFromWizard() {
      if (wizard.mode === 'template') { createFromTemplate(); return; }
      const fields = wizard.fields.filter(function (n) { return wizard.checked[n] && !wizard.groups[n]; });
      if (!fields.length) { wizard.note = 'Choose at least one column.'; renderWizard(); return; }
      wizard.busy = true; wizard.note = '';
      wizard.pending = ++sequence;
      opts.onAuto({
        id: wizard.pending, purpose: 'create', source: wizard.source, fields: fields, groups: wizard.fields.filter(function (n) { return wizard.groups[n]; }),
        totals: wizard.totals, orientation: wizard.orientation, title: wizard.title,
      });
      renderWizard();
    }
    function createFromTemplate() {
      const template = currentTemplate(), source = wizardSource();
      if (!template || !source) return;
      const missing = arr(template.slots).filter(function (s) { return !wizard.mapping[s.name]; });
      if (missing.length) { wizard.note = 'Choose a field for: ' + missing.map(function (s) { return s.caption || s.name; }).join(', '); renderWizard(); return; }
      const name = state.root.name || template.name;
      const label = 'Created from the template: ' + (template.title || template.name);
      if (obj(template.document)) {
        try { adoptReport(applyTemplate(template, source, wizard.mapping, name, wizard.title)); setStatus(label); }
        catch (error) { wizard.note = error.message; renderWizard(); }
        return;
      }
      if (!opts.client || !opts.client.applyTemplate) { wizard.note = 'This template has no layout.'; renderWizard(); return; }
      wizard.busy = true; wizard.note = '';
      renderWizard();
      opts.client.applyTemplate(template.name, { dataSource: source.name, name: name, title: wizard.title || null, mapping: wizard.mapping }).then(function (text) {
        wizard.busy = false;
        adoptReport(typeof text === 'string' ? JSON.parse(text) : text);
        setStatus(label);
      }).catch(function (error) {
        wizard.busy = false;
        wizard.note = (error && error.message ? error.message : String(error)) + (error && arr(error.errors).length ? ': ' + error.errors.join('; ') : '');
        renderWizard();
      });
    }
    /** Ev sahibinin yanıtı: { id, purpose, ok, error, layout, report }. */
    function autoResult(result) {
      if (!wizard.open || wizard.mode !== 'auto' || !result || result.id !== wizard.pending) return;
      wizard.busy = false;
      if (!result.ok) {
        // Ev sahibinin hatası uzun olabilir (komutun yardım metni): ilk satırı gösterilir.
        const first = String(result.error || '').split(/\r?\n|(?<=[.:]) (?=canfxgen )/)[0].trim();
        wizard.note = first ? F('{0} (Is canfxgen up to date?)', first.length > 220 ? first.slice(0, 220) + '\u2026' : first) : 'The report could not be generated.';
        renderWizard();
        return;
      }
      const layout = obj(result.layout) || {};
      if (result.purpose === 'suggest') {
        const suggested = arr(layout.columns).map(function (c) { return c.field; });
        const rest = arr(wizardSource().fields).map(function (f) { return f.name; }).filter(function (n) { return suggested.indexOf(n) < 0; });
        wizard.fields = suggested.concat(rest);
        wizard.checked = {};
        suggested.forEach(function (n) { wizard.checked[n] = true; });
        wizard.candidates = arr(layout.groupCandidates);
        wizard.note = arr(layout.skipped).length ? 'Did not fit on the page: ' + layout.skipped.join(', ') : '';
        renderWizard();
        return;
      }
      try {
        adoptReport(JSON.parse(result.report));
        setStatus(arr(layout.skipped).length ? 'Did not fit on the page: ' + layout.skipped.join(', ') : '');
      } catch (error) { wizard.note = 'The generated report could not be read: ' + error.message; renderWizard(); }
    }

    function wizardAutoBody(source) {
      const byName = {};
      arr(source && source.fields).forEach(function (f) { byName[f.name] = f; });
      function move(index, delta) {
        const target = index + delta;
        if (target < 0 || target >= wizard.fields.length) return;
        const moved = wizard.fields.splice(index, 1)[0];
        wizard.fields.splice(target, 0, moved);
        renderWizard();
      }
      const rows = wizard.fields.map(function (name, index) {
        const field = byName[name] || { name: name };
        const candidate = arr(wizard.candidates).indexOf(name) >= 0;
        return el('div', { class: 'cfx-wrow' }, [
          el('label', null, [el('input', { type: 'checkbox', checked: !!wizard.checked[name], on: { change: function (e) { wizard.checked[name] = e.target.checked; } } }), el('span', { raw: field.caption || name })]),
          el('span', { class: 'cfx-dim', text: field.type || '' }),
          el('label', { title: 'Group the rows by this field' }, [el('input', { type: 'checkbox', checked: !!wizard.groups[name], on: { change: function (e) { wizard.groups[name] = e.target.checked; } } }), el('span', { text: candidate ? 'Group (suggested)' : 'Group' })]),
          el('button', { class: 'cfx-tb', text: '↑', title: 'Move up', 'aria-label': F('Move {0} up', name), disabled: index === 0, on: { click: function () { move(index, -1); } } }),
          el('button', { class: 'cfx-tb', text: '↓', title: 'Move down', 'aria-label': F('Move {0} down', name), disabled: index === wizard.fields.length - 1, on: { click: function () { move(index, 1); } } }),
        ]);
      });
      return [
        el('div', { class: 'cfx-dn cfx-wlist' }, wizard.busy && !rows.length ? [el('div', { class: 'cfx-hint', text: 'Reading the fields…' })] : rows),
        el('label', { class: 'cfx-wcheck' }, [el('input', { type: 'checkbox', checked: wizard.totals, on: { change: function (e) { wizard.totals = e.target.checked; } } }), el('span', { text: 'Totals for numeric columns' })]),
      ];
    }

    function wizardTemplateBody(source) {
      const templates = arr(wizard.templates), template = currentTemplate();
      const list = [];
      let category = null;
      templates.slice().sort(function (a, b) { return String(a.category || '').localeCompare(String(b.category || '')) || String(a.title || a.name).localeCompare(String(b.title || b.name)); }).forEach(function (t) {
        if ((t.category || 'Other') !== category) { category = t.category || 'Other'; list.push(el('h3', { class: 'cfx-cat', text: category })); }
        list.push(el('button', { class: 'cfx-node' + (template && t.name === template.name ? ' cfx-on' : ''), text: t.title || t.name, title: t.description || '', data: { template: t.name }, on: { click: function () { wizard.note = ''; pickTemplate(t.name); } } }));
      });
      if (!list.length) list.push(el('div', { class: 'cfx-hint', text: wizard.loading ? 'Loading the templates…' : 'No templates are available.' }));
      const map = [];
      if (template) {
        map.push(el('div', { class: 'cfx-hint', text: template.description || '' }));
        arr(template.slots).forEach(function (slot) {
          const id = 'cfx-w-slot-' + slot.name;
          const fields = arr(source && source.fields).filter(function (f) { return slotFits(slot, f); });
          const select = el('select', { id: id, on: { change: function (e) { if (e.target.value) wizard.mapping[slot.name] = e.target.value; else delete wizard.mapping[slot.name]; renderWizard(); } } },
            [el('option', { value: '', text: fields.length ? '(choose a field)' : F('(no {0} field)', T(String(slot.type || ''))), selected: !wizard.mapping[slot.name] })].concat(fields.map(function (f) {
              return el('option', { value: f.name, raw: f.caption && f.caption !== f.name ? f.caption + ' (' + f.name + ')' : f.name, selected: wizard.mapping[slot.name] === f.name });
            })));
          map.push(el('div', { class: 'cfx-prow' }, [
            el('label', { htmlFor: id, class: wizard.mapping[slot.name] ? '' : 'cfx-error', text: slot.caption || slot.name, title: slot.description || slot.caption || slot.name }),
            el('div', null, [select]),
          ]));
        });
      }
      return [el('div', { class: 'cfx-tpl' }, [el('div', { class: 'cfx-dn cfx-tpl-list' }, list), el('div', { class: 'cfx-dn cfx-tpl-map' }, map)])];
    }

    function renderWizard() {
      if (!wizard.open) { if (!expr.open && !dlg.open) modal.hidden = true; return; }
      const source = wizardSource(), auto = wizard.mode === 'auto';
      const sourceSelect = el('select', { class: 'cfx-field', id: 'cfx-w-source', on: { change: function (e) {
        wizard.source = e.target.value; wizard.groups = {}; wizard.note = '';
        if (auto) askSuggestion(); else pickTemplate(wizard.template);
      } } }, state.sources.map(function (x) {
        return el('option', { value: x.name, raw: x.caption || x.name, selected: x.name === wizard.source });
      }));
      const form = [
        el('label', { htmlFor: 'cfx-w-source', text: 'Data source' }), sourceSelect,
        el('label', { htmlFor: 'cfx-w-title', text: 'Title' }),
        el('input', { class: 'cfx-field', id: 'cfx-w-title', type: 'text', value: wizard.title, on: { input: function (e) { wizard.title = e.target.value; } } }),
      ];
      if (auto) {
        form.push(el('label', { htmlFor: 'cfx-w-orient', text: 'Page' }));
        form.push(el('select', { class: 'cfx-field', id: 'cfx-w-orient', on: { change: function (e) { wizard.orientation = e.target.value; } } }, [['auto', 'Automatic'], ['portrait', 'Portrait'], ['landscape', 'Landscape']].map(function (o) {
          return el('option', { value: o[0], text: o[1], selected: wizard.orientation === o[0] });
        })));
      }
      const modes = opts.onAuto && canTemplates() ? el('div', { class: 'cfx-wtabs' }, [['auto', 'Automatic layout'], ['template', 'From a template']].map(function (m) {
        return el('button', { class: 'cfx-btn' + (wizard.mode === m[0] ? ' cfx-on' : ''), text: m[1], on: { click: function () { if (wizard.mode !== m[0]) setWizardMode(m[0]); } } });
      })) : null;
      const hint = auto
        ? 'Checked fields become columns, top to bottom = left to right. This replaces the current layout; you can undo it.'
        : 'Each slot of the template is filled with a field of the data source. This replaces the current layout; you can undo it.';
      // Liste yeniden kurulurken kaydırma konumu korunur (şablon seçmek ya da alan eşlemek listeyi başa atmasın).
      const scroll = ['.cfx-tpl-list', '.cfx-tpl-map', '.cfx-wlist'].map(function (q) { const node = modal.querySelector(q); return node ? node.scrollTop : 0; });
      const titleFocused = !!document.activeElement && document.activeElement.id === 'cfx-w-title';
      setKids(modal, [el('div', { class: 'cfx-up cfx-dialog' + (auto ? '' : ' cfx-dialog-wide'), role: 'dialog', 'aria-label': 'Report wizard' }, [
        el('h2', { class: 'cfx-bar', text: 'Report Wizard' }),
        modes,
        el('div', { class: 'cfx-wform' }, form),
      ].concat(auto ? wizardAutoBody(source) : wizardTemplateBody(source)).concat([
        el('div', { class: 'cfx-hint' + (wizard.note ? ' cfx-error' : ''), text: wizard.note || hint }),
        el('div', { class: 'cfx-wbuttons' }, [
          el('button', { class: 'cfx-btn', text: 'Cancel', on: { click: closeWizard } }),
          el('button', { class: 'cfx-btn cfx-on', text: wizard.busy ? 'Working…' : 'Create report', disabled: wizard.busy || (!auto && !currentTemplate()), on: { click: createFromWizard } }),
        ]),
      ]))]);
      modal.hidden = false;
      ['.cfx-tpl-list', '.cfx-tpl-map', '.cfx-wlist'].forEach(function (q, i) { const node = modal.querySelector(q); if (node) node.scrollTop = scroll[i]; });
      if (titleFocused) { const title = modal.querySelector('#cfx-w-title'); if (title) title.focus(); }
    }

    // ---- ifade düzenleyici: alan ve fonksiyon listesi, yazarken tamamlama, hızlı denetim

    const expr = { open: false, mode: 'text', commit: null, input: null, filter: '', loaded: false };

    function exprFields() {
      const source = state.sources.find(function (x) { return x.name === state.root.dataSource; }) || (state.sources.length === 1 ? state.sources[0] : null);
      return arr(source && source.fields);
    }
    function exprExtraNames() {
      const names = [];
      ['calculatedFields', 'variables'].forEach(function (key) { arr(state.root[key]).forEach(function (x) { if (obj(x) && x.name) names.push(String(x.name)); }); });
      return names;
    }
    function exprParameters() { return arr(state.root.parameters).map(function (p) { return obj(p) && p.name; }).filter(Boolean); }
    function closeExpr() { if (!expr.open) return; expr.open = false; expr.commit = null; expr.input = null; if (dlg.open) dlg.render(); else modal.hidden = true; }

    /** İmlecin solundaki yarım sözcük: alan ([ ile başlar) ya da fonksiyon adı. */
    function exprToken() {
      const t = expr.input, before = t.value.slice(0, t.selectionStart);
      let m = /\[([^\[\]{}]*)$/.exec(before);
      if (m) return { kind: 'field', text: m[1].toLowerCase(), start: before.length - m[0].length };
      if (expr.mode === 'text' && !inBraces(t.value, t.selectionStart)) return null;
      m = /([A-Za-z_][A-Za-z0-9_]*)$/.exec(before);
      if (m && m[1].length >= 2) return { kind: 'function', text: m[1].toLowerCase(), start: before.length - m[1].length };
      return null;
    }
    function exprReplace(start, text, back) {
      const t = expr.input;
      let end = t.selectionStart;
      if (text.charAt(text.length - 1) === ']' && t.value.charAt(end) === ']') end++;
      t.setRangeText(text, start, end, 'end');
      t.selectionStart = t.selectionEnd = t.selectionEnd - (back || 0);
      t.focus();
      exprChanged();
    }
    /** İmlece ekler; düz metindeyken (süslü parantez dışında) ifadeyi { } içine alır. */
    function exprInsert(code, back) {
      const t = expr.input;
      const wrap = expr.mode === 'text' && !inBraces(t.value, t.selectionStart);
      t.setRangeText(wrap ? '{' + code + '}' : code, t.selectionStart, t.selectionEnd, 'end');
      t.selectionStart = t.selectionEnd = t.selectionEnd - (back || 0) - (wrap ? 1 : 0);
      t.focus();
      exprChanged();
    }
    function exprSuggestions() {
      const token = exprToken();
      if (!token) return [];
      if (token.kind === 'field') {
        const fields = exprFields().filter(function (f) { return String(f.name).toLowerCase().indexOf(token.text) >= 0 || String(f.caption || '').toLowerCase().indexOf(token.text) >= 0; });
        fields.sort(function (a, b) { return (String(a.name).toLowerCase().indexOf(token.text) === 0 ? 0 : 1) - (String(b.name).toLowerCase().indexOf(token.text) === 0 ? 0 : 1); });
        return fields.slice(0, 8).map(function (f) { return { label: '[' + f.name + ']', run: function () { exprReplace(token.start, '[' + f.name + ']'); } }; });
      }
      return state.functions.filter(function (f) { return f.name.toLowerCase().indexOf(token.text) === 0; }).slice(0, 8).map(function (f) {
        return { label: f.name + '()', title: f.signature + (f.description ? ': ' + f.description : ''), run: function () {
          const t = expr.input, open = t.value.charAt(t.selectionStart) === '(';
          exprReplace(token.start, open ? f.name : f.name + '()', open ? 0 : 1);
        } };
      });
    }
    /** Hızlı denetim (asıl denetimi motor yapar): parantezler, tırnaklar, bilinmeyen alan ve fonksiyon adları. */
    function exprProblems(value) {
      const problems = [], known = {}, functions = {};
      const fields = exprFields();
      fields.forEach(function (f) { known[String(f.name).toLowerCase()] = true; });
      exprExtraNames().forEach(function (n) { known[n.toLowerCase()] = true; });
      state.functions.forEach(function (f) { functions[f.name.toLowerCase()] = true; });
      let parts = [value];
      if (expr.mode === 'text') {
        parts = [];
        let depth = 0, start = -1;
        for (let i = 0; i < value.length; i++) {
          if (value[i] === '{') { if (depth === 0) start = i + 1; depth++; }
          else if (value[i] === '}') {
            if (depth === 0) problems.push('Unexpected }');
            else if (--depth === 0) parts.push(value.slice(start, i));
          }
        }
        if (depth > 0) problems.push('Missing }');
      }
      parts.forEach(function (part) {
        let code = '', quoted = false;
        for (let i = 0; i < part.length; i++) {
          if (part[i] === '\'') quoted = !quoted;
          else if (!quoted) code += part[i];
        }
        if (quoted) problems.push('Missing closing quote (\')');
        [['(', ')'], ['[', ']']].forEach(function (pair) {
          let depth = 0, bad = false;
          for (let i = 0; i < code.length; i++) { if (code[i] === pair[0]) depth++; else if (code[i] === pair[1] && --depth < 0) bad = true; }
          if (bad || depth !== 0) problems.push('Unbalanced ' + pair[0] + ' ' + pair[1]);
        });
        if (fields.length) (code.match(/\[[^\[\]]+\]/g) || []).forEach(function (m) {
          if (!known[m.slice(1, -1).trim().toLowerCase()]) problems.push('Unknown field: ' + m);
        });
        const call = /([A-Za-z_][A-Za-z0-9_]*)\s*\(/g;
        let found;
        while ((found = call.exec(code))) {
          const name = found[1].toLowerCase();
          if (!functions[name] && ['and', 'or', 'not', 'in'].indexOf(name) < 0) problems.push('Unknown function: ' + found[1]);
        }
      });
      return problems.filter(function (p, i) { return problems.indexOf(p) === i; });
    }
    function exprChanged() {
      if (!expr.open) return;
      const value = expr.input.value, problems = exprProblems(value);
      setKids(expr.suggest, exprSuggestions().map(function (s, index) {
        return el('button', { class: 'cfx-btn cfx-chipbtn', text: s.label + (index === 0 ? '  ⇥' : ''), title: s.title || 'Press Tab to insert the first suggestion', on: { click: s.run } });
      }));
      expr.suggestions = exprSuggestions();
      const plain = expr.mode === 'text' && value.indexOf('{') < 0;
      expr.status.textContent = problems.length ? problems.map(T).join(' · ') : T(value === '' ? 'Empty' : plain ? 'Plain text. Put expressions in braces: {[field]}' : 'No problems found');
      expr.status.classList.toggle('cfx-error', problems.length > 0);
    }
    function exprLists() {
      const filter = expr.filter.toLowerCase();
      function hit(text) { return !filter || String(text || '').toLowerCase().indexOf(filter) >= 0; }
      const fields = [];
      exprFields().filter(function (f) { return hit(f.name) || hit(f.caption); }).forEach(function (f) {
        fields.push(el('button', { class: 'cfx-node', title: 'Insert [' + f.name + ']', on: { click: function () { exprInsert('[' + f.name + ']'); } } }, [
          el('span', { raw: f.caption && f.caption !== f.name ? f.caption + ' (' + f.name + ')' : f.name }), el('span', { class: 'cfx-grow' }), el('span', { class: 'cfx-dim', text: f.type || '' }),
        ]));
      });
      if (!fields.length) fields.push(el('div', { class: 'cfx-hint', text: exprFields().length ? 'No field matches.' : 'The report has no data source with known fields.' }));
      const parameters = exprParameters().filter(hit);
      if (parameters.length) {
        fields.push(el('h3', { class: 'cfx-cat', text: 'Parameters' }));
        parameters.forEach(function (p) { fields.push(el('button', { class: 'cfx-node', text: '?' + p, title: 'Insert ?' + p, on: { click: function () { exprInsert('?' + p); } } })); });
      }
      const functions = state.functions.filter(function (f) { return hit(f.name) || hit(f.description); }).map(function (f) {
        function show() { expr.help.textContent = f.signature + (f.description ? ': ' + T(f.description) : ''); }
        return el('button', { class: 'cfx-node', raw: f.signature, title: f.description || f.signature, on: { click: function () { show(); exprInsert(f.name + '()', 1); }, mouseenter: show, focus: show } });
      });
      if (!functions.length) functions.push(el('div', { class: 'cfx-hint', text: 'No function matches.' }));
      setKids(expr.fieldList, [el('h3', { class: 'cfx-cat', text: 'Fields' })].concat(fields));
      setKids(expr.functionList, [el('h3', { class: 'cfx-cat', text: 'Functions' })].concat(functions));
    }
    /** İfade penceresini açar. mode: 'text' (içinde {ifade} geçen metin) ya da 'expr' (yalın ifade). commit(değer) Tamam'da çağrılır. */
    function openExpr(options) {
      if (wizard.open) closeWizard();
      expr.open = true; expr.mode = options.mode === 'expr' ? 'expr' : 'text'; expr.commit = options.commit; expr.filter = '';
      if (!expr.loaded && opts.client && opts.client.functions) {
        expr.loaded = true;
        opts.client.functions().then(function (list) { state.functions = mergeFunctions(list); if (expr.open) { exprLists(); exprChanged(); } }).catch(function () { /* yerleşik liste kalır */ });
      }
      function accept() { const commit = expr.commit, value = expr.input.value; closeExpr(); if (commit) commit(value); renderSide(); }
      expr.input = el('textarea', { class: 'cfx-field cfx-expr-input', spellcheck: false, 'aria-label': 'Expression', value: options.value || '', on: {
        input: exprChanged, click: exprChanged, keyup: function (e) { if (e.key.indexOf('Arrow') === 0 || e.key === 'Home' || e.key === 'End') exprChanged(); },
        keydown: function (e) {
          if (e.key === 'Tab' && !e.shiftKey && arr(expr.suggestions).length) { e.preventDefault(); expr.suggestions[0].run(); }
          else if (e.key === 'Enter' && (e.metaKey || e.ctrlKey)) { e.preventDefault(); accept(); }
          else if (e.key === 'Escape') { e.preventDefault(); closeExpr(); }
          e.stopPropagation();
        },
      } });
      expr.suggest = el('div', { class: 'cfx-expr-suggest' });
      expr.fieldList = el('div', { class: 'cfx-dn' });
      expr.functionList = el('div', { class: 'cfx-dn' });
      expr.status = el('div', { class: 'cfx-expr-status', role: 'status' });
      expr.help = el('div', { class: 'cfx-hint', text: expr.mode === 'text'
        ? 'Text with expressions in braces, for example: Total: {Sum([amount]):N2}. Click a field or a function to insert it.'
        : 'A single expression, for example: [amount] > 1000. Click a field or a function to insert it.' });
      setKids(modal, [el('div', { class: 'cfx-up cfx-dialog cfx-dialog-wide', role: 'dialog', 'aria-label': 'Expression editor' }, [
        el('h2', { class: 'cfx-bar', raw: T('Expression Editor') + (options.title ? ': ' + T(options.title) : '') }),
        expr.input, expr.suggest,
        el('input', { class: 'cfx-field cfx-expr-filter', type: 'search', placeholder: 'Search fields and functions', 'aria-label': 'Search fields and functions',
          on: { input: function (e) { expr.filter = e.target.value; exprLists(); }, keydown: function (e) { if (e.key === 'Escape') closeExpr(); e.stopPropagation(); } } }),
        el('div', { class: 'cfx-expr-cols' }, [expr.fieldList, expr.functionList]),
        expr.help, expr.status,
        el('div', { class: 'cfx-wbuttons' }, [
          el('button', { class: 'cfx-btn', text: 'Cancel', on: { click: closeExpr } }),
          el('button', { class: 'cfx-btn cfx-on', text: 'OK', title: 'OK (Cmd/Ctrl + Enter)', on: { click: accept } }),
        ]),
      ])]);
      modal.hidden = false;
      exprLists();
      exprChanged();
      expr.input.focus();
      expr.input.selectionStart = expr.input.selectionEnd = expr.input.value.length;
    }

    // ---- pencereler: stiller, biçimlendirme kuralları, veri kaynağı, parametreler, filtre, tablo / grafik / matris

    const dlg = { open: false, render: null, data: {} };
    function closeDialog() { if (!dlg.open) return; dlg.open = false; dlg.render = null; modal.hidden = true; }
    function openDialog(render, data) {
      closeWizard(); closeExpr();
      dlg.open = true; dlg.data = data || {};
      dlg.render = function () {
        const body = modal.querySelector('.cfx-dbody'), top = body ? body.scrollTop : 0;
        render();
        modal.hidden = false;
        const next = modal.querySelector('.cfx-dbody');
        if (next) next.scrollTop = top;
      };
      dlg.render();
    }
    /** Pencere iskeleti. buttons verilmezse yalnızca Close. */
    function frame(title, body, buttons, wide) {
      setKids(modal, [el('div', { class: 'cfx-up cfx-dialog' + (wide === false ? '' : ' cfx-dialog-wide'), role: 'dialog', 'aria-label': title }, [
        el('h2', { class: 'cfx-bar', text: title }),
        el('div', { class: 'cfx-dbody' }, body),
        el('div', { class: 'cfx-wbuttons' }, (buttons || []).concat([el('button', { class: 'cfx-btn cfx-on', text: 'Close', on: { click: closeDialog } })])),
      ])]);
    }
    function isEmpty(v) { return v === null || v === undefined || v === ''; }
    /**
     * Nesnenin bir alanına bağlı denetim (değişiklik geri alınabilir; pencere yeniden kurulmaz, odak kaybolmaz).
     * o: { type: text | number | checkbox | select | color, options, label, placeholder, width, keep (boşsa da yaz), fx: 'expr' | 'text', after }
     */
    function bound(target, key, o) {
      const opt = o || {}, type = opt.type || 'text', value = target[key];
      function write(v) { mutate(function () { if (isEmpty(v) && !opt.keep) delete target[key]; else target[key] = v; }, true); if (opt.after) opt.after(); }
      const common = { class: type === 'checkbox' ? null : 'cfx-field', 'aria-label': opt.label, title: opt.label, placeholder: opt.placeholder, style: opt.width ? { width: opt.width } : null };
      if (type === 'checkbox') return el('input', Object.assign(common, { type: 'checkbox', checked: !!value, on: { change: function (e) { write(e.target.checked || (opt.keep ? false : null)); } } }));
      if (type === 'select') {
        const options = arr(opt.options).map(function (x) { return Array.isArray(x) ? x : [x, x === '' ? (opt.empty || '(none)') : String(x)]; });
        const current = isEmpty(value) ? '' : String(value);
        if (!options.some(function (x) { return String(x[0]) === current; })) options.push([current, current]);
        return el('select', Object.assign(common, { on: { change: function (e) { const v = e.target.value; write(opt.parse ? opt.parse(v) : v); } } }), options.map(function (x) {
          return el('option', { value: String(x[0]), text: x[1], selected: String(x[0]) === current });
        }));
      }
      if (type === 'number') return el('input', Object.assign(common, { type: 'number', step: 'any', value: typeof value === 'number' ? String(round3(value)) : '', on: { change: function (e) { const t = e.target.value.trim(); write(t === '' ? null : Number(t)); } } }));
      const input = el('input', Object.assign(common, { type: 'text', value: isEmpty(value) ? '' : String(value), on: { change: function (e) { write(opt.parse ? opt.parse(e.target.value) : e.target.value); } } }));
      if (type === 'color') {
        const hex = /^#[0-9a-f]{6}$/i.test(value || '') ? value : '#ffffff';
        return el('span', { class: 'cfx-pair' }, [el('input', { type: 'color', value: hex, 'aria-label': F('{0} picker', T(opt.label || 'Color')), on: { change: function (e) { input.value = e.target.value; write(e.target.value); } } }), input]);
      }
      if (!opt.fx) return input;
      return el('span', { class: 'cfx-pair' }, [input, el('button', { class: 'cfx-fx', text: 'ƒ', title: 'Expression editor', 'aria-label': F('Edit {0} in the expression editor', T(opt.label || 'value')), on: { click: function () {
        openExpr({ title: opt.label, mode: opt.fx, value: isEmpty(target[key]) ? '' : String(target[key]), commit: function (text) { write(text); } });
      } } })]);
    }
    function labeled(text, control) { return el('label', { class: 'cfx-lab' }, [el('span', { text: text }), control]); }
    function removeButton(label, run) { return el('button', { class: 'cfx-tb', text: '×', title: label, 'aria-label': label, on: { click: run } }); }
    function addButton(text, run) { return el('button', { class: 'cfx-btn', text: text, on: { click: run } }); }
    function change(fn) { mutate(fn, true); if (dlg.open) dlg.render(); }
    function uniqueName(base, taken) { let i = 1; while (taken.indexOf(base + i) >= 0) i++; return base + i; }
    function fieldOptions(extra) { return (extra || ['']).concat(exprFields().map(function (f) { return [f.name, f.caption && f.caption !== f.name ? f.caption + ' (' + f.name + ')' : f.name]; })); }

    const STYLE_DEFS = [
      ['fontFamily', 'Font', { }], ['fontSize', 'Font size', { type: 'number' }],
      ['bold', 'Bold', { type: 'select', options: [['', '(default)'], ['true', 'Yes'], ['false', 'No']], parse: function (v) { return v === '' ? null : v === 'true'; } }],
      ['italic', 'Italic', { type: 'select', options: [['', '(default)'], ['true', 'Yes'], ['false', 'No']], parse: function (v) { return v === '' ? null : v === 'true'; } }],
      ['color', 'Text color', { type: 'color' }], ['background', 'Background', { type: 'color' }],
      ['align', 'Align', { type: 'select', options: [['', '(default)'], 'Left', 'Center', 'Right', 'Justify'] }],
      ['verticalAlign', 'Vertical align', { type: 'select', options: [['', '(default)'], 'Top', 'Middle', 'Bottom'] }],
      ['borderWidth', 'Border width', { type: 'number' }], ['borderColor', 'Border color', { type: 'color' }], ['padding', 'Padding', { type: 'number' }],
    ];
    function styleNames() { return obj(state.root.styles) ? Object.keys(state.root.styles) : []; }
    function openStyles(selected, back) {
      openDialog(function () {
        const names = styleNames();
        if (names.indexOf(dlg.data.name) < 0) dlg.data.name = names[0] || null;
        const style = dlg.data.name ? state.root.styles[dlg.data.name] : null;
        const list = names.map(function (n) { return el('button', { class: 'cfx-node' + (n === dlg.data.name ? ' cfx-on' : ''), raw: n, on: { click: function () { dlg.data.name = n; dlg.render(); } } }); });
        if (!list.length) list.push(el('div', { class: 'cfx-hint', text: 'No styles yet. A style is a named look (font, colors, border) that items, bands and formatting rules can use.' }));
        const form = [];
        if (style) {
          const rename = el('input', { class: 'cfx-field', type: 'text', value: dlg.data.name, 'aria-label': 'Style name', on: { change: function (e) {
            const next = e.target.value.trim(), old = dlg.data.name;
            if (!next || next === old || names.indexOf(next) >= 0) { e.target.value = old; return; }
            dlg.data.name = next;
            change(function () {
              const renamed = {};
              Object.keys(state.root.styles).forEach(function (k) { renamed[k === old ? next : k] = state.root.styles[k]; });
              state.root.styles = renamed;
            });
          } } });
          form.push(labeled('Name', rename));
          STYLE_DEFS.forEach(function (d) { form.push(labeled(d[1], bound(style, d[0], Object.assign({ label: d[1] }, d[2])))); });
        }
        frame('Styles', [el('div', { class: 'cfx-tpl' }, [el('div', { class: 'cfx-dn' }, list), el('div', { class: 'cfx-dn cfx-form' }, form)])], [
          addButton('Add style', function () { const name = uniqueName('style', styleNames()); dlg.data.name = name; change(function () { if (!obj(state.root.styles)) state.root.styles = {}; state.root.styles[name] = { bold: true }; }); }),
          style ? addButton('Delete style', function () { const name = dlg.data.name; change(function () { delete state.root.styles[name]; }); }) : null,
          back ? addButton('Back to rules', back) : null,
        ]);
      }, { name: selected || null });
    }
    /** Biçimlendirme kuralları: koşulu doğru olan kuralın stili uygulanır ya da öğe gizlenir / gösterilir. */
    function openRules(target, label) {
      function reopen() { openRules(target, label); }
      openDialog(function () {
        const rules = arr(target.rules);
        const rows = rules.map(function (rule, index) {
          return el('div', { class: 'cfx-grid cfx-g-rule' }, [
            bound(rule, 'condition', { label: 'Condition', placeholder: '[amount] > 1000', fx: 'expr', keep: true }),
            bound(rule, 'style', { type: 'select', label: 'Style', options: [['', '(no style)']].concat(styleNames()), keep: true }),
            bound(rule, 'visible', { type: 'select', label: 'Visibility', options: [['', '(unchanged)'], ['false', 'Hide'], ['true', 'Show']], parse: function (v) { return v === '' ? null : v === 'true'; } }),
            removeButton('Remove rule ' + (index + 1), function () { change(function () { target.rules.splice(index, 1); if (!target.rules.length) delete target.rules; }); }),
          ]);
        });
        frame('Formatting rules: ' + label, [
          el('div', { class: 'cfx-hint', text: 'When a condition is true, its style is applied on top of the item’s own look (later rules win), or the item is hidden.' }),
          rows.length ? el('div', { class: 'cfx-grid cfx-g-rule cfx-ghead' }, [el('span', { text: 'Condition' }), el('span', { text: 'Style' }), el('span', { text: 'Visibility' }), el('span')]) : null,
        ].concat(rows), [
          addButton('Add rule', function () { change(function () { if (!Array.isArray(target.rules)) target.rules = []; target.rules.push({ condition: '', style: styleNames()[0] || '' }); }); }),
          addButton('Styles…', function () { openStyles(null, reopen); }),
        ]);
      });
    }
    function openDataSource() {
      openDialog(function () {
        const current = state.root.dataSource || '';
        const source = state.sources.find(function (x) { return x.name === current; });
        const options = [['', '(none)']].concat(state.sources.map(function (x) { return [x.name, x.caption && x.caption !== x.name ? x.caption + ' (' + x.name + ')' : x.name]; }));
        const fields = arr(source && source.fields).map(function (f) {
          return el('div', { class: 'cfx-node' }, [el('span', { raw: f.caption && f.caption !== f.name ? f.caption + ' (' + f.name + ')' : f.name }), el('span', { class: 'cfx-grow' }), el('span', { class: 'cfx-dim', text: f.type || '' })]);
        });
        frame('Data source', [
          el('div', { class: 'cfx-form' }, [labeled('Data source', bound(state.root, 'dataSource', { type: 'select', options: options, label: 'Data source', after: function () { dlg.render(); } }))]),
          el('div', { class: 'cfx-hint', text: source ? 'Fields of this source:' : current ? 'This source is not known here; its fields cannot be listed.' : state.sources.length ? 'Choose where the rows of the report come from.' : 'No data sources are known. The host application provides them.' }),
          el('div', { class: 'cfx-dn cfx-list-box' }, fields),
        ], null, false);
      });
    }
    const PARAM_TYPES = ['String', 'Number', 'Date', 'Boolean'];
    function openParameters() {
      openDialog(function () {
        const list = arr(state.root.parameters);
        const rows = list.map(function (p, index) {
          function typed(text) {
            const type = String(p.type || 'String').toLowerCase();
            if (text.trim() === '') return null;
            if (type === 'number') return isNaN(Number(text)) ? text : Number(text);
            if (type === 'boolean') return /^(true|1|yes|evet)$/i.test(text.trim());
            return text;
          }
          return el('div', { class: 'cfx-grid cfx-g-param' }, [
            bound(p, 'name', { label: 'Name', keep: true, parse: function (v) { return v.trim().replace(/[^\p{L}\p{N}_]/gu, ''); } }),
            bound(p, 'type', { type: 'select', label: 'Type', options: PARAM_TYPES.some(function (t) { return t === p.type; }) || !p.type ? PARAM_TYPES : PARAM_TYPES.concat([p.type]), keep: true }),
            bound(p, 'caption', { label: 'Caption' }),
            bound(p, 'defaultValue', { label: 'Default value', parse: typed }),
            bound(p, 'multiValue', { type: 'checkbox', label: 'Allow several values' }),
            bound(p, 'allowNull', { type: 'checkbox', label: 'Allow empty' }),
            removeButton('Remove parameter ' + (p.name || index + 1), function () { change(function () { state.root.parameters.splice(index, 1); }); }),
          ]);
        });
        frame('Parameters', [
          el('div', { class: 'cfx-hint', text: 'Values the viewer asks for before running the report. Use one in an expression as ?name, for example [date] >= ?from.' }),
          rows.length ? el('div', { class: 'cfx-grid cfx-g-param cfx-ghead' }, [el('span', { text: 'Name' }), el('span', { text: 'Type' }), el('span', { text: 'Caption' }), el('span', { text: 'Default' }), el('span', { text: 'Multi', title: 'Allow several values' }), el('span', { text: 'Empty', title: 'Allow empty' }), el('span')]) : null,
        ].concat(rows), [
          addButton('Add parameter', function () { change(function () {
            if (!Array.isArray(state.root.parameters)) state.root.parameters = [];
            state.root.parameters.push({ name: uniqueName('parameter', exprParameters()), type: 'String' });
          }); }),
        ]);
      });
    }
    const OPERATORS = [['Equal', '='], ['NotEqual', '≠'], ['LessThan', '<'], ['LessThanOrEqual', '≤'], ['GreaterThan', '>'], ['GreaterThanOrEqual', '≥'], ['Between', 'between'], ['In', 'in list'], ['NotIn', 'not in list'], ['Contains', 'contains'], ['StartsWith', 'starts with'], ['IsNull', 'is empty'], ['IsNotNull', 'is not empty']];
    /** Sayfa yapısı: kağıt, ölçü, yön, kenar boşlukları ve rulo kağıt (fiş yazıcısı). Cetvelin köşesinden ya da kağıt listesinden açılır. */
    function openPageSetup() {
      openDialog(function () {
        if (!obj(state.root.page)) state.root.page = {};
        const page = state.root.page, size = paper(state.root), custom = page.size === 'Custom', again = function () { dlg.render(); };
        const paperList = el('select', { class: 'cfx-field', 'aria-label': 'Paper', title: 'Paper', on: { change: function (e) {
          const value = e.target.value;
          change(function () { applyPaper(state.root, value); });
        } } }, paperOptions());
        paperList.value = paperName(state.root);
        function side(key, label, fallback) {
          const input = el('input', { class: 'cfx-field', type: 'number', min: 0, step: 'any', 'aria-label': label, title: label, value: String(round3(num(page, key, fallback))), on: { change: function (e) {
            const v = Number(e.target.value);
            if (!(v >= 0)) { dlg.render(); return; }
            change(function () { page[key] = round3(v); });
          } } });
          return labeled(label, input);
        }
        // Ölçü alanları her zaman yazılabilir: yerleşik bir kağıtta değiştirilirse kağıt Custom olur.
        function dimension(key, label, value) {
          const input = el('input', { class: 'cfx-field', type: 'number', min: 10, max: 5000, step: 'any', 'aria-label': label, title: label, value: String(round3(value)), disabled: key === 'height' && !!page.rollPaper, on: { change: function (e) {
            const v = Number(e.target.value);
            if (!(v >= 10 && v <= 5000)) { dlg.render(); return; }
            change(function () {
              const current = paper(state.root);
              page.size = 'Custom';
              page.width = round3(key === 'width' ? v : current[0]);
              page.height = round3(key === 'height' ? v : current[1]);
              if (page.rollPaper && page.height < page.width) page.height = page.width; // ruloda genişlik her zaman kısa kenar
              // Ölçüler yazıldığı gibi kalsın: yön, genişlik ve yüksekliğe göre belirlenir
              page.orientation = page.width > page.height && !page.rollPaper ? 'Landscape' : 'Portrait';
            });
          } } });
          return labeled(label, input);
        }
        const content = round3(size[0] - num(page, 'marginLeft', 15) - num(page, 'marginRight', 15));
        frame('Page setup', [
          el('div', { class: 'cfx-form' }, [
            labeled('Paper', paperList),
            dimension('width', 'Width (mm)', size[0]),
            dimension('height', page.rollPaper ? 'Height (mm, design only)' : 'Height (mm)', size[1]),
            labeled('Orientation', bound(page, 'orientation', { type: 'select', label: 'Orientation', options: ['Portrait', 'Landscape'], keep: true, after: again })),
          ]),
          el('div', { class: 'cfx-form' }, [
            side('marginLeft', 'Margin left (mm)', 15), side('marginRight', 'Margin right (mm)', 15),
            side('marginTop', 'Margin top (mm)', 15), side('marginBottom', 'Margin bottom (mm)', 15),
          ]),
          el('div', { class: 'cfx-form' }, [
            labeled('Roll paper', bound(page, 'rollPaper', { type: 'checkbox', label: 'Roll paper (receipt and thermal printers)', after: function () {
              if (!page.rollPaper) { dlg.render(); return; }
              // Ruloda genişlik kısa kenardır ve yön dikeydir (motor ölçüyü böyle okur)
              change(function () {
                const current = paper(state.root);
                page.size = 'Custom';
                page.width = round3(Math.min(current[0], current[1]));
                page.height = round3(Math.max(current[0], current[1]));
                page.orientation = 'Portrait';
              });
            } })),
            page.rollPaper ? labeled('Maximum length (mm)', bound(page, 'rollPaperMaxLength', { type: 'number', label: 'Maximum length (mm)', placeholder: '5000' })) : null,
          ]),
          el('div', { class: 'cfx-hint', text: page.rollPaper
            ? 'Roll paper: the page grows with the content and prints as one long page, so only the width matters. Use small margins (2 to 4 mm) for receipt printers.'
            : F('Printable width: {0} mm.', content) + (custom ? ' ' + T('Custom sizes are saved with the report.') : '') + (content < 20 ? ' ' + T('The margins leave almost no room for content.') : '') }),
        ], [], false);
      });
    }

    function openFilter() {
      openDialog(function () {
        const byName = {};
        exprFields().forEach(function (f) { byName[f.name] = f; });
        const rows = arr(state.root.filters).map(function (filter, index) {
          function parseValues(text) {
            const number = String((byName[filter.field] || {}).type || '').toLowerCase() === 'number';
            return text.split(',').map(function (v) { return v.trim(); }).filter(function (v) { return v !== ''; }).map(function (v) { return number && !isNaN(Number(v)) ? Number(v) : v; });
          }
          const values = el('input', { class: 'cfx-field', type: 'text', 'aria-label': 'Values', title: 'Values (separate several with commas)', placeholder: filter.parameter ? '(from the parameter)' : 'value, value', value: arr(filter.values).join(', '),
            disabled: !!filter.parameter || filter.operator === 'IsNull' || filter.operator === 'IsNotNull',
            on: { change: function (e) { mutate(function () { filter.values = parseValues(e.target.value); }, true); } } });
          return el('div', { class: 'cfx-grid cfx-g-filter' }, [
            bound(filter, 'field', { type: 'select', label: 'Field', options: fieldOptions([['', '(field)']]), keep: true }),
            bound(filter, 'operator', { type: 'select', label: 'Operator', options: OPERATORS, keep: true, after: function () { dlg.render(); } }),
            values,
            bound(filter, 'parameter', { type: 'select', label: 'Parameter', options: [['', '(fixed value)']].concat(exprParameters().map(function (p) { return [p, '?' + p]; })), after: function () { dlg.render(); } }),
            removeButton('Remove condition ' + (index + 1), function () { change(function () { state.root.filters.splice(index, 1); }); }),
          ]);
        });
        frame('Filter', [
          el('div', { class: 'cfx-hint', text: 'Only rows that match every condition are printed. A condition can take its value from a parameter.' }),
          rows.length ? el('div', { class: 'cfx-grid cfx-g-filter cfx-ghead' }, [el('span', { text: 'Field' }), el('span', { text: 'Operator' }), el('span', { text: 'Values' }), el('span', { text: 'Parameter' }), el('span')]) : null,
        ].concat(rows).concat([
          el('div', { class: 'cfx-form' }, [labeled('Filter expression', bound(state.root, 'filterExpression', { label: 'Filter expression', placeholder: '[amount] > 0 and [isActive]', fx: 'expr' }))]),
        ]), [
          addButton('Add condition', function () { change(function () {
            if (!Array.isArray(state.root.filters)) state.root.filters = [];
            state.root.filters.push({ field: (exprFields()[0] || {}).name || '', operator: 'Equal', values: [] });
          }); }),
        ]);
      });
    }

    function openTable(item) {
      openDialog(function () {
        const columns = Array.isArray(item.columns) ? item.columns : (item.columns = []);
        const rows = Array.isArray(item.rows) ? item.rows : (item.rows = []);
        const template = 'repeat(' + Math.max(1, columns.length) + ', minmax(90px, 1fr))';
        const widths = el('div', { class: 'cfx-tgrid', style: { gridTemplateColumns: '150px ' + template + ' 30px' } }, [el('span', { class: 'cfx-dim', text: 'Column width (mm)' })].concat(columns.map(function (w, c) {
          return el('span', { class: 'cfx-pair' }, [
            el('input', { class: 'cfx-field', type: 'number', step: 'any', min: 1, value: String(round3(Number(w) || 0)), 'aria-label': 'Width of column ' + (c + 1), on: { change: function (e) { const v = Number(e.target.value); if (v > 0) mutate(function () { item.columns[c] = v; item.width = round3(item.columns.reduce(function (a, b) { return a + Number(b || 0); }, 0)); }, true); } } }),
            removeButton('Remove column ' + (c + 1), function () { if (columns.length < 2) return; change(function () { item.columns.splice(c, 1); item.rows.forEach(function (r) { if (Array.isArray(r.cells)) r.cells.splice(c, 1); }); item.width = round3(item.columns.reduce(function (a, b) { return a + Number(b || 0); }, 0)); }); }),
          ]);
        })).concat([el('span')]));
        const body = rows.map(function (row, r) {
          if (!Array.isArray(row.cells)) row.cells = [];
          while (row.cells.length < columns.length) row.cells.push({ text: '' });
          return el('div', { class: 'cfx-tgrid', style: { gridTemplateColumns: '150px ' + template + ' 30px' } }, [
            el('span', { class: 'cfx-pair' }, [
              bound(row, 'header', { type: 'select', label: 'Row kind', options: [['', 'Data row'], ['true', 'Header row']], parse: function (v) { return v === 'true' ? true : null; }, after: function () { mutate(function () { if (row.header) delete row.repeat; else row.repeat = true; }, true); } }),
            ]),
          ].concat(row.cells.slice(0, columns.length).map(function (cell, c) {
            return bound(cell, 'text', { label: F('Row {0}, column {1}', r + 1, c + 1), placeholder: row.header ? 'Caption' : '{[field]}', fx: 'text', keep: true });
          })).concat([removeButton('Remove row ' + (r + 1), function () { change(function () { item.rows.splice(r, 1); }); })]));
        });
        frame('Table', [
          el('div', { class: 'cfx-hint', text: 'Header rows print once at the top; data rows repeat for every record. Cells take text with expressions in braces.' }),
          widths,
        ].concat(body), [
          addButton('Add column', function () { change(function () { item.columns.push(30); item.rows.forEach(function (r) { if (Array.isArray(r.cells)) r.cells.push({ text: '' }); }); item.width = round3(item.columns.reduce(function (a, b) { return a + Number(b || 0); }, 0)); }); }),
          addButton('Add header row', function () { change(function () { item.rows.splice(item.rows.filter(function (r) { return r.header; }).length, 0, { header: true, cells: item.columns.map(function () { return { text: '' }; }) }); }); }),
          addButton('Add data row', function () { change(function () { item.rows.push({ repeat: true, cells: item.columns.map(function () { return { text: '' }; }) }); }); }),
        ]);
      });
    }
    const CHART_KINDS = ['Column', 'Bar', 'Line', 'Area', 'Pie', 'Doughnut', 'StackedColumn', 'FullStackedColumn', 'StackedBar', 'FullStackedBar', 'StackedArea', 'Spline', 'Point', 'StepLine', 'Scatter', 'Bubble', 'Funnel', 'Pyramid', 'Radar'];
    function openChart(item) {
      openDialog(function () {
        const series = Array.isArray(item.series) ? item.series : (item.series = []);
        const rows = series.map(function (s, index) {
          return el('div', { class: 'cfx-grid cfx-g-series' }, [
            bound(s, 'value', { label: 'Value', placeholder: 'Sum([amount])', fx: 'expr', keep: true }),
            bound(s, 'caption', { label: 'Caption' }),
            bound(s, 'color', { type: 'color', label: 'Color' }),
            removeButton('Remove series ' + (index + 1), function () { change(function () { item.series.splice(index, 1); }); }),
          ]);
        });
        frame('Chart', [
          el('div', { class: 'cfx-form cfx-form2' }, [
            labeled('Kind', bound(item, 'kind', { type: 'select', options: CHART_KINDS, label: 'Kind', keep: true })),
            labeled('Title', bound(item, 'title', { label: 'Title' })),
            labeled('Category', bound(item, 'category', { label: 'Category', placeholder: '[country]', fx: 'expr', keep: true })),
            labeled('Split series by', bound(item, 'seriesField', { type: 'select', options: fieldOptions([['', '(none)']]), label: 'Split series by' })),
            labeled('Value format', bound(item, 'format', { label: 'Value format', placeholder: 'N0' })),
            labeled('Show legend', bound(item, 'showLegend', { type: 'select', options: [['', '(default)'], ['true', 'Yes'], ['false', 'No']], parse: function (v) { return v === '' ? null : v === 'true'; }, label: 'Show legend' })),
            labeled('Show values', bound(item, 'showValues', { type: 'checkbox', label: 'Show values' })),
          ]),
          el('h3', { class: 'cfx-cat', text: 'Series' }),
          rows.length ? el('div', { class: 'cfx-grid cfx-g-series cfx-ghead' }, [el('span', { text: 'Value (an aggregate per category)' }), el('span', { text: 'Caption' }), el('span', { text: 'Color' }), el('span')]) : el('div', { class: 'cfx-hint', text: 'Add a series: each one is drawn from an aggregate, for example Sum([amount]) or Count().' }),
        ].concat(rows), [addButton('Add series', function () { change(function () { item.series.push({ value: 'Count()' }); }); })]);
      });
    }
    const AGGREGATES = ['Sum', 'Count', 'CountDistinct', 'Average', 'Min', 'Max', 'Median'];
    function openMatrix(item) {
      openDialog(function () {
        function dimensions(key, title, hint) {
          const list = Array.isArray(item[key]) ? item[key] : (item[key] = []);
          return [el('h3', { class: 'cfx-cat', text: title })].concat(list.length ? [] : [el('div', { class: 'cfx-hint', text: hint })]).concat(list.map(function (d, index) {
            return el('div', { class: 'cfx-grid cfx-g-dim' }, [
              bound(d, 'field', { type: 'select', label: F('{0} field', T(title)), options: fieldOptions([['', '(field)']]), keep: true }),
              bound(d, 'caption', { label: 'Caption', placeholder: 'Caption' }),
              bound(d, 'dateGrouping', { type: 'select', label: 'Date grouping', options: [['', '(no date grouping)'], 'Year', 'Quarter', 'Month', 'Day'] }),
              removeButton(F('Remove {0} field {1}', T(title), index + 1), function () { change(function () { item[key].splice(index, 1); }); }),
            ]);
          })).concat([el('div', { class: 'cfx-add' }, [addButton(F('Add to {0}', T(title)), function () { change(function () { item[key].push({ field: (exprFields()[0] || {}).name || '' }); }); })])]);
        }
        const measures = Array.isArray(item.measures) ? item.measures : (item.measures = []);
        const measureRows = measures.map(function (m, index) {
          return el('div', { class: 'cfx-grid cfx-g-dim' }, [
            bound(m, 'field', { type: 'select', label: 'Value field', options: fieldOptions([['', '(rows)']]) }),
            bound(m, 'aggregate', { type: 'select', label: 'Aggregate', options: AGGREGATES, keep: true }),
            bound(m, 'caption', { label: 'Caption', placeholder: 'Caption' }),
            removeButton('Remove value ' + (index + 1), function () { change(function () { item.measures.splice(index, 1); }); }),
          ]);
        });
        frame('Matrix', dimensions('rows', 'Rows', 'Fields listed down the left side.').concat(dimensions('columns', 'Columns', 'Fields spread across the top.')).concat([
          el('h3', { class: 'cfx-cat', text: 'Values' }),
        ]).concat(measureRows.length ? measureRows : [el('div', { class: 'cfx-hint', text: 'What is calculated in each cell, for example the sum of an amount.' })]).concat([
          el('div', { class: 'cfx-add' }, [addButton('Add value', function () { change(function () {
            const number = exprFields().find(function (f) { return String(f.type).toLowerCase() === 'number'; });
            item.measures.push(number ? { field: number.name, aggregate: 'Sum' } : { aggregate: 'Count' });
          }); })]),
          el('div', { class: 'cfx-form cfx-form2' }, [
            labeled('Subtotals', bound(item, 'showSubtotals', { type: 'checkbox', label: 'Subtotals' })),
            labeled('Row grand total', bound(item, 'showRowGrandTotal', { type: 'checkbox', label: 'Row grand total' })),
            labeled('Column grand total', bound(item, 'showColumnGrandTotal', { type: 'checkbox', label: 'Column grand total' })),
          ]),
        ]));
      });
    }
    /** Türüne özel düzenleyicisi olan öğeler: [düğme metni, açan fonksiyon]. */
    function itemEditor(item) {
      const type = item && item.type;
      return type === 'table' ? ['Edit table…', openTable] : type === 'chart' ? ['Edit chart…', openChart] : type === 'matrix' ? ['Edit matrix…', openMatrix] : null;
    }

    // ---- çoklu seçim (aynı banttaki öğeler) ve hizalama

    function selIndexes() { return state.sel && state.sel.index !== undefined ? [state.sel.index].concat(arr(state.sel.more)) : []; }
    function selItems() { const band = selBand(); return band ? selIndexes().map(function (i) { return itemsOf(band.band)[i]; }).filter(obj) : []; }
    function multi() { return selIndexes().length > 1; }
    /** Seçili öğeleri hizalar / boyutlar / dağıtır. Hizalama ilk seçilen (ana) öğeye göredir. */
    function arrange(action) {
      const items = selItems();
      if (items.length < 2) return;
      const main = items[0];
      function right(i) { return num(i, 'x') + num(i, 'width', 0); }
      function bottom(i) { return num(i, 'y') + num(i, 'height', 0); }
      mutate(function () {
        if (action === 'left') items.forEach(function (i) { i.x = num(main, 'x'); });
        else if (action === 'right') items.forEach(function (i) { i.x = round3(Math.max(0, right(main) - num(i, 'width', 0))); });
        else if (action === 'top') items.forEach(function (i) { i.y = num(main, 'y'); });
        else if (action === 'bottom') items.forEach(function (i) { i.y = round3(Math.max(0, bottom(main) - num(i, 'height', 0))); });
        else if (action === 'center') items.forEach(function (i) { i.x = round3(Math.max(0, num(main, 'x') + (num(main, 'width', 0) - num(i, 'width', 0)) / 2)); });
        else if (action === 'middle') items.forEach(function (i) { i.y = round3(Math.max(0, num(main, 'y') + (num(main, 'height', 0) - num(i, 'height', 0)) / 2)); });
        else if (action === 'width') items.forEach(function (i) { i.width = num(main, 'width', 10); });
        else if (action === 'height') items.forEach(function (i) { i.height = num(main, 'height', 0); });
        else if (action === 'spreadX' || action === 'spreadY') {
          const pos = action === 'spreadX' ? 'x' : 'y', size = action === 'spreadX' ? 'width' : 'height';
          const sorted = items.slice().sort(function (a, b) { return num(a, pos) - num(b, pos); });
          const start = num(sorted[0], pos), end = num(sorted[sorted.length - 1], pos) + num(sorted[sorted.length - 1], size, 0);
          const total = sorted.reduce(function (a, i) { return a + num(i, size, 0); }, 0);
          const gap = (end - start - total) / (sorted.length - 1);
          let at = start;
          sorted.forEach(function (i) { i[pos] = round3(Math.max(0, at)); at += num(i, size, 0) + gap; });
        }
      });
    }
    const ARRANGE = [['left', 'Align left edges'], ['center', 'Center horizontally'], ['right', 'Align right edges'], ['top', 'Align top edges'], ['middle', 'Center vertically'], ['bottom', 'Align bottom edges'],
      ['width', 'Make same width'], ['height', 'Make same height'], ['spreadX', 'Distribute horizontally'], ['spreadY', 'Distribute vertically']];

    // ---- önizleme sekmesi: rapor ev sahibinde (canfxgen report preview) ya da sunucuda üretilir, HTML olarak gösterilir

    const preview = { pending: 0 };
    function canPreview() { return !!opts.onPreview || !!opts.client; }
    function previewNoteText(text, error) { previewNote.textContent = T(text || ''); previewNote.classList.toggle('cfx-error', !!error); }
    /** Ev sahibinin yanıtı: { id, ok, html, error, info }. */
    function previewResult(result) {
      if (!result || result.id !== preview.pending) return;
      previewRefresh.disabled = false;
      if (!result.ok) { previewFrame.srcdoc = ''; previewNoteText(result.error || 'The preview could not be prepared.', true); return; }
      previewFrame.srcdoc = result.html || '';
      previewNoteText(result.info || '');
    }
    function refreshPreview() {
      const id = ++sequence;
      preview.pending = id;
      previewRefresh.disabled = true;
      previewNoteText('Preparing the preview…');
      if (opts.onPreview) { opts.onPreview({ id: id, report: toJson(state.root) }); return; }
      // Tanım istekle gider: önizleme tasarımcıdaki son hali gösterir (kaydetmek gerekmez).
      opts.client.exportDocument(state.root.name || 'report', { format: 'Html', definition: toJson(state.root) }).then(function (file) {
        if (String(file.blob.type).indexOf('zip') >= 0) throw new Error('The server returned an archive; use Export to see this report.');
        return file.blob.text();
      }).then(function (html) { previewResult({ id: id, ok: true, html: html }); }).catch(function (error) {
        previewResult({ id: id, ok: false, error: error && error.message ? error.message : String(error) });
      });
    }
    function setView(view) {
      if (view === 'preview' && !canPreview()) { if (hasHost()) request('preview')(); return; }
      state.view = view === 'preview' ? 'preview' : 'design';
      const design = state.view === 'design';
      mainEl.hidden = !design; formatRow.hidden = !design; designTools.hidden = !design; previewEl.hidden = design;
      closeContext();
      if (design) previewFrame.srcdoc = ''; else { closeWizard(); closeExpr(); refreshPreview(); }
      renderToolbar();
    }

    // ---- sağ panel

    function editor(target, def) {
      const key = def[0], kind = def[2], value = target[key];
      function commit(v) { setProp(target, key, v, true); }
      if (kind === 'bool') return [el('input', { type: 'checkbox', checked: !!value, on: { change: function (e) { commit(e.target.checked); } } })];
      if (kind === 'nbool') {
        return [el('select', { on: { change: function (e) { commit(e.target.value === '' ? null : e.target.value === 'true'); } } }, [
          el('option', { value: '', text: '(default)', selected: value === null || value === undefined }),
          el('option', { value: 'true', text: 'True', selected: value === true }),
          el('option', { value: 'false', text: 'False', selected: value === false }),
        ])];
      }
      if (kind === 'enum') {
        const options = value === null || value === undefined || def[3].indexOf(value) >= 0 ? def[3] : def[3].concat([value]);
        return [el('select', { on: { change: function (e) { commit(e.target.value === '' ? null : e.target.value); } } }, options.map(function (o) {
          return el('option', { value: o, text: o === '' ? '(default)' : o, selected: (value || '') === o });
        }))];
      }
      if (kind === 'num') {
        return [el('input', { type: 'number', step: 'any', value: typeof value === 'number' ? String(round3(value)) : '',
          on: { change: function (e) { const text = e.target.value.trim(); commit(text === '' ? (value === null || value === undefined ? null : 0) : Number(text)); } } })];
      }
      const input = el('input', { type: 'text', value: value === null || value === undefined ? '' : String(value),
        on: { change: function (e) { const text = e.target.value; commit(text === '' && key !== 'text' ? null : text); } } });
      if (kind === 'text' && EXPR_KEYS[key] && target !== state.root && target !== state.root.page) {
        // Düğme sırada önce gelir (son denetim etiketin bağlandığı girdidir), CSS ile sağda gösterilir.
        return [el('button', { class: 'cfx-fx', text: '\u0192', title: 'Expression editor', 'aria-label': F('Edit {0} in the expression editor', T(def[1])), on: { click: function () {
          openExpr({ title: def[1], mode: EXPR_KEYS[key], value: target[key] === null || target[key] === undefined ? '' : String(target[key]),
            commit: function (text) { if (text !== (target[key] === null || target[key] === undefined ? '' : String(target[key]))) commit(text === '' && key !== 'text' ? null : text); } });
        } } }), input];
      }
      if (kind !== 'color') return [input];
      const hex = /^#[0-9a-f]{6}$/i.test(value || '') ? value : '#ffffff';
      return [el('input', { type: 'color', value: hex, 'aria-label': F('{0} picker', T(def[1])), on: { change: function (e) { input.value = e.target.value; commit(e.target.value); } } }), input];
    }

    function propRows(target, groups, always) {
      const rows = [], used = {};
      groups.forEach(function (group) {
        const defs = group[1].filter(function (def) { return def[0] in target || always.indexOf(def[0]) >= 0; });
        defs.forEach(function (def) { used[def[0]] = true; });
        if (!defs.length) return;
        rows.push(el('h3', { class: 'cfx-cat', text: group[0] }));
        defs.forEach(function (def) {
          const id = 'cfx-p-' + def[0] + '-' + rows.length;
          const controls = editor(target, def);
          controls[controls.length - 1].id = id;
          rows.push(el('div', { class: 'cfx-prow' }, [el('label', { htmlFor: id, text: def[1], title: def[0] }), el('div', null, controls)]));
        });
      });
      if (state.allProps) {
        // Tanımı olmayan basit alanlar: türüne göre düzenlenir (nesne ve liste alanları burada gösterilmez).
        const rest = Object.keys(target).filter(function (k) { return !used[k] && k !== 'type' && (target[k] === null || typeof target[k] !== 'object'); });
        if (rest.length) rows.push(el('h3', { class: 'cfx-cat', text: 'Other' }));
        rest.forEach(function (k) {
          const kind = typeof target[k] === 'boolean' ? 'bool' : typeof target[k] === 'number' ? 'num' : 'text';
          const id = 'cfx-o-' + k;
          const controls = editor(target, [k, k, kind]);
          controls[0].id = id;
          rows.push(el('div', { class: 'cfx-prow' }, [el('label', { htmlFor: id, text: k, title: k }), el('div', null, controls)]));
        });
      }
      return rows;
    }

    function renderProps() {
      const band = selBand(), item = selItem();
      let rows;
      if (item) {
        const always = ALWAYS_ITEM.concat(TEXT_TYPES.indexOf(item.type || 'text') >= 0 ? ALWAYS_TEXT : []);
        rows = propRows(item, ITEM_PROPS, always);
        const special = itemEditor(item);
        rows.push(el('div', { class: 'cfx-stack' }, [
          special ? el('button', { class: 'cfx-btn', text: special[0], on: { click: function () { special[1](item); } } }) : null,
          el('button', { class: 'cfx-btn', raw: T('Formatting rules') + (arr(item.rules).length ? ' (' + item.rules.length + ')' : '') + '\u2026', on: { click: function () { openRules(item, typeLabel(item)); } } }),
        ]));
      } else if (band) {
        rows = propRows(band.band, BAND_PROPS, ['height']);
        const groupIndex = groupIndexOf(band.slot);
        if (groupIndex >= 0 && obj(arr(state.root.groups)[groupIndex])) rows = propRows(state.root.groups[groupIndex], [['Group', [['expression', 'Group by', 'text']]]], ['expression']).concat(rows);
        rows.push(el('div', { class: 'cfx-stack' }, [el('button', { class: 'cfx-btn', raw: T('Formatting rules') + (arr(band.band.rules).length ? ' (' + band.band.rules.length + ')' : '') + '\u2026', on: { click: function () { openRules(band.band, band.label); } } })]));
        if (removableBand(band.slot)) rows.push(el('div', { class: 'cfx-stack' }, [el('button', { class: 'cfx-btn', text: 'Remove this band', on: { click: function () { removeBand(band.slot); } } })]));
      } else {
        if (!obj(state.root.page)) state.root.page = {};
        rows = propRows(state.root, REPORT_PROPS, ['name', 'title', 'dataSource']).concat(propRows(state.root.page, PAGE_PROPS, ['size', 'orientation', 'marginLeft', 'marginTop', 'marginRight', 'marginBottom']));
      }
      rows.push(el('div', { class: 'cfx-stack' }, [el('button', { class: 'cfx-btn', text: state.allProps ? 'Common properties' : 'All properties', on: { click: function () { state.allProps = !state.allProps; renderSide(); } } })]));
      setKids(paneEl, rows);
    }

    function renderFields() {
      if (!state.sources.length) {
        paneEl.replaceChildren(el('div', { class: 'cfx-hint', text: 'No data sources yet. The host application provides them (in Rider: the [ReportSource] types of the solution).' }));
        return;
      }
      const rows = [];
      state.sources.forEach(function (source) {
        rows.push(el('h3', { class: 'cfx-cat', raw: source.name === state.root.dataSource ? F('{0} (report source)', source.caption || source.name) : (source.caption || source.name) }));
        arr(source.fields).forEach(function (field) {
          const row = el('button', { class: 'cfx-node cfx-field-row', title: 'Drag onto a band, or click to add to the selected band' }, [
            el('span', { raw: field.caption || field.name }), el('span', { class: 'cfx-grow' }), el('span', { class: 'cfx-dim', text: field.type || '' }),
          ]);
          row.addEventListener('pointerdown', function (e) {
            if (e.button !== 0) return;
            drag = { mode: 'place', type: 'text', label: field.caption || field.name, source: row, sx: e.clientX, sy: e.clientY, make: function (slot) { return fieldItem(field, slot); } };
          });
          rows.push(row);
        });
      });
      setKids(paneEl, rows);
    }

    function renderExplorer() {
      const rows = [];
      bands().forEach(function (entry) {
        const onBand = !!state.sel && state.sel.slot === entry.slot;
        rows.push(el('button', { class: 'cfx-node cfx-head' + (onBand && state.sel.index === undefined ? ' cfx-on' : ''), text: entry.label, on: { click: function () { select({ slot: entry.slot }); } } }));
        arr(entry.band.items).forEach(function (item, index) {
          if (!obj(item)) return;
          const text = typeof item.text === 'string' && item.text ? ': ' + item.text.split('\n')[0].slice(0, 30) : '';
          rows.push(el('button', { class: 'cfx-node cfx-child' + (onBand && state.sel.index === index ? ' cfx-on' : ''), text: typeLabel(item) + text, on: { click: function () { select({ slot: entry.slot, index: index }); } } }));
        });
      });
      setKids(paneEl, rows);
    }

    function renderSide() {
      const tabs = [['props', 'Properties'], ['fields', 'Fields'], ['explorer', 'Explorer']];
      setKids(tabsEl, tabs.map(function (t) {
        return el('button', { class: 'cfx-btn' + (state.tab === t[0] ? ' cfx-on' : ''), text: t[1], on: { click: function () { state.tab = t[0]; renderSide(); } } });
      }));
      const band = selBand(), item = selItem();
      targetEl.textContent = item ? typeLabel(item) + (item.text ? ': ' + String(item.text).split('\n')[0] : '') + ' (' + band.label + ')' : band ? band.label : T('Report: ') + (state.root.name || '');
      if (state.tab === 'fields') renderFields();
      else if (state.tab === 'explorer') renderExplorer();
      else renderProps();
    }

    function renderStatus() {
      const band = selBand(), item = selItem();
      const where = multi() ? F('{0} items selected ({1})', selIndexes().length, band.label) : item
        ? typeLabel(item) + ' · x ' + round3(num(item, 'x')) + ', y ' + round3(num(item, 'y')) + ' · ' + round3(num(item, 'width')) + ' × ' + round3(num(item, 'height')) + ' mm'
        : band ? F('{0} · height {1} mm', band.label, round3(num(band.band, 'height'))) : T('Nothing selected');
      const groups = arr(state.root.groups).map(function (g) { return obj(g) && g.expression; }).filter(Boolean);
      setKids(statusEl, [
        el('span', { raw: where }),
        el('span', { raw: T('Groups: ') + (groups.length ? groups.join(', ') : T('none')) }),
        el('div', { class: 'cfx-grow' }),
        el('span', { raw: F('Grid {0} mm · snap {1}', state.step, T(state.snap ? 'on' : 'off')) }),
        el('span', { text: Math.round(state.zoom * 100) + '%' })
      ]);
    }

    function renderAll(keepSide) {
      renderToolbar();
      renderBandTools();
      renderCanvas();
      if (!keepSide) renderSide(); else if (state.tab !== 'props') renderSide();
      renderStatus();
    }

    // ---- dış arayüz

    function setZoom(value) { state.zoom = clamp(Math.round(value * 20) / 20, 0.5, 4); renderAll(); }
    function setTheme(theme) {
      state.theme = theme === 'auto' ? (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light') : (theme === 'dark' ? 'dark' : 'light');
      rootEl.classList.toggle('cfx-dark', state.theme === 'dark');
    }
    function setReport(report) {
      const parsed = typeof report === 'string' ? JSON.parse(report) : clone(report || {});
      state.root = obj(parsed) || {};
      state.sel = null; state.undo = []; state.redo = []; state.dirty = false;
      renderAll();
      if (state.view === 'preview') refreshPreview();
    }

    modal.addEventListener('keydown', function (e) { if (e.key === 'Escape' && dlg.open && !expr.open) { closeDialog(); e.stopPropagation(); rootEl.focus({ preventScroll: true }); } });

    // Metin öğesine çift tıklama: ifade düzenleyici.
    pageEl.addEventListener('dblclick', function (e) {
      const item = selItem();
      if (!item || !e.target.closest || !e.target.closest('.cfx-it')) return;
      const type = item.type || 'text';
      const special = itemEditor(item);
      if (special) { special[1](item); return; }
      const key = type === 'checkbox' ? 'checked' : type === 'text' || type === 'richtext' ? 'text' : null;
      if (!key) return;
      openExpr({ title: key === 'text' ? 'Text' : 'Checked', mode: EXPR_KEYS[key], value: item[key] === null || item[key] === undefined ? '' : String(item[key]),
        commit: function (text) { setProp(item, key, text === '' && key !== 'text' ? null : text); } });
    });

    fileInput.addEventListener('change', function () {
      const file = fileInput.files && fileInput.files[0];
      if (!file) return;
      file.text().then(function (text) {
        try { setReport(text); state.status = ''; } catch (error) { state.status = 'Could not read the file: ' + error.message; }
        renderToolbar();
        fileInput.value = '';
      });
    });

    buildToolbars();
    buildToolbox();
    setTheme(opts.theme || 'auto');
    setReport(opts.report || {});
    if (opts.client && opts.reportName) opts.client.documentDefinition(opts.reportName).then(function (text) { setReport(text); }).catch(showError);
    // Kaynak verilmediyse sunucudan okunur (Fields sekmesi, sihirbaz ve ifade düzenleyici bunları kullanır).
    if (opts.client && opts.client.sources && !arr(opts.sources).length) {
      opts.client.sources().then(function (list) {
        return Promise.all(arr(list).map(function (x) { return opts.client.source(x.name).catch(function () { return null; }); }));
      }).then(function (sources) { state.sources = sources.filter(obj); renderAll(); }).catch(function () { /* kaynaksız da tasarlanır */ });
    }

    return {
      getJson: function () { return toJson(state.root); },
      setReport: setReport,
      setTheme: setTheme,
      setSources: function (sources) { state.sources = arr(sources); renderSide(); },
      setStatus: setStatus,
      /** Sunucudaki raporu açar (client gerekir). */
      load: function (name) { return opts.client.documentDefinition(name).then(function (text) { setReport(text); setStatus(''); }).catch(showError); },
      isDirty: function () { return state.dirty; },
      undo: function () { undoOrRedo(false); },
      redo: function () { undoOrRedo(true); },
      setZoom: setZoom,
      autoResult: autoResult,
      /** Önizleme yanıtı (onPreview): { id, ok, html, error, info }. */
      previewResult: previewResult,
      /** 'design' ya da 'preview'. */
      setView: setView,
      /** İfade fonksiyonları: [{ name, signature, description }]. */
      setFunctions: function (list) { state.functions = mergeFunctions(list); if (expr.open) { exprLists(); exprChanged(); } },
      /** Şablon galerisi: .cfxtemplate nesneleri (document dahil). */
      setTemplates: function (list) { state.templates = arr(list); wizard.templates = null; },
      element: rootEl,
    };
  }

  window.CanFxDesigner = { mount: mount, bandsOf: bandsOf, toJson: toJson, suggestMapping: suggestMapping, applyTemplate: applyTemplate };
})();
