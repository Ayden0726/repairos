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
  return { status: response.statusCode, json: response.body ? JSON.parse(response.body) : null };
}

beforeAll(async () => {
  app = await createApp(await openMemory(), { dataDir: "/tmp/wos-counter-hub" });
  await app.ready();
  await api("POST", "/api/setup", { name: "Owner", email: "owner@counter.hub", password: "BenchSecure!2026" });
  const login = await api("POST", "/api/auth/login", { email: "owner@counter.hub", password: "BenchSecure!2026" });
  token = login.json.token;
});

afterAll(async () => {
  await app.close();
});

describe("counter hub 2.0.12", () => {
  it("home dashboard, proper quote, checklist seed, inventory browse", async () => {
    const home = await api("GET", "/api/home");
    expect(home.status).toBe(200);
    expect(home.json.day).toBeTruthy();
    expect(Array.isArray(home.json.reminders)).toBe(true);
    expect(home.json.counts).toBeTruthy();

    const week = await api("GET", "/api/home/calendar");
    expect(week.status).toBe(200);
    expect(week.json.days).toHaveLength(7);

    const quote = await api("POST", "/api/quotes/soft", {
      customer: { name: "Sam Quote", phone: "0400222000" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 14",
      fault: "Cracked OLED — proper quote",
      expiresInDays: 14,
    });
    expect(quote.status).toBe(200);
    expect(quote.json.quoteOnly).toBe(false);
    expect(quote.json.quoteId).toBeTruthy();

    const jobs = await api("GET", "/api/jobs");
    expect(jobs.status).toBe(200);
    expect(jobs.json.jobs.some((j: { id: string }) => j.id === quote.json.id)).toBe(true);

    const seed = await api("POST", `/api/jobs/${quote.json.id}/checks/seed`, { templateKey: "screen" });
    expect(seed.status).toBe(200);
    expect(seed.json.added).toBeGreaterThan(0);

    const autoSku = await api("POST", "/api/parts", {
      name: "Auto SKU battery",
      models: "iPhone 14",
      costCents: 4500,
      partMarkupBps: 5000,
      bin: "B2",
      reorderPoint: 1,
    });
    expect(autoSku.status).toBe(200);
    expect(autoSku.json.sku).toMatch(/^IP14BAT/i);
    expect(autoSku.json.barcode).toBe(autoSku.json.sku);
    expect(autoSku.json.sellCents).toBe(6750);
    expect(autoSku.json.priceSource).toBe("part");

    const named = await api("POST", "/api/parts", {
      name: "iPhone 15 Pro soft OLED screen",
      models: "iPhone 15 Pro",
      costCents: 12000,
      partMarkupBps: 4000,
    });
    expect(named.status).toBe(200);
    expect(named.json.sku).toBe("IP15PSCRSO");

    const search = await api("GET", `/api/parts?q=${encodeURIComponent("Auto SKU")}`);
    expect(search.status).toBe(200);
    expect(search.json.parts.some((p: { sku: string }) => p.sku === autoSku.json.sku)).toBe(true);

    const part = await api("POST", "/api/parts", {
      sku: "OLED-14",
      barcode: "OLED-14",
      name: "iPhone 14 OLED",
      models: "iPhone 14",
      costCents: 12000,
      bin: "A1",
      reorderPoint: 2,
      supplier: "Mobile Parts Co",
    });
    expect(part.status).toBe(200);

    const browse = await api("GET", "/api/inventory?model=iPhone%2014");
    expect(browse.status).toBe(200);
    expect(browse.json.parts.some((p: { sku: string }) => p.sku === "OLED-14")).toBe(true);

    const supplier = await api("POST", "/api/suppliers", { name: "Mobile Parts Co", phone: "1300000000" });
    expect(supplier.status).toBe(200);

    const stocktake = await api("POST", "/api/stocktake/start", {});
    expect(stocktake.status).toBe(200);
    expect(stocktake.json.id).toBeTruthy();

    const catalog = await api("GET", "/api/device-catalog");
    expect(catalog.status).toBe(200);
    expect(catalog.json.brands.length).toBeGreaterThan(10);
    expect(catalog.json.intakeTests.length).toBeGreaterThan(5);
    expect(catalog.json.brands.some((b: { name: string }) => b.name === "Apple")).toBe(true);

    const booked = await api("POST", "/api/jobs", {
      customer: { name: "Intake Desk", phone: "0400333000" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 15",
      fault: "Screen",
      intakeMode: "assessment",
      intakeChecks: [
        { label: "Powers on", result: "pass" },
        { label: "Touch / digitizer", result: "fail", reason: "Dead zones on glass" },
      ],
    });
    expect(booked.status).toBe(200);
    const bundle = await api("GET", `/api/jobs/${booked.json.id}`);
    expect(bundle.status).toBe(200);
    expect(bundle.json.checks.some((c: { phase: string; label: string }) => c.phase === "pre" && c.label === "Powers on")).toBe(true);

    const pack = await api("POST", `/api/jobs/${booked.json.id}/checkin-pack`, { sms: false, terms: false });
    expect(pack.status).toBe(200);
    expect(pack.json.labelPath).toContain("/label.pdf");

    const templates = await api("GET", "/api/quote-templates");
    expect(templates.status).toBe(200);
    expect(templates.json.templates.length).toBeGreaterThan(0);

    const pickup = await api("GET", "/api/pickup-queue");
    expect(pickup.status).toBe(200);
    expect(Array.isArray(pickup.json.jobs)).toBe(true);

    const warranty = await api("GET", `/api/jobs/${booked.json.id}/warranty`);
    expect(warranty.status).toBe(200);
    expect(warranty.json.warrantyDays).toBeGreaterThan(0);

    const lost = await api("GET", "/api/lost-found");
    expect(lost.status).toBe(200);

    const nudges = await api("GET", "/api/promise-nudges");
    expect(nudges.status).toBe(200);

    const lanes = await api("GET", "/api/express-lanes");
    expect(lanes.status).toBe(200);
    expect(lanes.json.lanes.length).toBeGreaterThanOrEqual(3);

    const scripts = await api("GET", "/api/counter-scripts");
    expect(scripts.status).toBe(200);
    expect(scripts.json.scripts.length).toBeGreaterThan(0);

    const etaBoard = await api("GET", "/api/parts-eta-board");
    expect(etaBoard.status).toBe(200);

    const handoff = await api("POST", "/api/handoffs", { body: "Left battery adhesive half-done on tray B2" });
    expect(handoff.status).toBe(200);
    const handoffs = await api("GET", "/api/handoffs");
    expect(handoffs.json.notes.some((n: { id: string }) => n.id === handoff.json.id)).toBe(true);
    const ack = await api("POST", `/api/handoffs/${handoff.json.id}/ack`, {});
    expect(ack.status).toBe(200);

    const ladder = await api("GET", "/api/uncollected/ladder");
    expect(ladder.status).toBe(200);

    const compare = await api("GET", `/api/jobs/${booked.json.id}/photo-compare`);
    expect(compare.status).toBe(200);

    const referralJob = await api("POST", "/api/jobs", {
      customer: { name: "Referral Pat", phone: "0400444000" },
      deviceType: "phone",
      brand: "Apple",
      model: "iPhone 14",
      fault: "Battery",
      intakeMode: "assessment",
      leadSource: "Google",
      expressLane: "battery",
      intakeChecks: [{ label: "Powers on", result: "pass" }],
    });
    expect(referralJob.status).toBe(200);

    const referrals = await api("GET", "/api/reports/referrals?days=7");
    expect(referrals.status).toBe(200);
    expect(referrals.json.total).toBeGreaterThan(0);

    const daySheet = await api("GET", "/api/day-sheet");
    expect(daySheet.status).toBe(200);
    expect(daySheet.json.shops.length).toBeGreaterThan(0);

    const trade = await api("POST", "/api/trade-ins", {
      customerName: "Trade Sam",
      model: "iPhone 12",
      grade: "B",
      payoutCents: 12000,
    });
    expect(trade.status).toBe(200);
    const stocked = await api("POST", `/api/trade-ins/${trade.json.id}/to-part`, {});
    expect(stocked.status).toBe(200);
    expect(stocked.json.sku).toBeTruthy();

    const smsHealth = await api("GET", "/api/sms/health");
    expect(smsHealth.status).toBe(200);
    expect(smsHealth.json.mode).toBeTruthy();

    const ladderAuto = await api("PUT", "/api/ladder-auto", { enabled: true });
    expect(ladderAuto.status).toBe(200);

    const digest = await api("GET", "/api/parts-eta/digest");
    expect(digest.status).toBe(200);

    const weekly = await api("GET", "/api/reports/weekly?days=7");
    expect(weekly.status).toBe(200);
    expect(weekly.json.summary).toBeTruthy();

    const commission = await api("GET", `/api/reports/commission?from=${weekly.json.from}&to=${weekly.json.to}`);
    expect(commission.status).toBe(200);

    const portal = await api("POST", `/api/jobs/${booked.json.id}/customer-portal`, {});
    expect(portal.status).toBe(200);
    expect(portal.json.url).toContain("/p/");

    const backups = await api("GET", "/api/backups");
    expect(backups.status).toBe(200);
    const backupRun = await api("POST", "/api/backups/run", {});
    expect(backupRun.status).toBe(200);

    const shopsStock = await api("GET", "/api/shops/stock");
    expect(shopsStock.status).toBe(200);

    const rma = await api("POST", "/api/part-rmas", {
      partId: part.json.id,
      qty: 1,
      reason: "DOA Soft OLED — no image",
    });
    expect(rma.status).toBe(200);
    const resolve = await api("POST", `/api/part-rmas/${rma.json.id}/resolve`, { resolution: "credited" });
    expect(resolve.status).toBe(200);

    const tour = await api("GET", "/api/tour");
    expect(tour.status).toBe(200);
    expect(tour.json.steps.length).toBeGreaterThan(3);

    const demo = await api("POST", "/api/demo/seed", {});
    expect(demo.status).toBe(200);
    expect(demo.json.jobs.length).toBeGreaterThan(0);
  });
});
