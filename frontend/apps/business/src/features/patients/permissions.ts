import { useCurrentTenant } from '../../app/tenantContext';

/** Hides buttons only; the server checks every permission itself. */
export function usePatientPermissions() {
  const granted = new Set(useCurrentTenant().myPermissions ?? []);
  return {
    canCreate: granted.has('Patients.Create'),
    canUpdate: granted.has('Patients.Update'),
    canArchive: granted.has('Patients.Archive'),
    canSeePublicServicesNumber: granted.has('Patients.ReadPublicServicesNumber'),
    canSeeAppointments: granted.has('Appointments.Read'),
    canBook: granted.has('Appointments.Create'),
  };
}
