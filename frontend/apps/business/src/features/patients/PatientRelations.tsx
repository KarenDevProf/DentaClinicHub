import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { ApiError } from '../../api/client';
import {
  type Guardian,
  useActivity,
  useConsentActions,
  useConsents,
  useConsentTemplates,
  useGuardianActions,
  useGuardians,
  useNoteActions,
  useNotes,
} from '../../api/patientRelations';
import { type Patient, usePatientSearch } from '../../api/patients';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { usePatientPermissions } from './permissions';

const relationships = ['Mother', 'Father', 'LegalGuardian', 'Grandparent', 'Other'] as const;
const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';

/** Server error codes of this screen; texts specific to representatives and consents win over the generic ones. */
function useErrorText() {
  const { t } = useTranslation();
  return (error: unknown): string | undefined => {
    if (!error) return undefined;
    if (!(error instanceof ApiError) || !error.code) return t('common.saveFailed');
    return t(`relations.error.${error.code}`, { defaultValue: t(`validation.${error.code}`, { defaultValue: t('common.saveFailed') }) });
  };
}

function ErrorText({ error }: { error: unknown }) {
  const text = useErrorText()(error);
  return text ? (
    <p role="alert" className="text-sm text-red-700">
      {text}
    </p>
  ) : null;
}

function useEditable(patient: Patient) {
  const { canUpdate } = usePatientPermissions();
  return canUpdate && !patient.isArchived;
}

// ---- Representatives ----

/** A representative is another card of this clinic (an adult) or just a name and phone. */
function AddGuardianForm({ patient }: { patient: Patient }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { add } = useGuardianActions(tenant.id, patient.id);
  const [mode, setMode] = useState<'card' | 'name'>('card');
  const [search, setSearch] = useState('');
  const [chosen, setChosen] = useState<{ id: string; name: string } | null>(null);
  const [name, setName] = useState('');
  const [phone, setPhone] = useState('');
  const [relationship, setRelationship] = useState<string>('Mother');
  const found = usePatientSearch(tenant.id, search.trim(), false, 1);
  const candidates = search.trim().length >= 2 ? (found.data?.items ?? []).filter((p) => p.id !== patient.id).slice(0, 5) : [];

  return (
    <form
      className={`${cardClass} space-y-3`}
      aria-label={t('relations.guardianAdd')}
      onSubmit={(e) => {
        e.preventDefault();
        add.mutate(
          mode === 'card' ? { guardianPatientId: chosen?.id ?? null, name: null, phone: null, relationship } : { guardianPatientId: null, name, phone: phone || null, relationship },
          {
            onSuccess: () => {
              setChosen(null);
              setSearch('');
              setName('');
              setPhone('');
            },
          },
        );
      }}
    >
      <h4 className="font-medium">{t('relations.guardianAdd')}</h4>
      <div className="flex gap-4 text-sm">
        {(['card', 'name'] as const).map((m) => (
          <label key={m} className="flex items-center gap-1">
            <input type="radio" name="guardian-mode" checked={mode === m} onChange={() => setMode(m)} />
            {t(`relations.mode.${m}`)}
          </label>
        ))}
      </div>
      {mode === 'card' ? (
        chosen ? (
          <p className="flex items-center gap-3 text-sm">
            <span data-testid="guardian-chosen">{chosen.name}</span>
            <SecondaryButton onClick={() => setChosen(null)}>{t('relations.change')}</SecondaryButton>
          </p>
        ) : (
          <div>
            <TextField label={t('relations.findCard')} name="guardianSearch" value={search} onChange={setSearch} hint={t('relations.findCardHint')} />
            <ul className="mt-2 space-y-1">
              {candidates.map((p) => (
                <li key={p.id}>
                  <button type="button" className="text-sm text-teal-700 hover:underline" onClick={() => setChosen({ id: p.id, name: `№${p.patientNumber} ${p.fullName}` })}>
                    №{p.patientNumber} {p.fullName}
                    {p.phone && `, ${p.phone}`}
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )
      ) : (
        <div className="grid gap-3 sm:grid-cols-2">
          <TextField label={t('relations.guardianName')} name="guardianName" value={name} onChange={setName} required />
          <TextField label={t('patient.phone')} name="guardianPhone" type="tel" value={phone} onChange={setPhone} hint={t('patient.phoneHint')} />
        </div>
      )}
      <div className="w-56">
        <SelectField
          label={t('relations.relationship')}
          name="relationship"
          value={relationship}
          onChange={setRelationship}
          disabled={false}
          error={undefined}
          options={relationships.map((r) => ({ value: r, label: t(`relationship.${r}`) }))}
        />
      </div>
      <ErrorText error={add.error} />
      <PrimaryButton disabled={add.isPending || (mode === 'card' && !chosen)}>{t('relations.guardianSave')}</PrimaryButton>
    </form>
  );
}

function ConfirmAuthorityForm({ patient, guardian }: { patient: Patient; guardian: Guardian }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { confirm } = useGuardianActions(tenant.id, patient.id);
  const [document, setDocument] = useState('');
  return (
    <form
      className="mt-2 flex flex-wrap items-end gap-3"
      onSubmit={(e) => {
        e.preventDefault();
        confirm.mutate({ guardianId: guardian.id, document });
      }}
    >
      <div className="w-72">
        <TextField label={t('relations.authorityDocument')} name={`authority-${guardian.id}`} value={document} onChange={setDocument} hint={t('relations.authorityHint')} required />
      </div>
      <PrimaryButton disabled={confirm.isPending}>{t('relations.confirmAuthority')}</PrimaryButton>
      <ErrorText error={confirm.error} />
    </form>
  );
}

export function GuardiansTab({ patient }: { patient: Patient }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const editable = useEditable(patient);
  const guardians = useGuardians(tenant.id, patient.id);
  const { remove } = useGuardianActions(tenant.id, patient.id);
  if (guardians.isPending) return <Loading />;
  if (guardians.isError) return <ErrorState onRetry={() => void guardians.refetch()} />;

  return (
    <div className="max-w-3xl space-y-4">
      <p className="text-sm text-slate-600">{patient.isMinor ? t('relations.guardiansMinor') : t('relations.guardiansAdult')}</p>
      {guardians.data.length === 0 && <p className="text-sm text-slate-500">{t('relations.guardiansEmpty')}</p>}
      <ul className="space-y-3">
        {guardians.data.map((g) => (
          <li key={g.id} className={cardClass} data-testid="guardian">
            <div className="flex flex-wrap items-center gap-3">
              <span className="font-medium">
                {g.guardianPatientId ? (
                  <Link to={`../${g.guardianPatientId}`} relative="path" className="text-teal-700 hover:underline">
                    №{g.guardianPatientNumber} {g.displayName}
                  </Link>
                ) : (
                  g.displayName
                )}
              </span>
              <span className="text-sm text-slate-600">{t(`relationship.${g.relationship}`)}</span>
              {g.phone && <span className="text-sm text-slate-600">{g.phone}</span>}
              {editable && (
                <span className="ml-auto">
                  <SecondaryButton disabled={remove.isPending} onClick={() => remove.mutate(g.id)}>
                    {t('relations.remove')}
                  </SecondaryButton>
                </span>
              )}
            </div>
            {g.isAuthorityConfirmed && g.authorityConfirmedAtUtc ? (
              <p className="mt-1 text-sm text-teal-800">
                {t('relations.authorityConfirmed', {
                  document: g.authorityDocument,
                  date: formatDateTime(g.authorityConfirmedAtUtc, i18n.language, tenant.timeZoneId),
                })}
              </p>
            ) : (
              <>
                <p className="mt-1 text-sm text-amber-800">{t('relations.authorityMissing')}</p>
                {editable && <ConfirmAuthorityForm patient={patient} guardian={g} />}
              </>
            )}
          </li>
        ))}
      </ul>
      <ErrorText error={remove.error} />
      {editable && patient.isMinor && guardians.data.length < 4 && <AddGuardianForm patient={patient} />}
    </div>
  );
}

// ---- Consents ----

function RecordConsentForm({ patient }: { patient: Patient }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const guardians = useGuardians(tenant.id, patient.id);
  const { record } = useConsentActions(tenant.id, patient.id);
  const signers = (guardians.data ?? []).filter((g) => g.isAuthorityConfirmed);
  const [guardianId, setGuardianId] = useState('');
  const signer = guardianId || signers[0]?.id || '';

  return (
    <form
      className="flex flex-wrap items-end gap-3"
      onSubmit={(e) => {
        e.preventDefault();
        record.mutate(patient.isMinor ? signer || null : null);
      }}
    >
      {patient.isMinor &&
        (signers.length === 0 ? (
          <p className="text-sm text-amber-800">{t('relations.consentNeedsGuardian')}</p>
        ) : (
          <div className="w-72">
            <SelectField
              label={t('relations.signedBy')}
              name="consentGuardian"
              value={signer}
              onChange={setGuardianId}
              disabled={false}
              error={undefined}
              options={signers.map((g) => ({ value: g.id, label: `${g.displayName} (${t(`relationship.${g.relationship}`)})` }))}
            />
          </div>
        ))}
      {(!patient.isMinor || signers.length > 0) && <PrimaryButton disabled={record.isPending}>{t('relations.recordConsent')}</PrimaryButton>}
      <ErrorText error={record.error} />
    </form>
  );
}

export function ConsentsTab({ patient }: { patient: Patient }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const editable = useEditable(patient);
  const consents = useConsents(tenant.id, patient.id);
  const templates = useConsentTemplates(tenant.id);
  const { revoke } = useConsentActions(tenant.id, patient.id);
  const template = templates.data?.find((x) => x.kind === 'PersonalData');
  const language = i18n.language.slice(0, 2);
  if (consents.isPending) return <Loading />;
  if (consents.isError) return <ErrorState onRetry={() => void consents.refetch()} />;

  return (
    <div className="max-w-3xl space-y-4">
      <section className={`${cardClass} space-y-3`} aria-labelledby="consent-template-title">
        <h4 id="consent-template-title" className="font-medium">
          {t('relations.consentPersonalData')}
        </h4>
        {template && (
          <>
            {template.isDraft && (
              <p role="note" className="rounded-md border border-amber-200 bg-amber-50 p-2 text-sm text-amber-900">
                {t('relations.templateDraft')}
              </p>
            )}
            <details>
              <summary className="cursor-pointer text-sm text-teal-700">{t('relations.templateText', { version: template.version })}</summary>
              <p className="mt-2 whitespace-pre-line text-sm text-slate-700">{template.text[language] ?? template.text.hy}</p>
            </details>
          </>
        )}
        <p className="text-sm text-slate-600">{t('relations.consentPaperHint')}</p>
        {editable && <RecordConsentForm patient={patient} />}
      </section>
      {consents.data.length === 0 ? (
        <p className="text-sm text-slate-500">{t('relations.consentsEmpty')}</p>
      ) : (
        <ul className="space-y-2">
          {consents.data.map((c) => (
            <li key={c.id} className={`${cardClass} text-sm`} data-testid="consent">
              <div className="flex flex-wrap items-center gap-3">
                <span className={c.isActive ? 'font-medium text-teal-800' : 'text-slate-500'}>{c.isActive ? t('relations.consentActive') : t('relations.consentRevoked')}</span>
                <span>{formatDateTime(c.givenAtUtc, i18n.language, tenant.timeZoneId)}</span>
                <span className="text-slate-600">{t('relations.templateVersion', { version: c.templateVersion })}</span>
                {!c.isCurrentVersion && c.isActive && <span className="text-amber-800">{t('relations.oldVersion')}</span>}
                {editable && c.isActive && (
                  <span className="ml-auto">
                    <SecondaryButton disabled={revoke.isPending} onClick={() => revoke.mutate(c.id)}>
                      {t('relations.revoke')}
                    </SecondaryButton>
                  </span>
                )}
              </div>
              <p className="mt-1 text-slate-600">
                {c.signedBy ? t('relations.signedByGuardian', { name: c.signedBy }) : t('relations.signedByPatient')}
                {c.recordedBy && ` · ${t('relations.recordedBy', { name: c.recordedBy })}`}
                {c.revokedAtUtc && ` · ${t('relations.revokedAt', { date: formatDateTime(c.revokedAtUtc, i18n.language, tenant.timeZoneId), name: c.revokedBy ?? '—' })}`}
              </p>
            </li>
          ))}
        </ul>
      )}
      <ErrorText error={revoke.error} />
    </div>
  );
}

// ---- Notes ----

function NoteText({ label, name, value, onChange }: { label: string; name: string; value: string; onChange: (value: string) => void }) {
  return (
    <div>
      <label htmlFor={`field-${name}`} className="block text-sm font-medium text-slate-700">
        {label}
      </label>
      <textarea
        id={`field-${name}`}
        value={value}
        maxLength={2000}
        rows={3}
        required
        onChange={(e) => onChange(e.target.value)}
        className="mt-1 block w-full rounded-md border border-slate-300 px-3 py-2 text-sm"
      />
    </div>
  );
}

function EditNoteForm({ patient, noteId, initial, onDone }: { patient: Patient; noteId: string; initial: string; onDone: () => void }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { edit } = useNoteActions(tenant.id, patient.id);
  const [text, setText] = useState(initial);
  return (
    <form
      className="space-y-2"
      onSubmit={(e) => {
        e.preventDefault();
        edit.mutate({ noteId, text }, { onSuccess: onDone });
      }}
    >
      <NoteText label={t('relations.noteText')} name={`note-${noteId}`} value={text} onChange={setText} />
      <ErrorText error={edit.error} />
      <div className="flex gap-2">
        <PrimaryButton disabled={edit.isPending}>{t('common.save')}</PrimaryButton>
        <SecondaryButton onClick={onDone}>{t('common.cancel')}</SecondaryButton>
      </div>
    </form>
  );
}

export function NotesTab({ patient }: { patient: Patient }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const editable = useEditable(patient);
  const notes = useNotes(tenant.id, patient.id);
  const { add, remove } = useNoteActions(tenant.id, patient.id);
  const [text, setText] = useState('');
  const [editing, setEditing] = useState<string | null>(null);
  if (notes.isPending) return <Loading />;
  if (notes.isError) return <ErrorState onRetry={() => void notes.refetch()} />;

  return (
    <div className="max-w-3xl space-y-4">
      <p className="text-sm text-slate-600">{t('relations.notesHint')}</p>
      {editable && (
        <form
          className={`${cardClass} space-y-2`}
          onSubmit={(e) => {
            e.preventDefault();
            add.mutate(text, { onSuccess: () => setText('') });
          }}
        >
          <NoteText label={t('relations.noteNew')} name="note" value={text} onChange={setText} />
          <ErrorText error={add.error} />
          <PrimaryButton disabled={add.isPending}>{t('relations.noteAdd')}</PrimaryButton>
        </form>
      )}
      {notes.data.length === 0 && <p className="text-sm text-slate-500">{t('relations.notesEmpty')}</p>}
      <ul className="space-y-2">
        {notes.data.map((n) => (
          <li key={n.id} className={`${cardClass} text-sm`} data-testid="note">
            {editing === n.id ? (
              <EditNoteForm patient={patient} noteId={n.id} initial={n.text} onDone={() => setEditing(null)} />
            ) : (
              <>
                <p className="whitespace-pre-line">{n.text}</p>
                <div className="mt-2 flex flex-wrap items-center gap-3 text-slate-500">
                  <span>
                    {n.author ?? '—'} · {formatDateTime(n.createdAtUtc, i18n.language, tenant.timeZoneId)}
                    {n.updatedAtUtc !== n.createdAtUtc && ` · ${t('relations.edited')}`}
                  </span>
                  <span className="ml-auto flex gap-2">
                    {n.canEdit && editable && <SecondaryButton onClick={() => setEditing(n.id)}>{t('relations.edit')}</SecondaryButton>}
                    {n.canRemove && (
                      <SecondaryButton disabled={remove.isPending} onClick={() => remove.mutate(n.id)}>
                        {t('relations.remove')}
                      </SecondaryButton>
                    )}
                  </span>
                </div>
              </>
            )}
          </li>
        ))}
      </ul>
      <ErrorText error={remove.error} />
    </div>
  );
}

// ---- Activity ----

const toCamel = (field: string) => field.charAt(0).toLowerCase() + field.slice(1);

/** Who changed the card and when; field names only, the log never keeps values. */
export function ActivityTab({ patient }: { patient: Patient }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const activity = useActivity(tenant.id, patient.id);
  if (activity.isPending) return <Loading />;
  if (activity.isError) return <ErrorState onRetry={() => void activity.refetch()} />;
  if (activity.data.length === 0) return <p className="text-sm text-slate-500">{t('audit.empty')}</p>;

  return (
    <table className="w-full max-w-4xl text-left text-sm">
      <thead className="text-slate-500">
        <tr>
          <th className="py-2 pr-4 font-medium">{t('audit.time')}</th>
          <th className="py-2 pr-4 font-medium">{t('audit.entity')}</th>
          <th className="py-2 pr-4 font-medium">{t('audit.action')}</th>
          <th className="py-2 pr-4 font-medium">{t('audit.changed')}</th>
          <th className="py-2 font-medium">{t('relations.user')}</th>
        </tr>
      </thead>
      <tbody>
        {activity.data.map((a, i) => (
          <tr key={`${a.occurredAtUtc}-${i}`} className="border-t border-slate-100" data-testid="activity-row">
            <td className="py-2 pr-4 whitespace-nowrap">{formatDateTime(a.occurredAtUtc, i18n.language, tenant.timeZoneId)}</td>
            <td className="py-2 pr-4">{t(`relations.subject.${a.subject}`, { defaultValue: a.subject })}</td>
            <td className="py-2 pr-4">{t(`relations.action.${a.action}`, { defaultValue: a.action })}</td>
            <td className="py-2 pr-4 text-slate-600">{a.changedFields.map((f) => t(`patient.${toCamel(f)}`, { defaultValue: f })).join(', ')}</td>
            <td className="py-2">{a.user ?? '—'}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
