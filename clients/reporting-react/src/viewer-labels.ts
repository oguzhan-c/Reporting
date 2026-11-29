/** Belge görüntüleyicinin metinleri; <c>labels</c> prop'u ile kısmen ya da tamamen değiştirilebilir (çeviri). */
export interface DocumentViewerLabels {
  report: string;
  chooseReport: string;
  language: string;
  parameters: string;
  run: string;
  running: string;
  empty: string;
  required: string;
  any: string;
  yes: string;
  no: string;
  page: string;
  of: string;
  previous: string;
  next: string;
  first: string;
  last: string;
  zoomIn: string;
  zoomOut: string;
  fitWidth: string;
  fitPage: string;
  actualSize: string;
  zoom: string;
  rangeFrom: string;
  rangeTo: string;
  rangeCustom: string;
  /** Hazır tarih aralıklarının adları (ReportDateRange). */
  rangePresets: Record<string, string>;
  search: string;
  matches: (count: number) => string;
  export: string;
  print: string;
  pdf: string;
  excel: string;
  excel97: string;
  csv: string;
  html: string;
  word: string;
  png: string;
  jpeg: string;
  rtf: string;
  mht: string;
  text: string;
  highlightFields: string;
  image: string;
  resolution: string;
  singleImage: string;
  transparent: string;
  noPages: string;
  rows: (count: number) => string;
  multiHint: string;
  /** Çok değerli parametrede hepsini seç / bırak. */
  selectAll: string;
  documentMap: string;
  back: string;
  reset: string;
  previousMatch: string;
  nextMatch: string;
  matchCase: string;
  wholeWord: string;
  /** Küçük resimler paneli. */
  thumbnails: string;
  singlePage: string;
  facingPages: string;
  /** Araç çubuğu ve sayfa alanı (ekran okuyucu). */
  toolbar: string;
  pages: string;
  pageNumber: (page: number, count: number) => string;
  /** Aşamalı üretim: "Belge hazırlanıyor: 12 sayfa (%40)". */
  creating: (pages: number, percent: number) => string;
  cancel: string;
  /** Sayfa yapısı: kağıt, yön, kenar boşlukları (mm). */
  pageSetup: string;
  paper: string;
  orientation: string;
  portrait: string;
  landscape: string;
  margin: { marginLeft: string; marginTop: string; marginRight: string; marginBottom: string };
  asDesigned: string;
  apply: string;
  /** Dışa aktarma seçenekleri. */
  exportOptions: string;
  pageRange: string;
  pdfPassword: string;
  allowPrint: string;
  allowCopy: string;
  pdfA: string;
  pdfTagged: string;
  sheetPerPage: string;
  gridLines: string;
  csvSeparator: string;
  /** Kenar çizgileri, tam ekran, e-posta. */
  marginLines: string;
  fullScreen: string;
  email: string;
  emailTo: string;
  emailSubject: string;
  emailFormat: string;
  emailSend: string;
  emailSent: string;
}

export const turkishViewerLabels: DocumentViewerLabels = {
  report: "Rapor",
  chooseReport: "Rapor seç",
  language: "Dil",
  parameters: "Parametreler",
  run: "Göster",
  running: "Hazırlanıyor…",
  empty: "Raporu görmek için parametreleri doldurup Göster'e bas.",
  required: "Zorunlu",
  any: "(Hepsi)",
  yes: "Evet",
  no: "Hayır",
  page: "Sayfa",
  of: "/",
  previous: "Önceki sayfa",
  next: "Sonraki sayfa",
  first: "İlk sayfa",
  last: "Son sayfa",
  zoomIn: "Yakınlaştır",
  zoomOut: "Uzaklaştır",
  fitWidth: "Genişliğe sığdır",
  fitPage: "Sayfayı sığdır",
  actualSize: "Gerçek boyut",
  zoom: "Yakınlaştırma",
  rangeFrom: "Başlangıç",
  rangeTo: "Bitiş",
  rangeCustom: "Özel aralık",
  rangePresets: {
    Today: "Bugün",
    Yesterday: "Dün",
    ThisWeek: "Bu hafta",
    LastWeek: "Geçen hafta",
    ThisMonth: "Bu ay",
    LastMonth: "Geçen ay",
    ThisQuarter: "Bu çeyrek",
    LastQuarter: "Geçen çeyrek",
    ThisYear: "Bu yıl",
    LastYear: "Geçen yıl",
    Last7Days: "Son 7 gün",
    Last30Days: "Son 30 gün",
    MonthToDate: "Ay başından bugüne",
    YearToDate: "Yıl başından bugüne",
  },
  search: "Belgede ara",
  matches: (count) => (count === 0 ? "Bulunamadı" : `${count} sonuç`),
  export: "Dışa aktar",
  print: "Yazdır",
  pdf: "PDF",
  excel: "Excel",
  excel97: "Excel 97-2003",
  csv: "CSV",
  html: "HTML",
  word: "Word",
  png: "PNG",
  jpeg: "JPEG",
  rtf: "RTF",
  mht: "MHT",
  text: "Metin",
  highlightFields: "Düzenlenebilir alanları vurgula",
  image: "Görüntü",
  resolution: "Çözünürlük (dpi)",
  singleImage: "Tek görüntü",
  transparent: "Saydam arka plan",
  noPages: "Raporda gösterilecek sayfa yok.",
  rows: (count) => `${count} satır`,
  multiHint: "Birden fazla değeri virgülle ayır",
  selectAll: "Tümü",
  documentMap: "Belge haritası",
  back: "Geri",
  reset: "Sıfırla",
  previousMatch: "Önceki sonuç",
  nextMatch: "Sonraki sonuç",
  matchCase: "Büyük / küçük harf duyarlı",
  wholeWord: "Tam sözcük",
  thumbnails: "Küçük resimler",
  singlePage: "Tek sayfa",
  facingPages: "İki sayfa",
  toolbar: "Rapor araçları",
  pages: "Rapor sayfaları",
  pageNumber: (page, count) => `Sayfa ${page} / ${count}`,
  creating: (pages, percent) => `Belge hazırlanıyor: ${pages} sayfa (%${percent})`,
  cancel: "İptal",
  pageSetup: "Sayfa yapısı",
  paper: "Kağıt",
  orientation: "Yön",
  portrait: "Dikey",
  landscape: "Yatay",
  margin: { marginLeft: "Sol (mm)", marginTop: "Üst (mm)", marginRight: "Sağ (mm)", marginBottom: "Alt (mm)" },
  asDesigned: "Rapordaki gibi",
  apply: "Uygula",
  exportOptions: "Dışa aktarma seçenekleri",
  pageRange: "Sayfalar",
  pdfPassword: "PDF parolası",
  allowPrint: "Yazdırılabilir",
  allowCopy: "Kopyalanabilir",
  pdfA: "PDF/A (arşiv)",
  pdfTagged: "Erişilebilir (PDF/UA)",
  sheetPerPage: "Sayfa başına çalışma sayfası",
  gridLines: "Izgara çizgileri",
  csvSeparator: "CSV ayırıcı",
  marginLines: "Kenar çizgileri",
  fullScreen: "Tam ekran",
  email: "E-posta",
  emailTo: "Alıcılar",
  emailSubject: "Konu",
  emailFormat: "Biçim",
  emailSend: "Gönder",
  emailSent: "E-posta gönderildi.",
};

export const englishViewerLabels: DocumentViewerLabels = {
  report: "Report",
  chooseReport: "Choose a report",
  language: "Language",
  parameters: "Parameters",
  run: "Show",
  running: "Preparing…",
  empty: "Fill in the parameters and press Show to see the report.",
  required: "Required",
  any: "(All)",
  yes: "Yes",
  no: "No",
  page: "Page",
  of: "of",
  previous: "Previous page",
  next: "Next page",
  first: "First page",
  last: "Last page",
  zoomIn: "Zoom in",
  zoomOut: "Zoom out",
  fitWidth: "Fit width",
  fitPage: "Fit page",
  actualSize: "Actual size",
  zoom: "Zoom",
  rangeFrom: "From",
  rangeTo: "To",
  rangeCustom: "Custom range",
  rangePresets: {
    Today: "Today",
    Yesterday: "Yesterday",
    ThisWeek: "This week",
    LastWeek: "Last week",
    ThisMonth: "This month",
    LastMonth: "Last month",
    ThisQuarter: "This quarter",
    LastQuarter: "Last quarter",
    ThisYear: "This year",
    LastYear: "Last year",
    Last7Days: "Last 7 days",
    Last30Days: "Last 30 days",
    MonthToDate: "Month to date",
    YearToDate: "Year to date",
  },
  search: "Search the document",
  matches: (count) => (count === 0 ? "Not found" : `${count} ${count === 1 ? "match" : "matches"}`),
  export: "Export",
  print: "Print",
  pdf: "PDF",
  excel: "Excel",
  excel97: "Excel 97-2003",
  csv: "CSV",
  html: "HTML",
  word: "Word",
  png: "PNG",
  jpeg: "JPEG",
  rtf: "RTF",
  mht: "MHT",
  text: "Text",
  highlightFields: "Highlight editing fields",
  image: "Image",
  resolution: "Resolution (dpi)",
  singleImage: "Single image",
  transparent: "Transparent background",
  noPages: "The report has no pages to show.",
  rows: (count) => `${count} ${count === 1 ? "row" : "rows"}`,
  multiHint: "Separate multiple values with commas",
  selectAll: "All",
  documentMap: "Document map",
  back: "Back",
  reset: "Reset",
  previousMatch: "Previous match",
  nextMatch: "Next match",
  matchCase: "Match case",
  wholeWord: "Whole word",
  thumbnails: "Thumbnails",
  singlePage: "Single page",
  facingPages: "Two pages",
  toolbar: "Report tools",
  pages: "Report pages",
  pageNumber: (page, count) => `Page ${page} of ${count}`,
  creating: (pages, percent) => `Creating the document: ${pages} pages (${percent}%)`,
  cancel: "Cancel",
  pageSetup: "Page setup",
  paper: "Paper",
  orientation: "Orientation",
  portrait: "Portrait",
  landscape: "Landscape",
  margin: { marginLeft: "Left (mm)", marginTop: "Top (mm)", marginRight: "Right (mm)", marginBottom: "Bottom (mm)" },
  asDesigned: "As designed",
  apply: "Apply",
  exportOptions: "Export options",
  pageRange: "Pages",
  pdfPassword: "PDF password",
  allowPrint: "Allow printing",
  allowCopy: "Allow copying",
  pdfA: "PDF/A (archive)",
  pdfTagged: "Accessible (PDF/UA)",
  sheetPerPage: "Sheet per page",
  gridLines: "Grid lines",
  csvSeparator: "CSV separator",
  marginLines: "Margin lines",
  fullScreen: "Full screen",
  email: "E-mail",
  emailTo: "Recipients",
  emailSubject: "Subject",
  emailFormat: "Format",
  emailSend: "Send",
  emailSent: "The e-mail was sent.",
};
