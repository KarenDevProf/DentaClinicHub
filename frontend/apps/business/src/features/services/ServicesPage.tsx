import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { type Category, type Service, useCategories, useCategoryActions, useServices } from '../../api/catalog';
import { formatAmd } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { useCanManageClinic } from '../clinic/permissions';
import { useCategoryLabel } from './categoryLabel';

function ServiceRows({ services }: { services: readonly Service[] }) {
  const { t, i18n } = useTranslation();
  return (
    <>
      {services.map((s) => (
        <tr key={s.id} data-testid="service-row">
          <td className="px-4 py-2">
            <Link to={s.id} className="font-medium text-teal-700 hover:underline">
              {s.name}
            </Link>
          </td>
          <td className="px-4 py-2 text-slate-600">{t('services.minutes', { count: s.durationMinutes })}</td>
          <td className="px-4 py-2 text-right tabular-nums">{s.price == null ? '—' : formatAmd(Number(s.price), i18n.language)}</td>
          <td className="px-4 py-2 text-slate-600">{s.doctors.length}</td>
        </tr>
      ))}
    </>
  );
}

function CategoriesBlock({ categories }: { categories: readonly Category[] }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { create, setArchived } = useCategoryActions(tenant.id);
  const label = useCategoryLabel();
  const [name, setName] = useState('');
  const fieldError = useFieldError(create.error);

  return (
    <section className="mt-10 max-w-3xl space-y-3">
      <h2 className="font-semibold">{t('services.categories')}</h2>
      <ul className="flex flex-wrap gap-2">
        {categories.map((c) => (
          <li key={c.id} className={`flex items-center gap-2 rounded-full px-3 py-1 text-sm ring-1 ${c.isArchived ? 'text-slate-400 ring-slate-200' : 'ring-slate-300'}`}>
            {label(c)}
            <button type="button" className="text-xs text-slate-500 hover:text-teal-700" onClick={() => setArchived.mutate({ categoryId: c.id, archived: !c.isArchived })}>
              {c.isArchived ? t('services.restore') : t('services.archive')}
            </button>
          </li>
        ))}
      </ul>
      <form
        className="flex flex-wrap items-center gap-2"
        onSubmit={(e) => {
          e.preventDefault();
          create.mutate(name, { onSuccess: () => setName('') });
        }}
      >
        <input aria-label={t('services.newCategory')} placeholder={t('services.newCategory')} value={name} required onChange={(e) => setName(e.target.value)} className="rounded-md border border-slate-300 px-2 py-1 text-sm" />
        <button type="submit" className="rounded-md bg-teal-700 px-3 py-1 text-sm font-medium text-white hover:bg-teal-800">
          {t('services.addCategory')}
        </button>
        {fieldError('name') && <span className="text-sm text-red-700">{fieldError('name')}</span>}
      </form>
      <FormError error={setArchived.error} fields={[]} />
    </section>
  );
}

/** Clinic → Services: the catalog grouped by category, with the current clinic-wide price. */
export function ServicesPage() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const categories = useCategories(tenant.id);
  const services = useServices(tenant.id);
  const label = useCategoryLabel();

  if (categories.isPending || services.isPending) return <Loading />;
  if (categories.isError || services.isError) return <ErrorState onRetry={() => void services.refetch()} />;

  const active = services.data.filter((s) => !s.isArchived);
  const archived = services.data.filter((s) => s.isArchived);
  const groups = categories.data.map((c) => ({ category: c, items: active.filter((s) => s.categoryId === c.id) })).filter((g) => g.items.length > 0);

  return (
    <div>
      {canManage && (
        <div className="flex flex-wrap gap-3">
          <Link to="new" className="inline-block rounded-md bg-teal-700 px-4 py-2 text-sm font-medium text-white hover:bg-teal-800">
            {t('services.add')}
          </Link>
          <Link to="import" className="inline-block rounded-md bg-white px-4 py-2 text-sm font-medium text-teal-700 shadow-sm ring-1 ring-slate-300 hover:bg-slate-50">
            {t('dataImport.open')}
          </Link>
        </div>
      )}
      {services.data.length === 0 ? (
        <p className="mt-4 text-slate-500">{t('services.empty')}</p>
      ) : (
        <div className="mt-4 max-w-4xl overflow-x-auto rounded-lg bg-white ring-1 ring-slate-200">
          <table className="w-full text-left text-sm">
            <thead className="bg-slate-50 text-slate-600">
              <tr>
                <th className="px-4 py-2 font-medium">{t('services.name')}</th>
                <th className="px-4 py-2 font-medium">{t('services.duration')}</th>
                <th className="px-4 py-2 text-right font-medium">{t('services.price')}</th>
                <th className="px-4 py-2 font-medium">{t('services.doctors')}</th>
              </tr>
            </thead>
            {groups.map((g) => (
              <tbody key={g.category.id} className="divide-y divide-slate-100 border-t border-slate-200">
                <tr>
                  <th colSpan={4} className="bg-slate-50/60 px-4 py-1.5 text-xs font-semibold uppercase tracking-wide text-slate-500">
                    {label(g.category)}
                  </th>
                </tr>
                <ServiceRows services={g.items} />
              </tbody>
            ))}
            {archived.length > 0 && (
              <tbody className="divide-y divide-slate-100 border-t border-slate-200 text-slate-400">
                <tr>
                  <th colSpan={4} className="px-4 py-1.5 text-xs font-semibold uppercase tracking-wide">
                    {t('services.archived')}
                  </th>
                </tr>
                <ServiceRows services={archived} />
              </tbody>
            )}
          </table>
        </div>
      )}
      {canManage && <CategoriesBlock categories={categories.data} />}
    </div>
  );
}
