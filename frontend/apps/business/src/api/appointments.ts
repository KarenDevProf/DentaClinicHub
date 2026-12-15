import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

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
    onSuccess: () => void queryClient.invalidateQueries({ queryKey: keys.all(tenantId) }),
  });
}
