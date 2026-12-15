import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, unwrap } from './client';
import { queryKeys } from './queries';

export type Role = Schemas['RoleResponse'];
export type MemberDetails = Schemas['MemberDetailsResponse'];
export type SaveProfile = Schemas['SaveEmployeeProfileRequest'];
export type InviteMember = Schemas['InviteMemberRequest'];

const keys = {
  roles: (tenantId: string) => ['tenants', tenantId, 'roles'] as const,
  member: (tenantId: string, membershipId: string) => ['tenants', tenantId, 'members', membershipId] as const,
  specializations: (tenantId: string) => ['tenants', tenantId, 'specializations'] as const,
};

/** Roles in the order people think about them, not alphabetical. Unknown (custom) roles go last. */
const roleOrder = ['ClinicOwner', 'ClinicAdmin', 'Doctor', 'DentalAssistant', 'Receptionist', 'Accountant'];

export function sortRoleCodes(codes: readonly string[]): string[] {
  const rank = (c: string) => (roleOrder.includes(c) ? roleOrder.indexOf(c) : roleOrder.length);
  return [...codes].sort((a, b) => rank(a) - rank(b) || a.localeCompare(b));
}

export function useRoles(tenantId: string, enabled = true) {
  return useQuery({
    enabled,
    queryKey: keys.roles(tenantId),
    queryFn: async ({ signal }) => unwrap(await api.GET('/api/v1/tenants/{tenantId}/roles', { params: { path: { tenantId } }, signal })),
    select: (roles) => {
      const order = sortRoleCodes(roles.map((r) => r.code));
      return [...roles].sort((a, b) => order.indexOf(a.code) - order.indexOf(b.code));
    },
  });
}

export function useSpecializations(tenantId: string) {
  return useQuery({
    queryKey: keys.specializations(tenantId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/specializations', { params: { path: { tenantId } }, signal })),
    staleTime: Infinity,
  });
}

export function useMember(tenantId: string, membershipId: string) {
  return useQuery({
    queryKey: keys.member(tenantId, membershipId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/members/{membershipId}', { params: { path: { tenantId, membershipId } }, signal })),
  });
}

export function useInviteMember(tenantId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (body: InviteMember) =>
      unwrap(await api.POST('/api/v1/tenants/{tenantId}/members/invitations', { params: { path: { tenantId } }, body })),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.members(tenantId) }),
  });
}

type MemberAction =
  | { kind: 'roles'; roles: string[] }
  | { kind: 'access'; enabled: boolean }
  | { kind: 'profile'; profile: SaveProfile };

/** Every change returns the updated member; the list and the caller's own permissions may change too. */
export function useMemberAction(tenantId: string, membershipId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: MemberAction): Promise<MemberDetails> => {
      const params = { path: { tenantId, membershipId } };
      switch (action.kind) {
        case 'roles':
          return unwrap(await api.PUT('/api/v1/tenants/{tenantId}/members/{membershipId}/roles', { params, body: { roles: action.roles } }));
        case 'access':
          return action.enabled
            ? unwrap(await api.POST('/api/v1/tenants/{tenantId}/members/{membershipId}/enable', { params }))
            : unwrap(await api.POST('/api/v1/tenants/{tenantId}/members/{membershipId}/disable', { params }));
        case 'profile':
          return unwrap(await api.PUT('/api/v1/tenants/{tenantId}/members/{membershipId}/profile', { params, body: action.profile }));
      }
    },
    onSuccess: (member) => {
      queryClient.setQueryData(keys.member(tenantId, membershipId), member);
      void queryClient.invalidateQueries({ queryKey: queryKeys.members(tenantId), exact: true });
      if (member.isSelf) void queryClient.invalidateQueries({ queryKey: queryKeys.tenant(tenantId), exact: true });
    },
  });
}
