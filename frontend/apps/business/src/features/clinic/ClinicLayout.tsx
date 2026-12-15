import { useTranslation } from 'react-i18next';
import { NavLink, Outlet } from 'react-router';
import { useCurrentTenant } from '../../app/tenantContext';
import { Section } from '../../pages/Section';

const tabs = [
  { to: '.', key: 'details', end: true },
  { to: 'branches', key: 'branches', end: false },
  { to: 'closures', key: 'closures', end: false },
  { to: 'services', key: 'services', end: false },
] as const;

/** "Clinic" section: details, branches with opening hours, non-working days (task 2.1), services and prices (task 2.5). */
export function ClinicLayout() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  return (
    <Section section="clinic">
      <nav aria-label={t('clinic.tabs')} className="mt-4 flex gap-1 border-b border-slate-200">
        {tabs.map((tab) => (
          <NavLink
            key={tab.key}
            to={tab.to}
            end={tab.end}
            className={({ isActive }) =>
              `-mb-px border-b-2 px-3 py-2 text-sm font-medium ${isActive ? 'border-teal-700 text-teal-800' : 'border-transparent text-slate-600 hover:text-slate-900'}`
            }
          >
            {t(`clinic.tab.${tab.key}`)}
          </NavLink>
        ))}
      </nav>
      <div className="mt-6">
        <Outlet context={tenant} />
      </div>
    </Section>
  );
}
