import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type ImportKind = 'patients' | 'services';
export type ImportBatch = Schemas['ImportBatchResponse'];
export type ImportRow = Schemas['ImportRowResponse'];
export type ImportHistoryItem = Schemas['ImportHistoryItem'];

const keys = {
  all: (tenantId: string, kind: ImportKind) => ['tenants', tenantId, 'imports', kind] as const,
  batch: (tenantId: string, kind: ImportKind, batchId: string) => [...keys.all(tenantId, kind), batchId] as const,
};

/** Template link (a plain GET through the BFF, so the browser downloads it). */
export function templateUrl(tenantId: string, kind: ImportKind, format: 'xlsx' | 'csv', language: string): string {
  return `/api/v1/tenants/${tenantId}/imports/${kind}/template?format=${format}&language=${language}`;
}

export function useImportHistory(tenantId: string, kind: ImportKind) {
  return useQuery({
    queryKey: keys.all(tenantId, kind),
    queryFn: async ({ signal }) => {
      const params = { params: { path: { tenantId } }, signal };
      return unwrap(
        kind === 'patients'
          ? await api.GET('/api/v1/tenants/{tenantId}/imports/patients', params)
          : await api.GET('/api/v1/tenants/{tenantId}/imports/services', params),
      );
    },
  });
}

/** The draft with its row checks (made by the server on every read) or the finished import's report. */
export function useImportBatch(tenantId: string, kind: ImportKind, batchId: string | null) {
  return useQuery({
    queryKey: keys.batch(tenantId, kind, batchId ?? ''),
    enabled: batchId !== null,
    queryFn: async ({ signal }) => {
      const params = { params: { path: { tenantId, batchId: batchId ?? '' } }, signal };
      return unwrap(
        kind === 'patients'
          ? await api.GET('/api/v1/tenants/{tenantId}/imports/patients/{batchId}', params)
          : await api.GET('/api/v1/tenants/{tenantId}/imports/services/{batchId}', params),
      );
    },
  });
}

export function useImportActions(tenantId: string, kind: ImportKind) {
  const queryClient = useQueryClient();
  const store = (batch: ImportBatch) => {
    queryClient.setQueryData(keys.batch(tenantId, kind, batch.id), batch);
    void queryClient.invalidateQueries({ queryKey: keys.all(tenantId, kind), exact: true });
  };
  const path = (batchId: string) => ({ params: { path: { tenantId, batchId } } });

  const upload = useMutation({
    mutationFn: async (file: File) => {
      const form = new FormData();
      form.append('file', file);
      const request = { params: { path: { tenantId } }, body: form as never, bodySerializer: (body: unknown) => body as FormData };
      return unwrap(
        kind === 'patients'
          ? await api.POST('/api/v1/tenants/{tenantId}/imports/patients', request)
          : await api.POST('/api/v1/tenants/{tenantId}/imports/services', request),
      );
    },
    onSuccess: store,
  });
  const saveMapping = useMutation({
    mutationFn: async ({ batchId, mapping }: { batchId: string; mapping: Record<string, number | null> }) => {
      const request = { ...path(batchId), body: { mapping } };
      return unwrap(
        kind === 'patients'
          ? await api.PUT('/api/v1/tenants/{tenantId}/imports/patients/{batchId}/mapping', request)
          : await api.PUT('/api/v1/tenants/{tenantId}/imports/services/{batchId}/mapping', request),
      );
    },
    onSuccess: store,
  });
  const commit = useMutation({
    mutationFn: async ({ batchId, includeRows }: { batchId: string; includeRows: number[] }) => {
      const request = { ...path(batchId), body: { includeRows } };
      return unwrap(
        kind === 'patients'
          ? await api.POST('/api/v1/tenants/{tenantId}/imports/patients/{batchId}/commit', request)
          : await api.POST('/api/v1/tenants/{tenantId}/imports/services/{batchId}/commit', request),
      );
    },
    onSuccess: (batch) => {
      store(batch);
      // New patients or services: lists elsewhere must reload.
      void queryClient.invalidateQueries({ queryKey: ['tenants', tenantId], predicate: (q) => q.queryKey[2] !== 'imports' });
    },
  });
  const discard = useMutation({
    mutationFn: async (batchId: string) =>
      unwrap(
        kind === 'patients'
          ? await api.DELETE('/api/v1/tenants/{tenantId}/imports/patients/{batchId}', path(batchId))
          : await api.DELETE('/api/v1/tenants/{tenantId}/imports/services/{batchId}', path(batchId)),
      ),
    onSuccess: store,
  });
  return { upload, saveMapping, commit, discard };
}
