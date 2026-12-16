import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError, api, unwrap } from './client';

export type TreatmentPlan = Schemas['TreatmentPlanDto'];
export type TreatmentPlanItem = Schemas['TreatmentPlanItemDto'];
export type TreatmentPlanOptions = Schemas['TreatmentPlanOptionsResponse'];

const keys = {
  plans: (tenantId: string, patientId: string) => ['tenants', tenantId, 'medical', patientId, 'treatment-plans'] as const,
  options: (tenantId: string) => ['tenants', tenantId, 'treatment-plan-options'] as const,
};

/** The patient's plans (newest first) with items, totals, history and the steps the server allows now. */
export function useTreatmentPlans(tenantId: string, patientId: string, enabled = true) {
  return useQuery({
    queryKey: keys.plans(tenantId, patientId),
    enabled,
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/treatment-plans', { params: { path: { tenantId, patientId } }, signal })),
  });
}

export function useTreatmentPlanOptions(tenantId: string, enabled: boolean) {
  return useQuery({
    queryKey: keys.options(tenantId),
    enabled,
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/treatment-plans/options', { params: { path: { tenantId } }, signal })),
  });
}

/** Every step answers with the whole plan; the rules (statuses, prices, reasons) are the server's. */
export function useTreatmentPlanActions(tenantId: string, patientId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => {
    void queryClient.invalidateQueries({ queryKey: keys.plans(tenantId, patientId) });
  };
  const plan = (planId: string) => ({ params: { path: { tenantId, planId } } });
  const item = (planId: string, itemId: string) => ({ params: { path: { tenantId, planId, itemId } } });

  const create = useMutation({
    mutationFn: async (body: Schemas['CreateTreatmentPlanRequest']) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/treatment-plans', { params: { path: { tenantId, patientId } }, body })),
    onSuccess,
  });
  const step = useMutation({
    mutationFn: async ({ planId, action, reason, note }: { planId: string; action: 'propose' | 'returnToDraft' | 'approve' | 'cancel'; reason?: string; note?: string }) => {
      switch (action) {
        case 'propose':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/propose', plan(planId)));
        case 'returnToDraft':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/return-to-draft', plan(planId)));
        case 'approve':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/approve', { ...plan(planId), body: { note: note ?? null } }));
        case 'cancel':
          return unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/cancel', { ...plan(planId), body: { reason: reason ?? '' } }));
      }
    },
    onSuccess,
  });
  const addItem = useMutation({
    mutationFn: async ({ planId, body }: { planId: string; body: Schemas['AddTreatmentPlanItemRequest'] }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/items', { ...plan(planId), body })),
    onSuccess,
  });
  const changePrice = useMutation({
    mutationFn: async ({ planId, itemId, body }: { planId: string; itemId: string; body: Schemas['ChangeTreatmentPlanItemPriceRequest'] }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/items/{itemId}/price', { ...item(planId, itemId), body })),
    onSuccess,
  });
  const cancelItem = useMutation({
    mutationFn: async ({ planId, itemId, reason }: { planId: string; itemId: string; reason: string }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/items/{itemId}/cancel', { ...item(planId, itemId), body: { reason } })),
    onSuccess,
  });
  const reorder = useMutation({
    mutationFn: async ({ planId, itemIds }: { planId: string; itemIds: string[] }) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/order', { ...plan(planId), body: { itemIds } })),
    onSuccess,
  });
  // Booked through the booking engine; a lost answer is retried with the same Idempotency-Key.
  const book = useMutation({
    mutationFn: async ({ planId, itemId, body, idempotencyKey }: { planId: string; itemId: string; body: Schemas['BookTreatmentPlanItemRequest']; idempotencyKey: string }) =>
      unwrap(
        await api.POST('/api/v1/tenants/{tenantId}/treatment-plans/{planId}/items/{itemId}/book', {
          params: { path: { tenantId, planId, itemId }, header: { 'Idempotency-Key': idempotencyKey } },
          body,
        }),
      ),
    retry: (failures, error) => failures < 2 && !(error instanceof ApiError),
    retryDelay: 1000,
    onSuccess: () => {
      onSuccess();
      void queryClient.invalidateQueries({ queryKey: ['tenants', tenantId, 'appointments'] });
    },
  });
  return { create, step, addItem, changePrice, cancelItem, reorder, book };
}
