import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type Encounter = Schemas['EncounterResponse'];
export type EncounterListItem = Schemas['EncounterListItem'];
export type NoteSections = Schemas['ClinicalNoteSections'];
type SaveDraft = Schemas['SaveClinicalNoteDraftRequest'];
type Finalize = Schemas['FinalizeClinicalNoteRequest'];
type Amend = Schemas['AmendClinicalNoteRequest'];

// Clinical text is fetched only where it is shown: every fetch of a visit is an audited read on the server.
const keys = {
  encounter: (tenantId: string, encounterId: string) => ['tenants', tenantId, 'encounters', encounterId] as const,
  patient: (tenantId: string, patientId: string) => ['tenants', tenantId, 'medical', patientId, 'encounters'] as const,
};

export function useEncounter(tenantId: string, encounterId: string) {
  return useQuery({
    queryKey: keys.encounter(tenantId, encounterId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/encounters/{encounterId}', { params: { path: { tenantId, encounterId } }, signal })),
  });
}

export function usePatientEncounters(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: keys.patient(tenantId, patientId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/encounters', { params: { path: { tenantId, patientId } }, signal })),
  });
}

/** Draft, finalize, correct and complete. Every rule (versions, empty notes, reasons, completion) is checked by the server. */
export function useEncounterActions(tenantId: string, encounterId: string) {
  const queryClient = useQueryClient();
  const path = { params: { path: { tenantId, encounterId } } };
  const update = (data: Encounter) => {
    queryClient.setQueryData(keys.encounter(tenantId, encounterId), data);
    void queryClient.invalidateQueries({ queryKey: keys.patient(tenantId, data.patientId) });
  };
  const saveDraft = useMutation({
    mutationFn: async (body: SaveDraft) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/encounters/{encounterId}/note/draft', { ...path, body })),
    onSuccess: update,
  });
  const finalize = useMutation({
    mutationFn: async (body: Finalize) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/encounters/{encounterId}/note/finalize', { ...path, body })),
    onSuccess: update,
  });
  const amend = useMutation({
    mutationFn: async (body: Amend) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/encounters/{encounterId}/note/amend', { ...path, body })),
    onSuccess: update,
  });
  const complete = useMutation({
    mutationFn: async (appointmentId: string) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/complete', { params: { path: { tenantId, appointmentId } } })),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: keys.encounter(tenantId, encounterId) });
      void queryClient.invalidateQueries({ queryKey: ['tenants', tenantId, 'appointments'] });
    },
  });
  return { saveDraft, finalize, amend, complete };
}
