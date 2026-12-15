import createClient, { type Middleware } from 'openapi-fetch';
import type { components, paths } from './schema';

export type { components, paths };
export type { Middleware } from 'openapi-fetch';
export type Schemas = components['schemas'];

/** Header the BFF expects on every state-changing request (token comes from GET /bff/user). */
export const CSRF_HEADER = 'X-CSRF-TOKEN';

const SAFE_METHODS = new Set(['GET', 'HEAD', 'OPTIONS', 'TRACE']);

/** Adds the CSRF token to unsafe requests. The token is read lazily so a refreshed session is picked up. */
export function csrfMiddleware(getToken: () => string | undefined): Middleware {
  return {
    onRequest({ request }) {
      if (SAFE_METHODS.has(request.method.toUpperCase())) {
        return undefined;
      }
      const token = getToken();
      if (token) {
        request.headers.set(CSRF_HEADER, token);
      }
      return request;
    },
  };
}

export interface ApiClientOptions {
  /** Origin of the BFF. The browser app passes window.location.origin (same-origin only, cookies are sent automatically). */
  baseUrl: string;
  getCsrfToken: () => string | undefined;
  fetch?: typeof globalThis.fetch;
}

/** Typed client for /api/v1 through the BFF. No tokens are handled in the browser. */
export function createApiClient({ baseUrl, getCsrfToken, fetch }: ApiClientOptions) {
  const client = createClient<paths>({
    baseUrl,
    credentials: 'same-origin',
    ...(fetch ? { fetch } : {}),
  });
  client.use(csrfMiddleware(getCsrfToken));
  return client;
}

export type ApiClient = ReturnType<typeof createApiClient>;
