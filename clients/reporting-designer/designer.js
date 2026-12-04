// designer.js: CanFx rapor tasarımcısı (.cfxreport) — bağımlılıksız, derleme adımı olmayan tarayıcı modülü.
// Kullanım: CanFxDesigner.mount(element, { report, theme, sources, onChange, onSave, onRequest })
// Tasarımcı yalnızca rapor ağacını (JSON) değiştirir; bilmediği alanlara dokunmaz, böylece yeni sürümlerin alanları kaybolmaz.
// Ölçüler milimetredir; ekrana zoom * 96 / 25.4 ile çevrilir (Rider eklentisindeki tuvalle aynı kural).
(function () {
  'use strict';

  const Icons = window.CanFxIcons;
  const MM = 96 / 25.4;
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
        const value = props[key];
        if (value === undefined || value === null) return;
        if (key === 'class') node.className = value;
        else if (key === 'text') node.textContent = value;
        else if (key === 'icon') node.innerHTML = Icons.svg(value, props.iconSize || 24); // ikonlar sabit, güvenilir metin
        else if (key === 'iconSize') return;
        else if (key === 'style') Object.assign(node.style, value);
        else if (key === 'data') Object.keys(value).forEach(function (k) { node.dataset[k] = value[k]; });
        else if (key === 'on') Object.keys(value).forEach(function (k) { node.addEventListener(k, value[k]); });
        else if (key in node && key !== 'list') node[key] = value;
        else node.setAttribute(key, value);
      });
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

  /** Bantlar basılış düzeninde: { slot, label, band, kind }. slot, bandın dosyadaki yoludur (groups[0].header ...). */
  function bandsOf(root) {
    const out = [];
    function add(slot, label, value, kind) {
      const band = obj(value);
      if (!band) return;
      out.push({ slot: slot, label: label, band: band, kind: kind });
      arr(band.subBands).forEach(function (sub, i) { add(slot + '.subBands[' + i + ']', label + ': Sub-Band ' + (i + 1), sub, kind); });
    }
    function expression(group) { return (obj(group) && group.expression) || '?'; }
    const groups = arr(root.groups);
    add('topMargin', 'Top Margin', root.topMargin, 'page');
    add('reportHeader', 'Report Header', root.reportHeader, 'report');
    add('pageHeader', 'Page Header', root.pageHeader, 'page');
    groups.forEach(function (g, i) { add('groups[' + i + '].header', 'Group Header: ' + expression(g), obj(g) && g.header, 'group'); });
    add('detail', 'Detail', root.detail, 'detail');
    const vertical = obj(root.verticalBands);
    if (vertical) VERTICAL.forEach(function (v) { add('verticalBands.' + v[0], v[1], vertical[v[0]], 'detail'); });
    arr(root.detailReports).forEach(function (entry, i) {
      const report = obj(entry) && obj(entry.report);
      if (!report) return;
      const name = 'Detail Report ' + (entry.name || report.dataSource || (i + 1));
      const prefix = 'detailReports[' + i + '].report';
      const child = arr(report.groups);
      add(prefix + '.reportHeader', name + ': Header', report.reportHeader, 'report');
      child.forEach(function (g, k) { add(prefix + '.groups[' + k + '].header', name + ': Group Header: ' + expression(g), obj(g) && g.header, 'group'); });
      add(prefix + '.detail', name + ': Detail', report.detail, 'detail');
      for (let k = child.length - 1; k >= 0; k--) add(prefix + '.groups[' + k + '].footer', name + ': Group Footer: ' + expression(child[k]), obj(child[k]) && child[k].footer, 'group');
      add(prefix + '.reportFooter', name + ': Footer', report.reportFooter, 'report');
      add(prefix + '.noData', name + ': No Data', report.noData, 'page');
    });
    for (let i = groups.length - 1; i >= 0; i--) add('groups[' + i + '].footer', 'Group Footer: ' + expression(groups[i]), obj(groups[i]) && groups[i].footer, 'group');
    add('reportFooter', 'Report Footer', root.reportFooter, 'report');
    add('pageFooter', 'Page Footer', root.pageFooter, 'page');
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
    return tool ? tool[1] : (item.type || 'Item');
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
    ['width', 'Width', 'num'], ['height', 'Height', 'num'],
    ['marginLeft', 'Margin left', 'num'], ['marginTop', 'Margin top', 'num'], ['marginRight', 'Margin right', 'num'], ['marginBottom', 'Margin bottom', 'num'],
  ]]];

  // ------------------------------------------------------------------ tasarımcı

  function mount(host, options) {
    const opts = options || {};
    const state = {
      root: {}, sel: null, zoom: 1, snap: true, step: 1, undo: [], redo: [], tab: 'props', clip: null,
      allProps: false, sources: arr(opts.sources), status: '', theme: 'light', dirty: false,
    };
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
    const fileInput = el('input', { type: 'file', accept: '.cfxreport,.json,application/json', style: { display: 'none' } });

    const rootEl = el('div', { class: 'cfx', tabIndex: 0 }, [
      toolRow, formatRow,
      el('div', { class: 'cfx-main' }, [
        el('nav', { class: 'cfx-up cfx-toolbox', 'aria-label': 'Toolbox' }, [
          el('h2', { class: 'cfx-bar', text: 'Toolbox' }), toolList,
          el('h2', { class: 'cfx-bar', text: 'Bands' }), bandTools,
        ]),
        deskEl,
        el('aside', { class: 'cfx-up cfx-side' }, [tabsEl, targetEl, paneEl]),
      ]),
      statusEl, fileInput,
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
      change();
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
      mutate(function () { itemsOf(band.band).splice(state.sel.index, 1); state.sel = { slot: band.slot }; });
    }
    function copySelected() { const item = selItem(); if (item) state.clip = clone(item); renderToolbar(); }
    function paste() {
      const slot = currentSlot();
      if (!state.clip || !slot) return;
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
    function addGroup(expression) {
      const field = (expression || '').trim();
      if (!field) return;
      mutate(function () {
        if (!Array.isArray(state.root.groups)) state.root.groups = [];
        const header = textItem(0, 1, 80, 6, '{' + field + '}');
        header.bold = true;
        state.root.groups.push({ expression: field, header: { height: 8, items: [header] }, footer: { height: 8, items: [] } });
        state.sel = { slot: 'groups[' + (state.root.groups.length - 1) + '].header' };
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
      // Sunucu saklı raporu basar: kaydedilmemiş değişiklikler çıktıya girmez, bu yüzden önce kaydetmek gerekir.
      if (state.dirty) { setStatus('Save the report first: export uses the saved report.'); return; }
      setStatus('Exporting ' + (EXPORT_LABELS[format] || format) + '\u2026');
      opts.client.exportDocument(state.root.name, { format: format }).then(function (file) {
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

    function buildToolbars() {
      setKids(toolRow, [
        titleEl,
        opts.onSave ? null : tool('Open', 'Open a .cfxreport file', function () { fileInput.click(); }),
        tool('Save', opts.onSave || opts.client ? 'Save' : 'Download the report file', save),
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
        tool('Zoom in', 'Zoom in', function () { setZoom(state.zoom + 0.25); }),
        sep(),
        tool('Preview', 'Preview', request('preview'), hasHost),
        tool('Validate', 'Validate', request('validate'), hasHost),
        tool('Wizard', 'Report wizard', request('wizard'), hasHost),
        tool('Data source', 'Data source', request('dataSource'), hasHost),
        tool('Parameters', 'Parameters', request('parameters'), hasHost),
        tool('Filter', 'Filter', request('filter'), hasHost),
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
        el('div', { class: 'cfx-grow' }),
        opts.themeToggle === false ? null : el('button', { class: 'cfx-btn', text: 'Light / Dark', on: { click: function () { setTheme(state.theme === 'dark' ? 'light' : 'dark'); } } })
      ]);
    }

    function renderToolbar() {
      buttons.forEach(function (b) {
        if (b.enabled) b.node.disabled = !b.enabled();
        if (b.pressed) b.node.classList.toggle('cfx-on', !!b.pressed());
      });
      const item = selItem();
      sizeInput.disabled = !isTextItem();
      sizeInput.value = item && isTextItem() ? num(item, 'fontSize', 9) : '';
      titleEl.textContent = (state.root.name || 'Report') + '.cfxreport';
      chipEl.textContent = state.status || (state.root.dataSource ? 'Data source: ' + state.root.dataSource : 'No data source');
    }

    // ---- araç kutusu

    function buildToolbox() {
      setKids(toolList, TOOLS.map(function (t) {
        return el('button', { class: 'cfx-tool', title: 'Click to add to the selected band, or drag onto a band', data: { type: t[0] } }, [
          el('span', { icon: t[2], style: { display: 'flex' } }), t[1],
        ]);
      }));
    }
    function renderBandTools() {
      const missing = FIXED_BANDS.filter(function (b) { return !obj(state.root[b[0]]); });
      const picker = el('select', { class: 'cfx-field', 'aria-label': 'Band to add' }, missing.map(function (b) { return el('option', { value: b[0], text: b[1] }); }));
      const field = el('input', { class: 'cfx-field', type: 'text', placeholder: 'Field to group by', 'aria-label': 'Field to group by' });
      function group() { addGroup(field.value); }
      field.addEventListener('keydown', function (e) { if (e.key === 'Enter') group(); e.stopPropagation(); });
      setKids(bandTools, [
        el('div', { class: 'cfx-inline' }, [picker, el('button', { class: 'cfx-btn', text: 'Add', disabled: !missing.length, on: { click: function () { addFixedBand(picker.value); } } })]),
        el('div', { class: 'cfx-inline' }, [field, el('button', { class: 'cfx-btn', text: 'Group', on: { click: group } })])
      ]);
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
          rowEl.appendChild(el('div', { class: 'cfx-td', text: cell.text || '', style: { width: px(width * scale) + 'px', fontWeight: cell.bold ? '700' : '', background: cell.background || '', color: cell.color || '' } }));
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
        node.appendChild(el('span', { text: text }));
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
      const rows = [el('div', { class: 'cfx-ruler' }, [el('div', { class: 'cfx-ruler-corner', text: (page.size || 'A4') + ' · mm' }), scale])];
      Object.keys(bodyBySlot).forEach(function (k) { delete bodyBySlot[k]; });
      const grid = px(5);
      bands().forEach(function (entry) {
        const selectedBand = !!state.sel && state.sel.slot === entry.slot;
        const body = el('div', { class: 'cfx-body', style: { width: px(width) + 'px', height: Math.max(px(num(entry.band, 'height', 0)), 6) + 'px', backgroundSize: grid + 'px ' + grid + 'px' } });
        if (entry.band.background) body.style.backgroundColor = entry.band.background;
        arr(entry.band.items).forEach(function (item, index) {
          if (obj(item)) body.appendChild(itemEl(item, index, selectedBand && state.sel.index === index));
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
        if (!state.sel || state.sel.slot !== slot || state.sel.index !== index) { state.sel = { slot: slot, index: index }; renderAll(); }
        const box = selectedNode().getBoundingClientRect();
        drag = {
          mode: handle ? 'resize' : 'move', dir: handle ? handle.dataset.dir : null, slot: slot, index: index, sx: e.clientX, sy: e.clientY,
          original: { x: num(item, 'x'), y: num(item, 'y'), w: num(item, 'width', 10), h: num(item, 'height', 0) },
          grabY: e.clientY - box.top, before: JSON.stringify(state.root),
        };
        return;
      }
      select({ slot: slot });
    });
    deskEl.addEventListener('pointerdown', function (e) { if (e.target === deskEl) { rootEl.focus({ preventScroll: true }); select(null); } });

    toolList.addEventListener('pointerdown', function (e) {
      const button = e.target.closest('.cfx-tool');
      if (!button || e.button !== 0) return;
      drag = { mode: 'place', type: button.dataset.type, source: button, sx: e.clientX, sy: e.clientY };
    });

    window.addEventListener('pointermove', function (e) {
      if (!drag) return;
      if (drag.mode === 'place') { markDrop(bodyAt(e.clientX, e.clientY)); return; }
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
        const target = bodyAt(e.clientX, e.clientY);
        if (target) {
          const box = target.node.getBoundingClientRect();
          addItem(d.type, target.slot, snapMm(toMm(e.clientX - box.left), e.altKey), snapMm(toMm(e.clientY - box.top), e.altKey));
        } else if (e.target.closest && e.target.closest('.cfx-tool') === d.source) {
          const slot = currentSlot();
          if (slot) addItem(d.type, slot, 2, 1);
        }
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
      let handled = true;
      if (mod && key === 'z') { if (e.shiftKey) restore(state.redo, state.undo); else restore(state.undo, state.redo); }
      else if (mod && key === 'y') restore(state.redo, state.undo);
      else if (mod && key === 'c') copySelected();
      else if (mod && key === 'x') { copySelected(); removeSelected(); }
      else if (mod && key === 'v') paste();
      else if (mod && key === 'd') { copySelected(); paste(); }
      else if (mod && key === 's') save();
      else if (key === 'delete' || key === 'backspace') removeSelected();
      else if (key === 'escape') select(null);
      else if (key.indexOf('arrow') === 0 && selItem()) {
        const item = selItem(), amount = (e.shiftKey ? 5 : 1) * state.step, width = contentWidth(state.root);
        mutate(function () {
          if (key === 'arrowleft') item.x = round3(Math.max(0, num(item, 'x') - amount));
          if (key === 'arrowright') item.x = round3(Math.min(Math.max(0, width - num(item, 'width', 10)), num(item, 'x') + amount));
          if (key === 'arrowup') item.y = round3(Math.max(0, num(item, 'y') - amount));
          if (key === 'arrowdown') item.y = round3(num(item, 'y') + amount);
        });
      } else handled = false;
      if (handled) e.preventDefault();
    });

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
      if (kind !== 'color') return [input];
      const hex = /^#[0-9a-f]{6}$/i.test(value || '') ? value : '#ffffff';
      return [el('input', { type: 'color', value: hex, 'aria-label': def[1] + ' picker', on: { change: function (e) { input.value = e.target.value; commit(e.target.value); } } }), input];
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
      } else if (band) {
        rows = propRows(band.band, BAND_PROPS, ['height']);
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
        rows.push(el('h3', { class: 'cfx-cat', text: (source.caption || source.name) + (source.name === state.root.dataSource ? ' (report source)' : '') }));
        arr(source.fields).forEach(function (field) {
          rows.push(el('button', { class: 'cfx-node', title: 'Add {' + field.name + '} to the selected band', on: { click: function () {
            const slot = currentSlot();
            if (slot) addItem('text', slot, 2, 1, textItem(0, 0, 40, 6, '{' + field.name + '}'));
          } } }, [el('span', { text: field.name }), el('span', { class: 'cfx-grow' }), el('span', { text: field.type || '' })]));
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
      targetEl.textContent = item ? typeLabel(item) + (item.text ? ': ' + String(item.text).split('\n')[0] : '') + ' (' + band.label + ')' : band ? band.label : 'Report: ' + (state.root.name || '');
      if (state.tab === 'fields') renderFields();
      else if (state.tab === 'explorer') renderExplorer();
      else renderProps();
    }

    function renderStatus() {
      const band = selBand(), item = selItem();
      const where = item
        ? typeLabel(item) + ' · x ' + round3(num(item, 'x')) + ', y ' + round3(num(item, 'y')) + ' · ' + round3(num(item, 'width')) + ' × ' + round3(num(item, 'height')) + ' mm'
        : band ? band.label + ' · height ' + round3(num(band.band, 'height')) + ' mm' : 'Nothing selected';
      const groups = arr(state.root.groups).map(function (g) { return obj(g) && g.expression; }).filter(Boolean);
      setKids(statusEl, [
        el('span', { text: where }),
        el('span', { text: 'Groups: ' + (groups.length ? groups.join(', ') : 'none') }),
        el('div', { class: 'cfx-grow' }),
        el('span', { text: 'Grid ' + state.step + ' mm · snap ' + (state.snap ? 'on' : 'off') }),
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

    function setZoom(value) { state.zoom = clamp(Math.round(value * 4) / 4, 0.5, 4); renderAll(); }
    function setTheme(theme) {
      state.theme = theme === 'auto' ? (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light') : (theme === 'dark' ? 'dark' : 'light');
      rootEl.classList.toggle('cfx-dark', state.theme === 'dark');
    }
    function setReport(report) {
      const parsed = typeof report === 'string' ? JSON.parse(report) : clone(report || {});
      state.root = obj(parsed) || {};
      state.sel = null; state.undo = []; state.redo = []; state.dirty = false;
      renderAll();
    }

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

    return {
      getJson: function () { return toJson(state.root); },
      setReport: setReport,
      setTheme: setTheme,
      setSources: function (sources) { state.sources = arr(sources); renderSide(); },
      setStatus: setStatus,
      /** Sunucudaki raporu açar (client gerekir). */
      load: function (name) { return opts.client.documentDefinition(name).then(function (text) { setReport(text); setStatus(''); }).catch(showError); },
      isDirty: function () { return state.dirty; },
      element: rootEl,
    };
  }

  window.CanFxDesigner = { mount: mount, bandsOf: bandsOf, toJson: toJson };
})();
