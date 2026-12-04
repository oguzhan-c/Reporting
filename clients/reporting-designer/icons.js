// icons.js: CanFx rapor tasarımcısının özgün ikon seti (24 px ızgara).
// Her ikon dört katmandan oluşur: f = gövde (açık dolgu), d = çerçeve çizgileri, s = dolu vurgu, a = vurgu çizgileri.
// Renkler CSS değişkenlerinden gelir (designer.css: --ol, --body, --sh, --acc); açık ve koyu temada aynı dosya kullanılır.
(function () {
  'use strict';
  const page = 'M5 3h14v18H5z';
  const lens = 'M4 10.5a6.5 6.5 0 1 0 13 0 6.5 6.5 0 0 0-13 0z';
  const sets = {
    general: [
{ name: 'Save', f: 'M4 4h13l3 3v13H4z', s: 'M8 4h7v5H8z', d: 'M8 20v-6h8v6' },
{ name: 'Open', f: 'M3 6h6l2 2h10v11H3z', a: 'M3 11h18' },
{ name: 'Undo', d: 'M4 9h10a5 5 0 0 1 0 10h-3', a: 'M8 5 4 9l4 4' },
{ name: 'Redo', d: 'M20 9H10a5 5 0 0 0 0 10h3', a: 'M16 5l4 4-4 4' },
{ name: 'Cut', f: 'M3 6a3 3 0 1 0 6 0 3 3 0 0 0-6 0zM3 18a3 3 0 1 0 6 0 3 3 0 0 0-6 0z', a: 'M8.5 7.5 20 18M8.5 16.5 20 6' },
{ name: 'Copy', f: 'M8 8h12v12H8z', a: 'M16 8V4H4v12h4' },
{ name: 'Paste', f: 'M5 5h14v16H5z', s: 'M9 3h6v4H9z', d: 'M9 12h6M9 16h4' },
{ name: 'Delete', f: 'M6 7h12l-1 14H7z', d: 'M4 7h16M10 11v6M14 11v6', a: 'M9 7V4h6v3' },
{ name: 'Zoom in', f: lens, d: 'M15.5 15.5 21 21', a: 'M10.5 8v5M8 10.5h5' },
{ name: 'Zoom out', f: lens, d: 'M15.5 15.5 21 21', a: 'M8 10.5h5' },
{ name: 'Search', f: lens, a: 'M15.5 15.5 21 21' },
{ name: 'Export', d: 'M4 15v5h16v-5', a: 'M12 15V4M8 8l4-4 4 4' },
{ name: 'Options', d: 'M4 7h16M4 17h16', s: 'M7 4.5h3v5H7zM14 14.5h3v5h-3z' },
{ name: 'Styles', s: 'M4 4h7v7H4z', f: 'M13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z' },
{ name: 'Lock', f: 'M5 11h14v10H5z', d: 'M8 11V7a4 4 0 0 1 8 0v4', a: 'M12 15v2' },
{ name: 'Add', f: 'M3 12a9 9 0 1 0 18 0 9 9 0 0 0-18 0z', a: 'M12 8v8M8 12h8' },
{ name: 'Print', f: 'M4 9h16v8H4z', s: 'M7 14h10v6H7z', d: 'M7 9V4h10v5' },
{ name: 'Run', f: 'M3 12a9 9 0 1 0 18 0 9 9 0 0 0-18 0z', s: 'M10 8.5l5.5 3.5-5.5 3.5z' },
{ name: 'First page', d: 'M7 6v12', a: 'M17 6l-6 6 6 6' },
{ name: 'Previous page', a: 'M14.5 6l-6 6 6 6' },
{ name: 'Next page', a: 'M9.5 6l6 6-6 6' },
{ name: 'Last page', d: 'M17 6v12', a: 'M7 6l6 6-6 6' },
{ name: 'Fit width', f: 'M5 4h14v16H5z', a: 'M8 12h8M10 10l-2 2 2 2M14 10l2 2-2 2' },
{ name: 'Back', d: 'M5 12h14', a: 'M10 7l-5 5 5 5' }
    ],
    bands: [
{ name: 'Report header', f: page, s: 'M8 6h8v3H8z' },
{ name: 'Page header', f: page, s: 'M5 3h14v4H5z' },
{ name: 'Group header', s: 'M3 4h18v4H3z', d: 'M7 12h14M7 16h14M7 20h14' },
{ name: 'Detail', d: 'M3 5h18M3 19h18', s: 'M3 10h18v4H3z' },
{ name: 'Group footer', d: 'M7 4h14M7 8h14M7 12h14', s: 'M3 16h18v4H3z' },
{ name: 'Page footer', f: page, s: 'M5 17h14v4H5z' },
{ name: 'Report footer', f: page, s: 'M8 15h8v3H8z' },
{ name: 'Sub-band', f: 'M3 4h18v6H3z', s: 'M7 14h14v5H7z' },
{ name: 'Detail report', f: 'M3 3h18v5H3z', d: 'M6 8v10.5h3', s: 'M11 12h10v2.5H11zM11 17.5h10V20H11z' }
    ],
    items: [
{ name: 'Text', d: 'M9 20h6', a: 'M5 6.5V4h14v2.5M12 4v16' },
{ name: 'Rich text', d: 'M4 5h8M8 5v9M4 19h16', a: 'M15 7h5M15 11h5' },
{ name: 'Table', f: 'M3 5h18v14H3z', s: 'M3 5h18v4H3z', d: 'M3 14h18M9 9v10M15 9v10' },
{ name: 'Matrix', f: 'M3 4h18v16H3z', s: 'M3 4h18v5H3zM3 4h5v16H3z', d: 'M8 14.5h13M14.5 9v11' },
{ name: 'Chart', f: 'M4 12h4v8H4zM16 9h4v11h-4z', s: 'M10 4h4v16h-4z' },
{ name: 'Sparkline', d: 'M3 16l4-5 3 3 4-7 3 4 3-2.5', s: 'M19 8.5a1.5 1.5 0 1 0 3 0 1.5 1.5 0 0 0-3 0z' },
{ name: 'Gauge', f: 'M3 17a9 9 0 0 1 18 0z', a: 'M12 17l4.5-6' },
{ name: 'Barcode', s: 'M4 5h2v14H4zM13 5h2.5v14H13z', d: 'M9 5v14M11 5v14M18.5 5v14M20.5 5v14' },
{ name: 'Image', f: 'M3 5h18v14H3z', d: 'M3 16l5-5 4 4 3-3 6 5', s: 'M7 9.5a1.5 1.5 0 1 0 3 0 1.5 1.5 0 0 0-3 0z' },
{ name: 'Check box', f: 'M4 4h16v16H4z', a: 'M8 12l3 3 5-6' },
{ name: 'Page info', f: 'M6 3h8l4 4v14H6z', d: 'M14 3v4h4', a: 'M9.5 16h5' },
{ name: 'Subreport', f: 'M3 3h12v12H3z', s: 'M9 9h12v12H9z' },
{ name: 'Panel', f: 'M3 3h18v18H3z', s: 'M6.5 6.5h5v4h-5z', d: 'M14.5 8.5h3M6.5 14h11M6.5 17h8' },
{ name: 'Page break', f: 'M6 2v6h12V2M6 22v-6h12v6', a: 'M2 12h2.5M7 12h3M12.5 12h3M18 12h4' },
{ name: 'Line', a: 'M4 19 20 5' },
{ name: 'Rectangle', f: 'M3 6h18v12H3z' },
{ name: 'Shape', f: 'M3 12a9 9 0 1 0 18 0 9 9 0 0 0-18 0z' }
    ],
    actions: [
{ name: 'Align left', a: 'M4 3v18', s: 'M7 6h12v4H7z', f: 'M7 14h7v4H7z' },
{ name: 'Align center', a: 'M12 3v18', s: 'M5 6h14v4H5z', f: 'M8 14h8v4H8z' },
{ name: 'Align right', a: 'M20 3v18', s: 'M5 6h12v4H5z', f: 'M10 14h7v4h-7z' },
{ name: 'Align top', a: 'M3 4h18', s: 'M6 7h4v12H6z', f: 'M14 7h4v7h-4z' },
{ name: 'Bring to front', s: 'M3 3h12v12H3z', d: 'M15 9h6v12H9v-6' },
{ name: 'Send to back', d: 'M3 3h12v12H3z', s: 'M15 9h6v12H9v-6h6z' },
{ name: 'Same width', f: 'M3 8h18v8H3z', a: 'M7 12h10M9 10l-2 2 2 2M15 10l2 2-2 2' },
{ name: 'Snap to grid', d: 'M3 9h18M3 15h18M9 3v18M15 3v18', s: 'M7 9a2 2 0 1 0 4 0 2 2 0 0 0-4 0z' },
{ name: 'Expression', d: 'M10 4c-2 0-3 1-3 3v13M4.5 11h6', a: 'M13 12l6 8M19 12l-6 8' },
{ name: 'Group and sort', s: 'M3 4h10v3H3z', f: 'M3 10.5h7v3H3zM3 17h4v3H3z', a: 'M18 4v15M15 16l3 3 3-3' },
{ name: 'Parameters', d: 'M8 3c-3 4-3 14 0 18M16 3c3 4 3 14 0 18', a: 'M10 9l4 6M14 9l-4 6' },
{ name: 'Filter', f: 'M3 4h18l-7 9v7l-4-2v-5z', a: 'M3 4h18' },
{ name: 'Data source', f: 'M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3v12c0 1.7-3.6 3-8 3s-8-1.3-8-3z', d: 'M4 6c0 1.7 3.6 3 8 3s8-1.3 8-3', a: 'M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3' },
{ name: 'Preview', f: 'M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12z', s: 'M9.5 12a2.5 2.5 0 1 0 5 0 2.5 2.5 0 0 0-5 0z' },
{ name: 'Validate', f: 'M3 12a9 9 0 1 0 18 0 9 9 0 0 0-18 0z', a: 'M8 12l3 3 5-6' },
{ name: 'Wizard', d: 'M4 20 14.5 9.5', s: 'M14 7l3 3 2-2-3-3z', a: 'M19 13v3M17.5 14.5h3M7 4v3M5.5 5.5h3' }
    ]
  };
  const map = {};
  Object.keys(sets).forEach(function (group) {
    sets[group].forEach(function (icon) { map[icon.name] = icon; });
  });

  function path(cls, d, extra) {
    return d ? '<path' + (cls ? ' class="' + cls + '"' : '') + ' d="' + d + '"' + (extra || '') + '/>' : '';
  }

  /** İkonun SVG metni. Ad bulunamazsa boş bir kare döner. */
  function svg(name, size) {
    const i = map[name] || { f: 'M4 4h16v16H4z' };
    const s = size || 24;
    return '<svg class="cfx-ic" aria-hidden="true" width="' + s + '" height="' + s + '" viewBox="0 0 24 24">' +
      path('sh', i.f, ' transform="translate(1 1)"') + path('sh', i.s, ' transform="translate(1 1)"') +
      path('f', i.f) + path('', i.d) + path('s', i.s) + path('a', i.a) + '</svg>';
  }

  window.CanFxIcons = { sets: sets, map: map, svg: svg };
})();
