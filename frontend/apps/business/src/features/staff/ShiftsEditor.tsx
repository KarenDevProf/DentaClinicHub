import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useBranches } from '../../api/clinic';
import { type DoctorShift, useDoctorSchedule, useSaveDoctorSchedule } from '../../api/schedule';
import type { MemberDetails } from '../../api/staff';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { isoDays } from '../clinic/hours';

interface Row {
  branchId: string;
  start: string; // "HH:mm"
  end: string;
}

type Week = Record<number, Row[]>;

const toWeek = (shifts: readonly DoctorShift[]): Week => {
  const week: Week = Object.fromEntries(isoDays.map((d) => [d, [] as Row[]]));
  for (const s of shifts) week[Number(s.day)]?.push({ branchId: s.branchId, start: s.start.slice(0, 5), end: s.end.slice(0, 5) });
  return week;
};

const fromWeek = (week: Week): DoctorShift[] =>
  isoDays.flatMap((day) => (week[day] ?? []).map((r) => ({ branchId: r.branchId, day, start: `${r.start}:00`, end: `${r.end}:00` })));

const input = 'rounded border border-slate-300 px-2 py-1 text-sm';

function Editor({ member, shifts }: { member: MemberDetails; shifts: readonly DoctorShift[] }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const branches = useBranches(tenant.id);
  const save = useSaveDoctorSchedule(tenant.id, member.membershipId);
  const [week, setWeek] = useState(() => toWeek(shifts));
  const fieldError = useFieldError(save.error);
  const readOnly = !member.canEditProfile;

  // Only branches from the profile; the server checks the assignment again.
  const options = (branches.data ?? []).filter((b) => member.profile.branchIds.includes(b.id));
  const update = (day: number, rows: Row[]) => {
    setWeek((w) => ({ ...w, [day]: rows }));
    save.reset();
  };

  if (options.length === 0) {
    return <p className="text-sm text-slate-500">{t('schedule.noBranches')}</p>;
  }

  return (
    <form
      className="space-y-3"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(fromWeek(week));
      }}
    >
      <ul className="divide-y divide-slate-100">
        {isoDays.map((day) => {
          const rows = week[day] ?? [];
          const dayName = t(`weekday.${day}`);
          return (
            <li key={day} data-testid={`shift-day-${day}`} className="flex flex-wrap items-center gap-3 py-2">
              <span className="w-28 text-sm font-medium">{dayName}</span>
              {rows.length === 0 && <span className="text-sm text-slate-400">{t('schedule.dayOff')}</span>}
              {rows.map((r, i) => {
                const set = (patch: Partial<Row>) => update(day, rows.map((x, j) => (j === i ? { ...x, ...patch } : x)));
                return (
                  <span key={i} className="flex items-center gap-1">
                    {options.length > 1 && (
                      <select aria-label={t('schedule.branch', { day: dayName })} value={r.branchId} disabled={readOnly} onChange={(e) => set({ branchId: e.target.value })} className={input}>
                        {options.map((b) => (
                          <option key={b.id} value={b.id}>
                            {b.name}
                          </option>
                        ))}
                      </select>
                    )}
                    <input type="time" aria-label={t('schedule.from', { day: dayName })} value={r.start} readOnly={readOnly} required onChange={(e) => set({ start: e.target.value })} className={input} />
                    –
                    <input type="time" aria-label={t('schedule.to', { day: dayName })} value={r.end} readOnly={readOnly} required onChange={(e) => set({ end: e.target.value })} className={input} />
                    {!readOnly && (
                      <button type="button" aria-label={t('schedule.removePeriod')} onClick={() => update(day, rows.filter((_, j) => j !== i))} className="px-1 text-slate-500 hover:text-red-700">
                        ×
                      </button>
                    )}
                  </span>
                );
              })}
              {!readOnly && rows.length < 4 && (
                <button
                  type="button"
                  onClick={() => {
                    const first = options[0];
                    if (first) update(day, [...rows, { branchId: first.id, start: '09:00', end: '18:00' }]);
                  }}
                  className="text-sm text-teal-700 hover:underline"
                >
                  {t('schedule.addPeriod')}
                </button>
              )}
            </li>
          );
        })}
      </ul>
      {fieldError('shifts') && (
        <p role="alert" className="text-sm text-red-700">
          {fieldError('shifts')}
        </p>
      )}
      <FormError error={save.error} fields={['shifts']} />
      {!readOnly && (
        <div className="flex items-center gap-3">
          <PrimaryButton disabled={save.isPending}>{t('schedule.save')}</PrimaryButton>
          {save.isSuccess && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
        </div>
      )}
    </form>
  );
}

/** Weekly work periods of a doctor, in each branch's local time. */
export function ShiftsEditor({ member }: { member: MemberDetails }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const schedule = useDoctorSchedule(tenant.id, member.membershipId);

  return (
    <section className="space-y-3 rounded-lg bg-white p-4 ring-1 ring-slate-200">
      <h2 className="font-semibold">{t('schedule.title')}</h2>
      <p className="text-sm text-slate-500">{t('schedule.hint')}</p>
      {schedule.isPending && <Loading />}
      {schedule.isError && <ErrorState onRetry={() => void schedule.refetch()} />}
      {schedule.data && <Editor key={member.profile.branchIds.join()} member={member} shifts={schedule.data.shifts} />}
    </section>
  );
}
