import { useCurrentTenant } from '../../app/tenantContext';

/** Inviting needs Employees.Manage; the server checks it again (and decides per member via canManage). */
export function useCanManageStaff(): boolean {
  return useCurrentTenant().myPermissions?.includes('Employees.Manage') ?? false;
}
