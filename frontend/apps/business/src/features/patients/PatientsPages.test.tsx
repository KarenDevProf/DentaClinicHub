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
const reception = tenantWith(['Patients.Read', 'Patients.Create', 'Patients.Update', 'Patients.ReadPublicServicesNumber']);
const doctor = tenantWith(['Patients.Read', 'Patients.Update']);
const anna = { id: 'p1', patientNumber: 1, fullName: 'Petrosyan Anna', dateOfBirth: '1990-05-01', phone: '+37410111111', isArchived: false };
const card = {
  id: 'p1',
  patientNumber: 1,
  firstName: 'Anna',
  lastName: 'Petrosyan',
  middleName: null,
  dateOfBirth: '1990-05-01',
  gender: null,
  phone: '+37410111111',
  email: null,
  address: null,
  preferredLanguage: 'hy-AM',
  emergencyContact: null,
  source: null,
  hasPublicServicesNumber: true,
  isMinor: false,
  hasActiveDataConsent: false,
  isArchived: false,
  createdAtUtc: '2026-12-15T08:00:00Z',
  updatedAtUtc: '2026-12-15T08:00:00Z',
};

describe('Patients', () => {
  it('searches on the server and opens the card', async () => {
    const searches: string[] = [];
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients`]: (request: Request) => {
        const search = new URL(request.url).searchParams.get('search') ?? '';
        searches.push(search);
        return json({ items: search === '' || search === 'Պետրոս' ? [anna] : [], total: 1, page: 1, pageSize: 25 });
      },
      [`GET ${base}/patients/p1`]: card,
    });
    await renderApp(`/t/${tenantA}/patients`);

    const row = await screen.findByTestId('patient-row');
    expect(row).toHaveTextContent('Petrosyan Anna');
    expect(row).toHaveTextContent('+37410111111');
    await userEvent.type(screen.getByLabelText('Search patients'), 'Պետրոս');
    await waitFor(() => expect(searches).toContain('Պետրոս'));
    await userEvent.click(within(await screen.findByTestId('patient-row')).getByRole('link', { name: 'Petrosyan Anna' }));
    expect(await screen.findByTestId('patient-title')).toHaveTextContent('№1 Petrosyan Anna');
  });

  it('warns about a possible duplicate and creates the card', async () => {
    let posted: unknown;
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/duplicates`]: (request: Request) =>
        json({ items: new URL(request.url).searchParams.get('dateOfBirth') === '1990-05-01' ? [anna] : [] }),
      [`POST ${base}/patients`]: async (request: Request) => {
        posted = await request.clone().json();
        return json({ ...card, id: 'p2', patientNumber: 2, firstName: 'Աննա', lastName: 'Պետրոսյան', hasPublicServicesNumber: false });
      },
      [`GET ${base}/patients/p2`]: { ...card, id: 'p2', patientNumber: 2, firstName: 'Աննա', lastName: 'Պետրոսյան', hasPublicServicesNumber: false },
    });
    await renderApp(`/t/${tenantA}/patients/new`);

    await userEvent.type(await screen.findByLabelText(/^Last name/), 'Պետրոսյան');
    await userEvent.type(screen.getByLabelText(/^First name/), 'Աննա');
    await userEvent.type(screen.getByLabelText('Date of birth'), '1990-05-01');
    expect(await screen.findByTestId('duplicates', {}, { timeout: 3000 })).toHaveTextContent('№1 Petrosyan Anna');
    await userEvent.type(screen.getByLabelText('Phone'), '077 123456');
    await userEvent.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(screen.getByTestId('patient-title')).toHaveTextContent('№2 Պետրոսյան Աննա'));
    expect(posted).toMatchObject({ firstName: 'Աննա', lastName: 'Պետրոսյան', dateOfBirth: '1990-05-01', phone: '077 123456', preferredLanguage: 'hy-AM' });
    expect(window.location.pathname).toBe(`/t/${tenantA}/patients/p2`);
  });

  it('shows ՀԾՀ only on request and only with its permission', async () => {
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: reception,
      [`GET ${base}/patients/p1`]: card,
      [`GET ${base}/patients/p1/public-services-number`]: { publicServicesNumber: '1234567890' },
    });
    await renderApp(`/t/${tenantA}/patients/p1`);

    expect(await screen.findByText('Recorded')).toBeInTheDocument();
    expect(requests.some((r) => r.url.endsWith('/public-services-number'))).toBe(false);
    await userEvent.click(screen.getByRole('button', { name: 'Show' }));
    expect(await screen.findByRole('textbox', { name: 'Public services number (ՀԾՀ)' })).toHaveValue('1234567890');
  });

  it('hides ՀԾՀ and creation from a role without those permissions', async () => {
    stubBff({ 'GET /bff/user': signedInUser, [`GET ${base}`]: doctor, [`GET ${base}/patients/p1`]: card });
    await renderApp(`/t/${tenantA}/patients/p1`);

    expect(await screen.findByTestId('patient-title')).toBeInTheDocument();
    expect(screen.queryByText('Public services number (ՀԾՀ)')).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Add patient' })).not.toBeInTheDocument();
  });
});
