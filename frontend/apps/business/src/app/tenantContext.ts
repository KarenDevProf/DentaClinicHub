import { useOutletContext } from 'react-router';
import type { Tenant } from '../api/queries';

/** The clinic loaded by TenantLayout, for screens inside /t/:tenantId. */
export function useCurrentTenant(): Tenant {
  return useOutletContext<Tenant>();
}
