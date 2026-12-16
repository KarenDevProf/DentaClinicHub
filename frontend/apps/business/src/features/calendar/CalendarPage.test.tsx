import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../../i18n';
import { json, signedInUser, stubBff, tenantA } from '../../test/fakeBff';
import { renderApp, tenantWith } from '../../test/renderApp';

beforeAll(async () => {
  await initI18n('en');
  // jsdom has no layout; react-big-calendar's mouse selection asks for the element under the pointer.
  document.elementFromPoint ??= () => null;
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.resetModules();
});

const base = `/api/v1/tenants/${tenantA}`;
const reception = tenantWith(['Patients.Read', 'Patients.Create', 'Appointments.Read', 'Appointments.Create', 'Clinics.Read']);
const branch = { id: 'b1', name: 'Kentron', address: null, city: null, phone: null, timeZoneId: 'Asia/Yerevan', isArchived: false, openingHours: [] };
// Fictional clinic: open 09:00–18:00 Yerevan (UTC+4) on 1 March 2027, closed on 2 March.
const grid = {
  timeZoneId: 'Asia/Yerevan',
  chairs: [{ chairId: 'c1', name: 'Chair 1', roomName: 'Room 1' }],
  doctors: [{ doctorId: 'd1', name: 'Doctor One', color: '#2563EB' }],
  openHours: [{ startAtUtc: '2027-03-01T05:00:00Z', endAtUtc: '2027-03-01T14:00:00Z' }],
  doctorHours: [{ doctorId: 'd1', startAtUtc: '2027-03-01T05:00:00Z', endAtUtc: '2027-03-01T14:00:00Z' }],
  absences: [{ doctorId: 'd1', startAtUtc: '2027-03-01T10:00:00Z', endAtUtc: '2027-03-01T11:00:00Z', kind: 'Training' }],
  closedDays: [{ date: '2027-03-02', name: 'Spring holiday' }],
};
const options = {
  doctors: [{ doctorId: 'd1', name: 'Doctor One' }],
  chairs: [{ chairId: 'c1', name: 'Chair 1', roomName: 'Room 1' }],
  services: [{ serviceId: 's1', name: 'Filling', durationMinutes: 60, doctorIds: [] }],
};
const visit = (id: string, patientName: string, status: string, startAtUtc: string, endAtUtc: string) => ({
  id,
  branchId: 'b1',
  branchName: 'Kentron',
  patientId: `p-${id}`,
  patientNumber: 1,
  patientName,
  doctorId: 'd1',
  doctorName: 'Doctor One',
  chairId: 'c1',
  chairName: 'Chair 1',
  startAtUtc,
  endAtUtc,
  status,
  source: 'Phone',
  reason: null,
  notes: null,
  services: [{ serviceId: 's1', name: 'Filling', durationMinutes: 60 }],
  createdAtUtc: '2026-12-15T08:00:00Z',
  cancelReason: null,
  allowedActions: [],
});
const visits = [
  visit('a1', 'Sargsyan Ani', 'Scheduled', '2027-03-01T06:00:00Z', '2027-03-01T07:00:00Z'),
  visit('a2', 'Hakobyan Tigran', 'Cancelled', '2027-03-01T08:00:00Z', '2027-03-01T09:00:00Z'),
];
const patients = { items: [{ id: 'p1', patientNumber: 7, fullName: 'Petrosyan Anna', dateOfBirth: null, phone: '+37400000000', isArchived: false }], total: 1, page: 1, pageSize: 25 };

// The calendar grid is a lazy chunk (react-big-calendar + luxon). The first test loads it cold, which took over the
// default 5 s on a CI runner; the findBy waits below already allow 10 s, so the tests get room for them.
vi.setConfig({ testTimeout: 20_000 });

describe('Calendar', () => {
  it('shows the branch day in the clinic clock and hides cancelled visits until asked', async () => {
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/calendar`]: grid,
      [`GET ${base}/appointments`]: visits,
    });
    await renderApp(`/t/${tenantA}/calendar?date=2027-03-01`);

    // The calendar is a lazy chunk; its first import is slow on CI runners.
    expect(await screen.findByText('Sargsyan Ani · Filling', undefined, { timeout: 10_000 })).toBeInTheDocument();
    expect(screen.queryByText('Hakobyan Tigran · Filling')).not.toBeInTheDocument();
    expect(screen.getByTestId('closed-day')).toHaveTextContent('Spring holiday');
    const calendarCall = new URL(requests.find((r) => r.url.includes('/calendar'))?.url ?? '');
    expect(calendarCall.searchParams.get('from')).toBe('2027-03-01');
    expect(calendarCall.searchParams.get('to')).toBe('2027-03-01');
    const visitsCall = new URL(requests.find((r) => r.url.includes('/appointments'))?.url ?? '');
    expect(visitsCall.searchParams.get('from')).toBe('2027-02-28T20:00:00.000Z');
    expect(visitsCall.searchParams.get('to')).toBe('2027-03-01T20:00:00.000Z');
    expect(visitsCall.searchParams.get('branchId')).toBe('b1');

    await userEvent.selectOptions(screen.getByLabelText('Status'), 'all');
    expect(await screen.findByText('Hakobyan Tigran · Filling')).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('Columns'), 'doctors');
    expect(await screen.findByText('Training')).toBeInTheDocument(); // the doctor's absence on the grid

    await userEvent.click(screen.getByText('Sargsyan Ani · Filling'));
    expect(await screen.findByTestId('visit-details')).toHaveTextContent('Doctor One');
  });

  it('books a found patient and explains a busy slot', async () => {
    const posted: unknown[] = [];
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/calendar`]: grid,
      [`GET ${base}/appointments`]: [],
      [`GET ${base}/booking-options`]: options,
      [`GET ${base}/patients`]: patients,
      [`POST ${base}/appointments`]: async (request: Request) => {
        posted.push(await request.clone().json());
        return posted.length === 1 ? json({ code: 'SLOT_UNAVAILABLE', reason: 'chairBusy' }, 409) : json(visits[0], 201);
      },
    });
    await renderApp(`/t/${tenantA}/calendar?date=2027-03-01`);

    await userEvent.click(await screen.findByRole('button', { name: 'New visit' }, { timeout: 10_000 }));
    await userEvent.type(screen.getByLabelText('Find a patient'), 'Pet');
    await userEvent.click(await screen.findByRole('button', { name: /Petrosyan Anna/ }));
    expect(screen.getByTestId('picked-patient')).toHaveTextContent('Petrosyan Anna');
    await userEvent.click(await screen.findByLabelText('Filling'));
    await userEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('The chair is already taken at this time');
    expect(posted[0]).toMatchObject({ branchId: 'b1', patientId: 'p1', doctorId: 'd1', chairId: 'c1', startAtUtc: '2027-03-01T05:00:00.000Z', serviceIds: ['s1'] });

    await userEvent.clear(screen.getByLabelText('Time'));
    await userEvent.type(screen.getByLabelText('Time'), '10:30');
    await userEvent.click(screen.getByRole('button', { name: 'Book' }));
    await waitFor(() => expect(screen.queryByRole('form', { name: 'New visit' })).not.toBeInTheDocument());
    expect(posted[1]).toMatchObject({ startAtUtc: '2027-03-01T06:30:00.000Z' });
  });

  it('creates a short patient card from the booking form', async () => {
    let created: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/calendar`]: grid,
      [`GET ${base}/appointments`]: [],
      [`GET ${base}/booking-options`]: options,
      [`GET ${base}/patients`]: { ...patients, items: [], total: 0 },
      [`POST ${base}/patients`]: async (request: Request) => {
        created = await request.clone().json();
        return json({ id: 'p9', firstName: 'Lilit', lastName: 'Grigoryan' }, 201);
      },
    });
    await renderApp(`/t/${tenantA}/calendar?date=2027-03-01`);

    await userEvent.click(await screen.findByRole('button', { name: 'New visit' }, { timeout: 10_000 }));
    await userEvent.click(screen.getByRole('button', { name: 'New patient' }));
    await userEvent.type(screen.getByLabelText(/^Last name/), 'Grigoryan');
    await userEvent.type(screen.getByLabelText(/^First name/), 'Lilit');
    await userEvent.click(screen.getByRole('button', { name: 'Create card' }));

    expect(await screen.findByTestId('picked-patient')).toHaveTextContent('Grigoryan Lilit');
    expect(created).toMatchObject({ firstName: 'Lilit', lastName: 'Grigoryan', phone: null });
  });
});

describe('Calendar actions (task 3.6)', () => {
  it('confirms a visit from its card, prints the day and loads a month without the grid', async () => {
    let current = { ...visits[0], allowedActions: ['confirm', 'arrive', 'cancel', 'reschedule'] };
    const print = vi.fn();
    vi.stubGlobal('print', print);
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Appointments.Read', 'Appointments.Update', 'Clinics.Read']),
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/calendar`]: grid,
      [`GET ${base}/appointments`]: () => json([current]),
      [`POST ${base}/appointments/a1/confirm`]: () => {
        current = { ...current, status: 'Confirmed', allowedActions: ['arrive', 'cancel', 'reschedule'] };
        return json(current);
      },
    });
    await renderApp(`/t/${tenantA}/calendar?date=2027-03-01`);

    await userEvent.click(await screen.findByText('Sargsyan Ani · Filling', undefined, { timeout: 10_000 }));
    const card = await screen.findByTestId('visit-details');
    await userEvent.click(within(card).getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(within(card).getAllByText('Confirmed').length).toBeGreaterThan(0));
    expect(within(card).queryByRole('button', { name: 'Confirm' })).not.toBeInTheDocument();

    expect(screen.getAllByTestId('print-row')).toHaveLength(1);
    expect(screen.getByTestId('print-row')).toHaveTextContent('10:00–11:00');
    await userEvent.click(screen.getByRole('button', { name: 'Print day' }));
    expect(print).toHaveBeenCalled();

    await userEvent.click(screen.getByRole('button', { name: 'Month' }));
    await waitFor(() => expect(requests.some((r) => r.url.includes('from=2027-02-28T20%3A00%3A00.000Z&to=2027-03-31T20%3A00%3A00.000Z'))).toBe(true));
    expect(requests.filter((r) => r.url.includes('/calendar?')).every((r) => !r.url.includes('to=2027-03-31'))).toBe(true);
  });

  it('tells the user the connection is lost and retries a booking with the same key', async () => {
    const keys: (string | null)[] = [];
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/calendar`]: grid,
      [`GET ${base}/appointments`]: [],
      [`GET ${base}/booking-options`]: options,
      [`GET ${base}/patients`]: patients,
      [`POST ${base}/appointments`]: (request: Request) => {
        keys.push(request.headers.get('Idempotency-Key'));
        throw new TypeError('Failed to fetch');
      },
    });
    await renderApp(`/t/${tenantA}/calendar?date=2027-03-01`);

    await userEvent.click(await screen.findByRole('button', { name: 'New visit' }, { timeout: 10_000 }));
    await userEvent.type(screen.getByLabelText('Find a patient'), 'Pet');
    await userEvent.click(await screen.findByRole('button', { name: /Petrosyan Anna/ }));
    await userEvent.click(await screen.findByLabelText('Filling'));
    await userEvent.click(screen.getByRole('button', { name: 'Book' }));

    expect(await screen.findByRole('alert', {}, { timeout: 8_000 })).toHaveTextContent('No answer from the server');
    expect(keys).toHaveLength(3);
    expect(new Set(keys).size).toBe(1);

    const onLine = vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false);
    window.dispatchEvent(new Event('offline'));
    expect(await screen.findByTestId('offline-banner')).toHaveTextContent('No internet connection');
    onLine.mockReturnValue(true);
    window.dispatchEvent(new Event('online'));
    await waitFor(() => expect(screen.queryByTestId('offline-banner')).not.toBeInTheDocument());
    onLine.mockRestore();
  }, 20_000);
});

describe('Free time and series (task 3.7)', () => {
  const twoDoctors = {
    ...options,
    doctors: [...options.doctors, { doctorId: 'd2', name: 'Doctor Two' }],
    chairs: [...options.chairs, { chairId: 'c2', name: 'Chair 2', roomName: 'Room 1' }],
  };

  it('fills the form with a free time from the server and books a series with a report', async () => {
    let seriesBody: unknown;
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/branches`]: [branch],
      [`GET ${base}/calendar`]: grid,
      [`GET ${base}/appointments`]: [],
      [`GET ${base}/booking-options`]: twoDoctors,
      [`GET ${base}/patients`]: patients,
      [`GET ${base}/availability`]: {
        slots: [{ startAtUtc: '2027-03-02T07:30:00Z', endAtUtc: '2027-03-02T08:30:00Z', doctorId: 'd2', doctorName: 'Doctor Two', chairId: 'c2', chairName: 'Chair 2' }],
      },
      [`POST ${base}/appointments/series`]: async (request: Request) => {
        seriesBody = await request.clone().json();
        return json({
          created: [{ ...visits[0], startAtUtc: '2027-03-02T07:30:00Z' }],
          skipped: [{ startAtUtc: '2027-03-30T07:30:00Z', reason: 'doctorBusy' }],
        });
      },
    });
    await renderApp(`/t/${tenantA}/calendar?date=2027-03-01`);

    await userEvent.click(await screen.findByRole('button', { name: 'New visit' }, { timeout: 10_000 }));
    await userEvent.type(screen.getByLabelText('Find a patient'), 'Pet');
    await userEvent.click(await screen.findByRole('button', { name: /Petrosyan Anna/ }));
    expect(screen.getByRole('button', { name: 'Nearest free time' })).toBeDisabled();
    await userEvent.click(await screen.findByLabelText('Filling'));
    await userEvent.click(screen.getByRole('button', { name: 'Nearest free time' }));
    await userEvent.click(await screen.findByRole('button', { name: /11:30 · Doctor Two · Chair 2/ }));

    const query = new URL(requests.find((r) => r.url.includes('/availability'))?.url ?? '').searchParams;
    expect(query.getAll('serviceIds')).toEqual(['s1']);
    expect(query.get('doctorId')).toBeNull(); // any doctor
    expect(query.get('from')).toBe('2027-03-01');
    expect(screen.getByLabelText(/^Date/)).toHaveValue('2027-03-02');
    expect(screen.getByLabelText('Time')).toHaveValue('11:30');
    expect(screen.getByLabelText('Doctor')).toHaveValue('d2');
    expect(screen.getByLabelText('Chair')).toHaveValue('c2');

    await userEvent.click(screen.getByLabelText('Repeat the visit'));
    await userEvent.selectOptions(screen.getByLabelText('Every'), '4');
    await userEvent.selectOptions(screen.getByLabelText('Visits in total'), '3');
    await userEvent.click(screen.getByRole('button', { name: 'Book' }));

    const report = await screen.findByTestId('series-report');
    expect(report).toHaveTextContent('Booked: 1');
    expect(screen.getByTestId('series-skipped')).toHaveTextContent('The doctor is already busy at this time');
    expect(seriesBody).toMatchObject({ doctorId: 'd2', chairId: 'c2', firstStartAtUtc: '2027-03-02T07:30:00.000Z', intervalWeeks: 4, count: 3, serviceIds: ['s1'] });
  });
});
