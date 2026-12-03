/**
 * Optional MFA for privileged accounts (owner/admin).
 */
import { createHmac, randomBytes } from "node:crypto";
import type { Db } from "./db.js";
import { HttpError, audit, putSetting, setting, type Actor } from "./util.js";

type MfaRecord = {
  enabled: boolean;
  secret?: string;
  enrolledAt?: string;
};

function base32Encode(buf: Buffer) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = 0;
  let value = 0;
  let output = "";
  for (const byte of buf) {
    value = (value << 8) | byte;
    bits += 8;
    while (bits >= 5) {
      output += alphabet[(value >>> (bits - 5)) & 31];
      bits -= 5;
    }
  }
  if (bits > 0) output += alphabet[(value << (5 - bits)) & 31];
  return output;
}

function base32Decode(secretB32: string) {
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = 0;
  let value = 0;
  const bytes: number[] = [];
  for (const ch of secretB32.replace(/=+$/, "").toUpperCase()) {
    const idx = alphabet.indexOf(ch);
    if (idx < 0) continue;
    value = (value << 5) | idx;
    bits += 5;
    if (bits >= 8) {
      bytes.push((value >>> (bits - 8)) & 255);
      bits -= 8;
    }
  }
  return Buffer.from(bytes);
}

function hotp(secret: Buffer, counter: number) {
  const buf = Buffer.alloc(8);
  buf.writeBigUInt64BE(BigInt(counter));
  const digest = createHmac("sha1", secret).update(buf).digest();
  const offset = digest[digest.length - 1]! & 0xf;
  const code =
    ((digest[offset]! & 0x7f) << 24) |
    ((digest[offset + 1]! & 0xff) << 16) |
    ((digest[offset + 2]! & 0xff) << 8) |
    (digest[offset + 3]! & 0xff);
  return (code % 1_000_000).toString().padStart(6, "0");
}

function totpMatches(secretB32: string, code: string) {
  const secret = base32Decode(secretB32);
  const counter = Math.floor(Date.now() / 1000 / 30);
  return [-1, 0, 1].some((w) => hotp(secret, counter + w) === code);
}

export async function getMfaStatus(db: Db, actor: Actor) {
  const map = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  const row = map[actor.id];
  return { enabled: Boolean(row?.enabled), enrolled: Boolean(row?.secret), enrolledAt: row?.enrolledAt ?? null };
}

export async function beginMfaEnrol(db: Db, actor: Actor) {
  if (actor.role !== "owner" && actor.role !== "admin") {
    throw new HttpError(403, "MFA enrolment is available for owner/admin accounts.");
  }
  const secret = base32Encode(randomBytes(20));
  const map = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  map[actor.id] = { enabled: false, secret };
  await putSetting(db, "mfa_users", map);
  await audit(db, actor.id, "mfa.enrol_begin", "user", actor.id, {});
  return {
    secret,
    otpauthUrl: `otpauth://totp/WorkshopOS:${encodeURIComponent(actor.email)}?secret=${secret}&issuer=WorkshopOS`,
    note: "Save this secret in an authenticator app, then confirm with a 6-digit code. Shown once.",
  };
}

export async function confirmMfaEnrol(db: Db, actor: Actor, code: string) {
  const map = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  const row = map[actor.id];
  if (!row?.secret) throw new HttpError(400, "Start MFA enrolment first.");
  if (!totpMatches(row.secret, code.padStart(6, "0"))) {
    throw new HttpError(401, "That authenticator code is incorrect.");
  }
  map[actor.id] = { enabled: true, secret: row.secret, enrolledAt: new Date().toISOString() };
  await putSetting(db, "mfa_users", map);
  await audit(db, actor.id, "mfa.enrol_confirm", "user", actor.id, {});
  return { enabled: true };
}

export async function disableMfa(db: Db, actor: Actor, code: string) {
  const map = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  const row = map[actor.id];
  if (!row?.enabled || !row.secret) return { enabled: false };
  if (!totpMatches(row.secret, code.padStart(6, "0"))) {
    throw new HttpError(401, "That authenticator code is incorrect.");
  }
  delete map[actor.id];
  await putSetting(db, "mfa_users", map);
  await audit(db, actor.id, "mfa.disable", "user", actor.id, {});
  return { enabled: false };
}

export async function assertMfaIfRequired(db: Db, actor: Actor, code?: string) {
  const map = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  const row = map[actor.id];
  if (!row?.enabled || !row.secret) return;
  if (!code || !totpMatches(row.secret, code.padStart(6, "0"))) {
    throw new HttpError(401, "Authenticator code required.", { mfaRequired: true });
  }
}
