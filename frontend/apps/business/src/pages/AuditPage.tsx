import { useTranslation } from 'react-i18next';
import { useAuditLog } from '../api/queries';
import { formatDateTime } from '../app/format';
import { useCurrentTenant } from '../app/tenantContext';
import { ErrorState, Loading } from '../components/States';
import { Section } from './Section';

function AuditTable() {
  const { t, i18n } = useTranslation();
  const tenant = useCurrentTenant();
  const log = useAuditLog(tenant.id);

  if (log.isPending) return <Loading />;
  if (log.isError) return <ErrorState onRetry={() => void log.refetch()} />;
  if (log.data.length === 0) return <p className="mt-4 text-slate-500">{t('audit.empty')}</p>;

  return (
    <div className="mt-4 overflow-x-auto rounded-lg bg-white ring-1 ring-slate-200">
      <table className="w-full text-left text-sm">
        <thead className="bg-slate-50 text-slate-600">
          <tr>
            <th className="px-4 py-2 font-medium">{t('audit.time')}</th>
            <th className="px-4 py-2 font-medium">{t('audit.action')}</th>
            <th className="px-4 py-2 font-medium">{t('audit.entity')}</th>
            <th className="px-4 py-2 font-medium">{t('audit.changed')}</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100">
          {log.data.map((entry) => (
            <tr key={entry.id}>
              <td className="whitespace-nowrap px-4 py-2">{formatDateTime(entry.occurredAtUtc, i18n.language, tenant.timeZoneId)}</td>
              <td className="px-4 py-2">{entry.action}</td>
              <td className="px-4 py-2 text-slate-600">{entry.entityType}</td>
              <td className="px-4 py-2 text-slate-600">{entry.changedProperties}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

export function AuditPage() {
  return (
    <Section section="audit">
      <AuditTable />
    </Section>
  );
}
