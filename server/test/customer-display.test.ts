import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { id, many, one, str } from "../src/util.js";

let app: FastifyInstance;
let token: string;
let db: Awaited<ReturnType<typeof openMemory>>;

async function api(method: string, url: string, body?: unknown, auth = true) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(auth && token ? { authorization: `Bearer ${token}` } : {}),
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  let json: unknown = null;
  try {
    json = response.body ? JSON.parse(response.body) : null;
  } catch {
    json = response.body;
  }
  return { status: response.statusCode, json: json as any, raw: response };
}

beforeAll(async () => {
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-customer-display-${Date.now()}`) });
  await app.ready();
  const setup = await api(
    "POST",
    "/api/setup",
    { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" },
    false,
  );
  expect(setup.status).toBe(200);
  if (setup.json?.token) {
    token = setup.json.token;
  } else {
    const login = await api(
      "POST",
      "/api/auth/login",
      { email: "owner@techbench.nq", password: "BenchSecure!2026" },
      false,
    );
    expect(login.status).toBe(200);
    token = login.json.token;
  }
  expect(token).toBeTruthy();
  await api("PUT", "/api/terms/draft", { body: "Customer display repair terms for testing." });
  await api("POST", "/api/terms/publish", { legalReviewConfirmed: true });
});

afterAll(async () => {
  await app.close();
});

async function issuedJob() {
  const soft = await api("POST", "/api/quotes/soft", {
    customer: { name: "Display Cust", phone: "0400111222" },
    deviceType: "phone",
    brand: "Apple",
    model: "iPhone 12",
    fault: "Screen",
    expiresInDays: 7,
  });
  expect(soft.status).toBe(200);
  const jobId = soft.json.id as string;
  const quote = await one(db, `SELECT id FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [jobId]);
  expect(quote).toBeTruthy();
  await db.query(
    `INSERT INTO quote_lines(id, quote_id, kind, description, qty, unit_cents, cost_cents, gst_treatment, position)
     VALUES ($1,$2,'labour',$3,1,$4,0,'inclusive',0)`,
    [id(), str(quote!.id), "Screen labour", 12000],
  );
  await db.query(`UPDATE quotes SET total_cents = 12000, gst_cents = 0 WHERE id = $1`, [str(quote!.id)]);
  const issued = await api("POST", `/api/jobs/${jobId}/quote/issue`, {});
  expect(issued.status).toBe(200);
  return jobId;
}

describe("customer display mode", () => {
  it("creates a short-lived restricted display with quote totals and no wholesale fields", async () => {
    const jobId = await issuedJob();
    const created = await api("POST", `/api/jobs/${jobId}/customer-display`, {});
    expect(created.status).toBe(200);
    expect(created.json.url).toMatch(/\/d\//);
    expect(created.json.ttlSeconds).toBeLessThanOrEqual(15 * 60);
    expect(created.json.qrDataUrl).toMatch(/^data:image\/png/);

    const page = await app.inject({ method: "GET", url: `/d/${created.json.token}` });
    expect(page.statusCode).toBe(200);
    const html = page.body;
    expect(html).toContain("Quote review");
    expect(html).toContain("Screen labour");
    expect(html).toContain("Payment status");
    expect(html).toContain("Terms");
    expect(html).toContain("Customer display only");
    expect(html).toContain("Approve");
    expect(html).not.toMatch(/wholesale|cost_cents|staff UI|inventory/i);
    expect(html).not.toContain("0400111222");
  });

  it("clears the display when staff finishes and rejects the old token", async () => {
    const jobId = await issuedJob();
    const created = await api("POST", `/api/jobs/${jobId}/customer-display`, {});
    const displayToken = created.json.token as string;

    const cleared = await api("POST", `/api/jobs/${jobId}/customer-display/clear`, {});
    expect(cleared.status).toBe(200);
    expect(cleared.json.cleared).toBeGreaterThanOrEqual(1);

    const page = await app.inject({ method: "GET", url: `/d/${displayToken}` });
    expect(page.statusCode).toBe(200);
    expect(page.body).toMatch(/cleared|hand the screen back/i);
  });

  it("opens a new session and clears the previous one for the same job", async () => {
    const jobId = await issuedJob();
    const first = await api("POST", `/api/jobs/${jobId}/customer-display`, {});
    const second = await api("POST", `/api/jobs/${jobId}/customer-display`, {});
    expect(second.status).toBe(200);

    const oldPage = await app.inject({ method: "GET", url: `/d/${first.json.token}` });
    expect(oldPage.body).toMatch(/cleared|hand the screen back/i);

    const newPage = await app.inject({ method: "GET", url: `/d/${second.json.token}` });
    expect(newPage.body).toContain("Quote review");
  });

  it("approves via display signature and closes the session", async () => {
    const prevLegacy = process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
    process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = "1";
    try {

    const jobId = await issuedJob();
    const created = await api("POST", `/api/jobs/${jobId}/customer-display`, {});
    const displayToken = created.json.token as string;
    const tinyPng =
      "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==";

    const signed = await app.inject({
      method: "POST",
      url: `/d/${displayToken}/sign`,
      headers: { "content-type": "application/json" },
      payload: JSON.stringify({ signerName: "Display Cust", imageBase64: tinyPng, decision: "approve" }),
    });
    if (signed.statusCode !== 200) {
      throw new Error(`sign failed ${signed.statusCode}: ${signed.body}`);
    }
    expect(signed.body).toMatch(/Saved|hand this screen back|cleared|done|approved/i);

    const quote = await one(db, `SELECT status FROM quotes WHERE job_id = $1 ORDER BY version DESC LIMIT 1`, [jobId]);
    expect(str(quote?.status)).toBe("approved");

    const sigs = await many(db, `SELECT id FROM signatures WHERE job_id = $1 AND document = 'quote'`, [jobId]);
    expect(sigs.length).toBeGreaterThanOrEqual(1);

    const reopen = await app.inject({ method: "GET", url: `/d/${displayToken}` });
    expect(reopen.body).toMatch(/Saved|cleared|hand/i);
    } finally {
      if (prevLegacy === undefined) delete process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT;
      else process.env.WOS_ALLOW_LEGACY_TERMS_CONSENT = prevLegacy;
    }
  });

  it("does not expose other customers on the display page", async () => {
    const jobA = await issuedJob();
    await api("POST", "/api/quotes/soft", {
      customer: { name: "Secret Other", phone: "0499999999" },
      deviceType: "phone",
      brand: "Samsung",
      model: "S21",
      fault: "Battery",
      expiresInDays: 7,
    });
    const created = await api("POST", `/api/jobs/${jobA}/customer-display`, {});
    const page = await app.inject({ method: "GET", url: `/d/${created.json.token}` });
    expect(page.body).toContain("Display Cust");
    expect(page.body).not.toContain("Secret Other");
    expect(page.body).not.toContain("0499999999");
  });
});
