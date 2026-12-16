import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, api, unwrap } from './client';

export type Appointment = Schemas['AppointmentResponse'];
export type CreateAppointment = Schemas['CreateAppointmentRequest'];
export type BookingOptions = Schemas['BookingOptionsResponse'];

const keys = {
  all: (tenantId: string) => ['tenants', tenantId, 'appointments'] as const,
  patient: (tenantId: string, patientId: string) => ['tenants', tenantId, 'appointments', 'patient', patientId] as const,
  options: (tenantId: string, branchId: string) => ['tenants', tenantId, 'booking-options', branchId] as const,
};

const day = 24 * 60 * 60 * 1000;

/** A patient's visits from half a year back to half a year ahead (the API allows a year for one patient). */
export function usePatientAppointments(tenantId: string, patientId: string) {
  return useQuery({
    queryKey: keys.patient(tenantId, patientId),
    queryFn: async ({ signal }) => {
      const now = Date.now();
      return unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/appointments', {
          params: { path: { tenantId }, query: { from: new Date(now - 182 * day).toISOString(), to: new Date(now + 182 * day).toISOString(), patientId } },
          signal,
        }),
      );
    },
  });
}

export function useBookingOptions(tenantId: string, branchId: string) {
  return useQuery({
    queryKey: keys.options(tenantId, branchId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/booking-options', { params: { path: { tenantId }, query: { branchId } }, signal })),
    enabled: branchId !== '',
  });
}

/**
 * Books through the server's booking engine. The same Idempotency-Key is sent again when the user retries the same
 * form (e.g. after a network error), so a retry never creates a second visit.
 */
export function useCreateAppointment(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ body, idempotencyKey }: { body: CreateAppointment; idempotencyKey: string }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/appointments', {
          params: { path: { tenantId }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    // A lost connection (no HTTP answer) is retried with the same key: the server books at most once (v2.1 §4).
    retry: (failures, error) => failures < 2 && !(error instanceof ApiError),
    retryDelay: 1000,
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: keys.all(tenantId) }),
  });
}

export type StatusChange = Schemas['AppointmentStatusChangeDto'];
export type AppointmentStep = 'confirm' | 'arrive' | 'start' | 'complete' | 'no-show';

/** Status steps, cancellation and moving a visit. Every rule is on the server; the UI only offers the buttons. */
export function useAppointmentActions(tenantId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => void queryClient.invalidateQueries({ queryKey: keys.all(tenantId) });
  const path = (appointmentId: string) => ({ params: { path: { tenantId, appointmentId } } });
  const step = useMutation({
    mutationFn: async ({ id, action }: { id: string; action: AppointmentStep }) => {
      switch (action) {
        case 'confirm':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/confirm', path(id)));
        case 'arrive':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/arrive', path(id)));
        case 'start':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/start', path(id)));
        case 'complete':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/complete', path(id)));
        case 'no-show':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/no-show', path(id)));
      }
    },
    onSuccess,
  });
  const cancel = useMutation({
    mutationFn: async ({ id, reason }: { id: string; reason: string }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/cancel', { ...path(id), body: { reason } })),
    onSuccess,
  });
  const reschedule = useMutation({
    mutationFn: async ({ id, startAtUtc, doctorId = null, chairId = null }: { id: string; startAtUtc: string; doctorId?: string | null; chairId?: string | null }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/reschedule', {
          ...path(id),
          body: { startAtUtc, doctorId, chairId, durationMinutes: null },
        }),
      ),
    onSuccess,
  });
  return { step, cancel, reschedule };
}

export function useAppointmentHistory(tenantId: string, appointmentId: string, enabled: boolean) {
  return useQuery({
    queryKey: [...keys.all(tenantId), appointmentId, 'history'],
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/appointments/{appointmentId}/history', { params: { path: { tenantId, appointmentId } }, signal })),
    enabled,
  });
}

export type FreeSlot = Schemas['FreeSlotDto'];
export type CreateSeries = Schemas['CreateAppointmentSeriesRequest'];
export type SeriesResult = Schemas['AppointmentSeriesResponse'];

export interface FreeSlotQuery {
  branchId: string;
  serviceIds: string[];
  doctorId?: string;
  durationMinutes?: number;
  from?: string;
}

/** Free start times from the server (task 3.7); loaded on request, a suggestion and not a hold. */
export function useFreeSlots(tenantId: string, query: FreeSlotQuery, enabled: boolean) {
  return useQuery({
    queryKey: [...keys.all(tenantId), 'free-slots', query],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/availability', {
          params: {
            path: { tenantId },
            query: {
              branchId: query.branchId,
              serviceIds: query.serviceIds.length > 0 ? query.serviceIds : undefined,
              doctorId: query.doctorId,
              durationMinutes: query.durationMinutes,
              from: query.from || undefined,
              days: 14,
              step: 15,
              limit: 8,
            },
          },
          signal,
        }),
      ),
    enabled,
    staleTime: 0,
  });
}

/** A series; retried after a lost answer with the same key (the server derives one key per visit). */
export function useCreateSeries(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ body, idempotencyKey }: { body: CreateSeries; idempotencyKey: string }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/appointments/series', {
          params: { path: { tenantId }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    retry: (failures, error) => failures < 2 && !(error instanceof ApiError),
    retryDelay: 1000,
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: keys.all(tenantId) }),
  });
}
