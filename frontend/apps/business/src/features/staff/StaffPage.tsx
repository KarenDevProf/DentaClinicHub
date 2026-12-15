import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { useMembers } from '../../api/queries';
import { sortRoleCodes, useRoles } from '../../api/staff';
import { useCurrentTenant } from '../../app/tenantContext';
import { PrimaryButton } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { Section } from '../../pages/Section';
import { InviteForm } from './InviteForm';
import { useCanManageStaff } from './permissions';
import { useRoleLabel } from './useRoleOptions';

const statusStyle: Record<string, string> = {
  Active: 'bg-teal-50 text-teal-800',
  Invited: 'bg-amber-50 text-amber-800',
  Disabled: 'bg-slate-100 text-slate-600',
};

function MembersTable() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const members = useMembers(tenant.id);
  const roleLabel = useRoleLabel();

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
              <td className="px-4 py-2">
                <Link to={m.membershipId} className="font-medium text-teal-700 hover:underline">
                  {m.displayName}
                </Link>
              </td>
              <td className="px-4 py-2 text-slate-600">{m.email}</td>
              <td className="px-4 py-2">{sortRoleCodes(m.roles).map((r) => roleLabel(r)).join(', ')}</td>
              <td className="px-4 py-2">
                <span className={`rounded-full px-2 py-0.5 text-xs font-medium ${statusStyle[m.status] ?? ''}`}>
                  {t(`status.${m.status}`, { defaultValue: m.status })}
                </span>
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function StaffPage() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageStaff();
  const roles = useRoles(tenant.id, canManage);
  const [inviting, setInviting] = useState(false);

  return (
    <Section section="staff">
      {canManage && !inviting && (
        <div className="mt-4">
          <PrimaryButton type="button" disabled={!roles.data} onClick={() => setInviting(true)}>
            {t('staff.invite.button')}
          </PrimaryButton>
        </div>
      )}
      {inviting && roles.data && <InviteForm roles={roles.data} onClose={() => setInviting(false)} />}
      <MembersTable />
    </Section>
  );
}
