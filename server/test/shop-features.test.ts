import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";

let app: FastifyInstance;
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
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null, raw: response.body };
}

beforeAll(async () => {
  app = await createApp(await openMemory(), { dataDir: "/tmp/wos-features" });
  await app.ready();
  await api("POST", "/api/setup", { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", { email: "owner@techbench.nq", password: "BenchSecure!2026" });
  token = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("shop features", () => {
  it("walk-ins, board, inbox, trade-ins, cash-up", async () => {
    const walk = await api("POST", "/api/walk-ins", { name: "Sam", phone: "0400111222", device: "iPhone 14" });
    expect(walk.status).toBe(200);
    expect(walk.json.id).toBeTruthy();

    const board = await api("GET", "/api/board");
    expect(board.status).toBe(200);

    const html = await app.inject({ method: "GET", url: "/board" });
    expect(html.statusCode).toBe(200);
    expect(html.body).toMatch(/WB-[A-Z0-9]{4}/);
    expect(html.body).toContain("Pair this waiting board");
    const codeMatch = html.body.match(/WB-[A-Z0-9]{4}/);
    expect(codeMatch?.[0]).toBeTruthy();
    const setCookie = html.headers["set-cookie"];
    const cookie = Array.isArray(setCookie) ? setCookie[0] : setCookie;
    expect(cookie).toContain("wos_board=");

    const pair = await api("POST", "/api/board/pair", { code: codeMatch![0], name: "Front TV" });
    expect(pair.status).toBe(200);
    expect(pair.json.paired).toBe(true);

    const pairedHtml = await app.inject({
      method: "GET",
      url: "/board",
      headers: { cookie: String(cookie).split(";")[0] },
    });
    expect(pairedHtml.statusCode).toBe(200);
    expect(pairedHtml.body).toContain("Ready for pickup");
    expect(pairedHtml.body).toContain("wait times");

    const roles = await api("GET", "/api/roles");
    expect(roles.status).toBe(200);
    expect(roles.json.roles.some((r: { role: string }) => r.role === "counter")).toBe(true);

    const quotes = await api("GET", "/api/quotes?status=all");
    expect(quotes.status).toBe(200);
    expect(Array.isArray(quotes.json.quotes)).toBe(true);

    const inbox = await api("GET", "/api/inbox");
    expect(inbox.json.walkInCount).toBeGreaterThanOrEqual(1);

    const notes = await api("GET", "/api/notifications");
    expect(notes.json.notifications.length).toBeGreaterThanOrEqual(1);
    expect(notes.json.notifications[0].read).toBe(false);

    const marked = await api("POST", "/api/notifications/read-all", {});
    expect(marked.status).toBe(200);
    expect(marked.json.ok).toBe(true);

    const notesAfter = await api("GET", "/api/notifications");
    expect(notesAfter.json.notifications.every((n: { read: boolean }) => n.read === true)).toBe(true);

    const trade = await api("POST", "/api/trade-ins", {
      customerName: "Alex",
      model: "iPhone 12",
      grade: "B",
      payoutCents: 15000,
    });
    expect(trade.status).toBe(200);

    const cash = await api("GET", "/api/reports/cash-up");
    expect(cash.status).toBe(200);
    expect(cash.json.day).toBeTruthy();

    const dead = await api("GET", "/api/reports/dead-stock");
    expect(dead.status).toBe(200);

    const convert = await api("POST", `/api/walk-ins/${walk.json.id}/convert`, {});
    expect(convert.status).toBe(200);
    expect(convert.json.number).toBeTruthy();

    const eta = await api("PUT", `/api/jobs/${convert.json.id}/parts-eta`, { eta: "Fri", note: "OLED ordered" });
    expect(eta.status).toBe(200);

    const next = await api("GET", "/api/whos-next");
    expect(next.status).toBe(200);

    const lookup = await api("POST", "/api/intake/lookup", { raw: "iPhone 13" });
    expect(lookup.status).toBe(200);
    expect(lookup.json.brand).toBe("Apple");

    const knowledge = await api("GET", "/api/models/knowledge?model=iPhone%2013");
    expect(knowledge.status).toBe(200);
    expect(knowledge.json.knowledge?.body).toBeTruthy();

    const status = await api("POST", `/api/jobs/${convert.json.id}/status-link`, {});
    expect(status.status).toBe(200);
    expect(status.json.url).toContain("/s/");

    const health = await api("GET", "/api/health/detail");
    expect(health.status).toBe(200);
    expect(health.json.squareMode).toBeTruthy();

    const shift = await api("GET", "/api/shift/open");
    expect(shift.status).toBe(200);
    expect(shift.json.steps.length).toBeGreaterThan(0);
  });
});
