import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import { type Patient, usePatient, usePatientActions, usePossibleDuplicates, usePublicServicesNumber, useSetPublicServicesNumber } from '../../api/patients';
import { formatDateOnly, formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading, Notice } from '../../components/States';
import { Section } from '../../pages/Section';
import { usePatientPermissions } from './permissions';

const fields = ['firstName', 'lastName', 'middleName', 'dateOfBirth', 'gender', 'phone', 'email', 'address', 'preferredLanguage', 'emergencyContact', 'source'] as const;
const genders = ['Female', 'Male'] as const;
const sources = ['Referral', 'Internet', 'SocialMedia', 'Advertising', 'WalkIn', 'Marketplace', 'Other'] as const;
const languages = ['hy-AM', 'ru-RU', 'en-US'] as const;

function SelectField({
  label,
  name,
  value,
  onChange,
  options,
  disabled,
  error,
}: {
  label: string;
  name: string;
  value: string;
  onChange: (value: string) => void;
  options: { value: string; label: string }[];
  disabled: boolean;
  error: string | undefined;
}) {
  const id = `field-${name}`;
  return (
    <div>
      <label htmlFor={id} className="block text-sm font-medium text-slate-700">
        {label}
      </label>
      <select
        id={id}
        value={value}
        disabled={disabled}
        onChange={(e) => onChange(e.target.value)}
        className="mt-1 block w-full rounded-md border border-slate-300 bg-white px-3 py-2 text-sm"
      >
        {options.map((o) => (
          <option key={o.value} value={o.value}>
            {o.label}
          </option>
        ))}
      </select>
      {error && <p className="mt-1 text-sm text-red-700">{error}</p>}
    </div>
  );
}

function useDebouncedValue<T>(value: T, ms = 400): T {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), ms);
    return () => clearTimeout(timer);
  }, [value, ms]);
  return debounced;
}

/** Hints only: a family may share a phone, so the receptionist decides whether it is the same person. */
function DuplicateHint({ firstName, lastName, dateOfBirth, phone }: { firstName: string; lastName: string; dateOfBirth: string; phone: string }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const query = useDebouncedValue({ firstName: firstName.trim(), lastName: lastName.trim(), dateOfBirth, phone: phone.trim() });
  const enabled = (query.firstName !== '' && query.lastName !== '' && query.dateOfBirth !== '') || query.phone.replace(/\D/g, '').length >= 8;
  const duplicates = usePossibleDuplicates(tenant.id, query, undefined, enabled);
  const items = enabled ? (duplicates.data?.items ?? []) : [];
  if (items.length === 0) return null;
  return (
    <div role="status" className="rounded-md border border-amber-200 bg-amber-50 p-3 text-sm text-amber-900" data-testid="duplicates">
      <p className="font-medium">{t('patient.duplicates')}</p>
      <ul className="mt-1 list-disc pl-5">
        {items.map((p) => (
          <li key={p.id}>
            <Link to={`../${p.id}`} relative="path" className="text-teal-700 hover:underline">
              №{p.patientNumber} {p.fullName}
            </Link>
            {p.dateOfBirth && `, ${formatDateOnly(p.dateOfBirth, i18n.language)}`}
            {p.phone && `, ${p.phone}`}
          </li>
        ))}
      </ul>
    </div>
  );
}

function PatientForm({ patient }: { patient?: Patient }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const navigate = useNavigate();
  const { canUpdate, canArchive } = usePatientPermissions();
  const { save, setArchived } = usePatientActions(tenant.id, patient?.id);
  const [form, setForm] = useState({
    lastName: patient?.lastName ?? '',
    firstName: patient?.firstName ?? '',
    middleName: patient?.middleName ?? '',
    dateOfBirth: patient?.dateOfBirth ?? '',
    gender: patient?.gender ?? '',
    phone: patient?.phone ?? '',
    email: patient?.email ?? '',
    address: patient?.address ?? '',
    preferredLanguage: patient?.preferredLanguage ?? 'hy-AM',
    emergencyContact: patient?.emergencyContact ?? '',
    source: patient?.source ?? '',
  });
  const fieldError = useFieldError(save.error);
  const set = (key: keyof typeof form) => (value: string) => {
    setForm((f) => ({ ...f, [key]: value }));
    save.reset();
  };
  const readOnly = patient ? !canUpdate || patient.isArchived : false;
  const empty = { value: '', label: '—' };

  return (
    <form
      className="max-w-3xl space-y-4"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(
          {
            firstName: form.firstName,
            lastName: form.lastName,
            middleName: form.middleName || null,
            dateOfBirth: form.dateOfBirth || null,
            gender: form.gender || null,
            phone: form.phone || null,
            email: form.email || null,
            address: form.address || null,
            preferredLanguage: form.preferredLanguage,
            emergencyContact: form.emergencyContact || null,
            source: form.source || null,
          },
          { onSuccess: (saved) => !patient && void navigate(`../${saved.id}`, { relative: 'path', replace: true }) },
        );
      }}
    >
      <Link to=".." relative="path" className="text-sm text-teal-700 hover:underline">
        ← {t('patient.backToList')}
      </Link>
      <h2 className="text-lg font-semibold" data-testid="patient-title">
        {patient ? `№${patient.patientNumber} ${patient.lastName} ${patient.firstName}` : t('patient.new')}
      </h2>
      {patient?.isArchived && <Notice>{t('patient.archivedNotice')}</Notice>}
      <div className="grid gap-4 sm:grid-cols-3">
        <TextField label={t('patient.lastName')} name="lastName" value={form.lastName} onChange={set('lastName')} error={fieldError('lastName')} readOnly={readOnly} required />
        <TextField label={t('patient.firstName')} name="firstName" value={form.firstName} onChange={set('firstName')} error={fieldError('firstName')} readOnly={readOnly} required />
        <TextField label={t('patient.middleName')} name="middleName" value={form.middleName} onChange={set('middleName')} error={fieldError('middleName')} readOnly={readOnly} />
        <TextField label={t('patient.dateOfBirth')} name="dateOfBirth" type="date" value={form.dateOfBirth} onChange={set('dateOfBirth')} error={fieldError('dateOfBirth')} readOnly={readOnly} />
        <SelectField
          label={t('patient.gender')}
          name="gender"
          value={form.gender}
          onChange={set('gender')}
          disabled={readOnly}
          error={fieldError('gender')}
          options={[empty, ...genders.map((g) => ({ value: g, label: t(`gender.${g}`) }))]}
        />
        <SelectField
          label={t('patient.preferredLanguage')}
          name="preferredLanguage"
          value={form.preferredLanguage}
          onChange={set('preferredLanguage')}
          disabled={readOnly}
          error={fieldError('preferredLanguage')}
          options={languages.map((l) => ({ value: l, label: t(`clinic.locale.${l}`) }))}
        />
        <TextField label={t('patient.phone')} name="phone" type="tel" value={form.phone} onChange={set('phone')} error={fieldError('phone')} readOnly={readOnly} hint={t('patient.phoneHint')} />
        <TextField label={t('patient.email')} name="email" type="email" value={form.email} onChange={set('email')} error={fieldError('email')} readOnly={readOnly} />
        <SelectField
          label={t('patient.source')}
          name="source"
          value={form.source}
          onChange={set('source')}
          disabled={readOnly}
          error={fieldError('source')}
          options={[empty, ...sources.map((s) => ({ value: s, label: t(`source.${s}`) }))]}
        />
      </div>
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField label={t('patient.address')} name="address" value={form.address} onChange={set('address')} error={fieldError('address')} readOnly={readOnly} />
        <TextField
          label={t('patient.emergencyContact')}
          name="emergencyContact"
          value={form.emergencyContact}
          onChange={set('emergencyContact')}
          error={fieldError('emergencyContact')}
          readOnly={readOnly}
        />
      </div>
      {!patient && <DuplicateHint firstName={form.firstName} lastName={form.lastName} dateOfBirth={form.dateOfBirth} phone={form.phone} />}
      <FormError error={save.error ?? setArchived.error} fields={fields} />
      <div className="flex flex-wrap items-center gap-3">
        {!readOnly && <PrimaryButton disabled={save.isPending}>{t('common.save')}</PrimaryButton>}
        {save.isSuccess && (
          <span role="status" className="text-sm text-teal-700">
            {t('common.saved')}
          </span>
        )}
        {patient && canArchive && (
          <span className="ml-auto">
            <SecondaryButton disabled={setArchived.isPending} onClick={() => setArchived.mutate(!patient.isArchived)}>
              {patient.isArchived ? t('patient.restore') : t('patient.archive')}
            </SecondaryButton>
          </span>
        )}
      </div>
    </form>
  );
}

function PublicServicesNumberForm({ patient, initial }: { patient: Patient; initial: string }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canUpdate } = usePatientPermissions();
  const save = useSetPublicServicesNumber(tenant.id, patient.id);
  const [value, setValue] = useState(initial);
  const fieldError = useFieldError(save.error);
  const editable = canUpdate && !patient.isArchived;
  return (
    <form
      className="flex flex-wrap items-end gap-3"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(value.trim() === '' ? null : value);
      }}
    >
      <div className="w-56">
        <TextField label={t('patient.psn')} name="publicServicesNumber" inputMode="numeric" value={value} onChange={setValue} error={fieldError('publicServicesNumber')} readOnly={!editable} />
      </div>
      {editable && <PrimaryButton disabled={save.isPending}>{t('common.save')}</PrimaryButton>}
      {save.isSuccess && (
        <span role="status" className="text-sm text-teal-700">
          {t('common.saved')}
        </span>
      )}
    </form>
  );
}

/** ՀԾՀ (v2.1 §2.1): shown only after a click, only with Patients.ReadPublicServicesNumber. */
function PublicServicesNumberSection({ patient }: { patient: Patient }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const [shown, setShown] = useState(false);
  const current = usePublicServicesNumber(tenant.id, patient.id, shown);

  return (
    <section className="max-w-3xl space-y-3 rounded-lg bg-white p-4 ring-1 ring-slate-200" aria-labelledby="psn-title">
      <h3 id="psn-title" className="font-semibold">
        {t('patient.psn')}
      </h3>
      <p className="text-sm text-slate-500">{t('patient.psnHint')}</p>
      {!shown ? (
        <div className="flex items-center gap-3">
          <span className="text-sm">{patient.hasPublicServicesNumber ? t('patient.psnRecorded') : t('patient.psnMissing')}</span>
          <SecondaryButton onClick={() => setShown(true)}>{patient.hasPublicServicesNumber ? t('patient.psnShow') : t('patient.psnAdd')}</SecondaryButton>
        </div>
      ) : current.isPending ? (
        <Loading />
      ) : current.isError ? (
        <ErrorState onRetry={() => void current.refetch()} />
      ) : (
        <PublicServicesNumberForm patient={patient} initial={current.data.publicServicesNumber ?? ''} />
      )}
    </section>
  );
}

function PatientView({ patientId }: { patientId: string }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canSeePublicServicesNumber } = usePatientPermissions();
  const patient = usePatient(tenant.id, patientId);
  if (patient.isPending) return <Loading />;
  if (patient.isError) return <ErrorState onRetry={() => void patient.refetch()} />;
  return (
    <div className="mt-4 space-y-8">
      <PatientForm key={`${patient.data.id}-${patient.data.isArchived}`} patient={patient.data} />
      {canSeePublicServicesNumber && <PublicServicesNumberSection patient={patient.data} />}
      <p className="text-xs text-slate-500">{t('patient.createdAt', { date: formatDateTime(patient.data.createdAtUtc, i18n.language, tenant.timeZoneId) })}</p>
    </div>
  );
}

export function PatientPage() {
  const { t } = useTranslation();
  const { patientId = '' } = useParams();
  const { canCreate } = usePatientPermissions();
  return (
    <Section section="patients">
      {patientId === 'new' ? (
        canCreate ? (
          <div className="mt-4">
            <PatientForm />
          </div>
        ) : (
          <Notice>{t('forbidden')}</Notice>
        )
      ) : (
        <PatientView patientId={patientId} />
      )}
    </Section>
  );
}
