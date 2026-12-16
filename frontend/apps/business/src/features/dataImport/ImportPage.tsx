import { useState } from 'react';
import type { TFunction } from 'i18next';
import { useTranslation } from 'react-i18next';
import { Link, useSearchParams } from 'react-router';
import { ApiError } from '../../api/client';
import { type ImportBatch, type ImportKind, type ImportRow, templateUrl, useImportActions, useImportBatch, useImportHistory } from '../../api/imports';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { ErrorState, Loading } from '../../components/States';

const button = 'rounded-md bg-white px-3 py-1.5 text-sm shadow-sm ring-1 ring-slate-300 hover:bg-slate-50 disabled:opacity-50';
const primary = 'rounded-md bg-teal-700 px-4 py-2 text-sm font-medium text-white hover:bg-teal-800 disabled:opacity-50';
const statusStyle: Record<string, string> = {
  ok: 'bg-emerald-50 text-emerald-800',
  created: 'bg-emerald-50 text-emerald-800',
  error: 'bg-red-50 text-red-800',
  duplicate: 'bg-slate-100 text-slate-700',
  alreadyImported: 'bg-slate-100 text-slate-700',
  possibleDuplicate: 'bg-amber-50 text-amber-800',
  skipped: 'bg-amber-50 text-amber-800',
};

function errorText(t: TFunction, error: unknown): string {
  return error instanceof ApiError && error.code
    ? t(`dataImport.errors.${error.field ?? 'file'}.${error.code}`, { defaultValue: t('common.saveFailed') })
    : t('common.saveFailed');
}

/** Step 1: template, file choice and the recent imports. */
function UploadStep({ kind, onLoaded }: { kind: ImportKind; onLoaded: (batch: ImportBatch) => void }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { upload } = useImportActions(tenant.id, kind);
  const history = useImportHistory(tenant.id, kind);
  const [file, setFile] = useState<File | null>(null);
  const language = i18n.language.slice(0, 2);

  return (
    <div className="space-y-6">
      <section className="space-y-2 rounded-lg bg-white p-4 shadow-sm ring-1 ring-slate-200">
        <p className="text-sm text-slate-700">{t(`dataImport.hint.${kind}`)}</p>
        <p className="text-sm">
          {t('dataImport.template')}:{' '}
          <a className="text-teal-700 hover:underline" href={templateUrl(tenant.id, kind, 'xlsx', language)} download>
            Excel (.xlsx)
          </a>{' '}
          ·{' '}
          <a className="text-teal-700 hover:underline" href={templateUrl(tenant.id, kind, 'csv', language)} download>
            CSV
          </a>
        </p>
        <form
          className="flex flex-wrap items-center gap-3"
          onSubmit={(e) => {
            e.preventDefault();
            if (file) upload.mutate(file, { onSuccess: onLoaded });
          }}
        >
          <input
            type="file"
            aria-label={t('dataImport.file')}
            accept=".xlsx,.csv,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet,text/csv"
            onChange={(e) => setFile(e.target.files?.[0] ?? null)}
            className="text-sm"
          />
          <button type="submit" className={primary} disabled={!file || upload.isPending}>
            {t('dataImport.upload')}
          </button>
        </form>
        <p className="text-xs text-slate-500">{t('dataImport.limits')}</p>
        {upload.isError && (
          <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
            {errorText(t, upload.error)}
          </p>
        )}
      </section>
      {history.data && history.data.length > 0 && (
        <section>
          <h2 className="mb-2 text-sm font-semibold text-slate-700">{t('dataImport.history')}</h2>
          <ul className="divide-y divide-slate-100 rounded-lg bg-white text-sm shadow-sm ring-1 ring-slate-200">
            {history.data.map((h) => (
              <li key={h.id} className="flex flex-wrap items-center gap-x-4 gap-y-1 px-4 py-2">
                <Link to={`?batch=${h.id}`} className="font-medium text-teal-700 hover:underline">
                  {h.fileName}
                </Link>
                <span className="text-slate-500">{formatDateTime(h.createdAtUtc, i18n.language)}</span>
                <span className="ml-auto text-slate-700">
                  {t(`dataImport.batchStatus.${h.status}`)}
                  {h.status === 'Committed' && <> · {t('dataImport.createdOf', { created: h.createdCount, total: h.rowCount })}</>}
                </span>
              </li>
            ))}
          </ul>
        </section>
      )}
    </div>
  );
}

function RowLine({ kind, row, fields, picked, onPick }: { kind: ImportKind; row: ImportRow; fields: string[]; picked: boolean; onPick?: (on: boolean) => void }) {
  const { t } = useTranslation();
  // Slot reasons of the Booking Engine (appointments) have their own texts; other codes are the form validation codes.
  const reason = (code: string) => t(`booking.unavailable.${code}`, { defaultValue: t(`validation.${code}`, { defaultValue: code }) });
  const hints: string[] = row.issues.map((i) => `${t(`dataImport.fields.${kind}.${i.field}`, { defaultValue: i.field })}: ${reason(i.code)}`);
  if (row.duplicateOfLabel) hints.push(t('dataImport.sameAs', { name: row.duplicateOfLabel }));
  if (row.duplicateOfRow) hints.push(t('dataImport.sameAsRow', { row: row.duplicateOfRow }));

  return (
    <tr data-testid="import-row" className="align-top">
      <td className="px-3 py-2 tabular-nums text-slate-500">{row.rowNumber}</td>
      <td className="px-3 py-2">
        <span className={`rounded px-2 py-0.5 text-xs whitespace-nowrap ${statusStyle[row.status] ?? 'bg-slate-100'}`}>{t(`dataImport.status.${row.status}`)}</span>
      </td>
      {fields.map((f) => (
        <td key={f} className="px-3 py-2">
          {row.values[f] ?? ''}
        </td>
      ))}
      <td className="px-3 py-2 text-slate-600">
        {hints.join(' · ')}
        {onPick && (
          <label className="mt-1 flex items-center gap-2 text-amber-900">
            <input type="checkbox" checked={picked} onChange={(e) => onPick(e.target.checked)} />
            {t('dataImport.importAnyway')}
          </label>
        )}
        {row.entityId && kind === 'patients' && (
          <Link to={`../${row.entityId}`} relative="path" className="text-teal-700 hover:underline">
            {t('dataImport.openCard')}
          </Link>
        )}
      </td>
    </tr>
  );
}

/** Steps 2–4: column mapping, preview with problems per row, commit or discard; afterwards the report. */
function BatchStep({ kind, batch, onDone }: { kind: ImportKind; batch: ImportBatch; onDone: () => void }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const actions = useImportActions(tenant.id, kind);
  const [picked, setPicked] = useState<number[]>([]);
  const [onlyProblems, setOnlyProblems] = useState(false);
  const draft = batch.status === 'Draft';
  const busy = actions.saveMapping.isPending || actions.commit.isPending || actions.discard.isPending;
  const mappedFields = batch.fields.map((f) => f.key).filter((k) => batch.mapping[k] !== undefined);
  // Counts come as int32 that the OpenAPI schema also allows as strings.
  const s = Object.fromEntries(Object.entries(batch.summary).map(([k, v]) => [k, Number(v)])) as Record<keyof ImportBatch['summary'], number>;
  const toCreate = s.ok + picked.length;
  const missing = batch.fields.filter((f) => f.required && batch.mapping[f.key] === undefined);
  const rows = onlyProblems ? batch.rows.filter((r) => r.status !== 'ok' && r.status !== 'created') : batch.rows;
  const error = actions.saveMapping.error ?? actions.commit.error ?? actions.discard.error;

  const setColumn = (field: string, column: string) => {
    const mapping: Record<string, number | null> = Object.fromEntries(Object.entries(batch.mapping).map(([k, v]) => [k, Number(v)]));
    mapping[field] = column === '' ? null : Number(column);
    actions.saveMapping.mutate({ batchId: batch.id, mapping });
  };

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-baseline gap-x-4 gap-y-1">
        <h2 className="font-semibold text-slate-800">{batch.fileName}</h2>
        <span className="text-sm text-slate-500">{t(`dataImport.batchStatus.${batch.status}`)}</span>
        <button type="button" className={`${button} ml-auto`} onClick={onDone}>
          {draft ? t('dataImport.otherFile') : t('dataImport.newImport')}
        </button>
      </div>
      {draft && batch.sameFileImportedBefore && (
        <p role="status" className="rounded-md bg-amber-50 p-3 text-sm text-amber-900">
          {t('dataImport.sameFile')}
        </p>
      )}
      {draft && (
        <section className="rounded-lg bg-white p-4 shadow-sm ring-1 ring-slate-200">
          <h3 className="mb-1 text-sm font-semibold text-slate-700">{t('dataImport.mapping')}</h3>
          <p className="mb-3 text-xs text-slate-500">{t('dataImport.mappingHint')}</p>
          <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
            {batch.fields.map((f) => (
              <label key={f.key} className="block text-sm">
                <span className="text-slate-700">
                  {t(`dataImport.fields.${kind}.${f.key}`)}
                  {f.required && <span className="text-red-600"> *</span>}
                </span>
                <select
                  value={batch.mapping[f.key] ?? ''}
                  disabled={busy}
                  onChange={(e) => setColumn(f.key, e.target.value)}
                  className="mt-1 block w-full rounded-md border border-slate-300 px-2 py-1.5 text-sm"
                >
                  <option value="">{t('dataImport.notInFile')}</option>
                  {batch.headers.map((h, i) => (
                    <option key={i} value={i}>
                      {h || t('dataImport.column', { number: i + 1 })}
                    </option>
                  ))}
                </select>
              </label>
            ))}
          </div>
        </section>
      )}

      <section data-testid="import-summary" className="flex flex-wrap gap-2 text-sm">
        {draft ? (
          <>
            <span className="rounded bg-emerald-50 px-2 py-1 text-emerald-800">{t('dataImport.summary.ok', { count: s.ok })}</span>
            <span className="rounded bg-amber-50 px-2 py-1 text-amber-800">{t('dataImport.summary.possibleDuplicates', { count: s.possibleDuplicates })}</span>
            <span className="rounded bg-slate-100 px-2 py-1 text-slate-700">{t('dataImport.summary.duplicates', { count: s.duplicates + s.alreadyImported })}</span>
            <span className="rounded bg-red-50 px-2 py-1 text-red-800">{t('dataImport.summary.errors', { count: s.errors })}</span>
          </>
        ) : batch.status === 'Committed' ? (
          <span className="rounded bg-emerald-50 px-2 py-1 text-emerald-800">{t('dataImport.summary.created', { created: s.created, total: s.total })}</span>
        ) : (
          <span className="rounded bg-slate-100 px-2 py-1 text-slate-700">{t('dataImport.summary.discarded')}</span>
        )}
        <label className="ml-auto flex items-center gap-2 text-slate-600">
          <input type="checkbox" checked={onlyProblems} onChange={(e) => setOnlyProblems(e.target.checked)} />
          {t('dataImport.onlyProblems')}
        </label>
      </section>

      {error && (
        <p role="alert" className="rounded-md bg-red-50 p-3 text-sm text-red-800">
          {errorText(t, error)}
        </p>
      )}

      {draft && (
        <div className="flex flex-wrap items-center gap-3">
          <button
            type="button"
            className={primary}
            disabled={busy || toCreate === 0 || missing.length > 0}
            onClick={() => actions.commit.mutate({ batchId: batch.id, includeRows: picked })}
          >
            {t('dataImport.commit', { count: toCreate })}
          </button>
          <button type="button" className={button} disabled={busy} onClick={() => actions.discard.mutate(batch.id)}>
            {t('dataImport.discard')}
          </button>
          {missing.length > 0 && (
            <span className="text-sm text-red-700">{t('dataImport.missing', { fields: missing.map((f) => t(`dataImport.fields.${kind}.${f.key}`)).join(', ') })}</span>
          )}
          <span className="text-xs text-slate-500">{t(kind === 'appointments' ? 'dataImport.perRow' : 'dataImport.atomic')}</span>
        </div>
      )}

      <div className="overflow-x-auto rounded-lg bg-white shadow-sm ring-1 ring-slate-200">
        <table className="min-w-full text-left text-sm">
          <thead className="bg-slate-50 text-xs text-slate-600">
            <tr>
              <th className="px-3 py-2">{t('dataImport.row')}</th>
              <th className="px-3 py-2">{t('dataImport.statusColumn')}</th>
              {draft && mappedFields.map((f) => <th key={f} className="px-3 py-2">{t(`dataImport.fields.${kind}.${f}`)}</th>)}
              <th className="px-3 py-2">{t('dataImport.details')}</th>
            </tr>
          </thead>
          <tbody className="divide-y divide-slate-100">
            {rows.map((r) => (
              <RowLine
                key={r.rowNumber}
                kind={kind}
                row={r}
                fields={draft ? mappedFields : []}
                picked={picked.includes(Number(r.rowNumber))}
                {...(draft && r.status === 'possibleDuplicate'
                  ? { onPick: (on: boolean) => setPicked((p) => (on ? [...p, Number(r.rowNumber)] : p.filter((n) => n !== Number(r.rowNumber)))) }
                  : {})}
              />
            ))}
          </tbody>
        </table>
      </div>
    </div>
  );
}

/** Import of patients or of the price list from Excel/CSV (task 3.10). All checks are the server's; the page only shows them. */
export function ImportPage({ kind }: { kind: ImportKind }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const [params, setParams] = useSearchParams();
  const batchId = params.get('batch');
  const batch = useImportBatch(tenant.id, kind, batchId);

  return (
    // The services import sits inside the clinic settings layout, which has its own padding.
    <div className={kind === 'services' ? 'space-y-4' : 'space-y-4 p-6'}>
      <div className="flex flex-wrap items-baseline gap-4">
        <h1 className="text-xl font-semibold text-slate-900">{t(`dataImport.title.${kind}`)}</h1>
        <Link to=".." relative="path" className="text-sm text-teal-700 hover:underline">
          {t(`dataImport.back.${kind}`)}
        </Link>
      </div>
      {batchId === null ? (
        <UploadStep kind={kind} onLoaded={(b) => setParams({ batch: b.id })} />
      ) : batch.isPending ? (
        <Loading />
      ) : batch.isError ? (
        <ErrorState onRetry={() => void batch.refetch()} />
      ) : (
        <BatchStep kind={kind} batch={batch.data} onDone={() => setParams({})} />
      )}
    </div>
  );
}
