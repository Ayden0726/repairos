import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";

let app: FastifyInstance;
let ownerToken: string;
let techToken: string;

async function api(method: string, url: string, token: string, body?: unknown) {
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
  app = await createApp(await openMemory(), { dataDir: "/tmp/wos-pickup-desk" });
  await app.ready();
  await api("POST", "/api/setup", "", { name: "Owner", email: "owner@pickup.desk", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", "", { email: "owner@pickup.desk", password: "BenchSecure!2026" });
  ownerToken = login.json.token;

  const tech = await api("POST", "/api/users", ownerToken, {
    name: "Tech",
    email: "tech@pickup.desk",
    password: "tech-password",
    role: "technician",
  });
  expect(tech.status).toBe(200);
  const techLogin = await api("POST", "/api/auth/login", "", { email: "tech@pickup.desk", password: "tech-password" });
  techToken = techLogin.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("pickup desk lookup", () => {
  it("gates roles, resolves tickets, and blocks handover until ready", async () => {
    const denied = await api("GET", "/api/pickup-desk?q=1", techToken);
    expect(denied.status).toBe(403);

    const missing = await api("GET", "/api/pickup-desk?q=ZZZ-NOT-FOUND", ownerToken);
    expect(missing.status).toBe(404);

    const ticket = await api("POST", "/api/jobs", ownerToken, {
      customer: { name: "Pat Pickup", phone: "0411222333" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 12",
      fault: "Battery",
      intakeMode: "repair",
    });
    expect(ticket.status).toBe(200);

    const notReady = await api("GET", `/api/pickup-desk?q=${ticket.json.number}`, ownerToken);
    expect(notReady.status).toBe(200);
    expect(notReady.json.canHandover).toBe(false);
    expect(notReady.json.blockers.some((b: string) => b.includes("ready_for_pickup"))).toBe(true);

    const handoverBlock = await api("POST", `/api/jobs/${ticket.json.id}/handover`, ownerToken, {
      collectorName: "Pat Pickup",
      balanceAcknowledged: true,
    });
    expect(handoverBlock.status).toBe(409);
  });
});