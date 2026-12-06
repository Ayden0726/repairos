import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { createEmployee, completePasswordSetup, updateEmployeeV3 } from "../src/employees-v3.js";
import { actorFromToken, seedSamplePartsForTests } from "../src/commands.js";
import type { Db } from "../src/db.js";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let ownerActor: { id: string; name: string; email: string; role: "owner" };
let counterToken: string;
let counterId: string;

async function api(method: string, url: string, token: string, body?: unknown, headers?: Record<string, string>) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      authorization: `Bearer ${token}`,
      ...headers,
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  let json: unknown = null;
  try {
    json = response.body ? JSON.parse(response.body) : null;
  } catch {
    json = null;
  }
  return { status: response.statusCode, json: json as Record<string, any> };
}

async function jobThroughTesting(token: string, jobId: string) {
  await api("POST", `/api/jobs/${jobId}/terms`, token, { method: "in_person" });
  await api("POST", `/api/jobs/${jobId}/quote/scan`, token, { barcode: "9310000000013", presetId: "preset-ip13-soft-oled" });
  await api("POST", `/api/jobs/${jobId}/quote/issue`, token);
  const approved = await api("POST", `/api/jobs/${jobId}/quote/approve`, token, {}, { "idempotency-key": `qc-${jobId}` });
  if (approved.status !== 200) throw new Error(`approve failed: ${JSON.stringify(approved.json)}`);
  await api("POST", `/api/jobs/${jobId}/checks/seed`, token, { templateKey: "screen" });
  const detail = await api("GET", `/api/jobs/${jobId}`, token);
  const current = detail.json.job?.status as string;
  if (current !== "testing") {
    if (current !== "in_repair") {
      throw new Error(`expected in_repair before QC, got ${current}`);
    }
    const moved = await api("POST", `/api/jobs/${jobId}/status`, token, { status: "testing" });
    if (moved.status !== 200) throw new Error(`status testing failed: ${JSON.stringify(moved.json)}`);
  }
}

beforeAll(async () => {
  // Pre-3.1.1 path uses terms delivery; consent-temp-auth covers the strict 3.1.1 gate.
  process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = "1";
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-qc-disc-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", "", {
    name: "Alex Owner",
    email: "owner-qc@example.com",
    password: "WorkshopQcGate-Unique-99",
  });
  if (setup.status !== 200) throw new Error(`setup failed: ${JSON.stringify(setup.json)}`);
  ownerToken = setup.json.token;
  const actor = await actorFromToken(db, ownerToken);
  if (!actor) throw new Error("owner actor missing");
  ownerActor = actor as typeof ownerActor;

  const created = await createEmployee(db, ownerActor, {
    firstName: "Casey",
    lastName: "Counter",
    username: "casey.qc",
    email: "casey-qc@example.com",
    role: "counter",
  });
  counterId = created.id;
  await completePasswordSetup(db, created.id, created.temporaryPassword, "CounterQcUnique-88", "4826");
  await updateEmployeeV3(db, ownerActor, counterId, {
    financialLimits: {
      maxDiscountCentsPerLine: 500,
      maxDiscountCentsPerQuote: 800,
      maxDiscountCentsPerDay: 2000,
    },
  });
  const login = await api("POST", "/api/auth/login", "", {
    email: "casey-qc@example.com",
    password: "CounterQcUnique-88",
  });
  if (login.status !== 200) throw new Error(`counter login failed: ${JSON.stringify(login.json)}`);
  counterToken = login.json.token;

  await seedSamplePartsForTests(db);
  const published = await api("POST", "/api/terms/publish", ownerToken, { legalReviewConfirmed: true });
  if (published.status !== 200) throw new Error(`terms publish failed: ${JSON.stringify(published.json)}`);
});

afterAll(async () => {
  delete process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
  await app.close();
});

describe("QC gate", () => {
  it("blocks ready without post checks, allows after pass or authorised exception", async () => {
    const job = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "QC Sam", phone: "0400111222" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "QC gate test",
      intakeMode: "repair",
    });
    expect(job.status).toBe(200);
    const jobId = job.json.id;

    await jobThroughTesting(ownerToken, jobId);

    const blocked = await api("POST", `/api/jobs/${jobId}/ready`, ownerToken, {});
    expect(blocked.status).toBe(409);

    const denied = await api("POST", `/api/jobs/${jobId}/ready`, counterToken, {
      exceptionReason: "Counter cannot except",
    });
    expect(denied.status).toBe(403);

    const excepted = await api("POST", `/api/jobs/${jobId}/ready`, ownerToken, {
      exceptionReason: "Owner bench sign-off",
    });
    expect(excepted.status).toBe(200);

    const job2 = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "QC Pat", phone: "0400333444" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "QC pass path",
      intakeMode: "repair",
    });
    const id2 = job2.json.id;
    await jobThroughTesting(ownerToken, id2);
    const detail = await api("GET", `/api/jobs/${id2}`, ownerToken);
    const post = (detail.json.checks ?? []).filter((c: { phase: string }) => c.phase === "post");
    for (const item of post) {
      await api("POST", `/api/jobs/${id2}/checks`, ownerToken, { itemId: item.id, result: "pass" });
    }
    const beforeReady = await api("GET", `/api/jobs/${id2}`, ownerToken);
    expect(beforeReady.json.job.status).toBe("testing");
    const ready = await api("POST", `/api/jobs/${id2}/ready`, ownerToken, {});
    if (ready.status !== 200) throw new Error(`ready failed: ${JSON.stringify(ready.json)}`);
    expect(ready.status).toBe(200);
  });

  it("blocks ready when a post check failed", async () => {
    const job = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "Fail QC", phone: "0400555666" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Fail path",
      intakeMode: "repair",
    });
    const jobId = job.json.id;
    await jobThroughTesting(ownerToken, jobId);
    const detail = await api("GET", `/api/jobs/${jobId}`, ownerToken);
    const post = (detail.json.checks ?? []).filter((c: { phase: string }) => c.phase === "post");
    expect(post.length).toBeGreaterThan(0);
    await api("POST", `/api/jobs/${jobId}/checks`, ownerToken, { itemId: post[0].id, result: "fail", notes: "Still broken" });
    const blocked = await api("POST", `/api/jobs/${jobId}/ready`, ownerToken, {});
    expect(blocked.status).toBe(409);
  });
});

describe("discount stacking and limits", () => {
  it("blocks incompatible discount kinds in stacking rules", async () => {
    const { stackingAllowed, DEFAULT_DISCOUNT_STACKING } = await import("../src/discount-rules.js");
    const rules = { ...DEFAULT_DISCOUNT_STACKING, allowPercentWithFixed: false };
    expect(stackingAllowed(rules, "percent", "fixed")).toBe(false);
    expect(stackingAllowed(rules, "fixed", "promo")).toBe(false);
  });

  it("enforces stacking rules and employee discount ceilings", async () => {
    await api("PUT", "/api/settings/pricing", ownerToken, {
      shopMarkupBps: 1000,
      gstRegistered: true,
      gstRateBps: 1000,
      defaultLabourCents: 5000,
      discountStacking: {
        allowPercentWithFixed: false,
        allowPercentWithPromo: true,
        allowFixedWithPromo: false,
        maxDiscountLines: 2,
      },
    });

    const job = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "Discount Dan", phone: "0400777888" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Discount test",
      intakeMode: "repair",
    });
    const jobId = job.json.id;
    await api("POST", `/api/jobs/${jobId}/terms`, ownerToken, { method: "in_person" });
    await api("POST", `/api/jobs/${jobId}/quote/scan`, ownerToken, { barcode: "9310000000013", presetId: "preset-ip13-soft-oled" });

    const overLine = await api("POST", `/api/jobs/${jobId}/quote/discount`, counterToken, {
      description: "Loyalty",
      amountCents: 600,
      discountType: "fixed",
    });
    expect(overLine.status).toBe(403);

    const okFixed = await api("POST", `/api/jobs/${jobId}/quote/discount`, counterToken, {
      description: "Loyalty",
      amountCents: 200,
      discountType: "fixed",
    });
    if (okFixed.status !== 200) throw new Error(`okFixed failed: ${JSON.stringify(okFixed.json)}`);
    expect(okFixed.status).toBe(200);

    const blockedStack = await api("POST", `/api/jobs/${jobId}/quote/discount`, counterToken, {
      description: "10% off",
      amountCents: 100,
      discountType: "percent",
    });
    if (blockedStack.status !== 409) throw new Error(`stacking should block: ${JSON.stringify(blockedStack.json)}`);
    expect(blockedStack.status).toBe(409);

    await api("POST", `/api/jobs/${jobId}/quote/issue`, ownerToken);
  });
});

describe("store credit audit", () => {
  it("issues and redeems with balance guard", async () => {
    const customer = await api("POST", "/api/customers", ownerToken, { name: "Credit Chris", phone: "0400999000" });
    expect(customer.status).toBe(200);
    const customerId = customer.json.id as string;
    const issue = await api(
      "POST",
      "/api/store-credit",
      ownerToken,
      {
        customerId,
        amountCents: 1500,
        note: "Goodwill",
      },
      { "idempotency-key": "credit-issue-1" },
    );
    expect(issue.status).toBe(200);

    const over = await api(
      "POST",
      "/api/store-credit/redeem",
      ownerToken,
      {
        customerId,
        amountCents: 5000,
      },
      { "idempotency-key": "credit-redeem-over" },
    );
    expect(over.status).toBe(409);

    const redeem = await api(
      "POST",
      "/api/store-credit/redeem",
      ownerToken,
      {
        customerId,
        amountCents: 500,
      },
      { "idempotency-key": "credit-redeem-1" },
    );
    expect(redeem.status).toBe(200);
    expect(redeem.json.balanceCents).toBe(1000);

    const audits = await db.query<{ action: string }>(
      `SELECT action FROM audit_log WHERE entity = 'customer' AND entity_id = $1 ORDER BY at`,
      [customerId],
    );
    expect(audits.some((row) => row.action === "store_credit.issue")).toBe(true);
    expect(audits.some((row) => row.action === "store_credit.redeem")).toBe(true);
  });
});