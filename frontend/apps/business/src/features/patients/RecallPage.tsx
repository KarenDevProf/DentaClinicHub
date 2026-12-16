import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { type RecallItem, type RecallView, useRecallActions, useRecalls } from '../../api/recalls';
import { formatDate, formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError } from '../../components/Form';
import { ErrorState, Loading, Notice } from '../../components/States';
import { usePatientPermissions } from './permissions';

const button = 'rounded-md bg-white px-3 py-1.5 text-sm shadow-sm ring-1 ring-slate-300 hover:bg-slate-50 disabled:opacity-50';
const views: RecallView[] = ['due', 'postponed', 'declined'];
const horizons = [0, 14, 30, 90];

/** "YYYY-MM-DD" one month from today in the browser's calendar; the server checks that it is in the future. */
function inOneMonth(): string {
  const d = new Date();
  d.setMonth(d.getMonth() + 1);
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}

function RecallRow({ item, view }: { item: RecallItem; view: RecallView }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canBook } = usePatientPermissions();
  const actions = useRecallActions(tenant.id);
  const [note, setNote] = useState('');
  const [postponing, setPostponing] = useState(false);
  const [until, setUntil] = useState(inOneMonth);
  const busy = Object.values(actions).some((m) => m.isPending);
  const error = actions.contacted.error ?? actions.postpone.error ?? actions.decline.error ?? actions.reopen.error;
  const [now] = useState(() => Date.now());
  const overdue = new Date(item.dueAtUtc).getTime() < now;
  const text = note.trim() || null;

  return (
    <li data-testid="recall-row" className="space-y-2 p-4">
      <div className="flex flex-wrap items-baseline gap-x-4 gap-y-1">
        <Link to={`../${item.patientId}`} relative="path" className="font-medium text-teal-700 hover:underline">
          {item.patientName}
        </Link>
        <span className="text-sm text-slate-500 tabular-nums">#{item.patientNumber}</span>
        {item.phone && (
          <a href={`tel:${item.phone}`} className="text-sm tabular-nums text-slate-700 hover:underline">
            {item.phone}
          </a>
        )}
        <span className="ml-auto rounded bg-slate-100 px-2 py-0.5 text-xs text-slate-700">{t(`recall.status.${item.status}`)}</span>
      </div>
      <p className="text-sm text-slate-700">
        {t('recall.line', { service: item.serviceName, last: formatDate(item.lastVisitAtUtc, i18n.language) })} ·{' '}
        <span className={overdue ? 'font-medium text-red-700' : ''}>{t('recall.due', { date: formatDate(item.dueAtUtc, i18n.language) })}</span>
        {item.postponedUntilUtc && <> · {t('recall.postponedUntil', { date: formatDate(item.postponedUntilUtc, i18n.language) })}</>}
      </p>
      {item.lastContactAtUtc && (
        <p className="text-xs text-slate-500">
          {t('recall.lastContact', { date: formatDateTime(item.lastContactAtUtc, i18n.language), name: item.lastContactBy ?? '—' })}
          {item.note && <> · «{item.note}»</>}
        </p>
      )}
      {canBook && (
        <div className="flex flex-wrap items-center gap-2">
          {view === 'due' ? (
            <>
              <input
                aria-label={t('recall.note')}
                placeholder={t('recall.notePlaceholder')}
                value={note}
                maxLength={500}
                onChange={(e) => setNote(e.target.value)}
                className="min-w-48 flex-1 rounded-md border border-slate-300 px-3 py-1.5 text-sm"
              />
              <button type="button" className={button} disabled={busy} onClick={() => actions.contacted.mutate({ recallId: item.id, note: text }, { onSuccess: () => setNote('') })}>
                {t('recall.contacted')}
              </button>
              {postponing ? (
                <>
                  <input type="date" aria-label={t('recall.until')} value={until} onChange={(e) => setUntil(e.target.value)} className="rounded-md border border-slate-300 px-2 py-1 text-sm" />
                  <button type="button" className={button} disabled={busy || !until} onClick={() => actions.postpone.mutate({ recallId: item.id, until, note: text })}>
                    {t('recall.confirmPostpone')}
                  </button>
                </>
              ) : (
                <button type="button" className={button} disabled={busy} onClick={() => setPostponing(true)}>
                  {t('recall.postpone')}
                </button>
              )}
              <button type="button" className={button} disabled={busy} onClick={() => actions.decline.mutate({ recallId: item.id, note: text })}>
                {t('recall.decline')}
              </button>
            </>
          ) : (
            <button type="button" className={button} disabled={busy} onClick={() => actions.reopen.mutate(item.id)}>
              {t('recall.reopen')}
            </button>
          )}
        </div>
      )}
      <FormError error={error} fields={[]} />
    </li>
  );
}

/** Reception worklist: patients to invite again after a service with a recall rule (task 3.9). */
export function RecallPage() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canSeeAppointments } = usePatientPermissions();
  const [view, setView] = useState<RecallView>('due');
  const [days, setDays] = useState(14);
  const result = useRecalls(tenant.id, view, days);

  if (!canSeeAppointments) {
    return <Notice>{t('forbidden')}</Notice>;
  }

  return (
    <section className="space-y-4 p-6">
      <Link to=".." relative="path" className="text-sm text-teal-700 hover:underline">
        {t('recall.backToPatients')}
      </Link>
      <div>
        <h1 className="text-xl font-semibold">{t('recall.title')}</h1>
        <p className="mt-1 text-sm text-slate-500">{t('recall.hint')}</p>
      </div>
      <div className="flex flex-wrap items-center gap-3 text-sm">
        <label className="flex items-center gap-2">
          {t('recall.view')}
          <select value={view} onChange={(e) => setView(e.target.value as RecallView)} className="rounded-md border border-slate-300 px-2 py-1.5">
            {views.map((v) => (
              <option key={v} value={v}>
                {t(`recall.views.${v}`)}
              </option>
            ))}
          </select>
        </label>
        {view === 'due' && (
          <label className="flex items-center gap-2">
            {t('recall.horizon')}
            <select value={days} onChange={(e) => setDays(Number(e.target.value))} className="rounded-md border border-slate-300 px-2 py-1.5">
              {horizons.map((d) => (
                <option key={d} value={d}>
                  {t(`recall.horizons.d${d}`)}
                </option>
              ))}
            </select>
          </label>
        )}
      </div>
      {result.isPending ? (
        <Loading />
      ) : result.isError ? (
        <ErrorState onRetry={() => void result.refetch()} />
      ) : result.data.items.length === 0 ? (
        <p className="text-slate-500">{t(`recall.empty.${view}`)}</p>
      ) : (
        <>
          <ul className="divide-y divide-slate-100 rounded-lg bg-white ring-1 ring-slate-200">
            {result.data.items.map((item) => (
              <RecallRow key={`${item.id}:${item.status}`} item={item} view={view} />
            ))}
          </ul>
          <p className="text-sm text-slate-600">{t('recall.total', { count: result.data.total })}</p>
        </>
      )}
    </section>
  );
}
