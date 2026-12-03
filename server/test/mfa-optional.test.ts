import { describe, expect, it } from "vitest";
import { createHmac } from "node:crypto";
import { openMemory } from "../src/db.js";
import { beginMfaEnrol, confirmMfaEnrol, getMfaStatus } from "../src/mfa-optional.js";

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

describe("optional MFA", () => {
  it("enrols owner with a valid TOTP code", async () => {
    const db = await openMemory();
    const actor = { id: "owner1", name: "Owner", email: "owner@example.com", role: "owner" as const };
    const begin = await beginMfaEnrol(db, actor);
    expect(begin.secret.length).toBeGreaterThan(10);
    const status0 = await getMfaStatus(db, actor);
    expect(status0.enabled).toBe(false);
    expect(status0.enrolled).toBe(true);

    const code = totpNow(begin.secret);
    const confirmed = await confirmMfaEnrol(db, actor, code);
    expect(confirmed.enabled).toBe(true);
    const status1 = await getMfaStatus(db, actor);
    expect(status1.enabled).toBe(true);
  });
});
