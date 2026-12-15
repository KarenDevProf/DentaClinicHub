import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { render } from '@testing-library/react';
import { tenantA } from './fakeBff';

/** Renders the whole app at a path. Import after stubbing fetch: the API client captures fetch when it is created. */
export async function renderApp(path: string) {
  window.history.replaceState(null, '', path);
  const { App } = await import('../app/App');
  const queryClient = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  render(
    <QueryClientProvider client={queryClient}>
      <App />
    </QueryClientProvider>,
  );
}

export const tenantWith = (permissions: string[]) => ({
  id: tenantA,
  name: 'Demo Dental A',
  status: 'Active',
  defaultLocale: 'hy-AM',
  timeZoneId: 'Asia/Yerevan',
  currency: 'AMD',
  myPermissions: permissions,
});
