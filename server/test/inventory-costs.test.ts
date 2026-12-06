import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { createEmployee, completePasswordSetup } from "../src/employees-v3.js";
import { actorFromToken } from "../src/commands.js";
import { canViewInventoryCosts, redactInventoryCosts } from "../src/inventory-costs.js";
import type { Db } from "../src/db.js";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let adminToken: string;
let techToken: string;
let counterToken: string;
let ownerActor: { id: string; name: string; email: string; role: "owner" };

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
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-inv-cost-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner-costs@example.com",
    password: "BenchSecure!2026",
  });
  if (setup.status !== 200) throw new Error(`setup failed ${setup.status}: ${JSON.stringify(setup.json)}`);
  ownerToken = setup.json.token;
  ownerActor = (await actorFromToken(db, ownerToken)) as typeof ownerActor;

  const tech = await createEmployee(db, ownerActor, {
    firstName: "Tess",
    lastName: "Tech",
    username: "tess.tech",
    email: "tess-tech@example.com",
    role: "technician",
  });
  await completePasswordSetup(db, tech.id, tech.temporaryPassword, "permanent-password-99", "4826");
  const techLogin = await api("POST", "/api/auth/login", null, {
    email: "tess-tech@example.com",
    password: "permanent-password-99",
  });
  expect(techLogin.status).toBe(200);
  techToken = techLogin.json.token;

  const counter = await createEmployee(db, ownerActor, {
    firstName: "Chris",
    lastName: "Counter",
    username: "chris.counter",
    email: "chris-counter@example.com",
    role: "counter",
  });
  await completePasswordSetup(db, counter.id, counter.temporaryPassword, "permanent-password-99", "5937");
  const counterLogin = await api("POST", "/api/auth/login", null, {
    email: "chris-counter@example.com",
    password: "permanent-password-99",
  });
  expect(counterLogin.status).toBe(200);
  counterToken = counterLogin.json.token;

  const admin = await createEmployee(db, ownerActor, {
    firstName: "Ada",
    lastName: "Admin",
    username: "ada.admin",
    email: "ada-admin@example.com",
    role: "admin",
  });
  await completePasswordSetup(db, admin.id, admin.temporaryPassword, "permanent-password-99", "6842");
  const adminLogin = await api("POST", "/api/auth/login", null, {
    email: "ada-admin@example.com",
    password: "permanent-password-99",
  });
  expect(adminLogin.status).toBe(200);
  adminToken = adminLogin.json.token;

  const part = await api("POST", "/api/parts", ownerToken, {
    sku: "COST-OLED",
    barcode: "COST-OLED",
    name: "Cost-sensitive OLED",
    models: "iPhone 14",
    costCents: 15000,
    partMarkupBps: 2500,
    bin: "C1",
    reorderPoint: 1,
  });
  expect(part.status).toBe(200);
  expect(part.json.costCents).toBe(15000);
});

afterAll(async () => {
  await app.close();
});

describe("inventory cost redaction", () => {
  it("helper keeps costs for owner/admin and strips them for technician/counter", () => {
    const row = {
      id: "p1",
      sellCents: 18750,
      costCents: 15000,
      partMarkupBps: 2500,
      tiedUpCents: 30000,
      contributionCents: 3750,
    };
    expect(canViewInventoryCosts({ role: "owner" })).toBe(true);
    expect(canViewInventoryCosts({ role: "admin" })).toBe(true);
    expect(canViewInventoryCosts({ role: "technician" })).toBe(false);
    expect(canViewInventoryCosts({ role: "counter" })).toBe(false);

    expect(redactInventoryCosts({ role: "owner" }, row).costCents).toBe(15000);
    expect(redactInventoryCosts({ role: "admin" }, row).costCents).toBe(15000);
    expect(redactInventoryCosts({ role: "technician" }, row).costCents).toBeUndefined();
    expect(redactInventoryCosts({ role: "counter" }, row)).not.toHaveProperty("costCents");
    expect(redactInventoryCosts({ role: "counter" }, row)).not.toHaveProperty("partMarkupBps");
    expect(redactInventoryCosts({ role: "counter" }, row)).not.toHaveProperty("tiedUpCents");
    expect(redactInventoryCosts({ role: "technician" }, row).sellCents).toBe(18750);
  });

  it("GET /api/parts hides costCents from technician/counter but not owner/admin", async () => {
    const owner = await api("GET", "/api/parts?q=COST-OLED", ownerToken);
    expect(owner.status).toBe(200);
    const ownerPart = owner.json.parts.find((p: { sku: string }) => p.sku === "COST-OLED");
    expect(ownerPart).toBeTruthy();
    expect(ownerPart.costCents).toBe(15000);
    expect(ownerPart.cost_cents).toBe(15000);

    const admin = await api("GET", "/api/parts?q=COST-OLED", adminToken);
    expect(admin.status).toBe(200);
    const adminPart = admin.json.parts.find((p: { sku: string }) => p.sku === "COST-OLED");
    expect(adminPart.costCents).toBe(15000);

    const tech = await api("GET", "/api/parts?q=COST-OLED", techToken);
    expect(tech.status).toBe(200);
    const techPart = tech.json.parts.find((p: { sku: string }) => p.sku === "COST-OLED");
    expect(techPart).toBeTruthy();
    expect(techPart.sellCents).toBeGreaterThan(0);
    expect(techPart).not.toHaveProperty("costCents");
    expect(techPart).not.toHaveProperty("cost_cents");

    const counter = await api("GET", "/api/parts?q=COST-OLED", counterToken);
    expect(counter.status).toBe(200);
    const counterPart = counter.json.parts.find((p: { sku: string }) => p.sku === "COST-OLED");
    expect(counterPart).toBeTruthy();
    expect(counterPart).not.toHaveProperty("costCents");
    expect(counterPart).not.toHaveProperty("cost_cents");
  });

  it("GET /api/inventory hides cost and markup from technician", async () => {
    const owner = await api("GET", "/api/inventory?q=COST-OLED", ownerToken);
    expect(owner.status).toBe(200);
    const ownerPart = owner.json.parts.find((p: { sku: string }) => p.sku === "COST-OLED");
    expect(ownerPart.costCents).toBe(15000);
    expect(ownerPart.partMarkupBps).toBe(2500);

    const tech = await api("GET", "/api/inventory?q=COST-OLED", techToken);
    expect(tech.status).toBe(200);
    const techPart = tech.json.parts.find((p: { sku: string }) => p.sku === "COST-OLED");
    expect(techPart).toBeTruthy();
    expect(techPart.sellCents).toBeGreaterThan(0);
    expect(techPart).not.toHaveProperty("costCents");
    expect(techPart).not.toHaveProperty("partMarkupBps");
  });
});
