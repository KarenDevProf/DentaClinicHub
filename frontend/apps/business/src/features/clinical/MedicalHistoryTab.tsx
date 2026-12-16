import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { Patient } from '../../api/patients';
import { type MedicalHistory, useMedicalHistory, useMedicalHistoryVersions, useSaveMedicalHistory } from '../../api/medicalHistory';
import { ApiError } from '../../api/client';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { PrimaryButton, SecondaryButton, SelectField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { MedicalAlerts } from './MedicalAlerts';
import { useClinicalPermissions } from './permissions';

const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';
const textFields = ['allergies', 'chronicConditions', 'medications', 'contraindications', 'notes'] as const;
type TextFieldName = (typeof textFields)[number];
const maxLength: Record<TextFieldName, number> = { allergies: 1000, contraindications: 1000, chronicConditions: 4000, medications: 4000, notes: 4000 };

/** The "Medical history" tab (task 4.1): the current version, a form that saves a new one, and every earlier version. */
export function MedicalHistoryTab({ patient }: { patient: Patient }) {
  const tenant = useCurrentTenant();
  const history = useMedicalHistory(tenant.id, patient.id);
  if (history.isPending) return <Loading />;
  if (history.isError) return <ErrorState onRetry={() => void history.refetch()} />;
  return (
    <div className="max-w-3xl space-y-4">
      <MedicalAlerts patientId={patient.id} />
      <HistoryForm key={history.data.version} patient={patient} current={history.data} />
      <Versions patientId={patient.id} />
    </div>
  );
}

function HistoryForm({ patient, current }: { patient: Patient; current: MedicalHistory }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canWriteMedical } = useClinicalPermissions();
  const save = useSaveMedicalHistory(tenant.id, patient.id);
  const fieldError = useFieldError(save.error);
  const editable = canWriteMedical && !patient.isArchived;
  const [form, setForm] = useState({
    allergies: current.allergies ?? '',
    noKnownAllergies: current.noKnownAllergies,
    chronicConditions: current.chronicConditions ?? '',
    medications: current.medications ?? '',
    contraindications: current.contraindications ?? '',
    pregnancy: current.pregnancy,
    notes: current.notes ?? '',
  });
  const conflict = save.error instanceof ApiError && save.error.code === 'CONCURRENT_CHANGE';

  return (
    <form
      className={`${cardClass} space-y-3`}
      aria-label={t('medical.title')}
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate({
          basedOnVersion: current.version,
          allergies: form.allergies.trim() || null,
          noKnownAllergies: form.noKnownAllergies,
          chronicConditions: form.chronicConditions.trim() || null,
          medications: form.medications.trim() || null,
          contraindications: form.contraindications.trim() || null,
          pregnancy: form.pregnancy,
          notes: form.notes.trim() || null,
        });
      }}
    >
      <p className="text-sm text-slate-600" data-testid="medical-version">
        {current.version === 0
          ? t('medical.notRecorded')
          : t('medical.savedBy', {
              version: current.version,
              name: current.savedBy ?? '—',
              date: current.savedAtUtc ? formatDateTime(current.savedAtUtc, i18n.language, tenant.timeZoneId) : '',
            })}
      </p>
      <MedicalText name="allergies" value={form.allergies} readOnly={!editable || form.noKnownAllergies} error={fieldError('allergies')}
        onChange={(v) => setForm({ ...form, allergies: v })} />
      <label className="flex items-center gap-2 text-sm">
        <input
          type="checkbox"
          checked={form.noKnownAllergies}
          disabled={!editable || form.allergies.trim() !== ''}
          onChange={(e) => setForm({ ...form, noKnownAllergies: e.target.checked })}
        />
        {t('medical.noKnownAllergies')}
      </label>
      {fieldError('noKnownAllergies') && <p className="text-sm text-red-700">{fieldError('noKnownAllergies')}</p>}
      {(['contraindications', 'chronicConditions', 'medications'] as const).map((name) => (
        <MedicalText key={name} name={name} value={form[name]} readOnly={!editable} error={fieldError(name)} onChange={(v) => setForm({ ...form, [name]: v })} />
      ))}
      <div className="max-w-xs">
        <SelectField
          label={t('medical.field.pregnancy')}
          name="pregnancy"
          value={form.pregnancy}
          onChange={(v) => setForm({ ...form, pregnancy: v })}
          disabled={!editable}
          error={fieldError('pregnancy')}
          options={['Unknown', 'No', 'Yes'].map((v) => ({ value: v, label: t(`medical.pregnancy.${v}`) }))}
        />
      </div>
      <MedicalText name="notes" value={form.notes} readOnly={!editable} error={fieldError('notes')} onChange={(v) => setForm({ ...form, notes: v })} />
      {save.error !== null && !(save.error instanceof ApiError && save.error.field) && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
          {conflict ? t('medical.conflict') : t('common.saveFailed')}
        </p>
      )}
      {save.isSuccess && (
        <p role="status" className="text-sm text-teal-800">
          {t('medical.saved')}
        </p>
      )}
      {editable && <PrimaryButton disabled={save.isPending}>{t('medical.save')}</PrimaryButton>}
    </form>
  );
}

function MedicalText({ name, value, onChange, readOnly, error }: { name: TextFieldName; value: string; onChange: (v: string) => void; readOnly: boolean; error?: string | undefined }) {
  const { t } = useTranslation();
  return (
    <div>
      <label htmlFor={`field-medical-${name}`} className="block text-sm font-medium text-slate-700">
        {t(`medical.field.${name}`)}
      </label>
      <textarea
        id={`field-medical-${name}`}
        value={value}
        maxLength={maxLength[name]}
        rows={name === 'notes' ? 3 : 2}
        readOnly={readOnly}
        onChange={(e) => onChange(e.target.value)}
        className="mt-1 block w-full rounded-md border border-slate-300 px-3 py-2 text-sm read-only:bg-slate-50"
      />
      {error && <p className="mt-1 text-sm text-red-700">{error}</p>}
    </div>
  );
}

/** Earlier versions stay readable: who changed what and when (no hidden edits). */
function Versions({ patientId }: { patientId: string }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const [open, setOpen] = useState(false);
  const versions = useMedicalHistoryVersions(tenant.id, patientId, open);
  return (
    <section className="space-y-2">
      <SecondaryButton onClick={() => setOpen(!open)}>{open ? t('medical.hideVersions') : t('medical.showVersions')}</SecondaryButton>
      {open && versions.data && (
        <ol className="space-y-2" aria-label={t('medical.versions')}>
          {versions.data.map((v) => (
            <li key={v.version} className={`${cardClass} text-sm`} data-testid="medical-history-version">
              <p className="font-medium">
                {t('medical.savedBy', {
                  version: v.version,
                  name: v.savedBy ?? '—',
                  date: v.savedAtUtc ? formatDateTime(v.savedAtUtc, i18n.language, tenant.timeZoneId) : '',
                })}
              </p>
              <dl className="mt-1 grid grid-cols-[12rem_1fr] gap-x-3 gap-y-1 text-slate-700">
                {textFields.map((f) => (
                  <Row key={f} label={t(`medical.field.${f}`)} value={v[f] ?? (f === 'allergies' && v.noKnownAllergies ? t('medical.noKnownAllergies') : '—')} />
                ))}
                <Row label={t('medical.field.pregnancy')} value={t(`medical.pregnancy.${v.pregnancy}`)} />
              </dl>
            </li>
          ))}
        </ol>
      )}
    </section>
  );
}

function Row({ label, value }: { label: string; value: string }) {
  return (
    <>
      <dt className="text-slate-500">{label}</dt>
      <dd className="whitespace-pre-line">{value}</dd>
    </>
  );
}
