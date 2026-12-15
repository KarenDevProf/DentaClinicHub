import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ensureOk, unwrap } from './client';

export type Guardian = Schemas['GuardianResponse'];
export type SaveGuardian = Schemas['SaveGuardianRequest'];
export type Consent = Schemas['ConsentResponse'];
export type ConsentTemplate = Schemas['ConsentTemplateResponse'];
export type Note = Schemas['NoteResponse'];
export type Activity = Schemas['PatientActivityResponse'];

const card = (tenantId: string, patientId: string) => ['tenants', tenantId, 'patients', patientId] as const;
const keys = {
  guardians: (tenantId: string, patientId: string) => [...card(tenantId, patientId), 'guardians'] as const,
  consents: (tenantId: string, patientId: string) => [...card(tenantId, patientId), 'consents'] as const,
  notes: (tenantId: string, patientId: string) => [...card(tenantId, patientId), 'notes'] as const,
  activity: (tenantId: string, patientId: string) => [...card(tenantId, patientId), 'activity'] as const,
  templates: (tenantId: string) => ['tenants', tenantId, 'consent-templates'] as const,
};

/** Every change can alter the card flags (consent status) and the activity, so the whole card is refreshed. */
function useRefreshCard(tenantId: string, patientId: string) {
  const queryClient = useQueryClient();
  return () => void queryClient.invalidateQueries({ queryKey: card(tenantId, patientId) });
}

const path = (tenantId: string, patientId: string) => ({ params: { path: { tenantId, patientId } } });

export function useGuardians(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: keys.guardians(tenantId, patientId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/guardians', { ...path(tenantId, patientId), signal })),
  });
}

export function useGuardianActions(tenantId: string, patientId: string) {
  const onSuccess = useRefreshCard(tenantId, patientId);
  const add = useMutation({
    mutationFn: async (body: SaveGuardian) => unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/guardians', { ...path(tenantId, patientId), body })),
    onSuccess,
  });
  const confirm = useMutation({
    mutationFn: async ({ guardianId, document }: { guardianId: string; document: string }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/guardians/{guardianId}/confirm-authority', {
          params: { path: { tenantId, patientId, guardianId } },
          body: { document },
        }),
      ),
    onSuccess,
  });
  const remove = useMutation({
    mutationFn: async (guardianId: string) =>
      ensureOk(await api.DELETE('/api/v1/tenants/{tenantId}/patients/{patientId}/guardians/{guardianId}', { params: { path: { tenantId, patientId, guardianId } } })),
    onSuccess,
  });
  return { add, confirm, remove };
}

export function useConsentTemplates(tenantId: string) {
  return useQuery({
    queryKey: keys.templates(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/consent-templates', { params: { path: { tenantId } }, signal })),
    staleTime: Infinity,
  });
}

export function useConsents(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: keys.consents(tenantId, patientId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/consents', { ...path(tenantId, patientId), signal })),
  });
}

export function useConsentActions(tenantId: string, patientId: string) {
  const onSuccess = useRefreshCard(tenantId, patientId);
  const record = useMutation({
    mutationFn: async (guardianId: string | null) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/consents', {
          ...path(tenantId, patientId),
          body: { kind: 'PersonalData', method: 'Paper', guardianId },
        }),
      ),
    onSuccess,
  });
  const revoke = useMutation({
    mutationFn: async (consentId: string) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/consents/{consentId}/revoke', { params: { path: { tenantId, patientId, consentId } } })),
    onSuccess,
  });
  return { record, revoke };
}

export function useNotes(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: keys.notes(tenantId, patientId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/notes', { ...path(tenantId, patientId), signal })),
  });
}

export function useNoteActions(tenantId: string, patientId: string) {
  const onSuccess = useRefreshCard(tenantId, patientId);
  const add = useMutation({
    mutationFn: async (text: string) => unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/notes', { ...path(tenantId, patientId), body: { text } })),
    onSuccess,
  });
  const edit = useMutation({
    mutationFn: async ({ noteId, text }: { noteId: string; text: string }) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/patients/{patientId}/notes/{noteId}', { params: { path: { tenantId, patientId, noteId } }, body: { text } })),
    onSuccess,
  });
  const remove = useMutation({
    mutationFn: async (noteId: string) =>
      ensureOk(await api.DELETE('/api/v1/tenants/{tenantId}/patients/{patientId}/notes/{noteId}', { params: { path: { tenantId, patientId, noteId } } })),
    onSuccess,
  });
  return { add, edit, remove };
}

export function useActivity(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: keys.activity(tenantId, patientId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/activity', { ...path(tenantId, patientId), signal })),
  });
}
