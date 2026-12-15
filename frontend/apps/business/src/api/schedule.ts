import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ensureOk, unwrap } from './client';

export type DoctorShift = Schemas['DoctorShiftDto'];
export type ScheduleException = Schemas['ScheduleExceptionResponse'];
export type CreateScheduleException = Schemas['CreateScheduleExceptionRequest'];

export const exceptionKinds = ['Vacation', 'SickLeave', 'ExternalBusy', 'Training', 'Other'] as const;

const keys = {
  schedule: (tenantId: string, membershipId: string) => ['tenants', tenantId, 'members', membershipId, 'schedule'] as const,
  exceptions: (tenantId: string, membershipId: string) => ['tenants', tenantId, 'members', membershipId, 'schedule-exceptions'] as const,
};

export function useDoctorSchedule(tenantId: string, membershipId: string) {
  return useQuery({
    queryKey: keys.schedule(tenantId, membershipId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/members/{membershipId}/schedule', { params: { path: { tenantId, membershipId } }, signal })),
  });
}

export function useSaveDoctorSchedule(tenantId: string, membershipId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (shifts: DoctorShift[]) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/members/{membershipId}/schedule', { params: { path: { tenantId, membershipId } }, body: { shifts } })),
    onSuccess: (schedule) => queryClient.setQueryData(keys.schedule(tenantId, membershipId), schedule),
  });
}

/** Exceptions overlapping the local dates [from, to] ("YYYY-MM-DD"). */
export function useScheduleExceptions(tenantId: string, membershipId: string, from: string, to: string) {
  return useQuery({
    queryKey: [...keys.exceptions(tenantId, membershipId), from, to],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/members/{membershipId}/schedule-exceptions', {
          params: { path: { tenantId, membershipId }, query: { from, to } },
          signal,
        }),
      ),
  });
}

export function useScheduleExceptionActions(tenantId: string, membershipId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: keys.exceptions(tenantId, membershipId) });
  const add = useMutation({
    mutationFn: async (body: CreateScheduleException) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/members/{membershipId}/schedule-exceptions', { params: { path: { tenantId, membershipId } }, body })),
    onSuccess,
  });
  const remove = useMutation({
    mutationFn: async (exceptionId: string) =>
      ensureOk(
        await api.DELETE('/api/v1/tenants/{tenantId}/members/{membershipId}/schedule-exceptions/{exceptionId}', {
          params: { path: { tenantId, membershipId, exceptionId } },
        }),
      ),
    onSuccess,
  });
  return { add, remove };
}
