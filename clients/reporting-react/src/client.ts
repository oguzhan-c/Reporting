import type {
  PdfPageSize,
  PrintedDocument,
  ReportRenderProgress,
  ReportDocumentExportRequest,
  ReportDocumentEmailRequest,
  ReportDocumentFormat,
  ReportFontCatalog,
  ReportParameterChange,
  ReportFontQuery,
  ReportDocumentInfo,
  ReportDocumentRunRequest,
  ReportDashboardInfo,
  ReportDashboardResult,
  ReportExportJob,
  ReportSubscription,
  ReportSubscriptionRequest,
  ReportDefinition,
  ReportExportFormat,
  ReportExportRequest,
  ReportFunctionInfo,
  ReportParameterOption,
  ReportParameterValues,
  ReportResult,
  ReportValidation,
  ReportSource,
  ReportSourceDetail,
  SavedReport,
  SavedReportSummary,
  SaveReportRequest,
} from "./types";

/** Sunucunun ProblemDetails yanıtından üretilen hata. */
export class ReportingError extends Error {
  readonly status: number;
  readonly code?: string;
  readonly errors?: Record<string, string[]>;

  constructor(status: number, message: string, code?: string, errors?: Record<string, string[]>) {
    super(message);
    this.name = "ReportingError";
    this.status = status;
    this.code = code;
    this.errors = errors;
  }
}

export interface ReportingClientOptions {
  /** Uçların kökü (sunucuda <c>MapCanReporting</c>'e verilen yol). Varsayılan <c>/api/reporting</c>. */
  baseUrl?: string;
  /**
   * İstekleri yapan fonksiyon. Oturum yenileme (401 → refresh → tekrar) gibi uygulamaya özgü davranış için kendi
   * fetch sarmalayıcını ver. Varsayılan: <c>fetch</c>, cookie'ler gönderilir (<c>credentials: "same-origin"</c>).
   */
  fetch?: (input: string, init: RequestInit) => Promise<Response>;
  /**
   * CSRF (çift gönderim): değiştiren isteklerde bu cookie'nin değeri <c>csrfHeader</c> başlığıyla gönderilir (CanFx.WebApi
   * <c>AddCanCsrfProtection</c> varsayılanları). Boş dize kapatır. Varsayılan <c>XSRF-TOKEN</c> / <c>X-XSRF-TOKEN</c>.
   */
  csrfCookie?: string;
  csrfHeader?: string;
}

export interface ExportedFile {
  blob: Blob;
  fileName: string;
}

export interface ReportingClient {
  sources(signal?: AbortSignal): Promise<ReportSource[]>;
  source(name: string, signal?: AbortSignal): Promise<ReportSourceDetail>;
  run(definition: ReportDefinition, parameters?: ReportParameterValues, signal?: AbortSignal): Promise<ReportResult>;
  export(request: ReportExportRequest, signal?: AbortSignal): Promise<ExportedFile>;
  /** Tanımın bütün hataları (tasarımcıda erken gösterim). */
  validate(definition: ReportDefinition, signal?: AbortSignal): Promise<ReportValidation>;
  /** Parametre seçenekleri; kademeli parametrede diğerlerinin değerleriyle. */
  parameterOptions(definition: ReportDefinition, parameter: string, parameters?: ReportParameterValues, signal?: AbortSignal): Promise<ReportParameterOption[]>;
  /** İfade fonksiyonları (ifade editörü). */
  functions(signal?: AbortSignal): Promise<ReportFunctionInfo[]>;
  runSaved(id: string, parameters?: ReportParameterValues, signal?: AbortSignal): Promise<ReportResult>;
  exportSaved(id: string, request: SavedReportExportRequest, signal?: AbortSignal): Promise<ExportedFile>;
  savedReports(signal?: AbortSignal): Promise<SavedReportSummary[]>;
  savedReport(id: string, signal?: AbortSignal): Promise<SavedReport>;
  createReport(request: SaveReportRequest): Promise<SavedReport>;
  updateReport(id: string, request: SaveReportRequest): Promise<SavedReport>;
  deleteReport(id: string): Promise<void>;
  /** Belge raporları (.cfxreport); <c>culture</c> verilirse başlık ve parametreler o dilde. */
  documents(culture?: string, signal?: AbortSignal): Promise<ReportDocumentInfo[]>;
  document(name: string, culture?: string, signal?: AbortSignal): Promise<ReportDocumentInfo>;
  /** Sayfalar (görüntüleyici). */
  documentPages(name: string, request?: ReportDocumentRunRequest, signal?: AbortSignal): Promise<PrintedDocument>;
  /**
   * Aşamalı üretim: sunucu NDJSON akışıyla ilerlemeyi bildirir (<c>onProgress</c>), sonda belge gelir. İptal için
   * <c>signal</c>; sunucu da üretimi bırakır.
   */
  /** Yazı tipi kataloğu (sunucuda AddGoogleFonts; tasarım yetkisi). */
  fonts?(query?: ReportFontQuery, signal?: AbortSignal): Promise<ReportFontCatalog>;
  /** Kullanılabilir (inmiş ya da AddFonts ile eklenmiş) aileler. */
  installedFonts?(signal?: AbortSignal): Promise<string[]>;
  /** Seçilen aile sunucuda arka planda iner; bitince installedFonts listesinde görünür. */
  installFont?(family: string): Promise<{ family: string; installed: boolean }>;
  /** Sunucunun dışa aktarabildiği biçimler (Png / Jpeg yalnızca görüntü çizici kayıtlıysa). */
  documentFormats?(signal?: AbortSignal): Promise<ReportDocumentFormat[]>;
  /** Görüntüleyiciden e-posta (sunucuda IEmailSender kayıtlı olmalı). */
  emailDocument?(name: string, request: ReportDocumentEmailRequest, signal?: AbortSignal): Promise<void>;
  documentPagesStream?(
    name: string,
    request: ReportDocumentRunRequest | undefined,
    onProgress: (progress: ReportRenderProgress) => void,
    signal?: AbortSignal,
  ): Promise<PrintedDocument>;
  exportDocument(name: string, request: ReportDocumentExportRequest, signal?: AbortSignal): Promise<ExportedFile>;
  documentParameterOptions(name: string, parameter: string, parameters?: ReportParameterValues, signal?: AbortSignal): Promise<ReportParameterOption[]>;
  /** Formda bir değer değişti: sunucu bağımlı değerleri ve seçenekleri döner (ReportDocumentInfo.parameterEvents). */
  documentParameterChanged?(name: string, parameter: string, parameters: ReportParameterValues, culture?: string, signal?: AbortSignal): Promise<ReportParameterChange>;
  /** Büyük raporlar: kuyruğa at, durumu sor (<c>exportJob</c>), bitince indir (<c>exportJobFile</c>). */
  queueExport(request: ReportDocumentExportRequest & { document: string }): Promise<ReportExportJob>;
  exportJobs(signal?: AbortSignal): Promise<ReportExportJob[]>;
  exportJob(id: string, signal?: AbortSignal): Promise<ReportExportJob>;
  exportJobFile(id: string): Promise<ExportedFile>;
  subscriptions(signal?: AbortSignal): Promise<ReportSubscription[]>;
  createSubscription(request: ReportSubscriptionRequest): Promise<ReportSubscription>;
  updateSubscription(id: string, request: ReportSubscriptionRequest): Promise<ReportSubscription>;
  deleteSubscription(id: string): Promise<void>;
  /** Hemen gönder (zamanlayıcı bir dakika içinde alır). */
  runSubscription(id: string): Promise<ReportSubscription>;
  dashboards(signal?: AbortSignal): Promise<ReportDashboardInfo[]>;
  dashboard(name: string, signal?: AbortSignal): Promise<ReportDashboardInfo>;
  runDashboard(name: string, parameters?: ReportParameterValues, signal?: AbortSignal): Promise<ReportDashboardResult>;
}

export interface SavedReportExportRequest {
  format: ReportExportFormat;
  parameters?: ReportParameterValues;
  title?: string | null;
  subtitle?: string | null;
  pdfPageSize?: PdfPageSize;
}

interface Problem {
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]> | string[];
}

async function toError(response: Response): Promise<ReportingError> {
  let problem: Problem = {};
  try {
    problem = (await response.json()) as Problem;
  } catch {
    // gövde yok ya da JSON değil
  }
  // Rapor hataları dizi ("errors": [...]), doğrulama hataları alan → dizi olarak gelir.
  const errors = Array.isArray(problem.errors) ? { definition: problem.errors } : problem.errors;
  const fieldErrors = errors ? Object.values(errors).flat().join(" ") : "";
  const message = fieldErrors || problem.detail || problem.title || `İstek başarısız (${response.status})`;
  return new ReportingError(response.status, message, problem.code, errors);
}

/** <c>Content-Disposition</c>'tan dosya adı (UTF-8 <c>filename*</c> öncelikli). */
export function fileNameFrom(header: string | null, fallback: string): string {
  if (!header) return fallback;
  const star = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/.exec(header);
  if (star) {
    try {
      return decodeURIComponent(star[1].trim().replace(/^"|"$/g, ""));
    } catch {
      // bozuk kodlama: düz ada düş
    }
  }
  const plain = /filename\s*=\s*"?([^";]+)"?/.exec(header);
  return plain ? plain[1].trim() : fallback;
}

/** Tarayıcıda dosyayı indirir. */
export function downloadFile(file: ExportedFile): void {
  const url = URL.createObjectURL(file.blob);
  const link = document.createElement("a");
  link.href = url;
  link.download = file.fileName;
  document.body.appendChild(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

export function createReportingClient(options: ReportingClientOptions = {}): ReportingClient {
  const base = (options.baseUrl ?? "/api/reporting").replace(/\/$/, "");
  const send = options.fetch ?? ((input: string, init: RequestInit) => fetch(input, { credentials: "same-origin", ...init }));
  const csrfCookie = options.csrfCookie ?? "XSRF-TOKEN";
  const csrfHeader = options.csrfHeader ?? "X-XSRF-TOKEN";

  async function request(path: string, init: RequestInit = {}): Promise<Response> {
    const headers = new Headers(init.headers);
    headers.set("Accept", "application/json");
    if (init.body !== undefined) headers.set("Content-Type", "application/json");
    const method = (init.method ?? "GET").toUpperCase();
    if (method !== "GET" && method !== "HEAD" && csrfCookie && csrfHeader && typeof document !== "undefined") {
      const token = document.cookie
        .split(";")
        .map((c) => c.trim())
        .find((c) => c.startsWith(`${csrfCookie}=`));
      if (token) headers.set(csrfHeader, decodeURIComponent(token.slice(csrfCookie.length + 1)));
    }
    const response = await send(base + path, { ...init, headers });
    if (!response.ok) throw await toError(response);
    return response;
  }

  async function json<T>(path: string, init?: RequestInit): Promise<T> {
    const response = await request(path, init);
    return (await response.json()) as T;
  }

  const body = (value: unknown) => JSON.stringify(value);

  async function file(response: Response, format: ReportExportFormat | ReportDocumentFormat): Promise<ExportedFile> {
    const extensions: Record<string, string> = { Xlsx: ".xlsx", Pdf: ".pdf", Html: ".html", Docx: ".docx", Png: ".png", Jpeg: ".jpg", Rtf: ".rtf", Mht: ".mht", Text: ".txt", Xls: ".xls" };
    const zipped = response.headers.get("Content-Type")?.startsWith("application/zip") ?? false;
    const extension = zipped ? ".zip" : (extensions[format] ?? ".csv");
    return {
      blob: await response.blob(),
      fileName: fileNameFrom(response.headers.get("Content-Disposition"), `rapor${extension}`),
    };
  }

  return {
    sources: (signal) => json("/sources", { signal }),
    source: (name, signal) => json(`/sources/${encodeURIComponent(name)}`, { signal }),
    run: (definition, parameters, signal) => json("/run", { method: "POST", body: body({ definition, parameters }), signal }),
    async export(exportRequest, signal) {
      return file(await request("/export", { method: "POST", body: body(exportRequest), signal }), exportRequest.format);
    },
    validate: (definition, signal) => json("/validate", { method: "POST", body: body(definition), signal }),
    parameterOptions: (definition, parameter, parameters, signal) =>
      json(`/parameters/${encodeURIComponent(parameter)}/options`, { method: "POST", body: body({ definition, parameters }), signal }),
    functions: (signal) => json("/functions", { signal }),
    runSaved: (id, parameters, signal) =>
      json(`/saved/${encodeURIComponent(id)}/run`, { method: "POST", body: body({ parameters }), signal }),
    async exportSaved(id, exportRequest, signal) {
      const response = await request(`/saved/${encodeURIComponent(id)}/export`, { method: "POST", body: body(exportRequest), signal });
      return file(response, exportRequest.format);
    },
    savedReports: (signal) => json("/saved", { signal }),
    savedReport: (id, signal) => json(`/saved/${encodeURIComponent(id)}`, { signal }),
    createReport: (saveRequest) => json("/saved", { method: "POST", body: body(saveRequest) }),
    updateReport: (id, saveRequest) => json(`/saved/${encodeURIComponent(id)}`, { method: "PUT", body: body(saveRequest) }),
    async deleteReport(id) {
      await request(`/saved/${encodeURIComponent(id)}`, { method: "DELETE" });
    },
    documentFormats: (signal) => json("/documents/formats", { signal }),
    fonts: (query, signal) => {
      const params = new URLSearchParams();
      for (const [key, value] of Object.entries(query ?? {})) if (value !== undefined && value !== "") params.set(key, String(value));
      const search = params.toString();
      return json(`/fonts${search ? `?${search}` : ""}`, { signal });
    },
    installedFonts: (signal) => json("/fonts/installed", { signal }),
    installFont: (family) => json(`/fonts/${encodeURIComponent(family)}`, { method: "POST" }),
    documents: (culture, signal) => json(`/documents${culture ? `?culture=${encodeURIComponent(culture)}` : ""}`, { signal }),
    document: (name, culture, signal) =>
      json(`/documents/${encodeURIComponent(name)}${culture ? `?culture=${encodeURIComponent(culture)}` : ""}`, { signal }),
    documentPages: (name, runRequest, signal) =>
      json(`/documents/${encodeURIComponent(name)}/pages`, { method: "POST", body: body(runRequest ?? {}), signal }),
    async emailDocument(name, emailRequest, signal) {
      await request(`/documents/${encodeURIComponent(name)}/email`, { method: "POST", body: body(emailRequest), signal });
    },
    async documentPagesStream(name, runRequest, onProgress, signal) {
      const response = await request(`/documents/${encodeURIComponent(name)}/pages/stream`, { method: "POST", body: body(runRequest ?? {}), signal });
      if (!response.body) return (await response.json()) as PrintedDocument;
      const reader = response.body.getReader();
      const decoder = new TextDecoder();
      let buffer = "";
      let result: PrintedDocument | null = null;
      const handle = (line: string) => {
        if (line.trim().length === 0) return;
        const message = JSON.parse(line) as
          | ({ type: "progress" } & ReportRenderProgress)
          | { type: "document"; document: PrintedDocument }
          | { type: "error"; status: number; problem?: { title?: string; detail?: string; code?: string; errors?: Record<string, string[]> } };
        if (message.type === "progress") onProgress(message);
        else if (message.type === "document") result = message.document;
        else throw new ReportingError(message.status, message.problem?.detail ?? message.problem?.title ?? `HTTP ${message.status}`, message.problem?.code, message.problem?.errors);
      };
      for (;;) {
        const { done, value } = await reader.read();
        if (value) buffer += decoder.decode(value, { stream: !done });
        let newline = buffer.indexOf("\n");
        while (newline >= 0) {
          handle(buffer.slice(0, newline));
          buffer = buffer.slice(newline + 1);
          newline = buffer.indexOf("\n");
        }
        if (done) break;
      }
      handle(buffer);
      if (!result) throw new ReportingError(500, "The document stream ended without a document.");
      return result;
    },
    async exportDocument(name, exportRequest, signal) {
      const response = await request(`/documents/${encodeURIComponent(name)}/export`, { method: "POST", body: body(exportRequest), signal });
      return file(response, exportRequest.format);
    },
    queueExport: (exportRequest) => json("/exports", { method: "POST", body: body(exportRequest) }),
    exportJobs: (signal) => json("/exports", { signal }),
    exportJob: (id, signal) => json(`/exports/${encodeURIComponent(id)}`, { signal }),
    async exportJobFile(id) {
      const response = await request(`/exports/${encodeURIComponent(id)}/file`);
      return { blob: await response.blob(), fileName: fileNameFrom(response.headers.get("Content-Disposition"), "rapor") };
    },
    subscriptions: (signal) => json("/subscriptions", { signal }),
    createSubscription: (subscription) => json("/subscriptions", { method: "POST", body: body(subscription) }),
    updateSubscription: (id, subscription) => json(`/subscriptions/${encodeURIComponent(id)}`, { method: "PUT", body: body(subscription) }),
    async deleteSubscription(id) {
      await request(`/subscriptions/${encodeURIComponent(id)}`, { method: "DELETE" });
    },
    runSubscription: (id) => json(`/subscriptions/${encodeURIComponent(id)}/run`, { method: "POST" }),
    dashboards: (signal) => json("/dashboards", { signal }),
    dashboard: (name, signal) => json(`/dashboards/${encodeURIComponent(name)}`, { signal }),
    runDashboard: (name, parameters, signal) =>
      json(`/dashboards/${encodeURIComponent(name)}/run`, { method: "POST", body: body({ parameters }), signal }),
    documentParameterChanged: (name, parameter, parameters, culture, signal) =>
      json(`/documents/${encodeURIComponent(name)}/parameters/changed`, { method: "POST", body: body({ parameter, parameters, culture: culture || null }), signal }),
    documentParameterOptions: (name, parameter, parameters, signal) =>
      json(`/documents/${encodeURIComponent(name)}/parameters/${encodeURIComponent(parameter)}/options`, {
        method: "POST",
        body: body({ parameters }),
        signal,
      }),
  };
}
