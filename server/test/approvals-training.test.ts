import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { createEmployee, completePasswordSetup } from "../src/employees-v3.js";
import { actorFromToken } from "../src/commands.js";
import type { Db } from "../src/db.js";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let ownerActor: { id: string; name: string; email: string; role: "owner" };
let techToken: string;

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
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-apr-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner-apr@example.com",
    password: "BenchSecure!2026",
  });
  if (setup.status !== 200) throw new Error(`setup failed ${setup.status}: ${JSON.stringify(setup.json)}`);
  ownerToken = setup.json.token;
  ownerActor = (await actorFromToken(db, ownerToken)) as typeof ownerActor;

  const created = await createEmployee(db, ownerActor, {
    firstName: "Casey",
    lastName: "Counter",
    username: "casey.counter",
    email: "casey-apr@example.com",
    role: "counter",
  });
  await completePasswordSetup(db, created.id, created.temporaryPassword, "permanent-password-99", "4826");
  const login = await api("POST", "/api/auth/login", null, {
    email: "casey-apr@example.com",
    password: "permanent-password-99",
  });
  expect(login.status).toBe(200);
  techToken = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("approvals", () => {
  it("creates, lists, and decides an approval without self-approve", async () => {
    const created = await api("POST", "/api/approvals", techToken, {
      kind: "discount_over_limit",
      recordType: "sale",
      recordId: "sale-demo-1",
      reason: "Customer loyalty 20%",
      impactCents: 4500,
    });
    expect(created.status).toBe(200);
    expect(created.json.id).toBeTruthy();
    expect(created.json.status).toBe("pending");

    const list = await api("GET", "/api/approvals", ownerToken);
    expect(list.status).toBe(200);
    expect(list.json.approvals.some((a: { id: string }) => a.id === created.json.id)).toBe(true);

    const self = await api("POST", `/api/approvals/${created.json.id}/decide`, techToken, {
      decision: "approved",
    });
    expect([403, 409]).toContain(self.status);

    const decided = await api("POST", `/api/approvals/${created.json.id}/decide`, ownerToken, {
      decision: "approved",
    });
    expect(decided.status).toBe(200);
    expect(decided.json.status).toBe("approved");

    const again = await api("POST", `/api/approvals/${created.json.id}/decide`, ownerToken, {
      decision: "denied",
    });
    expect(again.status).toBe(409);
  });
});

describe("training mode", () => {
  it("blocks live payments while training mode is enabled", async () => {
    const on = await api("PUT", "/api/training-mode", ownerToken, { enabled: true });
    expect(on.status).toBe(200);
    expect(on.json.enabled).toBe(true);
    expect(on.json.allowLivePayments).toBe(false);
    expect(on.json.isolatedDb).toBe(true);

    const get = await api("GET", "/api/training-mode", ownerToken);
    expect(get.status).toBe(200);
    expect(get.json.enabled).toBe(true);

    const off = await api("PUT", "/api/training-mode", ownerToken, { enabled: false });
    expect(off.status).toBe(200);
    expect(off.json.enabled).toBe(false);
  });

  it("keeps production customer/job counts unchanged after training workflows", async () => {
    // `db` is the production handle passed into createApp (not the request proxy).
    const { productionCounts } = await import("../src/training-isolation.js");
    const before = await productionCounts(db);

    const on = await api("PUT", "/api/training-mode", ownerToken, { enabled: true });
    expect(on.status).toBe(200);

    const create = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "Training Only Customer", phone: "0499999999" },
      deviceType: "phone",
      brand: "Apple",
      model: "Training Phone",
      fault: "Demo fault",
      intakeMode: "assessment",
    });
    expect(create.status).toBe(200);

    const afterTraining = await productionCounts(db);
    expect(afterTraining.customers).toBe(before.customers);
    expect(afterTraining.jobs).toBe(before.jobs);

    const off = await api("PUT", "/api/training-mode", ownerToken, { enabled: false });
    expect(off.status).toBe(200);

    const afterOff = await productionCounts(db);
    expect(afterOff.customers).toBe(before.customers);
    expect(afterOff.jobs).toBe(before.jobs);
  });

  it("blocks manual payment and SMS while training is on", async () => {
    const on = await api("PUT", "/api/training-mode", ownerToken, { enabled: true });
    expect(on.status).toBe(200);

    const { enterTrainingRequestContext, isolationForDb } = await import("../src/training-isolation.js");
    const { assertNotTrainingBlocked } = await import("../src/training-mode.js");
    enterTrainingRequestContext(ownerActor.id, isolationForDb(db));
    await expect(assertNotTrainingBlocked(db, "payment")).rejects.toMatchObject({ status: 409 });
    await expect(assertNotTrainingBlocked(db, "sms")).rejects.toMatchObject({ status: 409 });

    await api("PUT", "/api/training-mode", ownerToken, { enabled: false });
    enterTrainingRequestContext(null);
  });

  it("keeps other employees on production when one employee enables training", async () => {
    const on = await api("PUT", "/api/training-mode", ownerToken, { enabled: true });
    expect(on.status).toBe(200);

    const techView = await api("GET", "/api/training-mode", techToken);
    expect(techView.status).toBe(200);
    expect(techView.json.enabled).toBe(false);
    expect(techView.json.isolatedDb).toBe(false);

    const ownerView = await api("GET", "/api/training-mode", ownerToken);
    expect(ownerView.status).toBe(200);
    expect(ownerView.json.enabled).toBe(true);
    expect(ownerView.json.isolatedDb).toBe(true);

    await api("PUT", "/api/training-mode", ownerToken, { enabled: false });
  });
});

describe("storage locations api", () => {
  it("lists seeded locations", async () => {
    const res = await api("GET", "/api/storage-locations", ownerToken);
    expect(res.status).toBe(200);
    expect(res.json.locations.length).toBeGreaterThan(0);
  });
});
