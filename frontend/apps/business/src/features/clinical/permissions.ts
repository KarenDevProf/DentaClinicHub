import { useCurrentTenant } from '../../app/tenantContext';

/** Hides medical data and buttons only; the server checks MedicalRecords.* itself and audits every read. */
export function useClinicalPermissions() {
  const granted = new Set(useCurrentTenant().myPermissions ?? []);
  return {
    canReadMedical: granted.has('MedicalRecords.Read'),
    canWriteMedical: granted.has('MedicalRecords.Create'),
  };
}
