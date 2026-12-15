import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import { type Branch, useBranches, useSaveBranch, useSetBranchArchived } from '../../api/clinic';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading, Notice } from '../../components/States';
import { useCanManageClinic } from './permissions';
import { fromWeek, toWeek } from './hours';
import { RoomsSection } from './RoomsSection';
import { WeekEditor } from './WeekEditor';

const fields = ['name', 'address', 'city', 'phone', 'timeZoneId', 'openingHours'] as const;

function BranchForm({ branch }: { branch?: Branch }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const navigate = useNavigate();
  const canManage = useCanManageClinic();
  const save = useSaveBranch(tenant.id, branch?.id);
  const archive = useSetBranchArchived(tenant.id);
  const [form, setForm] = useState({
    name: branch?.name ?? '',
    address: branch?.address ?? '',
    city: branch?.city ?? '',
    phone: branch?.phone ?? '',
  });
  const [week, setWeek] = useState(() => toWeek(branch?.openingHours ?? []));
  const fieldError = useFieldError(save.error);
  const set = (key: keyof typeof form) => (value: string) => {
    setForm((f) => ({ ...f, [key]: value }));
    save.reset();
  };

  return (
    <form
      className="max-w-3xl space-y-4"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(
          { ...form, timeZoneId: branch?.timeZoneId ?? null, openingHours: fromWeek(week) },
          { onSuccess: (saved) => !branch && void navigate(`../${saved.id}`, { relative: 'path', replace: true }) },
        );
      }}
    >
      <Link to=".." relative="path" className="text-sm text-teal-700 hover:underline">
        ← {t('branch.backToList')}
      </Link>
      <h2 className="text-lg font-semibold">{branch ? branch.name : t('branch.new')}</h2>
      {branch?.isArchived && <Notice>{t('branch.archivedNotice')}</Notice>}
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField label={t('branch.field.name')} name="name" value={form.name} onChange={set('name')} error={fieldError('name')} readOnly={!canManage} required />
        <TextField label={t('branch.field.phone')} name="phone" type="tel" value={form.phone} onChange={set('phone')} error={fieldError('phone')} readOnly={!canManage} />
        <TextField label={t('branch.field.address')} name="address" value={form.address} onChange={set('address')} error={fieldError('address')} readOnly={!canManage} />
        <TextField label={t('branch.field.city')} name="city" value={form.city} onChange={set('city')} error={fieldError('city')} readOnly={!canManage} />
      </div>
      <WeekEditor
        week={week}
        onChange={(w) => {
          setWeek(w);
          save.reset();
        }}
        readOnly={!canManage}
        error={fieldError('openingHours')}
      />
      <FormError error={save.error ?? archive.error} fields={fields} />
      {canManage && (
        <div className="flex flex-wrap items-center gap-3">
          <PrimaryButton disabled={save.isPending}>{t('common.save')}</PrimaryButton>
          {save.isSuccess && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
          {branch && (
            <span className="ml-auto">
              <SecondaryButton disabled={archive.isPending} onClick={() => archive.mutate({ branchId: branch.id, archived: !branch.isArchived })}>
                {branch.isArchived ? t('branch.restore') : t('branch.archive')}
              </SecondaryButton>
            </span>
          )}
        </div>
      )}
    </form>
  );
}

export function BranchEditPage() {
  const { t } = useTranslation();
  const { branchId } = useParams();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const branches = useBranches(tenant.id);

  if (branchId === 'new') return canManage ? <BranchForm /> : <Notice>{t('forbidden')}</Notice>;
  if (branches.isPending) return <Loading />;
  if (branches.isError) return <ErrorState onRetry={() => void branches.refetch()} />;
  const branch = branches.data.find((b) => b.id === branchId);
  // Keyed by id and version of the data so the form resets after archive/restore or navigation.
  if (!branch) return <Notice>{t('notFound.title')}</Notice>;
  return (
    <div className="space-y-10">
      <BranchForm key={`${branch.id}-${branch.isArchived}`} branch={branch} />
      <RoomsSection branchId={branch.id} branchArchived={branch.isArchived} />
    </div>
  );
}
