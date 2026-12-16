import { useTranslation } from 'react-i18next';
import { useMedicalAlerts } from '../../api/medicalHistory';
import { useCurrentTenant } from '../../app/tenantContext';
import { useClinicalPermissions } from './permissions';

/**
 * Warnings before treatment (task 4.1): allergies, contraindications, pregnancy. The server decides what is a warning;
 * shown only to users who may read medical data. "Not recorded" is shown too, so an empty box is never read as "none".
 */
export function MedicalAlerts({ patientId }: { patientId: string }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const { canReadMedical } = useClinicalPermissions();
  const alerts = useMedicalAlerts(tenant.id, patientId, canReadMedical);
  if (!canReadMedical || !alerts.data) return null;
  if (!alerts.data.recorded) {
    return (
      <p className="text-xs text-slate-500" data-testid="medical-alerts">
        {t('medical.notRecorded')}
      </p>
    );
  }

  if (alerts.data.alerts.length === 0) return null;
  return (
    <div role="note" aria-label={t('medical.alertsTitle')} className="rounded-md bg-red-50 p-3 text-sm text-red-900 ring-1 ring-red-200" data-testid="medical-alerts">
      <p className="font-medium">⚠ {t('medical.alertsTitle')}</p>
      <ul className="mt-1 list-disc pl-5">
        {alerts.data.alerts.map((a) => (
          <li key={a.kind}>
            {t(`medical.alert.${a.kind}`, { defaultValue: a.kind })}
            {a.text ? `: ${a.text}` : ''}
          </li>
        ))}
      </ul>
    </div>
  );
}
