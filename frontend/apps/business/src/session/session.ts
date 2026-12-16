/** Mirrors DentaClinicHub.Contracts.BffUserResponse (GET /bff/user). The BFF is not part of the API OpenAPI document. */
export interface BffUser {
  subject: string;
  name: string;
  email: string | null;
  csrfToken: string;
}

/** Returns the signed-in user, or null when there is no BFF session (401). */
export async function fetchBffUser(fetchImpl: typeof fetch = fetch): Promise<BffUser | null> {
  const response = await fetchImpl('/bff/user', { credentials: 'same-origin', headers: { Accept: 'application/json' } });
  if (response.status === 401) {
    return null;
  }
  if (!response.ok) {
    throw new Error(`GET /bff/user failed with ${response.status}`);
  }
  return (await response.json()) as BffUser;
}

/** Login is a full-page navigation: the BFF runs the OIDC flow and returns to a local URL only. */
export function loginUrl(returnUrl: string): string {
  const local = returnUrl.startsWith('/') && !returnUrl.startsWith('//') ? returnUrl : '/';
  return `/bff/login?returnUrl=${encodeURIComponent(local)}`;
}

export function currentLocation(): string {
  return `${window.location.pathname}${window.location.search}`;
}
