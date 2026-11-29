import { useCallback, useEffect, useLayoutEffect, useMemo, useRef, useState, type CSSProperties, type KeyboardEvent, type ReactNode } from "react";
import { downloadFile, type ReportingClient } from "./client";
import { missingParameters, ParameterForm } from "./ParameterForm";
import { parseDrillLink } from "./types";
import type {
  PrintedBookmark,
  PrintedLineDash,
  PrintedDocument,
  PrintedElement,
  PrintedField,
  PrintedPage,
  PrintedTextElement,
  ReportExportOptions,
  ReportPageSetup,
  ReportRenderProgress,
  ReportDocumentFormat,
  ReportDocumentInfo,
  ReportParameterValues,
} from "./types";
import { turkishViewerLabels, type DocumentViewerLabels } from "./viewer-labels";

export interface DocumentViewerProps {
  client: ReportingClient;
  /** Gösterilecek rapor (adı); verilmezse kullanıcı listeden seçer. */
  report?: string;
  /** Açılış dili (ör. "en-US"); verilmezse raporun dili. */
  culture?: string;
  /** Açılış parametre değerleri. */
  initialParameters?: ReportParameterValues;
  /** Zorunlu parametreler doluysa açılışta çalıştır (varsayılan: evet). */
  autoRun?: boolean;
  /** Dışa aktarma biçimleri (varsayılan: sunucunun desteklediği hepsi; Png / Jpeg görüntü çizici kayıtlıysa). */
  formats?: ReportDocumentFormat[];
  labels?: Partial<DocumentViewerLabels>;
  onNotify?: (message: string, kind: "success" | "error") => void;
  /** Rapor seçilince (adres çubuğunu güncellemek için). */
  onReportChange?: (name: string) => void;
  /**
   * Ayrıntı raporu bağlantısı tıklanınca. true dönerse görüntüleyici bir şey yapmaz; yoksa raporu bu parametrelerle
   * kendisi açar ve çalıştırır.
   */
  onDrillThrough?: (report: string, parameters: Record<string, string>) => boolean | void;
  /**
   * Parametre paneli (DevExpress'teki RequestParameters): "auto" görünür parametre varsa gösterir, "hidden" hiç
   * göstermez (değerler initialParameters'tan; zorunlular doluysa kendiliğinden çalışır). Varsayılan "auto".
   */
  parametersPanel?: "auto" | "hidden";
  /** Belge haritası (yer imleri) başta açık mı; varsayılan: yer imi varsa açık. */
  showDocumentMap?: boolean;
  /** Küçük resimler paneli başta açık mı (varsayılan: kapalı; belge haritasıyla aynı yan panelde sekme). */
  showThumbnails?: boolean;
  /** Sayfa düzeni: "single" alt alta tek sütun, "facing" yan yana iki sayfa. Varsayılan "single". */
  pageLayout?: "single" | "facing";
  /** Tema: "auto" uygulamanın .dark sınıfına ya da sistem ayarına uyar; "light" / "dark" zorlar. Kâğıt her zaman beyaz. */
  theme?: "auto" | "light" | "dark";
  /** Araç çubuğunun sonuna eklenecek düğmeler (DevExpress'teki CustomizeMenuActions). */
  toolbarExtra?: ReactNode;
  /** Gizlenecek araç çubuğu grupları. */
  hideToolbar?: ("navigation" | "zoom" | "search" | "export" | "panels")[];
  /** "E-posta" düğmesi (sunucuda IEmailSender kayıtlıysa). */
  allowEmail?: boolean;
  className?: string;
}

const PT_TO_PX = 96 / 72;
const GAP = 16; // sayfalar arası (px)
const THUMB_WIDTH = 120; // küçük resim genişliği (px)
const ZOOMS = [0.5, 0.75, 1, 1.25, 1.5, 2, 3];

/**
 * Belge görüntüleyici: rapor ve dil seçimi, parametre formu, sayfalar (kaydırarak; görünmeyen sayfalar çizilmez),
 * sayfa gezinme, yakınlaştırma (genişliğe sığdır), belgede arama, PDF / Excel / Word / CSV / HTML dışa aktarma ve yazdırma.
 */
export function DocumentViewer({
  client,
  report,
  culture: initialCulture,
  initialParameters,
  autoRun = true,
  formats: formatsProp,
  labels: overrides,
  onNotify,
  onReportChange,
  onDrillThrough,
  parametersPanel = "auto",
  showDocumentMap,
  showThumbnails,
  pageLayout = "single",
  theme = "auto",
  toolbarExtra,
  hideToolbar = [],
  allowEmail = false,
  className,
}: DocumentViewerProps) {
  const labels = useMemo(() => ({ ...turkishViewerLabels, ...overrides }), [overrides]);
  const [documents, setDocuments] = useState<ReportDocumentInfo[]>([]);
  const [name, setName] = useState(report ?? "");
  const [culture, setCulture] = useState(initialCulture ?? "");
  const [info, setInfo] = useState<ReportDocumentInfo | null>(null);
  const [values, setValues] = useState<ReportParameterValues>(initialParameters ?? {});
  const [printed, setPrinted] = useState<PrintedDocument | null>(null);
  // Düzenlenebilir alanlar (EditOptions): değerler belge değişince sıfırlanır; dışa aktarmaya gönderilir.
  const [fieldValues, setFieldValues] = useState<Record<string, string | boolean>>({});
  const [highlightFields, setHighlightFields] = useState(false);
  useEffect(() => setFieldValues({}), [printed]);
  const hasFields = useMemo(() => printed?.pages.some((p) => p.elements.some((e) => e.field)) ?? false, [printed]);
  const fieldEditing = useMemo(
    () => ({
      values: fieldValues,
      highlight: highlightFields,
      onChange: (field: PrintedField, value: string | boolean) =>
        setFieldValues((current) => {
          const next = { ...current, [field.name]: value };
          // Aynı gruptaki onay kutuları seçenek düğmesi gibi: biri işaretlenince diğerleri kalkar.
          if (field.kind === "CheckBox" && value === true && field.groupId && printed) {
            for (const p of printed.pages)
              for (const e of p.elements)
                if (e.field?.kind === "CheckBox" && e.field.groupId === field.groupId && e.field.name !== field.name) next[e.field.name] = false;
          }
          return next;
        }),
    }),
    [fieldValues, highlightFields, printed],
  );
  const [running, setRunning] = useState(false);
  const [progress, setProgress] = useState<ReportRenderProgress | null>(null);
  // Sayfa yapısı: uygulanan (çalıştırmaya giden) ve formdaki taslak.
  const [pageSetup, setPageSetup] = useState<ReportPageSetup | null>(null);
  const [setupOpen, setSetupOpen] = useState(false);
  const [setupDraft, setSetupDraft] = useState<ReportPageSetup>({});
  // Dışa aktarma seçenekleri (bu oturumda; parola sunucuda saklanmaz).
  const [exportOptions, setExportOptions] = useState<ReportExportOptions>({});
  const [marginLines, setMarginLines] = useState(false);
  const [emailOpen, setEmailOpen] = useState(false);
  const [email, setEmail] = useState<{ to: string; subject: string; format: ReportDocumentFormat }>({ to: "", subject: "", format: "Pdf" });
  const [sending, setSending] = useState(false);
  // Sunucunun biçimleri (formats verilmediyse); Png / Jpeg yalnızca sunucu destekliyorsa listeye girer.
  const [serverFormats, setServerFormats] = useState<ReportDocumentFormat[] | null>(null);
  useEffect(() => {
    if (formatsProp || !client.documentFormats) return;
    const controller = new AbortController();
    client.documentFormats(controller.signal).then(setServerFormats, () => undefined);
    return () => controller.abort();
  }, [client, formatsProp]);
  const order: ReportDocumentFormat[] = ["Pdf", "Xlsx", "Xls", "Docx", "Csv", "Html", "Rtf", "Mht", "Text", "Png", "Jpeg"];
  const formats = formatsProp ?? (serverFormats ? order.filter((f) => serverFormats.includes(f)) : ["Pdf", "Xlsx", "Docx", "Csv", "Html"]);
  const imageFormats = formats.some((f) => f === "Png" || f === "Jpeg");
  const root = useRef<HTMLDivElement | null>(null);
  const [fullScreen, setFullScreen] = useState(false);
  useEffect(() => {
    const onChange = () => setFullScreen(typeof document !== "undefined" && document.fullscreenElement === root.current && root.current !== null);
    document.addEventListener("fullscreenchange", onChange);
    return () => document.removeEventListener("fullscreenchange", onChange);
  }, []);
  const toggleFullScreen = () => {
    if (document.fullscreenElement) void document.exitFullscreen?.();
    else void root.current?.requestFullscreen?.();
  };
  const sendEmail = async () => {
    if (!client.emailDocument || !name) return;
    setSending(true);
    try {
      const parameters: ReportParameterValues = { ...values };
      if (interaction.sort) parameters.$sort = interaction.sort;
      if (interaction.toggled.length > 0) parameters.$expand = interaction.toggled;
      if (pageSetup) parameters.$page = JSON.stringify(pageSetup);
      await client.emailDocument(name, {
        recipients: email.to.split(/[;,\s]+/).filter((r) => r.length > 0),
        format: email.format,
        subject: email.subject || null,
        parameters,
        culture: culture || null,
      });
      setEmailOpen(false);
      onNotifyRef.current?.(labels.emailSent, "success");
    } catch (e) {
      failed(e);
    } finally {
      setSending(false);
    }
  };
  const [optionsOpen, setOptionsOpen] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [zoom, setZoom] = useState<number | "fit" | "page">("fit");
  const [width, setWidth] = useState(0);
  const [viewHeight, setViewHeight] = useState(0);
  const [page, setPage] = useState(0);
  const [query, setQuery] = useState("");
  const [matchCase, setMatchCase] = useState(false);
  const [wholeWord, setWholeWord] = useState(false);
  // Yan panel: belge haritası ya da küçük resimler; undefined = yer imi varsa harita.
  const [side, setSide] = useState<"map" | "pages" | null | undefined>(showThumbnails ? "pages" : showDocumentMap === false ? null : showDocumentMap ? "map" : undefined);
  const [columns, setColumns] = useState<1 | 2>(pageLayout === "facing" ? 2 : 1);
  const searchInput = useRef<HTMLInputElement | null>(null);
  const thumbs = useRef<HTMLElement | null>(null);
  // Ayrıntı raporundan geri dönüş: açılmadan önceki rapor, değerler ve etkileşim.
  const [history, setHistory] = useState<{ name: string; values: ReportParameterValues; interaction: { sort: string | null; toggled: string[] } }[]>([]);
  const [exporting, setExporting] = useState<ReportDocumentFormat | null>(null);
  const scroller = useRef<HTMLDivElement | null>(null);
  const runController = useRef<AbortController | null>(null);
  const autoRan = useRef(false);
  const drillRun = useRef(false); // ayrıntı raporuna geçince autoRun kapalı olsa da çalıştır

  const onNotifyRef = useRef(onNotify);
  const onReportChangeRef = useRef(onReportChange);
  useEffect(() => {
    onNotifyRef.current = onNotify;
    onReportChangeRef.current = onReportChange;
  });

  const failed = useCallback((e: unknown) => {
    if (e instanceof DOMException && e.name === "AbortError") return;
    const message = e instanceof Error ? e.message : String(e);
    if (onNotifyRef.current) onNotifyRef.current(message, "error");
    else setError(message);
  }, []);

  // ------------------------------------------------------------------ yükleme

  useEffect(() => {
    if (report) return;
    const controller = new AbortController();
    client
      .documents(culture || undefined, controller.signal)
      .then((list) => {
        setDocuments(list);
        setName((current) => current || list[0]?.name || "");
      })
      .catch(failed);
    return () => controller.abort();
  }, [client, report, culture, failed]);

  useEffect(() => {
    if (report) setName(report);
  }, [report]);

  useEffect(() => {
    if (!name) return;
    const controller = new AbortController();
    client
      .document(name, culture || undefined, controller.signal)
      .then(setInfo)
      .catch(failed);
    return () => controller.abort();
  }, [client, name, culture, failed]);

  // Parametre olayları (sunucu): değişen değere göre bağımlı değerler ve seçenekler; son istek geçerli.
  const changeRequest = useRef<AbortController | null>(null);
  const changeValues = useCallback(
    (next: ReportParameterValues) => {
      setValues(next);
      if (!info?.parameterEvents || !client.documentParameterChanged) return;
      const keys = new Set([...Object.keys(values), ...Object.keys(next)]);
      const changed = [...keys].find((k) => JSON.stringify(values[k]) !== JSON.stringify(next[k]));
      if (!changed) return;
      changeRequest.current?.abort();
      const controller = new AbortController();
      changeRequest.current = controller;
      client
        .documentParameterChanged(name, changed, next, culture || undefined, controller.signal)
        .then((result) => {
          if (controller.signal.aborted) return;
          setValues(result.values);
          setInfo((current) => (current ? { ...current, parameters: result.parameters } : current));
        })
        .catch((error: unknown) => {
          if (!controller.signal.aborted) failed(error);
        });
    },
    [client, info, values, name, culture, failed],
  );

  // Etkileşim durumu (parametre değil): etkileşimli sıralama ve varsayılanın tersine çevrilmiş açılır gruplar.
  const [interaction, setInteraction] = useState<{ sort: string | null; toggled: string[] }>({ sort: null, toggled: [] });

  const run = useCallback((state?: { sort: string | null; toggled: string[] }, keepPosition = false, setupOverride?: ReportPageSetup | null) => {
    if (!name) return;
    runController.current?.abort();
    const controller = new AbortController();
    runController.current = controller;
    setRunning(true);
    setProgress(null);
    setError(null);
    const current = state ?? interaction;
    const parameters: ReportParameterValues = { ...values };
    if (current.sort) parameters.$sort = current.sort;
    if (current.toggled.length > 0) parameters.$expand = current.toggled;
    const setup = setupOverride === undefined ? pageSetup : setupOverride;
    if (setup) parameters.$page = JSON.stringify(setup);
    const runRequest = { parameters, culture: culture || null };
    // Aşamalı üretim (sunucu destekliyorsa): ilerleme ve İptal; desteklemiyorsa tek istek.
    const pages = client.documentPagesStream
      ? client.documentPagesStream(name, runRequest, (p) => {
          if (runController.current === controller) setProgress(p);
        }, controller.signal)
      : client.documentPages(name, runRequest, controller.signal);
    pages
      .then((result) => {
        setPrinted(result);
        if (!keepPosition) {
          setPage(0);
          scroller.current?.scrollTo({ top: 0 });
        }
      })
      .catch(failed)
      .finally(() => {
        if (runController.current === controller) {
          setRunning(false);
          setProgress(null);
        }
      });
  }, [client, name, values, culture, failed, interaction, pageSetup]);

  /** Üretimi bırak: istek kesilir, sunucu da sayfalamayı bırakır; önceki belge kalır. */
  const cancelRun = () => {
    runController.current?.abort();
    runController.current = null;
    setRunning(false);
    setProgress(null);
  };

  // Rapor değişince etkileşim sıfırlanır.
  useEffect(() => setInteraction({ sort: null, toggled: [] }), [name]);

  // Açılışta: zorunlu parametreler doluysa bir kez çalıştır.
  useEffect(() => {
    if ((!autoRun && !drillRun.current) || autoRan.current || !info || info.name !== name) return;
    if (missingParameters(info.parameters, values).length > 0) return;
    autoRan.current = true;
    drillRun.current = false;
    run();
  }, [autoRun, info, name, values, run]);

  useEffect(() => () => runController.current?.abort(), []);

  const loadOptions = useCallback(
    (parameter: string, current: ReportParameterValues) => client.documentParameterOptions(name, parameter, current),
    [client, name],
  );

  // ------------------------------------------------------------------ ölçek

  useLayoutEffect(() => {
    const element = scroller.current;
    if (!element || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(([entry]) => {
      setWidth(entry.contentRect.width);
      setViewHeight(entry.contentRect.height);
    });
    observer.observe(element);
    return () => observer.disconnect();
  }, []);

  const scale = useMemo(() => {
    if (typeof zoom === "number") return zoom;
    if (!printed || width <= 0) return 1;
    const byWidth = (width - 2 * GAP - (columns - 1) * GAP) / (columns * printed.pageWidth * PT_TO_PX);
    const byHeight = viewHeight > 0 ? (viewHeight - 2 * GAP) / (printed.pageHeight * PT_TO_PX) : byWidth;
    return Math.max(0.25, Math.min(3, zoom === "page" ? Math.min(byWidth, byHeight) : byWidth));
  }, [zoom, printed, width, viewHeight, columns]);

  const pageHeightPx = printed ? printed.pageHeight * PT_TO_PX * scale : 0;
  const pageCount = printed?.pages.length ?? 0;
  // Satır başı: iki sayfa düzeninde her satırda iki sayfa (sayfa i, satır i / sütun).
  const rowTop = (index: number) => Math.floor(index / columns) * (pageHeightPx + GAP);

  const onScroll = () => {
    const element = scroller.current;
    if (!element || pageHeightPx <= 0) return;
    const row = Math.floor((element.scrollTop + element.clientHeight / 3) / (pageHeightPx + GAP));
    setPage((current) => {
      const next = Math.max(0, Math.min(pageCount - 1, row * columns));
      // Aynı satırdaki sayfa seçiliyse korunur (iki sayfa düzeninde sağdaki sayfa).
      return Math.floor(current / columns) === row ? current : next;
    });
  };

  const goTo = (index: number) => {
    const target = Math.max(0, Math.min(pageCount - 1, index));
    setPage(target);
    scroller.current?.scrollTo({ top: rowTop(target), behavior: "smooth" });
  };

  // Bağlantılar: #çapa aynı belgede atlar, report: ayrıntı raporunu açar (dış adresler <a> ile kendiliğinden).
  const scrollToPoint = (index: number, y: number) => {
    const target = Math.max(0, Math.min(pageCount - 1, index));
    setPage(target);
    scroller.current?.scrollTo({ top: rowTop(target) + y * PT_TO_PX * scale, behavior: "smooth" });
  };

  const followLink = (link: string) => {
    if (!printed) return;
    if (link.startsWith("#")) {
      const anchor = link.slice(1);
      for (let i = 0; i < printed.pages.length; i++) {
        const hit = printed.pages[i].elements.find((e) => e.anchor === anchor);
        if (hit) return scrollToPoint(i, hit.y);
      }
      return;
    }
    if (link.startsWith("sort:") || link.startsWith("drill:")) {
      const payload = decodeURIComponent(link.slice(link.indexOf(":") + 1));
      const next = link.startsWith("sort:")
        ? { ...interaction, sort: payload }
        : {
            ...interaction,
            toggled: interaction.toggled.includes(payload) ? interaction.toggled.filter((k) => k !== payload) : [...interaction.toggled, payload],
          };
      setInteraction(next);
      run(next, true);
      return;
    }
    const drill = parseDrillLink(link);
    if (!drill) return;
    if (onDrillThrough?.(drill.report, drill.parameters) === true) return;
    setHistory((h) => [...h, { name, values, interaction }]);
    autoRan.current = false;
    drillRun.current = true;
    setPrinted(null);
    setValues(drill.parameters);
    setName(drill.report);
    onReportChangeRef.current?.(drill.report);
  };

  const zoomStep = (direction: 1 | -1) => {
    const current = scale;
    const next = direction > 0 ? ZOOMS.find((z) => z > current + 0.01) : [...ZOOMS].reverse().find((z) => z < current - 0.01);
    if (next) setZoom(next);
  };

  // Klavye: PageUp / PageDown / Home / End sayfalar arasında (iki sayfa düzeninde Sol / Sağ ok da); Ctrl + "+" / "-" / "0"
  // yakınlaştırma; Ctrl + F aramaya geçer.
  const onKeyDown = (e: KeyboardEvent<HTMLDivElement>) => {
    if (e.ctrlKey || e.metaKey) {
      if (e.key === "+" || e.key === "=") zoomStep(1);
      else if (e.key === "-") zoomStep(-1);
      else if (e.key === "0") setZoom(1);
      else if (e.key === "f" || e.key === "F") searchInput.current?.focus();
      else return;
      e.preventDefault();
      return;
    }
    const horizontal = columns > 1 && (scroller.current?.scrollWidth ?? 0) <= (scroller.current?.clientWidth ?? 0);
    if (e.key === "PageDown" || (horizontal && e.key === "ArrowRight")) goTo(page + 1);
    else if (e.key === "PageUp" || (horizontal && e.key === "ArrowLeft")) goTo(page - 1);
    else if (e.key === "Home") goTo(0);
    else if (e.key === "End") goTo(pageCount - 1);
    else return;
    e.preventDefault();
  };

  // Ctrl + tekerlek yakınlaştırır (tarayıcının sayfa yakınlaştırması yerine; pasif olmayan dinleyici gerekir).
  const zoomStepRef = useRef(zoomStep);
  zoomStepRef.current = zoomStep;
  useEffect(() => {
    const element = scroller.current;
    if (!element) return;
    const onWheel = (e: WheelEvent) => {
      if (!e.ctrlKey && !e.metaKey) return;
      e.preventDefault();
      zoomStepRef.current(e.deltaY < 0 ? 1 : -1);
    };
    element.addEventListener("wheel", onWheel, { passive: false });
    return () => element.removeEventListener("wheel", onWheel);
  }, []);

  // ------------------------------------------------------------------ arama

  const matcher = useMemo(() => createMatcher(query, culture, matchCase, wholeWord), [query, culture, matchCase, wholeWord]);
  const matchPages = useMemo(() => {
    if (!printed || !matcher) return [] as number[];
    return printed.pages.map((p, i) => (p.elements.some((e) => e.type === "text" && matcher(e)) ? i : -1)).filter((i) => i >= 0);
  }, [printed, matcher]);
  const matchCount = useMemo(
    () => (printed && matcher ? printed.pages.reduce((sum, p) => sum + p.elements.filter((e) => e.type === "text" && matcher(e)).length, 0) : 0),
    [printed, matcher],
  );

  const nextMatch = () => {
    if (matchPages.length === 0) return;
    goTo(matchPages.find((p) => p > page) ?? matchPages[0]);
  };

  const previousMatch = () => {
    if (matchPages.length === 0) return;
    goTo([...matchPages].reverse().find((p) => p < page) ?? matchPages[matchPages.length - 1]);
  };

  // ------------------------------------------------------------------ geri, sıfırla

  const back = () => {
    const previous = history[history.length - 1];
    if (!previous) return;
    setHistory((h) => h.slice(0, -1));
    autoRan.current = false;
    drillRun.current = true;
    setPrinted(null);
    setValues(previous.values);
    setName(previous.name);
    onReportChangeRef.current?.(previous.name);
  };

  const reset = () => {
    setValues(initialParameters ?? {});
    setInteraction({ sort: null, toggled: [] });
    setPageSetup(null);
    setSetupOpen(false);
    setQuery("");
    setPrinted(null);
    autoRan.current = false;
  };

  // ------------------------------------------------------------------ dışa aktarma

  const exportAs = async (format: ReportDocumentFormat, open = false) => {
    if (!name) return;
    setExporting(format);
    try {
      const parameters: ReportParameterValues = { ...values };
      if (interaction.sort) parameters.$sort = interaction.sort;
      if (interaction.toggled.length > 0) parameters.$expand = interaction.toggled;
      if (pageSetup) parameters.$page = JSON.stringify(pageSetup);
      const file = await client.exportDocument(name, {
        format,
        parameters,
        culture: culture || null,
        options: exportOptions,
        fields: Object.keys(fieldValues).length > 0 ? fieldValues : undefined,
      });
      if (open) {
        const url = URL.createObjectURL(file.blob);
        const opened = window.open(url, "_blank");
        if (!opened) downloadFile(file);
        setTimeout(() => URL.revokeObjectURL(url), 60_000);
      } else {
        downloadFile(file);
      }
    } catch (e) {
      failed(e);
    } finally {
      setExporting(null);
    }
  };

  const hasMap = (printed?.bookmarks?.length ?? 0) > 0;
  const panel = side === undefined ? (hasMap ? "map" : null) : side === "map" && !hasMap ? null : side;
  const mapVisible = panel === "map";

  // Küçük resimlerde geçerli sayfa görünür tutulur.
  useEffect(() => {
    if (panel !== "pages") return;
    thumbs.current?.querySelector<HTMLElement>('[aria-current="page"]')?.scrollIntoView?.({ block: "nearest" });
  }, [panel, page]);
  const formatLabel: Record<ReportDocumentFormat, string> = {
    Pdf: labels.pdf,
    Xlsx: labels.excel,
    Xls: labels.excel97,
    Csv: labels.csv,
    Html: labels.html,
    Docx: labels.word,
    Png: labels.png,
    Jpeg: labels.jpeg,
    Rtf: labels.rtf,
    Mht: labels.mht,
    Text: labels.text,
  };
  const languages = info?.languages ?? [];
  const missing = info ? missingParameters(info.parameters, values) : [];

  return (
    <div ref={root} className={["cr-viewer", theme !== "auto" && `cr-theme-${theme}`, fullScreen && "cr-viewer-full", className].filter(Boolean).join(" ")}>
      <div className="cr-toolbar cr-viewer-toolbar" role="toolbar" aria-label={labels.toolbar}>
        {!report && (
          <label className="cr-inline">
            <span className="cr-label">{labels.report}</span>
            <select
              className="cr-input"
              value={name}
              onChange={(e) => {
                setName(e.target.value);
                setPrinted(null);
                setValues({});
                autoRan.current = false;
                onReportChangeRef.current?.(e.target.value);
              }}
            >
              {!name && <option value="">{labels.chooseReport}</option>}
              {documents.map((d) => (
                <option key={d.name} value={d.name}>
                  {d.title || d.name}
                </option>
              ))}
            </select>
          </label>
        )}
        {languages.length > 1 && (
          <label className="cr-inline">
            <span className="cr-label">{labels.language}</span>
            <select className="cr-input" value={culture} onChange={(e) => setCulture(e.target.value)}>
              <option value="">{languages[0]}</option>
              {languages.slice(1).map((l) => (
                <option key={l} value={l}>
                  {l}
                </option>
              ))}
            </select>
          </label>
        )}

        <div className="cr-toolbar-group" hidden={hideToolbar.includes("navigation")}>
          <button type="button" className="cr-icon" title={labels.first} aria-label={labels.first} disabled={page <= 0} onClick={() => goTo(0)}>
            ⏮
          </button>
          <button type="button" className="cr-icon" title={labels.previous} aria-label={labels.previous} disabled={page <= 0} onClick={() => goTo(page - 1)}>
            ◀
          </button>
          <span className="cr-small cr-page-info">
            {labels.page}{" "}
            <input
              className="cr-input cr-page-input"
              type="number"
              min={1}
              max={Math.max(1, pageCount)}
              value={pageCount === 0 ? 0 : page + 1}
              onChange={(e) => goTo(Number(e.target.value) - 1)}
              aria-label={labels.page}
            />{" "}
            {labels.of} {pageCount}
          </span>
          <button type="button" className="cr-icon" title={labels.next} aria-label={labels.next} disabled={page >= pageCount - 1} onClick={() => goTo(page + 1)}>
            ▶
          </button>
          <button type="button" className="cr-icon" title={labels.last} aria-label={labels.last} disabled={page >= pageCount - 1} onClick={() => goTo(pageCount - 1)}>
            ⏭
          </button>
        </div>

        <div className="cr-toolbar-group" hidden={hideToolbar.includes("zoom")}>
          <button type="button" className="cr-icon" title={labels.zoomOut} aria-label={labels.zoomOut} onClick={() => zoomStep(-1)}>
            −
          </button>
          <select
            className="cr-input cr-zoom"
            aria-label={labels.zoom}
            value={typeof zoom === "number" ? String(zoom) : zoom}
            onChange={(e) => setZoom(e.target.value === "fit" || e.target.value === "page" ? e.target.value : Number(e.target.value))}
          >
            {typeof zoom !== "number" && <option value={zoom}>{Math.round(scale * 100)}%</option>}
            {ZOOMS.map((z) => (
              <option key={z} value={String(z)}>
                {Math.round(z * 100)}%
              </option>
            ))}
            {typeof zoom === "number" && !ZOOMS.includes(zoom) && <option value={String(zoom)}>{Math.round(zoom * 100)}%</option>}
          </select>
          <button type="button" className="cr-icon" title={labels.zoomIn} aria-label={labels.zoomIn} onClick={() => zoomStep(1)}>
            +
          </button>
          <button type="button" className={"cr-button" + (zoom === "fit" ? " cr-primary" : "")} onClick={() => setZoom("fit")}>
            {labels.fitWidth}
          </button>
          <button type="button" className={"cr-button" + (zoom === "page" ? " cr-primary" : "")} onClick={() => setZoom("page")}>
            {labels.fitPage}
          </button>
          <button type="button" className="cr-button" onClick={() => setZoom(1)}>
            {labels.actualSize}
          </button>
          <button
            type="button"
            className={"cr-button" + (columns === 2 ? " cr-primary" : "")}
            aria-pressed={columns === 2}
            title={columns === 2 ? labels.singlePage : labels.facingPages}
            onClick={() => {
              setColumns(columns === 2 ? 1 : 2);
              requestAnimationFrame(() => scroller.current?.scrollTo({ top: Math.floor(page / (columns === 2 ? 1 : 2)) * (pageHeightPx + GAP) }));
            }}
          >
            {labels.facingPages}
          </button>
        </div>

        <div className="cr-toolbar-group" hidden={hideToolbar.includes("search")}>
          <input
            className="cr-input cr-search"
            type="search"
            ref={searchInput}
            aria-label={labels.search}
            placeholder={labels.search}
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={(e) => e.key === "Enter" && (e.shiftKey ? previousMatch() : nextMatch())}
          />
          <button type="button" className="cr-icon" title={labels.previousMatch} aria-label={labels.previousMatch} disabled={matchPages.length === 0} onClick={previousMatch}>
            ↑
          </button>
          <button type="button" className="cr-icon" title={labels.nextMatch} aria-label={labels.nextMatch} disabled={matchPages.length === 0} onClick={nextMatch}>
            ↓
          </button>
          <label className="cr-inline cr-small" title={labels.matchCase}>
            <input type="checkbox" checked={matchCase} onChange={(e) => setMatchCase(e.target.checked)} /> Aa
          </label>
          <label className="cr-inline cr-small" title={labels.wholeWord}>
            <input type="checkbox" checked={wholeWord} onChange={(e) => setWholeWord(e.target.checked)} /> ab|
          </label>
          {matcher && <span className="cr-small cr-muted">{labels.matches(matchCount)}</span>}
        </div>

        <div className="cr-toolbar-group" hidden={hideToolbar.includes("panels")}>
          {history.length > 0 && (
            <button type="button" className="cr-button" onClick={back} title={labels.back}>
              ← {labels.back}
            </button>
          )}
          {hasMap && (
            <button type="button" className={"cr-button" + (mapVisible ? " cr-primary" : "")} aria-pressed={mapVisible} onClick={() => setSide(mapVisible ? null : "map")}>
              {labels.documentMap}
            </button>
          )}
          <button
            type="button"
            className={"cr-button" + (panel === "pages" ? " cr-primary" : "")}
            aria-pressed={panel === "pages"}
            disabled={pageCount === 0}
            onClick={() => setSide(panel === "pages" ? null : "pages")}
          >
            {labels.thumbnails}
          </button>
          <button
            type="button"
            className={"cr-button" + (pageSetup ? " cr-primary" : "")}
            aria-expanded={setupOpen}
            disabled={!printed}
            onClick={() => {
              setSetupDraft(pageSetup ?? {});
              setSetupOpen(!setupOpen);
            }}
          >
            {labels.pageSetup}
          </button>
          <button type="button" className="cr-button" onClick={reset} disabled={running}>
            {labels.reset}
          </button>
        </div>

        <div className="cr-toolbar-group cr-push" hidden={hideToolbar.includes("export")}>
          {formats.map((format) => (
            <button key={format} type="button" className="cr-button" disabled={!printed || exporting !== null} onClick={() => exportAs(format)}>
              {formatLabel[format]}
            </button>
          ))}
          <button type="button" className="cr-button" disabled={!printed || exporting !== null} onClick={() => exportAs("Pdf", true)}>
            {labels.print}
          </button>
          <button type="button" className={"cr-icon" + (optionsOpen ? " cr-primary" : "")} title={labels.exportOptions} aria-label={labels.exportOptions} aria-expanded={optionsOpen} onClick={() => setOptionsOpen(!optionsOpen)}>
            ⚙
          </button>
          {allowEmail && client.emailDocument && (
            <button type="button" className={"cr-button" + (emailOpen ? " cr-primary" : "")} disabled={!printed} aria-expanded={emailOpen} onClick={() => setEmailOpen(!emailOpen)}>
              {labels.email}
            </button>
          )}
        </div>

        <div className="cr-toolbar-group">
          {hasFields && (
            <button type="button" className={"cr-icon" + (highlightFields ? " cr-primary" : "")} title={labels.highlightFields} aria-label={labels.highlightFields} aria-pressed={highlightFields} onClick={() => setHighlightFields(!highlightFields)}>
              ✎
            </button>
          )}
          <button type="button" className={"cr-icon" + (marginLines ? " cr-primary" : "")} title={labels.marginLines} aria-label={labels.marginLines} aria-pressed={marginLines} onClick={() => setMarginLines(!marginLines)}>
            ⬚
          </button>
          <button type="button" className={"cr-icon" + (fullScreen ? " cr-primary" : "")} title={labels.fullScreen} aria-label={labels.fullScreen} aria-pressed={fullScreen} onClick={toggleFullScreen}>
            ⛶
          </button>
          {toolbarExtra}
        </div>
      </div>

      {emailOpen && (
        <form
          className="cr-viewer-params"
          aria-label={labels.email}
          onSubmit={(e) => {
            e.preventDefault();
            void sendEmail();
          }}
        >
          <label className="cr-param">
            <span className="cr-label">{labels.emailTo}</span>
            <input className="cr-input" type="text" inputMode="email" placeholder="ad@ornek.com; ..." value={email.to} onChange={(e) => setEmail({ ...email, to: e.target.value })} required />
          </label>
          <label className="cr-param">
            <span className="cr-label">{labels.emailSubject}</span>
            <input className="cr-input" value={email.subject} onChange={(e) => setEmail({ ...email, subject: e.target.value })} />
          </label>
          <label className="cr-param cr-param-narrow">
            <span className="cr-label">{labels.emailFormat}</span>
            <select className="cr-input" value={email.format} onChange={(e) => setEmail({ ...email, format: e.target.value as ReportDocumentFormat })}>
              {formats.map((f) => (
                <option key={f} value={f}>
                  {formatLabel[f]}
                </option>
              ))}
            </select>
          </label>
          <div className="cr-actions">
            <button type="submit" className="cr-button cr-primary" disabled={sending || email.to.trim().length === 0}>
              {labels.emailSend}
            </button>
          </div>
        </form>
      )}

      {optionsOpen && (
        <div className="cr-viewer-params cr-export-options" role="group" aria-label={labels.exportOptions}>
          <label className="cr-param">
            <span className="cr-label">{labels.pageRange}</span>
            <input
              className="cr-input"
              placeholder="1,3-5"
              value={exportOptions.pageRange ?? ""}
              onChange={(e) => setExportOptions({ ...exportOptions, pageRange: e.target.value || null })}
            />
          </label>
          <label className="cr-param">
            <span className="cr-label">{labels.pdfPassword}</span>
            <input
              className="cr-input"
              type="password"
              autoComplete="new-password"
              value={exportOptions.pdf?.userPassword ?? ""}
              onChange={(e) => setExportOptions({ ...exportOptions, pdf: { ...exportOptions.pdf, userPassword: e.target.value || null } })}
            />
          </label>
          <div className="cr-param">
            <span className="cr-label">PDF</span>
            {(
              [
                ["allowPrint", labels.allowPrint, true],
                ["allowCopy", labels.allowCopy, true],
                ["pdfA", labels.pdfA, false],
                ["tagged", labels.pdfTagged, false],
              ] as const
            ).map(([key, text, fallback]) => (
              <label key={key} className="cr-inline cr-small">
                <input
                  type="checkbox"
                  checked={exportOptions.pdf?.[key] ?? fallback}
                  onChange={(e) => setExportOptions({ ...exportOptions, pdf: { ...exportOptions.pdf, [key]: e.target.checked } })}
                />{" "}
                {text}
              </label>
            ))}
          </div>
          <div className="cr-param">
            <span className="cr-label">Excel</span>
            {(
              [
                ["sheetPerPage", labels.sheetPerPage, false],
                ["showGridLines", labels.gridLines, true],
              ] as const
            ).map(([key, text, fallback]) => (
              <label key={key} className="cr-inline cr-small">
                <input
                  type="checkbox"
                  checked={exportOptions.xlsx?.[key] ?? fallback}
                  onChange={(e) => setExportOptions({ ...exportOptions, xlsx: { ...exportOptions.xlsx, [key]: e.target.checked } })}
                />{" "}
                {text}
              </label>
            ))}
          </div>
          {imageFormats && (
            <div className="cr-param">
              <span className="cr-label">{labels.image}</span>
              <label className="cr-inline cr-small">
                {labels.resolution}{" "}
                <input
                  className="cr-input cr-input-small"
                  type="number"
                  min={36}
                  max={600}
                  step={1}
                  placeholder="96"
                  value={exportOptions.image?.resolution ?? ""}
                  onChange={(e) => setExportOptions({ ...exportOptions, image: { ...exportOptions.image, resolution: e.target.value ? Number(e.target.value) : null } })}
                />
              </label>
              {(
                [
                  ["singleFile", labels.singleImage],
                  ["transparent", labels.transparent],
                ] as const
              ).map(([key, text]) => (
                <label key={key} className="cr-inline cr-small">
                  <input
                    type="checkbox"
                    checked={exportOptions.image?.[key] ?? false}
                    onChange={(e) => setExportOptions({ ...exportOptions, image: { ...exportOptions.image, [key]: e.target.checked } })}
                  />{" "}
                  {text}
                </label>
              ))}
            </div>
          )}
          <label className="cr-param cr-param-narrow">
            <span className="cr-label">{labels.csvSeparator}</span>
            <input
              className="cr-input"
              maxLength={2}
              placeholder=";"
              value={exportOptions.csv?.separator ?? ""}
              onChange={(e) => setExportOptions({ ...exportOptions, csv: { ...exportOptions.csv, separator: e.target.value || null } })}
            />
          </label>
          <div className="cr-actions">
            <button type="button" className="cr-button" onClick={() => setExportOptions({})}>
              {labels.reset}
            </button>
          </div>
        </div>
      )}

      {setupOpen && (
        <form
          className="cr-viewer-params cr-page-setup"
          aria-label={labels.pageSetup}
          onSubmit={(e) => {
            e.preventDefault();
            const clean = Object.fromEntries(Object.entries(setupDraft).filter(([, v]) => v !== null && v !== undefined && v !== "")) as ReportPageSetup;
            const next = Object.keys(clean).length > 0 ? clean : null;
            setPageSetup(next);
            setSetupOpen(false);
            run(undefined, false, next);
          }}
        >
          <label className="cr-param">
            <span className="cr-label">{labels.paper}</span>
            <select className="cr-input" value={setupDraft.size ?? ""} onChange={(e) => setSetupDraft({ ...setupDraft, size: (e.target.value || null) as ReportPageSetup["size"] })}>
              <option value="">{labels.asDesigned}</option>
              {(["A4", "A3", "A5", "Letter", "Legal"] as const).map((s) => (
                <option key={s} value={s}>
                  {s}
                </option>
              ))}
            </select>
          </label>
          <label className="cr-param">
            <span className="cr-label">{labels.orientation}</span>
            <select
              className="cr-input"
              value={setupDraft.orientation ?? ""}
              onChange={(e) => setSetupDraft({ ...setupDraft, orientation: (e.target.value || null) as ReportPageSetup["orientation"] })}
            >
              <option value="">{labels.asDesigned}</option>
              <option value="Portrait">{labels.portrait}</option>
              <option value="Landscape">{labels.landscape}</option>
            </select>
          </label>
          {(["marginLeft", "marginTop", "marginRight", "marginBottom"] as const).map((key) => (
            <label key={key} className="cr-param cr-param-narrow">
              <span className="cr-label">{labels.margin[key]}</span>
              <input
                className="cr-input"
                type="number"
                min={0}
                max={100}
                step={1}
                placeholder="mm"
                value={setupDraft[key] ?? ""}
                onChange={(e) => setSetupDraft({ ...setupDraft, [key]: e.target.value === "" ? null : Number(e.target.value) })}
              />
            </label>
          ))}
          <div className="cr-actions">
            <button
              type="button"
              className="cr-button"
              onClick={() => {
                setSetupDraft({});
                setPageSetup(null);
                setSetupOpen(false);
                run(undefined, false, null);
              }}
            >
              {labels.asDesigned}
            </button>
            <button type="submit" className="cr-button cr-primary" disabled={running}>
              {labels.apply}
            </button>
          </div>
        </form>
      )}

      {parametersPanel !== "hidden" && info && info.parameters.some((p) => !p.hidden) && (
        <div className="cr-viewer-params">
          <ParameterForm parameters={info.parameters} values={values} onChange={changeValues} loadOptions={loadOptions} labels={overrides} disabled={running} />
          <button type="button" className="cr-button cr-primary" disabled={running || missing.length > 0 || !name} onClick={() => run()}>
            {running ? labels.running : labels.run}
          </button>
        </div>
      )}
      {info && !info.parameters.some((p) => !p.hidden) && !printed && !running && (
        <div className="cr-viewer-params">
          <button type="button" className="cr-button cr-primary" disabled={!name} onClick={() => run()}>
            {labels.run}
          </button>
        </div>
      )}

      {error && (
        <div className="cr-alert" role="alert">
          {error}
        </div>
      )}

      <div className="cr-viewer-body">
      {mapVisible && printed && (
        <nav className="cr-doc-map" aria-label={labels.documentMap}>
          <BookmarkList bookmarks={printed.bookmarks ?? []} onSelect={(b) => scrollToPoint(b.page - 1, b.y)} />
        </nav>
      )}
      {panel === "pages" && printed && printed.pages.length > 0 && (
        <nav className="cr-doc-map cr-doc-thumbs" aria-label={labels.thumbnails} ref={thumbs}>
          {printed.pages.map((p, i) => {
            const thumbScale = THUMB_WIDTH / (printed.pageWidth * PT_TO_PX);
            return (
              <button
                key={p.number}
                type="button"
                className="cr-doc-thumb"
                aria-current={i === page ? "page" : undefined}
                aria-label={labels.pageNumber(p.number, pageCount)}
                onClick={() => goTo(i)}
              >
                <PageView page={p} width={printed.pageWidth} height={printed.pageHeight} scale={thumbScale} render={Math.abs(i - page) <= 12} matcher={null} gap={0} />
                <span className="cr-small">{p.number}</span>
              </button>
            );
          })}
        </nav>
      )}
      <div
        className="cr-viewer-pages"
        ref={scroller}
        onScroll={onScroll}
        onKeyDown={onKeyDown}
        tabIndex={0}
        role="document"
        aria-label={labels.pages}
        aria-busy={running}
      >
        {!printed && !running && <div className="cr-muted cr-viewer-empty">{labels.empty}</div>}
        {running && (
          <div className="cr-viewer-progress" role="status" aria-live="polite">
            <span>
              {progress ? labels.creating(progress.pages, progress.total > 0 ? Math.round((progress.done / progress.total) * 100) : 0) : labels.running}
            </span>
            {progress && (
              <progress max={Math.max(1, progress.total)} value={progress.done} aria-label={labels.running} />
            )}
            <button type="button" className="cr-button" onClick={cancelRun}>
              {labels.cancel}
            </button>
          </div>
        )}
        {printed && printed.pages.length === 0 && <div className="cr-muted cr-viewer-empty">{labels.noPages}</div>}
        {printed && printed.pages.length > 0 && (
          <div className="cr-doc-grid" style={{ gridTemplateColumns: `repeat(${columns}, max-content)`, columnGap: GAP }}>
            {printed.pages.map((p, i) => (
              <PageView
                key={p.number}
                page={p}
                width={printed.pageWidth}
                height={printed.pageHeight}
                scale={scale}
                render={Math.abs(Math.floor(i / columns) - Math.floor(page / columns)) <= 2}
                matcher={matcher}
                onLink={followLink}
                label={labels.pageNumber(p.number, pageCount)}
                rtl={printed.rightToLeft}
                margins={marginLines ? printed.margins : null}
                fields={hasFields ? fieldEditing : undefined}
              />
            ))}
          </div>
        )}
      </div>
      </div>
      <div className="cr-sr-only" aria-live="polite">
        {printed && pageCount > 0 ? labels.pageNumber(page + 1, pageCount) : ""}
      </div>
      {printed && <div className="cr-status cr-small cr-muted">{labels.rows(printed.rowCount)}</div>}
    </div>
  );
}

/** Arama: büyük/küçük harf (kültüre göre) ve tam sözcük seçenekleriyle eşleştirici; sorgu boşsa null. */
function createMatcher(query: string, culture: string, matchCase: boolean, wholeWord: boolean): ((element: PrintedTextElement) => boolean) | null {
  const text = query.trim();
  if (text.length === 0) return null;
  const locale = culture || undefined;
  const fold = (value: string) => (matchCase ? value : value.toLocaleLowerCase(locale));
  const needle = fold(text);
  const escaped = needle.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
  const word = wholeWord ? new RegExp(`(^|[^\\p{L}\\p{N}_])${escaped}(?=$|[^\\p{L}\\p{N}_])`, "u") : null;
  return (element) => element.lines.some((line) => (word ? word.test(fold(line)) : fold(line).includes(needle)));
}

/** Belge haritası: iç içe yer imleri; tıklanınca sayfadaki yerine gider. */
function BookmarkList({ bookmarks, onSelect }: { bookmarks: PrintedBookmark[]; onSelect: (bookmark: PrintedBookmark) => void }) {
  if (bookmarks.length === 0) return null;
  return (
    <ul>
      {bookmarks.map((b, i) => (
        <li key={i}>
          <button type="button" className="cr-doc-map-item" onClick={() => onSelect(b)}>
            {b.text}
          </button>
          <BookmarkList bookmarks={b.children ?? []} onSelect={onSelect} />
        </li>
      ))}
    </ul>
  );
}

/** Bir sayfa: yalnızca görünen sayfanın çevresindekiler çizilir (büyük belgelerde hızlı kaydırma). */
function PageView({
  page,
  width,
  height,
  scale,
  render,
  matcher,
  onLink,
  label,
  gap = GAP,
  rtl,
  margins,
  fields,
}: {
  page: PrintedPage;
  width: number;
  height: number;
  scale: number;
  render: boolean;
  matcher: ((element: PrintedTextElement) => boolean) | null;
  /** Yoksa bağlantılar çizilmez (küçük resim). */
  onLink?: (link: string) => void;
  /** Ekran okuyucu için sayfa adı; yoksa sayfa süs sayılır. */
  label?: string;
  gap?: number;
  /** Sağdan sola belge: metin yönü (konumlar zaten aynalı). */
  rtl?: boolean;
  /** Kenar çizgileri (pt; DevExpress'teki ShowPreviewMarginLines). */
  margins?: { left: number; top: number; right: number; bottom: number } | null;
  /** Düzenlenebilir alanlar: değerler, değişiklik, vurgu. */
  fields?: FieldEditing;
}) {
  const outer: CSSProperties = { width: width * PT_TO_PX * scale, height: height * PT_TO_PX * scale, marginBottom: gap };
  const inner: CSSProperties = { width: `${width}pt`, height: `${height}pt`, transform: `scale(${scale})`, transformOrigin: "0 0" };
  return (
    <div
      className="cr-doc-page"
      style={outer}
      data-page={page.number}
      role={label ? "region" : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
    >
      {render && (
        <div className="cr-doc-sheet" style={inner} dir={rtl ? "rtl" : undefined}>
          {page.elements.map((element, i) =>
            fields && element.fieldPart ? null : (
              <Element
                key={i}
                element={fields && element.field && element.type === "text" ? { ...element, lines: [] } : element}
                highlight={matcher !== null && element.type === "text" && matcher(element)}
              />
            ),
          )}
          {fields && page.elements.map((element, i) => (element.field ? <FieldInput key={`f${i}`} element={element} editing={fields} /> : null))}
          {onLink && page.elements.map((element, i) => (element.link ? <Link key={`l${i}`} element={element} onLink={onLink} /> : null))}
          {margins && (
            <div
              className="cr-doc-margins"
              aria-hidden
              style={{ left: `${margins.left}pt`, top: `${margins.top}pt`, width: `${width - margins.left - margins.right}pt`, height: `${height - margins.top - margins.bottom}pt` }}
            />
          )}
        </div>
      )}
    </div>
  );
}

/** Düzenlenebilir alanların durumu (DocumentViewer → PageView). */
interface FieldEditing {
  values: Record<string, string | boolean>;
  onChange: (field: PrintedField, value: string | boolean) => void;
  highlight: boolean;
}

/** Alan girdisi: metin alanı (çok satırlıda textarea) ya da onay kutusu; öğenin kutusunda. */
function FieldInput({ element, editing }: { element: PrintedElement; editing: FieldEditing }) {
  const field = element.field!;
  const style: CSSProperties = { left: `${element.x}pt`, top: `${element.y}pt`, width: `${element.width}pt`, height: `${element.height}pt` };
  const className = "cr-doc-field" + (editing.highlight ? " cr-doc-field-highlight" : "");
  if (field.kind === "CheckBox") {
    const checked = (editing.values[field.name] as boolean | undefined) ?? field.checked ?? false;
    return (
      <input
        type="checkbox"
        className={className}
        style={style}
        checked={checked}
        disabled={field.readOnly}
        aria-label={element.alt ?? field.name}
        onChange={(e) => editing.onChange(field, e.target.checked)}
      />
    );
  }
  const text = element.type === "text" ? element : null;
  const value = (editing.values[field.name] as string | undefined) ?? field.value ?? "";
  const textStyle: CSSProperties = {
    ...style,
    fontSize: text ? `${text.fontSize}pt` : undefined,
    lineHeight: text ? `${text.lineHeight}pt` : undefined,
    padding: text ? `${text.padding}pt` : undefined,
    fontWeight: text?.bold ? "bold" : undefined,
    fontStyle: text?.italic ? "italic" : undefined,
    textAlign: text?.align === "Center" ? "center" : text?.align === "Right" ? "right" : "left",
    color: color(text?.color),
  };
  const multiline = (text?.lines.length ?? 1) > 1 || value.includes("\n");
  return multiline ? (
    <textarea className={className} style={textStyle} value={value} readOnly={field.readOnly} aria-label={element.alt ?? field.name} onChange={(e) => editing.onChange(field, e.target.value)} />
  ) : (
    <input type="text" className={className} style={textStyle} value={value} readOnly={field.readOnly} aria-label={element.alt ?? field.name} onChange={(e) => editing.onChange(field, e.target.value)} />
  );
}

/** Bağlantı alanı: öğenin üstünde saydam kutu. Dış adres yeni sekmede, diğerleri görüntüleyicide. */
function Link({ element, onLink }: { element: PrintedElement; onLink: (link: string) => void }) {
  const link = element.link!;
  const style: CSSProperties = { left: `${element.x}pt`, top: `${element.y}pt`, width: `${element.width}pt`, height: `${element.height}pt` };
  const inner = link.startsWith("#") || link.startsWith("report:") || link.startsWith("sort:") || link.startsWith("drill:");
  if (!inner && !/^(https?:|mailto:|tel:|ftp:|[^:]*$)/i.test(link)) return null;
  return inner ? (
    <button type="button" className="cr-doc-link" style={style} aria-label={link} onClick={() => onLink(link)} />
  ) : (
    <a className="cr-doc-link" style={style} href={link} target="_blank" rel="noopener noreferrer" aria-label={link} />
  );
}

/** CSS kenarlık biçimi (DashDot CSS'te yok: noktalı). */
const cssDash = (dash: PrintedLineDash | undefined) => (dash === "Dash" ? "dashed" : dash === "Dot" || dash === "DashDot" ? "dotted" : "solid");

/** SVG kesik çizgi deseni (PDF'teki gibi kalınlıkla orantılı). */
function svgDash(dash: PrintedLineDash | undefined, width: number): string | undefined {
  const w = Math.max(0.5, width);
  if (dash === "Dash") return `${w * 3} ${w * 2}`;
  if (dash === "Dot") return `${w} ${w * 1.5}`;
  if (dash === "DashDot") return `${w * 3} ${w * 1.5} ${w} ${w * 1.5}`;
  return undefined;
}

const color = (value: string | null | undefined) => (value && /^#[0-9a-fA-F]{6}$/.test(value) ? value : undefined);

function Element({ element, highlight }: { element: PrintedElement; highlight: boolean }) {
  const box: CSSProperties = { left: `${element.x}pt`, top: `${element.y}pt`, width: `${element.width}pt`, height: `${element.height}pt` };
  switch (element.type) {
    case "text": {
      const border = `${element.borderWidth}pt ${cssDash(element.borderDash)} ${color(element.borderColor) ?? "#000"}`;
      const style: CSSProperties = {
        ...box,
        fontFamily: element.fontFamily ? `"${element.fontFamily}", Helvetica, Arial, sans-serif` : undefined,
        fontSize: `${element.fontSize}pt`,
        lineHeight: `${element.lineHeight}pt`,
        padding: `${element.padding}pt`,
        color: color(element.color),
        background: color(element.background),
        fontWeight: element.bold ? "bold" : undefined,
        fontStyle: element.italic ? "italic" : undefined,
        textAlign: element.align === "Center" ? "center" : element.align === "Right" ? "right" : "left",
        display: element.verticalAlign === "Top" ? undefined : "flex",
        flexDirection: element.verticalAlign === "Top" ? undefined : "column",
        justifyContent: element.verticalAlign === "Middle" ? "center" : element.verticalAlign === "Bottom" ? "flex-end" : undefined,
        borderTop: element.borderWidth > 0 && element.borderTop ? border : undefined,
        borderRight: element.borderWidth > 0 && element.borderRight ? border : undefined,
        borderBottom: element.borderWidth > 0 && element.borderBottom ? border : undefined,
        borderLeft: element.borderWidth > 0 && element.borderLeft ? border : undefined,
        textDecoration: [element.underline ? "underline" : "", element.strikeout ? "line-through" : ""].filter(Boolean).join(" ") || undefined,
      };
      const text = element.lines.join("\n");
      const angle = element.angle ?? 0;
      if (angle === 90 || angle === 180 || angle === 270) {
        // Dış kutu yerinde (arka plan, kenarlık); iç kutu döndürülmüş boyutta.
        const sideways = angle !== 180;
        const frame: CSSProperties = {
          ...box,
          background: style.background,
          borderTop: style.borderTop,
          borderRight: style.borderRight,
          borderBottom: style.borderBottom,
          borderLeft: style.borderLeft,
        };
        const transform =
          angle === 90
            ? `translate(0, ${element.height}pt) rotate(-90deg)`
            : angle === 180
              ? `translate(${element.width}pt, ${element.height}pt) rotate(180deg)`
              : `translate(${element.width}pt, 0) rotate(90deg)`;
        const inner: CSSProperties = {
          ...style,
          left: 0,
          top: 0,
          width: `${sideways ? element.height : element.width}pt`,
          height: `${sideways ? element.width : element.height}pt`,
          background: undefined,
          borderTop: undefined,
          borderRight: undefined,
          borderBottom: undefined,
          borderLeft: undefined,
          transformOrigin: "0 0",
          transform,
        };
        return (
          <div className="cr-doc-shape" style={frame}>
            <div className={"cr-doc-text" + (highlight ? " cr-doc-match" : "")} style={inner}>
              {element.verticalAlign === "Top" ? text : <span>{text}</span>}
            </div>
          </div>
        );
      }
      const turned: CSSProperties = angle !== 0 ? { ...style, transform: `rotate(${-angle}deg)`, transformOrigin: "50% 50%" } : style;
      return (
        <div className={"cr-doc-text" + (highlight ? " cr-doc-match" : "")} style={turned}>
          {element.verticalAlign === "Top" ? text : <span>{text}</span>}
        </div>
      );
    }
    case "line": {
      const length = Math.sqrt(element.width * element.width + element.height * element.height);
      const angle = (Math.atan2(element.height, element.width) * 180) / Math.PI;
      return (
        <div
          className="cr-doc-shape"
          style={{
            left: `${element.x}pt`,
            top: `${element.y}pt`,
            width: `${length}pt`,
            height: 0,
            borderTop: `${element.thickness}pt ${cssDash(element.dash)} ${color(element.color) ?? "#000"}`,
            transformOrigin: "0 0",
            transform: `rotate(${angle}deg)`,
          }}
        />
      );
    }
    case "rectangle":
      return (
        <div
          className="cr-doc-shape"
          style={{
            ...box,
            background: color(element.fill),
            border: element.borderWidth > 0 && color(element.borderColor) ? `${element.borderWidth}pt ${cssDash(element.dash)} ${color(element.borderColor)}` : undefined,
          }}
        />
      );
    case "image": {
      // Yalnızca bilinen görüntü tipleri (data: URI'ye başka içerik girmesin).
      if (!element.data || !/^image\/(png|jpeg|gif|bmp)$/.test(element.contentType)) return null;
      return (
        <div className="cr-doc-shape" style={{ ...box, overflow: "hidden" }}>
          <img
            alt={element.alt ?? ""}
            src={`data:${element.contentType};base64,${element.data}`}
            style={{
              position: "absolute",
              left: `${element.imageX}pt`,
              top: `${element.imageY}pt`,
              width: `${element.imageWidth}pt`,
              height: `${element.imageHeight}pt`,
            }}
          />
        </div>
      );
    }
    case "pdf":
      return (
        <div className="cr-doc-shape cr-doc-pdf" style={box}>
          <span>PDF {element.pageIndex + 1}</span>
        </div>
      );
    case "path": {
      if (element.points.length < 2) return null;
      const d = element.points.map((p, i) => `${i === 0 ? "M" : "L"}${p.x} ${p.y}`).join(" ") + (element.closed ? " Z" : "");
      return (
        <svg
          className="cr-doc-shape"
          style={{ left: `${element.x}pt`, top: `${element.y}pt`, overflow: "visible" }}
          width={`${element.width}pt`}
          height={`${element.height}pt`}
          viewBox={`0 0 ${element.width} ${element.height}`}
        >
          <path
            d={d}
            fill={color(element.fill) ?? "none"}
            stroke={element.stroke && element.strokeWidth > 0 ? color(element.stroke) : undefined}
            strokeWidth={element.strokeWidth}
            strokeDasharray={svgDash(element.dash, element.strokeWidth)}
            strokeLinejoin="round"
          />
        </svg>
      );
    }
  }
}
