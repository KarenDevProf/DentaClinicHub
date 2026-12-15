import { createHmac } from 'node:crypto';

/** RFC 6238 TOTP (HMAC-SHA1, 6 digits, 30 s) from Keycloak's raw secret, as an authenticator app computes it. */
export function totp(rawSecret: string, now = Date.now()): string {
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(now / 1000 / 30)));
  const hash = createHmac('sha1', Buffer.from(rawSecret, 'utf8')).update(counter).digest();
  const offset = hash.readUInt8(hash.length - 1) & 0x0f;
  const binary = hash.readUInt32BE(offset) & 0x7fffffff;
  return String(binary % 1_000_000).padStart(6, '0');
}
