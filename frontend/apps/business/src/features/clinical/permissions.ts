import { useCurrentTenant } from '../../app/tenantContext';

/** Hides medical data and buttons only; the server checks MedicalRecords.* itself and audits every read. */
export function useClinicalPermissions() {
  const granted = new Set(useCurrentTenant().myPermissions ?? []);
  return {
    canReadMedical: granted.has('MedicalRecords.Read'),
    canWriteMedical: granted.has('MedicalRecords.Create'),
    canFinalizeMedical: granted.has('MedicalRecords.Finalize'),
    canRecordProcedures: granted.has('Treatments.Create'),
    canVoidProcedures: granted.has('Treatments.Update'),
    canRunVisit: granted.has('Appointments.Update') && granted.has('MedicalRecords.Create'),
    canReadPlans: granted.has('Treatments.Read'),
    canEditPlans: granted.has('Treatments.Create'),
    canApprovePlans: granted.has('Treatments.Update'),
    canBookPlanItems: granted.has('Treatments.Read') && granted.has('Appointments.Create'),
  };
}
