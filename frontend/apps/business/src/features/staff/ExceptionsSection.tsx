import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { exceptionKinds, useScheduleExceptionActions, useScheduleExceptions } from '../../api/schedule';
import type { MemberDetails } from '../../api/staff';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';

const isoDate = (d: Date) => d.toISOString().slice(0, 10);
const input = 'rounded-md border border-slate-300 px-2 py-1 text-sm';

function AddForm({ member }: { member: MemberDetails }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { add } = useScheduleExceptionActions(tenant.id, member.membershipId);
  const [form, setForm] = useState({ kind: 'Vacation' as string, start: '', end: '', note: '' });
  const fieldError = useFieldError(add.error);
  const set = (patch: Partial<typeof form>) => {
    setForm((f) => ({ ...f, ...patch }));
    add.reset();
  };
  // External busy time carries no details (v2.1 §3.3).
  const noteAllowed = form.kind !== 'ExternalBusy';

  return (
    <form
      aria-label={t('timeOff.add')}
      className="space-y-2 border-t border-slate-100 pt-3"
      onSubmit={(e) => {
        e.preventDefault();
        add.mutate(
          { kind: form.kind, startLocal: `${form.start}:00`, endLocal: `${form.end}:00`, note: noteAllowed ? form.note || null : null },
          { onSuccess: () => setForm((f) => ({ ...f, start: '', end: '', note: '' })) },
        );
      }}
    >
      <div className="flex flex-wrap items-end gap-3">
        <label className="text-sm">
          <span className="block text-slate-700">{t('timeOff.kind')}</span>
          <select value={form.kind} onChange={(e) => set({ kind: e.target.value })} className={input}>
            {exceptionKinds.map((k) => (
              <option key={k} value={k}>
                {t(`timeOff.kinds.${k}`)}
              </option>
            ))}
          </select>
        </label>
        <label className="text-sm">
          <span className="block text-slate-700">{t('timeOff.start')}</span>
          <input type="datetime-local" required value={form.start} onChange={(e) => set({ start: e.target.value })} className={input} />
        </label>
        <label className="text-sm">
          <span className="block text-slate-700">{t('timeOff.end')}</span>
          <input type="datetime-local" required value={form.end} onChange={(e) => set({ end: e.target.value })} className={input} />
        </label>
        {noteAllowed && (
          <label className="text-sm">
            <span className="block text-slate-700">{t('timeOff.note')}</span>
            <input value={form.note} maxLength={200} onChange={(e) => set({ note: e.target.value })} className={input} />
          </label>
        )}
        <button type="submit" disabled={add.isPending} className="rounded-md bg-teal-700 px-3 py-1.5 text-sm font-medium text-white hover:bg-teal-800 disabled:opacity-60">
          {t('timeOff.add')}
        </button>
      </div>
      {!noteAllowed && <p className="text-xs text-slate-500">{t('timeOff.externalBusyHint')}</p>}
      {['start', 'end', 'note', 'kind'].map((f) => {
        const message = fieldError(f);
        return message ? (
          <p key={f} role="alert" className="text-sm text-red-700">
            {message}
          </p>
        ) : null;
      })}
      <FormError error={add.error} fields={['start', 'end', 'note', 'kind']} />
    </form>
  );
}

/** Vacations, sick leave, external busy time… from a month ago to a year ahead, in the clinic's time zone. */
export function ExceptionsSection({ member }: { member: MemberDetails }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const [range] = useState(() => {
    const now = new Date();
    return { from: isoDate(new Date(now.getTime() - 30 * 86_400_000)), to: isoDate(new Date(now.getTime() + 365 * 86_400_000)) };
  });
  const items = useScheduleExceptions(tenant.id, member.membershipId, range.from, range.to);
  const { remove } = useScheduleExceptionActions(tenant.id, member.membershipId);

  return (
    <section className="space-y-3 rounded-lg bg-white p-4 ring-1 ring-slate-200">
      <h2 className="font-semibold">{t('timeOff.title')}</h2>
      {items.isPending && <Loading />}
      {items.isError && <ErrorState onRetry={() => void items.refetch()} />}
      {items.data?.length === 0 && <p className="text-sm text-slate-500">{t('timeOff.empty')}</p>}
      {items.data && items.data.length > 0 && (
        <ul className="divide-y divide-slate-100">
          {items.data.map((e) => (
            <li key={e.id} data-testid="time-off" className="flex flex-wrap items-center gap-3 py-2 text-sm">
              <span className="w-40 font-medium">{t(`timeOff.kinds.${e.kind}`, { defaultValue: e.kind })}</span>
              <span>
                {formatDateTime(e.startAtUtc, i18n.language, e.timeZoneId)} – {formatDateTime(e.endAtUtc, i18n.language, e.timeZoneId)}
              </span>
              {e.note && <span className="text-slate-500">{e.note}</span>}
              {member.canEditTimeOff && (
                <button type="button" disabled={remove.isPending} onClick={() => remove.mutate(e.id)} className="ml-auto text-sm text-slate-600 hover:text-red-700">
                  {t('timeOff.remove')}
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
      <FormError error={remove.error} fields={[]} />
      {member.canEditTimeOff && <AddForm member={member} />}
    </section>
  );
}
