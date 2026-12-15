import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useBranches } from '../../api/clinic';
import { useCurrentTenant } from '../../app/tenantContext';
import { ErrorState, Loading } from '../../components/States';
import { useCanManageClinic } from './permissions';
import { summarize } from './hours';

export function BranchesPage() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const branches = useBranches(tenant.id);

  if (branches.isPending) return <Loading />;
  if (branches.isError) return <ErrorState onRetry={() => void branches.refetch()} />;

  return (
    <div className="max-w-3xl space-y-3">
      {canManage && (
        <Link to="new" className="inline-block rounded-md bg-teal-700 px-4 py-2 text-sm font-medium text-white hover:bg-teal-800">
          {t('branch.add')}
        </Link>
      )}
      <ul className="space-y-2">
        {branches.data.map((branch) => {
          const hours = summarize(branch.openingHours, (d) => t(`weekdayShort.${d}`));
          return (
            <li key={branch.id}>
              <Link to={branch.id} className={`block rounded-lg bg-white p-4 ring-1 ring-slate-200 hover:ring-teal-600 ${branch.isArchived ? 'opacity-60' : ''}`}>
                <div className="flex items-center gap-2">
                  <span className="font-medium">{branch.name}</span>
                  {branch.isArchived && <span className="rounded bg-slate-200 px-2 py-0.5 text-xs">{t('branch.archived')}</span>}
                </div>
                <p className="text-sm text-slate-500">{[branch.address, branch.city].filter(Boolean).join(', ') || t('branch.noAddress')}</p>
                <p className="mt-1 text-sm text-slate-600">{hours.length > 0 ? hours.join(' · ') : t('branch.noHours')}</p>
              </Link>
            </li>
          );
        })}
      </ul>
    </div>
  );
}
