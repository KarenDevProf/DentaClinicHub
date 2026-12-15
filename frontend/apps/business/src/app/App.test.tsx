import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { afterEach, beforeAll, describe, expect, it, vi } from 'vitest';
import { initI18n } from '../i18n';
import { json, signedInUser, stubBff, tenantA, tenantB } from '../test/fakeBff';

beforeAll(async () => {
  await initI18n('en');
});

afterEach(() => {
  vi.unstubAllGlobals();
  vi.resetModules();
});

async function renderApp(path: string) {
  window.history.replaceState(null, '', path);
  // Imported after fetch is stubbed: the API client captures fetch when it is created.
  const { App } = await import('./App');
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queryClient}>
      <App />
    </QueryClientProvider>,
  );
}

const tenant = (permissions: string[]) => ({
  id: tenantA,
  name: 'Demo Dental A',
  status: 'Active',
  defaultLocale: 'hy',
  timeZoneId: 'Asia/Yerevan',
  currency: 'AMD',
  myPermissions: permissions,
});

describe('App', () => {
  it('shows the sign-in page without a session', async () => {
    stubBff({ 'GET /bff/user': () => new Response(null, { status: 401 }) });
    await renderApp('/t/x/staff');

    const signIn = await screen.findByRole('link', { name: 'Sign in' });
    expect(signIn).toHaveAttribute('href', '/bff/login?returnUrl=%2Ft%2Fx%2Fstaff');
  });

  it('lists clinics and accepts an invitation with the CSRF token', async () => {
    let accepted = false;
    const requests = stubBff({
      'GET /bff/user': signedInUser,
      'GET /api/v1/me/tenants': () => json([{ tenantId: tenantA, name: 'Demo Dental A', roles: ['ClinicOwner'] }, ...(accepted ? [{ tenantId: tenantB, name: 'Demo Dental B', roles: ['Doctor'] }] : [])]),
      'GET /api/v1/me/invitations': () => json(accepted ? [] : [{ tenantId: tenantB, tenantName: 'Demo Dental B', invitedAtUtc: '2026-12-01T08:00:00Z' }]),
      [`POST /api/v1/me/invitations/${tenantB}/accept`]: () => {
        accepted = true;
        return new Response(null, { status: 200 });
      },
    });
    await renderApp('/');

    expect(await screen.findByText('Demo Dental A')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Accept' }));

    expect(await screen.findByRole('link', { name: /Demo Dental B/ })).toBeInTheDocument();
    const accept = requests.find((r) => r.method === 'POST');
    expect(accept?.headers.get('X-CSRF-TOKEN')).toBe('csrf-1');
  });

  it('shows only permitted sections and blocks the others', async () => {
    stubBff({
      'GET /bff/user': signedInUser,
      [`GET /api/v1/tenants/${tenantA}`]: tenant(['Employees.Read']),
      [`GET /api/v1/tenants/${tenantA}/members`]: [
        { membershipId: 'm1', userId: 'u1', displayName: 'Demo Doctor', email: 'doctor@demo.dentclinichub.test', status: 'Active', roles: ['Doctor'] },
      ],
    });
    await renderApp(`/t/${tenantA}`);

    const nav = await screen.findByRole('navigation', { name: 'Main menu' });
    expect(nav).toHaveTextContent('Staff');
    expect(nav).not.toHaveTextContent('Finance');
    expect(await screen.findByText('Demo Doctor')).toBeInTheDocument();
    expect(window.location.pathname).toBe(`/t/${tenantA}/staff`);
  });

  it('does not open a section by URL without its permission', async () => {
    stubBff({ 'GET /bff/user': signedInUser, [`GET /api/v1/tenants/${tenantA}`]: tenant(['Employees.Read']) });
    await renderApp(`/t/${tenantA}/finance`);

    expect(await screen.findByText('You do not have permission to open this section.')).toBeInTheDocument();
  });

  it('treats a foreign clinic as not found', async () => {
    stubBff({ 'GET /bff/user': signedInUser });
    await renderApp(`/t/${tenantB}`);

    await waitFor(() => expect(screen.getByText(/Clinic not found/)).toBeInTheDocument());
  });
});
