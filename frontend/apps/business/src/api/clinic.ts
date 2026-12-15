import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ensureOk, unwrap } from './client';

export type Clinic = Schemas['ClinicResponse'];
export type UpdateClinic = Schemas['UpdateClinicRequest'];
export type Branch = Schemas['BranchResponse'];
export type SaveBranch = Schemas['SaveBranchRequest'];
export type OpeningInterval = Schemas['OpeningIntervalDto'];
export type ClosureDay = Schemas['ClosureDayResponse'];
export type CreateClosureDay = Schemas['CreateClosureDayRequest'];

const keys = {
  clinic: (tenantId: string) => ['tenants', tenantId, 'clinic'] as const,
  branches: (tenantId: string) => ['tenants', tenantId, 'branches'] as const,
  closures: (tenantId: string, year: number) => ['tenants', tenantId, 'closure-days', year] as const,
};

const tenantPath = (tenantId: string) => ({ path: { tenantId } });

export function useClinic(tenantId: string) {
  return useQuery({
    queryKey: keys.clinic(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/clinic', { params: tenantPath(tenantId), signal })),
  });
}

export function useUpdateClinic(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: UpdateClinic) => unwrap(await api.PUT('/api/v1/tenants/{tenantId}/clinic', { params: tenantPath(tenantId), body })),
    onSuccess: (clinic) => {
      queryClient.setQueryData(keys.clinic(tenantId), clinic);
      // The clinic name is also shown in the top bar.
      void queryClient.invalidateQueries({ queryKey: ['tenants', tenantId], exact: true });
      void queryClient.invalidateQueries({ queryKey: ['me', 'tenants'] });
    },
  });
}

export function useBranches(tenantId: string) {
  return useQuery({
    queryKey: keys.branches(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/branches', { params: tenantPath(tenantId), signal })),
  });
}

/** Create (no branchId) or update a branch. */
export function useSaveBranch(tenantId: string, branchId: string | undefined) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: SaveBranch) =>
      branchId
        ? unwrap(await api.PUT('/api/v1/tenants/{tenantId}/branches/{branchId}', { params: { path: { tenantId, branchId } }, body }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/branches', { params: tenantPath(tenantId), body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: keys.branches(tenantId) }),
  });
}

export function useSetBranchArchived(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ branchId, archived }: { branchId: string; archived: boolean }) => {
      const params = { path: { tenantId, branchId } };
      return archived
        ? unwrap(await api.POST('/api/v1/tenants/{tenantId}/branches/{branchId}/archive', { params }))
        : unwrap(await api.POST('/api/v1/tenants/{tenantId}/branches/{branchId}/restore', { params }));
    },
    onSuccess: () => queryClient.invalidateQueries({ queryKey: keys.branches(tenantId) }),
  });
}

export function useClosureDays(tenantId: string, year: number) {
  return useQuery({
    queryKey: keys.closures(tenantId, year),
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/closure-days', {
          params: { path: { tenantId }, query: { from: `${year}-01-01`, to: `${year}-12-31` } },
          signal,
        }),
      ),
  });
}

export function useAddClosureDay(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: CreateClosureDay) => unwrap(await api.POST('/api/v1/tenants/{tenantId}/closure-days', { params: tenantPath(tenantId), body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['tenants', tenantId, 'closure-days'] }),
  });
}

export function useDeleteClosureDay(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (closureId: string) =>
      ensureOk(await api.DELETE('/api/v1/tenants/{tenantId}/closure-days/{closureId}', { params: { path: { tenantId, closureId } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['tenants', tenantId, 'closure-days'] }),
  });
}
