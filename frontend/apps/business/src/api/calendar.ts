import type { Schemas } from '@dch/api-client';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type CalendarGrid = Schemas['CalendarResponse'];

/** v2.1 §4: no push yet, so the calendar refreshes itself every 30 s and when the window gets focus again. */
const live = { refetchInterval: 30_000, refetchOnWindowFocus: true, placeholderData: keepPreviousData } as const;

/** Chairs, doctors, opening hours, shifts, absences and closed days of a branch for local dates [from, to]. */
export function useCalendarGrid(tenantId: string, branchId: string, from: string, to: string, enabled = true) {
  return useQuery({
    queryKey: ['tenants', tenantId, 'calendar', branchId, from, to],
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/calendar', { params: { path: { tenantId }, query: { branchId, from, to } }, signal })),
    enabled: enabled && branchId !== '',
    ...live,
  });
}

/** Visits of a branch in [fromUtc, toUtc). The key sits under "appointments", so booking and status changes refresh it. */
export function useBranchAppointments(tenantId: string, branchId: string, fromUtc: string, toUtc: string) {
  return useQuery({
    queryKey: ['tenants', tenantId, 'appointments', 'branch', branchId, fromUtc, toUtc],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/appointments', { params: { path: { tenantId }, query: { from: fromUtc, to: toUtc, branchId } }, signal }),
      ),
    enabled: branchId !== '',
    ...live,
  });
}
