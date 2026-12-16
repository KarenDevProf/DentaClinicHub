import { vi } from 'vitest';

/** Fictional data only (CLAUDE.md: no real patient or clinic data in tests). */
export const tenantA = '00000000-0000-4000-8000-00000000000a';
export const tenantB = '00000000-0000-4000-8000-00000000000b';

type Handler = (request: Request) => Response | undefined | Promise<Response>;

export function json(body: unknown, status = 200) {
  return new Response(JSON.stringify(body), { status, headers: { 'Content-Type': 'application/json' } });
}

/** Stubs global fetch with route handlers keyed by "METHOD /path" and records every request. */
export function stubBff(routes: Record<string, Handler | unknown>) {
  const requests: Request[] = [];
  const fetch = vi.fn(async (input: RequestInfo | URL, init?: RequestInit) => {
    const request = input instanceof Request ? input : new Request(new URL(String(input), 'http://localhost:3000'), init);
    requests.push(request);
    const key = `${request.method} ${new URL(request.url).pathname}`;
    const route = routes[key];
    if (route === undefined) return new Response(null, { status: 404 });
    if (typeof route === 'function') return (await (route as Handler)(request)) ?? new Response(null, { status: 404 });
    return json(route);
  });
  vi.stubGlobal('fetch', fetch);
  return requests;
}

export const signedInUser = { subject: 'sub-1', name: 'Demo Owner', email: 'owner@demo.dentaclinichub.test', csrfToken: 'csrf-1' };
