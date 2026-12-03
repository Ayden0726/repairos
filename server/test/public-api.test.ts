import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import type { Db } from "../src/db.js";

let app: FastifyInstance;
let db: Db;
let ownerToken: string;
let integrationToken: string;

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
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-pub-${Date.now()}`) });
  await app.ready();
  const setup = await api("POST", "/api/setup", null, {
    name: "Pub Owner",
    email: "pub-owner@example.com",
    password: "BenchSecure!2026",
  });
  ownerToken = setup.json.token;
  const rotated = await api("PUT", "/api/website-integration", ownerToken, {
    enabled: true,
    publishEstimates: true,
    publishContact: true,
    publishRefurbListings: true,
    rotateToken: true,
  });
  expect(rotated.status).toBe(200);
  integrationToken = rotated.json.plainToken;
  expect(integrationToken).toBeTruthy();
});

afterAll(async () => {
  await app.close();
});

describe("public website API", () => {
  it("rejects missing token", async () => {
    const res = await api("POST", "/api/public/estimates/repair", null, {
      brand: "Apple",
      model: "iPhone 15",
      service: "Screen",
    });
    expect(res.status).toBe(401);
  });

  it("returns a preliminary repair estimate", async () => {
    const res = await api("POST", "/api/public/estimates/repair", integrationToken, {
      brand: "Apple",
      model: "iPhone 15",
      service: "Screen replacement",
    });
    expect(res.status).toBe(200);
    expect(res.json.kind).toBe("preliminary_estimate");
    expect(res.json.currency).toBe("AUD");
    expect(res.json.totalCents).toBeGreaterThan(0);
    expect(res.json.disclaimer).toMatch(/Preliminary/i);
  });

  it("accepts a contact enquiry", async () => {
    const res = await api("POST", "/api/public/contact", integrationToken, {
      name: "Sam Customer",
      phone: "0400000000",
      message: "Do you repair Pixel screens?",
    });
    expect(res.status).toBe(200);
    expect(res.json.ok).toBe(true);
  });
});
