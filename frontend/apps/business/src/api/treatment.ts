import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type Treatment = Schemas['EncounterTreatmentResponse'];
export type ToothChange = Schemas['ToothChangeDto'];

const keys = {
  treatment: (tenantId: string, encounterId: string) => ['tenants', tenantId, 'encounters', encounterId, 'treatment'] as const,
  changes: (tenantId: string, encounterId: string) => ['tenants', tenantId, 'encounters', encounterId, 'chart-changes'] as const,
};

export function useDiagnosisCodes(tenantId: string) {
  return useQuery({
    queryKey: ['tenants', tenantId, 'diagnosis-codes'],
    staleTime: Infinity,
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/diagnosis-codes', { params: { path: { tenantId } }, signal })),
  });
}

export function useTreatment(tenantId: string, encounterId: string) {
  return useQuery({
    queryKey: keys.treatment(tenantId, encounterId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/encounters/{encounterId}/treatment', { params: { path: { tenantId, encounterId } }, signal })),
  });
}

export function useChartChanges(tenantId: string, encounterId: string, enabled: boolean) {
  return useQuery({
    queryKey: keys.changes(tenantId, encounterId),
    enabled,
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/encounters/{encounterId}/chart-changes', { params: { path: { tenantId, encounterId } }, signal })),
  });
}

/** Adding, withdrawing and voiding; every rule (open visit, codes, surfaces, reasons) is checked by the server. */
export function useTreatmentActions(tenantId: string, encounterId: string, patientId: string) {
  const queryClient = useQueryClient();
  const path = { params: { path: { tenantId, encounterId } } };
  const onSuccess = (data: Treatment) => {
    queryClient.setQueryData(keys.treatment(tenantId, encounterId), data);
    // A procedure may have changed the dental chart.
    void queryClient.invalidateQueries({ queryKey: keys.changes(tenantId, encounterId) });
    void queryClient.invalidateQueries({ queryKey: ['tenants', tenantId, 'medical', patientId] });
  };
  const addDiagnosis = useMutation({
    mutationFn: async (body: Schemas['AddDiagnosisRequest']) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/encounters/{encounterId}/diagnoses', { ...path, body })),
    onSuccess,
  });
  const withdrawDiagnosis = useMutation({
    mutationFn: async ({ id, reason }: { id: string; reason: string }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/encounters/{encounterId}/diagnoses/{diagnosisId}/withdraw', {
          params: { path: { tenantId, encounterId, diagnosisId: id } },
          body: { reason },
        }),
      ),
    onSuccess,
  });
  const addProcedure = useMutation({
    mutationFn: async (body: Schemas['AddProcedureRequest']) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/encounters/{encounterId}/procedures', { ...path, body })),
    onSuccess,
  });
  const voidProcedure = useMutation({
    mutationFn: async ({ id, reason }: { id: string; reason: string }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/encounters/{encounterId}/procedures/{procedureId}/void', {
          params: { path: { tenantId, encounterId, procedureId: id } },
          body: { reason },
        }),
      ),
    onSuccess,
  });
  return { addDiagnosis, withdrawDiagnosis, addProcedure, voidProcedure };
}
