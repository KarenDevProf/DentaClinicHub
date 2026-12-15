import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ensureOk, unwrap } from './client';

export type MyTenant = Schemas['MyTenantResponse'];
export type Tenant = Schemas['TenantResponse'];
export type Member = Schemas['MemberResponse'];
export type PendingInvitation = Schemas['PendingInvitationResponse'];
export type AuditLogEntry = Schemas['AuditLogEntryResponse'];

export const queryKeys = {
  myTenants: ['me', 'tenants'] as const,
  myInvitations: ['me', 'invitations'] as const,
  tenant: (tenantId: string) => ['tenants', tenantId] as const,
  members: (tenantId: string) => ['tenants', tenantId, 'members'] as const,
  auditLog: (tenantId: string) => ['tenants', tenantId, 'audit-log'] as const,
};

export function useMyTenants() {
  return useQuery({
    queryKey: queryKeys.myTenants,
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/me/tenants', { signal })),
  });
}

export function useMyInvitations() {
  return useQuery({
    queryKey: queryKeys.myInvitations,
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/me/invitations', { signal })),
  });
}

export function useAcceptInvitation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (tenantId: string) =>
      ensureOk(await api.POST('/api/v1/me/invitations/{tenantId}/accept', { params: { path: { tenantId } } })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ['me'] }),
  });
}

/** The current clinic with the caller's permissions (the server decides them; the UI only hides what is not allowed). */
export function useTenant(tenantId: string) {
  return useQuery({
    queryKey: queryKeys.tenant(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}', { params: { path: { tenantId } }, signal })),
  });
}

export function useMembers(tenantId: string) {
  return useQuery({
    queryKey: queryKeys.members(tenantId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/members', { params: { path: { tenantId } }, signal })),
  });
}

export function useAuditLog(tenantId: string) {
  return useQuery({
    queryKey: queryKeys.auditLog(tenantId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/audit-log', { params: { path: { tenantId }, query: { take: 50 } }, signal })),
  });
}
