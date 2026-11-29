// CanFx.Reporting sözleşmesinin TypeScript karşılığı (JSON: camelCase, enum'lar metin).

export type ReportDataType = "String" | "Number" | "Date" | "Boolean";

export type DateGrouping =
  | "None"
  | "Date"
  | "Year"
  | "YearQuarter"
  | "YearMonth"
  | "YearWeek"
  | "Quarter"
  | "Month"
  | "DayOfWeek"
  | "DayOfMonth"
  | "Hour";

export type DimensionSort = "KeyAscending" | "KeyDescending" | "MeasureAscending" | "MeasureDescending";

export type ReportAggregate =
  | "Sum"
  | "Count"
  | "CountDistinct"
  | "Average"
  | "Min"
  | "Max"
  | "Median"
  | "Percentile"
  | "StdDev"
  | "StdDevP"
  | "Var"
  | "VarP"
  | "First"
  | "Last"
  | "ApproxCountDistinct"
  | "ApproxMedian"
  | "ApproxPercentile";

export type MeasureDisplay =
  | "Value"
  | "PercentOfRowTotal"
  | "PercentOfColumnTotal"
  | "PercentOfGrandTotal"
  | "PercentOfParentRow"
  | "PercentOfParentColumn"
  | "RunningTotal"
  | "DifferenceFromPrevious"
  | "PercentDifferenceFromPrevious"
  | "Rank";

export type ReportAxis = "Rows" | "Columns";

export type FilterOperator =
  | "Equal"
  | "NotEqual"
  | "LessThan"
  | "LessThanOrEqual"
  | "GreaterThan"
  | "GreaterThanOrEqual"
  | "Between"
  | "In"
  | "NotIn"
  | "Contains"
  | "StartsWith"
  | "IsNull"
  | "IsNotNull";

export type ReportScalar = string | number | boolean | null;

export interface ReportField {
  name: string;
  type: ReportDataType;
  caption?: string | null;
  format?: string | null;
  isCalculated?: boolean;
}

export interface ReportCalculatedField {
  name: string;
  expression: string;
  caption?: string | null;
}

export interface ReportDimension {
  field: string;
  caption?: string | null;
  dateGrouping?: DateGrouping;
  rangeSize?: number | null;
  firstLetter?: boolean;
  sort?: DimensionSort;
  sortByMeasure?: string | null;
  top?: number | null;
  showOthers?: boolean;
}

export interface ReportMeasure {
  field?: string | null;
  aggregate: ReportAggregate;
  name?: string | null;
  caption?: string | null;
  format?: string | null;
  display?: MeasureDisplay;
  axis?: ReportAxis;
  percentile?: number | null;
}

export interface ReportFilter {
  field: string;
  operator: FilterOperator;
  values: ReportScalar[];
  /** Değerler bu parametreden alınır; parametre boşsa filtre uygulanmaz. */
  parameter?: string | null;
}

/** Parametre değeri: tek değer ya da (çok değerlide) dizi. */
export type ReportParameterValue = ReportScalar | ReportScalar[];

export type ReportParameterValues = Record<string, ReportParameterValue>;

export interface ReportParameterOption {
  value: ReportScalar;
  label?: string | null;
}

export interface ReportParameterLookup {
  valueField: string;
  dataSource?: string | null;
  labelField?: string | null;
  /** Seçenek filtresi; ?diger ile önceki parametrelere bağlanır (kademeli). */
  filterExpression?: string | null;
}

export interface ReportParameter {
  name: string;
  type: ReportDataType;
  /** Sayı türü: tam sayıda küsurat kabul edilmez (adım 1). */
  numberKind?: "Decimal" | "Integer" | "Float" | null;
  caption?: string | null;
  description?: string | null;
  multiValue?: boolean;
  allowNull?: boolean;
  defaultValue?: ReportParameterValue;
  /** Varsayılanı hesaplayan ifade, ör. "AddMonths(Today(), -1)". */
  defaultExpression?: string | null;
  options?: ReportParameterOption[];
  lookup?: ReportParameterLookup | null;
  validateValues?: boolean;
  maxValues?: number;
  hidden?: boolean;
  /** Aralık parametresi: değer [başlangıç, bitiş] ya da hazır aralığın adı ("ThisMonth"); ifadede ?ad_Start / ?ad_End. */
  range?: boolean;
  /** Tarih aralığının varsayılan hazır aralığı. */
  defaultRange?: string | null;
}

/** Sunucunun tanıdığı hazır tarih aralıkları (ReportDateRange). */
export const reportDateRangePresets = [
  "Today",
  "Yesterday",
  "ThisWeek",
  "LastWeek",
  "ThisMonth",
  "LastMonth",
  "ThisQuarter",
  "LastQuarter",
  "ThisYear",
  "LastYear",
  "Last7Days",
  "Last30Days",
  "MonthToDate",
  "YearToDate",
] as const;

export type ReportDateRangePreset = (typeof reportDateRangePresets)[number];

export interface ReportHaving {
  measure: string;
  operator: FilterOperator;
  values: ReportScalar[];
}

export interface ReportDefinition {
  /** Şema sürümü (sunucu yazar; eski tanımlar okunurken taşınır). */
  schemaVersion?: number;
  dataSource?: string | null;
  title?: string | null;
  parameters?: ReportParameter[];
  calculatedFields?: ReportCalculatedField[];
  filters?: ReportFilter[];
  filterExpression?: string | null;
  rows?: ReportDimension[];
  columns?: ReportDimension[];
  measures?: ReportMeasure[];
  having?: ReportHaving[];
  showSubtotals?: boolean;
  showRowGrandTotal?: boolean;
  showColumnGrandTotal?: boolean;
}

export type ReportHeaderKind = "Item" | "Group" | "Others" | "GrandTotal";

export interface ReportHeader {
  level: number;
  kind: ReportHeaderKind;
  keys: ReportScalar[];
  labels: string[];
  label: string;
}

export interface ReportResultDimension {
  field: string;
  caption: string;
  dateGrouping: DateGrouping;
}

export interface ReportResultMeasure {
  name: string;
  caption: string;
  aggregate: ReportAggregate;
  display: MeasureDisplay;
  format?: string | null;
}

export interface ReportResult {
  title?: string | null;
  rowDimensions: ReportResultDimension[];
  columnDimensions: ReportResultDimension[];
  measures: ReportResultMeasure[];
  rows: ReportHeader[];
  columns: ReportHeader[];
  /** values[satır][sütun × değer sayısı + değer] */
  values: ReportScalar[][];
  sourceRowCount: number;
  matchedRowCount: number;
  /** "database" (GROUP BY) ya da "memory". */
  mode: string;
  /** Çalıştığı parametre değerleri (varsayılanlar uygulanmış). */
  parameters?: Record<string, ReportParameterValue | string> | null;
}

export interface ReportRunRequest {
  definition: ReportDefinition;
  parameters?: ReportParameterValues;
}

export interface ReportValidation {
  valid: boolean;
  errors: string[];
}

export interface ReportFunctionInfo {
  name: string;
  signature: string;
  returnType?: ReportDataType | null;
  description: string;
  /** Veritabanına çevrilebilir mi (değilse rapor bellekte hesaplanır). */
  database: boolean;
}

export interface ReportSource {
  name: string;
  caption: string;
}

export interface ReportSourceDetail extends ReportSource {
  fields: ReportField[];
}

export type ReportExportFormat = "Csv" | "Xlsx" | "Pdf";

export type PdfPageSize = "A4Landscape" | "A4Portrait" | "A3Landscape";

export interface ReportExportRequest {
  definition: ReportDefinition;
  parameters?: ReportParameterValues;
  format: ReportExportFormat;
  title?: string | null;
  subtitle?: string | null;
  pdfPageSize?: PdfPageSize;
}

export interface SavedReportSummary {
  id: string;
  name: string;
  description?: string | null;
  dataSource: string;
  isShared: boolean;
  isOwner: boolean;
  canEdit: boolean;
  ownerName?: string | null;
  updatedAt: string;
}

export interface SavedReport extends SavedReportSummary {
  createdAt: string;
  definition: ReportDefinition;
}

export interface SaveReportRequest {
  name: string;
  description?: string | null;
  isShared: boolean;
  definition: ReportDefinition;
}

/** Hücre değeri: satır, sütun ve değer sırasıyla. */
export function cellValue(result: ReportResult, row: number, column: number, measure: number): ReportScalar {
  return result.values[row]?.[column * result.measures.length + measure] ?? null;
}

// ---------------------------------------------------------------------- belge raporları (.cfxreport)

/** Png / Jpeg yalnızca sunucuda görüntü çizici (AddSkiaImageExport) kayıtlıysa; birden çok sayfa ZIP olarak gelir. */
export type ReportDocumentFormat = "Pdf" | "Html" | "Xlsx" | "Csv" | "Docx" | "Png" | "Jpeg" | "Rtf" | "Mht" | "Text" | "Xls";

/** Belge raporu (<c>GET /documents</c>): parametreleri istenen dilde. */
export interface ReportDocumentInfo {
  name: string;
  title?: string | null;
  dataSource?: string | null;
  parameters: ReportParameter[];
  /** Basılabildiği diller (kendi dili + çeviriler). */
  languages: string[];
  /** Sunucuda parametre olayları var: değer değişince documentParameterChanged çağrılır. */
  parameterEvents?: boolean;
}

/** Parametre değişikliğinin sonucu (sunucunun IReportParameterEvents kancası). */
export interface ReportParameterChange {
  values: ReportParameterValues;
  parameters: ReportParameter[];
}

export interface ReportDocumentRunRequest {
  parameters?: ReportParameterValues;
  /** Basılacak dil (ör. "en-US"); boşsa raporun dili. */
  culture?: string | null;
}

/** Görüntüleyiciden e-posta: belge dışa aktarılıp ek olarak gönderilir (en çok 20 alıcı). */
export interface ReportDocumentEmailRequest extends ReportDocumentRunRequest {
  recipients: string[];
  format?: ReportDocumentFormat;
  subject?: string | null;
  message?: string | null;
}

export interface ReportDocumentExportRequest extends ReportDocumentRunRequest {
  format: ReportDocumentFormat;
  /** Bu aktarmanın seçenekleri (raporun seçeneklerinin üstüne yazılır; parola saklanmaz). */
  options?: ReportExportOptions;
  /** Görüntüleyicide düzenlenen alanlar (ad → metin / işaret): dosyaya bu değerler basılır. */
  fields?: Record<string, string | boolean>;
}

/** Dışa aktarma seçenekleri (boş alanlar varsayılan). */
export interface ReportExportOptions {
  /** Sayfa listesi: "1,3-5", "2-". */
  pageRange?: string | null;
  pdf?: {
    title?: string | null;
    author?: string | null;
    subject?: string | null;
    keywords?: string | null;
    creator?: string | null;
    userPassword?: string | null;
    ownerPassword?: string | null;
    allowPrint?: boolean | null;
    allowCopy?: boolean | null;
    allowModify?: boolean | null;
    allowAnnotations?: boolean | null;
    showDocumentMap?: boolean | null;
    /** PDF/A-2b arşiv (yazı tipleri gömülü olmalı; parolayla birlikte olmaz). */
    pdfA?: boolean | null;
    /** Etiketli PDF / PDF/UA-1 (erişilebilirlik; yazı tipleri gömülü olmalı). */
    tagged?: boolean | null;
  } | null;
  html?: { showDocumentMap?: boolean | null; embedFonts?: boolean | null } | null;
  csv?: { separator?: string | null; includeBom?: boolean | null } | null;
  xlsx?: { sheetName?: string | null; sheetPerPage?: boolean | null; exportHyperlinks?: boolean | null; showGridLines?: boolean | null } | null;
  /** PNG / JPEG: çözünürlük (36-600, varsayılan 96), JPEG kalitesi (1-100), tek görüntü (yoksa sayfa başına ZIP), saydam arka plan. */
  image?: { resolution?: number | null; quality?: number | null; singleFile?: boolean | null; transparent?: boolean | null } | null;
}

/** Yazı tipi kataloğu (Google Fonts): raporda <c>font</c> / <c>fontFamily</c> olarak seçilir, sunucuda arka planda iner. */
export interface ReportFontFamily {
  family: string;
  /** "Sans Serif", "Serif", "Display", "Handwriting", "Monospace". */
  category: string;
  /** Kesimler: "400", "700", "400i" … */
  variants: string[];
  /** Alfabeler: "latin", "latin-ext", "cyrillic", "arabic" … */
  subsets: string[];
  popularity: number;
  installed: boolean;
}

export interface ReportFontCatalog {
  total: number;
  items: ReportFontFamily[];
}

export interface ReportFontQuery {
  search?: string;
  category?: string;
  subset?: string;
  skip?: number;
  take?: number;
}

export type PrintedTextAlign = "Left" | "Center" | "Right";
export type PrintedVerticalAlign = "Top" | "Middle" | "Bottom";

/** Düzenlenebilir alan (rapordaki EditOptions): görüntüleyicide girdi, PDF'te form alanı. */
export interface PrintedField {
  name: string;
  kind: "Text" | "CheckBox";
  groupId?: string | null;
  readOnly?: boolean;
  value?: string | null;
  checked?: boolean;
}

interface PrintedBox {
  x: number;
  y: number;
  width: number;
  height: number;
  /** Düzenlenebilir alan. */
  field?: PrintedField | null;
  /** Düzenlenebilir onay kutusunun işareti (alanın adı): girdi gösterilince çizilmez. */
  fieldPart?: string | null;
  /** Bağlantı: https://…, mailto:…, #çapa ya da report:Ad?p=değer (ayrıntı raporu). */
  link?: string | null;
  /** Çapa adı (#ad bağlantılarının hedefi). */
  anchor?: string | null;
  /** Erişilebilir açıklama (resmin alt metni, ekran okuyucu adı). */
  alt?: string | null;
}

/** Metin kutusu (pt; satırlar sunucuda kaydırılmış). */
export interface PrintedTextElement extends PrintedBox {
  type: "text";
  lines: string[];
  fontFamily?: string | null;
  fontSize: number;
  bold: boolean;
  italic: boolean;
  color: string;
  background?: string | null;
  align: PrintedTextAlign;
  verticalAlign: PrintedVerticalAlign;
  lineHeight: number;
  padding: number;
  borderWidth: number;
  borderColor: string;
  borderTop: boolean;
  borderRight: boolean;
  borderBottom: boolean;
  borderLeft: boolean;
  /** Döndürme (derece, saat yönünün tersine: 90, 180, 270); yoksa 0. */
  angle?: number;
  borderDash?: PrintedLineDash;
  underline?: boolean;
  strikeout?: boolean;
}

/** Çizgi / kenarlık biçimi. */
export type PrintedLineDash = "Solid" | "Dash" | "Dot" | "DashDot";

export interface PrintedLineElement extends PrintedBox {
  type: "line";
  color: string;
  thickness: number;
  dash?: PrintedLineDash;
}

export interface PrintedRectangleElement extends PrintedBox {
  type: "rectangle";
  fill?: string | null;
  borderColor?: string | null;
  borderWidth: number;
  dash?: PrintedLineDash;
}

/** Grafik yolu: noktalar kutunun sol üst köşesine göre. */
export interface PrintedPathElement extends PrintedBox {
  type: "path";
  points: { x: number; y: number }[];
  closed: boolean;
  fill?: string | null;
  stroke?: string | null;
  strokeWidth: number;
  dash?: PrintedLineDash;
}

/** Görüntü: kutuya kesilir; çizim dikdörtgeni kutuya göre (pt). `data` base64. */
export interface PrintedImageElement extends PrintedBox {
  type: "image";
  data: string;
  contentType: string;
  pixelWidth: number;
  pixelHeight: number;
  imageX: number;
  imageY: number;
  imageWidth: number;
  imageHeight: number;
}

/** Başka bir PDF'in sayfası (rapordaki PDF içeriği): görüntüleyicide yer tutucu, PDF çıktısında sayfanın kendisi. */
export interface PrintedPdfPageElement extends PrintedBox {
  type: "pdf";
  pageIndex: number;
  pageWidth: number;
  pageHeight: number;
}

export type PrintedElement = PrintedTextElement | PrintedLineElement | PrintedRectangleElement | PrintedPathElement | PrintedImageElement | PrintedPdfPageElement;

export interface PrintedPage {
  number: number;
  elements: PrintedElement[];
}

/** Sayfalanmış belge (<c>POST /documents/{name}/pages</c>); ölçüler punto. */
export interface PrintedDocument {
  pageWidth: number;
  pageHeight: number;
  pages: PrintedPage[];
  title?: string | null;
  culture?: string | null;
  parameters?: Record<string, unknown> | null;
  rowCount: number;
  /** Kenar boşlukları (pt): görüntüleyicinin kenar çizgileri. */
  margins?: { left: number; top: number; right: number; bottom: number } | null;
  /** Sağdan sola düzen: konumlar sunucuda aynalanmış; metin dir="rtl" ile. */
  rightToLeft?: boolean;
  /** Belge haritası (yer imleri, iç içe). */
  bookmarks?: PrintedBookmark[];
}

/** Görüntüleyiciden sayfa yapısı (mm): dolu alanlar raporun sayfasının üstüne yazılır; parametrelerle <c>$page</c> adıyla gider. */
export interface ReportPageSetup {
  size?: "A4" | "A3" | "A5" | "Letter" | "Legal" | "Custom" | null;
  orientation?: "Portrait" | "Landscape" | null;
  width?: number | null;
  height?: number | null;
  marginLeft?: number | null;
  marginTop?: number | null;
  marginRight?: number | null;
  marginBottom?: number | null;
}

/** Belge üretiminin ilerlemesi (aşamalı üretim): üretilen sayfa, yerleştirilen bant / toplam, geçiş (içindekilerde 1–3). */
export interface ReportRenderProgress {
  pages: number;
  done: number;
  total: number;
  pass: number;
}

/** Belge haritasındaki yer imi: sayfa (1'den) ve sayfadaki üst konum (pt). */
export interface PrintedBookmark {
  text: string;
  page: number;
  y: number;
  children: PrintedBookmark[];
}

/** Ayrıntı raporu bağlantısını çözer: report:Ad?p=değer → ad ve parametreler; başka bağlantıda null. */
export function parseDrillLink(link: string): { report: string; parameters: Record<string, string> } | null {
  if (!link.startsWith("report:")) return null;
  const rest = link.slice("report:".length);
  const at = rest.indexOf("?");
  const report = decodeURIComponent(at < 0 ? rest : rest.slice(0, at));
  const parameters: Record<string, string> = {};
  if (at >= 0) {
    for (const pair of rest.slice(at + 1).split("&")) {
      if (!pair) continue;
      const eq = pair.indexOf("=");
      const key = decodeURIComponent(eq < 0 ? pair : pair.slice(0, eq));
      parameters[key] = eq < 0 ? "" : decodeURIComponent(pair.slice(eq + 1));
    }
  }
  return report ? { report, parameters } : null;
}

// ---------------------------------------------------------------------- arka plan işleri

export type ReportExportStatus = "Queued" | "Running" | "Completed" | "Failed";

/** Kuyruklu dışa aktarma (<c>POST /exports</c>). */
export interface ReportExportJob {
  id: string;
  document: string;
  format: ReportDocumentFormat;
  status: ReportExportStatus;
  error?: string | null;
  createdAt: string;
  completedAt?: string | null;
  expiresAt: string;
  pages: number;
  fileName?: string | null;
}

/** Zamanlanmış gönderim (<c>/subscriptions</c>). */
export interface ReportSubscriptionRequest {
  name: string;
  document: string;
  /** Cron: dakika saat gün ay haftanın-günü (ör. "0 8 * * 1-5"). */
  schedule: string;
  /** Virgül ya da noktalı virgülle e-posta adresleri. */
  recipients: string;
  format?: ReportDocumentFormat;
  parameters?: ReportParameterValues;
  culture?: string | null;
  /** IANA saat dilimi, ör. "Europe/Istanbul". */
  timeZone?: string | null;
  subject?: string | null;
  enabled?: boolean;
}

export interface ReportSubscription extends Required<Omit<ReportSubscriptionRequest, "parameters">> {
  id: string;
  parameters: ReportParameterValues;
  nextRunAt?: string | null;
  lastRunAt?: string | null;
  lastError?: string | null;
}

// ---------------------------------------------------------------------- gösterge panelleri

export type ReportWidgetKind = "Kpi" | "Chart" | "Table";
export type ReportWidgetChart = "Bar" | "Line" | "Pie";

export interface ReportDashboardWidgetInfo {
  name: string;
  title?: string | null;
  kind: ReportWidgetKind;
  chart: ReportWidgetChart;
  /** 12 sütunluk ızgarada genişlik. */
  width: number;
  height: number;
  allowed: boolean;
}

export interface ReportDashboardInfo {
  name: string;
  title?: string | null;
  description?: string | null;
  parameters: ReportParameter[];
  widgets: ReportDashboardWidgetInfo[];
}

export interface ReportWidgetResult {
  name: string;
  title?: string | null;
  kind: ReportWidgetKind;
  chart: ReportWidgetChart;
  width: number;
  height: number;
  /** Gösterilen değerin sırası. */
  measure: number;
  result?: ReportResult | null;
  error?: string | null;
}

export interface ReportDashboardResult {
  name: string;
  title?: string | null;
  widgets: ReportWidgetResult[];
}
