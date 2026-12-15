import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { type Service, usePriceActions, usePrices } from '../../api/catalog';
import { useBranches } from '../../api/clinic';
import { formatAmd, formatDate } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { useCanManageClinic } from '../clinic/permissions';

const input = 'rounded-md border border-slate-300 px-2 py-1 text-sm';

/** Current prices (clinic-wide and per branch), a form for a new price and the history. Rules live on the server. */
export function PricesSection({ service }: { service: Service }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const branches = useBranches(tenant.id);
  const prices = usePrices(tenant.id, service.id);
  const { add, remove } = usePriceActions(tenant.id, service.id);
  const [form, setForm] = useState({ branchId: '', amount: '', effectiveFrom: '' });
  const fieldError = useFieldError(add.error ?? remove.error);
  const branchName = (id: string | null | undefined) => (id ? (branches.data?.find((b) => b.id === id)?.name ?? '—') : t('prices.wholeClinic'));
  const amd = (v: number | string | null | undefined) => (v == null ? '—' : formatAmd(Number(v), i18n.language));
  const set = (patch: Partial<typeof form>) => {
    setForm((f) => ({ ...f, ...patch }));
    add.reset();
  };

  return (
    <section className="max-w-3xl space-y-4">
      <h2 className="font-semibold">{t('prices.title')}</h2>
      <dl data-testid="current-prices" className="grid grid-cols-[auto_1fr] gap-x-6 gap-y-1 text-sm">
        <dt className="text-slate-600">{t('prices.wholeClinic')}</dt>
        <dd className="tabular-nums">{amd(service.price)}</dd>
        {service.branchPrices.map((b) => (
          <div key={b.branchId} className="contents">
            <dt className="text-slate-600">{branchName(b.branchId)}</dt>
            <dd className="tabular-nums">
              {amd(b.amount)} {!b.isBranchPrice && <span className="text-xs text-slate-400">({t('prices.fromClinic')})</span>}
            </dd>
          </div>
        ))}
      </dl>
      {canManage && (
        <form
          aria-label={t('prices.new')}
          className="flex flex-wrap items-end gap-3 rounded-lg bg-white p-3 ring-1 ring-slate-200"
          onSubmit={(e) => {
            e.preventDefault();
            add.mutate(
              { branchId: form.branchId || null, amount: Number(form.amount), effectiveFrom: form.effectiveFrom || null },
              { onSuccess: () => setForm((f) => ({ ...f, amount: '', effectiveFrom: '' })) },
            );
          }}
        >
          <label className="text-sm">
            <span className="block text-slate-700">{t('prices.scope')}</span>
            <select value={form.branchId} onChange={(e) => set({ branchId: e.target.value })} className={input}>
              <option value="">{t('prices.wholeClinic')}</option>
              {(branches.data ?? []).filter((b) => !b.isArchived).map((b) => (
                <option key={b.id} value={b.id}>
                  {b.name}
                </option>
              ))}
            </select>
          </label>
          <label className="text-sm">
            <span className="block text-slate-700">{t('prices.amount')}</span>
            <input inputMode="numeric" required value={form.amount} onChange={(e) => set({ amount: e.target.value })} className={`${input} w-32`} />
          </label>
          <label className="text-sm">
            <span className="block text-slate-700">{t('prices.from')}</span>
            <input type="date" value={form.effectiveFrom} onChange={(e) => set({ effectiveFrom: e.target.value })} className={input} />
          </label>
          <button type="submit" disabled={add.isPending} className="rounded-md bg-teal-700 px-3 py-1.5 text-sm font-medium text-white hover:bg-teal-800 disabled:opacity-60">
            {t('prices.set')}
          </button>
          <p className="w-full text-xs text-slate-500">{t('prices.hint')}</p>
          {['amount', 'effectiveFrom', 'branchId', 'priceId'].map((f) => {
            const message = fieldError(f);
            return message ? (
              <p key={f} role="alert" className="w-full text-sm text-red-700">
                {message}
              </p>
            ) : null;
          })}
          <FormError error={add.error ?? remove.error} fields={['amount', 'effectiveFrom', 'branchId', 'priceId']} />
        </form>
      )}
      <h3 className="text-sm font-semibold text-slate-700">{t('prices.history')}</h3>
      {prices.isPending && <Loading />}
      {prices.isError && <ErrorState onRetry={() => void prices.refetch()} />}
      {prices.data && (
        <table className="w-full text-left text-sm">
          <tbody className="divide-y divide-slate-100">
            {prices.data.map((p) => (
              <tr key={p.id} data-testid="price-history-row">
                <td className="py-1.5 pr-4">{formatDate(`${p.effectiveFrom}T12:00:00Z`, i18n.language)}</td>
                <td className="py-1.5 pr-4">{branchName(p.branchId)}</td>
                <td className="py-1.5 pr-4 text-right tabular-nums">{amd(p.amount)}</td>
                <td className="py-1.5 text-right">
                  {p.isFuture && <span className="mr-3 rounded-full bg-amber-50 px-2 py-0.5 text-xs text-amber-800">{t('prices.planned')}</span>}
                  {p.isFuture && canManage && (
                    <button type="button" onClick={() => remove.mutate(p.id)} className="text-sm text-slate-600 hover:text-red-700">
                      {t('prices.delete')}
                    </button>
                  )}
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
