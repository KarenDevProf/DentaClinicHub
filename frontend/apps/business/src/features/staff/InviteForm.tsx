import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { ApiError } from '../../api/client';
import { type Role, useInviteMember } from '../../api/staff';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { CheckboxGroup } from './CheckboxGroup';
import { useRoleOptions } from './useRoleOptions';

const empty = { email: '', displayName: '', roles: [] as string[] };

export function InviteForm({ roles, onClose }: { roles: readonly Role[]; onClose: () => void }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const invite = useInviteMember(tenant.id);
  const [form, setForm] = useState(empty);
  const fieldError = useFieldError(invite.error);
  const roleOptions = useRoleOptions(roles);
  const alreadyMember = invite.error instanceof ApiError && invite.error.status === 409;
  const forbidden = invite.error instanceof ApiError && invite.error.status === 403;

  return (
    <form
      aria-label={t('staff.invite.title')}
      className="mt-4 max-w-3xl space-y-4 rounded-lg bg-white p-4 ring-1 ring-slate-200"
      onSubmit={(e) => {
        e.preventDefault();
        invite.mutate(form, { onSuccess: () => setForm(empty) });
      }}
    >
      <h2 className="font-semibold">{t('staff.invite.title')}</h2>
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField label={t('staff.invite.email')} name="email" type="email" value={form.email} required onChange={(email) => setForm((f) => ({ ...f, email }))} />
        <TextField label={t('staff.invite.name')} name="displayName" value={form.displayName} required onChange={(displayName) => setForm((f) => ({ ...f, displayName }))} />
      </div>
      <CheckboxGroup legend={t('staff.roles')} options={roleOptions} selected={form.roles} onChange={(r) => setForm((f) => ({ ...f, roles: r }))} error={fieldError('roles')} />
      {alreadyMember && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{t('staff.invite.alreadyMember')}</p>}
      {forbidden && <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">{t('staff.invite.forbiddenRole')}</p>}
      {!alreadyMember && !forbidden && <FormError error={invite.error} fields={['roles']} />}
      {invite.isSuccess && (
        <p role="status" className="text-sm text-teal-700">
          {invite.data.setupEmailSent ? t('staff.invite.sent') : t('staff.invite.sentExistingAccount')}
        </p>
      )}
      <div className="flex gap-3">
        <PrimaryButton disabled={invite.isPending || form.roles.length === 0}>{t('staff.invite.send')}</PrimaryButton>
        <SecondaryButton onClick={onClose}>{t('common.cancel')}</SecondaryButton>
      </div>
    </form>
  );
}
