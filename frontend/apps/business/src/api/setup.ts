import type { Schemas } from '@dch/api-client';
import { useQuery } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type SetupStatus = Schemas['SetupStatusResponse'];

/** First-setup checklist (task 2.6). The server decides what is done; refetched on every visit of the home page. */
export function useSetupStatus(tenantId: string, enabled: boolean) {
  return useQuery({
    queryKey: ['tenants', tenantId, 'setup-status'],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/setup-status', {
          params: { path: { tenantId } },
          signal,
        }),
      ),
    enabled,
    staleTime: 0,
    retry: false,
  });
}
