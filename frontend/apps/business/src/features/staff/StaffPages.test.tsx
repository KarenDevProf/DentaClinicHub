import { fireEvent, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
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
const manager = tenantWith(['Employees.Read', 'Employees.Manage', 'Clinics.Read']);
const reader = tenantWith(['Employees.Read', 'Clinics.Read']);
const roles = [
  { id: 'r1', code: 'Receptionist', name: 'Регистратор', isSystem: true, permissions: [] },
  { id: 'r2', code: 'ClinicOwner', name: 'Владелец клиники', isSystem: true, permissions: [] },
  { id: 'r3', code: 'Doctor', name: 'Врач', isSystem: true, permissions: [] },
];
const members = [
  { membershipId: 'm1', userId: 'u1', displayName: 'Demo Doctor', email: 'doctor@demo.test', status: 'Active', roles: ['Doctor'] },
];
const doctor = {
  membershipId: 'm1',
  userId: 'u1',
  displayName: 'Demo Doctor',
  email: 'doctor@demo.test',
  status: 'Active',
  roles: ['Doctor'],
  isDoctor: true,
  isSelf: false,
  canManage: true,
  canEditProfile: true,
  canEditTimeOff: true,
  profile: { phone: null, jobTitle: null, branchIds: [], specializations: ['Therapy'], calendarColor: null },
};
const branches = [{ id: 'b1', name: 'Kentron', address: null, city: null, phone: null, timeZoneId: 'Asia/Yerevan', isArchived: false, openingHours: [] }];

describe('Staff section', () => {
  it('invites a person with the chosen roles', async () => {
    let posted: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: manager,
      [`GET ${base}/members`]: members,
      [`GET ${base}/roles`]: roles,
      [`POST ${base}/members/invitations`]: async (request: Request) => {
        posted = await request.clone().json();
        return json({ membershipId: 'm2', userId: 'u2', status: 'Invited', accountCreated: true, setupEmailSent: true });
      },
    });
    await renderApp(`/t/${tenantA}/staff`);

    expect(await screen.findByRole('link', { name: 'Demo Doctor' })).toBeInTheDocument();
    expect(screen.getByRole('cell', { name: 'Doctor' })).toBeInTheDocument();
    await userEvent.click(await screen.findByRole('button', { name: 'Invite staff member' }));
    const boxes = screen.getAllByRole('checkbox');
    expect(boxes.map((b) => b.parentElement?.textContent)).toEqual(['Clinic owner', 'Doctor', 'Receptionist']);
    await userEvent.type(screen.getByLabelText(/Sign-in email/), 'new@demo.test');
    await userEvent.type(screen.getByLabelText(/Full name/), 'New Receptionist');
    await userEvent.click(screen.getByRole('checkbox', { name: 'Receptionist' }));
    await userEvent.click(screen.getByRole('button', { name: 'Send invitation' }));

    expect(await screen.findByText(/Invitation sent/)).toBeInTheDocument();
    expect(posted).toEqual({ email: 'new@demo.test', displayName: 'New Receptionist', roles: ['Receptionist'] });
  });

  it('edits the doctor profile and shows the last-owner rule', async () => {
    let profile: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: manager,
      [`GET ${base}/members/m1`]: doctor,
      [`GET ${base}/roles`]: roles,
      [`GET ${base}/branches`]: branches,
      [`GET ${base}/specializations`]: ['General', 'Therapy', 'Surgery'],
      [`GET ${base}/members/m1/schedule`]: { shifts: [] },
      [`GET ${base}/members/m1/schedule-exceptions`]: [],
      [`PUT ${base}/members/m1/roles`]: () => json({ status: 400, title: 'x', field: 'roles', code: 'lastOwner' }, 400),
      [`PUT ${base}/members/m1/profile`]: async (request: Request) => {
        profile = await request.clone().json();
        return json({ ...doctor, profile });
      },
    });
    await renderApp(`/t/${tenantA}/staff/m1`);

    expect(await screen.findByRole('heading', { name: 'Demo Doctor' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Save roles' }));
    expect(await screen.findByText('The clinic must keep at least one active owner')).toBeInTheDocument();

    await userEvent.type(screen.getByLabelText('Work phone'), '+374 10 111111');
    await userEvent.click(await screen.findByRole('checkbox', { name: 'Kentron' }));
    await userEvent.click(await screen.findByRole('checkbox', { name: 'Oral surgery' }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByText('Saved')).toBeInTheDocument();
    expect(profile).toEqual({ phone: '+374 10 111111', jobTitle: '', branchIds: ['b1'], specializations: ['Therapy', 'Surgery'], calendarColor: null });
  });

  it('is read-only without Employees.Manage', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reader,
      [`GET ${base}/members`]: members,
      [`GET ${base}/members/m1`]: { ...doctor, canManage: false, canEditProfile: false, canEditTimeOff: false },
      [`GET ${base}/members/m1/schedule`]: { shifts: [] },
      [`GET ${base}/members/m1/schedule-exceptions`]: [],
      [`GET ${base}/roles`]: roles,
      [`GET ${base}/branches`]: branches,
      [`GET ${base}/specializations`]: ['Therapy'],
    });
    await renderApp(`/t/${tenantA}/staff`);

    await userEvent.click(await screen.findByRole('link', { name: 'Demo Doctor' }));
    expect(await screen.findByLabelText('Work phone')).toHaveAttribute('readonly');
    expect(screen.queryByRole('button', { name: 'Invite staff member' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Save roles' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Disable access' })).not.toBeInTheDocument();
    expect(await screen.findByRole('checkbox', { name: 'Doctor' })).toBeDisabled();
    expect(screen.queryByRole('button', { name: 'Save schedule' })).not.toBeInTheDocument();
    expect(screen.queryByRole('form', { name: 'Add' })).not.toBeInTheDocument();
  });

  it('saves the weekly schedule and adds external busy time without details', async () => {
    let week: unknown;
    let added: unknown;
    const busy = {
      id: 'x1',
      kind: 'ExternalBusy',
      startAtUtc: '2027-03-01T05:00:00Z',
      endAtUtc: '2027-03-01T09:00:00Z',
      startLocal: '2027-03-01T09:00:00',
      endLocal: '2027-03-01T13:00:00',
      timeZoneId: 'Asia/Yerevan',
      note: null,
    };
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: manager,
      [`GET ${base}/members/m1`]: { ...doctor, profile: { ...doctor.profile, branchIds: ['b1'] } },
      [`GET ${base}/roles`]: roles,
      [`GET ${base}/branches`]: branches,
      [`GET ${base}/specializations`]: ['Therapy'],
      [`GET ${base}/members/m1/schedule`]: { shifts: [] },
      [`GET ${base}/members/m1/schedule-exceptions`]: () => json(added ? [busy] : []),
      [`PUT ${base}/members/m1/schedule`]: async (request: Request) => {
        week = await request.clone().json();
        return json({ shifts: [{ branchId: 'b1', day: 1, start: '09:00:00', end: '18:00:00' }] });
      },
      [`POST ${base}/members/m1/schedule-exceptions`]: async (request: Request) => {
        added = await request.clone().json();
        return json(busy);
      },
    });
    await renderApp(`/t/${tenantA}/staff/m1`);

    await userEvent.click(within(await screen.findByTestId('shift-day-1')).getByRole('button', { name: '+ period' }));
    await userEvent.click(screen.getByRole('button', { name: 'Save schedule' }));
    await waitFor(() => expect(week).toEqual({ shifts: [{ branchId: 'b1', day: 1, start: '09:00:00', end: '18:00:00' }] }));

    const form = screen.getByRole('form', { name: 'Add' });
    await userEvent.selectOptions(within(form).getByLabelText('Type'), 'ExternalBusy');
    expect(within(form).queryByLabelText('Comment')).not.toBeInTheDocument();
    fireEvent.change(within(form).getByLabelText('From'), { target: { value: '2027-03-01T09:00' } });
    fireEvent.change(within(form).getByLabelText('To'), { target: { value: '2027-03-01T13:00' } });
    await userEvent.click(within(form).getByRole('button', { name: 'Add' }));

    expect(await screen.findByTestId('time-off')).toHaveTextContent('External busy');
    expect(added).toEqual({ kind: 'ExternalBusy', startLocal: '2027-03-01T09:00:00', endLocal: '2027-03-01T13:00:00', note: null });
  });
});
