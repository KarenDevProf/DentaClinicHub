import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useParams } from 'react-router';
import { ApiError } from '../../api/client';
import { type Encounter, type NoteSections, useEncounter, useEncounterActions } from '../../api/encounters';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { PrimaryButton, SecondaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading, Notice } from '../../components/States';
import { DentalChart } from './DentalChart';
import { PatientFiles } from './PatientFiles';
import { MedicalAlerts } from './MedicalAlerts';
import { useClinicalPermissions } from './permissions';
import { TreatmentSection } from './TreatmentSection';

const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';
const noteSections = ['complaints', 'historyOfPresentIllness', 'examination', 'recommendations'] as const;
type SectionName = (typeof noteSections)[number];
type Form = Record<SectionName, string>;

const toForm = (s: NoteSections): Form => ({
  complaints: s.complaints ?? '',
  historyOfPresentIllness: s.historyOfPresentIllness ?? '',
  examination: s.examination ?? '',
  recommendations: s.recommendations ?? '',
});
const toSections = (f: Form): NoteSections => ({
  complaints: f.complaints.trim() || null,
  historyOfPresentIllness: f.historyOfPresentIllness.trim() || null,
  examination: f.examination.trim() || null,
  recommendations: f.recommendations.trim() || null,
});

/** The doctor's visit screen (task 4.2): warnings, the clinical note (draft → final → corrections) and "Complete visit". */
export function EncounterPage() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { encounterId = '' } = useParams();
  const { canReadMedical } = useClinicalPermissions();
  const encounter = useEncounter(tenant.id, encounterId);
  if (!canReadMedical) return <Notice>{t('forbidden')}</Notice>;
  if (encounter.isPending) return <Loading />;
  if (encounter.isError) return <ErrorState onRetry={() => void encounter.refetch()} />;
  return <EncounterView e={encounter.data} />;
}

function EncounterView({ e }: { e: Encounter }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const note = e.note;
  return (
    <div className="mt-4 max-w-3xl space-y-4">
      <Link to={`/t/${tenant.id}/patients/${e.patientId}?tab=encounters`} className="text-sm text-teal-700 hover:underline">
        ← №{e.patientNumber} {e.patientName}
      </Link>
      <h2 className="text-lg font-semibold" data-testid="encounter-title">
        {t('encounter.title')} · {formatDateTime(e.appointmentStartAtUtc, i18n.language, tenant.timeZoneId)}
      </h2>
      <p className="text-sm text-slate-600" data-testid="encounter-status">
        {e.doctorName} · {t(`encounter.status.${e.status}`)} · {t(`encounter.noteStatus.${note.status}`)}
      </p>
      <MedicalAlerts patientId={e.patientId} />
      {note.status === 'Draft' ? <DraftEditor key={note.draftVersion} e={e} /> : <FinalNote key={note.revisions.length} e={e} />}
      <TreatmentSection e={e} />
      <section className={`${cardClass} space-y-2`}>
        <h3 className="font-medium">{t('chart.title')}</h3>
        <DentalChart patientId={e.patientId} encounterId={e.status === 'Open' ? e.id : undefined} editable={e.status === 'Open'} />
      </section>
      <section className={`${cardClass} space-y-2`}>
        <h3 className="font-medium">{t('files.title')}</h3>
        <PatientFiles patientId={e.patientId} encounterId={e.id} editable={e.status === 'Open'} />
      </section>
      <CompleteVisit e={e} />
    </div>
  );
}

function SectionFields({ form, setForm, readOnly, fieldError }: { form: Form; setForm: (f: Form) => void; readOnly: boolean; fieldError: (f: string) => string | undefined }) {
  const { t } = useTranslation();
  return (
    <>
      {noteSections.map((name) => (
        <div key={name}>
          <label htmlFor={`field-note-${name}`} className="block text-sm font-medium text-slate-700">
            {t(`encounter.section.${name}`)}
          </label>
          <textarea
            id={`field-note-${name}`}
            value={form[name]}
            maxLength={4000}
            rows={name === 'examination' ? 5 : 3}
            readOnly={readOnly}
            onChange={(ev) => setForm({ ...form, [name]: ev.target.value })}
            className="mt-1 block w-full rounded-md border border-slate-300 px-3 py-2 text-sm read-only:bg-slate-50"
          />
          {fieldError(name) && <p className="mt-1 text-sm text-red-700">{fieldError(name)}</p>}
        </div>
      ))}
    </>
  );
}

function NoteError({ error }: { error: unknown }) {
  const { t } = useTranslation();
  if (!error || (error instanceof ApiError && error.field && [...noteSections, 'reason'].includes(error.field))) return null;
  let text = t('common.saveFailed');
  if (error instanceof ApiError && error.code === 'CONCURRENT_CHANGE') text = t('encounter.conflict');
  else if (error instanceof ApiError && error.code) text = t(`encounter.error.${error.code}`, { defaultValue: t(`validation.${error.code}`, { defaultValue: text }) });
  return (
    <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
      {text}
    </p>
  );
}

/** A draft is saved with the version it was opened on; finalizing saves unsaved text first, then locks the note. */
function DraftEditor({ e }: { e: Encounter }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canWriteMedical, canFinalizeMedical } = useClinicalPermissions();
  const { saveDraft, finalize } = useEncounterActions(tenant.id, e.id);
  const [form, setForm] = useState(() => toForm(e.note.sections));
  const [saved, setSaved] = useState(false);
  const dirty = JSON.stringify(toSections(form)) !== JSON.stringify(toSections(toForm(e.note.sections)));
  const error = saveDraft.error ?? finalize.error;
  const fieldError = useFieldError(error);
  const editable = canWriteMedical && e.status === 'Open';
  const busy = saveDraft.isPending || finalize.isPending;

  const finalizeNote = async () => {
    let version: number | string = e.note.draftVersion;
    if (dirty) version = (await saveDraft.mutateAsync({ basedOnVersion: version, sections: toSections(form) })).note.draftVersion;
    await finalize.mutateAsync({ basedOnVersion: version });
  };

  return (
    <form
      className={`${cardClass} space-y-3`}
      aria-label={t('encounter.note')}
      onSubmit={(ev) => {
        ev.preventDefault();
        saveDraft.mutate({ basedOnVersion: e.note.draftVersion, sections: toSections(form) }, { onSuccess: () => setSaved(true) });
      }}
    >
      <h3 className="font-medium">{t('encounter.note')}</h3>
      <SectionFields form={form} setForm={(f) => { setForm(f); setSaved(false); }} readOnly={!editable} fieldError={fieldError} />
      <NoteError error={error} />
      {saved && !dirty && (
        <p role="status" className="text-sm text-teal-800">
          {t('encounter.draftSaved')}
        </p>
      )}
      {editable && (
        <div className="flex flex-wrap gap-2">
          <PrimaryButton disabled={busy || !dirty}>{t('encounter.saveDraft')}</PrimaryButton>
          {canFinalizeMedical && (
            <SecondaryButton disabled={busy} onClick={() => void finalizeNote().catch(() => undefined)}>
              {t('encounter.finalize')}
            </SecondaryButton>
          )}
        </div>
      )}
      {editable && <p className="text-xs text-slate-500">{t('encounter.finalizeHint')}</p>}
    </form>
  );
}

/** A final note is read-only; a correction is a new revision with a reason, earlier revisions stay visible. */
function FinalNote({ e }: { e: Encounter }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canFinalizeMedical } = useClinicalPermissions();
  const { amend } = useEncounterActions(tenant.id, e.id);
  const [amending, setAmending] = useState(false);
  const [form, setForm] = useState(() => toForm(e.note.sections));
  const [reason, setReason] = useState('');
  const fieldError = useFieldError(amend.error);

  return (
    <section className={`${cardClass} space-y-3`} aria-label={t('encounter.note')}>
      <h3 className="font-medium">{t('encounter.note')}</h3>
      <p className="text-xs text-slate-500">
        {t('encounter.finalizedBy', {
          name: e.note.finalizedBy ?? '—',
          date: e.note.finalizedAtUtc ? formatDateTime(e.note.finalizedAtUtc, i18n.language, tenant.timeZoneId) : '',
        })}
      </p>
      {!amending && <SectionsView sections={e.note.sections} />}
      {!amending && canFinalizeMedical && <SecondaryButton onClick={() => setAmending(true)}>{t('encounter.amend')}</SecondaryButton>}
      {amending && (
        <form
          className="space-y-3"
          onSubmit={(ev) => {
            ev.preventDefault();
            amend.mutate({ reason, sections: toSections(form) });
          }}
        >
          <SectionFields form={form} setForm={setForm} readOnly={false} fieldError={fieldError} />
          <TextField label={t('encounter.amendReason')} name="amend-reason" value={reason} onChange={setReason} required error={fieldError('reason')} />
          <NoteError error={amend.error} />
          <div className="flex gap-2">
            <PrimaryButton disabled={amend.isPending}>{t('encounter.saveAmendment')}</PrimaryButton>
            <SecondaryButton onClick={() => setAmending(false)}>{t('common.cancel')}</SecondaryButton>
          </div>
        </form>
      )}
      {e.note.revisions.length > 1 && (
        <details>
          <summary className="cursor-pointer text-sm text-teal-700">{t('encounter.revisions', { n: e.note.revisions.length })}</summary>
          <ol className="mt-2 space-y-3" data-testid="note-revisions">
            {e.note.revisions.map((r) => (
              <li key={r.number} className="border-l-2 border-slate-200 pl-3 text-sm">
                <p className="text-xs text-slate-500">
                  {t('encounter.revision', { number: r.number, name: r.author ?? '—', date: formatDateTime(r.createdAtUtc, i18n.language, tenant.timeZoneId) })}
                  {r.reason && ` · ${t('encounter.reason')}: ${r.reason}`}
                </p>
                <SectionsView sections={r.sections} />
              </li>
            ))}
          </ol>
        </details>
      )}
    </section>
  );
}

function SectionsView({ sections }: { sections: NoteSections }) {
  const { t } = useTranslation();
  return (
    <dl className="space-y-2 text-sm">
      {noteSections
        .filter((name) => sections[name])
        .map((name) => (
          <div key={name}>
            <dt className="font-medium text-slate-700">{t(`encounter.section.${name}`)}</dt>
            <dd className="whitespace-pre-wrap">{sections[name]}</dd>
          </div>
        ))}
    </dl>
  );
}

/** Completing needs a final note: the button says so up front, the server enforces it. */
function CompleteVisit({ e }: { e: Encounter }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canRunVisit } = useClinicalPermissions();
  const { complete } = useEncounterActions(tenant.id, e.id);
  if (e.status !== 'Open' || !canRunVisit) return null;
  const ready = e.note.status !== 'Draft';
  return (
    <div className="space-y-2">
      <PrimaryButton type="button" disabled={!ready || complete.isPending} onClick={() => complete.mutate(e.appointmentId)}>
        {t('encounter.complete')}
      </PrimaryButton>
      {!ready && <p className="text-xs text-slate-500">{t('encounter.completeHint')}</p>}
      <NoteError error={complete.error} />
    </div>
  );
}
