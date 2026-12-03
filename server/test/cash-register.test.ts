import os from "node:os";
import path from "node:path";
import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import type { Db } from "../src/db.js";

let app: FastifyInstance;
let db: Db;
let token: string;

async function api(method: string, url: string, body?: unknown) {
  const response = await app.inject({
    method: method as "GET",
    url,
    headers: {
      ...(body ? { "content-type": "application/json" } : {}),
      authorization: `Bearer ${token}`,
    },
    payload: body === undefined ? undefined : JSON.stringify(body),
  });
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  db = await openMemory();
  app = await createApp(db, { dataDir: path.join(os.tmpdir(), `wos-cash-${Date.now()}`) });
  await app.ready();
  const setup = await app.inject({
    method: "POST",
    url: "/api/setup",
    headers: { "content-type": "application/json" },
    payload: JSON.stringify({
      name: "Cash Owner",
      email: "cash-owner@example.com",
      password: "BenchSecure!2026",
    }),
  });
  token = JSON.parse(setup.body).token;
});

afterAll(async () => {
  await app.close();
});

describe("cash register", () => {
  it("opens, moves, and closes with variance", async () => {
    const open = await api("POST", "/api/cash-register/open", { openingFloatCents: 20000, notes: "Morning float" });
    expect(open.status).toBe(200);
    expect(open.json.status).toBe("open");
    expect(open.json.openingFloatCents).toBe(20000);

    const sale = await api("POST", "/api/cash-register/move", { kind: "sale", amountCents: 5500, reason: "Cash sale" });
    expect(sale.status).toBe(200);

    const remove = await api("POST", "/api/cash-register/move", {
      kind: "remove",
      amountCents: 1000,
      reason: "Bank drop",
    });
    expect(remove.status).toBe(200);

    // Expected = 20000 + 5500 - 1000 = 24500; count 24400 → variance -100
    const close = await api("POST", "/api/cash-register/close", { countedCents: 24400, notes: "EOD" });
    expect(close.status).toBe(200);
    expect(close.json.status).toBe("closed");
    expect(close.json.expectedCents).toBe(24500);
    expect(close.json.countedCents).toBe(24400);
    expect(close.json.varianceCents).toBe(-100);

    const session = await api("GET", "/api/cash-register/session");
    expect(session.status).toBe(200);
    expect(session.json.session).toBeNull();
  });
});
