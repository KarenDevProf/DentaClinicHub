import { useTranslation } from 'react-i18next';
import { Link, NavLink, Outlet, useParams } from 'react-router';
import { ApiError } from '../api/client';
import { useTenant } from '../api/queries';
import { ConnectionBanner } from '../components/ConnectionBanner';
import { ErrorState, Loading, Notice } from '../components/States';
import { TopBar } from '../components/TopBar';
import { visibleNavItems } from './navigation';

/** Shell for one clinic: top bar with the clinic name and a side menu with the sections the user may open. */
export function TenantLayout() {
  const { t } = useTranslation();
  const { tenantId = '' } = useParams();
  const tenant = useTenant(tenantId);

  if (tenant.isPending) {
    return (
      <>
        <TopBar />
        <Loading />
      </>
    );
  }
  if (tenant.isError) {
    // A foreign or unknown clinic is 404 by design (no hint that it exists).
    const notFound = tenant.error instanceof ApiError && (tenant.error.status === 404 || tenant.error.status === 400);
    return (
      <>
        <TopBar />
        {notFound ? (
          <Notice>
            {t('tenants.notFound')}{' '}
            <Link to="/" className="font-medium text-teal-700 underline">
              {t('tenants.backToList')}
            </Link>
          </Notice>
        ) : (
          <ErrorState onRetry={() => void tenant.refetch()} />
        )}
      </>
    );
  }

  const items = visibleNavItems(tenant.data.myPermissions);

  return (
    <div className="flex min-h-screen flex-col">
      <TopBar>
        <Link to={`/t/${tenantId}`} className="truncate font-medium hover:underline" data-testid="tenant-name">
          {tenant.data.name}
        </Link>
        <Link to="/" className="text-sm text-teal-700 hover:underline">
          {t('tenants.change')}
        </Link>
      </TopBar>
      <ConnectionBanner />
      <div className="flex flex-1">
        <nav aria-label={t('nav.label')} className="w-56 shrink-0 border-r border-slate-200 bg-white p-3">
          <ul className="space-y-1">
            {items.map((item) => (
              <li key={item.key}>
                <NavLink
                  to={item.path}
                  className={({ isActive }) =>
                    `block rounded-md px-3 py-2 text-sm font-medium ${isActive ? 'bg-teal-50 text-teal-800' : 'text-slate-700 hover:bg-slate-100'}`
                  }
                >
                  {t(`nav.${item.key}`)}
                </NavLink>
              </li>
            ))}
          </ul>
        </nav>
        <main className="min-w-0 flex-1">
          <Outlet context={tenant.data} />
        </main>
      </div>
    </div>
  );
}
