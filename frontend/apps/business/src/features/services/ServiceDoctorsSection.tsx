import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { type Service, useServiceActions } from '../../api/catalog';
import { useMembers } from '../../api/queries';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { useCanManageClinic } from '../clinic/permissions';

/** Which doctors provide the service, each with an optional own duration. The server accepts only doctors. */
export function ServiceDoctorsSection({ service }: { service: Service }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const members = useMembers(tenant.id);
  const { setDoctors } = useServiceActions(tenant.id, service.id);
  const [selected, setSelected] = useState(() => new Map(service.doctors.map((d) => [d.membershipId, d.durationMinutes == null ? '' : String(d.durationMinutes)])));
  const fieldError = useFieldError(setDoctors.error);

  // The member list needs Employees.Read; without it the section is not shown.
  if (!members.data) return null;
  const doctors = members.data.filter((m) => m.roles.includes('Doctor') && m.status !== 'Disabled');

  const update = (id: string, value: string | null) => {
    setSelected((s) => {
      const next = new Map(s);
      if (value === null) next.delete(id);
      else next.set(id, value);
      return next;
    });
    setDoctors.reset();
  };

  return (
    <section className="max-w-3xl space-y-3">
      <h2 className="font-semibold">{t('services.doctorsTitle')}</h2>
      {doctors.length === 0 && <p className="text-sm text-slate-500">{t('services.noDoctors')}</p>}
      <ul className="space-y-2">
        {doctors.map((d) => {
          const checked = selected.has(d.membershipId);
          return (
            <li key={d.membershipId} className="flex flex-wrap items-center gap-3 text-sm">
              <label className="flex w-64 items-center gap-2">
                <input type="checkbox" checked={checked} disabled={!canManage} onChange={(e) => update(d.membershipId, e.target.checked ? '' : null)} className="h-4 w-4 accent-teal-700" />
                {d.displayName}
              </label>
              {checked && (
                <label className="flex items-center gap-2 text-slate-600">
                  {t('services.ownDuration')}
                  <input
                    inputMode="numeric"
                    aria-label={t('services.ownDurationFor', { name: d.displayName })}
                    placeholder={String(service.durationMinutes)}
                    value={selected.get(d.membershipId) ?? ''}
                    readOnly={!canManage}
                    onChange={(e) => update(d.membershipId, e.target.value)}
                    className="w-20 rounded-md border border-slate-300 px-2 py-1"
                  />
                </label>
              )}
            </li>
          );
        })}
      </ul>
      {fieldError('doctors') && (
        <p role="alert" className="text-sm text-red-700">
          {fieldError('doctors')}
        </p>
      )}
      <FormError error={setDoctors.error} fields={['doctors']} />
      {canManage && doctors.length > 0 && (
        <div className="flex items-center gap-3">
          <button
            type="button"
            disabled={setDoctors.isPending}
            onClick={() => setDoctors.mutate([...selected].map(([membershipId, minutes]) => ({ membershipId, durationMinutes: minutes === '' ? null : Number(minutes) })))}
            className="rounded-md bg-teal-700 px-4 py-2 text-sm font-medium text-white hover:bg-teal-800 disabled:opacity-60"
          >
            {t('services.saveDoctors')}
          </button>
          {setDoctors.isSuccess && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
        </div>
      )}
    </section>
  );
}
