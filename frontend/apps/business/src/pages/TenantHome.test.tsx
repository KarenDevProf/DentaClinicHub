import { screen, within } from '@testing-library/react';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../i18n';
import { signedInUser, stubBff, tenantA } from '../test/fakeBff';
import { renderApp, tenantWith } from '../test/renderApp';

beforeAll(async () => {
  await initI18n('en');
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.resetModules();
});

const base = `/api/v1/tenants/${tenantA}`;
const owner = tenantWith(['Clinics.Read', 'Clinics.Manage', 'Employees.Read']);
const keys = ['clinicDetails', 'branchHours', 'chairs', 'doctors', 'doctorSchedules', 'servicePrices'];
const status = (done: string[]) => ({
  isComplete: done.length === keys.length,
  steps: keys.map((key) => ({ key, done: done.includes(key) })),
});

describe('Clinic home: first setup', () => {
  it('lists what is still missing with links to fill it in', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: owner,
      [`GET ${base}/setup-status`]: status(['chairs', 'doctors']),
    });
    await renderApp(`/t/${tenantA}`);

    expect(await screen.findByRole('heading', { name: 'First clinic setup' })).toBeInTheDocument();
    expect(screen.getByText('2 of 6 done')).toBeInTheDocument();
    const details = screen.getByTestId('setup-step-clinicDetails');
    expect(within(details).getByRole('link', { name: 'Fill in' })).toHaveAttribute('href', `/t/${tenantA}/clinic`);
    expect(within(screen.getByTestId('setup-step-servicePrices')).getByRole('link')).toHaveAttribute('href', `/t/${tenantA}/clinic/services`);
    expect(within(screen.getByTestId('setup-step-chairs')).queryByRole('link')).not.toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Go to work' })).toHaveAttribute('href', `/t/${tenantA}/staff`);
  });

  it('opens the first section once the clinic is set up', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET ${base}`]: owner,
      [`GET ${base}/setup-status`]: status(keys),
      [`GET ${base}/members`]: [],
    });
    await renderApp(`/t/${tenantA}`);

    await vi.waitFor(() => expect(window.location.pathname).toBe(`/t/${tenantA}/staff`));
    expect(screen.queryByText('First clinic setup')).not.toBeInTheDocument();
  });
});
