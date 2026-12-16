import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type RecallItem = Schemas['RecallItemResponse'];
export type RecallView = 'due' | 'postponed' | 'declined';

const keys = {
  all: (tenantId: string) => ['tenants', tenantId, 'recalls'] as const,
  list: (tenantId: string, view: RecallView, days: number) => [...keys.all(tenantId), view, days] as const,
};

/** "Time to invite" list (task 3.9). The server decides who is due; the page only shows it. */
export function useRecalls(tenantId: string, view: RecallView, dueWithinDays: number) {
  return useQuery({
    queryKey: keys.list(tenantId, view, dueWithinDays),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/recalls', { params: { path: { tenantId }, query: { view, dueWithinDays } }, signal })),
  });
}

export function useRecallActions(tenantId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: keys.all(tenantId) });
  const params = (recallId: string) => ({ params: { path: { tenantId, recallId } } });
  const contacted = useMutation({
    mutationFn: async ({ recallId, note }: { recallId: string; note: string | null }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/recalls/{recallId}/contacted', { ...params(recallId), body: { note } })),
    onSuccess,
  });
  const postpone = useMutation({
    mutationFn: async ({ recallId, until, note }: { recallId: string; until: string; note: string | null }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/recalls/{recallId}/postpone', { ...params(recallId), body: { until, note } })),
    onSuccess,
  });
  const decline = useMutation({
    mutationFn: async ({ recallId, note }: { recallId: string; note: string | null }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/recalls/{recallId}/decline', { ...params(recallId), body: { note } })),
    onSuccess,
  });
  const reopen = useMutation({
    mutationFn: async (recallId: string) => unwrap(await api.POST('/api/v1/tenants/{tenantId}/recalls/{recallId}/reopen', params(recallId))),
    onSuccess,
  });
  return { contacted, postpone, decline, reopen };
}
