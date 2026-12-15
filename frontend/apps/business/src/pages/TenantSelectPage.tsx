import { useTranslation } from 'react-i18next';
import { Link, Navigate } from 'react-router';
import { useAcceptInvitation, useMyInvitations, useMyTenants } from '../api/queries';
import { formatDate } from '../app/format';
import { ErrorState, Loading } from '../components/States';
import { TopBar } from '../components/TopBar';

/** Start page: the clinics the user works in plus pending invitations. One clinic and no invitations opens it directly. */
export function TenantSelectPage() {
  const { t, i18n } = useTranslation();
  const tenants = useMyTenants();
  const invitations = useMyInvitations();
  const accept = useAcceptInvitation();

  if (tenants.isPending || invitations.isPending) {
    return (
      <>
        <TopBar />
        <Loading />
      </>
    );
  }
  if (tenants.isError || invitations.isError) {
    return (
      <>
        <TopBar />
        <ErrorState
          onRetry={() => {
            void tenants.refetch();
            void invitations.refetch();
          }}
        />
      </>
    );
  }

  const [onlyTenant] = tenants.data;
  if (tenants.data.length === 1 && onlyTenant && invitations.data.length === 0) {
    return <Navigate to={`/t/${onlyTenant.tenantId}`} replace />;
  }

  return (
    <>
      <TopBar />
      <main className="mx-auto max-w-2xl p-6">
        {invitations.data.length > 0 && (
          <section aria-labelledby="invitations-title" className="mb-8">
            <h2 id="invitations-title" className="text-lg font-semibold">
              {t('invitations.title')}
            </h2>
            <ul className="mt-3 space-y-2">
              {invitations.data.map((invitation) => (
                <li key={invitation.tenantId} className="flex items-center justify-between rounded-lg bg-white p-4 ring-1 ring-amber-200">
                  <div>
                    <p className="font-medium">{invitation.tenantName}</p>
                    <p className="text-sm text-slate-500">{t('invitations.invitedAt', { date: formatDate(invitation.invitedAtUtc, i18n.language) })}</p>
                  </div>
                  <button
                    type="button"
                    disabled={accept.isPending}
                    onClick={() => accept.mutate(invitation.tenantId)}
                    className="rounded-md bg-teal-700 px-3 py-1.5 text-sm font-medium text-white hover:bg-teal-800 disabled:opacity-60"
                  >
                    {accept.isPending && accept.variables === invitation.tenantId ? t('invitations.accepting') : t('invitations.accept')}
                  </button>
                </li>
              ))}
            </ul>
            {accept.isError && <ErrorState />}
          </section>
        )}

        <h1 className="text-lg font-semibold">{t('tenants.title')}</h1>
        {tenants.data.length === 0 ? (
          <p className="mt-3 rounded-lg bg-white p-4 text-slate-600 ring-1 ring-slate-200">{t('tenants.empty')}</p>
        ) : (
          <ul className="mt-3 space-y-2">
            {tenants.data.map((tenant) => (
              <li key={tenant.tenantId}>
                <Link to={`/t/${tenant.tenantId}`} className="block rounded-lg bg-white p-4 ring-1 ring-slate-200 hover:ring-teal-600">
                  <p className="font-medium">{tenant.name}</p>
                  <p className="text-sm text-slate-500">{t('tenants.roles', { roles: tenant.roles.join(', ') })}</p>
                </Link>
              </li>
            ))}
          </ul>
        )}
      </main>
    </>
  );
}
