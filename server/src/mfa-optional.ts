/**
 * Optional MFA for privileged accounts (owner/admin).
 */
import { createHmac, randomBytes } from "node:crypto";
import type { Db, Row } from "./db.js";
import { HttpError, audit, num, putSetting, setting, sha256, randomToken, str, type Actor } from "./util.js";

type MfaRecord = {
  enabled: boolean;
  secret?: string;
  enrolledAt?: string;
};

type MfaLoginChallenge = {
  userId: string;
  expiresAt: string;
  failures: number;
};

const MFA_CHALLENGE_TTL_MS = 5 * 60 * 1000;
const MFA_CHALLENGE_MAX_FAILURES = 5;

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

export function totpMatches(secretB32: string, code: string) {
  const secret = base32Decode(secretB32);
  const counter = Math.floor(Date.now() / 1000 / 30);
  return [-1, 0, 1].some((w) => hotp(secret, counter + w) === code);
}

export async function isMfaLoginRequired(db: Db, userId: string): Promise<boolean> {
  const map = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  const row = map[userId];
  return Boolean(row?.enabled && row.secret);
}

function loginUserSnapshot(user: Row) {
  const mustChangePassword = num(user.must_change_password) === 1;
  return {
    id: str(user.id),
    name: str(user.name),
    email: str(user.email),
    role: str(user.role),
    hasPin: Boolean(user.pin_hash),
    mustChangePassword,
    username: user.username == null ? null : str(user.username),
  };
}

async function loadUser(db: Db, userId: string) {
  const { one } = await import("./util.js");
  const user = await one(db, `SELECT * FROM users WHERE id = $1`, [userId]);
  if (!user || num(user.active) !== 1) throw new HttpError(401, "Sign in again.");
  return user;
}

async function pruneExpiredChallenges(db: Db) {
  const map = await setting<Record<string, MfaLoginChallenge>>(db, "mfa_login_challenges", {});
  const now = Date.now();
  let dirty = false;
  for (const [key, row] of Object.entries(map)) {
    if (new Date(row.expiresAt).getTime() <= now) {
      delete map[key];
      dirty = true;
    }
  }
  if (dirty) await putSetting(db, "mfa_login_challenges", map);
}

export async function loginSessionOrMfaChallenge(db: Db, user: Row) {
  if (!(await isMfaLoginRequired(db, str(user.id)))) {
    const { issueSession } = await import("./commands.js");
    return issueSession(db, user);
  }
  return issueMfaLoginChallenge(db, user);
}

export async function issueMfaLoginChallenge(db: Db, user: Row) {
  await pruneExpiredChallenges(db);
  const token = randomToken();
  const map = await setting<Record<string, MfaLoginChallenge>>(db, "mfa_login_challenges", {});
  map[sha256(token)] = {
    userId: str(user.id),
    expiresAt: new Date(Date.now() + MFA_CHALLENGE_TTL_MS).toISOString(),
    failures: 0,
  };
  await putSetting(db, "mfa_login_challenges", map);
  await audit(db, str(user.id), "mfa.login_challenge", "user", str(user.id), {});
  const mustChangePassword = num(user.must_change_password) === 1;
  return {
    mfaRequired: true as const,
    challengeToken: token,
    user: loginUserSnapshot(user),
    ...(mustChangePassword ? { requiresSetup: true as const } : {}),
  };
}

export async function verifyMfaLogin(db: Db, challengeToken: string, code: string) {
  const token = challengeToken.trim();
  if (!token) throw new HttpError(400, "Missing sign-in challenge.");
  const normalized = code.replace(/\D/g, "").padStart(6, "0");
  if (normalized.length !== 6 || normalized === "000000") throw new HttpError(400, "Enter the 6-digit authenticator code.");

  await pruneExpiredChallenges(db);
  const challenges = await setting<Record<string, MfaLoginChallenge>>(db, "mfa_login_challenges", {});
  const hash = sha256(token);
  const row = challenges[hash];
  if (!row) throw new HttpError(401, "That sign-in challenge expired. Sign in again.");
  if (new Date(row.expiresAt).getTime() <= Date.now()) {
    delete challenges[hash];
    await putSetting(db, "mfa_login_challenges", challenges);
    throw new HttpError(401, "That sign-in challenge expired. Sign in again.");
  }
  if (row.failures >= MFA_CHALLENGE_MAX_FAILURES) {
    delete challenges[hash];
    await putSetting(db, "mfa_login_challenges", challenges);
    throw new HttpError(429, "Too many incorrect codes. Sign in again.");
  }

  const mfaMap = await setting<Record<string, MfaRecord>>(db, "mfa_users", {});
  const mfa = mfaMap[row.userId];
  if (!mfa?.enabled || !mfa.secret) {
    delete challenges[hash];
    await putSetting(db, "mfa_login_challenges", challenges);
    throw new HttpError(401, "Sign in again.");
  }

  if (!totpMatches(mfa.secret, normalized)) {
    row.failures += 1;
    challenges[hash] = row;
    await putSetting(db, "mfa_login_challenges", challenges);
    const remaining = MFA_CHALLENGE_MAX_FAILURES - row.failures;
    if (remaining <= 0) {
      delete challenges[hash];
      await putSetting(db, "mfa_login_challenges", challenges);
      throw new HttpError(429, "Too many incorrect codes. Sign in again.");
    }
    throw new HttpError(401, "That authenticator code is incorrect.", { attemptsRemaining: remaining });
  }

  delete challenges[hash];
  await putSetting(db, "mfa_login_challenges", challenges);
  const user = await loadUser(db, row.userId);
  await audit(db, row.userId, "mfa.login_verify", "user", row.userId, {});
  const { issueSession } = await import("./commands.js");
  return issueSession(db, user);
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
