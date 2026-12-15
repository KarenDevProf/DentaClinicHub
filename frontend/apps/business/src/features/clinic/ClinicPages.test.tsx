import { screen, within } from '@testing-library/react';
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

const owner = tenantWith(['Clinics.Read', 'Clinics.Manage']);
const reader = tenantWith(['Clinics.Read']);
const clinic = {
  id: tenantA,
  name: 'Demo Dental A',
  legalName: null,
  taxNumber: null,
  registrationNumber: null,
  phone: null,
  email: null,
  website: null,
  address: null,
  city: 'Yerevan',
  defaultLocale: 'hy-AM',
  timeZoneId: 'Asia/Yerevan',
  currency: 'AMD',
};
const base = `/api/v1/tenants/${tenantA}`;

describe('Clinic section', () => {
  it('shows the server validation error next to the field', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: owner,
      [`GET ${base}/clinic`]: clinic,
      [`PUT ${base}/clinic`]: () => json({ status: 400, title: 'taxNumber has an invalid format.', field: 'taxNumber', code: 'invalid' }, 400),
    });
    await renderApp(`/t/${tenantA}/clinic`);

    await userEvent.type(await screen.findByLabelText('Taxpayer number (TIN)'), '12AB');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    const input = screen.getByLabelText('Taxpayer number (TIN)');
    expect(await screen.findByText('Invalid value')).toBeInTheDocument();
    expect(input).toHaveAttribute('aria-invalid', 'true');
  });

  it('creates a branch with opening hours and opens it', async () => {
    let posted: unknown;
    const created = { id: 'b-new', name: 'Arabkir', address: null, city: null, phone: null, timeZoneId: 'Asia/Yerevan', isArchived: false, openingHours: [] };
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: owner,
      [`GET ${base}/branches`]: () => json(posted ? [created] : []),
      [`POST ${base}/branches`]: async (request: Request) => {
        posted = await request.clone().json();
        return json(created);
      },
    });
    await renderApp(`/t/${tenantA}/clinic/branches/new`);

    await userEvent.type(await screen.findByLabelText(/Branch name/), 'Arabkir');
    await userEvent.click(within(screen.getByTestId('day-1')).getByRole('button', { name: 'Open this day' }));
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    expect(await screen.findByRole('heading', { name: 'Arabkir' })).toBeInTheDocument();
    expect(posted).toMatchObject({ name: 'Arabkir', openingHours: [{ day: 1, start: '09:00:00', end: '18:00:00' }] });
    expect(requests.find((r) => r.method === 'POST')?.headers.get('X-CSRF-TOKEN')).toBe('csrf-1');
    expect(window.location.pathname).toBe(`/t/${tenantA}/clinic/branches/b-new`);
  });

  it('is read-only without Clinics.Manage', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reader,
      [`GET ${base}/clinic`]: clinic,
      [`GET ${base}/branches`]: [],
    });
    await renderApp(`/t/${tenantA}/clinic`);

    expect(await screen.findByLabelText(/Clinic name/)).toHaveAttribute('readonly');
    expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();

    await userEvent.click(screen.getByRole('link', { name: 'Branches' }));
    await screen.findByText('Branches', { selector: 'a[aria-current]' });
    expect(screen.queryByRole('link', { name: 'Add branch' })).not.toBeInTheDocument();
  });
});
