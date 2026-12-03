import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { DEFAULT_RETENTION } from "../src/privacy-retention.js";

let app: FastifyInstance;
let ownerToken: string;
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
  const db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-ret-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Alex Owner",
    email: "owner-ret@example.com",
    password: "BenchSecure!2026",
  });
  expect(setup.status).toBe(200);
  ownerToken = setup.json.token;

  const created = await api("POST", "/api/users", ownerToken, {
    name: "Taylor Tech",
    email: "tech-ret@example.com",
    password: "bench-password-99",
    role: "technician",
  });
  expect(created.status).toBe(200);
  const login = await api("POST", "/api/auth/login", null, {
    email: "tech-ret@example.com",
    password: "bench-password-99",
  });
  expect(login.status).toBe(200);
  techToken = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("privacy retention policy", () => {
  it("returns defaults on GET and preserves required-record note", async () => {
    const get = await api("GET", "/api/privacy/retention", ownerToken);
    expect(get.status).toBe(200);
    expect(get.json.customerInactiveYears).toBe(DEFAULT_RETENTION.customerInactiveYears);
    expect(get.json.note).toMatch(/financial|warranty|audit/i);
  });

  it("allows owner PUT and rejects technician edit", async () => {
    const put = await api("PUT", "/api/privacy/retention", ownerToken, {
      customerInactiveYears: 10,
      devicePhotosDaysAfterHandover: 180,
      removeDevicePasscodesDaysAfterHandover: 7,
      softDeleteCustomers: false,
    });
    expect(put.status).toBe(200);
    expect(put.json.customerInactiveYears).toBe(10);
    expect(put.json.softDeleteCustomers).toBe(false);

    const again = await api("GET", "/api/privacy/retention", ownerToken);
    expect(again.json.devicePhotosDaysAfterHandover).toBe(180);

    const denied = await api("PUT", "/api/privacy/retention", techToken, { customerInactiveYears: 5 });
    expect(denied.status).toBe(403);
  });
});