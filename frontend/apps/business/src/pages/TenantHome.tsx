import { useTranslation } from 'react-i18next';
import { Link, Navigate } from 'react-router';
import { visibleNavItems } from '../app/navigation';
import { useCurrentTenant } from '../app/tenantContext';
import { useSetupStatus } from '../api/setup';
import { Loading, Notice } from '../components/States';

/** Where each setup step is filled in (paths under /t/:tenantId). */
const stepPaths: Record<string, string> = {
  clinicDetails: 'clinic',
  branchHours: 'clinic/branches',
  chairs: 'clinic/branches',
  doctors: 'staff',
  doctorSchedules: 'staff',
  servicePrices: 'clinic/services',
};

/**
 * /t/:tenantId: while the clinic is not set up, shows the first-setup checklist (task 2.6);
 * afterwards, and for roles without Clinics.Read, opens the first section the user may see.
 */
export function TenantHome() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const items = visibleNavItems(tenant.myPermissions);
  const canSeeSetup = (tenant.myPermissions ?? []).includes('Clinics.Read');
  const setup = useSetupStatus(tenant.id, canSeeSetup);
  const [first] = items;

  if (canSeeSetup && setup.isPending) return <Loading />;
  // The checklist is a hint: if it cannot be loaded, the user still gets to work.
  if (!canSeeSetup || !setup.data || setup.data.isComplete) {
    return first ? <Navigate to={first.path} replace /> : <Notice>{t('home.noSections')}</Notice>;
  }

  const steps = setup.data.steps;
  const done = steps.filter((s) => s.done).length;
  return (
    <section className="max-w-2xl space-y-4 p-6" aria-labelledby="setup-title">
      <div>
        <h1 id="setup-title" className="text-xl font-semibold">
          {t('setup.title')}
        </h1>
        <p className="text-sm text-slate-600">{t('setup.progress', { done, total: steps.length })}</p>
      </div>
      <ol className="divide-y divide-slate-200 rounded-lg border border-slate-200 bg-white">
        {steps.map((step) => {
          const path = stepPaths[step.key];
          return (
            <li key={step.key} data-testid={`setup-step-${step.key}`} data-done={step.done} className="flex items-center gap-3 p-4">
              <span aria-hidden className={step.done ? 'text-teal-700' : 'text-slate-400'}>
                {step.done ? '✓' : '○'}
              </span>
              <span className="flex-1">
                <span className={step.done ? 'text-slate-500' : 'font-medium'}>{t(`setup.step.${step.key}`)}</span>
                <span className="sr-only"> {step.done ? t('setup.done') : t('setup.todo')}</span>
              </span>
              {!step.done && path && (
                <Link to={path} className="text-sm font-medium text-teal-700 hover:underline">
                  {t('setup.open')}
                </Link>
              )}
            </li>
          );
        })}
      </ol>
      {first && (
        <Link to={first.path} className="inline-block text-sm text-slate-600 hover:underline">
          {t('setup.skip')}
        </Link>
      )}
    </section>
  );
}
