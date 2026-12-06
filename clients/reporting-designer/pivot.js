// pivot.js: CanFx pivot raporları — tasarımcı, tablo, grafik ve gösterge paneli. Bağımlılıksız tarayıcı modülü.
// Kullanım:
//   CanFxPivot.mount(element, { client, source, report, locale: 'tr', culture: 'tr-TR', currency: 'TRY', theme: 'auto' })
//   CanFxPivot.table(result, { culture })            → <div> (sonucu tek başına tablo olarak gösterir)
//   CanFxPivot.chart(result, { type: 'bar' })        → <div> (sütun / çizgi / pasta)
//   CanFxPivot.dashboard(element, { client, name })  → gösterge paneli
// Hesabı sunucu yapar (POST /run); burada tanım kurulur ve sonuç çizilir.
(function () {
  'use strict';

  const Icons = window.CanFxIcons;
  const SVG_NS = 'http://www.w3.org/2000/svg';

  function arr(v) { return Array.isArray(v) ? v : []; }
  function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }

  function el(tag, props, kids) {
    const node = document.createElement(tag);
    if (props) {
      Object.keys(props).forEach(function (key) {
        const value = props[key];
        if (value === undefined || value === null) return;
        if (key === 'class') node.className = value;
        else if (key === 'text') node.textContent = value;
        else if (key === 'icon') node.innerHTML = Icons ? Icons.svg(value, 24) : ''; // ikonlar sabit, güvenilir metin
        else if (key === 'style') Object.assign(node.style, value);
        else if (key === 'on') Object.keys(value).forEach(function (k) { node.addEventListener(k, value[k]); });
        else if (key === 'data') Object.keys(value).forEach(function (k) { node.setAttribute('data-' + k, value[k]); });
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
  function setKids(node, kids) {
    node.replaceChildren.apply(node, arr(kids).filter(function (kid) { return kid !== null && kid !== undefined && kid !== false; }));
  }
  function svgEl(tag, attrs, kids) {
    const node = document.createElementNS(SVG_NS, tag);
    Object.keys(attrs || {}).forEach(function (key) {
      if (attrs[key] !== undefined && attrs[key] !== null) node.setAttribute(key, attrs[key]);
    });
    arr(kids).forEach(function (kid) {
      if (kid === null || kid === undefined || kid === false) return;
      node.appendChild(typeof kid === 'string' ? document.createTextNode(kid) : kid);
    });
    return node;
  }

  // ------------------------------------------------------------------ metinler

  const AGGREGATES = ['Sum', 'Count', 'CountDistinct', 'Average', 'Min', 'Max', 'Median', 'Percentile', 'StdDev', 'StdDevP', 'Var', 'VarP', 'First', 'Last'];
  const DISPLAYS = ['Value', 'PercentOfRowTotal', 'PercentOfColumnTotal', 'PercentOfGrandTotal', 'PercentOfParentRow', 'PercentOfParentColumn', 'RunningTotal', 'DifferenceFromPrevious', 'PercentDifferenceFromPrevious', 'Rank'];
  const GROUPINGS = ['None', 'Date', 'Year', 'YearQuarter', 'YearMonth', 'YearWeek', 'Quarter', 'Month', 'DayOfWeek', 'DayOfMonth', 'Hour'];
  const SORTS = ['KeyAscending', 'KeyDescending', 'MeasureAscending', 'MeasureDescending'];
  const OPERATORS = {
    String: ['In', 'NotIn', 'Equal', 'NotEqual', 'Contains', 'StartsWith', 'IsNull', 'IsNotNull'],
    Number: ['GreaterThanOrEqual', 'GreaterThan', 'LessThanOrEqual', 'LessThan', 'Equal', 'NotEqual', 'Between', 'In', 'IsNull', 'IsNotNull'],
    Date: ['Between', 'GreaterThanOrEqual', 'LessThanOrEqual', 'Equal', 'IsNull', 'IsNotNull'],
    Boolean: ['Equal', 'IsNull', 'IsNotNull'],
  };
  const PERCENT_DISPLAYS = ['PercentOfRowTotal', 'PercentOfColumnTotal', 'PercentOfGrandTotal', 'PercentOfParentRow', 'PercentOfParentColumn', 'PercentDifferenceFromPrevious'];

  const LABELS = {
    en: {
      pivot: 'Pivot', source: 'Data source', chooseSource: 'Choose a data source', fields: 'Fields', searchFields: 'Search fields',
      rows: 'Rows', columns: 'Columns', values: 'Values', filters: 'Filters', dropHere: 'Drag a field here', remove: 'Remove',
      caption: 'Caption', aggregate: 'Summary', display: 'Show as', format: 'Format', percentile: 'Percentile (0-1)',
      dateGrouping: 'Date grouping', rangeSize: 'Range size', firstLetter: 'Group by first letter', sort: 'Sort',
      sortByMeasure: 'Value to sort by', top: 'Top N', showOthers: 'Collect the rest in "Others"', operator: 'Condition', value: 'Value',
      from: 'From', to: 'To', valuesHint: 'Separate several values with commas', calculatedField: 'Calculated field',
      calculatedFieldName: 'Field name', expression: 'Expression', expressionHint: "E.g. [unitPrice] * [quantity] or Iif([quantity] > 10, 'High', 'Low')",
      cancel: 'Cancel', apply: 'Apply', showSubtotals: 'Subtotals', showRowGrandTotal: 'Row grand total', showColumnGrandTotal: 'Column grand total',
      filterExpression: 'Filter expression', run: 'Run', running: 'Calculating…', autoRun: 'Auto', table: 'Table', chart: 'Chart',
      bar: 'Column', line: 'Line', pie: 'Pie', exportMenu: 'Export', savedReports: 'Saved reports', newReport: 'New', open: 'Open', save: 'Save',
      saveAs: 'Save as', deleteReport: 'Delete', deleteConfirm: 'Delete this report?', reportName: 'Report name', description: 'Description',
      shared: 'Share with everyone', title: 'Report title', empty: 'The report is empty', emptyHint: 'Drag fields from the left into Rows, Columns and Values.',
      saved: 'Report saved.', deleted: 'Report deleted.', noData: 'No data', total: 'Total', noSaved: 'No saved reports', theme: 'Light / Dark',
      records: 'records', inDatabase: 'calculated in the database', inMemory: 'calculated in memory', nameRequired: 'Name is required.',
      dashboard: 'Dashboard', noAccess: 'No access', count: 'Count', calculated: 'calculated',
      details: 'Details', detailRows: '{0}–{1} of {2} rows', noDetails: 'No rows.', previous: '‹ Previous', next: 'Next ›', close: 'Close', detailsHint: 'Click a cell to see its rows',
      parameters: 'Parameters', parameter: 'Parameter', parameterName: 'Name', parameterType: 'Type', allowNull: 'Optional', addParameter: '+ Parameter',
      fixedValue: '(fixed value)', noParameters: 'No parameters. A parameter is a value asked before the report runs; bind a filter to it.', anyValue: '(any)',
      types: { String: 'Text', Number: 'Number', Date: 'Date', Boolean: 'Yes / No' },
      aggregates: { Sum: 'Sum', Count: 'Count', CountDistinct: 'Distinct count', Average: 'Average', Min: 'Min', Max: 'Max', Median: 'Median', Percentile: 'Percentile', StdDev: 'Std. deviation (sample)', StdDevP: 'Std. deviation (population)', Var: 'Variance (sample)', VarP: 'Variance (population)', First: 'First', Last: 'Last', ApproxCountDistinct: 'Distinct count (approx.)', ApproxMedian: 'Median (approx.)', ApproxPercentile: 'Percentile (approx.)' },
      displays: { Value: 'Value', PercentOfRowTotal: '% of row total', PercentOfColumnTotal: '% of column total', PercentOfGrandTotal: '% of grand total', PercentOfParentRow: '% of parent row', PercentOfParentColumn: '% of parent column', RunningTotal: 'Running total', DifferenceFromPrevious: 'Difference from previous', PercentDifferenceFromPrevious: '% difference from previous', Rank: 'Rank' },
      groupings: { None: 'None', Date: 'Day', Year: 'Year', YearQuarter: 'Year / quarter', YearMonth: 'Year / month', YearWeek: 'Year / week', Quarter: 'Quarter', Month: 'Month', DayOfWeek: 'Day of week', DayOfMonth: 'Day of month', Hour: 'Hour' },
      sorts: { KeyAscending: 'A → Z', KeyDescending: 'Z → A', MeasureAscending: 'By value, ascending', MeasureDescending: 'By value, descending' },
      operators: { Equal: 'Equals', NotEqual: 'Does not equal', LessThan: 'Less than', LessThanOrEqual: 'Less than or equal', GreaterThan: 'Greater than', GreaterThanOrEqual: 'Greater than or equal', Between: 'Between', In: 'One of', NotIn: 'None of', Contains: 'Contains', StartsWith: 'Starts with', IsNull: 'Is empty', IsNotNull: 'Is not empty' },
    },
    tr: {
      pivot: 'Pivot', source: 'Veri kaynağı', chooseSource: 'Veri kaynağı seç', fields: 'Alanlar', searchFields: 'Alan ara',
      rows: 'Satırlar', columns: 'Sütunlar', values: 'Değerler', filters: 'Filtreler', dropHere: 'Alanı buraya sürükle', remove: 'Kaldır',
      caption: 'Başlık', aggregate: 'Özet', display: 'Gösterim', format: 'Biçim', percentile: 'Yüzdelik (0-1)',
      dateGrouping: 'Tarih aralığı', rangeSize: 'Aralık genişliği', firstLetter: 'İlk harfe göre', sort: 'Sıralama',
      sortByMeasure: 'Sıralanacak değer', top: 'İlk N', showOthers: 'Kalanları "Diğer"de topla', operator: 'Koşul', value: 'Değer',
      from: 'Başlangıç', to: 'Bitiş', valuesHint: 'Birden fazla değeri virgülle ayır', calculatedField: 'Hesaplanmış alan',
      calculatedFieldName: 'Alan adı', expression: 'İfade', expressionHint: "Ör. [unitPrice] * [quantity] veya Iif([quantity] > 10, 'Çok', 'Az')",
      cancel: 'Vazgeç', apply: 'Uygula', showSubtotals: 'Ara toplamlar', showRowGrandTotal: 'Satır genel toplamı', showColumnGrandTotal: 'Sütun genel toplamı',
      filterExpression: 'İfade ile filtre', run: 'Çalıştır', running: 'Hesaplanıyor…', autoRun: 'Otomatik', table: 'Tablo', chart: 'Grafik',
      bar: 'Sütun', line: 'Çizgi', pie: 'Pasta', exportMenu: 'Dışa aktar', savedReports: 'Kayıtlı raporlar', newReport: 'Yeni', open: 'Aç', save: 'Kaydet',
      saveAs: 'Farklı kaydet', deleteReport: 'Sil', deleteConfirm: 'Rapor silinsin mi?', reportName: 'Rapor adı', description: 'Açıklama',
      shared: 'Herkesle paylaş', title: 'Rapor başlığı', empty: 'Rapor boş', emptyHint: 'Soldaki alanları Satırlar, Sütunlar ve Değerler alanlarına sürükle.',
      saved: 'Rapor kaydedildi.', deleted: 'Rapor silindi.', noData: 'Veri yok', total: 'Toplam', noSaved: 'Kayıtlı rapor yok', theme: 'Açık / Koyu',
      records: 'kayıt', inDatabase: 'veritabanında hesaplandı', inMemory: 'bellekte hesaplandı', nameRequired: 'Ad zorunlu.',
      dashboard: 'Gösterge paneli', noAccess: 'Yetki yok', count: 'Adet', calculated: 'hesaplanmış',
      details: 'Ayrıntı', detailRows: '{0}–{1} / {2} satır', noDetails: 'Satır yok.', previous: '‹ Önceki', next: 'Sonraki ›', close: 'Kapat', detailsHint: 'Satırlarını görmek için hücreye tıkla',
      parameters: 'Parametreler', parameter: 'Parametre', parameterName: 'Ad', parameterType: 'Tip', allowNull: 'İsteğe bağlı', addParameter: '+ Parametre',
      fixedValue: '(sabit değer)', noParameters: 'Parametre yok. Parametre, rapor çalışmadan önce sorulan değerdir; bir filtreyi ona bağla.', anyValue: '(hepsi)',
      types: { String: 'Metin', Number: 'Sayı', Date: 'Tarih', Boolean: 'Evet / Hayır' },
      aggregates: { Sum: 'Toplam', Count: 'Adet', CountDistinct: 'Farklı değer sayısı', Average: 'Ortalama', Min: 'En küçük', Max: 'En büyük', Median: 'Ortanca', Percentile: 'Yüzdelik', StdDev: 'Standart sapma (örneklem)', StdDevP: 'Standart sapma (anakütle)', Var: 'Varyans (örneklem)', VarP: 'Varyans (anakütle)', First: 'İlk', Last: 'Son', ApproxCountDistinct: 'Farklı değer sayısı (yaklaşık)', ApproxMedian: 'Ortanca (yaklaşık)', ApproxPercentile: 'Yüzdelik (yaklaşık)' },
      displays: { Value: 'Değer', PercentOfRowTotal: 'Satır toplamına oranı', PercentOfColumnTotal: 'Sütun toplamına oranı', PercentOfGrandTotal: 'Genel toplama oranı', PercentOfParentRow: 'Üst satır grubuna oranı', PercentOfParentColumn: 'Üst sütun grubuna oranı', RunningTotal: 'Kümülatif toplam', DifferenceFromPrevious: 'Öncekinden fark', PercentDifferenceFromPrevious: 'Öncekinden % fark', Rank: 'Sıra' },
      groupings: { None: 'Yok', Date: 'Gün', Year: 'Yıl', YearQuarter: 'Yıl / çeyrek', YearMonth: 'Yıl / ay', YearWeek: 'Yıl / hafta', Quarter: 'Çeyrek', Month: 'Ay', DayOfWeek: 'Haftanın günü', DayOfMonth: 'Ayın günü', Hour: 'Saat' },
      sorts: { KeyAscending: 'A → Z', KeyDescending: 'Z → A', MeasureAscending: 'Değere göre artan', MeasureDescending: 'Değere göre azalan' },
      operators: { Equal: 'Eşittir', NotEqual: 'Eşit değil', LessThan: 'Küçüktür', LessThanOrEqual: 'Küçük eşit', GreaterThan: 'Büyüktür', GreaterThanOrEqual: 'Büyük eşit', Between: 'Arasında', In: 'Şunlardan biri', NotIn: 'Şunlar dışında', Contains: 'İçerir', StartsWith: 'İle başlar', IsNull: 'Boş', IsNotNull: 'Boş değil' },
    },
  };

  /** Dil: 'tr' / 'en' ya da kendi metinlerin (eksikler İngilizceden tamamlanır). */
  function labelsOf(locale) {
    if (locale && typeof locale === 'object') return Object.assign({}, LABELS.en, locale);
    return LABELS[String(locale || 'en').slice(0, 2).toLowerCase()] || LABELS.en;
  }

  // ------------------------------------------------------------------ tanım modeli

  function normalize(definition) {
    const d = definition || {};
    return Object.assign({ showSubtotals: true, showRowGrandTotal: true, showColumnGrandTotal: true }, d, {
      calculatedFields: arr(d.calculatedFields).slice(), filters: arr(d.filters).slice(), parameters: arr(d.parameters).slice(),
      rows: arr(d.rows).slice(), columns: arr(d.columns).slice(), measures: arr(d.measures).slice(),
    });
  }

  /** Hesaplanmış alanın tipi ifadeden tahmin edilir (sunucu kesinini bilir; burada yalnızca bölge ve koşul seçimi için). */
  function inferType(expression) {
    const text = String(expression || '');
    if (/^\s*(Date|AddDays|AddMonths|AddYears|Today|Now)\s*\(/i.test(text)) return 'Date';
    if (/\b(Concat|Upper|Lower|Trim|Substring|ToStr)\s*\(|'/i.test(text)) return 'String';
    if (/^\s*[^']*(=|<>|!=|<|>|\band\b|\bor\b|\bnot\b|Contains\(|StartsWith\(|EndsWith\()[^']*$/i.test(text) && !/^\s*Iif\(/i.test(text)) return 'Boolean';
    return 'Number';
  }

  function allFields(sourceFields, definition) {
    return arr(sourceFields).concat(arr(definition.calculatedFields).map(function (c) {
      return { name: c.name, caption: c.caption || c.name, type: inferType(c.expression), isCalculated: true };
    }));
  }

  function uniqueMeasureName(definition) {
    const used = definition.measures.map(function (m) { return m.name; });
    let n = definition.measures.length + 1;
    while (used.indexOf('m' + n) >= 0) n++;
    return 'm' + n;
  }

  function newDimension(field) { return field.type === 'Date' ? { field: field.name, dateGrouping: 'Year' } : { field: field.name }; }
  function newMeasure(field, definition) {
    return { field: field.name, aggregate: field.type === 'Number' ? 'Sum' : 'Count', name: uniqueMeasureName(definition) };
  }
  function defaultOperator(type) { return OPERATORS[type] ? OPERATORS[type][0] : 'In'; }
  function newFilter(field) { return { field: field.name, operator: defaultOperator(field.type), values: field.type === 'Boolean' ? [true] : [] }; }

  function addField(definition, zone, field, index) {
    const next = normalize(definition);
    function at(list) { return index === undefined || index === null ? list.length : clamp(index, 0, list.length); }
    if (zone === 'rows' || zone === 'columns') {
      // Aynı alan bir eksende bir kez (tarih farklı aralıklarla birden çok kez olabilir)
      if (field.type !== 'Date' && next[zone].some(function (d) { return d.field === field.name; })) return definition;
      next[zone].splice(at(next[zone]), 0, newDimension(field));
    } else if (zone === 'measures') {
      next.measures.splice(at(next.measures), 0, newMeasure(field, next));
    } else {
      next.filters.splice(at(next.filters), 0, newFilter(field));
    }
    return next;
  }

  function moveItem(definition, from, fromIndex, to, toIndex, fields) {
    const next = normalize(definition);
    if (from === to) {
      const list = next[from];
      const item = list.splice(fromIndex, 1)[0];
      let target = toIndex === undefined || toIndex === null ? list.length : toIndex;
      if (toIndex !== undefined && toIndex !== null && toIndex > fromIndex) target--;
      list.splice(clamp(target, 0, list.length), 0, item);
      return next;
    }
    const moved = next[from][fromIndex];
    const name = moved ? moved.field : null;
    if ((from === 'rows' || from === 'columns') && (to === 'rows' || to === 'columns')) {
      const dimension = next[from].splice(fromIndex, 1)[0];
      next[to].splice(toIndex === undefined || toIndex === null ? next[to].length : toIndex, 0, dimension);
      return next;
    }
    const field = arr(fields).find(function (f) { return f.name === name; });
    next[from].splice(fromIndex, 1);
    if (!field) return next; // alansız ölçü (Adet) başka bölgeye taşınamaz
    return addField(next, to, field, toIndex);
  }

  function removeItem(definition, zone, index) {
    const next = normalize(definition);
    const removed = next[zone][index];
    next[zone].splice(index, 1);
    if (zone === 'measures' && removed) {
      // Bu değere göre sıralanan boyutlar ada göre sıralamaya döner
      const reset = function (d) { return d.sortByMeasure === removed.name ? Object.assign({}, d, { sortByMeasure: null, sort: 'KeyAscending' }) : d; };
      next.rows = next.rows.map(reset);
      next.columns = next.columns.map(reset);
    }
    return next;
  }

  function removeCalculatedField(definition, name) {
    const next = normalize(definition);
    const other = function (item) { return item.field !== name; };
    next.calculatedFields = next.calculatedFields.filter(function (c) { return c.name !== name; });
    next.rows = next.rows.filter(other);
    next.columns = next.columns.filter(other);
    next.measures = next.measures.filter(other);
    next.filters = next.filters.filter(other);
    return next;
  }

  function fieldCaption(fields, name) {
    if (!name) return '';
    const field = arr(fields).find(function (f) { return f.name.toLowerCase() === String(name).toLowerCase(); });
    return (field && field.caption) || name;
  }

  function measureCaption(measure, fields, L) {
    if (measure.caption) return measure.caption;
    const aggregate = L.aggregates[measure.aggregate] || measure.aggregate;
    const base = measure.field ? aggregate + ' · ' + fieldCaption(fields, measure.field) : aggregate;
    return measure.display && measure.display !== 'Value' ? base + ' (' + (L.displays[measure.display] || measure.display) + ')' : base;
  }

  function measureFormat(measure, fields) {
    if (measure.format) return measure.format;
    if (PERCENT_DISPLAYS.indexOf(measure.display) >= 0) return undefined; // sunucu yüzde biçimini kendisi verir
    if (measure.display === 'Rank' || /^(Count|CountDistinct|ApproxCountDistinct)$/.test(measure.aggregate)) return 'N0';
    const field = arr(fields).find(function (f) { return f.name === measure.field; });
    if (field && field.type === 'Date' && /^(Min|Max|First|Last)$/.test(measure.aggregate)) return 'd';
    return (field && field.format) || 'N2';
  }

  function dimensionCaption(dimension, fields, L) {
    if (dimension.caption) return dimension.caption;
    const caption = fieldCaption(fields, dimension.field);
    if (dimension.dateGrouping && dimension.dateGrouping !== 'None') return caption + ' (' + (L.groupings[dimension.dateGrouping] || dimension.dateGrouping) + ')';
    if (dimension.rangeSize) return caption + ' (' + dimension.rangeSize + ')';
    return caption;
  }

  function hasValue(v) { return v !== null && v !== undefined && v !== ''; }

  function filterSummary(filter, fields, L) {
    const caption = fieldCaption(fields, filter.field);
    const operator = String(L.operators[filter.operator] || filter.operator).toLowerCase();
    if (filter.operator === 'IsNull' || filter.operator === 'IsNotNull') return caption + ' ' + operator;
    if (filter.parameter) return caption + ' ' + operator + ' ?' + filter.parameter;
    const values = arr(filter.values).filter(hasValue).map(String);
    if (values.length === 0) return caption;
    if (filter.operator === 'Between') return caption + ': ' + (hasValue(filter.values[0]) ? filter.values[0] : '…') + ' – ' + (hasValue(filter.values[1]) ? filter.values[1] : '…');
    const shown = values.length > 3 ? values.slice(0, 3).join(', ') + ' +' + (values.length - 3) : values.join(', ');
    return caption + ' ' + operator + ' ' + shown;
  }

  function isFilterComplete(filter) {
    if (filter.operator === 'IsNull' || filter.operator === 'IsNotNull' || filter.parameter) return true; // değer parametreden gelir
    return arr(filter.values).some(hasValue);
  }

  /** Sunucuya gidecek tanım: yarım filtreler atılır, açık uçlu aralık tek koşula döner, başlık ve biçimler doldurulur. */
  function prepare(definition, dataSource, fields, L) {
    return Object.assign({}, definition, {
      dataSource: dataSource,
      filterExpression: (definition.filterExpression || '').trim() || null,
      filters: definition.filters.filter(isFilterComplete).map(function (f) {
        if (f.operator !== 'Between' || f.parameter) return f;
        if (hasValue(f.values[0]) && !hasValue(f.values[1])) return Object.assign({}, f, { operator: 'GreaterThanOrEqual', values: [f.values[0]] });
        if (!hasValue(f.values[0])) return Object.assign({}, f, { operator: 'LessThanOrEqual', values: [f.values[1]] });
        return f;
      }),
      rows: definition.rows.map(function (d) { return Object.assign({}, d, { caption: dimensionCaption(d, fields, L) }); }),
      columns: definition.columns.map(function (d) { return Object.assign({}, d, { caption: dimensionCaption(d, fields, L) }); }),
      measures: definition.measures.map(function (m) { return Object.assign({}, m, { caption: measureCaption(m, fields, L), format: measureFormat(m, fields) }); }),
    });
  }

  function isRunnable(definition) { return definition.rows.length + definition.columns.length + definition.measures.length > 0; }

  function parseValues(text, type) {
    return String(text || '').split(/[,;\n]/).map(function (v) { return v.trim(); }).filter(function (v) { return v.length > 0; }).map(function (v) {
      if (type === 'Number') {
        const n = Number(v.replace(',', '.'));
        return Number.isNaN(n) ? v : n;
      }
      if (type === 'Boolean') return v === 'true' || v === '1' || v.toLowerCase() === 'evet' || v.toLowerCase() === 'yes';
      return v;
    });
  }

  // ------------------------------------------------------------------ biçimlendirme

  const ISO_DATE = /^\d{4}-\d{2}-\d{2}(T[\d:.]+(Z|[+-]\d{2}:\d{2})?)?$/;
  const formatters = {};
  function numberFormat(culture, options) {
    const key = culture + '|' + JSON.stringify(options);
    if (!formatters[key]) formatters[key] = new Intl.NumberFormat(culture, options);
    return formatters[key];
  }

  /** Değeri .NET biçim koduna (N2, P1, C0, d ...) göre yazar. */
  function formatValue(value, format, options) {
    if (value === null || value === undefined) return '';
    if (typeof value === 'boolean') return value ? '✓' : '';
    const opts = options || {};
    if (typeof value === 'string') {
      if (!ISO_DATE.test(value)) return value;
      const date = new Date(value.length === 10 ? value + 'T00:00:00' : value);
      if (Number.isNaN(date.getTime())) return value;
      const hasTime = value.length > 10 && !/T00:00:00(\.0+)?(Z|[+-]00:00)?$/.test(value);
      return hasTime && format !== 'd' ? date.toLocaleString(opts.culture) : date.toLocaleDateString(opts.culture);
    }
    const kind = format ? format.charAt(0).toUpperCase() : '';
    const digits = format && format.length > 1 && /^\d+$/.test(format.slice(1)) ? Number(format.slice(1)) : undefined;
    const fixed = digits === undefined ? 2 : digits;
    switch (kind) {
      case 'N': return numberFormat(opts.culture, { minimumFractionDigits: fixed, maximumFractionDigits: fixed }).format(value);
      case 'F': return numberFormat(opts.culture, { minimumFractionDigits: fixed, maximumFractionDigits: fixed, useGrouping: false }).format(value);
      case 'P': return numberFormat(opts.culture, { style: 'percent', minimumFractionDigits: fixed, maximumFractionDigits: fixed }).format(value);
      case 'C': return numberFormat(opts.culture, { style: 'currency', currency: opts.currency || 'TRY', minimumFractionDigits: digits, maximumFractionDigits: digits }).format(value);
      default: return numberFormat(opts.culture, { maximumFractionDigits: 2 }).format(value);
    }
  }
  function formatCompact(value, culture) { return numberFormat(culture, { notation: 'compact', maximumFractionDigits: 1 }).format(value); }

  function cellValue(result, row, column, measure) {
    const line = result.values[row];
    const value = line ? line[column * result.measures.length + measure] : null;
    return value === undefined ? null : value;
  }

  // ------------------------------------------------------------------ tablo

  /** Sütun başlık satırları: üst düzeyler alt sütunlarını kaplar, ara toplam ve genel toplam sütunları aşağı doğru birleşir. */
  function columnHeaderRows(result, totalLabel) {
    const levels = result.columnDimensions.length;
    const measures = result.measures.length;
    const rows = [];
    for (let level = 1; level <= levels; level++) {
      const line = [];
      for (let c = 0; c < result.columns.length; c++) {
        const column = result.columns[c];
        const depth = column.labels.length;
        if (column.kind === 'GrandTotal') {
          if (level === 1) line.push({ label: column.label, colSpan: measures, rowSpan: levels, total: true });
          continue;
        }
        if (level <= depth) {
          let end = c;
          if (level < levels) {
            while (end + 1 < result.columns.length) {
              const next = result.columns[end + 1];
              if (next.kind === 'GrandTotal' || next.labels.length < level) break;
              let same = true;
              for (let i = 0; i < level; i++) {
                if (JSON.stringify(next.keys[i]) !== JSON.stringify(column.keys[i])) same = false;
              }
              if (!same) break;
              end++;
            }
          }
          line.push({ label: column.labels[level - 1], colSpan: (end - c + 1) * measures, rowSpan: 1, total: false });
          c = end;
        } else if (level === depth + 1) {
          line.push({ label: totalLabel, colSpan: measures, rowSpan: levels - depth, total: true });
        }
      }
      rows.push(line);
    }
    if (measures > 1 || levels === 0) {
      const line = [];
      result.columns.forEach(function (column) {
        result.measures.forEach(function (measure) {
          line.push({ label: measure.caption, colSpan: 1, rowSpan: 1, total: column.kind === 'GrandTotal' });
        });
      });
      rows.push(line);
    }
    return rows;
  }

  /** Daraltılmış grupların altındakiler dışında görünen satırların sıra numaraları. */
  function visibleRows(result, collapsed) {
    const rows = [];
    let hiddenBelow = null;
    result.rows.forEach(function (row, r) {
      if (hiddenBelow !== null && row.kind !== 'GrandTotal' && row.level > hiddenBelow) return;
      hiddenBelow = null;
      rows.push(r);
      if (row.kind === 'Group' && collapsed[JSON.stringify(row.keys)]) hiddenBelow = row.level;
    });
    return rows;
  }

  /**
   * Pivot tablosu. options: { culture, currency, totalLabel, maxRows (5000), collapsible (true), onCellClick(row, column, measure) }
   */
  function table(result, options) {
    const opts = options || {};
    const maxRows = opts.maxRows || 5000;
    const collapsed = {};
    const wrap = el('div', { class: 'cfp-table-wrap' });

    function draw() {
      const headerRows = columnHeaderRows(result, opts.totalLabel || 'Total');
      const corner = result.rowDimensions.map(function (d) { return d.caption; }).join(' / ');
      const head = el('thead', null, headerRows.map(function (line, h) {
        return el('tr', null, [h === 0 ? el('th', { class: 'cfp-corner', rowSpan: headerRows.length, scope: 'col', text: corner }) : null].concat(
          line.map(function (cell) {
            return el('th', { class: cell.total ? 'cfp-th cfp-total' : 'cfp-th', colSpan: cell.colSpan, rowSpan: cell.rowSpan, scope: 'colgroup', text: cell.label });
          })));
      }));

      const visible = visibleRows(result, collapsed);
      const body = el('tbody', null, visible.slice(0, maxRows).map(function (r) {
        const row = result.rows[r];
        const kind = row.kind === 'GrandTotal' ? 'cfp-row-total' : row.kind === 'Group' ? 'cfp-row-group' : row.kind === 'Others' ? 'cfp-row-others' : '';
        const indent = row.kind === 'GrandTotal' ? 0 : Math.max(0, row.level - 1);
        let label = row.label;
        if (opts.collapsible !== false && row.kind === 'Group') {
          const key = JSON.stringify(row.keys);
          label = el('button', {
            class: 'cfp-toggle', type: 'button', 'aria-expanded': collapsed[key] ? 'false' : 'true',
            on: { click: function () { collapsed[key] = !collapsed[key]; draw(); } },
          }, [el('span', { 'aria-hidden': 'true', text: collapsed[key] ? '▸ ' : '▾ ' }), row.label]);
        }
        const cells = [el('th', { class: 'cfp-row-header', scope: 'row', style: { paddingLeft: (0.6 + indent * 1.25) + 'em' } }, [label])];
        result.columns.forEach(function (column, c) {
          result.measures.forEach(function (measure, m) {
            const value = cellValue(result, r, c, m);
            const subtotal = column.kind === 'GrandTotal' || column.labels.length < result.columnDimensions.length;
            const cls = [typeof value === 'number' ? 'cfp-num' : '', subtotal ? 'cfp-col-total' : '', typeof value === 'number' && value < 0 ? 'cfp-negative' : '', opts.onCellClick ? 'cfp-clickable' : ''].join(' ').trim();
            cells.push(el('td', {
              class: cls || null, text: formatValue(value, measure.format, opts),
              on: opts.onCellClick ? { click: function () { opts.onCellClick(r, c, m); } } : null,
            }));
          });
        });
        return el('tr', { class: kind || null }, cells);
      }));

      setKids(wrap, [
        el('table', { class: 'cfp-table' }, [head, body]),
        visible.length > maxRows ? el('p', { class: 'cfp-truncated cfx-dim', text: maxRows.toLocaleString(opts.culture) + ' / ' + visible.length.toLocaleString(opts.culture) }) : null,
      ]);
    }

    draw();
    return wrap;
  }

  // ------------------------------------------------------------------ grafik

  /** Grafiğin verisi: kategoriler en alt düzey satırlar, seriler en alt düzey sütunlar (sütun boyutu yoksa ölçünün kendisi). */
  function chartData(result, measure, maxCategories) {
    const rowDepth = result.rowDimensions.length;
    const colDepth = result.columnDimensions.length;
    const rows = [];
    result.rows.forEach(function (row, index) {
      const leaf = rowDepth === 0 ? row.kind === 'GrandTotal' : row.kind !== 'GrandTotal' && row.level === rowDepth;
      if (leaf && rows.length < maxCategories) rows.push({ row: row, index: index });
    });
    const columns = [];
    result.columns.forEach(function (column, index) {
      const leaf = colDepth === 0 ? column.kind === 'GrandTotal' : column.kind !== 'GrandTotal' && column.labels.length === colDepth;
      if (leaf) columns.push({ column: column, index: index });
    });
    return {
      categories: rows.map(function (x) { return rowDepth === 0 ? x.row.label : x.row.labels.join(' / '); }),
      series: columns.map(function (x) {
        return {
          name: colDepth === 0 ? ((result.measures[measure] || {}).caption || '') : x.column.labels.join(' / '),
          values: rows.map(function (y) {
            const value = cellValue(result, y.index, x.index, measure);
            return typeof value === 'number' ? value : null;
          }),
        };
      }),
    };
  }

  /** Eksen için yuvarlak adımlar. */
  function niceTicks(min, max, count) {
    const wanted = count || 5;
    if (min === max) max = min === 0 ? 1 : min + Math.abs(min);
    const span = max - min;
    const magnitude = Math.pow(10, Math.floor(Math.log10(span / wanted)));
    let step = 10 * magnitude;
    [1, 2, 2.5, 5, 10].some(function (f) {
      if (span / (f * magnitude) <= wanted) { step = f * magnitude; return true; }
      return false;
    });
    const ticks = [];
    for (let v = Math.floor(min / step) * step; v <= max + step * 1e-9; v += step) ticks.push(Number(v.toPrecision(12)));
    if (ticks[ticks.length - 1] < max) ticks.push(Number((ticks[ticks.length - 1] + step).toPrecision(12)));
    return ticks;
  }

  function truncate(text, max) { return text.length > max ? text.slice(0, max - 1) + '…' : text; }
  function colorOf(index) { return 'var(--cfp-c' + ((index % 8) + 1) + ')'; }

  /**
   * Grafik. options: { type: 'bar' | 'line' | 'pie', measure (0), maxCategories (40), height (360), culture, currency, noDataLabel }
   */
  function chart(result, options) {
    const opts = options || {};
    const type = opts.type || 'bar';
    const measure = opts.measure || 0;
    const height = opts.height || 360;
    const format = (result.measures[measure] || {}).format;
    const data = chartData(result, measure, opts.maxCategories || 40);
    const hidden = {};
    const wrap = el('div', { class: 'cfp-chart' });
    const WIDTH = 800;

    function draw() {
      const series = data.series.filter(function (s) { return !hidden[s.name]; });
      const all = [];
      series.forEach(function (s) { s.values.forEach(function (v) { if (v !== null) all.push(v); }); });
      const legend = data.series.length > 1 ? el('div', { class: 'cfp-legend' }, data.series.map(function (s, i) {
        return el('button', {
          class: hidden[s.name] ? 'cfp-legend-item cfp-off' : 'cfp-legend-item', type: 'button',
          on: { click: function () { hidden[s.name] = !hidden[s.name]; draw(); } },
        }, [el('span', { class: 'cfp-swatch', style: { background: colorOf(i) } }), s.name]);
      })) : null;

      if (data.categories.length === 0 || data.series.length === 0 || all.length === 0) {
        setKids(wrap, [legend, el('div', { class: 'cfp-chart-empty cfx-dim', text: opts.noDataLabel || 'No data' })]);
        return;
      }
      setKids(wrap, [legend, type === 'pie' ? pie(series[0]) : cartesian(series, all)]);
    }

    function title(text) { return svgEl('title', null, [text]); }

    function pie(first) {
      const slices = [];
      data.categories.forEach(function (category, i) {
        const value = first.values[i] || 0;
        if (value > 0) slices.push({ category: category, value: value, color: colorOf(i) });
      });
      const total = slices.reduce(function (sum, s) { return sum + s.value; }, 0);
      const cx = 180, cy = height / 2, radius = Math.min(160, height / 2 - 10);
      let angle = -Math.PI / 2;
      const paths = slices.map(function (slice) {
        const sweep = (slice.value / total) * Math.PI * 2;
        const x1 = cx + radius * Math.cos(angle), y1 = cy + radius * Math.sin(angle);
        angle += sweep;
        const x2 = cx + radius * Math.cos(angle), y2 = cy + radius * Math.sin(angle);
        const text = slice.category + ': ' + formatValue(slice.value, format, opts) + ' (' + numberFormat(opts.culture, { style: 'percent', maximumFractionDigits: 1 }).format(slice.value / total) + ')';
        // Tek dilim tam daire: yay başladığı noktada bittiği için çizilmez
        if (slices.length === 1) return svgEl('circle', { cx: cx, cy: cy, r: radius, style: 'fill:' + slice.color }, [title(text)]);
        const d = 'M' + cx + ' ' + cy + 'L' + x1.toFixed(2) + ' ' + y1.toFixed(2) + 'A' + radius + ' ' + radius + ' 0 ' + (sweep > Math.PI ? 1 : 0) + ' 1 ' + x2.toFixed(2) + ' ' + y2.toFixed(2) + 'Z';
        return svgEl('path', { d: d, class: 'cfp-slice', style: 'fill:' + slice.color }, [title(text)]);
      });
      const rowHeight = Math.min(20, (height - 20) / Math.max(1, slices.length));
      const labels = slices.map(function (slice, i) {
        const y = 20 + i * rowHeight;
        return svgEl('g', null, [
          svgEl('rect', { x: 380, y: y - 9, width: 10, height: 10, style: 'fill:' + slice.color }),
          svgEl('text', { x: 396, y: y, class: 'cfp-axis-text' }, [truncate(slice.category, 34) + '  ' + formatValue(slice.value, format, opts)]),
        ]);
      });
      return svgEl('svg', { viewBox: '0 0 ' + WIDTH + ' ' + height, class: 'cfp-svg', role: 'img' }, paths.concat(labels));
    }

    function cartesian(series, all) {
      const left = 64, right = 16, top = 12, bottom = 64;
      const plotWidth = WIDTH - left - right, plotHeight = height - top - bottom;
      const ticks = niceTicks(Math.min(0, Math.min.apply(null, all)), Math.max(0, Math.max.apply(null, all)));
      const lo = ticks[0], hi = ticks[ticks.length - 1];
      function yOf(v) { return top + plotHeight - ((v - lo) / (hi - lo)) * plotHeight; }
      const band = plotWidth / data.categories.length;
      const nodes = [];

      ticks.forEach(function (tick) {
        nodes.push(svgEl('line', { x1: left, x2: WIDTH - right, y1: yOf(tick), y2: yOf(tick), class: tick === 0 ? 'cfp-axis' : 'cfp-grid' }));
        nodes.push(svgEl('text', { x: left - 6, y: yOf(tick) + 4, 'text-anchor': 'end', class: 'cfp-axis-text' }, [formatCompact(tick, opts.culture)]));
      });

      const every = Math.max(1, Math.ceil(data.categories.length / 16)); // sığmayan kategori adları atlanır
      data.categories.forEach(function (category, i) {
        if (i % every !== 0) return;
        const x = left + band * (i + 0.5);
        nodes.push(svgEl('text', { x: x, y: top + plotHeight + 14, 'text-anchor': 'end', transform: 'rotate(-35 ' + x + ' ' + (top + plotHeight + 14) + ')', class: 'cfp-axis-text' }, [truncate(category, 18)]));
      });

      if (type === 'line') {
        series.forEach(function (s) {
          const color = colorOf(data.series.indexOf(s));
          const points = [];
          s.values.forEach(function (v, i) { if (v !== null) points.push({ x: left + band * (i + 0.5), y: yOf(v), v: v, i: i }); });
          nodes.push(svgEl('polyline', { points: points.map(function (p) { return p.x.toFixed(1) + ',' + p.y.toFixed(1); }).join(' '), class: 'cfp-line', style: 'stroke:' + color }));
          points.forEach(function (p) {
            nodes.push(svgEl('circle', { cx: p.x, cy: p.y, r: 3, style: 'fill:' + color }, [title(s.name + ' · ' + data.categories[p.i] + ': ' + formatValue(p.v, format, opts))]));
          });
        });
      } else {
        const inner = band * 0.8;
        const width = inner / Math.max(1, series.length);
        series.forEach(function (s, k) {
          const color = colorOf(data.series.indexOf(s));
          s.values.forEach(function (v, i) {
            if (v === null) return;
            const y = yOf(Math.max(0, v));
            nodes.push(svgEl('rect', {
              x: left + band * i + band * 0.1 + width * k, y: y, width: Math.max(1, width - 1), height: Math.max(0, Math.abs(yOf(v) - yOf(0))),
              style: 'fill:' + color,
            }, [title((s.name ? s.name + ' · ' : '') + data.categories[i] + ': ' + formatValue(v, format, opts))]));
          });
        });
      }
      return svgEl('svg', { viewBox: '0 0 ' + WIDTH + ' ' + height, class: 'cfp-svg', role: 'img' }, nodes);
    }

    draw();
    return wrap;
  }

  // ------------------------------------------------------------------ ortak arayüz parçaları

  function resolveTheme(theme) {
    if (theme === 'dark' || theme === 'light') return theme;
    return window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  }

  function select(values, current, labelOf, onChange) {
    const node = el('select', { class: 'cfx-field', on: { change: function () { onChange(node.value); } } }, values.map(function (value) {
      return el('option', { value: value, text: labelOf ? labelOf(value) : value });
    }));
    node.value = current === undefined || current === null ? '' : current;
    return node;
  }

  function formRow(label, control, hint) {
    return el('label', { class: 'cfp-form-row' }, [el('span', { class: 'cfp-form-label', text: label }), control, hint ? el('span', { class: 'cfp-form-hint cfx-dim', text: hint }) : null]);
  }

  // ------------------------------------------------------------------ tasarımcı

  const ZONES = ['filters', 'columns', 'rows', 'measures'];
  const EXPORTS = [['Xlsx', 'Excel (XLSX)'], ['Pdf', 'PDF'], ['Csv', 'CSV']];

  /**
   * Pivot tasarımcısı. options:
   *   client      CanFxReporting.createClient(...) (sources, source, run, exportReport, savedReports ...)
   *   source      başlangıç veri kaynağı adı
   *   report      açılacak kayıtlı raporun kimliği
   *   definition  başlangıç tanımı
   *   locale      'tr' | 'en' | kendi metinlerin        culture: sayı / tarih kültürü (ör. 'tr-TR')     currency: 'TRY'
   *   theme       'auto' | 'light' | 'dark'             themeToggle: false ile düğme gizlenir
   *   parameters  tanımdaki parametrelerin değerleri    onNotify(message, kind)    onChange(definition)
   * Dönen nesne: { getDefinition, setDefinition, run, setTheme, element }
   */
  function mount(host, options) {
    const opts = options || {};
    const client = opts.client;
    const L = labelsOf(opts.locale);
    const fmt = { culture: opts.culture, currency: opts.currency };
    const state = {
      sources: [], source: opts.source || '', fields: [], def: normalize(opts.definition), result: null, error: '', busy: false,
      view: 'table', chartType: 'bar', chartMeasure: 0, auto: opts.autoRun !== false, saved: [], current: null, search: '',
      theme: 'light', status: '', sequence: 0, params: Object.assign({}, opts.parameters),
    };

    const rootEl = el('div', { class: 'cfx cfp', tabIndex: 0 });
    const topEl = el('div', { class: 'cfx-row' });
    const fieldsEl = el('div', { class: 'cfp-fields cfx-dn' });
    const zonesEl = el('div', { class: 'cfp-zones' });
    const optionsEl = el('div', { class: 'cfp-options' });
    const paramsEl = el('div', { class: 'cfp-params' });
    const resultEl = el('div', { class: 'cfp-result cfx-dn' });
    const statusEl = el('div', { class: 'cfx-status' });
    const modalEl = el('div', { class: 'cfx-modal', hidden: true });
    const ghostEl = el('div', { class: 'cfx-ghost', hidden: true });
    setKids(rootEl, [
      topEl,
      el('div', { class: 'cfp-body' }, [fieldsEl, el('div', { class: 'cfp-main' }, [zonesEl, optionsEl, paramsEl, resultEl])]),
      statusEl, modalEl, ghostEl,
    ]);
    host.replaceChildren(rootEl);

    function fields() { return allFields(state.fields, state.def); }
    function notify(message, kind) {
      state.status = message || '';
      if (opts.onNotify) opts.onNotify(message, kind || 'info');
      renderStatus();
    }
    function fail(error) {
      state.busy = false;
      state.error = (error && error.message) || String(error);
      if (error && arr(error.errors).length) state.error += ' ' + error.errors.join(' ');
      renderResult();
      renderStatus();
    }

    // ---- tanım değişikliği ve çalıştırma

    function change(next, keepResult) {
      state.def = normalize(next);
      if (opts.onChange) opts.onChange(getDefinition());
      renderZones();
      renderOptions();
      renderParams();
      renderFields();
      if (!keepResult && state.auto) run();
      else renderTop();
    }

    function getDefinition() { return prepare(state.def, state.source, fields(), L); }

    /** Tanımdaki parametrelerin değerleri (boş bırakılanlar gönderilmez: sunucu varsayılanı uygular). */
    function parameterValues() {
      const values = {};
      state.def.parameters.forEach(function (parameter) {
        const value = state.params[parameter.name];
        if (value !== undefined && value !== null && value !== '') values[parameter.name] = value;
      });
      return values;
    }

    async function run() {
      if (!client || !state.source || !isRunnable(state.def)) {
        state.result = null;
        state.error = '';
        renderResult();
        renderStatus();
        return;
      }
      const sequence = ++state.sequence;
      state.busy = true;
      state.error = '';
      renderStatus();
      try {
        const result = await client.run(getDefinition(), parameterValues());
        if (sequence !== state.sequence) return; // daha yeni bir istek var
        state.busy = false;
        state.result = result;
        if (state.chartMeasure >= arr(result.measures).length) state.chartMeasure = 0;
        renderTop();
        renderResult();
        renderStatus();
      } catch (error) {
        if (sequence === state.sequence) fail(error);
      }
    }

    async function loadSource(name, keepDefinition) {
      state.source = name || '';
      state.fields = [];
      state.result = null;
      state.error = '';
      if (!keepDefinition) {
        state.def = normalize(null);
        state.current = null;
      }
      renderAll();
      if (!client || !state.source) return;
      try {
        const detail = await client.source(state.source);
        state.fields = arr(detail && detail.fields);
        renderAll();
        if (state.auto) run();
      } catch (error) {
        fail(error);
      }
    }

    async function loadSaved() {
      if (!client || !client.savedReports) return;
      try {
        state.saved = arr(await client.savedReports());
        renderTop();
      } catch (error) { /* kayıtlı raporlar isteğe bağlı: depo yoksa menü boş kalır */ }
    }

    async function openSaved(id) {
      try {
        const report = await client.savedReport(id);
        state.current = report;
        state.def = normalize(report.definition);
        await loadSource(report.dataSource || (report.definition && report.definition.dataSource) || '', true);
      } catch (error) {
        fail(error);
      }
    }

    // ---- pencere

    function closeDialog() {
      modalEl.hidden = true;
      setKids(modalEl, []);
      rootEl.focus();
    }

    /** body: öğeler; onApply false dönerse pencere açık kalır. */
    function openDialog(title, body, onApply, extra) {
      const errorEl = el('div', { class: 'cfx-error' });
      async function apply() {
        try {
          const outcome = await onApply(function (message) { errorEl.textContent = message; });
          if (outcome !== false) closeDialog();
        } catch (error) {
          errorEl.textContent = (error && error.message) || String(error);
        }
      }
      const dialog = el('div', { class: 'cfx-dialog cfx-up cfp-dialog', role: 'dialog', 'aria-label': title, on: { keydown: function (e) {
        if (e.key === 'Escape') { e.stopPropagation(); closeDialog(); }
        if (e.key === 'Enter' && e.target.tagName !== 'TEXTAREA') { e.preventDefault(); apply(); }
      } } }, [
        el('div', { class: 'cfx-bar', text: title }),
        el('div', { class: 'cfp-form' }, body.concat([errorEl])),
        el('div', { class: 'cfp-dialog-buttons' }, [
          extra || null, el('span', { class: 'cfx-grow' }),
          el('button', { class: 'cfx-btn', type: 'button', text: L.cancel, on: { click: closeDialog } }),
          el('button', { class: 'cfx-btn cfx-on', type: 'button', text: L.apply, on: { click: apply } }),
        ]),
      ]);
      setKids(modalEl, [dialog]);
      modalEl.hidden = false;
      const first = dialog.querySelector('input, select, textarea');
      if (first) first.focus();
    }

    function replaceItem(zone, index, item) {
      const next = normalize(state.def);
      next[zone][index] = item;
      change(next);
    }

    function removeButton(zone, index) {
      return el('button', { class: 'cfx-btn', type: 'button', text: L.remove, on: { click: function () { closeDialog(); change(removeItem(state.def, zone, index)); } } });
    }

    function dimensionDialog(zone, index) {
      const item = Object.assign({}, state.def[zone][index]);
      const field = fields().find(function (f) { return f.name === item.field; }) || { type: 'String' };
      const caption = el('input', { class: 'cfx-field', value: item.caption || '', placeholder: dimensionCaption(Object.assign({}, item, { caption: null }), fields(), L) });
      const grouping = field.type === 'Date' ? select(GROUPINGS, item.dateGrouping || 'None', function (g) { return L.groupings[g]; }, function () {}) : null;
      const range = field.type === 'Number' ? el('input', { class: 'cfx-field', type: 'number', min: 0, value: item.rangeSize || '' }) : null;
      const letter = field.type === 'String' ? el('input', { type: 'checkbox', checked: !!item.firstLetter }) : null;
      const sort = select(SORTS, item.sort || 'KeyAscending', function (s) { return L.sorts[s]; }, function () {});
      const byMeasure = select([''].concat(state.def.measures.map(function (m) { return m.name; })), item.sortByMeasure || '', function (name) {
        const measure = state.def.measures.find(function (m) { return m.name === name; });
        return measure ? measureCaption(measure, fields(), L) : '—';
      }, function () {});
      const top = el('input', { class: 'cfx-field', type: 'number', min: 0, value: item.top || '' });
      const others = el('input', { type: 'checkbox', checked: !!item.showOthers });
      openDialog(fieldCaption(fields(), item.field), [
        formRow(L.caption, caption),
        grouping ? formRow(L.dateGrouping, grouping) : null,
        range ? formRow(L.rangeSize, range) : null,
        letter ? formRow(L.firstLetter, letter) : null,
        formRow(L.sort, sort),
        formRow(L.sortByMeasure, byMeasure),
        formRow(L.top, top),
        formRow(L.showOthers, others),
      ], function () {
        const byValue = sort.value === 'MeasureAscending' || sort.value === 'MeasureDescending';
        replaceItem(zone, index, Object.assign({}, item, {
          caption: caption.value.trim() || null,
          dateGrouping: grouping ? grouping.value : item.dateGrouping,
          rangeSize: range ? (Number(range.value) > 0 ? Number(range.value) : null) : item.rangeSize,
          firstLetter: letter ? letter.checked : item.firstLetter,
          sort: sort.value,
          sortByMeasure: byValue ? (byMeasure.value || (state.def.measures[0] || {}).name || null) : null,
          top: Number(top.value) > 0 ? Math.floor(Number(top.value)) : null,
          showOthers: others.checked,
        }));
      }, removeButton(zone, index));
    }

    function measureDialog(index) {
      const item = Object.assign({}, state.def.measures[index]);
      const caption = el('input', { class: 'cfx-field', value: item.caption || '', placeholder: measureCaption(Object.assign({}, item, { caption: null }), fields(), L) });
      const aggregate = select(AGGREGATES, item.aggregate, function (a) { return L.aggregates[a]; }, function () { percentileRow.hidden = aggregate.value !== 'Percentile'; });
      const percentile = el('input', { class: 'cfx-field', type: 'number', min: 0, max: 1, step: 0.05, value: item.percentile === null || item.percentile === undefined ? 0.5 : item.percentile });
      const percentileRow = formRow(L.percentile, percentile);
      percentileRow.hidden = item.aggregate !== 'Percentile';
      const display = select(DISPLAYS, item.display || 'Value', function (d) { return L.displays[d]; }, function () {});
      const format = el('input', { class: 'cfx-field', value: item.format || '', placeholder: measureFormat(Object.assign({}, item, { format: null }), fields()) || 'P1' });
      openDialog(item.field ? fieldCaption(fields(), item.field) : L.count, [
        formRow(L.caption, caption), formRow(L.aggregate, aggregate), percentileRow, formRow(L.display, display), formRow(L.format, format, 'N2, N0, P1, C2'),
      ], function () {
        replaceItem('measures', index, Object.assign({}, item, {
          caption: caption.value.trim() || null, aggregate: aggregate.value,
          percentile: aggregate.value === 'Percentile' ? clamp(Number(percentile.value) || 0.5, 0, 1) : null,
          display: display.value, format: format.value.trim() || null,
        }));
      }, removeButton('measures', index));
    }

    function filterDialog(index) {
      const item = Object.assign({}, state.def.filters[index]);
      const field = fields().find(function (f) { return f.name === item.field; }) || { type: 'String' };
      const inputType = field.type === 'Date' ? 'date' : field.type === 'Number' ? 'number' : 'text';
      const operator = select(OPERATORS[field.type] || OPERATORS.String, item.operator, function (o) { return L.operators[o]; }, layout);
      const from = el('input', { class: 'cfx-field', type: inputType, value: hasValue(item.values[0]) ? String(item.values[0]).slice(0, inputType === 'date' ? 10 : undefined) : '' });
      const to = el('input', { class: 'cfx-field', type: inputType, value: hasValue(item.values[1]) ? String(item.values[1]).slice(0, inputType === 'date' ? 10 : undefined) : '' });
      const list = el('textarea', { class: 'cfx-field cfp-area', rows: 3, value: arr(item.values).filter(hasValue).join(', ') });
      const flag = el('input', { type: 'checkbox', checked: item.values[0] !== false });
      const fromRow = formRow(L.from, from), toRow = formRow(L.to, to), listRow = formRow(L.value, list, L.valuesHint), flagRow = formRow(L.value, flag);
      // Değer sabit yazılır ya da bir parametreden gelir (kullanıcı raporu çalıştırırken girer)
      const parameter = select([''].concat(state.def.parameters.map(function (p) { return p.name; })), item.parameter || '', function (name) { return name ? '?' + name : L.fixedValue; }, function () { layout(); });
      const parameterRow = formRow(L.parameter, parameter);
      parameterRow.hidden = state.def.parameters.length === 0;
      function layout() {
        const op = operator.value;
        const none = op === 'IsNull' || op === 'IsNotNull' || !!parameter.value;
        const many = op === 'In' || op === 'NotIn';
        const bool = field.type === 'Boolean' && !none;
        fromRow.hidden = none || many || bool;
        fromRow.firstChild.textContent = op === 'Between' ? L.from : L.value;
        toRow.hidden = op !== 'Between';
        listRow.hidden = !many;
        flagRow.hidden = !bool;
      }
      layout();
      function typed(text) {
        if (text === '') return null;
        if (field.type === 'Number') {
          const n = Number(String(text).replace(',', '.'));
          return Number.isNaN(n) ? text : n;
        }
        return text;
      }
      openDialog(fieldCaption(fields(), item.field), [formRow(L.operator, operator), parameterRow, fromRow, toRow, listRow, flagRow], function () {
        const op = operator.value;
        let values;
        if (op === 'IsNull' || op === 'IsNotNull' || parameter.value) values = [];
        else if (field.type === 'Boolean') values = [flag.checked];
        else if (op === 'In' || op === 'NotIn') values = parseValues(list.value, field.type);
        else if (op === 'Between') values = [typed(from.value), typed(to.value)];
        else values = [typed(from.value)];
        replaceItem('filters', index, Object.assign({}, item, { operator: op, values: values, parameter: op === 'IsNull' || op === 'IsNotNull' ? null : parameter.value || null }));
      }, removeButton('filters', index));
    }

    function calculatedDialog(existing) {
      const name = el('input', { class: 'cfx-field', value: existing ? existing.name : '', disabled: !!existing });
      const caption = el('input', { class: 'cfx-field', value: existing ? existing.caption || '' : '' });
      const expression = el('textarea', { class: 'cfx-field cfp-area', rows: 4, value: existing ? existing.expression : '' });
      const extra = existing ? el('button', { class: 'cfx-btn', type: 'button', text: L.remove, on: { click: function () { closeDialog(); change(removeCalculatedField(state.def, existing.name)); } } }) : null;
      openDialog(L.calculatedField, [formRow(L.calculatedFieldName, name), formRow(L.caption, caption), formRow(L.expression, expression, L.expressionHint)], async function (error) {
        const key = name.value.trim();
        if (!/^[A-Za-z_][A-Za-z0-9_]*$/.test(key)) { error(L.calculatedFieldName + ': A-Z, 0-9, _'); return false; }
        if (!existing && fields().some(function (f) { return f.name.toLowerCase() === key.toLowerCase(); })) { error(L.calculatedFieldName + ': ' + key); return false; }
        if (!expression.value.trim()) { error(L.expression); return false; }
        const next = normalize(state.def);
        const item = { name: key, caption: caption.value.trim() || null, expression: expression.value.trim() };
        const at = next.calculatedFields.findIndex(function (c) { return c.name === key; });
        if (at >= 0) next.calculatedFields[at] = item;
        else next.calculatedFields.push(item);
        // Sunucu ifadeyi denetler: hata varsa pencere açık kalır
        if (client && client.validate) {
          const check = await client.validate(prepare(next, state.source, allFields(state.fields, next), L));
          if (check && check.valid === false) { error(arr(check.errors).join(' ')); return false; }
        }
        change(next);
        return true;
      }, extra);
    }

    /** Parametre tanımları: ad, tip, başlık, isteğe bağlı. Silinen parametreye bağlı filtreler sabit değere döner. */
    function parametersDialog() {
      let draft = state.def.parameters.map(function (p) { return Object.assign({}, p); });
      const listEl = el('div', { class: 'cfp-param-list' });
      function draw() {
        setKids(listEl, draft.length === 0 ? [el('div', { class: 'cfx-hint', text: L.noParameters })] : draft.map(function (parameter, index) {
          return el('div', { class: 'cfp-param-row' }, [
            el('input', { class: 'cfx-field', placeholder: L.parameterName, 'aria-label': L.parameterName, value: parameter.name || '', on: { input: function (e) { parameter.name = e.target.value.trim(); } } }),
            select(['String', 'Number', 'Date', 'Boolean'], parameter.type || 'String', function (t) { return L.types[t]; }, function (t) { parameter.type = t; }),
            el('input', { class: 'cfx-field', placeholder: L.caption, 'aria-label': L.caption, value: parameter.caption || '', on: { input: function (e) { parameter.caption = e.target.value.trim() || null; } } }),
            el('label', { class: 'cfp-check' }, [el('input', { type: 'checkbox', checked: parameter.allowNull !== false, on: { change: function (e) { parameter.allowNull = e.target.checked; } } }), L.allowNull]),
            el('button', { class: 'cfp-x', type: 'button', title: L.remove, 'aria-label': L.remove, text: '×', on: { click: function () { draft.splice(index, 1); draw(); } } }),
          ]);
        }));
      }
      draw();
      const add = el('button', { class: 'cfx-btn', type: 'button', text: L.addParameter, on: { click: function () {
        let n = draft.length + 1;
        while (draft.some(function (p) { return p.name === 'p' + n; })) n++;
        draft.push({ name: 'p' + n, type: 'String', allowNull: true });
        draw();
      } } });
      openDialog(L.parameters, [listEl], function (error) {
        const names = draft.map(function (p) { return String(p.name || '').toLowerCase(); });
        const bad = draft.find(function (p, i) { return !/^[A-Za-z_][A-Za-z0-9_]*$/.test(p.name || '') || names.indexOf(names[i]) !== i; });
        if (bad) { error(L.parameterName + ': ' + (bad.name || '?') + ' (A-Z, 0-9, _)'); return false; }
        const next = normalize(state.def);
        next.parameters = draft.map(function (p) { return Object.assign({ allowNull: true }, p); });
        next.filters = next.filters.map(function (f) {
          return f.parameter && names.indexOf(String(f.parameter).toLowerCase()) < 0 ? Object.assign({}, f, { parameter: null }) : f;
        });
        Object.keys(state.params).forEach(function (key) { if (names.indexOf(key.toLowerCase()) < 0) delete state.params[key]; });
        change(next);
        return true;
      }, add);
    }

    /** Parametre değerleri: rapor bunlarla çalışır. */
    function renderParams() {
      const shown = state.def.parameters.filter(function (p) { return !p.hidden; });
      paramsEl.hidden = shown.length === 0;
      setKids(paramsEl, shown.map(function (parameter) {
        const current = state.params[parameter.name];
        function set(value) {
          state.params[parameter.name] = value;
          if (state.auto) run();
        }
        let control;
        if (arr(parameter.options).length > 0) {
          control = select([''].concat(parameter.options.map(function (o) { return String(o.value); })), current === undefined || current === null ? '' : String(current), function (v) {
            const option = parameter.options.find(function (o) { return String(o.value) === v; });
            return v === '' ? L.anyValue : (option && option.label) || v;
          }, function (v) {
            const option = parameter.options.find(function (o) { return String(o.value) === v; });
            set(option ? option.value : null);
          });
        } else if (parameter.type === 'Boolean') {
          control = select(['', 'true', 'false'], current === true ? 'true' : current === false ? 'false' : '', function (v) { return v === '' ? L.anyValue : v === 'true' ? '✓' : '✗'; }, function (v) { set(v === '' ? null : v === 'true'); });
        } else {
          control = el('input', {
            class: 'cfx-field', type: parameter.type === 'Date' ? 'date' : parameter.type === 'Number' ? 'number' : 'text',
            value: current === undefined || current === null ? '' : String(current),
            on: { change: function (e) {
              const text = e.target.value.trim();
              if (text === '') set(null);
              else if (parameter.type === 'Number') set(Number.isNaN(Number(text.replace(',', '.'))) ? text : Number(text.replace(',', '.')));
              else set(text);
            } },
          });
        }
        return el('label', { class: 'cfp-param' }, [el('span', { text: parameter.caption || parameter.name }), control]);
      }));
    }

    function saveDialog(asNew) {
      const current = asNew ? null : state.current;
      const name = el('input', { class: 'cfx-field', value: current ? current.name : (state.def.title || '') });
      const description = el('input', { class: 'cfx-field', value: current ? current.description || '' : '' });
      const shared = el('input', { type: 'checkbox', checked: current ? !!current.isShared : false });
      openDialog(asNew || !current ? L.saveAs : L.save, [formRow(L.reportName, name), formRow(L.description, description), formRow(L.shared, shared)], async function (error) {
        if (!name.value.trim()) { error(L.nameRequired); return false; }
        const request = { name: name.value.trim(), description: description.value.trim() || null, isShared: shared.checked, definition: getDefinition() };
        state.current = current && current.canEdit !== false ? await client.updateReport(current.id, request) : await client.createReport(request);
        notify(L.saved, 'success');
        await loadSaved();
        return true;
      });
    }

    async function deleteCurrent() {
      if (!state.current || !window.confirm(L.deleteConfirm)) return;
      try {
        await client.deleteReport(state.current.id);
        state.current = null;
        notify(L.deleted, 'success');
        await loadSaved();
      } catch (error) {
        fail(error);
      }
    }

    // ---- ayrıntıya inme: hücreyi oluşturan ham satırlar (sunucuda sayfalanır ve sıralanır)

    function detailsDialog(r, c) {
      const result = state.result;
      const row = result && result.rows[r], column = result && result.columns[c];
      if (!row || !column || row.kind === 'Others' || column.kind === 'Others') return;

      const definition = getDefinition(), parameters = parameterValues();
      const view = { offset: 0, limit: 50, sortField: null, sortDescending: false, data: null, busy: false, error: null, token: 0 };
      const where = arr(row.labels).concat(arr(column.labels)).join(' · ') || L.total;
      const title = L.details + ': ' + where;
      const bodyEl = el('div', { class: 'cfp-details-body' });
      const statusEl = el('span', { class: 'cfx-dim cfp-details-status' });
      const previous = el('button', { class: 'cfx-btn', type: 'button', text: L.previous, on: { click: function () { page(-1); } } });
      const next = el('button', { class: 'cfx-btn', type: 'button', text: L.next, on: { click: function () { page(1); } } });

      function page(direction) {
        view.offset = Math.max(0, view.offset + direction * view.limit);
        load();
      }

      function sortBy(name) {
        view.sortDescending = view.sortField === name ? !view.sortDescending : false;
        view.sortField = name;
        view.offset = 0;
        load();
      }

      function draw() {
        const data = view.data;
        previous.disabled = view.busy || view.offset === 0;
        next.disabled = view.busy || !data || view.offset + view.limit >= data.totalCount;
        if (view.error) { setKids(bodyEl, [el('div', { class: 'cfx-hint cfx-error', text: view.error })]); statusEl.textContent = ''; return; }
        if (!data) { setKids(bodyEl, [el('div', { class: 'cfx-hint', text: L.running })]); statusEl.textContent = ''; return; }
        if (data.totalCount === 0) { setKids(bodyEl, [el('div', { class: 'cfx-hint', text: L.noDetails })]); statusEl.textContent = ''; return; }

        const fields = arr(data.fields);
        const head = el('tr', null, fields.map(function (field) {
          const mark = view.sortField === field.name ? (view.sortDescending ? ' ▾' : ' ▴') : '';
          return el('th', { scope: 'col', class: 'cfp-clickable' + (field.type === 'Number' ? ' cfp-num' : ''), text: (field.caption || field.name) + mark,
            on: { click: function () { sortBy(field.name); } } });
        }));
        const lines = arr(data.rows).map(function (values) {
          return el('tr', null, fields.map(function (field, i) {
            const value = values[i];
            const text = value === null || value === undefined ? '' : typeof value === 'boolean' ? (value ? '✓' : '') : formatValue(value, field.format, fmt);
            return el('td', { class: typeof value === 'number' ? 'cfp-num' : null, text: text });
          }));
        });
        setKids(bodyEl, [el('table', { class: 'cfp-table cfp-details-table' }, [el('thead', null, [head]), el('tbody', null, lines)])]);
        statusEl.textContent = L.detailRows.replace('{0}', String(view.offset + 1)).replace('{1}', String(Math.min(view.offset + view.limit, data.totalCount))).replace('{2}', String(data.totalCount));
      }

      async function load() {
        const token = ++view.token;
        view.busy = true; view.error = null;
        draw();
        try {
          const data = await client.drillDown({
            definition: definition, parameters: parameters, rowKeys: arr(row.keys), columnKeys: arr(column.keys),
            offset: view.offset, limit: view.limit, sortField: view.sortField, sortDescending: view.sortDescending,
          });
          if (token !== view.token) return;
          view.data = data;
        } catch (error) {
          if (token !== view.token) return;
          view.error = (error && error.message) || String(error);
        }
        view.busy = false;
        draw();
      }

      const dialog = el('div', { class: 'cfx-dialog cfx-up cfp-dialog cfp-details', role: 'dialog', 'aria-label': title, tabindex: '-1', on: { keydown: function (e) {
        if (e.key === 'Escape') { e.stopPropagation(); view.token++; closeDialog(); }
      } } }, [
        el('div', { class: 'cfx-bar', text: title }),
        bodyEl,
        el('div', { class: 'cfp-dialog-buttons' }, [
          statusEl, el('span', { class: 'cfx-grow' }), previous, next,
          el('button', { class: 'cfx-btn cfx-on', type: 'button', text: L.close, on: { click: function () { view.token++; closeDialog(); } } }),
        ]),
      ]);
      setKids(modalEl, [dialog]);
      modalEl.hidden = false;
      if (dialog.focus) dialog.focus();
      load();
    }

    async function exportAs(format) {
      if (!client || !client.exportReport || !isRunnable(state.def)) return;
      try {
        const file = await client.exportReport({ definition: getDefinition(), parameters: parameterValues(), format: format, title: state.def.title || (state.current && state.current.name) || null });
        if (window.CanFxReporting && window.CanFxReporting.download) window.CanFxReporting.download(file);
      } catch (error) {
        fail(error);
      }
    }

    // ---- sürükle bırak (alan listesinden bölgeye, bölgeden bölgeye)

    function insertIndex(zoneEl, x, y) {
      const chips = Array.prototype.slice.call(zoneEl.querySelectorAll('.cfp-chip'));
      for (let i = 0; i < chips.length; i++) {
        const box = chips[i].getBoundingClientRect();
        if (y < box.top + box.height / 2 || (y <= box.bottom && x < box.left + box.width / 2)) return i;
      }
      return chips.length;
    }

    function startDrag(event, payload, label) {
      if (event.button !== undefined && event.button !== 0) return;
      const startX = event.clientX, startY = event.clientY;
      let dragging = false, over = null;
      function zoneAt(x, y) {
        const target = document.elementFromPoint(x, y);
        return target && target.closest ? target.closest('.cfp-zone') : null;
      }
      function move(e) {
        if (!dragging && Math.abs(e.clientX - startX) + Math.abs(e.clientY - startY) < 5) return;
        if (!dragging) {
          dragging = true;
          ghostEl.textContent = label;
          ghostEl.hidden = false;
        }
        const rootBox = rootEl.getBoundingClientRect();
        ghostEl.style.left = (e.clientX - rootBox.left + 10) + 'px';
        ghostEl.style.top = (e.clientY - rootBox.top + 10) + 'px';
        const zone = zoneAt(e.clientX, e.clientY);
        if (zone !== over) {
          if (over) over.classList.remove('cfp-over');
          over = zone;
          if (over) over.classList.add('cfp-over');
        }
      }
      function up(e) {
        window.removeEventListener('pointermove', move);
        window.removeEventListener('pointerup', up);
        ghostEl.hidden = true;
        if (over) over.classList.remove('cfp-over');
        if (!dragging) return;
        payload.dragged = true;
        const zone = zoneAt(e.clientX, e.clientY);
        if (!zone) {
          if (payload.zone) change(removeItem(state.def, payload.zone, payload.index)); // bölgeden dışarı bırakılan alan kaldırılır
          return;
        }
        const target = zone.getAttribute('data-zone');
        const index = insertIndex(zone, e.clientX, e.clientY);
        if (payload.zone) change(moveItem(state.def, payload.zone, payload.index, target, index, fields()));
        else change(addField(state.def, target, payload.field, index));
      }
      window.addEventListener('pointermove', move);
      window.addEventListener('pointerup', up);
    }

    // ---- çizim

    function renderTop() {
      const runnable = isRunnable(state.def);
      const measures = state.result ? arr(state.result.measures) : [];
      function toggle(view) {
        return el('button', { class: 'cfx-btn' + (state.view === view ? ' cfx-on' : ''), type: 'button', text: L[view], on: { click: function () { state.view = view; renderTop(); renderResult(); } } });
      }
      function menu(label, icon, items, empty) {
        const list = el('div', { class: 'cfx-menu cfx-up', hidden: true }, items.length ? items : [el('div', { class: 'cfx-hint', text: empty || '' })]);
        const wrap = el('div', { class: 'cfx-menu-wrap' }, [
          el('button', { class: 'cfx-btn', type: 'button', text: label, on: { click: function (e) { e.stopPropagation(); const open = list.hidden; closeMenus(); list.hidden = !open; } } }),
          list,
        ]);
        return wrap;
      }
      const sourceSelect = select([''].concat(state.sources.map(function (s) { return s.name; })), state.source, function (name) {
        const source = state.sources.find(function (s) { return s.name === name; });
        return source ? source.caption || source.name : L.chooseSource;
      }, function (name) { loadSource(name); });

      setKids(topEl, [
        el('span', { class: 'cfx-title', text: (state.current && state.current.name) || state.def.title || L.pivot }),
        sourceSelect,
        el('span', { class: 'cfx-sep' }),
        el('button', { class: 'cfx-btn', type: 'button', text: L.newReport, on: { click: function () { state.current = null; change(normalize(null)); } } }),
        client && client.savedReports ? menu(L.open, 'Open', state.saved.map(function (report) {
          return el('button', { class: 'cfx-tool', type: 'button', title: report.description || '', on: { click: function () { closeMenus(); openSaved(report.id); } } }, [
            el('span', { text: report.name }), report.isShared ? el('span', { class: 'cfx-dim', text: ' · ' + (report.ownerName || L.shared) }) : null,
          ]);
        }), L.noSaved) : null,
        client && client.createReport ? el('button', { class: 'cfx-btn', type: 'button', text: L.save, disabled: !runnable, on: { click: function () { saveDialog(false); } } }) : null,
        client && client.createReport && state.current ? el('button', { class: 'cfx-btn', type: 'button', text: L.saveAs, on: { click: function () { saveDialog(true); } } }) : null,
        state.current && state.current.canEdit !== false && client && client.deleteReport ? el('button', { class: 'cfx-btn', type: 'button', text: L.deleteReport, on: { click: deleteCurrent } }) : null,
        el('span', { class: 'cfx-sep' }),
        el('button', { class: 'cfx-btn cfx-on', type: 'button', text: L.run, disabled: !runnable || !state.source, on: { click: run } }),
        el('label', { class: 'cfp-check' }, [el('input', { type: 'checkbox', checked: state.auto, on: { change: function (e) { state.auto = e.target.checked; if (state.auto) run(); } } }), L.autoRun]),
        el('span', { class: 'cfx-grow' }),
        toggle('table'), toggle('chart'),
        state.view === 'chart' ? select(['bar', 'line', 'pie'], state.chartType, function (t) { return L[t]; }, function (t) { state.chartType = t; renderResult(); }) : null,
        state.view === 'chart' && measures.length > 1 ? select(measures.map(function (m, i) { return String(i); }), String(state.chartMeasure), function (i) { return measures[Number(i)].caption; }, function (i) { state.chartMeasure = Number(i); renderResult(); }) : null,
        client && client.exportReport ? menu(L.exportMenu, 'Export', EXPORTS.map(function (format) {
          return el('button', { class: 'cfx-tool', type: 'button', text: format[1], disabled: !runnable, on: { click: function () { closeMenus(); exportAs(format[0]); } } });
        })) : null,
        opts.themeToggle === false ? null : el('button', { class: 'cfx-btn', type: 'button', text: L.theme, on: { click: function () { setTheme(state.theme === 'dark' ? 'light' : 'dark'); } } }),
      ]);
    }

    function closeMenus() {
      Array.prototype.forEach.call(rootEl.querySelectorAll('.cfx-menu'), function (m) { m.hidden = true; });
    }

    function renderFields() {
      const query = state.search.trim().toLowerCase();
      const list = fields().filter(function (f) { return !query || f.name.toLowerCase().indexOf(query) >= 0 || String(f.caption || '').toLowerCase().indexOf(query) >= 0; });
      const search = el('input', { class: 'cfx-field cfp-search', type: 'search', placeholder: L.searchFields, value: state.search, on: { input: function (e) {
        state.search = e.target.value;
        renderFieldList(listEl);
      } } });
      const listEl = el('div', { class: 'cfp-field-list' });
      setKids(fieldsEl, [
        el('div', { class: 'cfx-bar', text: L.fields }), search, listEl,
        state.source ? el('button', { class: 'cfx-btn cfp-add-calculated', type: 'button', text: '+ ' + L.calculatedField, on: { click: function () { calculatedDialog(null); } } }) : null,
      ]);
      renderFieldList(listEl, list);
    }

    function renderFieldList(listEl, prepared) {
      const query = state.search.trim().toLowerCase();
      const list = prepared || fields().filter(function (f) { return !query || f.name.toLowerCase().indexOf(query) >= 0 || String(f.caption || '').toLowerCase().indexOf(query) >= 0; });
      if (!state.source) { setKids(listEl, [el('div', { class: 'cfx-hint', text: L.chooseSource })]); return; }
      setKids(listEl, list.map(function (field) {
        const payload = { field: field };
        const node = el('button', {
          class: 'cfx-node cfp-field', type: 'button', title: field.name + ' · ' + field.type + (field.isCalculated ? ' · ' + L.calculated : ''),
          on: {
            pointerdown: function (e) { startDrag(e, payload, field.caption || field.name); },
            dblclick: function () { change(addField(state.def, field.type === 'Number' ? 'measures' : 'rows', field)); },
          },
        }, [
          el('span', { class: 'cfp-type cfp-type-' + String(field.type).toLowerCase(), text: field.type === 'Number' ? '#' : field.type === 'Date' ? '◷' : field.type === 'Boolean' ? '✓' : 'A' }),
          el('span', { class: 'cfp-field-name', text: field.caption || field.name }),
        ]);
        // Hesaplanmış alan: yanındaki ƒ düğmesi ifadeyi düzenler
        const edit = field.isCalculated ? el('button', { class: 'cfp-x', type: 'button', title: L.calculatedField, 'aria-label': L.calculatedField, text: 'ƒ', on: { click: function () {
          calculatedDialog(state.def.calculatedFields.find(function (c) { return c.name === field.name; }));
        } } }) : null;
        return el('div', { class: 'cfp-field-row' }, [node, edit]);
      }));
    }

    function chipLabel(zone, item) {
      if (zone === 'measures') return measureCaption(item, fields(), L);
      if (zone === 'filters') return filterSummary(item, fields(), L);
      return dimensionCaption(item, fields(), L);
    }

    function renderZones() {
      setKids(zonesEl, ZONES.map(function (zone) {
        const items = state.def[zone];
        const title = zone === 'measures' ? L.values : L[zone];
        return el('div', { class: 'cfp-zone cfx-dn', data: { zone: zone } }, [
          el('div', { class: 'cfp-zone-title', text: title }),
          el('div', { class: 'cfp-chips' }, items.length ? items.map(function (item, index) {
            const payload = { zone: zone, index: index };
            const incomplete = zone === 'filters' && !isFilterComplete(item);
            return el('span', { class: 'cfp-chip' + (incomplete ? ' cfp-incomplete' : ''), on: { pointerdown: function (e) { if (e.target.tagName !== 'BUTTON' || !e.target.classList.contains('cfp-x')) startDrag(e, payload, chipLabel(zone, item)); } } }, [
              el('button', { class: 'cfp-chip-label', type: 'button', text: chipLabel(zone, item), on: { click: function () {
                if (payload.dragged) { payload.dragged = false; return; }
                if (zone === 'measures') measureDialog(index);
                else if (zone === 'filters') filterDialog(index);
                else dimensionDialog(zone, index);
              } } }),
              el('button', { class: 'cfp-x', type: 'button', title: L.remove, 'aria-label': L.remove, text: '×', on: { click: function () { change(removeItem(state.def, zone, index)); } } }),
            ]);
          }) : [el('span', { class: 'cfp-drop cfx-dim', text: L.dropHere })]),
          zone === 'measures' && state.source ? el('button', { class: 'cfp-add-count', type: 'button', text: '+ ' + L.count, on: { click: function () {
            const next = normalize(state.def);
            next.measures.push({ field: null, aggregate: 'Count', name: uniqueMeasureName(next) });
            change(next);
          } } }) : null,
        ]);
      }));
    }

    function renderOptions() {
      function check(key) {
        return el('label', { class: 'cfp-check' }, [el('input', { type: 'checkbox', checked: state.def[key] !== false, on: { change: function (e) {
          const next = normalize(state.def);
          next[key] = e.target.checked;
          change(next);
        } } }), L[key]]);
      }
      const title = el('input', { class: 'cfx-field cfp-title-input', placeholder: L.title, value: state.def.title || '', on: { change: function (e) {
        const next = normalize(state.def);
        next.title = e.target.value.trim() || null;
        change(next, true);
      } } });
      const expression = el('input', { class: 'cfx-field cfp-expression', placeholder: L.filterExpression + ": [amount] > 100 and [country] = 'TR'", value: state.def.filterExpression || '', on: { change: function (e) {
        const next = normalize(state.def);
        next.filterExpression = e.target.value.trim() || null;
        change(next);
      } } });
      const parameters = el('button', { class: 'cfx-btn', type: 'button', text: L.parameters + (state.def.parameters.length ? ' (' + state.def.parameters.length + ')' : '') + '…', on: { click: parametersDialog } });
      setKids(optionsEl, [title, check('showSubtotals'), check('showRowGrandTotal'), check('showColumnGrandTotal'), parameters, expression]);
    }

    function renderResult() {
      if (state.error) { setKids(resultEl, [el('div', { class: 'cfx-hint cfx-error', text: state.error })]); return; }
      if (!state.source) { setKids(resultEl, [el('div', { class: 'cfp-empty' }, [el('strong', { text: L.chooseSource })])]); return; }
      if (!isRunnable(state.def) || !state.result) {
        setKids(resultEl, [el('div', { class: 'cfp-empty' }, [el('strong', { text: L.empty }), el('span', { class: 'cfx-dim', text: L.emptyHint })])]);
        return;
      }
      const common = { culture: fmt.culture, currency: fmt.currency, totalLabel: L.total, noDataLabel: L.noData };
      const drill = client && client.drillDown ? { onCellClick: detailsDialog } : null;
      setKids(resultEl, [state.view === 'chart'
        ? chart(state.result, Object.assign({ type: state.chartType, measure: state.chartMeasure }, common))
        : table(state.result, Object.assign({}, common, drill))]);
    }

    function renderStatus() {
      const parts = [];
      if (state.busy) parts.push(el('span', { text: L.running }));
      if (state.result && !state.busy && !state.error) {
        const mode = String(state.result.mode || '').toLowerCase() === 'database' ? L.inDatabase : L.inMemory;
        parts.push(el('span', { text: Number(state.result.matchedRowCount || 0).toLocaleString(fmt.culture) + ' / ' + Number(state.result.sourceRowCount || 0).toLocaleString(fmt.culture) + ' ' + L.records + ' · ' + mode }));
      }
      if (state.status) parts.push(el('span', { text: state.status }));
      if (state.error) parts.push(el('span', { class: 'cfx-error', text: state.error }));
      setKids(statusEl, parts);
    }

    function renderAll() {
      renderTop();
      renderFields();
      renderZones();
      renderOptions();
      renderParams();
      renderResult();
      renderStatus();
    }

    function setTheme(theme) {
      state.theme = resolveTheme(theme);
      rootEl.classList.toggle('cfx-dark', state.theme === 'dark');
    }

    rootEl.addEventListener('click', closeMenus);
    setTheme(opts.theme || 'auto');
    renderAll();

    (async function start() {
      if (!client) return;
      try {
        state.sources = arr(await client.sources());
        renderTop();
      } catch (error) {
        fail(error);
      }
      loadSaved();
      if (opts.report) await openSaved(opts.report);
      else if (state.source) await loadSource(state.source, true);
    })();

    return {
      element: rootEl,
      getDefinition: getDefinition,
      setDefinition: function (definition, source) {
        state.def = normalize(definition);
        state.current = null;
        return loadSource(source || (definition && definition.dataSource) || state.source, true);
      },
      run: run,
      setTheme: setTheme,
    };
  }

  // ------------------------------------------------------------------ gösterge paneli

  /**
   * Gösterge paneli (sunucuda AddDashboard ile tanımlı). options: { client, name, parameters, locale, culture, currency, theme, refreshSeconds }
   * Dönen nesne: { refresh, setTheme, element, dispose }
   */
  function dashboard(host, options) {
    const opts = options || {};
    const L = labelsOf(opts.locale);
    const fmt = { culture: opts.culture, currency: opts.currency, totalLabel: L.total, noDataLabel: L.noData };
    const rootEl = el('div', { class: 'cfx cfp cfp-dashboard', tabIndex: 0 });
    const titleEl = el('span', { class: 'cfx-title', text: L.dashboard });
    const gridEl = el('div', { class: 'cfp-board' });
    const statusEl = el('div', { class: 'cfx-status' });
    setKids(rootEl, [el('div', { class: 'cfx-row' }, [titleEl, el('span', { class: 'cfx-grow' }), el('button', { class: 'cfx-btn', type: 'button', text: L.run, on: { click: refresh } })]), gridEl, statusEl]);
    host.replaceChildren(rootEl);
    let timer = null;

    function widget(w) {
      let body;
      if (w.error) body = el('div', { class: 'cfx-hint cfx-error', text: w.error });
      else if (!w.result) body = el('div', { class: 'cfx-hint', text: L.noAccess });
      else if (w.kind === 'Kpi') {
        // Tek sayı: genel toplam satırı ve sütunundaki değer
        const result = w.result;
        const row = Math.max(0, result.rows.findIndex(function (r) { return r.kind === 'GrandTotal'; }));
        const column = Math.max(0, result.columns.findIndex(function (c) { return c.kind === 'GrandTotal'; }));
        const measure = result.measures[w.measure || 0] || {};
        body = el('div', { class: 'cfp-kpi' }, [
          el('div', { class: 'cfp-kpi-value', text: formatValue(cellValue(result, row, column, w.measure || 0), measure.format, fmt) }),
          el('div', { class: 'cfx-dim', text: measure.caption || '' }),
        ]);
      } else if (w.kind === 'Chart') {
        body = chart(w.result, Object.assign({ type: String(w.chart || 'Bar').toLowerCase(), measure: w.measure || 0, height: 260 }, fmt));
      } else {
        body = table(w.result, fmt);
      }
      return el('section', { class: 'cfp-widget cfx-dn', style: { gridColumn: 'span ' + clamp(Number(w.width) || 6, 1, 12), minHeight: (clamp(Number(w.height) || 2, 1, 8) * 90) + 'px' } }, [
        el('div', { class: 'cfx-bar', text: w.title || w.name }), el('div', { class: 'cfp-widget-body' }, [body]),
      ]);
    }

    async function refresh() {
      if (!opts.client || !opts.name) return;
      setKids(statusEl, [el('span', { text: L.running })]);
      try {
        const result = await opts.client.runDashboard(opts.name, opts.parameters);
        titleEl.textContent = result.title || result.name || L.dashboard;
        setKids(gridEl, arr(result.widgets).map(widget));
        setKids(statusEl, []);
      } catch (error) {
        setKids(statusEl, [el('span', { class: 'cfx-error', text: (error && error.message) || String(error) })]);
      }
    }

    function setTheme(theme) { rootEl.classList.toggle('cfx-dark', resolveTheme(theme) === 'dark'); }

    setTheme(opts.theme || 'auto');
    refresh();
    if (Number(opts.refreshSeconds) > 0) timer = setInterval(refresh, Number(opts.refreshSeconds) * 1000);

    return { element: rootEl, refresh: refresh, setTheme: setTheme, dispose: function () { if (timer) clearInterval(timer); } };
  }

  window.CanFxPivot = {
    mount: mount, table: table, chart: chart, dashboard: dashboard, labels: LABELS, formatValue: formatValue,
    // Tanım modeli: arayüz dışında da (test, kendi ekranın) kullanılabilir
    model: {
      normalize: normalize, inferType: inferType, allFields: allFields, addField: addField, moveItem: moveItem, removeItem: removeItem,
      removeCalculatedField: removeCalculatedField, prepare: prepare, isRunnable: isRunnable, parseValues: parseValues,
      measureCaption: measureCaption, dimensionCaption: dimensionCaption, filterSummary: filterSummary, isFilterComplete: isFilterComplete,
      columnHeaderRows: columnHeaderRows, visibleRows: visibleRows, chartData: chartData, niceTicks: niceTicks,
    },
  };
})();
