import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';

export type PatientFile = Schemas['PatientFileDto'];
export type ClinicLogo = Schemas['ClinicLogoResponse'];
export type FileCategory = 'Xray' | 'Photo' | 'Document';

const keys = {
  files: (tenantId: string, patientId: string) => ['tenants', tenantId, 'medical', patientId, 'files'] as const,
  logo: (tenantId: string) => ['tenants', tenantId, 'clinic-logo'] as const,
};

/** Files the server holds back until the virus check is done are polled until they have a result. */
const pendingPoll = (items: { scanStatus: string }[] | undefined) => (items?.some((f) => f.scanStatus === 'Pending') ? 3000 : false);

/**
 * Content is read only through the API (permission check, audit, no caching); the browser keeps no copy.
 * The URL holds no secret: without the session cookie it answers 401.
 */
export function fileContentUrl(tenantId: string, fileId: string, download = false) {
  return `/api/v1/tenants/${tenantId}/files/${fileId}/content${download ? '?download=true' : ''}`;
}

export function logoUrl(tenantId: string, version: string) {
  return `/api/v1/tenants/${tenantId}/clinic/logo?v=${version}`;
}

export function usePatientFiles(tenantId: string, patientId: string, encounterId?: string) {
  return useQuery({
    queryKey: [...keys.files(tenantId, patientId), encounterId ?? null],
    queryFn: async ({ signal }) =>
      unwrap(
        await api.GET('/api/v1/tenants/{tenantId}/patients/{patientId}/files', {
          params: { path: { tenantId, patientId }, query: encounterId ? { encounterId } : {} },
          signal,
        }),
      ),
    refetchInterval: (query) => pendingPoll(query.state.data),
  });
}

export interface UploadPatientFile {
  file: File;
  category: FileCategory;
  tooth?: string;
  description?: string;
  encounterId?: string;
}

export function usePatientFileActions(tenantId: string, patientId: string) {
  const queryClient = useQueryClient();
  const onSuccess = () => void queryClient.invalidateQueries({ queryKey: keys.files(tenantId, patientId) });
  const upload = useMutation({
    mutationFn: async ({ file, category, tooth, description, encounterId }: UploadPatientFile) => {
      const form = new FormData();
      form.append('file', file);
      form.append('category', category);
      if (tooth) form.append('tooth', tooth);
      if (description) form.append('description', description);
      if (encounterId) form.append('encounterId', encounterId);
      const request = { params: { path: { tenantId, patientId } }, body: form as never, bodySerializer: (body: unknown) => body as FormData };
      return unwrap(await api.POST('/api/v1/tenants/{tenantId}/patients/{patientId}/files', request));
    },
    onSuccess,
  });
  const withdraw = useMutation({
    mutationFn: async ({ fileId, reason }: { fileId: string; reason: string }) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/files/{fileId}/withdraw', { params: { path: { tenantId, fileId } }, body: { reason } })),
    onSuccess,
  });
  return { upload, withdraw };
}

export function useClinicLogo(tenantId: string) {
  return useQuery({
    queryKey: keys.logo(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/clinic/logo/status', { params: { path: { tenantId } }, signal })),
    refetchInterval: (query) => (query.state.data?.status === 'Pending' ? 3000 : false),
  });
}

export function useClinicLogoActions(tenantId: string) {
  const queryClient = useQueryClient();
  const onSuccess = (data: ClinicLogo) => queryClient.setQueryData(keys.logo(tenantId), data);
  const upload = useMutation({
    mutationFn: async (file: File) => {
      const form = new FormData();
      form.append('file', file);
      const request = { params: { path: { tenantId } }, body: form as never, bodySerializer: (body: unknown) => body as FormData };
      return unwrap(await api.POST('/api/v1/tenants/{tenantId}/clinic/logo', request));
    },
    onSuccess,
  });
  const remove = useMutation({
    mutationFn: async () => unwrap(await api.DELETE('/api/v1/tenants/{tenantId}/clinic/logo', { params: { path: { tenantId } } })),
    onSuccess,
  });
  return { upload, remove };
}
