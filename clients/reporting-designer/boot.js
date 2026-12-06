// boot.js: hazır sayfaların açılış betiği (CanFx.Reporting.AspNetCore → app.MapCanReportingUi()).
// Sayfada satır içi betik yoktur (sıkı Content-Security-Policy ile de çalışır): ayarlar #canfx-reporting öğesinin
// data-* özelliklerinden, seçimler adres çubuğundan okunur.
//   data-page: home | viewer | designer | pivot | dashboard      data-api: /api/reporting      data-home: /reporting
//   data-locale: tr | en (arayüz)      data-culture: tr-TR (sayı / tarih)      data-currency: TRY
//   ?report=Fatura (görüntüleyici, tasarımcı; pivotta kayıtlı raporun kimliği)   ?source=sales (pivot)   ?name=ozet (gösterge paneli)
//   ?lang=tr|en   ?theme=light|dark|auto
(function () {
  'use strict';

  const host = document.getElementById('canfx-reporting');
  if (!host) return;
  const data = host.dataset, query = new URLSearchParams(window.location.search);
  const locale = (query.get('lang') || data.locale || 'en').slice(0, 2).toLowerCase();
  const theme = query.get('theme') || data.theme || 'auto';
  const culture = data.culture || undefined, currency = data.currency || undefined;
  const home = (data.home || '').replace(/\/$/, '');
  const client = window.CanFxReporting ? window.CanFxReporting.createClient({ baseUrl: data.api || '/api/reporting' }) : null;
  const TEXT = {
    en: { title: 'Reporting', viewer: 'Reports', viewerHint: 'View, print and export document reports', designer: 'Report designer', designerHint: 'Design document reports (.cfxreport)', pivot: 'Pivot reports', pivotHint: 'Summarize data with drag and drop; charts and saved reports' },
    tr: { title: 'Raporlama', viewer: 'Raporlar', viewerHint: 'Belge raporlarını görüntüle, yazdır, dışa aktar', designer: 'Rapor tasarımcısı', designerHint: 'Belge raporlarını (.cfxreport) tasarla', pivot: 'Pivot raporlar', pivotHint: 'Veriyi sürükle bırak ile özetle; grafik ve kayıtlı raporlar' },
  };

  function element(tag, className, text) {
    const node = document.createElement(tag);
    if (className) node.className = className;
    if (text) node.textContent = text;
    return node;
  }

  switch (data.page) {
    case 'viewer':
      window.CanFxViewer.mount(host, { client: client, report: query.get('report') || undefined, locale: locale, culture: culture, theme: theme });
      break;
    case 'designer':
      window.CanFxDesigner.mount(host, { client: client, reportName: query.get('report') || undefined, report: {}, locale: locale, theme: theme });
      break;
    case 'pivot':
      window.CanFxPivot.mount(host, { client: client, source: query.get('source') || undefined, report: query.get('report') || undefined, locale: locale, culture: culture, currency: currency, theme: theme });
      break;
    case 'dashboard':
      window.CanFxPivot.dashboard(host, { client: client, name: query.get('name') || undefined, locale: locale, culture: culture, currency: currency, theme: theme });
      break;
    default: {
      const t = TEXT[locale] || TEXT.en;
      const box = element('main', 'cfx cfu-home');
      box.appendChild(element('h1', null, t.title));
      [['viewer', t.viewer, t.viewerHint], ['designer', t.designer, t.designerHint], ['pivot', t.pivot, t.pivotHint]].forEach(function (item) {
        if ((data.pages || 'viewer designer pivot').split(' ').indexOf(item[0]) < 0) return;
        const link = element('a', 'cfu-card');
        link.href = home + '/' + item[0] + window.location.search;
        link.appendChild(element('strong', null, item[1]));
        link.appendChild(element('span', null, item[2]));
        box.appendChild(link);
      });
      host.appendChild(box);
    }
  }
})();
