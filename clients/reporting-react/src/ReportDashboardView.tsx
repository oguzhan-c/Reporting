import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import type { ReportingClient } from "./client";
import { formatValue } from "./format";
import { missingParameters, ParameterForm } from "./ParameterForm";
import { PivotTable } from "./PivotTable";
import { ReportChart, type ReportChartType } from "./ReportChart";
import { cellValue, type ReportDashboardInfo, type ReportDashboardResult, type ReportParameterValues, type ReportWidgetResult } from "./types";
import { turkishViewerLabels, type DocumentViewerLabels } from "./viewer-labels";

export interface ReportDashboardViewProps {
  client: ReportingClient;
  /** Panelin adı; verilmezse kullanıcının görebildiği paneller listelenir. */
  dashboard?: string;
  initialParameters?: ReportParameterValues;
  /** Sayı/tarih biçimi için dil (ör. "tr-TR"). */
  locale?: string;
  currency?: string;
  labels?: Partial<DocumentViewerLabels>;
  onNotify?: (message: string, kind: "success" | "error") => void;
  className?: string;
}

const chartType: Record<string, ReportChartType> = { Bar: "bar", Line: "line", Pie: "pie" };

/** Gösterge paneli: ortak parametreler, 12 sütunluk ızgarada KPI, grafik ve tablo göstergeleri. */
export function ReportDashboardView({
  client,
  dashboard: fixed,
  initialParameters,
  locale,
  currency,
  labels: overrides,
  onNotify,
  className,
}: ReportDashboardViewProps) {
  const labels = useMemo(() => ({ ...turkishViewerLabels, ...overrides }), [overrides]);
  const [list, setList] = useState<ReportDashboardInfo[]>([]);
  const [name, setName] = useState(fixed ?? "");
  const [info, setInfo] = useState<ReportDashboardInfo | null>(null);
  const [values, setValues] = useState<ReportParameterValues>(initialParameters ?? {});
  const [result, setResult] = useState<ReportDashboardResult | null>(null);
  const [running, setRunning] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const controller = useRef<AbortController | null>(null);
  const autoRan = useRef(false);

  const onNotifyRef = useRef(onNotify);
  useEffect(() => {
    onNotifyRef.current = onNotify;
  });

  const failed = useCallback((e: unknown) => {
    if (e instanceof DOMException && e.name === "AbortError") return;
    const message = e instanceof Error ? e.message : String(e);
    if (onNotifyRef.current) onNotifyRef.current(message, "error");
    else setError(message);
  }, []);

  useEffect(() => {
    if (fixed) {
      setName(fixed);
      return;
    }
    const abort = new AbortController();
    client
      .dashboards(abort.signal)
      .then((dashboards) => {
        setList(dashboards);
        setName((current) => current || dashboards[0]?.name || "");
      })
      .catch(failed);
    return () => abort.abort();
  }, [client, fixed, failed]);

  useEffect(() => {
    if (!name) return;
    const abort = new AbortController();
    client.dashboard(name, abort.signal).then(setInfo).catch(failed);
    return () => abort.abort();
  }, [client, name, failed]);

  const run = useCallback(() => {
    if (!name) return;
    controller.current?.abort();
    const abort = new AbortController();
    controller.current = abort;
    setRunning(true);
    setError(null);
    client
      .runDashboard(name, values, abort.signal)
      .then(setResult)
      .catch(failed)
      .finally(() => {
        if (controller.current === abort) setRunning(false);
      });
  }, [client, name, values, failed]);

  useEffect(() => {
    if (autoRan.current || !info || info.name !== name) return;
    if (missingParameters(info.parameters, values).length > 0) return;
    autoRan.current = true;
    run();
  }, [info, name, values, run]);

  useEffect(() => () => controller.current?.abort(), []);

  const missing = info ? missingParameters(info.parameters, values) : [];

  return (
    <div className={["cr-viewer", "cr-dashboard", className].filter(Boolean).join(" ")}>
      <div className="cr-toolbar cr-viewer-toolbar">
        {!fixed && (
          <label className="cr-inline">
            <span className="cr-label">{labels.report}</span>
            <select
              className="cr-input"
              value={name}
              onChange={(e) => {
                setName(e.target.value);
                setResult(null);
                setValues({});
                autoRan.current = false;
              }}
            >
              {list.map((d) => (
                <option key={d.name} value={d.name}>
                  {d.title || d.name}
                </option>
              ))}
            </select>
          </label>
        )}
        {info?.title && <strong className="cr-dashboard-title">{info.title}</strong>}
        <div className="cr-toolbar-group cr-push">
          <button type="button" className="cr-button cr-primary" disabled={running || !name || missing.length > 0} onClick={run}>
            {running ? labels.running : labels.run}
          </button>
        </div>
      </div>

      {info && info.parameters.length > 0 && (
        <div className="cr-viewer-params">
          <ParameterForm parameters={info.parameters} values={values} onChange={setValues} labels={overrides} disabled={running} />
        </div>
      )}

      {error && (
        <div className="cr-alert" role="alert">
          {error}
        </div>
      )}

      <div className="cr-dashboard-grid" aria-busy={running}>
        {result?.widgets.map((widget) => (
          <Widget key={widget.name} widget={widget} locale={locale} currency={currency} />
        ))}
        {!result && !running && <div className="cr-muted cr-viewer-empty">{labels.empty}</div>}
      </div>
    </div>
  );
}

function Widget({ widget, locale, currency }: { widget: ReportWidgetResult; locale?: string; currency?: string }) {
  const style = { gridColumn: `span ${Math.min(12, Math.max(1, widget.width))}`, gridRow: `span ${Math.max(1, widget.height)}` };
  const result = widget.result;
  return (
    <section className={`cr-widget cr-widget-${widget.kind.toLowerCase()}`} style={style}>
      {widget.title && <h3 className="cr-widget-title">{widget.title}</h3>}
      {widget.error && <div className="cr-alert">{widget.error}</div>}
      {result && widget.kind === "Kpi" && <Kpi widget={widget} locale={locale} currency={currency} />}
      {result && widget.kind === "Chart" && (
        <ReportChart result={result} type={chartType[widget.chart] ?? "bar"} measure={widget.measure} locale={locale} currency={currency} height={220 * Math.max(1, widget.height)} />
      )}
      {result && widget.kind === "Table" && <PivotTable result={result} locale={locale} currency={currency} maxRows={200} />}
    </section>
  );
}

/** KPI: genel toplamın değeri (satır ve sütun genel toplamı; yoksa ilk hücre). */
function Kpi({ widget, locale, currency }: { widget: ReportWidgetResult; locale?: string; currency?: string }) {
  const result = widget.result!;
  const row = Math.max(0, result.rows.findIndex((r) => r.kind === "GrandTotal"));
  const column = Math.max(0, result.columns.findIndex((c) => c.kind === "GrandTotal"));
  const measure = result.measures[widget.measure] ?? result.measures[0];
  const value = cellValue(result, row, column, widget.measure);
  return (
    <div className="cr-kpi">
      <div className="cr-kpi-value">{formatValue(value, measure?.format ?? "N0", { locale, currency })}</div>
      {measure && <div className="cr-kpi-caption cr-muted">{measure.caption}</div>}
    </div>
  );
}
