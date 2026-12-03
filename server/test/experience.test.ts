import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { isQuietHoursActive } from "../src/experience.js";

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
  app = await createApp(await openMemory(), { dataDir: "/tmp/wos-experience" });
  await app.ready();
  await api("POST", "/api/setup", { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", { email: "owner@techbench.nq", password: "BenchSecure!2026" });
  token = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("quiet hours helper", () => {
  it("handles overnight windows", () => {
    const quiet = { enabled: true, start: "18:00", end: "08:00" };
    expect(isQuietHoursActive(new Date("2026-11-28T19:00:00"), quiet)).toBe(true);
    expect(isQuietHoursActive(new Date("2026-11-28T07:00:00"), quiet)).toBe(true);
    expect(isQuietHoursActive(new Date("2026-11-28T12:00:00"), quiet)).toBe(false);
  });

  it("handles same-day windows", () => {
    const quiet = { enabled: true, start: "12:00", end: "14:00" };
    expect(isQuietHoursActive(new Date("2026-11-28T13:00:00"), quiet)).toBe(true);
    expect(isQuietHoursActive(new Date("2026-11-28T15:00:00"), quiet)).toBe(false);
  });
});

describe("experience features", () => {
  it("fault chips, deposit, wait page, quiet hours, and brief", async () => {
    const chips = await api("PUT", "/api/fault-chips", {
      chips: ["Screen", "Battery", "Charge port", "Camera"],
    });
    expect(chips.status).toBe(200);
    expect(chips.json.chips).toContain("Screen");

    const customer = await api("POST", "/api/customers", {
      name: "Casey",
      phone: "0400111000",
    });
    expect(customer.status).toBe(200);

    const job = await api("POST", "/api/jobs", {
      customerId: customer.json.id,
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Screen",
      intakeMode: "assessment",
    });
    expect(job.status).toBe(200);

    const deposit = await api("POST", `/api/jobs/${job.json.id}/deposit`, {
      amountCents: 5000,
      method: "cash",
    });
    expect(deposit.status).toBe(200);
    expect(deposit.json.amountCents).toBe(5000);

    const wait = await app.inject({ method: "GET", url: `/w/${encodeURIComponent(job.json.number)}` });
    expect(wait.statusCode).toBe(200);
    expect(wait.body).toContain(job.json.number);
    expect(wait.body).not.toMatch(/\$|price|A\$/i);

    const quiet = await api("PUT", "/api/board/quiet-hours", {
      enabled: true,
      start: "00:00",
      end: "23:59",
      message: "Closed for the night",
    });
    expect(quiet.status).toBe(200);
    expect(quiet.json.enabled).toBe(true);

    const brief = await api("GET", "/api/experience/brief");
    expect(brief.status).toBe(200);
    expect(brief.json.tip).toBeTruthy();

    const agenda = await api("GET", "/api/agenda");
    expect(agenda.status).toBe(200);
    expect(agenda.json.day).toBeTruthy();

    const tech = await api("GET", "/api/tech-board");
    expect(tech.status).toBe(200);
    expect(Array.isArray(tech.json.techs)).toBe(true);

    const accounting = await api("GET", "/api/reports/accounting");
    expect(accounting.status).toBe(200);
    expect(accounting.json.csv).toContain("date,kind,method");
  });
});
