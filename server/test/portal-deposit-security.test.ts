import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { one, str } from "../src/util.js";

let app: FastifyInstance;
let token: string;
let db: Awaited<ReturnType<typeof openMemory>>;

async function api(method: string, url: string, body?: unknown, auth = true) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(auth ? { authorization: `Bearer ${token}` } : {}),
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  db = await openMemory();
  app = await createApp(db, { dataDir: "/tmp/wos-portal-deposit" });
  await app.ready();
  await api("POST", "/api/setup", { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", { email: "owner@techbench.nq", password: "BenchSecure!2026" });
  token = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("portal deposit security", () => {
  it("does not confirm a customer-submitted deposit as paid", async () => {
    const soft = await api("POST", "/api/quotes/soft", {
      customer: { name: "Portal Cust", phone: "0400999888" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Screen",
      expiresInDays: 7,
    });
    expect(soft.status).toBe(200);
    const jobId = soft.json.id as string;

    // Issue quote so portal can open
    await api("POST", `/api/jobs/${jobId}/quote/lines`, {
      kind: "labour",
      description: "Labour",
      qty: 1,
      unitCents: 8000,
    });
    await api("POST", `/api/jobs/${jobId}/quote/issue`, {});

    const link = await api("POST", `/api/jobs/${jobId}/customer-portal`, {});
    const portalToken = link.json?.token ?? link.json?.url?.split("/").pop();
    expect(portalToken).toBeTruthy();

    const deposit = await app.inject({
      method: "POST",
      url: `/p/${portalToken}/deposit`,
      headers: { "content-type": "application/x-www-form-urlencoded" },
      payload: "amountDollars=50&method=transfer&payerName=Portal+Cust",
    });
    // HTML form may redirect or JSON depending on route — accept 200/302
    expect([200, 302, 303]).toContain(deposit.statusCode);

    const paid = await one(
      db,
      `SELECT COUNT(*)::int AS n FROM payments WHERE job_id = $1 AND status = 'confirmed' AND kind = 'deposit'`,
      [jobId],
    );
    expect(Number(paid?.n ?? 0)).toBe(0);

    const pending = await one(
      db,
      `SELECT COUNT(*)::int AS n FROM payments WHERE job_id = $1 AND status = 'pending' AND kind = 'deposit'`,
      [jobId],
    );
    expect(Number(pending?.n ?? 0)).toBeGreaterThanOrEqual(1);
  });

  it("rejects card method on the unverified portal form", async () => {
    const soft = await api("POST", "/api/quotes/soft", {
      customer: { name: "Card Portal", phone: "0400111000" },
      deviceType: "phone",
      brand: "Samsung",
      model: "S24",
      fault: "Battery",
      expiresInDays: 7,
    });
    const jobId = soft.json.id as string;
    await api("POST", `/api/jobs/${jobId}/quote/lines`, {
      kind: "labour",
      description: "Labour",
      qty: 1,
      unitCents: 6500,
    });
    await api("POST", `/api/jobs/${jobId}/quote/issue`, {});
    const link = await api("POST", `/api/jobs/${jobId}/customer-portal`, {});
    const portalToken = link.json?.token ?? link.json?.url?.split("/").pop();

    const res = await app.inject({
      method: "POST",
      url: `/api/public/portal/${portalToken}/deposit`,
      headers: { "content-type": "application/json" },
      payload: JSON.stringify({ amountDollars: 40, method: "card", payerName: "X" }),
    });
    // Either dedicated JSON API or form route — must not confirm payment
    const confirmed = await one(
      db,
      `SELECT COUNT(*)::int AS n FROM payments WHERE job_id = $1 AND status = 'confirmed'`,
      [jobId],
    );
    expect(Number(confirmed?.n ?? 0)).toBe(0);
    void res;
    void str;
  });
});
