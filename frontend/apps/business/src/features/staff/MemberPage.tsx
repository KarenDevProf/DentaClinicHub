import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { useBranches } from '../../api/clinic';
import { type MemberDetails, useMember, useMemberAction, useRoles, useSpecializations } from '../../api/staff';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading, Notice } from '../../components/States';
import { Section } from '../../pages/Section';
import { CheckboxGroup } from './CheckboxGroup';
import { ExceptionsSection } from './ExceptionsSection';
import { ShiftsEditor } from './ShiftsEditor';
import { useRoleOptions } from './useRoleOptions';

function AccessCard({ member }: { member: MemberDetails }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const action = useMemberAction(tenant.id, member.membershipId);
  const roles = useRoles(tenant.id);
  const roleOptions = useRoleOptions(roles.data);
  const [selected, setSelected] = useState<string[]>([...member.roles]);
  const fieldError = useFieldError(action.error);
  const disabled = member.status === 'Disabled';

  return (
    <section className="space-y-4 rounded-lg bg-white p-4 ring-1 ring-slate-200">
      <h2 className="font-semibold">{t('member.access')}</h2>
      <CheckboxGroup
        legend={t('staff.roles')}
        options={roleOptions}
        selected={selected}
        disabled={!member.canManage}
        onChange={(r) => {
          setSelected(r);
          action.reset();
        }}
        error={fieldError('roles')}
      />
      {fieldError('status') && (
        <p role="alert" className="text-sm text-red-700">
          {fieldError('status')}
        </p>
      )}
      <FormError error={action.error} fields={['roles', 'status']} />
      {member.canManage && (
        <div className="flex flex-wrap items-center gap-3">
          <PrimaryButton type="button" disabled={action.isPending || selected.length === 0} onClick={() => action.mutate({ kind: 'roles', roles: selected })}>
            {t('member.saveRoles')}
          </PrimaryButton>
          {action.isSuccess && action.variables.kind === 'roles' && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
          {!member.isSelf && (
            <span className="ml-auto">
              <SecondaryButton disabled={action.isPending} onClick={() => action.mutate({ kind: 'access', enabled: disabled })}>
                {disabled ? t('member.enable') : member.status === 'Invited' ? t('member.cancelInvitation') : t('member.disable')}
              </SecondaryButton>
            </span>
          )}
        </div>
      )}
      {!member.canManage && <p className="text-sm text-slate-500">{t('member.readOnly')}</p>}
      {member.isSelf && member.canManage && <p className="text-sm text-slate-500">{t('member.selfNote')}</p>}
    </section>
  );
}

function ProfileForm({ member }: { member: MemberDetails }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const action = useMemberAction(tenant.id, member.membershipId);
  const branches = useBranches(tenant.id);
  const specializations = useSpecializations(tenant.id);
  const p = member.profile;
  const [form, setForm] = useState({
    phone: p.phone ?? '',
    jobTitle: p.jobTitle ?? '',
    branchIds: [...p.branchIds],
    specializations: [...p.specializations],
    calendarColor: p.calendarColor ?? '',
  });
  const fieldError = useFieldError(action.error);
  const readOnly = !member.canEditProfile;
  const set = <K extends keyof typeof form>(key: K) => (value: (typeof form)[K]) => {
    setForm((f) => ({ ...f, [key]: value }));
    action.reset();
  };

  // Active branches, plus an archived one the person is still assigned to.
  const branchOptions = (branches.data ?? [])
    .filter((b) => !b.isArchived || p.branchIds.includes(b.id))
    .map((b) => ({ value: b.id, label: b.isArchived ? `${b.name} (${t('member.archived')})` : b.name }));

  return (
    <form
      className="space-y-4 rounded-lg bg-white p-4 ring-1 ring-slate-200"
      onSubmit={(e) => {
        e.preventDefault();
        action.mutate({
          kind: 'profile',
          profile: { ...form, calendarColor: form.calendarColor || null },
        });
      }}
    >
      <h2 className="font-semibold">{t('member.profile')}</h2>
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField label={t('member.phone')} name="phone" type="tel" value={form.phone} onChange={set('phone')} error={fieldError('phone')} readOnly={readOnly} />
        <TextField label={t('member.jobTitle')} name="jobTitle" value={form.jobTitle} onChange={set('jobTitle')} error={fieldError('jobTitle')} readOnly={readOnly} />
      </div>
      <CheckboxGroup legend={t('member.branches')} options={branchOptions} selected={form.branchIds} onChange={set('branchIds')} disabled={readOnly} error={fieldError('branchIds')} />
      {member.isDoctor && (
        <div className="space-y-4 border-t border-slate-100 pt-4">
          <h3 className="text-sm font-semibold text-slate-700">{t('member.doctor')}</h3>
          <CheckboxGroup
            legend={t('member.specializations')}
            options={(specializations.data ?? []).map((s) => ({ value: s, label: t(`specialization.${s}`, { defaultValue: s }) }))}
            selected={form.specializations}
            onChange={set('specializations')}
            disabled={readOnly}
            error={fieldError('specializations')}
          />
          <div className="flex items-center gap-3">
            <label htmlFor="field-calendarColor" className="text-sm font-medium text-slate-700">
              {t('member.calendarColor')}
            </label>
            <input
              id="field-calendarColor"
              type="color"
              value={form.calendarColor || '#0F766E'}
              disabled={readOnly}
              onChange={(e) => set('calendarColor')(e.target.value)}
              className="h-8 w-12 cursor-pointer rounded border border-slate-300"
            />
            {form.calendarColor ? (
              !readOnly && (
                <button type="button" className="text-sm text-slate-600 hover:underline" onClick={() => set('calendarColor')('')}>
                  {t('member.noColor')}
                </button>
              )
            ) : (
              <span className="text-sm text-slate-500">{t('member.colorNotSet')}</span>
            )}
          </div>
          {fieldError('calendarColor') && <p className="text-sm text-red-700">{fieldError('calendarColor')}</p>}
        </div>
      )}
      <FormError error={action.error} fields={['phone', 'jobTitle', 'branchIds', 'specializations', 'calendarColor']} />
      {!readOnly && (
        <div className="flex items-center gap-3">
          <PrimaryButton disabled={action.isPending}>{t('common.save')}</PrimaryButton>
          {action.isSuccess && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
        </div>
      )}
    </form>
  );
}

function MemberView({ membershipId }: { membershipId: string }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const member = useMember(tenant.id, membershipId);

  if (member.isPending) return <Loading />;
  if (member.isError) return <ErrorState onRetry={() => void member.refetch()} />;
  const m = member.data;

  return (
    <div className="mt-4 max-w-3xl space-y-6">
      <Link to=".." relative="path" className="text-sm text-teal-700 hover:underline">
        ← {t('member.backToList')}
      </Link>
      <div>
        <h2 className="text-lg font-semibold">{m.displayName}</h2>
        <p className="text-sm text-slate-600">
          {m.email} · {t(`status.${m.status}`, { defaultValue: m.status })}
        </p>
      </div>
      {m.status === 'Disabled' && <Notice>{t('member.disabledNotice')}</Notice>}
      <AccessCard member={m} />
      <ProfileForm member={m} />
      {m.isDoctor && (
        <>
          <ShiftsEditor member={m} />
          <ExceptionsSection member={m} />
        </>
      )}
    </div>
  );
}

export function MemberPage() {
  const { membershipId } = useParams();
  return <Section section="staff">{membershipId && <MemberView membershipId={membershipId} />}</Section>;
}
