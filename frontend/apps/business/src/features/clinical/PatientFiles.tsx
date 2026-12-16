import { useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { type FileCategory, type PatientFile, fileContentUrl, usePatientFileActions, usePatientFiles } from '../../api/files';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { ReasonAction, ToothSelect } from './ClinicalFields';
import { useClinicalPermissions } from './permissions';

const cardClass = 'rounded-lg bg-white p-4 ring-1 ring-slate-200';
const categories: FileCategory[] = ['Xray', 'Photo', 'Document'];
const zoomSteps = [0.5, 0.75, 1, 1.5, 2, 3, 4] as const;

const statusClass: Record<string, string> = {
  Pending: 'bg-amber-100 text-amber-900',
  Clean: 'bg-teal-100 text-teal-900',
  Infected: 'bg-red-100 text-red-900',
  Failed: 'bg-red-100 text-red-900',
};

function formatSize(bytes: number) {
  return bytes < 1024 * 1024 ? `${Math.max(1, Math.round(bytes / 1024))} KB` : `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

const isImage = (f: PatientFile) => f.contentType.startsWith('image/');
const canOpen = (f: PatientFile) => f.scanStatus === 'Clean' && !f.withdrawnAtUtc;

/**
 * X-rays, photos and documents of a patient (task 4.6), on the patient card or for one visit. Uploads stay "being
 * checked" until the virus check passes; only then the server gives the content out. Rules are the server's.
 */
export function PatientFiles({ patientId, encounterId, editable }: { patientId: string; encounterId?: string; editable: boolean }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canWriteMedical } = useClinicalPermissions();
  const files = usePatientFiles(tenant.id, patientId, encounterId);
  const [viewing, setViewing] = useState<PatientFile[]>([]);
  const [compare, setCompare] = useState<string[]>([]);
  if (files.isPending) return <Loading />;
  if (files.isError) return <ErrorState onRetry={() => void files.refetch()} />;
  const list = files.data;
  const toggleCompare = (id: string) =>
    setCompare((c) => (c.includes(id) ? c.filter((x) => x !== id) : [...c.slice(-1), id]));
  return (
    <div className="space-y-4">
      {canWriteMedical && editable && <UploadForm patientId={patientId} encounterId={encounterId} />}
      {viewing.length > 0 && <Viewer files={viewing} onClose={() => setViewing([])} />}
      {list.length === 0 && <p className="text-sm text-slate-500">{t('files.none')}</p>}
      {compare.length === 2 && (
        <PrimaryButton type="button" onClick={() => setViewing(list.filter((f) => compare.includes(f.id)).reverse())}>
          {t('files.compareSelected')}
        </PrimaryButton>
      )}
      <ul className="space-y-2" aria-label={t('files.list')}>
        {list.map((f) => (
          <FileRow
            key={f.id}
            f={f}
            patientId={patientId}
            selected={compare.includes(f.id)}
            onToggleCompare={() => toggleCompare(f.id)}
            onView={() => setViewing([f])}
          />
        ))}
      </ul>
      <p className="text-xs text-slate-500">{t('files.hint')}</p>
    </div>
  );
}

function UploadForm({ patientId, encounterId }: { patientId: string; encounterId: string | undefined }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { upload } = usePatientFileActions(tenant.id, patientId);
  const input = useRef<HTMLInputElement>(null);
  const [file, setFile] = useState<File | null>(null);
  const [category, setCategory] = useState<FileCategory>('Xray');
  const [tooth, setTooth] = useState('');
  const [description, setDescription] = useState('');
  return (
    <form
      className={`${cardClass} flex flex-wrap items-end gap-3`}
      aria-label={t('files.upload')}
      onSubmit={(e) => {
        e.preventDefault();
        if (!file) return;
        upload.mutate(
          { file, category, tooth, description, ...(encounterId ? { encounterId } : {}) },
          {
            onSuccess: () => {
              setFile(null);
              setDescription('');
              if (input.current) input.current.value = '';
            },
          },
        );
      }}
    >
      <div>
        <label htmlFor="field-file" className="block text-sm font-medium text-slate-700">
          {t('files.file')}
        </label>
        <input
          id="field-file"
          ref={input}
          type="file"
          accept=".jpg,.jpeg,.png,.pdf,image/jpeg,image/png,application/pdf"
          onChange={(e) => setFile(e.target.files?.[0] ?? null)}
          className="mt-1 block text-sm"
        />
      </div>
      <div className="w-40">
        <SelectField
          label={t('files.category')}
          name="file-category"
          value={category}
          onChange={(v) => setCategory(v as FileCategory)}
          disabled={false}
          error={undefined}
          options={categories.map((c) => ({ value: c, label: t(`files.categoryName.${c}`) }))}
        />
      </div>
      <div className="w-32">
        <ToothSelect name="file-tooth" value={tooth} onChange={setTooth} />
      </div>
      <div className="w-64">
        <TextField label={t('files.description')} name="file-description" value={description} onChange={setDescription} />
      </div>
      <PrimaryButton disabled={upload.isPending || !file}>{upload.isPending ? t('files.uploading') : t('files.upload')}</PrimaryButton>
      <p className="w-full text-xs text-slate-500">{t('files.limits')}</p>
      <div className="w-full">
        <FormError error={upload.error} fields={[]} />
      </div>
    </form>
  );
}

function FileRow({ f, patientId, selected, onToggleCompare, onView }: {
  f: PatientFile; patientId: string; selected: boolean; onToggleCompare: () => void; onView: () => void;
}) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canFinalizeMedical } = useClinicalPermissions();
  const { withdraw } = usePatientFileActions(tenant.id, patientId);
  const status = f.withdrawnAtUtc ? null : f.scanStatus;
  return (
    <li className={`${cardClass} space-y-1 ${f.withdrawnAtUtc ? 'opacity-60' : ''}`} data-testid="patient-file">
      <div className="flex flex-wrap items-center gap-2">
        <span className="font-medium">{f.fileName}</span>
        <span className="text-sm text-slate-600">
          {t(`files.categoryName.${f.category}`)}
          {f.tooth != null && ` · ${t('treatment.tooth')} ${String(f.tooth)}`} · {formatSize(Number(f.size))}
        </span>
        {status && <span className={`rounded-full px-2 py-0.5 text-xs ${statusClass[status] ?? ''}`}>{t(`files.scan.${status}`)}</span>}
        {f.withdrawnAtUtc && <span className="rounded-full bg-slate-200 px-2 py-0.5 text-xs">{t('files.withdrawn')}</span>}
      </div>
      {f.description && <p className="text-sm">{f.description}</p>}
      <p className="text-xs text-slate-500">
        {f.uploadedBy} · {formatDateTime(f.uploadedAtUtc, i18n.language, tenant.timeZoneId)}
        {f.withdrawnAtUtc && ` · ${t('files.withdrawnBy', { name: f.withdrawnBy ?? '', reason: f.withdrawnReason ?? '' })}`}
      </p>
      {canOpen(f) && (
        <div className="flex flex-wrap items-center gap-2">
          {isImage(f) && <SecondaryButton onClick={onView}>{t('files.view')}</SecondaryButton>}
          <a className="text-sm text-teal-700 hover:underline" href={fileContentUrl(tenant.id, f.id, true)}>
            {t('files.download')}
          </a>
          {isImage(f) && (
            <label className="flex items-center gap-1 text-sm">
              <input type="checkbox" checked={selected} onChange={onToggleCompare} />
              {t('files.compare')}
            </label>
          )}
        </div>
      )}
      {canFinalizeMedical && !f.withdrawnAtUtc && (
        <ReasonAction
          label={t('files.withdraw')}
          confirm={t('files.withdrawConfirm')}
          pending={withdraw.isPending}
          error={withdraw.error}
          onSubmit={(reason, done) => withdraw.mutate({ fileId: f.id, reason }, { onSuccess: done })}
        />
      )}
    </li>
  );
}

/** One picture, or two side by side ("before / after") with the same zoom. */
function Viewer({ files, onClose }: { files: PatientFile[]; onClose: () => void }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const [step, setStep] = useState(2);
  const zoom = zoomSteps[step] ?? 1;
  const pair = files.length === 2;
  return (
    <section className={`${cardClass} space-y-3`} aria-label={pair ? t('files.compareTitle') : t('files.viewer')}>
      <div className="flex flex-wrap items-center gap-2">
        <h3 className="mr-auto font-medium">{pair ? t('files.compareTitle') : files[0]?.fileName}</h3>
        <SecondaryButton disabled={step === 0} onClick={() => setStep((s) => Math.max(0, s - 1))}>
          {t('files.zoomOut')}
        </SecondaryButton>
        <span className="w-14 text-center text-sm" data-testid="zoom">
          {Math.round(zoom * 100)}%
        </span>
        <SecondaryButton disabled={step === zoomSteps.length - 1} onClick={() => setStep((s) => Math.min(zoomSteps.length - 1, s + 1))}>
          {t('files.zoomIn')}
        </SecondaryButton>
        <SecondaryButton onClick={() => setStep(2)}>{t('files.zoomReset')}</SecondaryButton>
        <SecondaryButton onClick={onClose}>{t('files.close')}</SecondaryButton>
      </div>
      <div className={`grid gap-3 ${pair ? 'md:grid-cols-2' : ''}`}>
        {files.map((f, i) => (
          <figure key={f.id} className="space-y-1">
            {pair && (
              <figcaption className="text-sm text-slate-600">
                {t(i === 0 ? 'files.before' : 'files.after')} · {formatDateTime(f.uploadedAtUtc, i18n.language, tenant.timeZoneId)}
              </figcaption>
            )}
            <div className="h-[60vh] overflow-auto rounded bg-slate-900">
              <img
                src={fileContentUrl(tenant.id, f.id)}
                alt={f.description ?? f.fileName}
                style={{ width: `${zoom * 100}%`, maxWidth: 'none' }}
                className="block"
              />
            </div>
          </figure>
        ))}
      </div>
    </section>
  );
}
