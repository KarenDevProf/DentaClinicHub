import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { moved, type Room, type RoomKind, roomKinds, useRoomActions, useRooms } from '../../api/rooms';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError } from '../../components/Form';
import { ErrorState, Loading } from '../../components/States';
import { InlineName } from './InlineName';
import { useCanManageClinic } from './permissions';

type Actions = ReturnType<typeof useRoomActions>;

const smallButton = 'rounded px-2 py-1 text-xs font-medium text-slate-600 ring-1 ring-slate-300 hover:bg-slate-50 disabled:opacity-40';

/** Active ids moved within the active part; archived ids stay at the end (the server wants the full list). */
function reorder<T extends { id: string; isArchived: boolean }>(items: readonly T[], index: number, direction: -1 | 1): string[] {
  const active = items.filter((i) => !i.isArchived).map((i) => i.id);
  return [...moved(active, index, direction), ...items.filter((i) => i.isArchived).map((i) => i.id)];
}

function KindSelect({ value, onChange, disabled, label }: { value: string; onChange: (kind: RoomKind) => void; disabled?: boolean; label: string }) {
  const { t } = useTranslation();
  return (
    <select
      aria-label={label}
      value={value}
      disabled={disabled}
      onChange={(e) => onChange(e.target.value as RoomKind)}
      className="rounded-md border border-slate-300 bg-white px-2 py-1 text-sm"
    >
      {roomKinds.map((k) => (
        <option key={k} value={k}>
          {t(`rooms.kind.${k}`)}
        </option>
      ))}
    </select>
  );
}

function AddForm({ label, onAdd, children }: { label: string; onAdd: (name: string) => void; children?: React.ReactNode }) {
  const { t } = useTranslation();
  const [name, setName] = useState('');
  return (
    <form
      className="flex flex-wrap items-center gap-2"
      onSubmit={(e) => {
        e.preventDefault();
        onAdd(name);
        setName('');
      }}
    >
      <input aria-label={label} placeholder={label} value={name} required onChange={(e) => setName(e.target.value)} className="rounded-md border border-slate-300 px-2 py-1 text-sm" />
      {children}
      <button type="submit" className="rounded-md bg-teal-700 px-3 py-1 text-sm font-medium text-white hover:bg-teal-800">
        {t('rooms.add')}
      </button>
    </form>
  );
}

function RoomCard({ room, index, rooms, actions, canManage }: { room: Room; index: number; rooms: readonly Room[]; actions: Actions; canManage: boolean }) {
  const { t } = useTranslation();
  const activeRooms = rooms.filter((r) => !r.isArchived).length;
  const activeChairs = room.chairs.filter((c) => !c.isArchived);
  const busy = actions.isPending;

  return (
    <li className={`rounded-lg bg-white p-4 ring-1 ring-slate-200 ${room.isArchived ? 'opacity-60' : ''}`} data-testid="room">
      <div className="flex flex-wrap items-center gap-3">
        <span className="font-medium">
          <InlineName
            value={room.name}
            label={t('rooms.roomName')}
            canEdit={canManage && !room.isArchived}
            onSave={(name) => actions.mutate({ type: 'updateRoom', roomId: room.id, name, kind: room.kind as RoomKind })}
          />
        </span>
        <KindSelect
          label={t('rooms.kindLabel', { name: room.name })}
          value={room.kind}
          disabled={!canManage || room.isArchived || busy}
          onChange={(kind) => actions.mutate({ type: 'updateRoom', roomId: room.id, name: room.name, kind })}
        />
        {room.isArchived && <span className="rounded bg-slate-200 px-2 py-0.5 text-xs">{t('branch.archived')}</span>}
        {canManage && (
          <span className="ml-auto flex gap-1">
            {!room.isArchived && (
              <>
                <button type="button" className={smallButton} aria-label={t('rooms.up', { name: room.name })} disabled={busy || index === 0}
                  onClick={() => actions.mutate({ type: 'reorderRooms', ids: reorder(rooms, index, -1) })}>↑</button>
                <button type="button" className={smallButton} aria-label={t('rooms.down', { name: room.name })} disabled={busy || index === activeRooms - 1}
                  onClick={() => actions.mutate({ type: 'reorderRooms', ids: reorder(rooms, index, 1) })}>↓</button>
              </>
            )}
            <button type="button" className={smallButton} disabled={busy}
              onClick={() => actions.mutate({ type: room.isArchived ? 'restoreRoom' : 'archiveRoom', roomId: room.id })}>
              {room.isArchived ? t('branch.restore') : t('branch.archive')}
            </button>
          </span>
        )}
      </div>

      <ul className="mt-3 space-y-1 pl-4">
        {room.chairs.length === 0 && <li className="text-sm text-slate-500">{t('rooms.noChairs')}</li>}
        {room.chairs.map((chair) => {
          const chairIndex = activeChairs.findIndex((c) => c.id === chair.id);
          return (
            <li key={chair.id} className={`flex items-center gap-2 text-sm ${chair.isArchived ? 'text-slate-400' : ''}`}>
              <span aria-hidden>🦷</span>
              <InlineName
                value={chair.name}
                label={t('rooms.chairName')}
                canEdit={canManage && !chair.isArchived}
                onSave={(name) => actions.mutate({ type: 'renameChair', chairId: chair.id, name })}
              />
              {chair.isArchived && <span className="rounded bg-slate-200 px-2 py-0.5 text-xs">{t('branch.archived')}</span>}
              {canManage && (
                <span className="ml-auto flex gap-1">
                  {!chair.isArchived && (
                    <>
                      <button type="button" className={smallButton} aria-label={t('rooms.up', { name: chair.name })} disabled={busy || chairIndex === 0}
                        onClick={() => actions.mutate({ type: 'reorderChairs', roomId: room.id, ids: reorder(room.chairs, chairIndex, -1) })}>↑</button>
                      <button type="button" className={smallButton} aria-label={t('rooms.down', { name: chair.name })} disabled={busy || chairIndex === activeChairs.length - 1}
                        onClick={() => actions.mutate({ type: 'reorderChairs', roomId: room.id, ids: reorder(room.chairs, chairIndex, 1) })}>↓</button>
                    </>
                  )}
                  <button type="button" className={smallButton} disabled={busy || (chair.isArchived && room.isArchived)}
                    onClick={() => actions.mutate({ type: chair.isArchived ? 'restoreChair' : 'archiveChair', chairId: chair.id })}>
                    {chair.isArchived ? t('branch.restore') : t('branch.archive')}
                  </button>
                </span>
              )}
            </li>
          );
        })}
      </ul>
      {canManage && !room.isArchived && (
        <div className="mt-3 pl-4">
          <AddForm label={t('rooms.newChair', { room: room.name })} onAdd={(name) => actions.mutate({ type: 'addChair', roomId: room.id, name })} />
        </div>
      )}
    </li>
  );
}

/** Rooms of a branch and the chairs in them (task 2.2). The calendar will book chairs (phase 3). */
export function RoomsSection({ branchId, branchArchived }: { branchId: string; branchArchived: boolean }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const rooms = useRooms(tenant.id, branchId);
  const actions = useRoomActions(tenant.id, branchId);
  const [kind, setKind] = useState<RoomKind>('Treatment');

  return (
    <section aria-labelledby="rooms-title" className="max-w-3xl space-y-3">
      <h3 id="rooms-title" className="text-base font-semibold">
        {t('rooms.title')}
      </h3>
      <p className="text-sm text-slate-500">{t('rooms.hint')}</p>
      <FormError error={actions.error} fields={[]} />
      {rooms.isPending ? (
        <Loading />
      ) : rooms.isError ? (
        <ErrorState onRetry={() => void rooms.refetch()} />
      ) : (
        <ul className="space-y-3">
          {rooms.data.length === 0 && <li className="text-sm text-slate-500">{t('rooms.empty')}</li>}
          {rooms.data.map((room) => (
            <RoomCard key={room.id} room={room} index={rooms.data.filter((r) => !r.isArchived).indexOf(room)} rooms={rooms.data} actions={actions} canManage={canManage} />
          ))}
        </ul>
      )}
      {canManage && !branchArchived && (
        <AddForm label={t('rooms.newRoom')} onAdd={(name) => actions.mutate({ type: 'addRoom', name, kind })}>
          <KindSelect label={t('rooms.newRoomKind')} value={kind} onChange={setKind} />
        </AddForm>
      )}
    </section>
  );
}
