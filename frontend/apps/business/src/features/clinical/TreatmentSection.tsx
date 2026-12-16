import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useServices } from '../../api/catalog';
import type { Encounter } from '../../api/encounters';
import { useChartChanges, useDiagnosisCodes, useTreatment, useTreatmentActions } from '../../api/treatment';
import { useTreatmentPlans } from '../../api/treatmentPlans';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { ReasonAction, SurfacePicker, ToothSelect } from './ClinicalFields';
import { useClinicalPermissions } from './permissions';
import { useDescribeTooth } from './toothText';

const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';

function useCodeLabel() {
  const { t } = useTranslation();
  return (code: string) => `${code} ${t(`diagnosis.code.${code.replace('.', '_')}`, { defaultValue: '' })}`.trim();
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
  const { canRecordProcedures, canVoidProcedures, canReadPlans } = useClinicalPermissions();
  const treatment = useTreatment(tenant.id, e.id);
  const services = useServices(tenant.id);
  const open = e.status === 'Open';
  // Items the server allows to complete now (approved plans of this patient), to do one of them at this visit.
  const plans = useTreatmentPlans(tenant.id, e.patientId, open && canReadPlans && canRecordProcedures);
  const planItems = (plans.data?.plans ?? []).flatMap((p) => p.items.filter((i) => i.allowedActions.includes('complete')).map((i) => ({ plan: p, item: i })));
  const { addProcedure, voidProcedure } = useTreatmentActions(tenant.id, e.id, e.patientId);
  const blank = { serviceId: '', tooth: '', surfaces: [] as string[], note: '', planItemId: '' };
  const [form, setForm] = useState(blank);
  const describeItem = (x: (typeof planItems)[number]) =>
    `${x.plan.title} · ${String(x.item.sequence)}. ${x.item.serviceName}${x.item.tooth != null ? ` · ${t('chart.tooth', { n: x.item.tooth })}` : ''}`;
  const list = treatment.data?.procedures ?? [];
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
            {p.treatmentPlanItemId && <span className="block text-xs text-slate-600">{t('treatment.planItemDone')}</span>}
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
              {
                serviceId: form.serviceId,
                tooth: form.tooth ? Number(form.tooth) : null,
                surfaces: form.surfaces,
                note: form.note.trim() || null,
                treatmentPlanItemId: form.planItemId || null,
              },
              {
                onSuccess: () => {
                  setForm(blank);
                  void plans.refetch();
                },
              },
            );
          }}
        >
          {planItems.length > 0 && (
            <div className="sm:col-span-2">
              <SelectField
                label={t('treatment.planItem')}
                name="procedure-plan-item"
                value={form.planItemId}
                onChange={(v) => {
                  const chosen = planItems.find((x) => x.item.id === v)?.item;
                  setForm(
                    chosen
                      ? { ...form, planItemId: v, serviceId: chosen.serviceId, tooth: chosen.tooth != null ? String(chosen.tooth) : '', surfaces: [...chosen.surfaces] }
                      : { ...form, planItemId: '' },
                  );
                }}
                disabled={false}
                error={undefined}
                options={[{ value: '', label: t('treatment.noPlanItem') }, ...planItems.map((x) => ({ value: x.item.id, label: describeItem(x) }))]}
              />
            </div>
          )}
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
          <SurfacePicker tooth={form.tooth} value={form.surfaces} onChange={(v) => setForm({ ...form, surfaces: v })} />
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
