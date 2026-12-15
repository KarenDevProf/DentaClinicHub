import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ensureOk, unwrap } from './client';

export type Category = Schemas['CategoryResponse'];
export type Service = Schemas['ServiceResponse'];
export type SaveService = Schemas['SaveServiceRequest'];
export type Price = Schemas['PriceResponse'];
export type SetPrice = Schemas['SetPriceRequest'];
export type ServiceDoctor = Schemas['ServiceDoctorDto'];

const keys = {
  categories: (tenantId: string) => ['tenants', tenantId, 'service-categories'] as const,
  services: (tenantId: string) => ['tenants', tenantId, 'services'] as const,
  prices: (tenantId: string, serviceId: string) => ['tenants', tenantId, 'services', serviceId, 'prices'] as const,
};

const path = (tenantId: string) => ({ path: { tenantId } });

export function useCategories(tenantId: string) {
  return useQuery({
    queryKey: keys.categories(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/service-categories', { params: path(tenantId), signal })),
  });
}

export function useCategoryActions(tenantId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: keys.categories(tenantId) });
  const create = useMutation({
    mutationFn: async (name: string) => unwrap(await api.POST('/api/v1/tenants/{tenantId}/service-categories', { params: path(tenantId), body: { name } })),
    onSuccess,
  });
  const setArchived = useMutation({
    mutationFn: async ({ categoryId, archived }: { categoryId: string; archived: boolean }) => {
      const params = { path: { tenantId, categoryId } };
      return archived
        ? unwrap(await api.POST('/api/v1/tenants/{tenantId}/service-categories/{categoryId}/archive', { params }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/service-categories/{categoryId}/restore', { params }));
    },
    onSuccess,
  });
  return { create, setArchived };
}

export function useServices(tenantId: string) {
  return useQuery({
    queryKey: keys.services(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/services', { params: path(tenantId), signal })),
  });
}

/** Create (no serviceId) or update a service, archive/restore, set its doctors. All return the service. */
export function useServiceActions(tenantId: string, serviceId: string | undefined) {
  const queryClient = useQueryClient();
  const onSuccess = () => queryClient.invalidateQueries({ queryKey: keys.services(tenantId) });
  const save = useMutation({
    mutationFn: async (body: SaveService) =>
      serviceId
        ? unwrap(await api.PUT('/api/v1/tenants/{tenantId}/services/{serviceId}', { params: { path: { tenantId, serviceId } }, body }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/services', { params: path(tenantId), body })),
    onSuccess,
  });
  const setArchived = useMutation({
    mutationFn: async (archived: boolean) => {
      const params = { path: { tenantId, serviceId: serviceId ?? '' } };
      return archived
        ? unwrap(await api.POST('/api/v1/tenants/{tenantId}/services/{serviceId}/archive', { params }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/services/{serviceId}/restore', { params }));
    },
    onSuccess,
  });
  const setDoctors = useMutation({
    mutationFn: async (doctors: ServiceDoctor[]) =>
      unwrap(await api.PUT('/api/v1/tenants/{tenantId}/services/{serviceId}/doctors', { params: { path: { tenantId, serviceId: serviceId ?? '' } }, body: { doctors } })),
    onSuccess,
  });
  return { save, setArchived, setDoctors };
}

export function usePrices(tenantId: string, serviceId: string) {
  return useQuery({
    queryKey: keys.prices(tenantId, serviceId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/services/{serviceId}/prices', { params: { path: { tenantId, serviceId } }, signal })),
  });
}

export function usePriceActions(tenantId: string, serviceId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () =>
    Promise.all([
      queryClient.invalidateQueries({ queryKey: keys.prices(tenantId, serviceId) }),
      queryClient.invalidateQueries({ queryKey: keys.services(tenantId), exact: true }),
    ]);
  const add = useMutation({
    mutationFn: async (body: SetPrice) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/services/{serviceId}/prices', { params: { path: { tenantId, serviceId } }, body })),
    onSuccess,
  });
  const remove = useMutation({
    mutationFn: async (priceId: string) =>
      ensureOk(await api.DELETE('/api/v1/tenants/{tenantId}/services/{serviceId}/prices/{priceId}', { params: { path: { tenantId, serviceId, priceId } } })),
    onSuccess,
  });
  return { add, remove };
}
