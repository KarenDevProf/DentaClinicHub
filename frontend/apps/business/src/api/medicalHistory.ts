import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type MedicalHistory = Schemas['MedicalHistoryResponse'];
export type SaveMedicalHistory = Schemas['SaveMedicalHistoryRequest'];
export type MedicalAlert = Schemas['MedicalAlertDto'];

// Medical data is kept out of the shared patient cache key on purpose: it is fetched only where it is shown,
// and every fetch is an audited read on the server.
const medical = (tenantId: string, patientId: string) => ['tenants', tenantId, 'medical', patientId] as const;
const path = (tenantId: string, patientId: string) => ({ params: { path: { tenantId, patientId } } });

export function useMedicalHistory(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: [...medical(tenantId, patientId), 'history'],
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/medical-history', { ...path(tenantId, patientId), signal })),
  });
}

export function useMedicalHistoryVersions(tenantId: string, patientId: string, enabled: boolean) {
  return useQuery({
    queryKey: [...medical(tenantId, patientId), 'versions'],
    enabled,
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/medical-history/versions', { ...path(tenantId, patientId), signal })),
  });
}

export function useMedicalAlerts(tenantId: string, patientId: string, enabled: boolean) {
  return useQuery({
    queryKey: [...medical(tenantId, patientId), 'alerts'],
    enabled,
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/medical-alerts', { ...path(tenantId, patientId), signal })),
  });
}

export function useSaveMedicalHistory(tenantId: string, patientId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: SaveMedicalHistory) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/patients/{patientId}/medical-history', { ...path(tenantId, patientId), body })),
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: medical(tenantId, patientId) }),
  });
}
