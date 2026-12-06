// pivot-sample.js: pivot.html için sahte sunucu. Küçük bir satış tablosunu bellekte özetler; gerçek hesap CanFx.Reporting'dedir.
// Yalnızca denemek içindir: Toplam / Adet / Ortalama / En küçük / En büyük / Farklı değer sayısı ve temel filtreler.
(function () {
  'use strict';

  const CATEGORIES = { 'Çay': 'İçecek', 'Kahve': 'İçecek', 'Ayran': 'İçecek', 'Lokum': 'Şekerleme', 'Çikolata': 'Şekerleme', 'Tuz': 'Çeşni', 'Pul biber': 'Çeşni' };
  const COUNTRIES = ['TR', 'DE', 'FR', 'NL'];
  const PRODUCTS = Object.keys(CATEGORIES);
  const ROWS = [];
  let seed = 7;
  function random() { seed = (seed * 1103515245 + 12345) % 2147483648; return seed / 2147483648; }
  for (let i = 0; i < 400; i++) {
    const product = PRODUCTS[Math.floor(random() * PRODUCTS.length)];
    const month = 1 + Math.floor(random() * 12), year = 2024 + Math.floor(random() * 2);
    const quantity = 1 + Math.floor(random() * 20);
    ROWS.push({
      category: CATEGORIES[product], product: product, country: COUNTRIES[Math.floor(random() * COUNTRIES.length)],
      orderDate: year + '-' + String(month).padStart(2, '0') + '-' + String(1 + Math.floor(random() * 28)).padStart(2, '0'),
      quantity: quantity, amount: Math.round(quantity * (5 + random() * 40) * 100) / 100, shipped: random() > 0.2,
    });
  }

  const FIELDS = [
    { name: 'category', type: 'String', caption: 'Kategori' }, { name: 'product', type: 'String', caption: 'Ürün' },
    { name: 'country', type: 'String', caption: 'Ülke' }, { name: 'orderDate', type: 'Date', caption: 'Sipariş tarihi' },
    { name: 'quantity', type: 'Number', caption: 'Adet', format: 'N0' }, { name: 'amount', type: 'Number', caption: 'Tutar', format: 'N2' },
    { name: 'shipped', type: 'Boolean', caption: 'Gönderildi' },
  ];
  const MONTHS = ['Ocak', 'Şubat', 'Mart', 'Nisan', 'Mayıs', 'Haziran', 'Temmuz', 'Ağustos', 'Eylül', 'Ekim', 'Kasım', 'Aralık'];

  function keyOf(row, dimension) {
    const value = row[dimension.field];
    switch (dimension.dateGrouping) {
      case 'Year': return Number(String(value).slice(0, 4));
      case 'YearMonth': return String(value).slice(0, 7);
      case 'Month': return Number(String(value).slice(5, 7));
      case 'Quarter': return Math.ceil(Number(String(value).slice(5, 7)) / 3);
      case 'YearQuarter': return String(value).slice(0, 4) + '-Ç' + Math.ceil(Number(String(value).slice(5, 7)) / 3);
      default: return value;
    }
  }
  function labelOf(key, dimension) {
    if (dimension.dateGrouping === 'Month') return MONTHS[key - 1];
    if (dimension.dateGrouping === 'Quarter') return key + '. çeyrek';
    if (typeof key === 'boolean') return key ? 'Evet' : 'Hayır';
    return String(key);
  }

  function matches(row, filter) {
    const value = row[filter.field], v = filter.values || [];
    switch (filter.operator) {
      case 'Equal': return value === v[0];
      case 'NotEqual': return value !== v[0];
      case 'GreaterThan': return value > v[0];
      case 'GreaterThanOrEqual': return value >= v[0];
      case 'LessThan': return value < v[0];
      case 'LessThanOrEqual': return value <= v[0];
      case 'Between': return value >= v[0] && value <= v[1];
      case 'In': return v.indexOf(value) >= 0;
      case 'NotIn': return v.indexOf(value) < 0;
      case 'Contains': return String(value).toLowerCase().indexOf(String(v[0]).toLowerCase()) >= 0;
      case 'StartsWith': return String(value).toLowerCase().indexOf(String(v[0]).toLowerCase()) === 0;
      case 'IsNull': return value === null || value === undefined;
      case 'IsNotNull': return value !== null && value !== undefined;
      default: return true;
    }
  }

  function aggregate(rows, measure) {
    if (measure.aggregate === 'Count' || !measure.field) return rows.length;
    const values = rows.map(function (r) { return r[measure.field]; }).filter(function (v) { return v !== null && v !== undefined; });
    if (measure.aggregate === 'CountDistinct') return new Set(values).size;
    if (values.length === 0) return null;
    const numbers = values.map(Number);
    switch (measure.aggregate) {
      case 'Average': return numbers.reduce(function (a, b) { return a + b; }, 0) / numbers.length;
      case 'Min': return Math.min.apply(null, numbers);
      case 'Max': return Math.max.apply(null, numbers);
      default: return numbers.reduce(function (a, b) { return a + b; }, 0);
    }
  }

  /** Bir eksenin başlıkları: satırlarda grup başlığı çocuklarından önce, sütunlarda ara toplam çocuklarından sonra gelir. */
  function headers(rows, dimensions, options) {
    const out = [];
    function walk(subset, level, keys, labels) {
      if (level === dimensions.length) return;
      const dimension = dimensions[level];
      const groups = new Map();
      subset.forEach(function (row) {
        const key = keyOf(row, dimension);
        if (!groups.has(key)) groups.set(key, []);
        groups.get(key).push(row);
      });
      const sorted = Array.from(groups.keys()).sort(function (a, b) { return a > b ? 1 : a < b ? -1 : 0; });
      if (dimension.sort === 'KeyDescending') sorted.reverse();
      sorted.forEach(function (key) {
        const k = keys.concat([key]), l = labels.concat([labelOf(key, dimension)]);
        const leaf = level === dimensions.length - 1;
        const header = { level: level + 1, kind: leaf ? 'Item' : 'Group', keys: k, labels: l, label: l[l.length - 1], rows: groups.get(key) };
        if (leaf) out.push(header);
        else if (options.groupFirst) {
          if (options.subtotals) out.push(header);
          walk(groups.get(key), level + 1, k, l);
        } else {
          walk(groups.get(key), level + 1, k, l);
          if (options.subtotals) out.push(header);
        }
      });
    }
    walk(rows, 0, [], []);
    if (options.grandTotal || dimensions.length === 0) out.push({ level: 0, kind: 'GrandTotal', keys: [], labels: [], label: 'Toplam', rows: rows });
    return out;
  }

  function axes(definition, parameters) {
    const rowDimensions = definition.rows || [], columnDimensions = definition.columns || [], measures = definition.measures || [];
    // Parametreye bağlı filtre değerini parametreden alır; değer verilmemişse (isteğe bağlı) uygulanmaz
    const filters = (definition.filters || []).map(function (f) {
      if (!f.parameter) return f;
      const value = (parameters || {})[f.parameter];
      return value === undefined || value === null || value === '' ? null : Object.assign({}, f, { values: [value] });
    }).filter(Boolean);
    const matched = ROWS.filter(function (row) { return filters.every(function (f) { return matches(row, f); }); });
    const rows = headers(matched, rowDimensions, { groupFirst: true, subtotals: definition.showSubtotals !== false, grandTotal: definition.showRowGrandTotal !== false });
    const columns = headers(matched, columnDimensions, { groupFirst: false, subtotals: definition.showSubtotals !== false, grandTotal: definition.showColumnGrandTotal !== false });
    return { rowDimensions: rowDimensions, columnDimensions: columnDimensions, measures: measures, matched: matched, rows: rows, columns: columns };
  }

  /** Hücrenin ham satırları: başlık anahtarlarıyla eşleşen satır ve sütun kümelerinin kesişimi. */
  function drillDown(request) {
    const a = axes(request.definition || {}, request.parameters);
    function pick(list, keys) {
      const wanted = JSON.stringify(keys || []);
      const header = list.find(function (h) { return JSON.stringify(h.keys) === wanted; });
      return header ? header.rows : (keys || []).length === 0 ? a.matched : [];
    }
    const inColumn = new Set(pick(a.columns, request.columnKeys));
    const cell = pick(a.rows, request.rowKeys).filter(function (row) { return inColumn.has(row); });
    if (request.sortField) {
      const field = request.sortField, sign = request.sortDescending ? -1 : 1;
      cell.sort(function (x, y) { return x[field] > y[field] ? sign : x[field] < y[field] ? -sign : 0; });
    }
    const offset = Math.max(0, request.offset || 0), limit = Math.max(1, request.limit || 100);
    return {
      fields: FIELDS, totalCount: cell.length, offset: offset, limit: limit,
      rows: cell.slice(offset, offset + limit).map(function (row) { return FIELDS.map(function (f) { return row[f.name]; }); }),
    };
  }

  function run(definition, parameters) {
    const a = axes(definition, parameters);
    const rowDimensions = a.rowDimensions, columnDimensions = a.columnDimensions, measures = a.measures, matched = a.matched, rows = a.rows, columns = a.columns;
    const values = rows.map(function (r) {
      const inRow = new Set(r.rows);
      const line = [];
      columns.forEach(function (c) {
        const cell = c.rows.filter(function (x) { return inRow.has(x); });
        measures.forEach(function (m) { line.push(cell.length === 0 ? null : aggregate(cell, m)); });
      });
      return line;
    });
    function strip(h) { return { level: h.level, kind: h.kind, keys: h.keys, labels: h.labels, label: h.label }; }
    function dimension(d) { return { field: d.field, caption: d.caption || d.field, dateGrouping: d.dateGrouping || 'None' }; }
    return {
      title: definition.title || null, rowDimensions: rowDimensions.map(dimension), columnDimensions: columnDimensions.map(dimension),
      measures: measures.map(function (m) { return { name: m.name, caption: m.caption || m.name, aggregate: m.aggregate, display: m.display || 'Value', format: m.format }; }),
      rows: rows.map(strip), columns: columns.map(strip), values: values,
      sourceRowCount: ROWS.length, matchedRowCount: matched.length, mode: 'memory',
    };
  }

  let saved = [];
  let nextId = 1;
  function later(value) { return new Promise(function (resolve) { setTimeout(function () { resolve(JSON.parse(JSON.stringify(value))); }, 60); }); }
  function store(request, id) {
    const report = { id: id || String(nextId++), name: request.name, description: request.description, dataSource: request.definition.dataSource, isShared: !!request.isShared, isOwner: true, canEdit: true, ownerName: 'Sen', updatedAt: new Date().toISOString(), createdAt: new Date().toISOString(), definition: request.definition };
    saved = saved.filter(function (r) { return r.id !== report.id; }).concat([report]);
    return report;
  }

  const SALES = { rows: [{ field: 'category' }], columns: [], measures: [{ field: 'amount', aggregate: 'Sum', name: 'm1', caption: 'Tutar', format: 'N2' }] };

  window.CanFxPivotSample = {
    rows: ROWS,
    client: {
      sources: function () { return later([{ name: 'sales', caption: 'Satışlar' }]); },
      source: function () { return later({ name: 'sales', caption: 'Satışlar', fields: FIELDS }); },
      run: function (definition, parameters) { return later(run(definition, parameters)); },
      validate: function () { return later({ valid: true, errors: [] }); },
      drillDown: function (request) { return later(drillDown(request)); },
      exportReport: function () { return Promise.reject(new Error('Sahte sunucu dosya üretmez; gerçek çıktı için CanFx.Reporting sunucusuna bağlan.')); },
      savedReports: function () { return later(saved); },
      savedReport: function (id) { return later(saved.find(function (r) { return r.id === id; })); },
      createReport: function (request) { return later(store(request)); },
      updateReport: function (id, request) { return later(store(request, id)); },
      deleteReport: function (id) { saved = saved.filter(function (r) { return r.id !== id; }); return later(null); },
      runDashboard: function () {
        return later({ name: 'ozet', title: 'Satış özeti', widgets: [
          { name: 'ciro', title: 'Ciro', kind: 'Kpi', chart: 'Bar', width: 3, height: 1, measure: 0, result: run({ measures: SALES.measures }) },
          { name: 'adet', title: 'Sipariş satırı', kind: 'Kpi', chart: 'Bar', width: 3, height: 1, measure: 0, result: run({ measures: [{ field: null, aggregate: 'Count', name: 'm1', caption: 'Adet', format: 'N0' }] }) },
          { name: 'kategori', title: 'Kategoriye göre', kind: 'Chart', chart: 'Pie', width: 6, height: 3, measure: 0, result: run(SALES) },
          { name: 'ay', title: 'Aylara göre', kind: 'Chart', chart: 'Line', width: 6, height: 3, measure: 0, result: run({ rows: [{ field: 'orderDate', dateGrouping: 'YearMonth' }], measures: SALES.measures }) },
          { name: 'ulke', title: 'Ülke × kategori', kind: 'Table', chart: 'Bar', width: 6, height: 3, measure: 0, result: run({ rows: [{ field: 'country', caption: 'Ülke' }], columns: [{ field: 'category', caption: 'Kategori' }], measures: SALES.measures }) },
        ] });
      },
    },
    definition: { rows: [{ field: 'category' }, { field: 'product' }], columns: [{ field: 'orderDate', dateGrouping: 'Year' }], measures: [{ field: 'amount', aggregate: 'Sum', name: 'm1' }] },
  };
})();
