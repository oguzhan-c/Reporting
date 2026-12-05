// sample.js: tasarımcıyı tek başına denemek için küçük bir örnek rapor ve veri kaynağı (index.html kullanır).
window.CanFxSample = {
  report: {
    schemaVersion: 1, name: 'Markalar', title: 'Markalar', dataSource: 'brands',
    page: { size: 'A4', orientation: 'Portrait', marginLeft: 15, marginTop: 15, marginRight: 15, marginBottom: 15 },
    reportHeader: { height: 14, items: [
      { type: 'text', text: 'Markalar', x: 0, y: 2, width: 105, height: 10, fontSize: 16, bold: true },
      { type: 'text', text: 'Brand list', x: 140, y: 4, width: 40, height: 6, align: 'Right' }
    ] },
    pageHeader: { height: 8, items: [
      { type: 'text', text: 'Name', x: 0, y: 1, width: 70, height: 6, bold: true, background: '#dbe6fa' },
      { type: 'text', text: 'Country', x: 70, y: 1, width: 55, height: 6, bold: true, background: '#dbe6fa' },
      { type: 'text', text: 'Product count', x: 125, y: 1, width: 55, height: 6, bold: true, background: '#dbe6fa', align: 'Right' }
    ] },
    groups: [{
      expression: '[country]',
      header: { height: 8, items: [{ type: 'text', text: '{[country]}', x: 0, y: 1, width: 80, height: 6, bold: true }] },
      footer: { height: 8, items: [{ type: 'text', text: '{Sum([productCount])}', x: 125, y: 1, width: 55, height: 6, bold: true, align: 'Right' }] }
    }],
    detail: { height: 7, items: [
      { type: 'text', text: '{[name]}', x: 0, y: 0.5, width: 70, height: 6 },
      { type: 'text', text: '{[country]}', x: 70, y: 0.5, width: 55, height: 6 },
      { type: 'text', text: '{[productCount]}', x: 125, y: 0.5, width: 55, height: 6, align: 'Right' }
    ] },
    reportFooter: { height: 22, items: [
      { type: 'line', x: 0, y: 1, width: 180, height: 0 },
      { type: 'text', text: 'Total brands: {Count()}', x: 0, y: 3, width: 80, height: 6 },
      { type: 'chart', x: 100, y: 3, width: 80, height: 18, kind: 'Column', category: 'Country', series: [{ value: 'Count()' }] }
    ] },
    pageFooter: { height: 8, items: [{ type: 'pageinfo', x: 140, y: 1, width: 40, height: 6, kind: 'NumberOfTotal', align: 'Right' }] }
  },
  sources: [{ name: 'brands', caption: 'Brands', fields: [
    { name: 'name', type: 'String', caption: 'Name' }, { name: 'country', type: 'String', caption: 'Country' }, { name: 'productCount', type: 'Number', caption: 'Product count', format: 'N0' }, { name: 'isActive', type: 'Boolean', caption: 'Active' }, { name: 'createdDate', type: 'Date', caption: 'Created' }
  ] }]
};

// ------------------------------------------------------------------ görüntüleyici için sahte sunucu (viewer.html kullanır)
// Gerçek uygulamada bunun yerine CanFxReporting.createClient({ baseUrl: '/api/reporting' }) verilir.
(function () {
  const SUBS = [];
  const COUNTRIES = ['Germany', 'Italy', 'Japan', 'Türkiye', 'United States'];
  const NAMES = ['Aster', 'Borea', 'Cinder', 'Delta', 'Ember', 'Fjord', 'Glint', 'Harbor', 'Indigo', 'Juniper', 'Kestrel', 'Lumen', 'Meridian', 'Nimbus'];
  const rows = [];
  COUNTRIES.forEach(function (country, c) {
    NAMES.forEach(function (name, n) { rows.push({ name: name + ' ' + country.slice(0, 3).toUpperCase(), country: country, count: ((c + 3) * (n + 5) * 7) % 90 + 4 }); });
  });

  function text(x, y, width, height, value, extra) {
    return Object.assign({ type: 'text', x: x, y: y, width: width, height: height, lines: [String(value)], fontSize: 9, bold: false, italic: false, color: '#0f2147',
      align: 'Left', verticalAlign: 'Middle', lineHeight: 11, padding: 2, borderWidth: 0, borderColor: '#000000', borderTop: false, borderRight: false, borderBottom: false, borderLeft: false }, extra || {});
  }

  /** Sayfalanmış belge (ölçüler punto, A4): sunucunun PrintedDocument yanıtıyla aynı biçim. */
  function print(parameters) {
    const country = parameters && parameters.country, minimum = Number(parameters && parameters.minProducts) || 0;
    const data = rows.filter(function (r) { return (!country || r.country === country) && r.count >= minimum; });
    const W = 595, H = 842, M = 42, CW = W - 2 * M, ROW = 16, BOTTOM = H - M - 24;
    const pages = [], bookmarks = [];
    let page = null, y = 0, last = null;
    function newPage() {
      page = { number: pages.length + 1, elements: [] };
      pages.push(page);
      y = M;
      if (pages.length === 1) {
        page.elements.push(text(M, y, 300, 26, 'Markalar', { fontSize: 18, bold: true, lineHeight: 22 }));
        page.elements.push(text(M + CW - 160, y + 6, 160, 14, new Date().toISOString().slice(0, 10), { align: 'Right' }));
        y += 34;
      }
      const head = { bold: true, background: '#dbe6fa', borderWidth: 0.5, borderColor: '#7c93b8', borderBottom: true };
      page.elements.push(text(M, y, 220, ROW, 'Name', head));
      page.elements.push(text(M + 220, y, 170, ROW, 'Country', head));
      page.elements.push(text(M + 390, y, CW - 390, ROW, 'Product count', Object.assign({ align: 'Right' }, head)));
      y += ROW + 2;
    }
    newPage();
    let subtotal = 0, total = 0;
    function closeGroup() {
      if (last === null) return;
      page.elements.push({ type: 'line', x: M + 390, y: y + 1, width: CW - 390, height: 0, color: '#12306b', thickness: 0.75 });
      page.elements.push(text(M + 390, y + 2, CW - 390, ROW, subtotal, { bold: true, align: 'Right' }));
      y += ROW + 8;
      subtotal = 0;
    }
    data.forEach(function (r) {
      if (y > BOTTOM - ROW * 3) newPage();
      if (r.country !== last) {
        closeGroup();
        if (y > BOTTOM - ROW * 4) newPage();
        bookmarks.push({ text: r.country, page: page.number, y: y, children: [] });
        page.elements.push(text(M, y, CW, ROW, r.country, { bold: true, fontSize: 10, anchor: r.country }));
        y += ROW;
        last = r.country;
      }
      page.elements.push(text(M, y, 220, ROW, r.name));
      page.elements.push(text(M + 220, y, 170, ROW, r.country));
      page.elements.push(text(M + 390, y, CW - 390, ROW, r.count, { align: 'Right' }));
      y += ROW;
      subtotal += r.count; total += r.count;
    });
    closeGroup();
    page.elements.push({ type: 'rectangle', x: M, y: y + 4, width: CW, height: 22, fill: '#eef4ff', borderColor: '#7c93b8', borderWidth: 0.5 });
    page.elements.push(text(M + 4, y + 7, 300, ROW, 'Total brands: ' + data.length, { bold: true }));
    page.elements.push(text(M + 390, y + 7, CW - 394, ROW, total, { bold: true, align: 'Right' }));
    pages.forEach(function (p) {
      p.elements.push({ type: 'line', x: M, y: H - M - 14, width: CW, height: 0, color: '#9db1d6', thickness: 0.5 });
      p.elements.push(text(M, H - M - 12, CW, 12, 'Page ' + p.number + ' of ' + pages.length, { align: 'Right', fontSize: 8, color: '#3d5280' }));
    });
    return { pageWidth: W, pageHeight: H, pages: pages, title: 'Markalar', rowCount: data.length, margins: { left: M, top: M, right: M, bottom: M }, bookmarks: bookmarks };
  }

  const info = {
    name: 'Markalar', title: 'Markalar', dataSource: 'brands', languages: ['tr-TR'],
    parameters: [
      { name: 'country', type: 'String', caption: 'Country', allowNull: true, options: COUNTRIES.map(function (c) { return { value: c }; }) },
      { name: 'minProducts', type: 'Number', numberKind: 'Integer', caption: 'Minimum product count', allowNull: true, defaultValue: 0 },
    ],
  };
  function later(value) { return new Promise(function (resolve) { setTimeout(function () { resolve(value); }, 150); }); }

  window.CanFxSample.client = {
    documents: function () { return later([info]); },
    document: function () { return later(info); },
    documentPages: function (name, request) { return later(print(request && request.parameters)); },
    documentFormats: function () { return later(['Pdf', 'Html', 'Xlsx', 'Docx', 'Csv']); },
    documentParameterOptions: function () { return later([]); },
    saveDocument: function () { return later({}); },
    documentDefinition: function () { return later(JSON.stringify(window.CanFxSample.report)); },
    // Sahte sunucu dosya üretemez: yalnızca akışı göstermek için küçük bir metin dosyası döner.
    subscriptions: function () { return later(SUBS.slice()); },
    createSubscription: function (x) { const made = Object.assign({ id: 'demo-' + (SUBS.length + 1), nextRunAt: new Date(Date.now() + 864e5).toISOString(), lastError: null }, x); SUBS.push(made); return later(made); },
    updateSubscription: function (id, x) { const at = SUBS.findIndex(function (y) { return y.id === id; }); SUBS[at] = Object.assign({}, SUBS[at], x); return later(SUBS[at]); },
    deleteSubscription: function (id) { const at = SUBS.findIndex(function (y) { return y.id === id; }); if (at >= 0) SUBS.splice(at, 1); return later(null); },
    exportDocument: function (name, request) {
      if (request.format === 'Html') return later({ blob: new Blob([window.CanFxSample.previewHtml(name)], { type: 'text/html' }), fileName: name + '.html', format: 'Html' });
      const note = 'Demo: a real CanFx.Reporting server returns the ' + request.format + ' file here.\n';
      return later({ blob: new Blob([note], { type: 'text/plain' }), fileName: name + '-demo.txt', format: request.format });
    },
  };
})();

// Sihirbazın sahte arka ucu (index.html): gerçek uygulamada raporu canfxgen report auto üretir.
window.CanFxSample.auto = function (message) {
  const source = window.CanFxSample.sources[0];
  const names = message.fields.length ? message.fields : source.fields.map(function (f) { return f.name; });
  const fields = names.map(function (n) { return source.fields.find(function (f) { return f.name === n; }); }).filter(Boolean);
  const width = 180 / fields.length;
  const columns = fields.map(function (f, i) { return { field: f.name, caption: f.caption || f.name, x: i * width, width: width }; });
  const layout = { columns: columns, groups: message.groups, groupCandidates: ['country'], totals: [], skipped: [], orientation: 'portrait', fontSize: 9 };
  const report = {
    name: 'Markalar', title: message.title || 'Markalar', dataSource: source.name, page: { size: 'A4', orientation: 'Portrait', marginLeft: 15, marginTop: 15, marginRight: 15, marginBottom: 15 },
    reportHeader: { height: 12, items: [{ type: 'text', text: message.title || 'Markalar', x: 0, y: 0, width: 180, height: 10, fontSize: 16, bold: true }] },
    pageHeader: { height: 8, items: columns.map(function (c) { return { type: 'text', text: c.caption, x: c.x, y: 1, width: c.width, height: 6, bold: true, background: '#E8EEF9' }; }) },
    groups: message.groups.map(function (g) { return { expression: '[' + g + ']', header: { height: 8, items: [{ type: 'text', text: '{[' + g + ']}', x: 0, y: 1, width: 180, height: 6, bold: true }] }, footer: null }; }),
    detail: { height: 6, items: columns.map(function (c) { return { type: 'text', text: '{[' + c.field + ']}', x: c.x, y: 0, width: c.width, height: 6 }; }) },
  };
  return { id: message.id, purpose: message.purpose, ok: true, layout: layout, report: JSON.stringify(report) };
};


// Önizleme sekmesinin sahte çıktısı (index.html): gerçek uygulamada HTML'i sunucu ya da canfxgen report preview üretir.
window.CanFxSample.previewHtml = function (name) {
  const rows = ['Aurora|Germany|12', 'Borealis|Italy|7', 'Cascade|Japan|21', 'Delta|T\u00fcrkiye|4'].map(function (r) {
    const c = r.split('|');
    return '<tr><td>' + c[0] + '</td><td>' + c[1] + '</td><td style="text-align:right">' + c[2] + '</td></tr>';
  }).join('');
  return '<!doctype html><html lang="en"><head><meta charset="utf-8"><title>' + name + '</title><style>body{margin:24px;font:13px Arial,sans-serif;color:#0f2147}' +
    'h1{font-size:20px}table{border-collapse:collapse;width:100%}td,th{padding:4px 8px;border-bottom:1px solid #cbd5e1;text-align:left}th{background:#e8eef9}</style></head>' +
    '<body><h1>' + name + '</h1><p>Demo preview: a real server renders the report here.</p><table><tr><th>Name</th><th>Country</th><th style="text-align:right">Products</th></tr>' + rows + '</table></body></html>';
};
