// client.js: CanFx.Reporting sunucu uçlarının (app.MapCanReporting) tarayıcı istemcisi. Bağımlılık yok.
// Kullanım: const client = CanFxReporting.createClient({ baseUrl: '/api/reporting', fetch: benimFetchim });
// Görüntüleyici ve tasarımcı yalnızca bu nesnenin yöntemlerini çağırır; aynı yöntemleri taşıyan başka bir nesne de verilebilir.
(function () {
  'use strict';

  // Sunucunun dışa aktarma biçimleri (ReportDocumentFormat): [ad, görünen ad, uzantı]
  const FORMATS = [
    ['Pdf', 'PDF', '.pdf'], ['Html', 'HTML', '.html'], ['Xlsx', 'Excel (XLSX)', '.xlsx'], ['Docx', 'Word (DOCX)', '.docx'],
    ['Csv', 'CSV', '.csv'], ['Xls', 'Excel 97-2003 (XLS)', '.xls'], ['Rtf', 'Rich Text (RTF)', '.rtf'], ['Text', 'Plain text', '.txt'],
    ['Mht', 'Web archive (MHT)', '.mht'], ['Png', 'PNG image', '.png'], ['Jpeg', 'JPEG image', '.jpg'],
  ];

  function formatLabel(format) {
    const found = FORMATS.find(function (f) { return f[0] === format; });
    return found ? found[1] : format;
  }
  function formatExtension(format) {
    const found = FORMATS.find(function (f) { return f[0] === format; });
    return found ? found[2] : '';
  }

  /** Content-Disposition'dan dosya adı (UTF-8 filename* öncelikli). */
  function fileNameFrom(header, fallback) {
    if (!header) return fallback;
    const star = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/.exec(header);
    if (star) {
      try { return decodeURIComponent(star[1].trim().replace(/^"|"$/g, '')); } catch (e) { /* bozuk kodlama: düz ada düş */ }
    }
    const plain = /filename\s*=\s*"?([^";]+)"?/.exec(header);
    return plain ? plain[1].trim() : fallback;
  }

  /** Dosyayı tarayıcıda indirir: { blob, fileName }. */
  function download(file) {
    const url = URL.createObjectURL(file.blob);
    const link = document.createElement('a');
    link.href = url;
    link.download = file.fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
    setTimeout(function () { URL.revokeObjectURL(url); }, 1000);
  }

  /** Sunucu hatası: message, status ve varsa errors (doğrulama satırları). */
  async function toError(response) {
    let message = response.status + ' ' + response.statusText, errors = [];
    try {
      const data = await response.json();
      message = data.message || data.detail || data.title || message;
      if (Array.isArray(data.errors)) errors = data.errors.map(String);
    } catch (e) { /* gövde JSON değil */ }
    const error = new Error(message);
    error.status = response.status;
    error.errors = errors;
    return error;
  }

  function createClient(options) {
    const opts = options || {};
    const base = (opts.baseUrl === undefined ? '/api/reporting' : opts.baseUrl).replace(/\/$/, '');
    const send = opts.fetch || function (input, init) { return fetch(input, Object.assign({ credentials: 'same-origin' }, init)); };
    const csrfCookie = opts.csrfCookie === undefined ? 'XSRF-TOKEN' : opts.csrfCookie;
    const csrfHeader = opts.csrfHeader === undefined ? 'X-XSRF-TOKEN' : opts.csrfHeader;

    async function request(path, init) {
      const settings = init || {};
      const headers = new Headers(settings.headers);
      headers.set('Accept', 'application/json');
      if (settings.body !== undefined) headers.set('Content-Type', 'application/json');
      const method = (settings.method || 'GET').toUpperCase();
      if (method !== 'GET' && method !== 'HEAD' && csrfCookie && csrfHeader) {
        const token = document.cookie.split('; ').find(function (c) { return c.indexOf(csrfCookie + '=') === 0; });
        if (token) headers.set(csrfHeader, decodeURIComponent(token.slice(csrfCookie.length + 1)));
      }
      const response = await send(base + path, Object.assign({}, settings, { headers: headers }));
      if (!response.ok) throw await toError(response);
      return response;
    }
    async function json(path, init) { return (await request(path, init)).json(); }
    function post(body, signal) { return { method: 'POST', body: JSON.stringify(body || {}), signal: signal }; }
    function doc(name) { return '/documents/' + encodeURIComponent(name); }
    function culture(value) { return value ? '?culture=' + encodeURIComponent(value) : ''; }

    return {
      /** Kullanıcının görebildiği belge raporları. */
      documents: function (cultureName, signal) { return json('/documents' + culture(cultureName), { signal: signal }); },
      /** Tek rapor: başlık, parametreler, diller. */
      document: function (name, cultureName, signal) { return json(doc(name) + culture(cultureName), { signal: signal }); },
      /** Raporu çalıştırır: sayfalanmış belge (ölçüler punto). request: { parameters, culture } */
      documentPages: function (name, runRequest, signal) { return json(doc(name) + '/pages', post(runRequest, signal)); },
      /** Dışa aktarır: { blob, fileName, format }. request: { format, parameters, culture, options } */
      exportDocument: async function (name, exportRequest, signal) {
        const response = await request(doc(name) + '/export', post(exportRequest, signal));
        const zipped = (response.headers.get('Content-Type') || '').indexOf('application/zip') === 0;
        const extension = zipped ? '.zip' : formatExtension(exportRequest.format);
        return { blob: await response.blob(), fileName: fileNameFrom(response.headers.get('Content-Disposition'), name + extension), format: exportRequest.format };
      },
      /** Sunucunun desteklediği biçimler (görüntü biçimleri yalnızca görüntü üreteci kayıtlıysa). */
      documentFormats: function (signal) { return json('/documents/formats', { signal: signal }); },
      /** Seçenekli parametrenin değerleri (kademeli parametrelerde diğer değerlerle birlikte). */
      documentParameterOptions: function (name, parameter, parameters, signal) {
        return json(doc(name) + '/parameters/' + encodeURIComponent(parameter) + '/options', post({ parameters: parameters }, signal));
      },
      /** Rapor tanımı (.cfxreport metni); tasarım yetkisi gerekir. */
      documentDefinition: async function (name, signal) { return (await request(doc(name) + '/definition', { signal: signal })).text(); },
      /** Rapor tanımını saklar (sunucu doğrular; hata varsa error.errors dolu gelir). */
      saveDocument: function (name, definitionJson) { return json(doc(name), { method: 'PUT', body: definitionJson }); },
      deleteDocument: async function (name) { await request(doc(name), { method: 'DELETE' }); },
      /** Zamanlanmış gönderimler (kullanıcının abonelikleri). request: { name, document, schedule (cron), recipients, format, parameters, culture, timeZone, subject, enabled } */
      subscriptions: function (signal) { return json('/subscriptions', { signal: signal }); },
      createSubscription: function (subscription) { return json('/subscriptions', post(subscription)); },
      updateSubscription: function (id, subscription) { return json('/subscriptions/' + encodeURIComponent(id), { method: 'PUT', body: JSON.stringify(subscription) }); },
      deleteSubscription: async function (id) { await request('/subscriptions/' + encodeURIComponent(id), { method: 'DELETE' }); },
      /** Veri kaynakları: [{ name, caption }]; source(ad) alanlarıyla döner ({ name, caption, fields }). */
      sources: function (signal) { return json('/sources', { signal: signal }); },
      source: function (name, signal) { return json('/sources/' + encodeURIComponent(name), { signal: signal }); },
      /** İfade fonksiyonları (ifade düzenleyici): [{ name, signature, description }]. */
      functions: function (signal) { return json('/functions', { signal: signal }); },
      /** Şablon galerisi: [{ name, title, description, category, slots }]. */
      templates: function (signal) { return json('/templates', { signal: signal }); },
      /** Şablondan rapor tanımı üretir (kaydetmez). request: { dataSource, name, title, mapping } → .cfxreport metni. */
      applyTemplate: async function (name, applyRequest) { return (await request('/templates/' + encodeURIComponent(name) + '/apply', post(applyRequest))).text(); },
    };
  }

  window.CanFxReporting = { createClient: createClient, download: download, formats: FORMATS, formatLabel: formatLabel, formatExtension: formatExtension };
})();
