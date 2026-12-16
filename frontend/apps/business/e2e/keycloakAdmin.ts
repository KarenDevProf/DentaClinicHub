/**
 * Makes the smoke test repeatable: removes the OTP credential of a dev user so that login always goes through
 * OTP setup and the test knows the secret. Uses the local Keycloak admin (values from .env.example, dev only).
 */
const keycloakUrl = process.env.KEYCLOAK_URL ?? 'http://localhost:8080';
const realm = 'dentaclinichub';

async function adminToken(): Promise<string> {
  const response = await fetch(`${keycloakUrl}/realms/master/protocol/openid-connect/token`, {
    method: 'POST',
    body: new URLSearchParams({
      grant_type: 'password',
      client_id: 'admin-cli',
      username: process.env.KEYCLOAK_ADMIN ?? 'admin',
      password: process.env.KEYCLOAK_ADMIN_PASSWORD ?? 'admin',
    }),
  });
  if (!response.ok) throw new Error(`Keycloak admin login failed: ${response.status}`);
  return ((await response.json()) as { access_token: string }).access_token;
}

export async function resetOtp(email: string): Promise<void> {
  const token = await adminToken();
  const headers = { Authorization: `Bearer ${token}` };
  const users = (await (await fetch(`${keycloakUrl}/admin/realms/${realm}/users?exact=true&email=${encodeURIComponent(email)}`, { headers })).json()) as {
    id: string;
  }[];
  const user = users[0];
  if (!user) throw new Error(`Dev user ${email} not found in Keycloak`);

  const credentials = (await (await fetch(`${keycloakUrl}/admin/realms/${realm}/users/${user.id}/credentials`, { headers })).json()) as {
    id: string;
    type: string;
  }[];
  for (const credential of credentials.filter((c) => c.type === 'otp')) {
    const response = await fetch(`${keycloakUrl}/admin/realms/${realm}/users/${user.id}/credentials/${credential.id}`, { method: 'DELETE', headers });
    if (!response.ok) throw new Error(`Could not remove OTP credential: ${response.status}`);
  }
}
