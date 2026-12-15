import { describe, expect, it, vi } from 'vitest';
import { fetchBffUser, loginUrl } from './session';

describe('fetchBffUser', () => {
  it('returns null without a session', async () => {
    const fetch = vi.fn(async () => new Response(null, { status: 401 }));
    await expect(fetchBffUser(fetch)).resolves.toBeNull();
  });

  it('fails on server errors instead of pretending the user is signed out', async () => {
    const fetch = vi.fn(async () => new Response(null, { status: 502 }));
    await expect(fetchBffUser(fetch)).rejects.toThrow('502');
  });
});

describe('loginUrl', () => {
  it('keeps local return URLs and drops external ones', () => {
    expect(loginUrl('/t/abc/staff?x=1')).toBe('/bff/login?returnUrl=%2Ft%2Fabc%2Fstaff%3Fx%3D1');
    expect(loginUrl('//evil.example')).toBe('/bff/login?returnUrl=%2F');
    expect(loginUrl('https://evil.example')).toBe('/bff/login?returnUrl=%2F');
  });
});
