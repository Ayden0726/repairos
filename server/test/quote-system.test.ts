import { afterAll, beforeAll, describe, expect, it } from "vitest";
import type { FastifyInstance } from "fastify";
import { createApp } from "../src/create-app.js";
import { openMemory } from "../src/db.js";
import { computeQuotePreview } from "../src/quote-system.js";
import { DEFAULT_PRICING } from "../src/util.js";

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
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  app = await createApp(await openMemory(), { dataDir: "/tmp/wos-quote-system" });
  await app.ready();
  await api("POST", "/api/setup", { name: "Owner", email: "owner@techbench.nq", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", { email: "owner@techbench.nq", password: "BenchSecure!2026" });
  token = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("quote pricing engine", () => {
  it("applies 10% markup: $180 cost → $198 sell + $80 labour = $278", () => {
    const preview = computeQuotePreview(
      { partCostCents: 18000, partMarkupBps: 1000, labourCents: 8000 },
      { ...DEFAULT_PRICING, defaultMarkupBps: 1000 },
    );
    expect(preview.partSellCents).toBe(19800);
    expect(preview.labourCents).toBe(8000);
    expect(preview.totalCents).toBe(27800);
    expect(preview.balanceCents).toBe(27800);
  });

  it("credits diagnostic fee against balance", () => {
    const preview = computeQuotePreview(
      {
        partCostCents: 18000,
        partMarkupBps: 1000,
        labourCents: 8000,
        diagnosticCreditCents: 5000,
      },
      { ...DEFAULT_PRICING, defaultMarkupBps: 1000 },
    );
    expect(preview.totalCents).toBe(27800);
    expect(preview.balanceCents).toBe(22800);
  });

  it("does not re-apply markup when sell price is already set", () => {
    const preview = computeQuotePreview(
      { partCostCents: 18000, partSellCents: 19800, partMarkupBps: 5000, labourCents: 8000 },
      DEFAULT_PRICING,
    );
    expect(preview.partSellCents).toBe(19800);
    expect(preview.totalCents).toBe(27800);
  });
});

describe("repair catalogue APIs", () => {
  it("ships default repair services and part qualities", async () => {
    const catalogue = await api("GET", "/api/repair-catalogue");
    expect(catalogue.status).toBe(200);
    expect(catalogue.json.services.length).toBeGreaterThanOrEqual(10);
    expect(catalogue.json.qualities.some((q: { name: string }) => q.name === "Soft OLED")).toBe(true);
    expect(catalogue.json.defaultMarkupBps).toBe(1000);

    const screen = catalogue.json.services.find((s: { name: string }) => s.name === "Screen replacement");
    expect(screen.labourCents).toBe(8000);
  });

  it("saves labour overrides and uses them in quick quote", async () => {
    const catalogue = await api("GET", "/api/repair-catalogue");
    const screen = catalogue.json.services.find((s: { name: string }) => s.name === "Screen replacement");
    expect(screen).toBeTruthy();

    const saved = await api("PUT", "/api/repair-catalogue/labour-overrides", {
      serviceId: screen.id,
      brand: "Apple",
      model: "iPhone 15 Pro",
      labourCents: 9000,
    });
    expect(saved.status).toBe(200);
    expect(saved.json.labourOverrides.some((o: { labourCents: number }) => o.labourCents === 9000)).toBe(true);

    const soft = catalogue.json.qualities.find((q: { name: string }) => q.name === "Soft OLED");
    const quick = await api("POST", "/api/quotes/quick", {
      deviceCategory: "phone",
      brand: "Apple",
      model: "iPhone 15 Pro",
      serviceId: screen.id,
      qualityId: soft?.id,
    });
    expect(quick.status).toBe(200);
    expect(quick.json.pricing.labourCents).toBe(9000);
    expect(quick.json.labourRule).toMatch(/override/i);
    expect(quick.json.serviceName).toBe("Screen replacement");
  });

  it("preview endpoint mirrors engine math", async () => {
    const preview = await api("POST", "/api/quotes/preview", {
      partCostCents: 18000,
      partMarkupBps: 1000,
      labourCents: 8000,
      diagnosticCreditCents: 5000,
    });
    expect(preview.status).toBe(200);
    expect(preview.json.partSellCents).toBe(19800);
    expect(preview.json.totalCents).toBe(27800);
    expect(preview.json.balanceCents).toBe(22800);
  });

  it("quote stats and public catalogue omit internal costs", async () => {
    const stats = await api("GET", "/api/quotes/stats");
    expect(stats.status).toBe(200);
    expect(stats.json).toHaveProperty("draft");
    expect(stats.json).toHaveProperty("acceptanceRate");

    const pub = await app.inject({ method: "GET", url: "/api/public/repair-catalogue" });
    expect(pub.statusCode).toBe(200);
    const body = JSON.parse(pub.body);
    expect(body.services.length).toBeGreaterThan(0);
    expect(JSON.stringify(body)).not.toMatch(/costCents|supplier|markup/i);
  });

  it("soft quote appears on deck and can be duplicated", async () => {
    const created = await api("POST", "/api/quotes/soft", {
      customer: { name: "Desk Test", phone: "0400111222" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 14",
      fault: "Screen cracked",
      expiresInDays: 14,
    });
    expect(created.status).toBe(200);
    expect(created.json.quoteId).toBeTruthy();

    const deck = await api("GET", "/api/quotes?status=draft");
    expect(deck.status).toBe(200);
    expect(deck.json.quotes.some((q: { jobId: string }) => q.jobId === created.json.id)).toBe(true);
    const row = deck.json.quotes.find((q: { jobId: string }) => q.jobId === created.json.id);
    expect(row.fault).toMatch(/Screen/i);
    expect(row.createdAt).toBeTruthy();

    const dup = await api("POST", `/api/quotes/${created.json.id}/duplicate`, {});
    expect(dup.status).toBe(200);
    expect(dup.json.id).not.toBe(created.json.id);
    expect(dup.json.quoteId).toBeTruthy();
  });

  it("refuses template apply once a quote is issued (pricing locked)", async () => {
    const soft = await api("POST", "/api/quotes/soft", {
      customer: { name: "Locked Pricing", phone: "0400999888" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 13",
      fault: "Screen cracked",
    });
    expect(soft.status).toBe(200);
    const jobId = soft.json.id as string;

    const catalogue = await api("GET", "/api/repair-catalogue");
    const screen = catalogue.json.services.find((s: { name: string }) => s.name === "Screen replacement");
    const seeded = await api("POST", `/api/jobs/${jobId}/quote/options/seed`, {
      serviceId: screen.id,
      brand: "Apple",
      model: "iPhone 13",
    });
    expect(seeded.status).toBe(200);
    const pick = seeded.json.options[0];
    const selected = await api("POST", `/api/quote-options/${pick.id}/select`, {});
    expect(selected.status).toBe(200);

    const issued = await api("POST", `/api/jobs/${jobId}/quote/issue`, {});
    expect(issued.status).toBe(200);

    const templates = await api("GET", "/api/quote-templates");
    expect(templates.status).toBe(200);
    const tpl = templates.json.templates[0];
    expect(tpl?.id).toBeTruthy();

    const blocked = await api("POST", `/api/jobs/${jobId}/quote-template`, { templateId: tpl.id });
    expect(blocked.status).toBe(409);
    const detail = JSON.stringify(blocked.json ?? {});
    expect(detail).toMatch(/revised draft|approved|issued/i);
  });
});
