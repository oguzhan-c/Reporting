// viewer.js: CanFx rapor görüntüleyicisi — bağımlılıksız tarayıcı modülü.
// Kullanım: CanFxViewer.mount(element, { client, report, parameters, culture, locale, theme })
// Sayfaları sunucu üretir (POST /documents/{ad}/pages): öğeler punto cinsinden konumlarıyla gelir, burada yalnızca çizilir.
// Böylece ekrandaki sayfa ile PDF / Excel / Word çıktısı aynı düzeni paylaşır.
(function () {
  'use strict';

  const Icons = window.CanFxIcons;
  const Reporting = window.CanFxReporting;

  // Arayüz dili: mount(host, { locale: 'tr' }). Sözlük i18n.js'tedir; yüklenmemişse ya da dil yoksa arayüz İngilizce kalır.
  // Raporun içeriği (sayfalar, parametre başlıkları, seçenekler) çevrilmez: 'raw' ile yazılır.
  let T = function (text) { return text; };
  function F(text) {
    const args = arguments;
    return T(text).replace(/\{(\d)\}/g, function (_, i) { const v = args[Number(i) + 1]; return v === undefined || v === null ? '' : String(v); });
  }
  const TRANSLATED = { text: 1, title: 1, placeholder: 1, 'aria-label': 1, label: 1 };
  const PT = 96 / 72;
  const SVG_NS = 'http://www.w3.org/2000/svg';
  const IMAGE_TYPES = /^image\/(png|jpeg|gif|bmp)$/;

  function obj(v) { return v && typeof v === 'object' && !Array.isArray(v) ? v : null; }
  function arr(v) { return Array.isArray(v) ? v : []; }
  function clamp(v, lo, hi) { return Math.max(lo, Math.min(hi, v)); }

  function el(tag, props, kids) {
    const node = document.createElement(tag);
    if (props) {
      Object.keys(props).forEach(function (key) {
        let value = props[key];
        if (value === undefined || value === null) return;
        if (TRANSLATED[key] === 1 && typeof value === 'string') value = T(value);
        if (key === 'class') node.className = value;
        else if (key === 'text' || key === 'raw') node.textContent = value;
        else if (key === 'icon') node.innerHTML = Icons.svg(value, 24); // ikonlar sabit, güvenilir metin
        else if (key === 'style') Object.assign(node.style, value);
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
  function setKids(node, kids) {
    node.replaceChildren.apply(node, arr(kids).filter(function (kid) { return kid !== null && kid !== undefined && kid !== false; }));
  }

  /** Yalnızca düz renk değerleri kabul edilir (sunucudan gelen metin CSS'e olduğu gibi girmesin). */
  function color(value) {
    if (typeof value !== 'string') return '';
    return /^#([0-9a-f]{3,4}|[0-9a-f]{6}|[0-9a-f]{8})$/i.test(value) || /^rgba?\([\d\s.,%]+\)$/i.test(value) ? value : '';
  }
  function dash(value) { return value === 'Dash' || value === 'DashDot' ? 'dashed' : value === 'Dot' ? 'dotted' : 'solid'; }
  function pt(value) { return (Number(value) || 0) + 'pt'; }
  function box(e) { return { left: pt(e.x), top: pt(e.y), width: pt(e.width), height: pt(e.height) }; }

  // ------------------------------------------------------------------ sayfa öğeleri

  function textNode(e, highlight) {
    const border = pt(e.borderWidth) + ' ' + dash(e.borderDash) + ' ' + (color(e.borderColor) || '#000');
    const top = e.verticalAlign === 'Top' || !e.verticalAlign;
    const style = {
      fontFamily: e.fontFamily ? '"' + String(e.fontFamily).replace(/["\\;]/g, '') + '", Helvetica, Arial, sans-serif' : '',
      fontSize: pt(e.fontSize), lineHeight: pt(e.lineHeight), padding: pt(e.padding),
      color: color(e.color) || '#000', fontWeight: e.bold ? 'bold' : '', fontStyle: e.italic ? 'italic' : '',
      textAlign: e.align === 'Center' ? 'center' : e.align === 'Right' ? 'right' : 'left',
      display: top ? '' : 'flex', flexDirection: top ? '' : 'column',
      justifyContent: e.verticalAlign === 'Middle' ? 'center' : e.verticalAlign === 'Bottom' ? 'flex-end' : '',
      textDecoration: [e.underline ? 'underline' : '', e.strikeout ? 'line-through' : ''].join(' ').trim(),
    };
    const frame = { background: color(e.background) };
    if (e.borderWidth > 0) {
      if (e.borderTop) frame.borderTop = border;
      if (e.borderRight) frame.borderRight = border;
      if (e.borderBottom) frame.borderBottom = border;
      if (e.borderLeft) frame.borderLeft = border;
    }
    const text = arr(e.lines).join('\n');
    const content = top ? [text] : [el('span', { raw: text })];
    const cls = 'cfv-el cfv-text' + (highlight ? ' cfv-match' : '');
    const angle = e.angle || 0;
    if (angle === 90 || angle === 180 || angle === 270) {
      // Dış kutu yerinde kalır (arka plan, kenarlık); iç kutu döndürülmüş boyutta çizilir.
      const sideways = angle !== 180;
      const transform = angle === 90 ? 'translate(0, ' + pt(e.height) + ') rotate(-90deg)'
        : angle === 180 ? 'translate(' + pt(e.width) + ', ' + pt(e.height) + ') rotate(180deg)'
          : 'translate(' + pt(e.width) + ', 0) rotate(90deg)';
      const inner = Object.assign({}, style, { left: '0', top: '0', width: pt(sideways ? e.height : e.width), height: pt(sideways ? e.width : e.height), transformOrigin: '0 0', transform: transform });
      return el('div', { class: 'cfv-el', style: Object.assign(box(e), frame) }, [el('div', { class: cls, style: inner }, content)]);
    }
    const all = Object.assign(box(e), style, frame);
    if (angle) { all.transform = 'rotate(' + -angle + 'deg)'; all.transformOrigin = '50% 50%'; }
    return el('div', { class: cls, style: all }, content);
  }

  function elementNode(e, highlight) {
    switch (e.type) {
      case 'text': return textNode(e, highlight);
      case 'line': {
        const length = Math.sqrt(e.width * e.width + e.height * e.height);
        const angle = Math.atan2(e.height, e.width) * 180 / Math.PI;
        return el('div', { class: 'cfv-el', style: {
          left: pt(e.x), top: pt(e.y), width: pt(length), height: '0', overflow: 'visible',
          borderTop: pt(e.thickness) + ' ' + dash(e.dash) + ' ' + (color(e.color) || '#000'), transformOrigin: '0 0', transform: 'rotate(' + angle + 'deg)',
        } });
      }
      case 'rectangle': {
        const style = Object.assign(box(e), { background: color(e.fill) });
        if (e.borderWidth > 0 && color(e.borderColor)) style.border = pt(e.borderWidth) + ' ' + dash(e.dash) + ' ' + color(e.borderColor);
        return el('div', { class: 'cfv-el', style: style });
      }
      case 'path': {
        const points = arr(e.points);
        if (points.length < 2) return null;
        const svg = document.createElementNS(SVG_NS, 'svg');
        svg.setAttribute('class', 'cfv-el');
        svg.setAttribute('width', pt(e.width));
        svg.setAttribute('height', pt(e.height));
        svg.setAttribute('viewBox', '0 0 ' + (Number(e.width) || 1) + ' ' + (Number(e.height) || 1));
        Object.assign(svg.style, { left: pt(e.x), top: pt(e.y), overflow: 'visible' });
        const path = document.createElementNS(SVG_NS, 'path');
        path.setAttribute('d', points.map(function (p, i) { return (i === 0 ? 'M' : 'L') + Number(p.x) + ' ' + Number(p.y); }).join(' ') + (e.closed ? ' Z' : ''));
        path.setAttribute('fill', color(e.fill) || 'none');
        if (e.stroke && e.strokeWidth > 0 && color(e.stroke)) {
          path.setAttribute('stroke', color(e.stroke));
          path.setAttribute('stroke-width', String(Number(e.strokeWidth)));
          if (e.dash && e.dash !== 'Solid') path.setAttribute('stroke-dasharray', e.dash === 'Dot' ? e.strokeWidth + ' ' + e.strokeWidth * 2 : e.strokeWidth * 4 + ' ' + e.strokeWidth * 2);
        }
        path.setAttribute('stroke-linejoin', 'round');
        svg.appendChild(path);
        return svg;
      }
      case 'image': {
        // Yalnızca bilinen görüntü tipleri (data: URI'ye başka içerik girmesin).
        if (!e.data || !IMAGE_TYPES.test(e.contentType || '')) return null;
        return el('div', { class: 'cfv-el', style: box(e) }, [el('img', {
          alt: e.alt || '', src: 'data:' + e.contentType + ';base64,' + e.data,
          style: { position: 'absolute', left: pt(e.imageX), top: pt(e.imageY), width: pt(e.imageWidth), height: pt(e.imageHeight) },
        })]);
      }
      case 'pdf':
        return el('div', { class: 'cfv-el cfv-pdf', style: box(e), text: 'PDF page ' + ((e.pageIndex || 0) + 1) });
      default:
        return null;
    }
  }

  /** Ayrıntı raporu bağlantısı: report:Ad?p=değer → { report, parameters }. */
  function parseDrill(link) {
    if (link.indexOf('report:') !== 0) return null;
    const rest = link.slice(7), at = rest.indexOf('?');
    const parameters = {};
    try {
      const report = decodeURIComponent(at < 0 ? rest : rest.slice(0, at));
      if (at >= 0) rest.slice(at + 1).split('&').forEach(function (pair) {
        if (!pair) return;
        const eq = pair.indexOf('=');
        parameters[decodeURIComponent(eq < 0 ? pair : pair.slice(0, eq))] = eq < 0 ? '' : decodeURIComponent(pair.slice(eq + 1));
      });
      return report ? { report: report, parameters: parameters } : null;
    } catch (e) { return null; }
  }

  // ------------------------------------------------------------------ görüntüleyici

  function mount(host, options) {
    const opts = options || {};
    T = window.CanFxI18n && opts.locale ? window.CanFxI18n.translator(opts.locale) : function (text) { return text; };
    const client = opts.client;
    const state = {
      reports: [], name: null, info: null, values: {}, lookups: {}, printed: null, scale: 1, page: 0,
      query: '', history: [], busy: false, message: '', error: false, theme: 'light', formats: null,
    };
    let observer = null, searchTimer = null, runToken = 0;

    // ---- iskelet

    const reportSelect = el('select', { class: 'cfx-field', 'aria-label': 'Report', style: { maxWidth: '220px' }, on: { change: function () { state.history = []; open(reportSelect.value, {}); } } });
    const pageInput = el('input', { class: 'cfx-field', type: 'number', min: 1, 'aria-label': 'Page', style: { width: '56px' }, on: { change: function () { goTo(Number(pageInput.value) - 1); } } });
    const pageCount = el('span', { text: '/ 0', style: { padding: '0 6px' } });
    const zoomLabel = el('span', { style: { minWidth: '44px', textAlign: 'center' } });
    const searchInput = el('input', { class: 'cfx-field', type: 'search', placeholder: 'Find in document', 'aria-label': 'Find in document', style: { width: '170px' } });
    const matchLabel = el('span', { style: { padding: '0 6px' } });
    const formEl = el('form', { class: 'cfv-form', on: { submit: function (e) { e.preventDefault(); run(); } } });
    const marksEl = el('div', { class: 'cfx-dn cfv-marks' });
    const marksBar = el('h2', { class: 'cfx-bar', text: 'Contents' });
    const pagesEl = el('main', { class: 'cfx-dn cfv-pages', tabIndex: 0 });
    const statusEl = el('footer', { class: 'cfx-status' });
    const toolRow = el('div', { class: 'cfx-row' });
    const buttons = [];

    function tool(icon, label, action, enabled) {
      const button = el('button', { class: 'cfx-tb', type: 'button', icon: icon, title: label, 'aria-label': label, on: { click: action } });
      buttons.push({ node: button, enabled: enabled });
      return button;
    }
    function sep() { return el('span', { class: 'cfx-sep' }); }
    function hasPages() { return !!state.printed && state.printed.pages.length > 0; }

    /** Açılır menü düğmesi: items() → [[değer, etiket]]. */
    function menuButton(label, items, pick, enabled) {
      const menu = el('div', { class: 'cfx-up cfx-menu', hidden: true });
      const button = el('button', { class: 'cfx-btn', type: 'button', text: label + ' \u25be', 'aria-haspopup': 'true', on: { click: function (e) {
        e.stopPropagation();
        if (!menu.hidden) { menu.hidden = true; return; }
        setKids(menu, items().map(function (item) {
          return el('button', { class: 'cfx-tool', type: 'button', text: item[1], on: { click: function () { menu.hidden = true; pick(item[0]); } } });
        }));
        menu.hidden = false;
      } } });
      document.addEventListener('click', function () { menu.hidden = true; });
      document.addEventListener('keydown', function (e) { if (e.key === 'Escape') menu.hidden = true; });
      buttons.push({ node: button, enabled: enabled });
      return el('span', { class: 'cfx-menu-wrap' }, [button, menu]);
    }

    const modal = el('div', { class: 'cfx-modal', hidden: true });
    const scheduleButton = el('button', { class: 'cfx-btn', type: 'button', text: 'Schedule\u2026', title: 'Send this report by e-mail on a schedule', on: { click: function () { openSchedule(); } } });
    buttons.push({ node: scheduleButton, enabled: function () { return canSchedule(); } });
    const backButton = tool('Back', 'Back to the previous report', back, function () { return state.history.length > 0; });
    setKids(toolRow, [
      backButton, reportSelect,
      tool('Run', 'Run the report again', function () { run(); }, function () { return !!state.name && !state.busy; }),
      sep(),
      tool('First page', 'First page', function () { goTo(0); }, hasPages),
      tool('Previous page', 'Previous page', function () { goTo(state.page - 1); }, hasPages),
      pageInput, pageCount,
      tool('Next page', 'Next page', function () { goTo(state.page + 1); }, hasPages),
      tool('Last page', 'Last page', function () { goTo(state.printed.pages.length - 1); }, hasPages),
      sep(),
      tool('Zoom out', 'Zoom out', function () { setScale(state.scale - 0.1); }, hasPages),
      zoomLabel,
      tool('Zoom in', 'Zoom in', function () { setScale(state.scale + 0.1); }, hasPages),
      tool('Fit width', 'Fit to width', fitWidth, hasPages),
      sep(),
      searchInput,
      tool('Previous page', 'Previous match', function () { stepMatch(-1); }, function () { return matchPages().length > 0; }),
      tool('Next page', 'Next match', function () { stepMatch(1); }, function () { return matchPages().length > 0; }),
      matchLabel,
      el('div', { class: 'cfx-grow' }),
      menuButton('Export', function () {
        const names = state.formats || ['Pdf', 'Html', 'Xlsx', 'Docx', 'Csv'];
        return names.map(function (f) { return [f, Reporting ? Reporting.formatLabel(f) : f]; });
      }, function (format) { exportAs(format, false); }, hasPages),
      tool('Print', 'Print (opens the PDF)', function () { exportAs('Pdf', true); }, hasPages),
      scheduleButton,
      opts.themeToggle === false ? null : el('button', { class: 'cfx-btn', type: 'button', text: 'Light / Dark', on: { click: function () { setTheme(state.theme === 'dark' ? 'light' : 'dark'); } } }),
    ]);

    const rootEl = el('div', { class: 'cfx cfv' }, [
      toolRow,
      el('div', { class: 'cfv-main' }, [
        el('aside', { class: 'cfx-up cfv-side' }, [el('h2', { class: 'cfx-bar', text: 'Parameters' }), formEl, marksBar, marksEl]),
        pagesEl,
      ]),
      statusEl, modal,
    ]);
    host.replaceChildren(rootEl);

    // ---- zamanlanmış gönderim: rapor seçili parametrelerle belirli zamanlarda basılır ve e-posta eki olarak gönderilir

    const WEEKDAYS = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
    const sched = { list: [], note: '', error: false, busy: false, form: null };
    function canSchedule() { return !!(client && client.subscriptions) && !!state.name; }
    function two(n) { return (n < 10 ? '0' : '') + n; }
    /** Formdaki sıklıktan 5 alanlı cron: dakika saat ayın-günü ay haftanın-günü. */
    function cronOf(f) {
      const time = String(f.time || '09:00').split(':'), h = clamp(Number(time[0]) || 0, 0, 23), m = clamp(Number(time[1]) || 0, 0, 59);
      if (f.every === 'weekdays') return m + ' ' + h + ' * * 1-5';
      if (f.every === 'weekly') return m + ' ' + h + ' * * ' + f.weekday;
      if (f.every === 'monthly') return m + ' ' + h + ' ' + f.day + ' * *';
      return m + ' ' + h + ' * * *';
    }
    function describeCron(cron) {
      const p = String(cron || '').trim().split(/\s+/);
      if (p.length !== 5 || !/^\d+$/.test(p[0]) || !/^\d+$/.test(p[1]) || p[3] !== '*') return cron;
      const at = two(Number(p[1])) + ':' + two(Number(p[0]));
      if (p[2] === '*' && p[4] === '*') return F('Every day at {0}', at);
      if (p[2] === '*' && p[4] === '1-5') return F('Weekdays at {0}', at);
      if (p[2] === '*' && /^[0-7]$/.test(p[4])) return F('Every {0} at {1}', T(WEEKDAYS[Number(p[4]) % 7]), at);
      if (/^\d+$/.test(p[2]) && p[4] === '*') return F('Day {0} of every month at {1}', p[2], at);
      return cron;
    }
    function scheduleFail(error) { sched.busy = false; sched.error = true; sched.note = error && error.message ? error.message + (arr(error.errors).length ? ': ' + error.errors.join('; ') : '') : String(error); renderSchedule(); }
    function loadSchedules() {
      client.subscriptions().then(function (list) { sched.list = arr(list).filter(function (x) { return x.document === state.name; }); sched.busy = false; renderSchedule(); }).catch(scheduleFail);
    }
    function closeSchedule() { modal.hidden = true; }
    function openSchedule() {
      if (!canSchedule()) return;
      const title = (state.info && state.info.title) || state.name;
      sched.form = { name: title, every: 'weekly', weekday: '1', day: '1', time: '09:00', recipients: '', format: 'Pdf', subject: '' };
      sched.list = []; sched.note = ''; sched.error = false; sched.busy = true;
      modal.hidden = false;
      renderSchedule();
      loadSchedules();
    }
    function requestOf(x, enabled) {
      return { name: x.name, document: x.document, schedule: x.schedule, recipients: x.recipients, format: x.format, parameters: x.parameters || {}, culture: x.culture || null, timeZone: x.timeZone || null, subject: x.subject || null, enabled: enabled };
    }
    function createSchedule() {
      const f = sched.form;
      const recipients = f.recipients.split(/[,;\n]/).map(function (r) { return r.trim(); }).filter(Boolean);
      if (!recipients.length || recipients.some(function (r) { return !/^[^@\s]+@[^@\s]+\.[^@\s]+$/.test(r); })) { sched.error = true; sched.note = 'Enter the recipients\u2019 e-mail addresses, separated by commas.'; renderSchedule(); return; }
      if (missing().length) { sched.error = true; sched.note = 'Fill in the report parameters first: ' + missing().map(function (p) { return p.caption || p.name; }).join(', '); renderSchedule(); return; }
      let zone = null;
      try { zone = Intl.DateTimeFormat().resolvedOptions().timeZone || null; } catch (error) { /* saat dilimi bilinmiyorsa sunucu UTC kullanır */ }
      sched.busy = true; sched.note = ''; sched.error = false;
      renderSchedule();
      client.createSubscription({ name: f.name || state.name, document: state.name, schedule: cronOf(f), recipients: recipients.join(', '), format: f.format, parameters: cleanValues(), culture: state.culture || null, timeZone: zone, subject: f.subject || null, enabled: true })
        .then(function () { sched.note = 'Scheduled.'; f.recipients = ''; loadSchedules(); }).catch(scheduleFail);
    }
    function renderSchedule() {
      const f = sched.form;
      function field(key, props) { return el('input', Object.assign({ class: 'cfx-field', value: f[key], on: { input: function (e) { f[key] = e.target.value; } } }, props)); }
      function choice(key, options, label) {
        return el('select', { class: 'cfx-field', 'aria-label': label, on: { change: function (e) { f[key] = e.target.value; renderSchedule(); } } }, options.map(function (o) { return el('option', { value: o[0], text: o[1], selected: f[key] === o[0] }); }));
      }
      function row(text, control) { return el('label', { class: 'cfv-lab' }, [el('span', { text: text }), control]); }
      const formats = (state.formats || ['Pdf', 'Xlsx', 'Docx', 'Html', 'Csv']).filter(function (x) { return ['Png', 'Jpeg'].indexOf(x) < 0; });
      const when = el('span', { class: 'cfv-when' }, [
        choice('every', [['daily', 'Every day'], ['weekdays', 'Weekdays (Mon-Fri)'], ['weekly', 'Every week'], ['monthly', 'Every month']], 'Frequency'),
        f.every === 'weekly' ? choice('weekday', WEEKDAYS.map(function (d, i) { return [String(i), d]; }), 'Day of the week') : null,
        f.every === 'monthly' ? choice('day', Array.from({ length: 28 }, function (_, i) { return [String(i + 1), 'Day ' + (i + 1)]; }), 'Day of the month') : null,
        field('time', { type: 'time', 'aria-label': 'Time', style: { width: '110px' } }),
      ]);
      const list = sched.list.map(function (x) {
        return el('div', { class: 'cfv-sub' }, [
          el('div', null, [
            el('div', { class: 'cfv-sub-title', raw: x.enabled ? x.name : F('{0} (paused)', x.name) }),
            el('div', { class: 'cfx-dim', raw: describeCron(x.schedule) + ' \u00b7 ' + (Reporting ? Reporting.formatLabel(x.format) : x.format) + ' \u00b7 ' + x.recipients }),
            x.lastError ? el('div', { class: 'cfx-error', text: 'Last run failed: ' + x.lastError }) : x.nextRunAt && x.enabled ? el('div', { class: 'cfx-dim', text: 'Next: ' + new Date(x.nextRunAt).toLocaleString() }) : null,
          ]),
          el('button', { class: 'cfx-btn', type: 'button', text: x.enabled ? 'Pause' : 'Resume', on: { click: function () { sched.busy = true; client.updateSubscription(x.id, requestOf(x, !x.enabled)).then(loadSchedules).catch(scheduleFail); } } }),
          el('button', { class: 'cfx-btn', type: 'button', text: 'Delete', 'aria-label': 'Delete the schedule ' + x.name, on: { click: function () { sched.busy = true; client.deleteSubscription(x.id).then(loadSchedules).catch(scheduleFail); } } }),
        ]);
      });
      setKids(modal, [el('div', { class: 'cfx-up cfx-dialog', role: 'dialog', 'aria-label': 'Schedule' }, [
        el('h2', { class: 'cfx-bar', text: 'Schedule: ' + ((state.info && state.info.title) || state.name) }),
        el('div', { class: 'cfv-dbody' }, [
          el('div', { class: 'cfx-hint', text: 'The report is produced with the parameter values chosen on the left and sent as an e-mail attachment.' }),
          row('Name', field('name', { type: 'text' })),
          row('When', when),
          row('Recipients', field('recipients', { type: 'text', placeholder: 'name@example.com, other@example.com' })),
          row('Format', choice('format', formats.map(function (x) { return [x, Reporting ? Reporting.formatLabel(x) : x]; }), 'Format')),
          row('Subject', field('subject', { type: 'text', placeholder: '(report title)' })),
          el('h3', { class: 'cfv-cat', text: 'Schedules of this report' }),
        ].concat(list.length ? list : [el('div', { class: 'cfx-hint', text: sched.busy ? 'Loading\u2026' : 'None yet.' })])),
        el('div', { class: 'cfx-hint' + (sched.error ? ' cfx-error' : ''), role: 'status', text: sched.note }),
        el('div', { class: 'cfv-buttons' }, [
          el('button', { class: 'cfx-btn', type: 'button', text: 'Close', on: { click: closeSchedule } }),
          el('button', { class: 'cfx-btn cfx-on', type: 'button', text: sched.busy ? 'Working\u2026' : 'Add schedule', disabled: sched.busy, on: { click: createSchedule } }),
        ]),
      ])]);
    }
    document.addEventListener('keydown', function (e) { if (e.key === 'Escape' && !modal.hidden) closeSchedule(); });

    // ---- durum

    function say(message, error) { state.message = message || ''; state.error = !!error; renderStatus(); }
    function fail(error) { state.busy = false; say(error && error.message ? error.message + (arr(error.errors).length ? ': ' + error.errors.join('; ') : '') : String(error), true); renderToolbar(); }

    function renderToolbar() {
      buttons.forEach(function (b) { if (b.enabled) b.node.disabled = !b.enabled(); });
      backButton.style.display = state.history.length ? '' : 'none';
      const total = state.printed ? state.printed.pages.length : 0;
      pageInput.disabled = !total;
      pageInput.max = total || 1;
      pageInput.value = total ? state.page + 1 : '';
      pageCount.textContent = '/ ' + total;
      zoomLabel.textContent = Math.round(state.scale * 100) + '%';
      const matches = matchCount();
      matchLabel.textContent = state.query ? F(matches === 1 ? '{0} match' : '{0} matches', matches) : '';
    }

    function renderStatus() {
      const printed = state.printed;
      setKids(statusEl, [
        el('span', { class: state.error ? 'cfx-error' : '', raw: state.message ? T(state.message) : state.busy ? T('Working\u2026') : printed ? (printed.title || state.name) : T('No report') }),
        el('div', { class: 'cfx-grow' }),
        printed ? el('span', { raw: F(printed.rowCount === 1 ? '{0} row' : '{0} rows', printed.rowCount) }) : null,
        printed ? el('span', { raw: F(printed.pages.length === 1 ? '{0} page' : '{0} pages', printed.pages.length) }) : null,
      ]);
    }

    // ---- parametre formu

    function visibleParameters() { return arr(state.info && state.info.parameters).filter(function (p) { return !p.hidden; }); }
    function isEmpty(value) { return value === null || value === undefined || value === '' || (Array.isArray(value) && value.length === 0); }
    function cleanValues() {
      const out = {};
      Object.keys(state.values).forEach(function (key) { if (!isEmpty(state.values[key])) out[key] = state.values[key]; });
      return out;
    }
    function missing() { return visibleParameters().filter(function (p) { return !p.allowNull && isEmpty(state.values[p.name]); }); }
    function optionsOf(p) { return arr(p.options).length ? p.options : arr(state.lookups[p.name]); }

    function setValue(p, value) {
      state.values[p.name] = value;
      // Kademeli parametreler: başka parametrelere bağlı seçenek listeleri yeniden istenir.
      if (visibleParameters().some(function (other) { return other !== p && other.lookup && other.lookup.filterExpression; })) loadLookups().then(renderForm);
    }

    function control(p) {
      const value = state.values[p.name];
      const id = 'cfv-p-' + p.name;
      const choices = optionsOf(p);
      if (choices.length || p.lookup) {
        const selected = Array.isArray(value) ? value.map(String) : isEmpty(value) ? [] : [String(value)];
        const select = el('select', { class: 'cfx-field', id: id, multiple: !!p.multiValue, on: { change: function () {
          const picked = Array.prototype.filter.call(select.options, function (o) { return o.selected && o.value !== ''; }).map(function (o) { return choices[Number(o.value)].value; });
          setValue(p, p.multiValue ? picked : (picked.length ? picked[0] : null));
        } } }, (p.multiValue ? [] : [el('option', { value: '', text: p.allowNull ? '(all)' : '(choose)' })]).concat(choices.map(function (o, i) {
          return el('option', { value: String(i), raw: o.label === null || o.label === undefined ? String(o.value) : o.label, selected: selected.indexOf(String(o.value)) >= 0 });
        })));
        if (p.multiValue) select.style.height = Math.min(120, 22 * Math.max(3, choices.length)) + 'px';
        return [select];
      }
      if (p.type === 'Boolean') {
        return [el('select', { class: 'cfx-field', id: id, on: { change: function (e) { setValue(p, e.target.value === '' ? null : e.target.value === 'true'); } } }, [
          p.allowNull ? el('option', { value: '', text: '(any)', selected: isEmpty(value) }) : null,
          el('option', { value: 'true', text: 'Yes', selected: value === true }),
          el('option', { value: 'false', text: 'No', selected: value === false }),
        ])];
      }
      const type = p.type === 'Date' ? 'date' : p.type === 'Number' ? 'number' : 'text';
      function read(text) { return text === '' ? null : p.type === 'Number' ? Number(text) : text; }
      function show(v) { return isEmpty(v) ? '' : p.type === 'Date' ? String(v).slice(0, 10) : String(v); }
      if (p.range) {
        const pair = Array.isArray(value) ? value : [null, null];
        const from = el('input', { class: 'cfx-field', id: id, type: type, value: show(pair[0]), 'aria-label': F('{0} from', p.caption || p.name) });
        const to = el('input', { class: 'cfx-field', type: type, value: show(pair[1]), 'aria-label': F('{0} to', p.caption || p.name) });
        function change() { const a = read(from.value), b = read(to.value); setValue(p, a === null && b === null ? null : [a, b]); }
        from.addEventListener('change', change);
        to.addEventListener('change', change);
        return [from, to];
      }
      if (p.multiValue) {
        return [el('input', { class: 'cfx-field', id: id, type: 'text', placeholder: 'Values separated by commas', value: Array.isArray(value) ? value.join(', ') : show(value),
          on: { change: function (e) { setValue(p, e.target.value.split(',').map(function (s) { return read(s.trim()); }).filter(function (v) { return v !== null && !(typeof v === 'number' && isNaN(v)); })); } } })];
      }
      return [el('input', { class: 'cfx-field', id: id, type: type, step: p.type === 'Number' && p.numberKind === 'Integer' ? '1' : p.type === 'Number' ? 'any' : null, value: show(value),
        on: { change: function (e) { setValue(p, read(e.target.value)); } } })];
    }

    function renderForm() {
      const parameters = visibleParameters();
      const languages = arr(state.info && state.info.languages);
      const rows = parameters.map(function (p) {
        return el('div', { class: 'cfv-param' }, [
          el('label', { htmlFor: 'cfv-p-' + p.name, raw: (p.caption || p.name) + (p.allowNull ? '' : ' *'), title: p.description || '' }),
        ].concat(control(p)));
      });
      if (languages.length > 1) {
        rows.push(el('div', { class: 'cfv-param' }, [
          el('label', { htmlFor: 'cfv-culture', text: 'Language' }),
          el('select', { class: 'cfx-field', id: 'cfv-culture', on: { change: function (e) { state.culture = e.target.value || null; } } }, [el('option', { value: '', text: '(report language)' })].concat(languages.map(function (l) {
            return el('option', { value: l, text: l, selected: state.culture === l });
          }))),
        ]));
      }
      if (!rows.length) rows.push(el('div', { class: 'cfx-hint cfv-note', text: state.name ? 'This report has no parameters.' : 'Choose a report.' }));
      rows.push(el('button', { class: 'cfx-btn cfx-on', type: 'submit', text: 'Run report', disabled: !state.name }));
      setKids(formEl, rows);
    }

    async function loadLookups() {
      const parameters = visibleParameters().filter(function (p) { return p.lookup && !arr(p.options).length; });
      if (!parameters.length || !client.documentParameterOptions) return;
      const name = state.name, values = cleanValues();
      await Promise.all(parameters.map(async function (p) {
        try { state.lookups[p.name] = arr(await client.documentParameterOptions(name, p.name, values)); } catch (e) { state.lookups[p.name] = []; }
      }));
    }

    // ---- sayfalar

    function matcher() {
      const query = state.query.trim().toLocaleLowerCase();
      if (!query) return null;
      return function (e) { return e.type === 'text' && arr(e.lines).join(' ').toLocaleLowerCase().indexOf(query) >= 0; };
    }
    function matchPages() {
      const match = matcher();
      if (!match || !state.printed) return [];
      const out = [];
      state.printed.pages.forEach(function (p, i) { if (arr(p.elements).some(match)) out.push(i); });
      return out;
    }
    function matchCount() {
      const match = matcher();
      if (!match || !state.printed) return 0;
      return state.printed.pages.reduce(function (sum, p) { return sum + arr(p.elements).filter(match).length; }, 0);
    }
    function stepMatch(direction) {
      const pages = matchPages();
      if (!pages.length) return;
      const next = direction > 0
        ? pages.find(function (p) { return p > state.page; })
        : pages.slice().reverse().find(function (p) { return p < state.page; });
      goTo(next === undefined ? (direction > 0 ? pages[0] : pages[pages.length - 1]) : next);
    }

    function followLink(link) {
      const drill = parseDrill(link);
      if (drill) {
        state.history.push({ name: state.name, values: Object.assign({}, state.values) });
        open(drill.report, drill.parameters);
        return;
      }
      if (link.charAt(0) === '#') {
        const target = link.slice(1), printed = state.printed;
        for (let i = 0; printed && i < printed.pages.length; i++) {
          const hit = arr(printed.pages[i].elements).find(function (e) { return e.anchor === target; });
          if (hit) { goTo(i, hit.y); return; }
        }
      }
    }

    function fillPage(shell, page) {
      const printed = state.printed, match = matcher();
      const sheet = el('div', { class: 'cfv-sheet', dir: printed.rightToLeft ? 'rtl' : null, style: {
        width: pt(printed.pageWidth), height: pt(printed.pageHeight), transform: 'scale(' + state.scale + ')',
      } });
      arr(page.elements).forEach(function (e) {
        if (!obj(e)) return;
        const node = elementNode(e, !!match && match(e));
        if (node) sheet.appendChild(node);
      });
      arr(page.elements).forEach(function (e) {
        if (!obj(e) || !e.link) return;
        const link = String(e.link);
        if (/^(https?:|mailto:)/i.test(link)) sheet.appendChild(el('a', { class: 'cfv-link', href: link, target: '_blank', rel: 'noopener noreferrer', title: link, 'aria-label': e.alt || link, style: box(e) }));
        else if (link.charAt(0) === '#' || link.indexOf('report:') === 0) sheet.appendChild(el('button', { class: 'cfv-link', type: 'button', title: link, 'aria-label': e.alt || link, style: box(e), on: { click: function () { followLink(link); } } }));
      });
      shell.replaceChildren(sheet);
    }

    /** Sayfa kabukları hemen kurulur; içerikleri görünür olunca çizilir, uzaklaşınca boşaltılır (uzun belgelerde hafif kalır). */
    function renderPages() {
      if (observer) observer.disconnect();
      const printed = state.printed;
      if (!printed || !printed.pages.length) {
        setKids(pagesEl, [el('div', { class: 'cfv-empty', text: state.busy ? 'Preparing the report\u2026' : printed ? 'The report has no pages.' : missing().length ? 'Fill in the parameters marked with *, then press Run report.' : 'Choose a report to view it.' })]);
        return;
      }
      const width = Math.round(printed.pageWidth * PT * state.scale), height = Math.round(printed.pageHeight * PT * state.scale);
      observer = new IntersectionObserver(function (entries) {
        entries.forEach(function (entry) {
          const index = Number(entry.target.dataset.index);
          if (entry.isIntersecting) { if (!entry.target.firstChild) fillPage(entry.target, printed.pages[index]); }
          else entry.target.replaceChildren();
        });
      }, { root: pagesEl, rootMargin: '800px 0px' });
      setKids(pagesEl, printed.pages.map(function (page, index) {
        const shell = el('div', { class: 'cfv-page', role: 'region', 'aria-label': 'Page ' + (index + 1), style: { width: width + 'px', height: height + 'px' } });
        shell.dataset.index = String(index);
        observer.observe(shell);
        return shell;
      }));
    }

    function goTo(index, y) {
      if (!hasPages()) return;
      const target = clamp(Math.round(index) || 0, 0, state.printed.pages.length - 1);
      const shell = pagesEl.children[target];
      if (!shell) return;
      pagesEl.scrollTop = shell.offsetTop - pagesEl.offsetTop - 12 + (y ? y * PT * state.scale : 0);
      state.page = target;
      renderToolbar();
    }
    pagesEl.addEventListener('scroll', function () {
      if (!hasPages()) return;
      const top = pagesEl.scrollTop + pagesEl.clientHeight / 3;
      let current = 0;
      for (let i = 0; i < pagesEl.children.length; i++) if (pagesEl.children[i].offsetTop - pagesEl.offsetTop <= top) current = i;
      if (current !== state.page) { state.page = current; renderToolbar(); }
    });

    // Cmd / Ctrl + tekerlek (ve iki parmakla kıstırma): yakınlaştırma.
    pagesEl.addEventListener('wheel', function (e) {
      if ((!e.ctrlKey && !e.metaKey) || !hasPages()) return;
      e.preventDefault();
      setScale(state.scale + (e.deltaY < 0 ? 0.1 : -0.1));
    }, { passive: false });

    function setScale(value) {
      const page = state.page;
      state.scale = clamp(Math.round(value * 20) / 20, 0.25, 4);
      renderPages();
      goTo(page);
    }
    function fitWidth() {
      if (!hasPages()) return;
      setScale(Math.floor((pagesEl.clientWidth - 60) / (state.printed.pageWidth * PT) * 20) / 20);
    }

    function renderMarks() {
      const rows = [];
      (function walk(list, depth) {
        arr(list).forEach(function (mark) {
          rows.push(el('button', { class: 'cfx-node', type: 'button', raw: mark.text, style: { paddingLeft: 6 + depth * 14 + 'px' }, on: { click: function () { goTo(mark.page - 1, mark.y); } } }));
          walk(mark.children, depth + 1);
        });
      })(state.printed && state.printed.bookmarks, 0);
      marksBar.style.display = marksEl.style.display = rows.length ? '' : 'none';
      setKids(marksEl, rows);
    }

    searchInput.addEventListener('input', function () {
      clearTimeout(searchTimer);
      searchTimer = setTimeout(function () {
        state.query = searchInput.value;
        const page = state.page;
        renderPages();
        const pages = matchPages();
        goTo(pages.length && pages.indexOf(page) < 0 ? (pages.find(function (p) { return p > page; }) === undefined ? pages[0] : pages.find(function (p) { return p > page; })) : page);
        renderToolbar();
      }, 200);
    });
    searchInput.addEventListener('keydown', function (e) { if (e.key === 'Enter') { e.preventDefault(); stepMatch(e.shiftKey ? -1 : 1); } });

    // ---- çalışma, açma, dışa aktarma

    async function run() {
      if (!state.name) return;
      const lacking = missing();
      if (lacking.length) { say('Fill in: ' + lacking.map(function (p) { return p.caption || p.name; }).join(', '), true); return; }
      const token = ++runToken;
      state.busy = true; state.printed = null; state.page = 0;
      say(''); renderToolbar(); renderPages(); renderMarks();
      try {
        const printed = await client.documentPages(state.name, { parameters: cleanValues(), culture: state.culture || null });
        if (token !== runToken) return;
        state.printed = obj(printed) && Array.isArray(printed.pages) ? printed : null;
        state.busy = false;
        say('');
        renderToolbar(); renderPages(); renderMarks();
        pagesEl.scrollTop = 0;
      } catch (error) {
        if (token === runToken) { fail(error); renderPages(); }
      }
    }

    async function open(name, values) {
      if (!name) return;
      state.name = name; state.info = null; state.printed = null; state.lookups = {}; state.page = 0;
      reportSelect.value = name;
      say(''); renderToolbar(); renderForm(); renderPages(); renderMarks();
      try {
        const info = await client.document(name, state.culture || undefined);
        if (state.name !== name) return;
        state.info = info;
        state.values = {};
        arr(info.parameters).forEach(function (p) { if (p.defaultValue !== undefined && p.defaultValue !== null) state.values[p.name] = p.defaultValue; });
        Object.assign(state.values, values || {});
        await loadLookups();
        renderForm(); renderToolbar();
        if (opts.onReportChange) opts.onReportChange(name);
        if (opts.autoRun !== false && !missing().length) await run(); else renderPages();
      } catch (error) { fail(error); }
    }

    function back() {
      const previous = state.history.pop();
      if (previous) open(previous.name, previous.values);
    }

    async function exportAs(format, inNewTab) {
      if (!state.name) return;
      say('Exporting ' + (Reporting ? Reporting.formatLabel(format) : format) + '\u2026');
      try {
        const file = await client.exportDocument(state.name, { format: format, parameters: cleanValues(), culture: state.culture || null });
        if (inNewTab) {
          const url = URL.createObjectURL(file.blob);
          if (!window.open(url, '_blank')) Reporting.download(file);
          setTimeout(function () { URL.revokeObjectURL(url); }, 60000);
        } else Reporting.download(file);
        say('');
      } catch (error) { fail(error); }
    }

    function setTheme(theme) {
      state.theme = theme === 'auto' ? (window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light') : (theme === 'dark' ? 'dark' : 'light');
      rootEl.classList.toggle('cfx-dark', state.theme === 'dark');
    }

    async function start() {
      state.culture = opts.culture || null;
      setTheme(opts.theme || 'auto');
      renderToolbar(); renderForm(); renderPages(); renderMarks(); renderStatus();
      if (!client) { say('No reporting client was given.', true); return; }
      try {
        if (client.documentFormats) client.documentFormats().then(function (formats) { state.formats = arr(formats); }).catch(function () { /* varsayılan liste kullanılır */ });
        state.reports = arr(await client.documents(state.culture || undefined));
        setKids(reportSelect, [el('option', { value: '', text: '(choose a report)' })].concat(state.reports.map(function (r) { return el('option', { value: r.name, raw: r.title || r.name }); })));
        const first = opts.report || (state.reports[0] && state.reports[0].name);
        if (first) await open(first, opts.parameters || {});
      } catch (error) { fail(error); }
    }
    start();

    return { open: open, run: run, setTheme: setTheme, exportAs: exportAs, element: rootEl };
  }

  window.CanFxViewer = { mount: mount };
})();
