import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useBranches } from '../../api/clinic';
import type { Patient } from '../../api/patients';
import {
  type TreatmentPlan,
  type TreatmentPlanItem,
  useTreatmentPlanActions,
  useTreatmentPlanOptions,
  useTreatmentPlans,
} from '../../api/treatmentPlans';
import { formatAmd, formatDateTime, zonedTimeToUtc } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { FreeSlotPicker } from '../appointments/FreeSlotPicker';
import { ReasonAction, SurfacePicker, ToothSelect } from './ClinicalFields';
import { useClinicalPermissions } from './permissions';

const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';

/**
 * Treatment plans of a patient (task 4.5): items with prices from the price list, approval, booking an item and its
 * history. Which step is possible comes from the server (allowedActions); the buttons are also hidden by permission.
 */
export function TreatmentPlansTab({ patient }: { patient: Patient }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canEditPlans } = useClinicalPermissions();
  const plans = useTreatmentPlans(tenant.id, patient.id);
  const { create } = useTreatmentPlanActions(tenant.id, patient.id);
  const [title, setTitle] = useState('');
  if (plans.isPending) return <Loading />;
  if (plans.isError) return <ErrorState onRetry={() => void plans.refetch()} />;
  return (
    <div className="max-w-5xl space-y-4">
      {canEditPlans && !patient.isArchived && (
        <form
          className="flex flex-wrap items-end gap-2"
          aria-label={t('plan.create')}
          onSubmit={(e) => {
            e.preventDefault();
            create.mutate({ title, branchId: null }, { onSuccess: () => setTitle('') });
          }}
        >
          <div className="w-80">
            <TextField label={t('plan.title')} name="plan-title" value={title} onChange={setTitle} required />
          </div>
          <PrimaryButton disabled={create.isPending}>{t('plan.create')}</PrimaryButton>
          <FormError error={create.error} fields={[]} />
        </form>
      )}
      {plans.data.plans.length === 0 && <p className="text-sm text-slate-500">{t('plan.none')}</p>}
      {plans.data.plans.map((p) => (
        <PlanCard key={p.id} plan={p} patientId={patient.id} />
      ))}
      <p className="text-xs text-slate-500">{t('plan.approvalHint')}</p>
    </div>
  );
}

function PlanCard({ plan, patientId }: { plan: TreatmentPlan; patientId: string }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canEditPlans, canApprovePlans } = useClinicalPermissions();
  const { step, reorder } = useTreatmentPlanActions(tenant.id, patientId);
  const [note, setNote] = useState('');
  const allowed = new Set(plan.allowedActions);
  const total = Number(plan.total);
  const canMove = canEditPlans && allowed.has('reorder');
  const move = (index: number, by: number) => {
    const ids = plan.items.map((i) => i.id);
    const [moved] = ids.splice(index, 1);
    if (moved === undefined) return;
    ids.splice(index + by, 0, moved);
    reorder.mutate({ planId: plan.id, itemIds: ids });
  };
  return (
    <section className={`${cardClass} space-y-3`} aria-label={plan.title} data-testid="treatment-plan">
      <div className="flex flex-wrap items-baseline justify-between gap-2">
        <h3 className="text-lg font-medium">{plan.title}</h3>
        <span className="rounded bg-slate-100 px-2 py-0.5 text-sm" data-testid="plan-status">
          {t(`plan.status.${plan.status}`)}
        </span>
      </div>
      <p className="text-sm text-slate-600">
        {t('plan.createdBy', { name: plan.createdBy ?? '—', date: formatDateTime(plan.createdAtUtc, i18n.language, tenant.timeZoneId) })}
        {plan.approvedAtUtc && ` · ${t('plan.approvedBy', { name: plan.approvedBy ?? '—', date: formatDateTime(plan.approvedAtUtc, i18n.language, tenant.timeZoneId) })}`}
        {plan.cancelReason && ` · ${t('plan.cancelledReason', { reason: plan.cancelReason })}`}
      </p>

      <div className="overflow-x-auto">
        <table className="w-full text-left text-sm" data-testid="plan-items">
          <thead>
            <tr className="text-xs text-slate-500">
              <th className="py-1 pr-2">#</th>
              <th className="py-1 pr-2">{t('plan.item.service')}</th>
              <th className="py-1 pr-2">{t('plan.item.doctor')}</th>
              <th className="py-1 pr-2 text-right">{t('plan.item.price')}</th>
              <th className="py-1 pr-2 text-right">{t('plan.item.discount')}</th>
              <th className="py-1 pr-2 text-right">{t('plan.item.total')}</th>
              <th className="py-1 pr-2">{t('plan.item.status')}</th>
            </tr>
          </thead>
          <tbody>
            {plan.items.map((item, index) => (
              <ItemRow
                key={item.id}
                plan={plan}
                item={item}
                patientId={patientId}
                onUp={canMove && index > 0 ? () => move(index, -1) : undefined}
                onDown={canMove && index < plan.items.length - 1 ? () => move(index, 1) : undefined}
              />
            ))}
          </tbody>
          <tfoot>
            <tr className="border-t border-slate-200 font-medium">
              <td className="py-2" colSpan={5}>
                {t('plan.total')}
              </td>
              <td className="py-2 pr-2 text-right" data-testid="plan-total">
                {formatAmd(total, i18n.language)}
              </td>
              <td className="py-2 text-xs text-slate-500">{t('plan.done', { amount: formatAmd(Number(plan.completedTotal), i18n.language) })}</td>
            </tr>
          </tfoot>
        </table>
      </div>
      {plan.items.length === 0 && <p className="text-sm text-slate-500">{t('plan.noItems')}</p>}

      {canEditPlans && allowed.has('addItem') && <AddItemForm plan={plan} patientId={patientId} />}

      <div className="flex flex-wrap items-end gap-2 border-t border-slate-100 pt-3">
        {canEditPlans && allowed.has('propose') && (
          <PrimaryButton type="button" disabled={step.isPending} onClick={() => step.mutate({ planId: plan.id, action: 'propose' })}>
            {t('plan.propose')}
          </PrimaryButton>
        )}
        {canEditPlans && allowed.has('returnToDraft') && (
          <SecondaryButton disabled={step.isPending} onClick={() => step.mutate({ planId: plan.id, action: 'returnToDraft' })}>
            {t('plan.returnToDraft')}
          </SecondaryButton>
        )}
        {canApprovePlans && allowed.has('approve') && (
          <form
            className="flex flex-wrap items-end gap-2"
            aria-label={t('plan.approve')}
            onSubmit={(e) => {
              e.preventDefault();
              step.mutate({ planId: plan.id, action: 'approve', note: note.trim() || undefined }, { onSuccess: () => setNote('') });
            }}
          >
            <div className="w-72">
              <TextField label={t('plan.approvalNote')} name={`approval-${plan.id}`} value={note} onChange={setNote} />
            </div>
            <PrimaryButton disabled={step.isPending}>{t('plan.approve')}</PrimaryButton>
          </form>
        )}
        {canApprovePlans && allowed.has('cancel') && (
          <ReasonAction
            label={t('plan.cancel')}
            confirm={t('plan.cancelConfirm')}
            pending={step.isPending}
            error={step.error}
            onSubmit={(reason, done) => step.mutate({ planId: plan.id, action: 'cancel', reason }, { onSuccess: done })}
          />
        )}
      </div>
      <FormError error={step.error ?? reorder.error} fields={[]} />
      <History plan={plan} />
    </section>
  );
}

function ItemRow({ plan, item, patientId, onUp, onDown }: {
  plan: TreatmentPlan; item: TreatmentPlanItem; patientId: string; onUp: (() => void) | undefined; onDown: (() => void) | undefined;
}) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canApprovePlans, canBookPlanItems } = useClinicalPermissions();
  const { cancelItem } = useTreatmentPlanActions(tenant.id, patientId);
  const [panel, setPanel] = useState<'price' | 'book' | null>(null);
  const actions = new Set(item.allowedActions);
  const cancelled = item.status === 'Cancelled';
  return (
    <>
      <tr className={`border-t border-slate-100 align-top ${cancelled ? 'text-slate-400' : ''}`} data-testid="plan-item">
        <td className="py-2 pr-2">
          {String(item.sequence)}
          {(onUp ?? onDown) && (
            <span className="ml-1 inline-flex gap-1">
              <button type="button" className="text-xs text-teal-700 disabled:text-slate-300" disabled={!onUp} onClick={onUp} aria-label={t('plan.moveUp')}>
                ▲
              </button>
              <button type="button" className="text-xs text-teal-700 disabled:text-slate-300" disabled={!onDown} onClick={onDown} aria-label={t('plan.moveDown')}>
                ▼
              </button>
            </span>
          )}
        </td>
        <td className="py-2 pr-2">
          <span className={cancelled ? 'line-through' : ''}>
            {item.serviceName}
            {item.tooth != null && ` · ${t('chart.tooth', { n: item.tooth })}`}
            {item.surfaces.length > 0 && ` (${item.surfaces.map((s) => t(`chart.surface.${s}`)).join(', ')})`}
          </span>
          {item.description && <span className="block text-xs text-slate-600">{item.description}</span>}
          {item.recallIntervalMonths != null && <span className="block text-xs text-slate-500">{t('plan.item.recallIn', { months: Number(item.recallIntervalMonths) })}</span>}
          {item.cancelReason && <span className="block text-xs">{t('plan.cancelledReason', { reason: item.cancelReason })}</span>}
        </td>
        <td className="py-2 pr-2">{item.doctorName ?? '—'}</td>
        <td className="py-2 pr-2 text-right">{formatAmd(Number(item.price), i18n.language)}</td>
        <td className="py-2 pr-2 text-right">{Number(item.discount) > 0 ? formatAmd(Number(item.discount), i18n.language) : '—'}</td>
        <td className="py-2 pr-2 text-right">{formatAmd(Number(item.total), i18n.language)}</td>
        <td className="py-2 pr-2">
          <span data-testid="item-status">{t(`plan.itemStatus.${item.status}`)}</span>
          {item.appointmentStartAtUtc && (
            <span className="block text-xs text-slate-600">
              {formatDateTime(item.appointmentStartAtUtc, i18n.language, tenant.timeZoneId)}
              {item.appointmentStatus && item.appointmentStatus !== 'Scheduled' && ` · ${t(`booking.status.${item.appointmentStatus}`)}`}
            </span>
          )}
          {item.encounterId && (
            <Link className="block text-xs text-teal-700 hover:underline" to={`/t/${tenant.id}/encounters/${item.encounterId}`}>
              {t('encounter.open')}
            </Link>
          )}
          <div className="mt-1 flex flex-wrap gap-1">
            {canBookPlanItems && actions.has('book') && (
              <SecondaryButton onClick={() => setPanel(panel === 'book' ? null : 'book')}>{t('plan.book')}</SecondaryButton>
            )}
            {canApprovePlans && actions.has('changePrice') && (
              <SecondaryButton onClick={() => setPanel(panel === 'price' ? null : 'price')}>{t('plan.changePrice')}</SecondaryButton>
            )}
            {canApprovePlans && actions.has('cancel') && (
              <ReasonAction
                label={t('plan.cancelItem')}
                confirm={t('plan.cancelConfirm')}
                pending={cancelItem.isPending}
                error={cancelItem.error}
                onSubmit={(reason, done) => cancelItem.mutate({ planId: plan.id, itemId: item.id, reason }, { onSuccess: done })}
              />
            )}
          </div>
        </td>
      </tr>
      {panel && (
        <tr>
          <td colSpan={7} className="pb-3">
            {panel === 'price' && <PriceForm plan={plan} item={item} patientId={patientId} onDone={() => setPanel(null)} />}
            {panel === 'book' && <BookForm plan={plan} item={item} patientId={patientId} onDone={() => setPanel(null)} />}
          </td>
        </tr>
      )}
    </>
  );
}

function PriceForm({ plan, item, patientId, onDone }: { plan: TreatmentPlan; item: TreatmentPlanItem; patientId: string; onDone: () => void }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { changePrice } = useTreatmentPlanActions(tenant.id, patientId);
  const [form, setForm] = useState({ price: String(item.price), discount: String(item.discount), reason: '' });
  const approved = !plan.allowedActions.includes('addItem');
  return (
    <form
      className="grid gap-2 rounded-md bg-slate-50 p-3 sm:grid-cols-4"
      aria-label={t('plan.changePrice')}
      onSubmit={(e) => {
        e.preventDefault();
        changePrice.mutate(
          { planId: plan.id, itemId: item.id, body: { price: Number(form.price), discount: Number(form.discount), reason: form.reason.trim() || null } },
          { onSuccess: onDone },
        );
      }}
    >
      <TextField label={t('plan.item.price')} name="plan-price" inputMode="numeric" value={form.price} onChange={(v) => setForm({ ...form, price: v })} />
      <TextField label={t('plan.item.discount')} name="plan-discount" inputMode="numeric" value={form.discount} onChange={(v) => setForm({ ...form, discount: v })} />
      <div className="sm:col-span-2">
        <TextField label={t('treatment.reason')} name="plan-price-reason" value={form.reason} onChange={(v) => setForm({ ...form, reason: v })} required={approved} />
      </div>
      <div className="flex gap-2 sm:col-span-4">
        <PrimaryButton disabled={changePrice.isPending}>{t('common.save')}</PrimaryButton>
        <SecondaryButton onClick={onDone}>{t('common.cancel')}</SecondaryButton>
      </div>
      <div className="sm:col-span-4">
        <FormError error={changePrice.error} fields={[]} />
      </div>
    </form>
  );
}

/** Books the item through the booking engine: the user picks one of the server's free times for the item's service. */
function BookForm({ plan, item, patientId, onDone }: { plan: TreatmentPlan; item: TreatmentPlanItem; patientId: string; onDone: () => void }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const branches = useBranches(tenant.id);
  const { book } = useTreatmentPlanActions(tenant.id, patientId);
  const active = (branches.data ?? []).filter((b) => !b.isArchived);
  const [branchId, setBranchId] = useState('');
  const key = useRef(crypto.randomUUID());
  const branch = active.find((b) => b.id === branchId) ?? active[0];
  if (!branch) return <Loading />;
  return (
    <div className="space-y-2 rounded-md bg-slate-50 p-3" aria-label={t('plan.book')} role="group">
      {active.length > 1 && (
        <SelectField
          label={t('booking.branch')}
          name="plan-book-branch"
          value={branch.id}
          onChange={setBranchId}
          disabled={false}
          error={undefined}
          options={active.map((b) => ({ value: b.id, label: b.name }))}
        />
      )}
      <FreeSlotPicker
        query={{ branchId: branch.id, serviceIds: [item.serviceId], ...(item.doctorId ? { doctorId: item.doctorId } : {}) }}
        zone={branch.timeZoneId}
        onPick={(slot) =>
          book.mutate(
            {
              planId: plan.id,
              itemId: item.id,
              idempotencyKey: key.current,
              body: { branchId: branch.id, doctorId: slot.doctorId, chairId: slot.chairId, startAtUtc: zonedTimeToUtc(slot.date, slot.time, branch.timeZoneId) },
            },
            {
              onSuccess: onDone,
              onError: () => {
                key.current = crypto.randomUUID();
              },
            },
          )
        }
      />
      <FormError error={book.error} fields={[]} />
      <SecondaryButton onClick={onDone}>{t('common.cancel')}</SecondaryButton>
    </div>
  );
}

function AddItemForm({ plan, patientId }: { plan: TreatmentPlan; patientId: string }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const options = useTreatmentPlanOptions(tenant.id, true);
  const { addItem } = useTreatmentPlanActions(tenant.id, patientId);
  const blank = { serviceId: '', tooth: '', surfaces: [] as string[], description: '', doctorId: '', discount: '', recall: '' };
  const [form, setForm] = useState(blank);
  const services = options.data?.services ?? [];
  const chosen = services.find((s) => s.serviceId === form.serviceId);
  return (
    <form
      className="grid gap-3 border-t border-slate-100 pt-3 sm:grid-cols-3"
      aria-label={t('plan.addItem')}
      onSubmit={(e) => {
        e.preventDefault();
        addItem.mutate(
          {
            planId: plan.id,
            body: {
              serviceId: form.serviceId,
              tooth: form.tooth ? Number(form.tooth) : null,
              surfaces: form.surfaces,
              description: form.description.trim() || null,
              doctorId: form.doctorId || null,
              discount: form.discount ? Number(form.discount) : null,
              recallIntervalMonths: form.recall ? Number(form.recall) : null,
            },
          },
          { onSuccess: () => setForm(blank) },
        );
      }}
    >
      <SelectField
        label={t('plan.item.service')}
        name="plan-item-service"
        value={form.serviceId}
        onChange={(v) => setForm({ ...form, serviceId: v })}
        disabled={false}
        error={undefined}
        options={[
          { value: '', label: '—' },
          ...services.map((s) => ({
            value: s.serviceId,
            label: s.price == null ? `${s.name} (${t('plan.noPrice')})` : `${s.name} · ${formatAmd(Number(s.price), i18n.language)}`,
          })),
        ]}
      />
      <ToothSelect name="plan-item-tooth" value={form.tooth} onChange={(v) => setForm({ ...form, tooth: v, surfaces: [] })} />
      <SelectField
        label={t('plan.item.doctor')}
        name="plan-item-doctor"
        value={form.doctorId}
        onChange={(v) => setForm({ ...form, doctorId: v })}
        disabled={false}
        error={undefined}
        options={[{ value: '', label: '—' }, ...(options.data?.doctors ?? []).map((d) => ({ value: d.doctorId, label: d.name }))]}
      />
      <SurfacePicker tooth={form.tooth} value={form.surfaces} onChange={(v) => setForm({ ...form, surfaces: v })} />
      <div className="sm:col-span-3">
        <TextField label={t('plan.item.description')} name="plan-item-description" value={form.description} onChange={(v) => setForm({ ...form, description: v })} />
      </div>
      <TextField label={t('plan.item.discount')} name="plan-item-discount" inputMode="numeric" value={form.discount} onChange={(v) => setForm({ ...form, discount: v })} />
      <TextField
        label={t('plan.item.recall')}
        name="plan-item-recall"
        inputMode="numeric"
        value={form.recall}
        onChange={(v) => setForm({ ...form, recall: v })}
        hint={chosen?.recallIntervalMonths != null ? t('plan.item.serviceRecall', { months: Number(chosen.recallIntervalMonths) }) : undefined}
      />
      <div className="sm:col-span-3">
        <FormError error={addItem.error} fields={[]} />
        <PrimaryButton disabled={addItem.isPending || !form.serviceId}>{t('plan.addItem')}</PrimaryButton>
      </div>
    </form>
  );
}

/** Approval, price changes, bookings and done items, newest last. */
function History({ plan }: { plan: TreatmentPlan }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const seq = new Map(plan.items.map((i) => [i.id, String(i.sequence)]));
  const amd = (v: number | string | null | undefined) => (v == null ? '—' : formatAmd(Number(v), i18n.language));
  return (
    <details className="text-sm">
      <summary className="cursor-pointer text-teal-700">{t('plan.history')}</summary>
      <ul className="mt-2 space-y-1" data-testid="plan-history">
        {plan.history.map((h) => (
          <li key={h.id}>
            <span className="text-slate-500">{formatDateTime(h.atUtc, i18n.language, tenant.timeZoneId)} · {h.userName ?? '—'} · </span>
            {t(`plan.action.${h.action}`, { n: h.itemId ? (seq.get(h.itemId) ?? '') : '' })}
            {h.action === 'approved' && ` · ${amd(h.newAmount)}`}
            {h.action === 'itemPriceChanged' && ` · ${amd(h.oldAmount)} − ${amd(h.oldDiscount)} → ${amd(h.newAmount)} − ${amd(h.newDiscount)}`}
            {h.reason && ` · ${h.reason}`}
          </li>
        ))}
      </ul>
    </details>
  );
}
