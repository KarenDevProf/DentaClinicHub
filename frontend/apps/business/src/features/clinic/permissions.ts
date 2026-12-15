import { useCurrentTenant } from '../../app/tenantContext';

/** Changes need Clinics.Manage; the server checks it again. */
export function useCanManageClinic(): boolean {
  return useCurrentTenant().myPermissions?.includes('Clinics.Manage') ?? false;
}
