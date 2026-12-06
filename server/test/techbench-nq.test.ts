import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import { createApp } from "../src/create-app.js";
import { seedSamplePartsForTests } from "../src/commands.js";
import { openMemory } from "../src/db.js";
import type { Db } from "../src/db.js";
import type { FastifyInstance } from "fastify";

let app: FastifyInstance;
let db: Db;
let owner: string;
let counter: string;
let tech: string;

async function api(method: string, url: string, token: string | null, body?: unknown, headers: Record<string, string> = {}) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(token ? { authorization: `Bearer ${token}` } : {}),
      ...headers,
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
  process.env.ALLOW_INSECURE_CUSTOMER_LINKS = "1";
  process.env.SQUARE_WEBHOOK_SECRET = "test-webhook-secret";
  // Legacy terms gate for NQ floor flows; strict consent typing covered in consent-temp-auth.
  process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = "1";
  delete process.env.SQUARE_ACCESS_TOKEN;
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `workshop-nq-${Date.now()}`) });
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner@techbench.test",
    password: "correct-horse",
  });
  expect(setup.status).toBe(200);
  owner = setup.json.token;
  await api("POST", "/api/users", owner, {
    name: "Casey Counter",
    email: "counter@techbench.test",
    password: "counter-pass",
    role: "counter",
  });
  await api("POST", "/api/users", owner, {
    name: "Taylor Tech",
    email: "tech@techbench.test",
    password: "bench-password",
    role: "technician",
  });
  counter = (await api("POST", "/api/auth/login", null, { email: "counter@techbench.test", password: "counter-pass" })).json.token;
  tech = (await api("POST", "/api/auth/login", null, { email: "tech@techbench.test", password: "bench-password" })).json.token;
  await seedSamplePartsForTests(db);
  await api("PUT", "/api/terms/draft", owner, {
    body: "TechBench NQ repair terms. Australian Consumer Law rights apply regardless of voluntary warranty.",
  });
  const published = await api("POST", "/api/terms/publish", owner, { legalReviewConfirmed: true });
  expect(published.status).toBe(200);
});

afterAll(async () => {
  delete process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
  await app.close();
});

describe("TechBench NQ — repair intake to collection", () => {
  it("guides intake notices, quote version approval, and collection follow-up", async () => {
    const customer = await api("POST", "/api/customers", counter, {
      name: "Sam Customer",
      phone: "0412111222",
      email: "sam@example.com",
    });
    expect(customer.status).toBe(200);

    const notices = await api("GET", "/api/intake/notices", counter);
    expect(notices.status).toBe(200);
    expect(notices.json.notices.some((n: { key: string }) => n.key === "data_loss")).toBe(true);

    const job = await api("POST", "/api/jobs", counter, {
      customerId: customer.json.id,
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Cracked screen",
      damage: "Front glass",
      accessories: "Case",
      intakeMode: "assessment",
      powersOn: "yes",
      accessInstructions: "Customer unlocks at counter for testing",
      intakeChecks: [
        { label: "Display", result: "fail", reason: "Cracked OLED" },
        { label: "Touch", result: "pass" },
      ],
    });
    expect(job.status).toBe(200);

    const delivered = await api("POST", `/api/jobs/${job.json.id}/notices/deliver`, counter, { method: "shown" });
    expect(delivered.status).toBe(200);
    expect(delivered.json.delivered).toBeGreaterThan(0);

    const terms = await api("POST", `/api/jobs/${job.json.id}/terms`, counter, { method: "in_person" });
    expect(terms.status).toBe(200);

    // Owner authorises labour (counter lacks labour.authorise when no preset match)
    const scan = await api("POST", `/api/jobs/${job.json.id}/quote/scan`, owner, {
      barcode: "9310000000013",
      authorisedLabourCents: 8900,
    });
    expect(scan.status).toBe(200);

    const issue = await api("POST", `/api/jobs/${job.json.id}/quote/issue`, counter);
    expect(issue.status).toBe(200);

    const version = await api("POST", `/api/jobs/${job.json.id}/quote/version-approve`, counter, {
      method: "in_person",
      customerName: "Sam Customer",
    });
    expect(version.status).toBe(200);

    const approve = await api("POST", `/api/jobs/${job.json.id}/quote/approve`, counter, {}, { "idempotency-key": "nq-approve-1" });
    expect(approve.status).toBe(200);

    const detail = await api("GET", `/api/jobs/${job.json.id}`, counter);
    expect(detail.status).toBe(200);
    for (const item of detail.json.checks ?? detail.json.checklist ?? []) {
      if (item.phase === "post" || item.Phase === "post") {
        await api("POST", `/api/jobs/${job.json.id}/checks`, counter, { itemId: item.id, result: "pass" });
      }
    }
    // Owner exception path if no post checks were seeded
    const ready = await api("POST", `/api/jobs/${job.json.id}/ready`, owner, {
      exceptionReason: "Bench verified — acceptance test",
    });
    expect(ready.status).toBe(200);

    const contact = await api("POST", `/api/jobs/${job.json.id}/pickup-contact`, counter, {
      kind: "in_person",
      note: "Called to the counter",
    });
    expect(contact.status).toBe(200);
    expect(contact.json.attempts).toBeGreaterThanOrEqual(1);

    const queue = await api("GET", "/api/collection-queue", counter);
    expect(queue.status).toBe(200);
    expect(queue.json.jobs.some((j: { id: string }) => j.id === job.json.id)).toBe(true);

    const ownerDenied = await api("POST", `/api/jobs/${job.json.id}/collection/owner-decision`, tech, {
      decision: "Hold until customer returns",
    });
    expect(ownerDenied.status).toBe(403);

    const ownerOk = await api("POST", `/api/jobs/${job.json.id}/collection/owner-decision`, owner, {
      decision: "Continue holding — customer travelling",
    });
    expect(ownerOk.status).toBe(200);
  });
});

describe("TechBench NQ — refurb acquire → sale → return", () => {
  it("enforces seller scrubbing, holds, QC, POS link, and return review", async () => {
    const createDenied = await api("POST", "/api/refurbished", tech, {
      model: "iPhone 12",
      purchaseCents: 20000,
    });
    expect(createDenied.status).toBe(403);

    const created = await api("POST", "/api/refurbished", owner, {
      brand: "Apple",
      model: "iPhone 12",
      storage: "64GB",
      colour: "Black",
      condition: "Good",
      purchaseCents: 25000,
      imei: "356938035643809",
      acquisitionSource: "Trade-in",
      sellerName: "Jane Seller",
      sellerPhone: "0412000000",
      proofOfPurchase: "Receipt on file",
    });
    expect(created.status).toBe(200);
    const unitId = created.json.id;

    const asCounter = await api("GET", `/api/refurbished/${unitId}`, counter);
    expect(asCounter.status).toBe(200);
    expect(asCounter.json.unit.seller_name || "").toBe("");
    expect(asCounter.json.unit.sellerHidden).toBe(true);

    const asOwner = await api("GET", `/api/refurbished/${unitId}`, owner);
    expect(asOwner.json.unit.seller_name).toBe("Jane Seller");

    const listTooSoon = await api("POST", `/api/refurbished/${unitId}/list-for-sale`, owner);
    expect(listTooSoon.status).toBe(409);

    const checks = await api("POST", `/api/refurbished/${unitId}`, owner, {
      ownershipEvidence: "Photo ID + receipt",
      imeiCheckResult: "Clear — manual GSMA check",
      accountLockStatus: "clear",
      wipeVerified: true,
      packagingInsert: "standard",
      listCents: 49900,
      status: "checks_hold",
    });
    expect(checks.status).toBe(200);

    for (const key of [
      "display_touch",
      "charging",
      "battery",
      "cameras",
      "microphones",
      "speakers",
      "wifi",
      "bluetooth",
      "mobile_service",
      "buttons",
      "biometrics",
    ]) {
      const qc = await api("POST", `/api/refurbished/${unitId}`, owner, {
        qc: { key, result: key === "bluetooth" ? "na" : "pass" },
      });
      expect(qc.status).toBe(200);
    }

    const part = await api("POST", `/api/refurbished/${unitId}`, owner, {
      part: { description: "Battery", costCents: 4500 },
      status: "repairing",
      statusNote: "Battery fitted",
    });
    expect(part.status).toBe(200);

    await api("POST", `/api/refurbished/${unitId}`, owner, { status: "quality_check", statusNote: "QC done" });

    const listed = await api("POST", `/api/refurbished/${unitId}/list-for-sale`, owner);
    expect(listed.status).toBe(200);
    expect(listed.json.partId).toBeTruthy();

    const card = await api("GET", `/api/refurbished/${unitId}/card.pdf`, owner);
    expect(card.status).toBe(200);

    const dash = await api("GET", "/api/refurb/dashboard", owner);
    expect(dash.status).toBe(200);
    expect(dash.json.readyToSell).toBeGreaterThanOrEqual(1);
    expect(dash.json.timezone).toBe("Australia/Brisbane");

    const dashDenied = await api("GET", "/api/refurb/dashboard", counter);
    expect(dashDenied.status).toBe(403);

    const sale = await api("POST", "/api/pos/scan", counter, { barcode: listed.json.barcode });
    expect(sale.status).toBe(200);
    const pay = await api("POST", `/api/pos/${sale.json.saleId}/pay`, counter, { method: "cash" }, { "idempotency-key": "refurb-pay-1" });
    expect(pay.status).toBe(200);

    const sold = await api("GET", `/api/refurbished/${unitId}`, owner);
    expect(sold.json.unit.status).toBe("sold");

    const payAgain = await api(
      "POST",
      `/api/pos/${sale.json.saleId}/pay`,
      counter,
      { method: "cash" },
      { "idempotency-key": "refurb-pay-1" },
    );
    expect(payAgain.status).toBe(200);
    expect(payAgain.json.paymentId).toBe(pay.json.paymentId);

    const ret = await api("POST", `/api/refurbished/${unitId}/return`, owner, {
      reason: "Customer reported charging fault",
      faultNotes: "Intermittent charge",
    });
    expect(ret.status).toBe(200);

    const afterReturn = await api("GET", `/api/refurbished/${unitId}`, owner);
    expect(afterReturn.json.unit.status).toBe("returned");

    const relist = await api("POST", `/api/refurbished/${unitId}/list-for-sale`, owner);
    expect(relist.status).toBe(409);

    const templatesDenied = await api("PUT", "/api/settings/notice-templates", counter, {
      warrantyText: "hack",
    });
    expect(templatesDenied.status).toBe(403);

    const templatesOk = await api("PUT", "/api/settings/notice-templates", owner, {
      warrantyText: "90-day workshop warranty on parts we supplied.",
    });
    expect(templatesOk.status).toBe(200);
  });

  it("rejects PIN-like access instructions and duplicate IMEI", async () => {
    const customer = await api("POST", "/api/customers", counter, { name: "Pin Test", phone: "0412333444" });
    const bad = await api("POST", "/api/jobs", counter, {
      customerId: customer.json.id,
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 11",
      fault: "Battery",
      intakeMode: "assessment",
      powersOn: "unable",
      unableToTestReason: "Swollen battery — unsafe to power",
      accessInstructions: "PIN: 1234",
      intakeChecks: [{ label: "Powers on", result: "unable", reason: "Unsafe" }],
    });
    expect(bad.status).toBe(400);

    const first = await api("POST", "/api/refurbished", owner, {
      model: "Pixel 7",
      purchaseCents: 10000,
      imei: "490154203237518",
    });
    expect(first.status).toBe(200);
    const dup = await api("POST", "/api/refurbished", owner, {
      model: "Pixel 7",
      purchaseCents: 11000,
      imei: "490154203237518",
    });
    expect(dup.status).toBe(409);
  });
});
