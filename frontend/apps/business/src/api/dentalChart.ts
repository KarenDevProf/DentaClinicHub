import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type DentalChart = Schemas['DentalChartResponse'];
export type ToothRecord = Schemas['ToothRecordDto'];
export type ToothCondition = Schemas['ToothConditionDto'];
export type DentalCatalog = Schemas['DentalChartCatalogResponse'];
type SaveTooth = Schemas['SaveToothRequest'];

// Medical data: fetched only where shown, every fetch is an audited read on the server.
const chartKey = (tenantId: string, patientId: string) => ['tenants', tenantId, 'medical', patientId, 'dental-chart'] as const;

/** Teeth, their surfaces and the condition list come from the server, so the rules live in one place. */
export function useDentalCatalog(tenantId: string) {
  return useQuery({
    queryKey: ['tenants', tenantId, 'dental-chart-catalog'],
    staleTime: Infinity,
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/dental-chart/catalog', { params: { path: { tenantId } }, signal })),
  });
}

export function useDentalChart(tenantId: string, patientId: string, atUtc: string | null) {
  return useQuery({
    queryKey: [...chartKey(tenantId, patientId), atUtc ?? 'now'],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/dental-chart', {
          params: { path: { tenantId, patientId }, query: atUtc ? { at: atUtc } : {} },
          signal,
        }),
      ),
  });
}

export function useToothHistory(tenantId: string, patientId: string, tooth: number, enabled: boolean) {
  return useQuery({
    queryKey: [...chartKey(tenantId, patientId), 'tooth', tooth],
    enabled,
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/dental-chart/teeth/{tooth}/history', {
          params: { path: { tenantId, patientId, tooth } },
          signal,
        }),
      ),
  });
}

export function useSaveTooth(tenantId: string, patientId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ tooth, body }: { tooth: number; body: SaveTooth }) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/patients/{patientId}/dental-chart/teeth/{tooth}', { params: { path: { tenantId, patientId, tooth } }, body })),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: chartKey(tenantId, patientId) }),
  });
}
