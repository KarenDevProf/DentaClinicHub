import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { zonedTimeToUtc } from '../../app/format';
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
const reception = tenantWith(['Patients.Read', 'Patients.Update', 'Appointments.Read', 'Appointments.Create', 'Clinics.Read']);
const card = {
  id: 'p1',
  patientNumber: 1,
  firstName: 'Anna',
  lastName: 'Petrosyan',
  middleName: null,
  dateOfBirth: '1990-05-01',
  gender: null,
  phone: null,
  email: null,
  address: null,
  preferredLanguage: 'hy-AM',
  emergencyContact: null,
  source: null,
  hasPublicServicesNumber: false,
  isMinor: false,
  hasActiveDataConsent: true,
  isArchived: false,
  createdAtUtc: '2026-12-15T08:00:00Z',
  updatedAtUtc: '2026-12-15T08:00:00Z',
};
const branch = { id: 'b1', name: 'Kentron', address: null, city: null, phone: null, timeZoneId: 'Asia/Yerevan', isArchived: false, openingHours: [] };
const options = {
  doctors: [{ doctorId: 'd1', name: 'Doctor One' }],
  chairs: [{ chairId: 'c1', name: 'Chair 1', roomName: 'Room 1' }],
  services: [
    { serviceId: 's1', name: 'Filling', durationMinutes: 60, doctorIds: [] },
    { serviceId: 's2', name: 'Implant', durationMinutes: 30, doctorIds: ['someone-else'] },
  ],
};
const visit = {
  id: 'a1',
  branchId: 'b1',
  branchName: 'Kentron',
  patientId: 'p1',
  patientNumber: 1,
  patientName: 'Petrosyan Anna',
  doctorId: 'd1',
  doctorName: 'Doctor One',
  chairId: 'c1',
  chairName: 'Chair 1',
  startAtUtc: '2027-03-01T06:00:00Z',
  endAtUtc: '2027-03-01T07:00:00Z',
  status: 'Scheduled',
  source: 'Phone',
  reason: null,
  notes: null,
  services: [{ serviceId: 's1', name: 'Filling', durationMinutes: 60 }],
  createdAtUtc: '2026-12-15T08:00:00Z',
  cancelReason: null as string | null,
  allowedActions: ['confirm', 'arrive', 'cancel', 'reschedule'],
};

describe('Patient appointments', () => {
  it('converts the clinic wall clock to UTC', () => {
    expect(zonedTimeToUtc('2027-03-01', '10:00', 'Asia/Yerevan')).toBe('2027-03-01T06:00:00.000Z');
    expect(zonedTimeToUtc('2027-07-01', '10:00', 'Europe/Berlin')).toBe('2027-07-01T08:00:00.000Z');
  });

  it('books a visit with an idempotency key, then explains a busy slot', async () => {
    const posted: { body: unknown; key: string | null }[] = [];
    let booked = false;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/p1`]: card,
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/booking-options`]: options,
      [`GET ${base}/appointments`]: () => json(booked ? [visit] : []),
      [`POST ${base}/appointments`]: async (request: Request) => {
        posted.push({ body: await request.clone().json(), key: request.headers.get('Idempotency-Key') });
        if (booked) return json({ code: 'SLOT_UNAVAILABLE', reason: 'doctorBusy' }, 409);
        booked = true;
        return json(visit, 201);
      },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=appointments`);

    expect(await screen.findByText('No appointments.')).toBeInTheDocument();
    expect(await screen.findByLabelText('Filling')).toBeInTheDocument();
    expect(screen.queryByLabelText('Implant')).not.toBeInTheDocument(); // another doctor's service
    await userEvent.type(screen.getByLabelText(/^Date/), '2027-03-01');
    await userEvent.type(screen.getByLabelText(/^Time/), '10:00');
    await userEvent.click(screen.getByLabelText('Filling'));
    await userEvent.selectOptions(screen.getByLabelText('Booked via'), 'Phone');
    await userEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByTestId('appointment')).toHaveTextContent('Doctor One');
    expect(posted[0]?.body).toMatchObject({ patientId: 'p1', doctorId: 'd1', chairId: 'c1', startAtUtc: '2027-03-01T06:00:00.000Z', serviceIds: ['s1'], source: 'Phone' });
    expect(posted[0]?.key).toBeTruthy();

    await userEvent.type(screen.getByLabelText(/^Time/), '10:30');
    await userEvent.click(screen.getByRole('button', { name: 'Book' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('The doctor is already busy at this time');
    await waitFor(() => expect(posted).toHaveLength(2));
    expect(posted[1]?.key).not.toBe(posted[0]?.key);
  });

  it('offers the allowed steps, cancels with a reason and explains a refused move', async () => {
    const calls: { url: string; body: unknown }[] = [];
    let current = visit;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Patients.Read', 'Appointments.Read', 'Appointments.Update', 'Appointments.Cancel']),
      [`GET ${base}/patients/p1`]: card,
      [`GET ${base}/appointments`]: () => json([current]),
      [`POST ${base}/appointments/a1/reschedule`]: async (request: Request) => {
        calls.push({ url: 'reschedule', body: await request.clone().json() });
        return json({ code: 'SLOT_UNAVAILABLE', reason: 'chairBusy' }, 409);
      },
      [`POST ${base}/appointments/a1/cancel`]: async (request: Request) => {
        calls.push({ url: 'cancel', body: await request.clone().json() });
        current = { ...visit, status: 'Cancelled', cancelReason: 'Ill', allowedActions: [] };
        return json(current);
      },
    });
    await renderApp(`/t/${tenantA}/patients/p1?tab=appointments`);

    const row = await screen.findByTestId('appointment');
    expect(within(row).getByRole('button', { name: 'Confirm' })).toBeInTheDocument();
    expect(within(row).queryByRole('button', { name: 'Start visit' })).not.toBeInTheDocument(); // not allowed yet
    expect(within(row).queryByRole('button', { name: 'No-show' })).not.toBeInTheDocument();

    await userEvent.click(within(row).getByRole('button', { name: 'Reschedule' }));
    await userEvent.type(within(row).getByLabelText(/^New date/), '2027-03-03');
    await userEvent.type(within(row).getByLabelText('New time'), '11:00');
    await userEvent.click(within(row).getByRole('button', { name: 'Move here' }));
    expect(await within(row).findByRole('alert')).toHaveTextContent('The chair is already taken at this time');
    expect(calls[0]).toEqual({ url: 'reschedule', body: { startAtUtc: '2027-03-03T07:00:00.000Z', doctorId: null, chairId: null, durationMinutes: null } });

    await userEvent.click(within(row).getByRole('button', { name: 'Cancel' }));
    await userEvent.type(within(row).getByLabelText(/^Reason for cancelling/), 'Ill');
    await userEvent.click(within(row).getByRole('button', { name: 'Cancel the visit' }));
    await waitFor(() => expect(screen.getByTestId('appointment-status')).toHaveTextContent('Cancelled'));
    expect(screen.getByTestId('appointment')).toHaveTextContent('Cancelled: Ill');
    expect(within(screen.getByTestId('appointment')).queryByRole('button', { name: 'Confirm' })).not.toBeInTheDocument();
  });

  it('hides the tab without the appointments permission', async () => {
    stubBff({ 'GET /bff/user': signedInUser, [`GET ${base}`]: tenantWith(['Patients.Read']), [`GET ${base}/patients/p1`]: card });
    await renderApp(`/t/${tenantA}/patients/p1?tab=appointments`);

    expect(await screen.findByRole('tab', { name: 'Overview' })).toHaveAttribute('aria-selected', 'true');
    expect(screen.queryByRole('tab', { name: 'Appointments' })).not.toBeInTheDocument();
  });
});
