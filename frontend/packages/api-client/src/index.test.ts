import { describe, expect, it, vi } from 'vitest';
import { CSRF_HEADER, createApiClient } from './index';

function recordingFetch() {
  const requests: Request[] = [];
  const fetch = vi.fn(async (input: Request) => {
    requests.push(input);
    return new Response(JSON.stringify({ membershipId: 'm', userId: 'u', status: 'Invited', accountCreated: true, setupEmailSent: true }), {
      status: 200,
      headers: { 'Content-Type': 'application/json' },
    });
  });
  return { fetch: fetch as unknown as typeof globalThis.fetch, requests };
}

describe('createApiClient', () => {
  it('sends the CSRF token on mutations', async () => {
    const { fetch, requests } = recordingFetch();
    const client = createApiClient({ baseUrl: 'http://localhost:5200', getCsrfToken: () => 'token-1', fetch });

    await client.POST('/api/v1/tenants/{tenantId}/members/invitations', {
      params: { path: { tenantId: '00000000-0000-0000-0000-000000000001' } },
      body: { email: 'new.doctor@demo.dentaclinichub.test', displayName: 'New Doctor', roles: ['Doctor'] },
    });

    expect(requests).toHaveLength(1);
    expect(requests[0]?.headers.get(CSRF_HEADER)).toBe('token-1');
    expect(requests[0]?.url).toBe('http://localhost:5200/api/v1/tenants/00000000-0000-0000-0000-000000000001/members/invitations');
  });

  it('does not send the CSRF token on reads', async () => {
    const { fetch, requests } = recordingFetch();
    const client = createApiClient({ baseUrl: 'http://localhost:5200', getCsrfToken: () => 'token-1', fetch });

    await client.GET('/api/v1/me/tenants');

    expect(requests[0]?.headers.get(CSRF_HEADER)).toBeNull();
  });
});
