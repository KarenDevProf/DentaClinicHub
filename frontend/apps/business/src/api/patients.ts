import type { Schemas } from '@dch/api-client';
import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type Patient = Schemas['PatientResponse'];
export type SavePatient = Schemas['SavePatientRequest'];
export type PatientListItem = Schemas['PatientListItem'];

export const pageSize = 25;

const keys = {
  all: (tenantId: string) => ['tenants', tenantId, 'patients'] as const,
  search: (tenantId: string, search: string, includeArchived: boolean, page: number) =>
    ['tenants', tenantId, 'patients', 'search', search, includeArchived, page] as const,
  patient: (tenantId: string, patientId: string) => ['tenants', tenantId, 'patients', patientId] as const,
  psn: (tenantId: string, patientId: string) => ['tenants', tenantId, 'patients', patientId, 'public-services-number'] as const,
};

/** Search runs on the server (names in hy/lat/cyr, phone, card number); the list keeps showing while the next page loads. */
export function usePatientSearch(tenantId: string, search: string, includeArchived: boolean, page: number) {
  return useQuery({
    queryKey: keys.search(tenantId, search, includeArchived, page),
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/patients', {
          params: { path: { tenantId }, query: { search: search || undefined, includeArchived, page, pageSize } },
          signal,
        }),
      ),
    placeholderData: keepPreviousData,
  });
}

export function usePatient(tenantId: string, patientId: string, enabled = true) {
  return useQuery({
    queryKey: keys.patient(tenantId, patientId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}', { params: { path: { tenantId, patientId } }, signal })),
    enabled,
  });
}

/** Hints while a new card is typed: same name (any script) and birth date, or the same phone. */
export function usePossibleDuplicates(
  tenantId: string,
  query: { firstName: string; lastName: string; dateOfBirth: string; phone: string },
  exceptId: string | undefined,
  enabled: boolean,
) {
  return useQuery({
    queryKey: ['tenants', tenantId, 'patients', 'duplicates', query, exceptId],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/patients/duplicates', {
          params: {
            path: { tenantId },
            query: {
              firstName: query.firstName || undefined,
              lastName: query.lastName || undefined,
              dateOfBirth: query.dateOfBirth || undefined,
              phone: query.phone || undefined,
              exceptId,
            },
          },
          signal,
        }),
      ),
    enabled,
    staleTime: 0,
  });
}

/** Create (no patientId) or update the card, archive or restore it. All return the card. */
export function usePatientActions(tenantId: string, patientId: string | undefined) {
  const queryClient = useQueryClient();
  const onSuccess = (patient: Patient) => {
    queryClient.setQueryData(keys.patient(tenantId, patient.id), patient);
    void queryClient.invalidateQueries({ queryKey: [...keys.all(tenantId), 'search'] });
  };
  const save = useMutation({
    mutationFn: async (body: SavePatient) =>
      patientId
        ? unwrap(await api.PUT('/api/v1/tenants/{tenantId}/patients/{patientId}', { params: { path: { tenantId, patientId } }, body }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients', { params: { path: { tenantId } }, body })),
    onSuccess,
  });
  const setArchived = useMutation({
    mutationFn: async (archived: boolean) => {
      const params = { path: { tenantId, patientId: patientId ?? '' } };
      return archived
        ? unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/archive', { params }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/restore', { params }));
    },
    onSuccess,
  });
  return { save, setArchived };
}

/** ՀԾՀ is loaded only on request (button), never kept longer than the page needs it. */
export function usePublicServicesNumber(tenantId: string, patientId: string, enabled: boolean) {
  return useQuery({
    queryKey: keys.psn(tenantId, patientId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/public-services-number', { params: { path: { tenantId, patientId } }, signal })),
    enabled,
    gcTime: 0,
    staleTime: 0,
  });
}

export function useSetPublicServicesNumber(tenantId: string, patientId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (value: string | null) =>
      unwrap(
        await api.PUT('/api/v1/tenants/{tenantId}/patients/{patientId}/public-services-number', {
          params: { path: { tenantId, patientId } },
          body: { publicServicesNumber: value },
        }),
      ),
    onSuccess: (data) => {
      queryClient.setQueryData(keys.psn(tenantId, patientId), data);
      void queryClient.invalidateQueries({ queryKey: keys.patient(tenantId, patientId) });
    },
  });
}
