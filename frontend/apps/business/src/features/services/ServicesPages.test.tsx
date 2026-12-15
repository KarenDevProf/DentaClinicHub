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
const owner = tenantWith(['Clinics.Read', 'Clinics.Manage', 'Employees.Read']);
const reader = tenantWith(['Clinics.Read']);
const categories = [
  { id: 'c1', code: 'Consultation', name: null, isArchived: false },
  { id: 'c2', code: 'Surgery', name: null, isArchived: false },
  { id: 'c3', code: null, name: 'Whitening', isArchived: false },
];
const branches = [{ id: 'b1', name: 'Kentron', address: null, city: null, phone: null, timeZoneId: 'Asia/Yerevan', isArchived: false, openingHours: [] }];
const extraction = {
  id: 's1',
  categoryId: 'c2',
  name: 'Tooth extraction',
  description: null,
  durationMinutes: 30,
  classificationCode: null,
  healthServiceCode: null,
  isArchived: false,
  price: 15000,
  branchPrices: [{ branchId: 'b1', amount: 15000, isBranchPrice: false }],
  doctors: [],
};

describe('Services and prices', () => {
  it('lists services by category with the clinic price', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reader,
      [`GET ${base}/service-categories`]: categories,
      [`GET ${base}/services`]: [extraction],
    });
    await renderApp(`/t/${tenantA}/clinic/services`);

    const row = await screen.findByTestId('service-row');
    expect(row).toHaveTextContent('Tooth extraction');
    expect(row).toHaveTextContent('30 min');
    expect(row).toHaveTextContent(/15,000/);
    expect(screen.getByRole('columnheader', { name: 'Oral surgery' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Add service' })).not.toBeInTheDocument();
    expect(screen.queryByText('Categories')).not.toBeInTheDocument();
  });

  it('creates a service with a first price and opens it', async () => {
    let posted: unknown;
    const created = { ...extraction, id: 's2', name: 'Consultation', categoryId: 'c1', price: 5000 };
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: owner,
      [`GET ${base}/service-categories`]: categories,
      [`GET ${base}/branches`]: branches,
      [`GET ${base}/members`]: [],
      [`GET ${base}/services`]: () => json(posted ? [extraction, created] : [extraction]),
      [`GET ${base}/services/s2/prices`]: [],
      [`POST ${base}/services`]: async (request: Request) => {
        posted = await request.clone().json();
        return json(created);
      },
    });
    await renderApp(`/t/${tenantA}/clinic/services/new`);

    await userEvent.type(await screen.findByLabelText(/^Name/), 'Consultation');
    await userEvent.selectOptions(screen.getByLabelText(/Category/), 'c1');
    await userEvent.type(screen.getByLabelText(/Price for the whole clinic/), '5000');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('heading', { name: 'Consultation' })).toBeInTheDocument();
    expect(posted).toMatchObject({ categoryId: 'c1', name: 'Consultation', durationMinutes: 30, price: 5000 });
    expect(window.location.pathname).toBe(`/t/${tenantA}/clinic/services/s2`);
  });

  it('plans a branch price and shows the history', async () => {
    let posted: unknown;
    const history = [{ id: 'p1', branchId: null, amount: 15000, currency: 'AMD', effectiveFromUtc: '2026-12-01T08:00:00Z', effectiveFrom: '2026-12-01', isFuture: false }];
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: owner,
      [`GET ${base}/service-categories`]: categories,
      [`GET ${base}/branches`]: branches,
      [`GET ${base}/members`]: [{ membershipId: 'm1', userId: 'u1', displayName: 'Demo Doctor', email: 'd@demo.test', status: 'Active', roles: ['Doctor'] }],
      [`GET ${base}/services`]: [extraction],
      [`GET ${base}/services/s1/prices`]: () =>
        json(posted ? [{ id: 'p2', branchId: 'b1', amount: 17000, currency: 'AMD', effectiveFromUtc: '2027-02-01T20:00:00Z', effectiveFrom: '2027-02-02', isFuture: true }, ...history] : history),
      [`POST ${base}/services/s1/prices`]: async (request: Request) => {
        posted = await request.clone().json();
        return json({});
      },
    });
    await renderApp(`/t/${tenantA}/clinic/services/s1`);

    const current = await screen.findByTestId('current-prices');
    await waitFor(() => expect(current).toHaveTextContent(/Kentron.*15,000.*clinic price/));
    const form = screen.getByRole('form', { name: 'New price' });
    await userEvent.selectOptions(within(form).getByLabelText('For'), 'b1');
    await userEvent.type(within(form).getByLabelText('Price, AMD'), '17000');
    await userEvent.type(within(form).getByLabelText(/From date/), '2027-02-02');
    await userEvent.click(within(form).getByRole('button', { name: 'Set price' }));

    await waitFor(() => expect(screen.getAllByTestId('price-history-row')).toHaveLength(2));
    expect(posted).toEqual({ branchId: 'b1', amount: 17000, effectiveFrom: '2027-02-02' });
    expect(screen.getAllByTestId('price-history-row')[0]).toHaveTextContent('planned');
    expect(screen.getByRole('checkbox', { name: 'Demo Doctor' })).not.toBeChecked();
  });
});
