import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useAddClosureDay, useBranches, useClosureDays, useDeleteClosureDay } from '../../api/clinic';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { useCanManageClinic } from './permissions';

const allBranches = '';

/** Holidays and other non-working days, for the whole clinic or one branch. */
export function ClosureDaysPage() {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const [year, setYear] = useState(() => new Date().getFullYear());
  const closures = useClosureDays(tenant.id, year);
  const branches = useBranches(tenant.id);
  const add = useAddClosureDay(tenant.id);
  const remove = useDeleteClosureDay(tenant.id);
  const [form, setForm] = useState({ date: '', name: '', branchId: allBranches });
  const fieldError = useFieldError(add.error);

  const branchName = (id: string | null | undefined) =>
    id ? (branches.data?.find((b) => b.id === id)?.name ?? '') : t('closures.allBranches');
  const formatDate = (date: string) => new Intl.DateTimeFormat(i18n.language, { dateStyle: 'full', timeZone: 'UTC' }).format(new Date(`${date}T00:00:00Z`));

  return (
    <div className="max-w-3xl space-y-6">
      {canManage && (
        <form
          className="grid items-end gap-3 rounded-lg bg-white p-4 ring-1 ring-slate-200 sm:grid-cols-[auto_1fr_auto_auto]"
          onSubmit={(e) => {
            e.preventDefault();
            add.mutate(
              { date: form.date, name: form.name, branchId: form.branchId || null },
              { onSuccess: () => setForm({ date: '', name: '', branchId: form.branchId }) },
            );
          }}
        >
          <TextField label={t('closures.date')} name="date" type="date" value={form.date} required onChange={(date) => setForm((f) => ({ ...f, date }))} error={fieldError('date')} />
          <TextField label={t('closures.name')} name="name" value={form.name} required onChange={(name) => setForm((f) => ({ ...f, name }))} error={fieldError('name')} />
          <div>
            <label htmlFor="field-branch" className="block text-sm font-medium text-slate-700">
              {t('closures.branch')}
            </label>
            <select
              id="field-branch"
              value={form.branchId}
              onChange={(e) => setForm((f) => ({ ...f, branchId: e.target.value }))}
              className="mt-1 rounded-md border border-slate-300 bg-white px-3 py-2 text-sm"
            >
              <option value={allBranches}>{t('closures.allBranches')}</option>
              {branches.data
                ?.filter((b) => !b.isArchived)
                .map((b) => (
                  <option key={b.id} value={b.id}>
                    {b.name}
                  </option>
                ))}
            </select>
          </div>
          <PrimaryButton disabled={add.isPending}>{t('closures.add')}</PrimaryButton>
          <div className="sm:col-span-4">
            <FormError error={add.error} fields={['date', 'name']} />
          </div>
        </form>
      )}

      <div className="flex items-center gap-3">
        <SecondaryButton onClick={() => setYear((y) => y - 1)}>←</SecondaryButton>
        <span className="font-medium" data-testid="closures-year">
          {year}
        </span>
        <SecondaryButton onClick={() => setYear((y) => y + 1)}>→</SecondaryButton>
      </div>

      {closures.isPending ? (
        <Loading />
      ) : closures.isError ? (
        <ErrorState onRetry={() => void closures.refetch()} />
      ) : closures.data.length === 0 ? (
        <p className="text-slate-500">{t('closures.empty')}</p>
      ) : (
        <ul className="divide-y divide-slate-100 rounded-lg bg-white ring-1 ring-slate-200">
          {closures.data.map((c) => (
            <li key={c.id} className="flex items-center gap-4 px-4 py-3">
              <span className="w-64 text-sm">{formatDate(c.date)}</span>
              <span className="flex-1 font-medium">{c.name}</span>
              <span className="text-sm text-slate-500">{branchName(c.branchId)}</span>
              {canManage && (
                <button
                  type="button"
                  aria-label={t('closures.delete', { name: c.name })}
                  disabled={remove.isPending}
                  onClick={() => remove.mutate(c.id)}
                  className="text-sm text-slate-400 hover:text-red-700"
                >
                  ✕
                </button>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
