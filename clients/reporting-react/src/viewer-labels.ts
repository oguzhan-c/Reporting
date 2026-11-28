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
  csv: string;
  html: string;
  word: string;
  noPages: string;
  rows: (count: number) => string;
  multiHint: string;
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
  csv: "CSV",
  html: "HTML",
  word: "Word",
  noPages: "Raporda gösterilecek sayfa yok.",
  rows: (count) => `${count} satır`,
  multiHint: "Birden fazla değeri virgülle ayır",
};
