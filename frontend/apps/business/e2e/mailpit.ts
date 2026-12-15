/**
 * Reads the account setup email that Keycloak sends through the dev mail sink (Mailpit, docker compose).
 * Only fictional test addresses ever reach it.
 */
const mailpitUrl = process.env.MAILPIT_URL ?? 'http://localhost:8025';

export async function setupLinkFor(email: string, timeoutMs = 30_000): Promise<string> {
  const deadline = Date.now() + timeoutMs;
  while (Date.now() < deadline) {
    const search = (await (await fetch(`${mailpitUrl}/api/v1/search?query=${encodeURIComponent(`to:${email}`)}`)).json()) as {
      messages: { ID: string }[];
    };
    const [latest] = search.messages;
    if (latest) {
      const message = (await (await fetch(`${mailpitUrl}/api/v1/message/${latest.ID}`)).json()) as { Text: string };
      const link = /https?:\/\/\S+\/login-actions\/action-token\?\S+/.exec(message.Text)?.[0];
      if (!link) throw new Error('The setup email has no action link');
      return link;
    }
    await new Promise((resolve) => setTimeout(resolve, 1000));
  }
  throw new Error(`No setup email for ${email} in Mailpit`);
}
