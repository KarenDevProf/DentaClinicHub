import { useTranslation } from 'react-i18next';
import { useMembers } from '../api/queries';
import { useCurrentTenant } from '../app/tenantContext';
import { ErrorState, Loading } from '../components/States';
import { Section } from './Section';

function MembersTable() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const members = useMembers(tenant.id);

  if (members.isPending) return <Loading />;
  if (members.isError) return <ErrorState onRetry={() => void members.refetch()} />;
  if (members.data.length === 0) return <p className="mt-4 text-slate-500">{t('staff.empty')}</p>;

  return (
    <div className="mt-4 overflow-x-auto rounded-lg bg-white ring-1 ring-slate-200">
      <table className="w-full text-left text-sm">
        <thead className="bg-slate-50 text-slate-600">
          <tr>
            <th className="px-4 py-2 font-medium">{t('staff.name')}</th>
            <th className="px-4 py-2 font-medium">{t('staff.email')}</th>
            <th className="px-4 py-2 font-medium">{t('staff.roles')}</th>
            <th className="px-4 py-2 font-medium">{t('staff.status')}</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100">
          {members.data.map((m) => (
            <tr key={m.membershipId}>
              <td className="px-4 py-2">{m.displayName}</td>
              <td className="px-4 py-2 text-slate-600">{m.email}</td>
              <td className="px-4 py-2">{m.roles.join(', ')}</td>
              <td className="px-4 py-2">{t(`status.${m.status}`, { defaultValue: m.status })}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function StaffPage() {
  return (
    <Section section="staff">
      <MembersTable />
    </Section>
  );
}
