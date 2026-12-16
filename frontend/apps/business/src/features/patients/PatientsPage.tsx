import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { pageSize, usePatientSearch } from '../../api/patients';
import { formatDateOnly } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { ErrorState, Loading } from '../../components/States';
import { Section } from '../../pages/Section';
import { usePatientPermissions } from './permissions';

const button = 'rounded-md bg-white px-3 py-1.5 text-sm shadow-sm ring-1 ring-slate-300 hover:bg-slate-50 disabled:opacity-50';

/** Waits until typing stops, so that every key press is not a request. */
function useDebounced(value: string, ms = 300) {
  const [debounced, setDebounced] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setDebounced(value), ms);
    return () => clearTimeout(timer);
  }, [value, ms]);
  return debounced;
}

function PatientList() {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const { canCreate, canSeeAppointments } = usePatientPermissions();
  const [text, setText] = useState('');
  const [includeArchived, setIncludeArchived] = useState(false);
  const search = useDebounced(text.trim());
  // A new search or filter starts again from page 1.
  const filterKey = `${search}|${includeArchived}`;
  const [paging, setPaging] = useState({ filterKey, page: 1 });
  const page = paging.filterKey === filterKey ? paging.page : 1;
  const setPage = (next: number) => setPaging({ filterKey, page: next });
  const result = usePatientSearch(tenant.id, search, includeArchived, page);

  const pages = result.data ? Math.max(1, Math.ceil(Number(result.data.total) / pageSize)) : 1;
  return (
    <div className="mt-4 space-y-4">
      <div className="flex flex-wrap items-center gap-3">
        <input
          type="search"
          aria-label={t('patients.search')}
          placeholder={t('patients.searchHint')}
          value={text}
          onChange={(e) => setText(e.target.value)}
          className="w-full max-w-md rounded-md border border-slate-300 px-3 py-2 text-sm"
        />
        <label className="flex items-center gap-2 text-sm text-slate-600">
          <input type="checkbox" checked={includeArchived} onChange={(e) => setIncludeArchived(e.target.checked)} />
          {t('patients.includeArchived')}
        </label>
        {canSeeAppointments && (
          <Link to="recall" className="ml-auto rounded-md bg-white px-4 py-2 text-sm font-medium text-teal-700 shadow-sm ring-1 ring-slate-300 hover:bg-slate-50">
            {t('recall.title')}
          </Link>
        )}
        {canCreate && (
          <Link to="import" className={`${canSeeAppointments ? '' : 'ml-auto '}rounded-md bg-white px-4 py-2 text-sm font-medium text-teal-700 shadow-sm ring-1 ring-slate-300 hover:bg-slate-50`}>
            {t('dataImport.open')}
          </Link>
        )}
        {canCreate && (
          <Link to="new" className={`rounded-md bg-teal-700 px-4 py-2 text-sm font-medium text-white hover:bg-teal-800`}>
            {t('patients.add')}
          </Link>
        )}
      </div>
      {result.isPending ? (
        <Loading />
      ) : result.isError ? (
        <ErrorState onRetry={() => void result.refetch()} />
      ) : result.data.items.length === 0 ? (
        <p className="text-slate-500">{search ? t('patients.notFound') : t('patients.empty')}</p>
      ) : (
        <>
          <div className="overflow-x-auto rounded-lg bg-white ring-1 ring-slate-200">
            <table className="w-full text-left text-sm">
              <thead className="bg-slate-50 text-slate-600">
                <tr>
                  <th className="px-4 py-2 font-medium">{t('patients.number')}</th>
                  <th className="px-4 py-2 font-medium">{t('patients.name')}</th>
                  <th className="px-4 py-2 font-medium">{t('patients.dateOfBirth')}</th>
                  <th className="px-4 py-2 font-medium">{t('patients.phone')}</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-slate-100">
                {result.data.items.map((p) => (
                  <tr key={p.id} data-testid="patient-row" className={p.isArchived ? 'text-slate-400' : ''}>
                    <td className="px-4 py-2 tabular-nums">{p.patientNumber}</td>
                    <td className="px-4 py-2">
                      <Link to={p.id} className="font-medium text-teal-700 hover:underline">
                        {p.fullName}
                      </Link>
                      {p.isArchived && <span className="ml-2 rounded bg-slate-200 px-2 py-0.5 text-xs text-slate-600">{t('patient.archived')}</span>}
                    </td>
                    <td className="px-4 py-2">{p.dateOfBirth ? formatDateOnly(p.dateOfBirth, i18n.language) : ''}</td>
                    <td className="px-4 py-2 tabular-nums">{p.phone}</td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <div className="flex items-center gap-3 text-sm text-slate-600">
            <span>{t('patients.total', { count: result.data.total })}</span>
            {pages > 1 && (
              <span className="ml-auto flex items-center gap-2">
                <button type="button" className={button} disabled={page <= 1} onClick={() => setPage(page - 1)}>
                  {t('patients.previous')}
                </button>
                <span>{t('patients.page', { page, pages })}</span>
                <button type="button" className={button} disabled={page >= pages} onClick={() => setPage(page + 1)}>
                  {t('patients.next')}
                </button>
              </span>
            )}
          </div>
        </>
      )}
    </div>
  );
}

export function PatientsPage() {
  return (
    <Section section="patients">
      <PatientList />
    </Section>
  );
}
