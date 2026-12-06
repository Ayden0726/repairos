import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { createEmployee, resetEmployeePassword } from "../src/employees-v3.js";
import { actorFromToken, login } from "../src/commands.js";
import { assertCan, HttpError } from "../src/util.js";
import type { Db } from "../src/db.js";
import { effectivePermissions, resolveEffectivePermissions } from "@workshop/domain";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let ownerActor: { id: string; name: string; email: string; role: "owner"; permissions?: string[] };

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
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-consent-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner-consent@example.com",
    password: "BenchSecure!2026",
  });
  if (setup.status !== 200) throw new Error(`setup failed ${setup.status}`);
  ownerToken = setup.json.token;
  ownerActor = (await actorFromToken(db, ownerToken)) as typeof ownerActor;
});

afterAll(async () => {
  await app.close();
});

describe("3.1 temp password expiration", () => {
  it("rejects expired temporary passwords even if historically mirrored", async () => {
    const created = await createEmployee(db, ownerActor as any, {
      firstName: "Casey",
      lastName: "Counter",
      username: "casey.counter",
      email: "casey@example.com",
      role: "counter",
    });

    // Expire the temp deliberately.
    await db.query(`UPDATE users SET temp_password_expires_at = $2 WHERE id = $1`, [
      created.id,
      new Date(Date.now() - 60_000).toISOString(),
    ]);

    await expect(login(db, "casey.counter", created.temporaryPassword)).rejects.toBeInstanceOf(HttpError);

    // Fresh reset restores login + requires setup.
    const reset = await resetEmployeePassword(db, ownerActor as any, created.id);
    const ok = await login(db, "casey.counter", reset.temporaryPassword);
    expect(ok.requiresSetup).toBe(true);
  });
});

describe("3.1 effective permissions", () => {
  it("denies override permissions that the base role grants", () => {
    const perms = resolveEffectivePermissions({
      baseRole: "manager",
      employeeOverrides: { grant: [], deny: ["reports.view"] },
    });
    expect(perms).not.toContain("reports.view");
    expect(effectivePermissions("manager")).toContain("reports.view");
  });

  it("enforces employee deny overrides on actor sessions", async () => {
    const created = await createEmployee(db, ownerActor as any, {
      firstName: "Morgan",
      lastName: "Manager",
      username: "morgan.mgr",
      email: "morgan@example.com",
      role: "manager",
      permissionOverrides: { grant: [], deny: ["reports.view"] },
    });
    // Complete setup so we can get a normal session
    const { completePasswordSetup } = await import("../src/employees-v3.js");
    await completePasswordSetup(db, created.id, created.temporaryPassword, "permanent-password-99", "1357");
    const session = await login(db, "morgan.mgr", "permanent-password-99");
    const actor = await actorFromToken(db, session.token);
    expect(actor).toBeTruthy();
    expect(actor!.permissions).not.toContain("reports.view");
    expect(() => assertCan(actor!, "reports.view")).toThrow(HttpError);
    expect(() => assertCan(actor!, "jobs.edit")).not.toThrow();
  });
});

describe("3.1 consent QR flow", () => {
  it("creates a consent request and accepts a signed public submission", async () => {
    const job = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "Sam Customer", phone: "0400000001" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Cracked screen",
      intakeMode: "assessment",
    });
    expect(job.status).toBe(200);
    const jobId = job.json.id;
    expect(jobId).toBeTruthy();

    const created = await api("POST", `/api/jobs/${jobId}/consents`, ownerToken, {
      consentType: "intake",
      method: "qr_web",
      deviceCategory: "phone",
      conditionFlags: ["physical_damage"],
    });
    expect(created.status).toBe(200);
    expect(created.json.signingToken).toBeTruthy();
    expect(created.json.consent.status).toBe("pending");

    const page = await app.inject({ method: "GET", url: `/consent/${created.json.signingToken}` });
    expect(page.statusCode).toBe(200);
    expect(page.body).toContain("Repair consent");

    const warningIds = (created.json.document.warnings ?? []).map((w: { id: string }) => w.id);
    const sign = await api("POST", `/api/public/consent/${created.json.signingToken}/sign`, null, {
      signerName: "Sam Customer",
      signatureImage:
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==",
      acknowledgements: warningIds,
    });
    expect(sign.status).toBe(200);
    expect(sign.json.consent.status).toBe("signed");
    expect(sign.json.consent.integrityHash).toMatch(/^[a-f0-9]{64}$/);

    const pdf = await app.inject({
      method: "GET",
      url: `/api/consents/${sign.json.consent.id}/pdf`,
      headers: { authorization: `Bearer ${ownerToken}` },
    });
    expect(pdf.statusCode).toBe(200);
    expect(String(pdf.headers["content-type"] || "")).toContain("application/pdf");
    expect(pdf.rawPayload.length).toBeGreaterThan(100);

    const reuse = await api("POST", `/api/public/consent/${created.json.signingToken}/sign`, null, {
      signerName: "Sam Customer",
      signatureImage:
        "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==",
      acknowledgements: warningIds,
    });
    expect([404, 409, 410]).toContain(reuse.status);
  });
});
