import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import { createBrowserRouter, RouterProvider, type RouteObject } from 'react-router';
import { setCsrfToken } from '../api/client';
import { ErrorState, Loading } from '../components/States';
import { SignInPage } from '../pages/SignInPage';
import { SessionContext } from '../session/context';
import { fetchBffUser } from '../session/session';
import { routes as appRoutes } from './routes';

/** Shows the sign-in page without a BFF session; otherwise the app with the user and CSRF token in context. */
export function App({ routes = appRoutes }: { routes?: RouteObject[] }) {
  const session = useQuery({ queryKey: ['bff', 'user'], queryFn: () => fetchBffUser(), staleTime: Infinity, retry: 1 });
  const [router] = useState(() => createBrowserRouter(routes));

  const user = session.data;
  if (session.isPending) return <Loading />;
  if (session.isError) return <ErrorState onRetry={() => void session.refetch()} />;
  if (!user) return <SignInPage />;

  // Idempotent: the API client reads the token for mutations (X-CSRF-TOKEN).
  setCsrfToken(user.csrfToken);
  return (
    <SessionContext.Provider value={user}>
      <RouterProvider router={router} />
    </SessionContext.Provider>
  );
}
