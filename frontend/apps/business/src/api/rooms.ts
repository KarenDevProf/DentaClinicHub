import type { Schemas } from '@dch/api-client';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, ensureOk, unwrap } from './client';

export type Room = Schemas['RoomResponse'];
export type Chair = Schemas['ChairResponse'];
export const roomKinds = ['Treatment', 'Surgery', 'XRay', 'Other'] as const;
export type RoomKind = (typeof roomKinds)[number];

const roomsKey = (tenantId: string, branchId: string) => ['tenants', tenantId, 'branches', branchId, 'rooms'] as const;

export function useRooms(tenantId: string, branchId: string) {
  return useQuery({
    queryKey: roomsKey(tenantId, branchId),
    queryFn: async ({ signal }) =>
      unwrap(await api.GET('/api/v1/tenants/{tenantId}/branches/{branchId}/rooms', { params: { path: { tenantId, branchId } }, signal })),
  });
}

type RoomAction =
  | { type: 'addRoom'; name: string; kind: RoomKind }
  | { type: 'updateRoom'; roomId: string; name: string; kind: RoomKind }
  | { type: 'archiveRoom' | 'restoreRoom'; roomId: string }
  | { type: 'reorderRooms'; ids: string[] }
  | { type: 'addChair'; roomId: string; name: string }
  | { type: 'renameChair'; chairId: string; name: string }
  | { type: 'archiveChair' | 'restoreChair'; chairId: string }
  | { type: 'reorderChairs'; roomId: string; ids: string[] };

/** Every change to rooms and chairs of one branch; the list is reloaded afterwards. */
export function useRoomActions(tenantId: string, branchId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (action: RoomAction): Promise<void> => {
      const room = (roomId: string) => ({ params: { path: { tenantId, roomId } } });
      const chair = (chairId: string) => ({ params: { path: { tenantId, chairId } } });
      switch (action.type) {
        case 'addRoom':
          unwrap(
            await api.POST('/api/v1/tenants/{tenantId}/branches/{branchId}/rooms', {
              params: { path: { tenantId, branchId } },
              body: { name: action.name, kind: action.kind },
            }),
          );
          return;
        case 'updateRoom':
          unwrap(await api.PUT('/api/v1/tenants/{tenantId}/rooms/{roomId}', { ...room(action.roomId), body: { name: action.name, kind: action.kind } }));
          return;
        case 'archiveRoom':
          unwrap(await api.POST('/api/v1/tenants/{tenantId}/rooms/{roomId}/archive', room(action.roomId)));
          return;
        case 'restoreRoom':
          unwrap(await api.POST('/api/v1/tenants/{tenantId}/rooms/{roomId}/restore', room(action.roomId)));
          return;
        case 'reorderRooms':
          ensureOk(
            await api.PUT('/api/v1/tenants/{tenantId}/branches/{branchId}/rooms/order', {
              params: { path: { tenantId, branchId } },
              body: { ids: action.ids },
            }),
          );
          return;
        case 'addChair':
          unwrap(await api.POST('/api/v1/tenants/{tenantId}/rooms/{roomId}/chairs', { ...room(action.roomId), body: { name: action.name } }));
          return;
        case 'renameChair':
          unwrap(await api.PUT('/api/v1/tenants/{tenantId}/chairs/{chairId}', { ...chair(action.chairId), body: { name: action.name } }));
          return;
        case 'archiveChair':
          unwrap(await api.POST('/api/v1/tenants/{tenantId}/chairs/{chairId}/archive', chair(action.chairId)));
          return;
        case 'restoreChair':
          unwrap(await api.POST('/api/v1/tenants/{tenantId}/chairs/{chairId}/restore', chair(action.chairId)));
          return;
        case 'reorderChairs':
          ensureOk(await api.PUT('/api/v1/tenants/{tenantId}/rooms/{roomId}/chairs/order', { ...room(action.roomId), body: { ids: action.ids } }));
          return;
      }
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: roomsKey(tenantId, branchId) }),
  });
}

/** Ids with the item at `index` moved one place up (-1) or down (+1). */
export function moved(ids: readonly string[], index: number, direction: -1 | 1): string[] {
  const target = index + direction;
  if (target < 0 || target >= ids.length) return [...ids];
  const next = [...ids];
  [next[index], next[target]] = [next[target] as string, next[index] as string];
  return next;
}
