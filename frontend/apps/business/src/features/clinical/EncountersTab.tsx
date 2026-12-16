import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { usePatientEncounters } from '../../api/encounters';
import type { Patient } from '../../api/patients';
import { formatDateTime } from '../../app/format';
import { useCurrentTenant } from '../../app/tenantContext';
import { ErrorState, Loading } from '../../components/States';

/** The patient's visits with a clinical note (task 4.2): no clinical text here, it opens on the visit screen. */
export function EncountersTab({ patient }: { patient: Patient }) {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const list = usePatientEncounters(tenant.id, patient.id);
  if (list.isPending) return <Loading />;
  if (list.isError) return <ErrorState onRetry={() => void list.refetch()} />;
  if (list.data.length === 0) return <p className="text-sm text-slate-500">{t('encounter.none')}</p>;
  return (
    <ul className="max-w-3xl divide-y divide-slate-200 rounded-lg bg-white ring-1 ring-slate-200" data-testid="encounter-list">
      {list.data.map((e) => (
        <li key={e.id} className="flex flex-wrap items-center justify-between gap-2 p-3 text-sm">
          <Link to={`/t/${tenant.id}/encounters/${e.id}`} className="text-teal-700 hover:underline">
            {formatDateTime(e.startedAtUtc, i18n.language, tenant.timeZoneId)} · {e.doctorName}
          </Link>
          <span className="text-slate-600">
            {t(`encounter.status.${e.status}`)} · {t(`encounter.noteStatus.${e.noteStatus}`)}
          </span>
        </li>
      ))}
    </ul>
  );
}
