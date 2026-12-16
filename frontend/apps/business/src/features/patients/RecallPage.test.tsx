import { screen, waitFor, within } from '@testing-library/react';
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
const reception = tenantWith(['Patients.Read', 'Appointments.Read', 'Appointments.Create']);
const item = {
  id: 'r1',
  patientId: 'p1',
  patientNumber: 3,
  patientName: 'Porcnakan Lilit',
  phone: '+37491000202',
  serviceId: 's1',
  serviceName: 'Professional cleaning',
  lastVisitAtUtc: '2026-05-20T06:00:00Z',
  dueAtUtc: '2026-11-20T06:00:00Z',
  status: 'Open',
  postponedUntilUtc: null as string | null,
  lastContactAtUtc: null as string | null,
  lastContactBy: null as string | null,
  note: null as string | null,
};

describe('Time to invite (task 3.9)', () => {
  it('lists due patients and sends the reception marks to the server', async () => {
    let current = { ...item };
    const views: string[] = [];
    let marked: unknown;
    let postponed: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/recalls`]: (request: Request) => {
        const view = new URL(request.url).searchParams.get('view') ?? '';
        views.push(view);
        return json(view === 'due' && current.status !== 'Postponed' ? { items: [current], total: 1 } : { items: [], total: 0 });
      },
      [`POST ${base}/recalls/r1/contacted`]: async (request: Request) => {
        marked = await request.clone().json();
        current = { ...current, status: 'Contacted', lastContactAtUtc: '2026-12-16T08:00:00Z', lastContactBy: 'Demo Reception', note: 'Calls back Monday' };
        return json(current);
      },
      [`POST ${base}/recalls/r1/postpone`]: async (request: Request) => {
        postponed = await request.clone().json();
        current = { ...current, status: 'Postponed', postponedUntilUtc: '2027-01-16T20:00:00Z' };
        return json(current);
      },
    });
    await renderApp(`/t/${tenantA}/patients/recall`);

    const row = await screen.findByTestId('recall-row');
    expect(row).toHaveTextContent('Porcnakan Lilit');
    expect(row).toHaveTextContent('Professional cleaning, last visit');
    expect(row).toHaveTextContent('Not called');
    expect(within(row).getByRole('link', { name: 'Porcnakan Lilit' })).toHaveAttribute('href', `/t/${tenantA}/patients/p1`);

    await userEvent.type(within(row).getByLabelText('Note'), 'Calls back Monday');
    await userEvent.click(within(row).getByRole('button', { name: 'Contacted' }));
    await waitFor(() => expect(marked).toEqual({ note: 'Calls back Monday' }));
    await waitFor(() => expect(screen.getByTestId('recall-row')).toHaveTextContent('Last mark'));
    expect(screen.getByTestId('recall-row')).toHaveTextContent('«Calls back Monday»');

    await userEvent.click(within(screen.getByTestId('recall-row')).getByRole('button', { name: 'Postpone' }));
    const date = within(screen.getByTestId('recall-row')).getByLabelText('Until');
    await userEvent.clear(date);
    await userEvent.type(date, '2027-01-17');
    await userEvent.click(screen.getByRole('button', { name: 'Postpone to this date' }));
    await waitFor(() => expect(postponed).toEqual({ until: '2027-01-17', note: null }));
    expect(await screen.findByText('Nobody to invite right now.')).toBeInTheDocument();

    await userEvent.selectOptions(screen.getByLabelText('List'), 'postponed');
    await waitFor(() => expect(views).toContain('postponed'));
  });

  it('shows the link from the patient list only with Appointments.Read and hides marks without Appointments.Create', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: tenantWith(['Patients.Read', 'Appointments.Read']),
      [`GET ${base}/patients`]: { items: [], total: 0, page: 1, pageSize: 25 },
      [`GET ${base}/recalls`]: { items: [item], total: 1 },
    });
    await renderApp(`/t/${tenantA}/patients`);

    await userEvent.click(await screen.findByRole('link', { name: 'Time to invite' }));
    const row = await screen.findByTestId('recall-row');
    expect(within(row).queryByRole('button')).toBeNull();
  });
});
