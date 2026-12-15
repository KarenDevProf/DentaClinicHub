import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { moved } from '../../api/rooms';
import { initI18n } from '../../i18n';
import { json, signedInUser, stubBff, tenantA } from '../../test/fakeBff';
import { renderApp, tenantWith } from '../../test/renderApp';

beforeAll(async () => {
  await initI18n('en');
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.resetModules();
});

const base = `/api/v1/tenants/${tenantA}`;
const branch = { id: 'b1', name: 'Main', address: null, city: null, phone: null, timeZoneId: 'Asia/Yerevan', isArchived: false, openingHours: [] };
const rooms = [
  { id: 'r1', branchId: 'b1', name: 'Room 1', kind: 'Treatment', isArchived: false, chairs: [{ id: 'c1', roomId: 'r1', name: 'Chair 1', isArchived: false }] },
  { id: 'r2', branchId: 'b1', name: 'X-ray', kind: 'XRay', isArchived: false, chairs: [] },
  { id: 'r3', branchId: 'b1', name: 'Old', kind: 'Other', isArchived: true, chairs: [] },
];

describe('moved', () => {
  it('swaps with the neighbour and ignores moves past the ends', () => {
    expect(moved(['a', 'b', 'c'], 1, -1)).toEqual(['b', 'a', 'c']);
    expect(moved(['a', 'b', 'c'], 2, 1)).toEqual(['a', 'b', 'c']);
  });
});

describe('Rooms and chairs', () => {
  it('reorders rooms keeping archived ones last and adds a chair', async () => {
    const bodies: unknown[] = [];
    const record = async (request: Request) => {
      bodies.push(await request.clone().json());
      return json({});
    };
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Clinics.Read', 'Clinics.Manage']),
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/branches/b1/rooms`]: rooms,
      [`PUT ${base}/branches/b1/rooms/order`]: async (request: Request) => {
        await record(request);
        return new Response(null, { status: 204 });
      },
      [`POST ${base}/rooms/r1/chairs`]: record,
    });
    await renderApp(`/t/${tenantA}/clinic/branches/b1`);

    await userEvent.click(await screen.findByRole('button', { name: 'Move X-ray up' }));
    const room1 = screen.getAllByTestId('room')[0] as HTMLElement;
    await userEvent.type(within(room1).getByRole('textbox', { name: 'New chair in Room 1' }), 'Chair 2');
    await userEvent.click(within(room1).getByRole('button', { name: 'Add' }));

    await vi.waitFor(() => expect(bodies).toHaveLength(2));
    expect(bodies).toEqual([{ ids: ['r2', 'r1', 'r3'] }, { name: 'Chair 2' }]);
  });

  it('shows the reason when a room with chairs cannot be archived', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Clinics.Read', 'Clinics.Manage']),
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/branches/b1/rooms`]: rooms,
      [`POST ${base}/rooms/r1/archive`]: () => json({ status: 400, field: 'room', code: 'hasActiveChairs' }, 400),
    });
    await renderApp(`/t/${tenantA}/clinic/branches/b1`);

    const room1 = (await screen.findAllByTestId('room'))[0] as HTMLElement;
    await userEvent.click(within(room1).getAllByRole('button', { name: 'Archive' })[0] as HTMLElement);

    expect(await screen.findByText('Archive the chairs of this room first')).toBeInTheDocument();
  });

  it('is read-only without Clinics.Manage', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Clinics.Read']),
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/branches/b1/rooms`]: rooms,
    });
    await renderApp(`/t/${tenantA}/clinic/branches/b1`);

    expect(await screen.findByText('Chair 1')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Add' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Move/ })).not.toBeInTheDocument();
  });
});
