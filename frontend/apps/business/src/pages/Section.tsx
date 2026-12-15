import { useTranslation } from 'react-i18next';
import { findNavItem, type NavItem } from '../app/navigation';
import { useCurrentTenant } from '../app/tenantContext';
import { Notice } from '../components/States';

/** Shows a section only with its permission (the API checks it again), and a placeholder until its phase is built. */
export function Section({ section, children }: { section: NavItem['key']; children?: React.ReactNode }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const item = findNavItem(section);

  if (!tenant.myPermissions?.includes(item.permission)) {
    return <Notice>{t('forbidden')}</Notice>;
  }

  return (
    <section className="p-6">
      <h1 className="text-xl font-semibold">{t(`nav.${item.key}`)}</h1>
      {children ?? (
        <div className="mt-6 rounded-lg border border-dashed border-slate-300 bg-white p-8 text-center">
          <p className="font-medium">{t('comingSoon.title')}</p>
          <p className="mt-1 text-sm text-slate-500">{t('comingSoon.description', { phase: item.phase })}</p>
        </div>
      )}
    </section>
  );
}
