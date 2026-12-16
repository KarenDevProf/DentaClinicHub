import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import {
  type DentalCatalog,
  type ToothCondition,
  type ToothRecord,
  useDentalCatalog,
  useDentalChart,
  useSaveTooth,
  useToothHistory,
} from '../../api/dentalChart';
import { formatDateTime, zonedTimeToUtc } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { useClinicalPermissions } from './permissions';

type Dentition = 'permanent' | 'primary' | 'mixed';
const range = (quadrant: number, count: number, reverse: boolean) => {
  const teeth = Array.from({ length: count }, (_, i) => quadrant * 10 + i + 1);
  return reverse ? teeth.reverse() : teeth;
};
// FDI as the dentist faces the patient: the patient's right on the left of the screen.
const rows = {
  upperPermanent: [...range(1, 8, true), ...range(2, 8, false)],
  upperPrimary: [...range(5, 5, true), ...range(6, 5, false)],
  lowerPrimary: [...range(8, 5, true), ...range(7, 5, false)],
  lowerPermanent: [...range(4, 8, true), ...range(3, 8, false)],
};
const isUpper = (tooth: number) => [1, 2, 5, 6].includes(Math.floor(tooth / 10));
const isPatientRight = (tooth: number) => [1, 4, 5, 8].includes(Math.floor(tooth / 10));

// Colour is only a hint: every state is also written as a symbol and in the tooth's accessible name.
const surfaceFill: Record<string, string> = { caries: '#dc2626', filling: '#2563eb', fracture: '#ea580c', other: '#64748b' };
const wholeStroke: Record<string, string> = {
  healthy: '#0f766e',
  missing: '#94a3b8',
  crown: '#a16207',
  implant: '#7c3aed',
  rootCanal: '#be185d',
  bridge: '#0369a1',
};

/** Where each surface is drawn on the 5-part tooth symbol. */
function regionOf(tooth: number, surface: string): 'top' | 'bottom' | 'left' | 'right' | 'center' {
  const vestibular = surface === 'buccal' || surface === 'labial';
  const oral = surface === 'lingual' || surface === 'palatal';
  if (vestibular) return isUpper(tooth) ? 'top' : 'bottom';
  if (oral) return isUpper(tooth) ? 'bottom' : 'top';
  if (surface === 'mesial') return isPatientRight(tooth) ? 'right' : 'left';
  if (surface === 'distal') return isPatientRight(tooth) ? 'left' : 'right';
  return 'center';
}

const regionPoints = {
  top: '0,0 40,0 28,12 12,12',
  bottom: '0,40 12,28 28,28 40,40',
  left: '0,0 12,12 12,28 0,40',
  right: '40,0 40,40 28,28 28,12',
  center: '12,12 28,12 28,28 12,28',
};

function ToothSymbol({ tooth, conditions }: { tooth: number; conditions: ToothCondition[] }) {
  const fills: Partial<Record<keyof typeof regionPoints, string>> = {};
  for (const c of conditions) for (const s of c.surfaces) fills[regionOf(tooth, s)] = surfaceFill[c.code] ?? '#64748b';
  const whole = conditions.find((c) => c.surfaces.length === 0 && wholeStroke[c.code]);
  const missing = conditions.some((c) => c.code === 'missing');
  return (
    <svg viewBox="-2 -2 44 44" className="h-9 w-9" aria-hidden="true">
      {(Object.keys(regionPoints) as (keyof typeof regionPoints)[]).map((r) => (
        <polygon key={r} points={regionPoints[r]} fill={fills[r] ?? '#ffffff'} stroke="#94a3b8" strokeWidth="1" />
      ))}
      {whole && <rect x="-1" y="-1" width="42" height="42" fill="none" stroke={wholeStroke[whole.code]} strokeWidth="3" />}
      {missing && <path d="M0 0 L40 40 M40 0 L0 40" stroke="#475569" strokeWidth="3" />}
    </svg>
  );
}

function useDescribe() {
  const { t } = useTranslation();
  return (conditions: ToothCondition[]) =>
    conditions.length === 0
      ? t('chart.noData')
      : conditions
          .map((c) => t(`chart.condition.${c.code}`) + (c.surfaces.length ? ` (${c.surfaces.map((s) => t(`chart.surface.${s}`)).join(', ')})` : ''))
          .join('; ');
}

/**
 * The SVG dental chart (task 4.3): FDI teeth as buttons, the state of each in words and symbols, a form for the chosen
 * tooth, its history, and the chart as of a date. Every rule (surfaces, combinations, versions) is checked by the server.
 */
export function DentalChart({ patientId, encounterId, editable }: { patientId: string; encounterId?: string; editable: boolean }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const [date, setDate] = useState('');
  const atUtc = date ? zonedTimeToUtc(date, '23:59', tenant.timeZoneId) : null;
  const catalog = useDentalCatalog(tenant.id);
  const chart = useDentalChart(tenant.id, patientId, atUtc);
  const [dentition, setDentition] = useState<Dentition | null>(null);
  const [selected, setSelected] = useState<number | null>(null);
  const describe = useDescribe();
  if (catalog.isPending || chart.isPending) return <Loading />;
  if (catalog.isError || chart.isError) return <ErrorState onRetry={() => void chart.refetch()} />;

  const byTooth = new Map(chart.data.teeth.map((r) => [Number(r.tooth), r]));
  const hasPrimary = chart.data.teeth.some((r) => Number(r.tooth) >= 50);
  const shown: Dentition = dentition ?? (hasPrimary ? 'mixed' : 'permanent');
  const visibleRows = [
    shown !== 'primary' && rows.upperPermanent,
    shown !== 'permanent' && rows.upperPrimary,
    shown !== 'permanent' && rows.lowerPrimary,
    shown !== 'primary' && rows.lowerPermanent,
  ].filter((r): r is number[] => r !== false);
  const symbol = (code: string) => t(`chart.symbol.${code}`);

  return (
    <section className="space-y-3" aria-label={t('chart.title')}>
      <div className="flex flex-wrap items-end gap-4">
        <fieldset className="flex gap-3 text-sm">
          <legend className="sr-only">{t('chart.dentition.label')}</legend>
          {(['permanent', 'mixed', 'primary'] as const).map((d) => (
            <label key={d} className="flex items-center gap-1">
              <input type="radio" name="dentition" checked={shown === d} onChange={() => setDentition(d)} />
              {t(`chart.dentition.${d}`)}
            </label>
          ))}
        </fieldset>
        <div className="w-48">
          <TextField label={t('chart.atDate')} name="chart-date" type="date" value={date} onChange={(v) => { setDate(v); setSelected(null); }} />
        </div>
        {date && <SecondaryButton onClick={() => setDate('')}>{t('chart.today')}</SecondaryButton>}
      </div>
      {date && <p className="text-sm text-amber-800" role="status">{t('chart.historicView')}</p>}
      <div className="overflow-x-auto rounded-lg bg-white p-3 ring-1 ring-slate-200" data-testid="dental-chart">
        {visibleRows.map((row, i) => (
          <div key={i} role="group" aria-label={t(`chart.row.${i < visibleRows.length / 2 ? 'upper' : 'lower'}`)}
            className={`flex justify-center gap-1 ${i === visibleRows.length / 2 ? 'mt-3 border-t border-dashed border-slate-300 pt-3' : 'mt-1'}`}>
            {row.map((tooth, j) => {
              const record = byTooth.get(tooth);
              const conditions = record?.conditions ?? [];
              return (
                <button
                  key={tooth}
                  type="button"
                  data-testid={`tooth-${tooth}`}
                  aria-pressed={selected === tooth}
                  aria-label={`${t('chart.tooth', { n: tooth })}: ${describe(conditions)}`}
                  onClick={() => setSelected(selected === tooth ? null : tooth)}
                  className={`flex w-11 flex-col items-center rounded p-0.5 text-xs focus:outline-none focus-visible:ring-2 focus-visible:ring-teal-600 ${selected === tooth ? 'bg-teal-50 ring-2 ring-teal-700' : 'hover:bg-slate-50'} ${j === row.length / 2 ? 'ml-3' : ''}`}
                >
                  <span className="font-medium">{tooth}</span>
                  <ToothSymbol tooth={tooth} conditions={conditions} />
                  <span className="h-4 text-[10px] leading-4 text-slate-700">{conditions.map((c) => symbol(c.code)).join(' ') || '·'}</span>
                </button>
              );
            })}
          </div>
        ))}
      </div>
      <p className="text-xs text-slate-500">
        {catalog.data.conditions.map((c) => `${symbol(c.code)} — ${t(`chart.condition.${c.code}`)}`).join(' · ')}. {t('chart.legendNote')}
      </p>
      {selected !== null && (
        <ToothPanel
          key={`${selected}-${byTooth.get(selected)?.version ?? 0}-${date}`}
          patientId={patientId}
          tooth={selected}
          record={byTooth.get(selected)}
          catalog={catalog.data}
          encounterId={encounterId}
          editable={editable && !date}
        />
      )}
    </section>
  );
}

function ToothPanel({ patientId, tooth, record, catalog, encounterId, editable }: {
  patientId: string; tooth: number; record: ToothRecord | undefined; catalog: DentalCatalog; encounterId: string | undefined; editable: boolean;
}) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canWriteMedical } = useClinicalPermissions();
  const describe = useDescribe();
  const save = useSaveTooth(tenant.id, patientId);
  const fieldError = useFieldError(save.error);
  const [showHistory, setShowHistory] = useState(false);
  const history = useToothHistory(tenant.id, patientId, tooth, showHistory);
  const surfaces = catalog.teeth.find((x) => Number(x.tooth) === tooth)?.surfaces ?? [];
  const [form, setForm] = useState<Record<string, string[]>>(() => Object.fromEntries((record?.conditions ?? []).map((c) => [c.code, c.surfaces])));
  const [note, setNote] = useState(record?.note ?? '');
  const [reason, setReason] = useState('');
  const canEdit = editable && canWriteMedical;
  const toggle = (code: string) => {
    setForm(code in form ? Object.fromEntries(Object.entries(form).filter(([k]) => k !== code)) : { ...form, [code]: [] });
  };
  const toggleSurface = (code: string, s: string) => {
    const current = form[code] ?? [];
    setForm({ ...form, [code]: current.includes(s) ? current.filter((x) => x !== s) : [...current, s] });
  };
  const generalError =
    save.error && !(save.error instanceof ApiError && save.error.field && ['note', 'reason'].includes(save.error.field))
      ? save.error instanceof ApiError && save.error.code === 'CONCURRENT_CHANGE'
        ? t('chart.conflict')
        : save.error instanceof ApiError && save.error.code
          ? t(`validation.${save.error.code}`, { defaultValue: t('common.saveFailed') })
          : t('common.saveFailed')
      : null;

  return (
    <div className="space-y-3 rounded-lg bg-white p-4 ring-1 ring-slate-200" data-testid="tooth-panel">
      <h3 className="font-medium">{t('chart.tooth', { n: tooth })}</h3>
      <p className="text-sm" data-testid="tooth-state">
        {record ? describe(record.conditions) : t('chart.noData')}
        {record && (
          <span className="block text-xs text-slate-500">
            {t('chart.recordedBy', { name: record.recordedBy ?? '—', date: formatDateTime(record.recordedAtUtc, i18n.language, tenant.timeZoneId) })}
            {record.note && ` · ${record.note}`}
          </span>
        )}
      </p>
      {canEdit && (
        <form
          className="space-y-3"
          aria-label={t('chart.edit', { n: tooth })}
          onSubmit={(e) => {
            e.preventDefault();
            save.mutate({
              tooth,
              body: {
                basedOnVersion: record?.version ?? 0,
                conditions: catalog.conditions.filter((c) => c.code in form).map((c) => ({ code: c.code, surfaces: c.onSurfaces ? (form[c.code] ?? []) : [] })),
                note: note.trim() || null,
                encounterId: encounterId ?? null,
                reason: reason.trim() || null,
              },
            });
          }}
        >
          <fieldset>
            <legend className="text-sm font-medium text-slate-700">{t('chart.conditions')}</legend>
            <div className="mt-1 space-y-1">
              {catalog.conditions.map((c) => (
                <div key={c.code} className="text-sm">
                  <label className="flex items-center gap-2">
                    <input type="checkbox" checked={c.code in form} onChange={() => toggle(c.code)} />
                    {t(`chart.condition.${c.code}`)} <span className="text-slate-500">({t(`chart.symbol.${c.code}`)})</span>
                  </label>
                  {c.onSurfaces && c.code in form && (
                    <fieldset className="ml-6 mt-1 flex flex-wrap gap-3" aria-label={t('chart.surfacesOf', { condition: t(`chart.condition.${c.code}`) })}>
                      {surfaces.map((s) => (
                        <label key={s} className="flex items-center gap-1 text-xs">
                          <input type="checkbox" checked={(form[c.code] ?? []).includes(s)} onChange={() => toggleSurface(c.code, s)} />
                          {t(`chart.surface.${s}`)}
                        </label>
                      ))}
                    </fieldset>
                  )}
                </div>
              ))}
            </div>
            <p className="mt-1 text-xs text-slate-500">{t('chart.surfacesHint')}</p>
          </fieldset>
          <div>
            <label htmlFor="field-tooth-note" className="block text-sm font-medium text-slate-700">{t('chart.note')}</label>
            <textarea id="field-tooth-note" value={note} maxLength={1000} rows={2} onChange={(e) => setNote(e.target.value)}
              className="mt-1 block w-full rounded-md border border-slate-300 px-3 py-2 text-sm" />
            {fieldError('note') && <p className="mt-1 text-sm text-red-700">{fieldError('note')}</p>}
          </div>
          {record && <TextField label={t('chart.reason')} name="tooth-reason" value={reason} onChange={setReason} hint={t('chart.reasonHint')} error={fieldError('reason')} />}
          {generalError && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{generalError}</p>}
          {save.isSuccess && <p role="status" className="text-sm text-teal-800">{t('chart.saved')}</p>}
          <PrimaryButton disabled={save.isPending}>{t('chart.save')}</PrimaryButton>
        </form>
      )}
      {record && (
        <div>
          <SecondaryButton onClick={() => setShowHistory(!showHistory)}>{showHistory ? t('chart.hideHistory') : t('chart.showHistory')}</SecondaryButton>
          {showHistory && history.data && (
            <ol className="mt-2 space-y-1 text-sm" data-testid="tooth-history">
              {history.data.map((h) => (
                <li key={String(h.version)} className="border-l-2 border-slate-200 pl-2">
                  <span className="text-xs text-slate-500">
                    {t('chart.version', { n: h.version })} · {t('chart.recordedBy', { name: h.recordedBy ?? '—', date: formatDateTime(h.recordedAtUtc, i18n.language, tenant.timeZoneId) })}
                    {h.encounterId && ` · ${t('chart.atVisit')}`}
                    {h.reason && ` · ${t('chart.reasonShort')}: ${h.reason}`}
                  </span>
                  <span className="block">{describe(h.conditions)}{h.note && ` · ${h.note}`}</span>
                </li>
              ))}
            </ol>
          )}
        </div>
      )}
    </div>
  );
}
