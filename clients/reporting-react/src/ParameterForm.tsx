import { useEffect, useMemo, useState } from "react";
import { reportDateRangePresets, type ReportParameter, type ReportParameterOption, type ReportParameterValue, type ReportParameterValues, type ReportScalar } from "./types";
import { turkishViewerLabels, type DocumentViewerLabels } from "./viewer-labels";

export interface ParameterFormProps {
  parameters: ReportParameter[];
  values: ReportParameterValues;
  onChange: (values: ReportParameterValues) => void;
  /** Kaynaktan seçenekli parametrelerin seçenekleri (kademeli: diğer değerlerle). */
  loadOptions?: (parameter: string, values: ReportParameterValues) => Promise<ReportParameterOption[]>;
  labels?: Partial<DocumentViewerLabels>;
  disabled?: boolean;
}

/** Değeri boş mu (zorunluluk denetimi). */
export function isEmptyValue(value: ReportParameterValue | undefined): boolean {
  return value === undefined || value === null || value === "" || (Array.isArray(value) && value.length === 0);
}

/** Zorunlu parametrelerden değeri olmayanlar (varsayılanı olanlar sunucuda dolar). */
export function missingParameters(parameters: ReportParameter[], values: ReportParameterValues): ReportParameter[] {
  return parameters.filter(
    (p) => !p.hidden && !p.allowNull && p.defaultValue === undefined && !p.defaultExpression && !p.defaultRange && isEmptyValue(values[p.name]),
  );
}

const key = (value: ReportScalar) => (value === null ? "" : String(value));

/** Parametre formu: türüne göre metin, sayı, tarih, evet/hayır; seçenekliler açılır liste (çok değerlide işaretli liste). */
export function ParameterForm({ parameters, values, onChange, loadOptions, labels: overrides, disabled }: ParameterFormProps) {
  const labels = useMemo(() => ({ ...turkishViewerLabels, ...overrides }), [overrides]);
  const [options, setOptions] = useState<Record<string, ReportParameterOption[]>>({});
  const visible = parameters.filter((p) => !p.hidden);

  // Kaynaktan seçenekler: değerler değişince yeniden (kademeli parametreler önceki seçime göre süzülür).
  const lookupKey = JSON.stringify(values);
  useEffect(() => {
    if (!loadOptions) return;
    const lookups = visible.filter((p) => p.lookup);
    if (lookups.length === 0) return;
    let cancelled = false;
    Promise.all(lookups.map((p) => loadOptions(p.name, values).then((list) => [p.name, list] as const).catch(() => [p.name, [] as ReportParameterOption[]] as const)))
      .then((entries) => {
        if (!cancelled) setOptions(Object.fromEntries(entries));
      });
    return () => {
      cancelled = true;
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [loadOptions, lookupKey, parameters]);

  const set = (name: string, value: ReportParameterValue | undefined) => {
    const next = { ...values };
    if (value === undefined) delete next[name];
    else next[name] = value;
    onChange(next);
  };

  if (visible.length === 0) return null;

  return (
    <div className="cr-params">
      {visible.map((parameter) => {
        const id = `cr-param-${parameter.name}`;
        const list = parameter.options && parameter.options.length > 0 ? parameter.options : options[parameter.name];
        const value = values[parameter.name];
        const required = !parameter.allowNull && parameter.defaultValue === undefined && !parameter.defaultExpression && !parameter.defaultRange;
        return (
          <div className="cr-param" key={parameter.name}>
            <label className="cr-label" htmlFor={id} title={parameter.description ?? undefined}>
              {parameter.caption || parameter.name}
              {required && <span className="cr-required" aria-label={labels.required}> *</span>}
            </label>
            {parameter.range ? (
              <RangeInput parameter={parameter} id={id} value={value} disabled={disabled} labels={labels} onChange={(v) => set(parameter.name, v)} />
            ) : list && list.length > 0 ? (
              parameter.multiValue ? (
                <div className="cr-param-list" id={id} role="group">
                  {list.length > 1 && (
                    <label className="cr-check cr-check-all">
                      <input
                        type="checkbox"
                        disabled={disabled}
                        checked={Array.isArray(value) && list.every((o) => value.some((v) => key(v) === key(o.value)))}
                        onChange={(e) => set(parameter.name, e.target.checked ? list.map((o) => o.value) : undefined)}
                      />
                      {labels.selectAll}
                    </label>
                  )}
                  {list.map((option) => {
                    const selected = Array.isArray(value) && value.some((v) => key(v) === key(option.value));
                    return (
                      <label className="cr-check" key={key(option.value)}>
                        <input
                          type="checkbox"
                          disabled={disabled}
                          checked={selected}
                          onChange={(e) => {
                            const current = Array.isArray(value) ? value : [];
                            const next = e.target.checked ? [...current, option.value] : current.filter((v) => key(v) !== key(option.value));
                            set(parameter.name, next.length === 0 ? undefined : next);
                          }}
                        />
                        {option.label ?? key(option.value)}
                      </label>
                    );
                  })}
                </div>
              ) : (
                <select
                  id={id}
                  className="cr-input"
                  disabled={disabled}
                  value={value === undefined || value === null || Array.isArray(value) ? "" : key(value)}
                  onChange={(e) => {
                    const option = list.find((o) => key(o.value) === e.target.value);
                    set(parameter.name, option ? option.value : undefined);
                  }}
                >
                  <option value="">{parameter.allowNull ? labels.any : ""}</option>
                  {list.map((option) => (
                    <option key={key(option.value)} value={key(option.value)}>
                      {option.label ?? key(option.value)}
                    </option>
                  ))}
                </select>
              )
            ) : (
              <Input parameter={parameter} id={id} value={value} disabled={disabled} labels={labels} onChange={(v) => set(parameter.name, v)} />
            )}
          </div>
        );
      })}
    </div>
  );
}

/**
 * Aralık: tarihte hazır aralık seçimi (Bu ay, Son 30 gün ...) ya da "Özel aralık" ile iki uç. Değer hazır aralığın adı
 * (sunucu bugüne göre çözer) ya da [başlangıç, bitiş].
 */
function RangeInput({
  parameter,
  id,
  value,
  disabled,
  labels,
  onChange,
}: {
  parameter: ReportParameter;
  id: string;
  value: ReportParameterValue | undefined;
  disabled?: boolean;
  labels: DocumentViewerLabels;
  onChange: (value: ReportParameterValue | undefined) => void;
}) {
  const isDate = parameter.type === "Date";
  const preset = typeof value === "string" ? value : value === undefined && isDate ? (parameter.defaultRange ?? "") : "";
  const [custom, setCustom] = useState(Array.isArray(value) || (!preset && !isDate));
  const ends: [string, string] = Array.isArray(value) && value.length === 2 ? [key(value[0]), key(value[1])] : ["", ""];
  const type = isDate ? "date" : "number";
  const parse = (text: string): ReportScalar => (isDate ? text : Number.isFinite(Number(text.replace(",", "."))) ? Number(text.replace(",", ".")) : text);

  const setEnd = (index: 0 | 1, text: string) => {
    const next: [string, string] = [...ends];
    next[index] = text;
    onChange(next[0] === "" && next[1] === "" ? undefined : [next[0] === "" ? null : parse(next[0]), next[1] === "" ? null : parse(next[1])]);
  };

  return (
    <div className="cr-range" id={id} role="group">
      {isDate && (
        <select
          className="cr-input"
          disabled={disabled}
          aria-label={parameter.caption || parameter.name}
          value={custom ? "__custom" : preset}
          onChange={(e) => {
            if (e.target.value === "__custom") {
              setCustom(true);
              onChange(undefined);
            } else {
              setCustom(false);
              onChange(e.target.value === "" ? undefined : e.target.value);
            }
          }}
        >
          {parameter.allowNull && <option value="">{labels.any}</option>}
          {reportDateRangePresets.map((name) => (
            <option key={name} value={name}>
              {labels.rangePresets[name] ?? name}
            </option>
          ))}
          <option value="__custom">{labels.rangeCustom}</option>
        </select>
      )}
      {custom && (
        <>
          <input
            className="cr-input"
            type={type}
            disabled={disabled}
            aria-label={labels.rangeFrom}
            placeholder={labels.rangeFrom}
            value={isDate ? ends[0].slice(0, 10) : ends[0]}
            onChange={(e) => setEnd(0, e.target.value)}
          />
          <span className="cr-muted">–</span>
          <input
            className="cr-input"
            type={type}
            disabled={disabled}
            aria-label={labels.rangeTo}
            placeholder={labels.rangeTo}
            value={isDate ? ends[1].slice(0, 10) : ends[1]}
            onChange={(e) => setEnd(1, e.target.value)}
          />
        </>
      )}
    </div>
  );
}

function Input({
  parameter,
  id,
  value,
  disabled,
  labels,
  onChange,
}: {
  parameter: ReportParameter;
  id: string;
  value: ReportParameterValue | undefined;
  disabled?: boolean;
  labels: DocumentViewerLabels;
  onChange: (value: ReportParameterValue | undefined) => void;
}) {
  if (parameter.type === "Boolean") {
    return (
      <select
        id={id}
        className="cr-input"
        disabled={disabled}
        value={value === true ? "true" : value === false ? "false" : ""}
        onChange={(e) => onChange(e.target.value === "" ? undefined : e.target.value === "true")}
      >
        <option value="">{parameter.allowNull ? labels.any : ""}</option>
        <option value="true">{labels.yes}</option>
        <option value="false">{labels.no}</option>
      </select>
    );
  }

  const parse = (text: string): ReportScalar => {
    if (parameter.type === "Number") {
      const number = Number(text.replace(",", "."));
      return Number.isFinite(number) ? number : text;
    }
    return text;
  };

  if (parameter.multiValue) {
    const text = Array.isArray(value) ? value.map((v) => key(v)).join(", ") : value === undefined || value === null ? "" : key(value);
    return (
      <input
        id={id}
        className="cr-input"
        disabled={disabled}
        placeholder={labels.multiHint}
        defaultValue={text}
        onBlur={(e) => {
          const parts = e.target.value.split(",").map((p) => p.trim()).filter((p) => p.length > 0);
          onChange(parts.length === 0 ? undefined : parts.map(parse));
        }}
      />
    );
  }

  const single = value === undefined || value === null || Array.isArray(value) ? "" : key(value);
  return (
    <input
      id={id}
      className="cr-input"
      disabled={disabled}
      type={parameter.type === "Date" ? "date" : parameter.type === "Number" ? "number" : "text"}
      step={parameter.type === "Number" ? (parameter.numberKind === "Integer" ? 1 : "any") : undefined}
      value={parameter.type === "Date" ? single.slice(0, 10) : single}
      onChange={(e) => onChange(e.target.value === "" ? undefined : parse(e.target.value))}
    />
  );
}
