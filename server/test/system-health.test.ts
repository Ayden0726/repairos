import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";

let app: FastifyInstance;
let token: string;

async function api(method: string, url: string, body?: unknown, auth?: string) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      ...(auth ? { authorization: `Bearer ${auth}` } : {}),
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  const db = await openMemory();
  app = await createApp(db, { dataDir: "/tmp/wos-system-health" });
  await app.ready();
  const setup = await api("POST", "/api/setup", {
    name: "Owner",
    email: "owner@techbench.nq",
    password: "BenchSecure!2026",
    shopName: "Health Test Shop",
  });
  expect(setup.status).toBe(200);
  token = setup.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("system health API", () => {
  it("exposes database and version on public /health", async () => {
    const health = await api("GET", "/health");
    expect(health.status).toBe(200);
    expect(health.json.databaseOk).toBe(true);
    expect(health.json.version).toBe("3.0.0");
    expect(health.json.service).toBe("workshop-os");
  });

  it("rejects insecure owner passwords during setup", async () => {
    const db2 = await openMemory();
    const app2 = await createApp(db2, { dataDir: "/tmp/wos-system-health-weak" });
    await app2.ready();
    const weak = await app2.inject({
      method: "POST",
      url: "/api/setup",
      headers: { "content-type": "application/json" },
      payload: JSON.stringify({ name: "X", email: "weak@x.com", password: "password1234" }),
    });
    expect(weak.statusCode).toBe(400);
    await app2.close();
  });

  it("returns detailed health without secrets", async () => {
    const detail = await api("GET", "/api/health/detail", undefined, token);
    expect(detail.status).toBe(200);
    expect(detail.json.database.ok).toBe(true);
    expect(detail.json.version.version).toBeTruthy();
    expect(detail.json.integrations.sms.summary).toBeTruthy();
    expect(detail.json.integrations.email.summary).toBeTruthy();
    expect(detail.json.integrations.website.summary).toBeTruthy();
    expect(detail.json.overallStatus).toMatch(/healthy|attention|critical/);
    expect(detail.json.squareMode).toBeTruthy();
    expect(detail.json.secrets).toBeUndefined();
  });

  it("exports sanitised diagnostics for owner", async () => {
    const exp = await api("GET", "/api/health/export", undefined, token);
    expect(exp.status).toBe(200);
    expect(exp.json.secretsRedacted).toBe(true);
    expect(exp.json.health.version.version).toBeTruthy();
    expect(exp.json.counts.users).toBeGreaterThanOrEqual(1);
  });

  it("requires auth for health detail", async () => {
    const res = await api("GET", "/api/health/detail");
    expect(res.status).toBe(401);
  });
});