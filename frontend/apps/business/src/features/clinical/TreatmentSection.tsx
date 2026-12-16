import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useServices } from '../../api/catalog';
import { useDentalCatalog } from '../../api/dentalChart';
import type { Encounter } from '../../api/encounters';
import { useChartChanges, useDiagnosisCodes, useTreatment, useTreatmentActions } from '../../api/treatment';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { useClinicalPermissions } from './permissions';
import { useDescribeTooth } from './toothText';

const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';

function useCodeLabel() {
  const { t } = useTranslation();
  return (code: string) => `${code} ${t(`diagnosis.code.${code.replace('.', '_')}`, { defaultValue: '' })}`.trim();
}

/** A small "withdraw with a reason" form: nothing is deleted, the reason is kept with the record. */
function ReasonAction({ label, confirm, pending, error, onSubmit }: {
  label: string; confirm: string; pending: boolean; error: unknown; onSubmit: (reason: string, done: () => void) => void;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState('');
  if (!open) return <SecondaryButton onClick={() => setOpen(true)}>{label}</SecondaryButton>;
  return (
    <form className="mt-2 flex flex-wrap items-end gap-2" onSubmit={(e) => { e.preventDefault(); onSubmit(reason, () => setOpen(false)); }}>
      <div className="w-72">
        <TextField label={t('treatment.reason')} name={`reason-${label}`} value={reason} onChange={setReason} required />
      </div>
      <PrimaryButton disabled={pending}>{confirm}</PrimaryButton>
      <SecondaryButton onClick={() => setOpen(false)}>{t('common.cancel')}</SecondaryButton>
      <FormError error={error} fields={[]} />
    </form>
  );
}

/** Diagnoses, done procedures and the visit's "before/after" on the chart (task 4.4). */
export function TreatmentSection({ e }: { e: Encounter }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const treatment = useTreatment(tenant.id, e.id);
  if (treatment.isPending) return <Loading />;
  if (treatment.isError) return <ErrorState onRetry={() => void treatment.refetch()} />;
  return (
    <>
      <section className={`${cardClass} space-y-3`} aria-label={t('treatment.diagnoses')}>
        <h3 className="font-medium">{t('treatment.diagnoses')}</h3>
        <Diagnoses e={e} />
      </section>
      <section className={`${cardClass} space-y-3`} aria-label={t('treatment.procedures')}>
        <h3 className="font-medium">{t('treatment.procedures')}</h3>
        <Procedures e={e} />
      </section>
      <ChartChanges e={e} />
    </>
  );
}

function ToothSelect({ value, onChange, name }: { value: string; onChange: (v: string) => void; name: string }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const catalog = useDentalCatalog(tenant.id);
  return (
    <SelectField
      label={t('treatment.tooth')}
      name={name}
      value={value}
      onChange={onChange}
      disabled={false}
      error={undefined}
      options={[{ value: '', label: t('treatment.noTooth') }, ...(catalog.data?.teeth ?? []).map((x) => ({ value: String(x.tooth), label: String(x.tooth) }))]}
    />
  );
}

function Diagnoses({ e }: { e: Encounter }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canWriteMedical, canFinalizeMedical } = useClinicalPermissions();
  const treatment = useTreatment(tenant.id, e.id);
  const codes = useDiagnosisCodes(tenant.id);
  const codeLabel = useCodeLabel();
  const { addDiagnosis, withdrawDiagnosis } = useTreatmentActions(tenant.id, e.id, e.patientId);
  const [form, setForm] = useState({ tooth: '', code: '', text: '' });
  const list = treatment.data?.diagnoses ?? [];
  return (
    <>
      {list.length === 0 && <p className="text-sm text-slate-500">{t('treatment.noDiagnoses')}</p>}
      <ul className="space-y-2" data-testid="diagnosis-list">
        {list.map((d) => (
          <li key={d.id} className={`text-sm ${d.withdrawnAtUtc ? 'text-slate-500' : ''}`}>
            <span className={d.withdrawnAtUtc ? 'line-through' : ''}>
              {d.tooth != null && `${t('chart.tooth', { n: d.tooth })} · `}
              {d.code && codeLabel(d.code)}
              {d.code && d.text && ' · '}
              {d.text}
            </span>
            {d.withdrawnAtUtc && <span className="block text-xs">{t('treatment.withdrawn', { name: d.withdrawnBy ?? '—', reason: d.withdrawnReason ?? '' })}</span>}
            {!d.withdrawnAtUtc && canFinalizeMedical && (
              <ReasonAction
                label={t('treatment.withdraw')}
                confirm={t('treatment.withdrawConfirm')}
                pending={withdrawDiagnosis.isPending}
                error={withdrawDiagnosis.error}
                onSubmit={(reason, done) => withdrawDiagnosis.mutate({ id: d.id, reason }, { onSuccess: done })}
              />
            )}
          </li>
        ))}
      </ul>
      {e.status === 'Open' && canWriteMedical && (
        <form
          className="grid gap-3 border-t border-slate-100 pt-3 sm:grid-cols-3"
          aria-label={t('treatment.addDiagnosis')}
          onSubmit={(ev) => {
            ev.preventDefault();
            addDiagnosis.mutate(
              { tooth: form.tooth ? Number(form.tooth) : null, code: form.code || null, text: form.text.trim() || null },
              { onSuccess: () => setForm({ tooth: form.tooth, code: '', text: '' }) },
            );
          }}
        >
          <ToothSelect name="diagnosis-tooth" value={form.tooth} onChange={(v) => setForm({ ...form, tooth: v })} />
          <SelectField
            label={t('treatment.code')}
            name="diagnosis-code"
            value={form.code}
            onChange={(v) => setForm({ ...form, code: v })}
            disabled={false}
            error={undefined}
            options={[{ value: '', label: '—' }, ...(codes.data ?? []).map((c) => ({ value: c, label: codeLabel(c) }))]}
          />
          <TextField label={t('treatment.text')} name="diagnosis-text" value={form.text} onChange={(v) => setForm({ ...form, text: v })} />
          <div className="sm:col-span-3">
            <FormError error={addDiagnosis.error} fields={[]} />
            <PrimaryButton disabled={addDiagnosis.isPending}>{t('treatment.addDiagnosis')}</PrimaryButton>
            <p className="mt-1 text-xs text-slate-500">{t('treatment.codesDraft')}</p>
          </div>
        </form>
      )}
    </>
  );
}

function Procedures({ e }: { e: Encounter }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canRecordProcedures, canVoidProcedures } = useClinicalPermissions();
  const treatment = useTreatment(tenant.id, e.id);
  const services = useServices(tenant.id);
  const catalog = useDentalCatalog(tenant.id);
  const { addProcedure, voidProcedure } = useTreatmentActions(tenant.id, e.id, e.patientId);
  const [form, setForm] = useState({ serviceId: '', tooth: '', surfaces: [] as string[], note: '' });
  const surfaces = catalog.data?.teeth.find((x) => String(x.tooth) === form.tooth)?.surfaces ?? [];
  const list = treatment.data?.procedures ?? [];
  const open = e.status === 'Open';
  return (
    <>
      {list.length === 0 && <p className="text-sm text-slate-500">{t('treatment.noProcedures')}</p>}
      <ul className="space-y-2" data-testid="procedure-list">
        {list.map((p) => (
          <li key={p.id} className={`text-sm ${p.voidedAtUtc ? 'text-slate-500' : ''}`}>
            <span className={p.voidedAtUtc ? 'line-through' : ''}>
              {p.serviceName}
              {p.tooth != null && ` · ${t('chart.tooth', { n: p.tooth })}`}
              {p.surfaces.length > 0 && ` (${p.surfaces.map((s) => t(`chart.surface.${s}`)).join(', ')})`}
              {` · ${p.doctorName}`}
            </span>
            {p.chartCondition && !p.voidedAtUtc && <span className="block text-xs text-teal-800">{t('treatment.chartUpdated', { condition: t(`chart.condition.${p.chartCondition}`) })}</span>}
            {p.voidedAtUtc && <span className="block text-xs">{t('treatment.voided', { reason: p.voidReason ?? '' })}</span>}
            {!p.voidedAtUtc && open && canVoidProcedures && (
              <ReasonAction
                label={t('treatment.void')}
                confirm={t('treatment.voidConfirm')}
                pending={voidProcedure.isPending}
                error={voidProcedure.error}
                onSubmit={(reason, done) => voidProcedure.mutate({ id: p.id, reason }, { onSuccess: done })}
              />
            )}
          </li>
        ))}
      </ul>
      {open && canRecordProcedures && (
        <form
          className="grid gap-3 border-t border-slate-100 pt-3 sm:grid-cols-2"
          aria-label={t('treatment.addProcedure')}
          onSubmit={(ev) => {
            ev.preventDefault();
            addProcedure.mutate(
              { serviceId: form.serviceId, tooth: form.tooth ? Number(form.tooth) : null, surfaces: form.surfaces, note: form.note.trim() || null },
              { onSuccess: () => setForm({ serviceId: '', tooth: '', surfaces: [], note: '' }) },
            );
          }}
        >
          <SelectField
            label={t('treatment.service')}
            name="procedure-service"
            value={form.serviceId}
            onChange={(v) => setForm({ ...form, serviceId: v })}
            disabled={false}
            error={undefined}
            options={[{ value: '', label: '—' }, ...(services.data ?? []).filter((s) => !s.isArchived).map((s) => ({ value: s.id, label: s.name }))]}
          />
          <ToothSelect name="procedure-tooth" value={form.tooth} onChange={(v) => setForm({ ...form, tooth: v, surfaces: [] })} />
          {surfaces.length > 0 && (
            <fieldset className="flex flex-wrap gap-3 sm:col-span-2" aria-label={t('treatment.surfaces')}>
              <legend className="text-sm font-medium text-slate-700">{t('treatment.surfaces')}</legend>
              {surfaces.map((s) => (
                <label key={s} className="flex items-center gap-1 text-xs">
                  <input
                    type="checkbox"
                    checked={form.surfaces.includes(s)}
                    onChange={() => setForm({ ...form, surfaces: form.surfaces.includes(s) ? form.surfaces.filter((x) => x !== s) : [...form.surfaces, s] })}
                  />
                  {t(`chart.surface.${s}`)}
                </label>
              ))}
            </fieldset>
          )}
          <div className="sm:col-span-2">
            <TextField label={t('treatment.note')} name="procedure-note" value={form.note} onChange={(v) => setForm({ ...form, note: v })} />
          </div>
          <div className="sm:col-span-2">
            <FormError error={addProcedure.error} fields={[]} />
            <PrimaryButton disabled={addProcedure.isPending || !form.serviceId}>{t('treatment.addProcedure')}</PrimaryButton>
          </div>
        </form>
      )}
    </>
  );
}

/** "Before/after" for the visit: each tooth it changed, in words. */
function ChartChanges({ e }: { e: Encounter }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const [open, setOpen] = useState(false);
  const changes = useChartChanges(tenant.id, e.id, open);
  const describe = useDescribeTooth();
  return (
    <section className={`${cardClass} space-y-2`} aria-label={t('treatment.beforeAfter')}>
      <SecondaryButton onClick={() => setOpen(!open)}>{open ? t('treatment.hideBeforeAfter') : t('treatment.beforeAfter')}</SecondaryButton>
      {open && changes.data && changes.data.length === 0 && <p className="text-sm text-slate-500">{t('treatment.noChanges')}</p>}
      {open && changes.data && changes.data.length > 0 && (
        <table className="w-full text-left text-sm" data-testid="chart-changes">
          <thead>
            <tr className="text-xs text-slate-500">
              <th className="py-1">{t('treatment.tooth')}</th>
              <th className="py-1">{t('treatment.before')}</th>
              <th className="py-1">{t('treatment.after')}</th>
            </tr>
          </thead>
          <tbody>
            {changes.data.map((c) => (
              <tr key={String(c.tooth)} className="border-t border-slate-100">
                <td className="py-1 font-medium">{String(c.tooth)}</td>
                <td className="py-1">{describe(c.before?.conditions ?? [])}</td>
                <td className="py-1">{describe(c.after.conditions)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
