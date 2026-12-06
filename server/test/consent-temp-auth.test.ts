import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import QRCode from "qrcode";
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
/** Non-blank PNG with realistic pad dimensions (rejects 1×1 fixtures). */
let SIGNATURE_PNG = "";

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
  SIGNATURE_PNG = await QRCode.toDataURL("workshop-os-consent-signature-fixture", {
    width: 240,
    margin: 1,
  });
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

    expect(created.json.signingUrl).toContain("/consent/");
    expect(created.json.qrDataUrl).toMatch(/^data:image\/png;base64,/);

    const warningIds = (created.json.document.warnings ?? []).map((w: { id: string }) => w.id);
    const sign = await api("POST", `/api/public/consent/${created.json.signingToken}/sign`, null, {
      signerName: "Sam Customer",
      signatureImage: SIGNATURE_PNG,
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
      signatureImage: SIGNATURE_PNG,
      acknowledgements: warningIds,
    });
    expect([404, 409, 410]).toContain(reuse.status);
  });
});

describe("3.1 consent warning CRUD", () => {
  it("creates, lists, updates, and deactivates owner warnings", async () => {
    const created = await api("POST", "/api/consent/warnings", ownerToken, {
      title: "Liquid ingress risk",
      description: "Liquid damage may reappear after repair. Further faults may not be covered.",
      shortDescription: "Liquid risk",
      deviceCategories: ["phone", "tablet"],
      conditionFlags: ["liquid"],
      mandatory: true,
      requireAck: true,
      displayOrder: 10,
    });
    expect(created.status).toBe(200);
    expect(created.json.warning.title).toBe("Liquid ingress risk");
    expect(created.json.warning.active).toBe(true);
    expect(created.json.warning.deviceCategories).toEqual(["phone", "tablet"]);
    const warningId = created.json.warning.id as string;

    const listed = await api("GET", "/api/consent/warnings?includeInactive=1", ownerToken);
    expect(listed.status).toBe(200);
    expect((listed.json.warnings as { id: string }[]).some((w) => w.id === warningId)).toBe(true);

    const updated = await api("PUT", `/api/consent/warnings/${warningId}`, ownerToken, {
      title: "Liquid ingress risk (updated)",
      description: "Updated customer warning copy.",
      shortDescription: "Liquid risk",
      deviceCategories: ["phone"],
      conditionFlags: ["liquid", "physical_damage"],
      mandatory: true,
      requireAck: true,
      displayOrder: 12,
      active: true,
    });
    expect(updated.status).toBe(200);
    expect(updated.json.warning.title).toContain("updated");
    expect(updated.json.warning.displayOrder).toBe(12);
    expect(updated.json.warning.version).toBeGreaterThanOrEqual(2);

    const deactivated = await api("DELETE", `/api/consent/warnings/${warningId}`, ownerToken);
    expect(deactivated.status).toBe(200);
    expect(deactivated.json.warning.active).toBe(false);

    const activeOnly = await api("GET", "/api/consent/warnings", ownerToken);
    expect(activeOnly.status).toBe(200);
    expect((activeOnly.json.warnings as { id: string }[]).some((w) => w.id === warningId)).toBe(false);

    const withInactive = await api("GET", "/api/consent/warnings?includeInactive=true", ownerToken);
    expect((withInactive.json.warnings as { id: string; active: boolean }[]).some((w) => w.id === warningId && !w.active)).toBe(
      true,
    );
  });
});

describe("3.1.1 terminal consent fallback", () => {
  it("falls back to QR when Square Terminal is not configured", async () => {
    const job = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "Terminal Fallback", phone: "0400000111" },
      deviceType: "phone",
      brand: "Samsung",
      model: "S22",
      fault: "Battery",
      intakeMode: "assessment",
    });
    expect(job.status).toBe(200);
    const jobId = job.json.id as string;

    const terminal = await api("POST", `/api/jobs/${jobId}/consents/terminal`, ownerToken, {
      consentType: "intake",
      deviceCategory: "phone",
    });
    expect(terminal.status).toBe(200);
    expect(terminal.json.mode).toBe("qr_fallback");
    expect(terminal.json.consentId).toBeTruthy();
    expect(terminal.json.signingToken).toBeTruthy();
    expect(String(terminal.json.reason || "")).toMatch(/Square|QR|Terminal/i);

    const listed = await api("GET", `/api/jobs/${jobId}/consents`, ownerToken);
    expect(listed.status).toBe(200);
    expect((listed.json.consents as { id: string; method: string }[]).some((c) => c.id === terminal.json.consentId)).toBe(
      true,
    );

    const sync = await api("POST", `/api/consents/${terminal.json.consentId}/terminal-sync`, ownerToken, {});
    expect(sync.status).toBe(400);
  });
});

async function createJobForGate(label: string) {
  const job = await api("POST", "/api/jobs", ownerToken, {
    customer: { name: label, phone: "0400000099" },
    deviceType: "phone",
    brand: "Apple",
    model: "iPhone 13",
    fault: "Consent gate test",
    intakeMode: "repair",
  });
  expect(job.status).toBe(200);
  return job.json.id as string;
}

async function signConsent(jobId: string, consentType: string, quoteId?: string) {
  const created = await api("POST", `/api/jobs/${jobId}/consents`, ownerToken, {
    consentType,
    method: "qr_web",
    deviceCategory: "phone",
    conditionFlags: ["physical_damage"],
    ...(quoteId ? { quoteId } : {}),
  });
  expect(created.status).toBe(200);
  const warningIds = (created.json.document.warnings ?? []).map((w: { id: string }) => w.id);
  const sign = await api("POST", `/api/public/consent/${created.json.signingToken}/sign`, null, {
    signerName: "Gate Customer",
    signatureImage: SIGNATURE_PNG,
    acknowledgements: warningIds,
  });
  expect(sign.status).toBe(200);
  return { created, sign };
}

describe("3.1.1 consent repair gates", () => {
  // Ensure sibling suites that opt into the legacy env escape cannot leak into these negatives.
  beforeAll(() => {
    delete process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
  });

  it("rejects legacy terms_delivered_at by default and only allows it when explicitly authorised", async () => {
    const { assertConsentAllowsRepairProgress, isLegacyTermsConsentGateAllowed } = await import(
      "../src/consent.js"
    );
    const { putSetting } = await import("../src/util.js");

    const jobId = await createJobForGate("Legacy Gate Customer");

    await expect(assertConsentAllowsRepairProgress(db, jobId, null)).rejects.toMatchObject({ status: 409 });
    await expect(
      assertConsentAllowsRepairProgress(db, jobId, "2026-03-20T00:00:00.000Z"),
    ).rejects.toMatchObject({ status: 409 });
    expect(await isLegacyTermsConsentGateAllowed(db)).toBe(false);

    const previousEnv = process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
    process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = "1";
    try {
      expect(await isLegacyTermsConsentGateAllowed(db)).toBe(true);
      await expect(
        assertConsentAllowsRepairProgress(db, jobId, "2026-03-20T00:00:00.000Z"),
      ).resolves.toBeUndefined();
    } finally {
      if (previousEnv === undefined) delete process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
      else process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = previousEnv;
    }

    await putSetting(db, "consent_policy", { allowLegacyTermsGate: true });
    expect(await isLegacyTermsConsentGateAllowed(db)).toBe(true);
    await expect(
      assertConsentAllowsRepairProgress(db, jobId, "2026-03-20T00:00:00.000Z"),
    ).resolves.toBeUndefined();
    await putSetting(db, "consent_policy", { allowLegacyTermsGate: false });
  });

  it("does not let signed intake satisfy repair authorisation", async () => {
    const { assertConsentAllowsRepairProgress } = await import("../src/consent.js");
    const jobId = await createJobForGate("Intake Only Customer");

    const pending = await api("POST", `/api/jobs/${jobId}/consents`, ownerToken, {
      consentType: "intake",
      method: "qr_web",
      deviceCategory: "phone",
    });
    expect(pending.status).toBe(200);

    await expect(assertConsentAllowsRepairProgress(db, jobId, null)).rejects.toMatchObject({
      status: 409,
      message: expect.stringMatching(/pending|consent/i),
    });

    await db.query(`UPDATE jobs SET status = 'in_repair', updated_at = $2 WHERE id = $1`, [
      jobId,
      new Date().toISOString(),
    ]);
    const blockedPending = await api("POST", `/api/jobs/${jobId}/status`, ownerToken, { status: "testing" });
    expect(blockedPending.status).toBe(409);

    const warningIds = (pending.json.document.warnings ?? []).map((w: { id: string }) => w.id);
    const sign = await api("POST", `/api/public/consent/${pending.json.signingToken}/sign`, null, {
      signerName: "Intake Only Customer",
      signatureImage: SIGNATURE_PNG,
      acknowledgements: warningIds,
    });
    expect(sign.status).toBe(200);

    await expect(assertConsentAllowsRepairProgress(db, jobId, null)).rejects.toMatchObject({
      status: 409,
      message: expect.stringMatching(/intake|repair authorisation/i),
    });

    const blockedIntake = await api("POST", `/api/jobs/${jobId}/status`, ownerToken, { status: "testing" });
    expect(blockedIntake.status).toBe(409);
    expect(String(blockedIntake.json.error || blockedIntake.json.message || "")).toMatch(
      /intake|authorisation|consent/i,
    );
  });

  it("allows repair progress only after signed repair_authorisation", async () => {
    const { assertConsentAllowsRepairProgress } = await import("../src/consent.js");
    const jobId = await createJobForGate("Repair Auth Customer");

    await signConsent(jobId, "repair_authorisation");
    await expect(assertConsentAllowsRepairProgress(db, jobId, null)).resolves.toBeUndefined();

    await db.query(`UPDATE jobs SET status = 'in_repair', updated_at = $2 WHERE id = $1`, [
      jobId,
      new Date().toISOString(),
    ]);
    const allowed = await api("POST", `/api/jobs/${jobId}/status`, ownerToken, { status: "testing" });
    expect(allowed.status).toBe(200);
  });

  it("requires quote-bound authorisation when charges/scope are on a quote", async () => {
    const { assertConsentAllowsRepairProgress } = await import("../src/consent.js");
    const jobId = await createJobForGate("Quote Bind Customer");

    // Authorise before any issued quote exists → consent stays unbound.
    await signConsent(jobId, "repair_authorisation");

    const quoteId = `quote-${Date.now()}`;
    const otherQuoteId = `quote-other-${Date.now()}`;
    const now = new Date().toISOString();
    await db.query(
      `INSERT INTO quotes(id, job_id, version, status, total_cents, gst_cents, created_at)
       VALUES ($1,$2,1,'issued',15000,1364,$3)`,
      [quoteId, jobId, now],
    );
    await db.query(
      `INSERT INTO quotes(id, job_id, version, status, total_cents, gst_cents, created_at)
       VALUES ($1,$2,2,'issued',9900,900,$3)`,
      [otherQuoteId, jobId, now],
    );

    await expect(
      assertConsentAllowsRepairProgress(db, jobId, null, {
        operation: "approve_quote",
        quoteId,
        quoteVersion: 1,
      }),
    ).rejects.toMatchObject({ status: 409 });

    await signConsent(jobId, "repair_authorisation", otherQuoteId);
    await expect(
      assertConsentAllowsRepairProgress(db, jobId, null, {
        operation: "approve_quote",
        quoteId,
        quoteVersion: 1,
      }),
    ).rejects.toMatchObject({ status: 409 });

    const bound = await signConsent(jobId, "repair_authorisation", quoteId);
    expect(bound.created.json.consent.quoteId).toBe(quoteId);
    await expect(
      assertConsentAllowsRepairProgress(db, jobId, null, {
        operation: "approve_quote",
        quoteId,
        quoteVersion: 1,
      }),
    ).resolves.toBeUndefined();
  });
});
