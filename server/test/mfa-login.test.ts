import { createHmac } from "node:crypto";
import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { createApp } from "../src/create-app.js";
import { beginMfaEnrol, confirmMfaEnrol } from "../src/mfa-optional.js";
import { openMemory } from "../src/db.js";
import type { FastifyInstance } from "fastify";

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

function totpNow(secretB32: string) {
  const secret = base32Decode(secretB32);
  const counter = Math.floor(Date.now() / 1000 / 30);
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

let app: FastifyInstance;
let ownerId: string;
let ownerEmail: string;
let mfaSecret: string;

async function api(method: string, url: string, token: string | null, body?: unknown) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(token ? { authorization: `Bearer ${token}` } : {}),
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  let json: any = null;
  try {
    json = response.body ? JSON.parse(response.body) : null;
  } catch {
    json = null;
  }
  return { status: response.statusCode, json };
}

beforeAll(async () => {
  const db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-mfa-login-${Date.now()}`) });
  const setup = await api("POST", "/api/setup", null, {
    name: "MFA Owner",
    email: "owner@mfa.test",
    password: "correct-horse",
    pin: "4826",
  });
  expect(setup.status).toBe(200);
  ownerId = setup.json.user.id;
  ownerEmail = setup.json.user.email;
  const ownerToken = setup.json.token as string;

  const begin = await beginMfaEnrol(db, {
    id: ownerId,
    name: "MFA Owner",
    email: ownerEmail,
    role: "owner",
  });
  mfaSecret = begin.secret;
  const code = totpNow(mfaSecret);
  await confirmMfaEnrol(db, { id: ownerId, name: "MFA Owner", email: ownerEmail, role: "owner" }, code);

  // Ensure bearer from setup still works for enrol only; logout so login tests start clean.
  await api("POST", "/api/auth/logout", ownerToken, {});
});

afterAll(async () => {
  await app.close();
});

describe("MFA login challenge", () => {
  it("requires MFA after password login", async () => {
    const login = await api("POST", "/api/auth/login", null, { email: ownerEmail, password: "correct-horse" });
    expect(login.status).toBe(200);
    expect(login.json.mfaRequired).toBe(true);
    expect(login.json.challengeToken).toBeTruthy();
    expect(login.json.token).toBeFalsy();

    const bad = await api("POST", "/api/auth/mfa/verify", null, {
      challengeToken: login.json.challengeToken,
      code: "123456",
    });
    expect(bad.status).toBe(401);

    const good = await api("POST", "/api/auth/mfa/verify", null, {
      challengeToken: login.json.challengeToken,
      code: totpNow(mfaSecret),
    });
    expect(good.status).toBe(200);
    expect(good.json.token).toBeTruthy();
    expect(good.json.user?.email).toBe(ownerEmail);

    const me = await api("GET", "/api/auth/me", good.json.token);
    expect(me.status).toBe(200);
  });

  it("rejects using the challenge token as a session bearer", async () => {
    const login = await api("POST", "/api/auth/login", null, { email: ownerEmail, password: "correct-horse" });
    expect(login.json.mfaRequired).toBe(true);
    const me = await api("GET", "/api/auth/me", login.json.challengeToken);
    expect(me.status).toBe(401);
  });

  it("requires MFA after PIN login when enabled", async () => {
    const pinLogin = await api("POST", "/api/auth/pin-login", null, { userId: ownerId, pin: "4826" });
    expect(pinLogin.status).toBe(200);
    expect(pinLogin.json.mfaRequired).toBe(true);
    expect(pinLogin.json.challengeToken).toBeTruthy();
    expect(pinLogin.json.token).toBeFalsy();

    const ok = await api("POST", "/api/auth/mfa/verify", null, {
      challengeToken: pinLogin.json.challengeToken,
      code: totpNow(mfaSecret),
    });
    expect(ok.status).toBe(200);
    expect(ok.json.token).toBeTruthy();
  });
});